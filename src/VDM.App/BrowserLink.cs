/* File Name: BrowserLink | Creator: VDM | Associated Files: BrowserTie, DownloadQueue, App | Exposed Vars: None | Exposed Funcs: None | Desc: Answers the browser extension. Takes a download only after proving VDM can fetch the same file, sorts files the browser finished, and shares the browser settings. */
using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using VDM.Engine;
using VDM.Shared;

namespace VDM.App;

sealed class BrowserLink
{
    const int Most = 16 * 1024 * 1024; // one message
    const int Stale = 14000; // ms, the browser gave up
    const int Silence = 20000; // ms, the browser is gone
    readonly ConcurrentDictionary<string, (DownloadJob Job, Timer Alarm)> followed = new();
    readonly DownloadQueue queue;
    readonly Action<string, string> say; // title, words
    bool nagged;
    readonly Action open, leave;

    public BrowserLink(DownloadQueue queue, string pipe, Action<string, string> say, Action open, Action leave)
    {
        (this.queue, this.say, this.open, this.leave) = (queue, say, open, leave);
        _ = Task.Run(() => Listen(pipe));
    }

    // one VDM talking to another
    public static JsonNode? Ask(string name, string what)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
            var head = new byte[4];
            byte[] ask = Encoding.UTF8.GetBytes($$"""{"do":"{{what}}","from":"VDM"}""");

            pipe.Connect(1500);
            pipe.Write([.. BitConverter.GetBytes(ask.Length), .. ask]);
            pipe.ReadExactly(head);
            var text = new byte[Math.Clamp(BitConverter.ToInt32(head), 0, Most)];
            pipe.ReadExactly(text);

