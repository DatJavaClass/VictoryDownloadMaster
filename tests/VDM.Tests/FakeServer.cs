/* File Name: FakeServer | Creator: VDM | Associated Files: QueueTests | Exposed Vars: Data, Ranges, OneAtATime, Drop, Tag, Nap, Peak, Moved, Cookies | Exposed Funcs: Url | Desc: A tiny local web server that can misbehave on purpose. */
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace VDM.Tests;

public sealed class FakeServer : IDisposable
{
    public int Drop; // connections to cut halfway
    readonly TcpListener door = new(IPAddress.Loopback, 0);
    int busy;

    public FakeServer() { door.Start(); _ = Listen(); }

    public byte[] Data { get; set; } = [];

    public bool Ranges { get; set; } = true;

    public bool OneAtATime { get; set; }

    public string Tag { get; set; } = "\"v1\"";

    public int Nap { get; set; } // ms per 64 KB

    public int Peak { get; private set; } // most streams seen

    public string? Moved { get; set; } // sends callers elsewhere

    public int Cookies; // requests that carried one

    public string Url(string name) => $"http://127.0.0.1:{((IPEndPoint)door.LocalEndpoint).Port}/files/{name}";

    async Task Listen()
    {
        // in: server up, out: server disposed
        while (true) _ = Serve(await door.AcceptTcpClientAsync());
    }

    async Task<Match> RangeOf(Stream wire)
    {
        var reader = new StreamReader(wire);
        string all = "";

        while (await reader.ReadLineAsync() is { Length: > 0 } line) all += line + "\n"; // in: header lines, out: blank line
        if (all.Contains("Cookie: ")) Interlocked.Increment(ref Cookies);
        return Regex.Match(all, @"Range: bytes=(\d+)-(\d*)");
    }

    async Task Serve(TcpClient client)
    {
        using NetworkStream wire = client.GetStream();
        Match range = await RangeOf(wire);
        bool part = Ranges && range.Success;
        long from = part ? long.Parse(range.Groups[1].Value) : 0, to = part && range.Groups[2].Value != "" ? long.Parse(range.Groups[2].Value) : Data.Length - 1;
        int now = Interlocked.Increment(ref busy);

        try
        {
            if (Moved != null) { await wire.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 302 Found\r\nLocation: {Moved}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n")); return; }
            if (OneAtATime && now > 1) { await wire.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 503 Busy\r\nContent-Length: 0\r\nConnection: close\r\n\r\n")); return; }

            Peak = Math.Max(Peak, now);
            string head = part ? $"HTTP/1.1 206 Partial\r\nContent-Range: bytes {from}-{to}/{Data.Length}\r\n" : "HTTP/1.1 200 OK\r\n";
            await wire.WriteAsync(Encoding.ASCII.GetBytes($"{head}ETag: {Tag}\r\nContent-Length: {to - from + 1}\r\nConnection: close\r\n\r\n"));

            // in: bytes left, out: sent or cut
            for (long at = from, cut = Interlocked.Decrement(ref Drop) >= 0 ? (from + to) / 2 : long.MaxValue; at <= to && at < cut; at += 65536)
            {
                await wire.WriteAsync(Data.AsMemory((int)at, (int)Math.Min(65536, to - at + 1)));
                if (Nap > 0) await Task.Delay(Nap);
            }
        }
        catch (IOException) { } // caller hung up, how rude
        finally { Interlocked.Decrement(ref busy); client.Dispose(); }
    }

    public void Dispose() => door.Stop();
}
