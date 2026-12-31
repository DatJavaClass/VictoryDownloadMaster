/* File Name: Downloader | Creator: VDM | Associated Files: DownloadJob, DownloadQueue, SpeedLimiter, FileNamer | Exposed Vars: None | Exposed Funcs: Transfer, Refusal | Desc: Pulls one file down in several streams at once, straight into one partial file on disk. */
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Runtime.ExceptionServices;

namespace VDM.Engine;

public sealed class RestartNeeded(string why) : Exception(why);

public sealed class DiskTrouble(string why) : Exception(why);

public sealed class ServerRefused(HttpStatusCode code) : Exception($"The server answered {(int)code} ({code}).")
{
    public bool Crowded => code is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable;

    public bool Passing => code is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests || (int)code >= 500;
}

public sealed class Downloader(SpeedLimiter limiter, Action<Microsoft.Win32.SafeHandles.SafeFileHandle> prepare)
{
    const int BiteSize = 128 * 1024; // one read
    const int MinPart = 1024 * 1024; // smaller is not worth splitting
    const int MaxTries = 6; // in a row, without progress
    static readonly TimeSpan Stall = TimeSpan.FromSeconds(30);
    static readonly ConcurrentDictionary<string, string> Addresses = new();
    static readonly HttpClient Client = MakeClient();

    static HttpClient MakeClient()
    {
        var client = new HttpClient(new SocketsHttpHandler { ConnectCallback = Connect, ConnectTimeout = TimeSpan.FromSeconds(15), UseCookies = false, AllowAutoRedirect = false }) { Timeout = Timeout.InfiniteTimeSpan };

        client.DefaultRequestHeaders.UserAgent.ParseAdd("VDM/0.03");
        client.DefaultRequestHeaders.AcceptEncoding.ParseAdd("identity"); // raw bytes, or ranges lie
        return client;
    }

    static async ValueTask<Stream> Connect(SocketsHttpConnectionContext to, CancellationToken stop)
    {
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };

        try { await socket.ConnectAsync(to.DnsEndPoint, stop); }
        catch { socket.Dispose(); throw; }
        if (socket.RemoteEndPoint is IPEndPoint ip) Addresses[to.DnsEndPoint.Host] = (ip.Address.IsIPv4MappedToIPv6 ? ip.Address.MapToIPv4() : ip.Address).ToString();

