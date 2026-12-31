/* File Name: DownloadJob | Creator: VDM | Associated Files: Downloader, DownloadQueue, Toolbox | Exposed Vars: Url, Name, Ip, Size, Parts, State, Error, OneTimeFolder, SavedPath, Active, InLine, Speed, Progress, Eta, Average | Exposed Funcs: None | Desc: One download and everything known about it. Saved to jobs.json so it survives a restart. */
using System.Text.Json.Serialization;
using Microsoft.Win32.SafeHandles;

namespace VDM.Engine;

public sealed record DownloadRequest(string Url, string? OneTimeFolder = null, string? Referrer = null, IReadOnlyDictionary<string, string>? Cookies = null, string? Agent = null, string? Name = null); // the front door for outsiders

public enum JobState { Queued, Running, Waiting, Paused, Failed, Cancelled, Complete }

public sealed class Part
{
    internal long Done;
    internal bool Active;

    public long Start { get; set; }

    public long End { get; set; } = -1; // inclusive, -1 is unknown

    public long Saved { get; set; } // proven on disk

    [JsonIgnore] public long Length => End < 0 ? -1 : End - Start + 1;

    [JsonIgnore] public bool Finished => End >= 0 && Done >= Length;

    [JsonIgnore] public double Progress => Length > 0 ? Math.Min(1, (double)Done / Length) : 0;
}

public sealed class DownloadJob
{
    internal readonly Lock Gate = new();
    internal CancellationTokenSource Stop = new();
    internal Task Run = Task.CompletedTask;
    internal SafeFileHandle? Handle;
    internal long LastDone;

    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Url { get; set; } = "";

    public string? Referrer { get; set; }

    [JsonIgnore] public IReadOnlyDictionary<string, string>? Cookies { get; internal set; } // per site, never on disk

    public string? Agent { get; set; } // the browser that asked

    public string? GivenName { get; set; } // beats the server's name

    public string? AdoptedFrom { get; set; } // browser finished this one

    public bool InBrowser { get; set; } // the browser does the fetching

    public string? DirectUrl { get; set; } // after redirects

    public string Name { get; set; } = "";

    public string? Ip { get; set; }

    public long Size { get; set; } = -1;

    public bool CanResume { get; set; }

    public string? ETag { get; set; }

    public string? Modified { get; set; }

    public Part[] Parts { get; set; } = []; // swapped whole, never edited

    public JobState State { get; set; }

    public bool Resumed { get; set; }

    public bool Transferred { get; set; } // all bytes are here

    public bool MustRestart { get; set; } // old bytes are useless

    public string? Error { get; set; }

    public string? OneTimeFolder { get; set; }

    public string? PartPath { get; set; }

    public string? SavedPath { get; set; }

    public DateTime Added { get; set; } = DateTime.Now;

    public double ActiveSeconds { get; set; }

    [JsonIgnore] public bool Saving { get; internal set; } // too late to relocate

    [JsonIgnore] public double Speed { get; internal set; }

    [JsonIgnore] public long Done => Parts.Sum(p => p.Done);

    [JsonIgnore] public double Progress => Transferred ? 1 : Size > 0 ? Math.Min(1, (double)Done / Size) : 0;

    [JsonIgnore] public bool Ended => State is JobState.Complete or JobState.Cancelled;

    [JsonIgnore] public bool Active => State is JobState.Running or JobState.Waiting;

    [JsonIgnore] public bool InLine => State is JobState.Queued or JobState.Paused; // holds a numbered place

    [JsonIgnore] public double Average => ActiveSeconds > 0 ? Done / ActiveSeconds : 0;

    [JsonIgnore] public double Eta => Size > 0 && Speed > 0 ? (Size - Done) / Speed : double.NaN;

    internal void Checkpoint()
    {
        lock (Gate)
        {
            var seen = Parts.Select(p => (Part: p, p.Done)).ToArray(); // count first, then flush

            if (Handle is { IsClosed: false }) RandomAccess.FlushToDisk(Handle);
            foreach (var (part, done) in seen) part.Saved = done; // in: each part, out: all proven
        }
    }

    internal void Reset()
    {
        (Parts, DirectUrl, ETag, Modified, Error, Ip) = ([], null, null, null, null, null);
        (Size, ActiveSeconds, LastDone, Speed) = (-1, 0, 0, 0);
        (CanResume, Resumed, Transferred, MustRestart) = (false, false, false, false);
    }
}
