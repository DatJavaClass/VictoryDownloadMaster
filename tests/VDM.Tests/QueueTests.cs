/* File Name: QueueTests | Creator: VDM | Associated Files: FakeServer, DownloadQueue | Exposed Vars: None | Exposed Funcs: None | Desc: The main path plus the cases that would cost someone a file. */
using System.Diagnostics;
using Microsoft.Win32.SafeHandles;
using VDM.Engine;
using Xunit;

namespace VDM.Tests;

sealed class FakeHost(string root) : IVdmHost
{
    public List<string> Recycled = [];
    public Func<string, FolderPick?> Folder = _ => null;
    public bool? KeepBoth;
    public int Asked;

    public string DefaultRoot => root;

    public Task<FolderPick?> AskFolder(DownloadJob job, string type, CancellationToken stop) { Asked++; return Task.FromResult(Folder(type)); }

    public Task<bool?> AskDuplicate(DownloadJob job, string path, CancellationToken stop) { Asked++; return Task.FromResult(KeepBoth); }

    public bool Recycle(string path) { Recycled.Add(File.ReadAllText(path, System.Text.Encoding.Latin1)); File.Delete(path); return true; }

    public void Prepare(SafeFileHandle file) { }

    public void MarkFromWeb(string path) { }
}

public sealed class QueueTests : IDisposable
{
    readonly string box = Directory.CreateTempSubdirectory("vdm-test-").FullName;
    readonly FakeServer server = new();
    readonly FakeHost host;

    public QueueTests()
    {
        host = new FakeHost(Path.Combine(box, "Downloads"));
        server.Data = new byte[9_000_001];
        new Random(7).NextBytes(server.Data);
    }

    string Desk => Path.Combine(box, "Desktop");

    DownloadQueue Open() => new(Path.Combine(box, "data"), host);

    string At(params string[] parts) => Path.Combine([host.DefaultRoot, .. parts]);

    static async Task Until(Func<bool> done, Func<string> what)
    {
        var clock = Stopwatch.StartNew();

        while (!done()) { Assert.True(clock.Elapsed.TotalSeconds < 40, $"Timed out: {what()}"); await Task.Delay(20); } // in: not yet, out: done or late
    }

    static Task Ends(DownloadJob job, JobState state) => Until(() => job.State == state && job.Speed == 0, () => $"{state}, still {job.State} {job.Error}");

    static Task Some(DownloadJob job) => Until(() => job.Done > 1_000_000, () => $"some bytes, {job.State} {job.Error}");

    [Fact]
    public async Task ManyStreamsMakeOneSortedFile()
    {
        await using var queue = Open();
        (server.Nap, server.Drop) = (5, 3); // three streams get cut off

        var job = queue.Add(server.Url("photos.zip"));
        await Ends(job, JobState.Complete);

        Assert.Equal(8, job.Parts.Length);
        Assert.True(server.Peak > 1);
        Assert.Equal(server.Data, File.ReadAllBytes(At("Archives", "ZIP", "photos.zip")));
    }

    [Fact]
    public async Task PausedJobSurvivesRestart()
    {
        server.Nap = 40;
        await using (var queue = Open())
        {
            var job = queue.Add(server.Url("photos.zip"));
            await Some(job);
            queue.Pause(job);
        }

        server.Nap = 0;
        await using DownloadQueue again = Open();
        var back = again.Jobs.Single();
        Assert.Equal(JobState.Paused, back.State);
        Assert.InRange(back.Done, 1_000_000, server.Data.Length - 1);

        again.Resume(back);
        await Ends(back, JobState.Complete);
        Assert.True(back.Resumed);
        Assert.Equal(server.Data, File.ReadAllBytes(back.SavedPath!));
    }

