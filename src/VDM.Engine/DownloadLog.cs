/* File Name: DownloadLog | Creator: VDM | Associated Files: DownloadQueue, SettingsWindow | Exposed Vars: None | Exposed Funcs: Add, Read, Clear | Desc: The record of every download, one JSON line each, kept only on this PC. */
using System.Text.Json;

namespace VDM.Engine;

public sealed record LogEntry(DateTime Date, string Name, string Url, long Size, string? Destination, string Result);

public sealed class DownloadLog(string path)
{
    readonly Lock gate = new();

    public void Add(DownloadJob job, string result)
    {
        var line = JsonSerializer.Serialize(new LogEntry(DateTime.Now, job.Name, job.Url, job.Size >= 0 ? job.Size : job.Done, job.SavedPath, result));

        try { lock (gate) File.AppendAllText(path, line + Environment.NewLine); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Toolbox.Debug($"log write failed: {e.Message}"); } // a log never kills a download
    }

    static LogEntry? Parse(string line)
    {
        try { return JsonSerializer.Deserialize<LogEntry>(line); }
        catch (JsonException) { Toolbox.Debug("skipped a bad log line"); return null; }
    }

    public List<LogEntry> Read()
    {
        lock (gate) return File.Exists(path) ? [.. File.ReadLines(path).Select(Parse).OfType<LogEntry>().Reverse()] : []; // newest first
    }

    public void Clear() { lock (gate) File.Delete(path); }
}