        return new NetworkStream(socket, true);
    }

    static bool Transient(Exception e) => e is HttpRequestException or IOException or TimeoutException or ServerRefused { Passing: true };

    static HttpRequestMessage Ask(DownloadJob job, Uri link, long from, long to)
    {
        var ask = new HttpRequestMessage(HttpMethod.Get, link); // HTTP/1.1, so streams stay separate

        if (from >= 0) ask.Headers.Range = new RangeHeaderValue(from, to >= 0 ? to : null);
        if (job.Referrer != null) ask.Headers.TryAddWithoutValidation("Referer", job.Referrer);
        if (job.Agent != null) ask.Headers.TryAddWithoutValidation("User-Agent", job.Agent);
        if (job.Cookies?.GetValueOrDefault(link.GetLeftPart(UriPartial.Authority)) is { } mine) ask.Headers.TryAddWithoutValidation("Cookie", mine); // each site sees only its own

        return ask;
    }

    static async Task<HttpResponseMessage> Follow(DownloadJob job, string url, long from, long to, CancellationToken stop)
    {
        var link = new Uri(url);

        // in: first link, out: no more redirects
        for (int hops = 0; hops < 10; hops++)
        {
            var reply = await Client.SendAsync(Ask(job, link, from, to), HttpCompletionOption.ResponseHeadersRead, stop);
            if ((int)reply.StatusCode is not (301 or 302 or 303 or 307 or 308) || reply.Headers.Location == null) return reply;

            using (reply) link = new Uri(link, reply.Headers.Location);
            if (link.Scheme != "https" && (link.Scheme != "http" || url.StartsWith("https"))) throw new RestartNeeded("The link leads somewhere unsafe.");
        }

        throw new RestartNeeded("The link goes around in circles.");
    }

    static async Task<HttpResponseMessage> Open(DownloadJob job, string url, long from, long to, CancellationToken stop)
    {
        using var clock = CancellationTokenSource.CreateLinkedTokenSource(stop);

        clock.CancelAfter(Stall);

        try { return await Follow(job, url, from, to, clock.Token); }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested) { throw new TimeoutException("The server did not answer."); }
    }

    static async Task<HttpResponseMessage?> Shortcut(DownloadJob job, long from, CancellationToken stop)
    {
        try
        {
            var reply = await Open(job, job.DirectUrl!, from, -1, stop);
            if ((int)reply.StatusCode is < 400 or 416) return reply;
            reply.Dispose();
        }
        catch (Exception e) when (Transient(e) && !stop.IsCancellationRequested) { Toolbox.Debug($"direct link failed: {e.Message}"); }

        return null; // expired or gone, ask the original
    }

    static async Task<HttpResponseMessage> Greet(DownloadJob job, long from, CancellationToken stop)
    {
        var reply = job.DirectUrl == null ? null : await Shortcut(job, from, stop);

        reply ??= await Open(job, job.Url, from, -1, stop);
        // in: empty file or unknown length, out: asked without range
        if (from == 0 && (reply.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable || reply is { StatusCode: HttpStatusCode.PartialContent, Content.Headers.ContentRange.Length: null })) { reply.Dispose(); reply = await Open(job, job.Url, -1, -1, stop); }

        if (reply.IsSuccessStatusCode || reply.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable) return reply;
        using (reply) throw new ServerRefused(reply.StatusCode);
    }

    public static async Task<string?> Refusal(DownloadJob job, long size, string? media, CancellationToken stop)
    {
        try
        {
            using var reply = await Open(job, job.Url, 0, 0, stop); // one byte, just to look
            long found = reply.Content.Headers.ContentRange?.Length ?? (reply.StatusCode == HttpStatusCode.OK ? reply.Content.Headers.ContentLength : null) ?? -1;
            string kind = reply.Content.Headers.ContentType?.MediaType ?? "";

            if (!reply.IsSuccessStatusCode) return $"The server answered {(int)reply.StatusCode}.";
            if (size > 0 && found >= 0 && found != size) return "VDM was offered a different file.";
            if (kind == "text/html" && media is { Length: > 0 } and not "text/html") return "VDM was offered a web page instead.";
            return null;
        }
        catch (Exception e) when (e is HttpRequestException or IOException or TimeoutException or RestartNeeded or OperationCanceledException) { return e.Message; }
    }

    static async Task<HttpResponseMessage> Persist(Func<Task<HttpResponseMessage>> work, CancellationToken stop)
    {
        // in: first try, out: reply or third failure
        for (int tries = 1; ; tries++)
        {
            try { return await work(); }
            catch (Exception e) when (Transient(e) && tries < 3 && !stop.IsCancellationRequested) { Toolbox.Debug($"greeting failed: {e.Message}"); await Task.Delay(1000 * tries, stop); }
        }
    }

    static bool SameFile(DownloadJob job, HttpResponseMessage reply, long from)
    {
        string? tag = reply.Headers.ETag?.ToString(), date = reply.Content.Headers.LastModified?.ToString("O");
        var range = reply.Content.Headers.ContentRange;

        return range?.From == from && range.Length == job.Size && (tag == null || job.ETag == null || tag == job.ETag) && (date == null || job.Modified == null || date == job.Modified);
    }

    static void CheckSame(DownloadJob job, HttpResponseMessage reply, long from)
    {
        if (reply.StatusCode == HttpStatusCode.OK) throw new RestartNeeded("The server can no longer resume this file.");
        if (reply.StatusCode != HttpStatusCode.PartialContent || !SameFile(job, reply, from)) throw new RestartNeeded("The file on the server has changed.");
    }

    static void Learn(DownloadJob job, HttpResponseMessage reply, int streams)
    {
        var range = reply.StatusCode == HttpStatusCode.PartialContent ? reply.Content.Headers.ContentRange : null;

        if (reply.StatusCode == HttpStatusCode.PartialContent && range?.From != 0) throw new RestartNeeded("The server sent the wrong part of the file.");

        job.DirectUrl = reply.RequestMessage?.RequestUri?.AbsoluteUri ?? job.Url;
        job.Name = job.GivenName ?? FileNamer.NameOf(reply, job.DirectUrl);
        job.ETag = reply.Headers.ETag?.ToString();
        job.Modified = reply.Content.Headers.LastModified?.ToString("O");
        job.Size = range != null ? range.Length ?? -1 : reply.Content.Headers.ContentLength ?? -1;
        job.CanResume = range != null && job.Size > 0;

        long count = job.CanResume ? Math.Clamp(job.Size / MinPart, 1, Math.Max(1, streams)) : 1, slice = Math.Max(0, job.Size) / count;
        job.Parts = [.. Enumerable.Range(0, (int)count).Select(n => new Part { Start = n * slice, End = n < count - 1 ? (n + 1) * slice - 1 : job.Size > 0 ? job.Size - 1 : -1 })];
    }

    static void CheckSpace(DownloadJob job)
    {
        if (job.Size <= 0 || Path.GetPathRoot(job.PartPath) is not [_, ':', ..] root) return; // network shares keep their secrets

        long free = new DriveInfo(root).AvailableFreeSpace;
        if (free < job.Size - job.Done) throw new DiskTrouble($"Not enough space on {root}. This needs {Toolbox.Size(job.Size - job.Done)} and there is {Toolbox.Size(free)}.");
    }

    async Task Pour(DownloadJob job, Part part, HttpResponseMessage reply, CancellationToken stop)
    {
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(stop);
        await using var body = await reply.Content.ReadAsStreamAsync(stop);
        var buffer = new byte[BiteSize];

        // in: bytes still owed, out: part full
        while (true)
        {
            long room = part.End < 0 ? BiteSize : part.Length - part.Done; // End can grow mid stream
            int got;

            if (room <= 0) return;
            idle.CancelAfter(Stall);
            try { got = await body.ReadAsync(buffer.AsMemory(0, (int)Math.Min(room, limiter.Bite(BiteSize))), idle.Token); }
            catch (OperationCanceledException) when (!stop.IsCancellationRequested) { throw new TimeoutException("The server went quiet."); }
            idle.CancelAfter(Timeout.InfiniteTimeSpan);
            if (got == 0) return;

            try { await RandomAccess.WriteAsync(job.Handle!, buffer.AsMemory(0, got), part.Start + part.Done, CancellationToken.None); }
            catch (IOException e) { throw new DiskTrouble(e.Message); }
            part.Done += got;

            await limiter.Wait(got, stop);
        }
    }

    static Part? Next(DownloadJob job)
    {
        lock (job.Gate)
        {
            var part = job.Parts.FirstOrDefault(p => !p.Finished && !p.Active);
            if (part != null) part.Active = true;
            return part;
        }
    }

    static bool Close(DownloadJob job, Part part) { lock (job.Gate) { if (!part.Finished) return false; part.Active = false; return true; } }

    static bool StepBack(DownloadJob job, Part part)
    {
        lock (job.Gate)
        {
            int at = Array.IndexOf(job.Parts, part);

            if (!job.Parts.Any(p => p != part && p.Active)) return false; // last one standing keeps trying
            part.Active = false;

            // in: untouched part, out: neighbor owns it
            if (part.Done == 0 && at > 0 && job.Parts[at - 1].Active)
            {
                job.Parts[at - 1].End = part.End;
                job.Parts = [.. job.Parts.Where(p => p != part)];
            }

            return true;
        }
    }

    async Task Work(DownloadJob job, Part? part, HttpResponseMessage? reply, CancellationToken stop)
    {
        int tries = 0;

        // in: a part to fill, out: none left
        while (part != null)
        {
            Part busy = part;
            long before = busy.Done, from = busy.Start + before;

            try
            {
                reply ??= await Open(job, job.DirectUrl!, from, busy.End, stop);
                if ((int)reply.StatusCode >= 400 && reply.StatusCode != HttpStatusCode.RequestedRangeNotSatisfiable) throw new ServerRefused(reply.StatusCode);
                CheckSame(job, reply, from);
                await Pour(job, busy, reply, stop);

                if (Close(job, busy)) { part = Next(job); tries = 0; }
                else if (busy.Done == before) throw new IOException("The connection closed early.");
            }
            catch (Exception e) when ((e is ServerRefused { Crowded: true } || (e is HttpRequestException && before == 0)) && busy.Done == before && StepBack(job, busy)) { return; } // server wants fewer streams
            catch (Exception e) when (Transient(e) && !stop.IsCancellationRequested)
            {
                tries = busy.Done > before ? 1 : tries + 1;
                if (tries >= MaxTries) throw;
                Toolbox.Debug($"stream retry {tries}: {e.Message}");
                await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, tries - 1)), stop);
            }
            finally { reply?.Dispose(); reply = null; }
        }
    }

    async Task Crew(DownloadJob job, HttpResponseMessage first, int streams, CancellationToken stop)
    {
        using var crew = CancellationTokenSource.CreateLinkedTokenSource(stop);
        Exception? fault = null;

        async Task Guard(Part? part, HttpResponseMessage? reply)
        {
            try { await Work(job, part, reply, crew.Token); }
            catch (Exception e) { Interlocked.CompareExchange(ref fault, e, null); crew.Cancel(); } // one falls, all stop
        }

        var parts = Enumerable.Range(0, Math.Max(1, streams)).Select(_ => Next(job)).OfType<Part>().ToArray();
        await Task.WhenAll(parts.Select((p, n) => Guard(p, n == 0 ? first : null)));

        stop.ThrowIfCancellationRequested();
        if (fault != null) ExceptionDispatchInfo.Throw(fault);
    }

    async Task Single(DownloadJob job, HttpResponseMessage reply, CancellationToken stop)
    {
        var part = job.Parts[0];

        try { await Pour(job, part, reply, stop); }
        catch (Exception e) when (Transient(e) && !stop.IsCancellationRequested) { throw new RestartNeeded("The connection dropped, and this server can't resume."); }

        if (job.Size >= 0 && part.Done != job.Size) throw new RestartNeeded("The file arrived incomplete, and this server can't resume.");
        (job.Size, part.End) = (part.Done, part.Done - 1);
    }

    public async Task Transfer(DownloadJob job, int streams, Action ready, CancellationToken stop)
    {
        bool fresh = job.Done == 0;
        long from = fresh ? 0 : job.Parts.Where(p => !p.Finished).Select(p => p.Start + p.Done).FirstOrDefault(-1);

        if (job.Transferred) return;
        if (!fresh && !job.CanResume) throw new RestartNeeded("This server can't resume.");
        if (!fresh && job.Modified == null && job.ETag is null or ['W', ..]) throw new RestartNeeded("The server gives no way to prove the file is still the same one.");
        if (from < 0) { job.Transferred = true; return; } // paused on the finish line

        using var first = await Persist(() => Greet(job, from, stop), stop);
        if (fresh) Learn(job, first, streams); else CheckSame(job, first, from);
        job.DirectUrl = first.RequestMessage?.RequestUri?.AbsoluteUri ?? job.DirectUrl;
        job.Ip = Addresses.GetValueOrDefault(new Uri(job.DirectUrl!).IdnHost);

        CheckSpace(job);
        foreach (var part in job.Parts) part.Active = false; // in: last run's leftovers, out: clean
        ready();

        try
        {
            job.Handle = File.OpenHandle(job.PartPath!, fresh ? FileMode.Create : FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
            prepare(job.Handle);
            await (job.CanResume ? Crew(job, first, streams, stop) : Single(job, first, stop));
            job.Checkpoint(); // on disk first, then done
            job.Transferred = true;
        }
        catch (UnauthorizedAccessException e) { throw new DiskTrouble(e.Message); }
        finally
        {
            try { job.Checkpoint(); }
            finally { lock (job.Gate) { job.Handle?.Dispose(); job.Handle = null; } } // a pulled drive still lets go
        }
    }
}