            return JsonNode.Parse(text);
        }
        catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException or JsonException) { Toolbox.Debug($"other VDM silent: {e.Message}"); return null; }
    }

    async Task Listen(string name)
    {
        // in: VDM open, out: VDM closed
        while (true)
        {
            try
            {
                var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync();
                _ = Serve(pipe);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Toolbox.Debug($"browser link: {e.Message}"); await Task.Delay(1000); }
        }
    }

    async Task Serve(NamedPipeServerStream pipe)
    {
        await using var _ = pipe;
        var head = new byte[4];

        try
        {
            await pipe.ReadExactlyAsync(head);
            int size = BitConverter.ToInt32(head);
            if (size is < 0 or > Most) return;

            var text = new byte[size];
            await pipe.ReadExactlyAsync(text);
            byte[] reply = JsonSerializer.SerializeToUtf8Bytes(await Answer(JsonNode.Parse(text)!.AsObject()));
            await pipe.WriteAsync(BitConverter.GetBytes(reply.Length));
            await pipe.WriteAsync(reply);
            await pipe.FlushAsync();
        }
        catch (Exception e) { Toolbox.Debug($"browser message dropped: {e.Message}"); } // no answer, browser carries on
    }

    public static event Action<string?>? Heard; // an extension spoke up

    public static string? Extension { get; private set; } // its version

    public static string Label => System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(BrowserLink).Assembly)!.InformationalVersion;

    public static string Mine => typeof(BrowserLink).Assembly.GetName().Version!.ToString(3);

    // the version waiting on disk
    static string? Ready()
    {
        try { return JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Chrome Extension", "manifest.json")))?["version"]?.GetValue<string>(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { Toolbox.Debug($"extension not read: {e.Message}"); return null; }
    }

    void Tell(string what) => say("VDM has it", what);

    // old extensions can't reload themselves
    void Nag(JsonObject ask)
    {
        if (ask["key"] != null || ask["from"] != null) return;

        Extension = Text(ask, "version") ?? "0";
        Heard?.Invoke(Extension);
        if (nagged || Text(ask, "version") == Ready() || Ready() == null) return;
        nagged = true;
        say("Your browser has a different VDM extension", $"Open the extensions page and press the reload arrow on Victory Download Master to match this VDM.");
    }

    static string? Text(JsonNode ask, string name) => ask[name]?.GetValue<string>() is { Length: > 0 } text ? text : null;

    JsonObject Reply(bool ok, string? why = null, int count = 0)
    {
        var now = queue.Peek();

        return new JsonObject { ["version"] = Mine, ["label"] = Label, ["extension"] = Ready(), ["ok"] = ok, ["why"] = why, ["count"] = count, ["settings"] = new JsonObject { ["takeover"] = now.Takeover, ["queuesembler"] = now.Queuesembler, ["forceKey"] = now.ForceKey, ["skipKey"] = now.SkipKey } };
    }

    async Task<JsonObject> Answer(JsonObject ask)
    {
        Nag(ask);

        // in: what the browser wants, out: answer
        switch (Text(ask, "do"))
        {
            case "hello": return Reply(true);
            case "leave": leave(); return Reply(true);
            case "open": open(); return Reply(true);
            case "set": queue.Change(s => (s.Takeover, s.Queuesembler) = (ask["takeover"]?.GetValue<bool>() ?? s.Takeover, ask["queuesembler"]?.GetValue<bool>() ?? s.Queuesembler)); return Reply(true);
            case "take": return await Take(ask);
            case "queue": return Line(ask["items"]!.AsArray());
            case "follow": return Follow(ask);
            case "arrive": return Arrive(ask);
            case "lost": Drop(Text(ask, "key")!, queue.Lose); return Reply(true);
            case "sort": return Sort(Text(ask, "path")!, Text(ask, "url") ?? "");
            default: return Reply(false, "unknown");
        }
    }

    static DownloadJob Read(JsonNode ask) => DownloadQueue.Make(new DownloadRequest(Text(ask, "url") ?? "", null, Text(ask, "referrer"), ask["cookies"].Deserialize<Dictionary<string, string>>(), Text(ask, "agent"), Text(ask, "name")));

    static bool Late(JsonNode ask) => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - (ask["sent"]?.GetValue<long>() ?? 0) > Stale;

    async Task<JsonObject> Take(JsonObject ask)
    {
        bool forced = ask["force"]?.GetValue<bool>() ?? false;

        if (!forced && !queue.Peek().Takeover) return Reply(false, "off");
        var job = Read(ask);
        using var clock = new CancellationTokenSource(TimeSpan.FromSeconds(8));

        if (await Downloader.Refusal(job, ask["size"]?.GetValue<long>() ?? -1, Text(ask, "mime"), clock.Token) is { } why) return Reply(false, why);
        if (Late(ask)) return Reply(false, "late"); // the browser already moved on

        queue.Add(job);
        Tell(job.Name);
        return Reply(true, null, 1);
    }

    JsonObject Line(JsonArray items)
    {
        if (!queue.Peek().Queuesembler) return Reply(false, "off");
        var made = items.Select(i => Read(i!)).ToList();

        made.ForEach(j => queue.Add(j));
        if (made.Count > 0) Tell(made.Count == 1 ? made[0].Name : $"{made.Count} files");
        return Reply(true, null, made.Count);
    }

    void Drop(string key, Action<DownloadJob> then)
    {
        if (!followed.TryRemove(key, out var one)) return;
        one.Alarm.Dispose();
        then(one.Job);
    }

    JsonObject Follow(JsonObject ask)
    {
        if (!queue.Peek().Takeover) return Reply(false, "off");
        string key = Text(ask, "key")!;
        long size = ask["size"]?.GetValue<long>() ?? -1;

        // in: first word of it, out: on the list
        if (!followed.TryGetValue(key, out var one))
        {
            one = (queue.Follow(Text(ask, "name") ?? "Download", Text(ask, "url") ?? "", size), new Timer(_ => Drop(key, queue.Lose)));
            followed[key] = one;
            Tell(one.Job.Name);
        }

        one.Alarm.Change(Silence, Timeout.Infinite);
        queue.Beat(one.Job, ask["done"]?.GetValue<long>() ?? 0, size);
        return Reply(true, one.Job.State switch { JobState.Paused => "pause", JobState.Cancelled => "cancel", _ => "run" });
    }

    JsonObject Arrive(JsonObject ask)
    {
        var (key, path) = (Text(ask, "key")!, Text(ask, "path")!);

        if (!followed.ContainsKey(key)) return Sort(path, Text(ask, "url") ?? "");
        if (!File.Exists(path)) { Drop(key, queue.Lose); return Reply(false, "gone"); }
        if (!Loose(path)) { Drop(key, job => queue.Stay(job, path)); return Reply(false, "left alone"); }
        Drop(key, job => queue.Arrive(job, path));
        return Reply(true, null, 1);
    }

    // picked a folder, or saved a page with parts
    bool Loose(string path) => !Directory.Exists(Path.ChangeExtension(path, null) + "_files") && new[] { Native.DownloadsFolder(), queue.Root }.Contains(Path.GetDirectoryName(Path.GetFullPath(path)), StringComparer.OrdinalIgnoreCase);

    JsonObject Sort(string path, string url)
    {
        if (!queue.Peek().Takeover || !File.Exists(path)) return Reply(false, "left alone");
        Tell(Path.GetFileName(path));
        if (!Loose(path)) { queue.Record(path, url); return Reply(false, "left alone"); }
        queue.Adopt(path, url);
        return Reply(true, null, 1);
    }
}