    [Fact]
    public async Task ChangedFileIsNeverStitched()
    {
        await using var queue = Open();
        server.Nap = 40;

        var job = queue.Add(server.Url("photos.zip"));
        await Some(job);
        queue.Pause(job);

        server.Data = [.. server.Data.Reverse()]; // same size, new file
        (server.Tag, server.Nap) = ("\"v2\"", 0);
        queue.Resume(job);
        await Ends(job, JobState.Failed);
        Assert.True(job.MustRestart);

        queue.Resume(job); // the Start Over button
        await Ends(job, JobState.Complete);
        Assert.Equal(server.Data, File.ReadAllBytes(job.SavedPath!));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StubbornServersStillWork(bool noRanges)
    {
        await using var queue = Open();
        (server.Ranges, server.OneAtATime, server.Nap) = (!noRanges, !noRanges, 5);

        var job = queue.Add(server.Url("photos.zip"));
        await Ends(job, JobState.Complete);

        Assert.Single(job.Parts); // one stream, one pie
        Assert.Equal(server.Data, File.ReadAllBytes(job.SavedPath!));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FirstDuplicateAsksOnce(bool keepBoth)
    {
        await using var queue = Open();
        string path = At("Documents", "PDF", "book.pdf");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "old");
        host.KeepBoth = keepBoth;

        await Ends(queue.Add(server.Url("book.pdf")), JobState.Complete);
        await Ends(queue.Add(server.Url("book.pdf")), JobState.Complete);

        Assert.Equal(1, host.Asked);
        Assert.Equal(keepBoth ? 0 : 2, host.Recycled.Count);
        Assert.Equal(keepBoth, File.ReadAllBytes(path).Length == 3);
        Assert.Equal(keepBoth, File.Exists(At("Documents", "PDF", "book(3).pdf")));
        if (!keepBoth) Assert.Equal("old", host.Recycled[0]);
    }

    [Fact]
    public async Task DeadMirrorFallsBackAndNeverSeesCookies()
    {
        await using var queue = Open();
        using var mirror = new FakeServer { Data = server.Data, Nap = 40 };
        server.Moved = mirror.Url("photos.zip");

        var job = queue.Add(new DownloadRequest(server.Url("photos.zip"), null, null, new Dictionary<string, string> { [new Uri(server.Url("")).GetLeftPart(UriPartial.Authority)] = "id=secret" }));
        await Some(job);
        queue.Pause(job);
        Assert.True(server.Cookies > 0);
        Assert.Equal(0, mirror.Cookies); // another host, none of its business

        mirror.Dispose();
        server.Moved = null;
        queue.Resume(job);
        await Ends(job, JobState.Complete);
        Assert.True(job.Resumed);
        Assert.Equal(server.Data, File.ReadAllBytes(job.SavedPath!));
    }

    [Fact]
    public async Task QueueReordersPausesAndClears()
    {
        await using var queue = Open();
        queue.Change(s => s.FilesAtOnce = 1);
        server.Nap = 40;

        var all = Enumerable.Range(0, 5).Select(n => queue.Add(server.Url($"{n}.zip"))).ToArray();
        await Some(all[0]);
        string Line() => string.Concat(queue.Jobs.Where(j => j.InLine).Select(j => j.Name[0]));

        queue.Move(all[4], 0); // last one jumps the line
        Assert.Equal("4123", Line());
        queue.Move(all[4], 2);
        Assert.Equal("1243", Line());
        queue.Move(all[4], 0);

        queue.PauseAll();
        Assert.All(all, j => Assert.Equal(JobState.Paused, j.State));
        queue.ResumeAll();
        Assert.Equal(JobState.Running, all[0].State);

        await queue.Clear(queue.Jobs.Skip(2)); // keeps the active one and 4
        Assert.Equal([all[0], all[4]], queue.Jobs);
        server.Nap = 0;
        await Ends(all[4], JobState.Complete);
        Assert.Equal(server.Data, File.ReadAllBytes(all[0].SavedPath!));

        await queue.Clear(queue.Jobs);
        Assert.Empty(queue.Jobs);
        Assert.True(File.Exists(all[0].SavedPath)); // finished files stay put
    }

    [Fact]
    public async Task BrowserFileIsSortedAndNeverLost()
    {
        await using var queue = Open();
        string made = Path.Combine(box, "made.pdf"), odd = Path.Combine(box, "odd.xyz");
        File.WriteAllText(made, "made in a page");
        File.WriteAllText(odd, "keep me");

        await Ends(queue.Adopt(made, "blob:x"), JobState.Complete);
        Assert.Equal("made in a page", File.ReadAllText(At("Documents", "PDF", "made.pdf")));

        var job = queue.Adopt(odd, "blob:y"); // no folder picked, then cancelled
        await Ends(job, JobState.Waiting);
        await queue.Cancel(job);
        Assert.Equal("keep me", File.ReadAllText(odd));

        string sent = Path.Combine(box, "sent.pdf");
        File.WriteAllText(sent, "sent by a form");
        var live = queue.Follow("made.txt", "https://x/form", 14); // still in the browser
        queue.Beat(live, 7, 14);
        queue.Pause(live);
        queue.Resume(live);
        Assert.Equal((JobState.Running, 0.5), (live.State, live.Progress));

        queue.Arrive(live, sent);
        await Ends(live, JobState.Complete);
        Assert.Equal("sent by a form", File.ReadAllText(live.SavedPath!));
    }

    [Fact]
    public async Task ProbeSpotsTheWrongFile()
    {
        var job = DownloadQueue.Make(new DownloadRequest(server.Url("a.zip")));

        Assert.Null(await Downloader.Refusal(job, server.Data.Length, "application/zip", default));
        Assert.NotNull(await Downloader.Refusal(job, 5, "application/zip", default));
    }

    [Fact]
    public async Task FolderWithTheSameNameIsLeftAlone()
    {
        await using var queue = Open();
        Directory.CreateDirectory(At("Archives", "ZIP", "a.zip"));

        var job = queue.Add(server.Url("a.zip"));
        await Ends(job, JobState.Complete);
        Assert.Equal(At("Archives", "ZIP", "a(2).zip"), job.SavedPath);
    }

    [Fact]
    public void FolderEditsOnlyTouchWhatChanged()
    {
        var all = SaveLocations.Shipped();
        SaveFolder was = Toolbox.Clone(all.Find("Books")!), now = Toolbox.Clone(was);
        now.Name = "Library";

        all.Assign("md", new FolderPick("Books", null, true), false); // answered while Settings was open
        all.Amend(was, now, false);
        Assert.Equal("Library", all.Resolve("md")!.Name);
    }

    [Fact]
    public async Task OneTimeDestinationNeverSticks()
    {
        await using var queue = Open();

        DownloadJob once = queue.Add(server.Url("a.pdf"), Desk), next = queue.Add(server.Url("b.pdf"));
        await Ends(once, JobState.Complete);
        await Ends(next, JobState.Complete);

        Assert.Equal(Path.Combine(Desk, "a.pdf"), once.SavedPath);
        Assert.Equal(At("Documents", "PDF", "b.pdf"), next.SavedPath);
    }

    [Fact]
    public async Task OnlyAlwaysIsRemembered()
    {
        await using var queue = Open();

        host.Folder = _ => new FolderPick(null, Desk, false);
        await Ends(queue.Add(server.Url("a.md")), JobState.Complete);
        host.Folder = _ => new FolderPick("Documents", null, true);
        await Ends(queue.Add(server.Url("b.md")), JobState.Complete);
        await Ends(queue.Add(server.Url("c.md")), JobState.Complete);

        Assert.Equal(2, host.Asked);
        Assert.True(File.Exists(Path.Combine(Desk, "a.md")));
        Assert.True(File.Exists(At("Documents", "MD", "b.md")) && File.Exists(At("Documents", "MD", "c.md")));
    }

    public void Dispose() { server.Dispose(); Directory.Delete(box, true); }
}
