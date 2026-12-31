/* File Name: DownloadQueue | Creator: VDM | Associated Files: Downloader, DownloadJob, DownloadLog, Settings, IVdmHost, Toolbox | Exposed Vars: Jobs, Log, Root | Exposed Funcs: Make, Add, Adopt, Pause, PauseAll, Resume, ResumeAll, Move, Relocate, Cancel, Remove, Clear, Change, Peek, FolderFor, LabelFor, DisposeAsync | Desc: Runs the queue. Starts jobs as slots open, asks the questions, sorts finished files into their folders and remembers it all. */
namespace VDM.Engine;

public sealed class DownloadQueue : IAsyncDisposable
{
    sealed class NotAnswered : Exception;

    readonly Lock gate = new(), saveGate = new();
    readonly SemaphoreSlim askGate = new(1), releaseGate = new(1);
    readonly CancellationTokenSource closing = new();
    readonly HashSet<string> shrugged = []; // question closed without an answer
    readonly SpeedLimiter limiter = new();
    readonly Downloader downloader;
    readonly IVdmHost host;
    readonly Settings settings;
    readonly List<DownloadJob> jobs;
    readonly Task ticker;
    readonly string settingsPath, jobsPath;
    volatile bool dirty;

    public DownloadQueue(string dataFolder, IVdmHost system)
    {
        Directory.CreateDirectory(dataFolder);
        (host, settingsPath, jobsPath) = (system, Path.Combine(dataFolder, "settings.json"), Path.Combine(dataFolder, "jobs.json"));
        settings = Toolbox.Load<Settings>(settingsPath);
        jobs = Toolbox.Load<List<DownloadJob>>(jobsPath);
        Log = new DownloadLog(Path.Combine(dataFolder, "log.jsonl"));
        downloader = new Downloader(limiter, host.Prepare);
        limiter.Limit = settings.SpeedLimit;

        jobs.RemoveAll(j => j.InBrowser); // the browser still has those

        // in: each saved job, out: ready to continue
        foreach (var job in jobs)
        {
            foreach (var part in job.Parts) part.Done = part.Saved; // in: each part, out: disk is truth
            if (job.State is JobState.Running or JobState.Waiting) job.State = JobState.Queued;
        }

        ticker = Tick();
        Pump();
    }

    public DownloadLog Log { get; }

    public DownloadJob[] Jobs { get { lock (gate) return [.. jobs]; } }

    public string Root => settings.Root ?? host.DefaultRoot;

    public Settings Peek() { lock (gate) return Toolbox.Clone(settings); }

    public void Change(Action<Settings> edit)
    {
        lock (gate)
        {
            edit(settings);
            limiter.Limit = settings.SpeedLimit;
            Toolbox.Save(settingsPath, settings);
        }

        Pump();
    }

    public string? FolderFor(DownloadJob job)
    {
        lock (gate) return job.OneTimeFolder ?? (settings.Locations.Resolve(Toolbox.TypeOf(job.Name)) is { } home ? settings.Locations.PathOf(home, Root, settings.SubFolders) : null);
    }

    public string LabelFor(DownloadJob job)
    {
        string? folder = job.SavedPath != null ? Path.GetDirectoryName(job.SavedPath) : FolderFor(job);

        if (folder == null) return "Not chosen yet";
        return folder.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ? folder[(Root.Length + 1)..].Replace("\\", " \\ ") : folder;
    }

    public DownloadJob Add(string url, string? oneTimeFolder = null) => Add(new DownloadRequest(url, oneTimeFolder));

    public static DownloadJob Make(DownloadRequest wish)
    {
        if (!Uri.TryCreate(wish.Url.Trim(), UriKind.Absolute, out var link) || link.Scheme is not ("http" or "https")) throw new ArgumentException("That is not a web link.");

        string? given = string.IsNullOrWhiteSpace(wish.Name) ? null : Toolbox.SafeName(wish.Name);
        return new DownloadJob { Url = link.AbsoluteUri, Name = given ?? FileNamer.FromUrl(link.AbsoluteUri), GivenName = given, OneTimeFolder = wish.OneTimeFolder, Referrer = wish.Referrer, Cookies = wish.Cookies, Agent = wish.Agent };
    }

    public DownloadJob Add(DownloadRequest wish) => Add(Make(wish));

    public DownloadJob Add(DownloadJob job)
    {
        lock (gate) jobs.Add(job);
        Pump();

        return job;
    }

    public DownloadJob Adopt(string path, string url)
    {
        long size = new FileInfo(path).Length;

        return Add(new DownloadJob { Url = url, Name = Path.GetFileName(path), AdoptedFrom = path, PartPath = path, Size = size, Transferred = true, Parts = [new Part { End = size - 1, Done = size, Saved = size }] });
    }

    // shown here, fetched by the browser, takes no slot
    public DownloadJob Follow(string name, string url, long size)
    {
        return Add(new DownloadJob { Url = url, Name = Toolbox.SafeName(name), InBrowser = true, State = JobState.Running, Size = size, Parts = [new Part { End = size > 0 ? size - 1 : -1 }] });
    }

    public void Beat(DownloadJob job, long done, long size)
    {
        lock (gate)
        {
            if (!job.InBrowser || job.Ended) return;
            if (size > 0 && size != job.Size) (job.Size, job.Parts) = (size, [new Part { End = size - 1 }]);
            job.Parts[0].Done = done;
        }
    }

    // listed where it is, never moved
    public DownloadJob Record(string path, string url)
    {
        DownloadJob job = new() { Url = url, InBrowser = true, State = JobState.Running };

        lock (gate) jobs.Add(job);
        Stay(job, path);
        return job;
    }

    public void Stay(DownloadJob job, string path)
    {
        long size = new FileInfo(path).Length;

        lock (gate)
        {
            if (!job.InBrowser || job.Ended) return;
            (job.Name, job.SavedPath, job.Size, job.Transferred) = (Path.GetFileName(path), path, size, true);
            (job.Parts, job.InBrowser, job.State) = ([new Part { End = size - 1, Done = size, Saved = size }], false, JobState.Complete);
            job.ActiveSeconds = (DateTime.Now - job.Added).TotalSeconds;
        }

        Log.Add(job, "Complete");
        dirty = true;
    }

    public void Arrive(DownloadJob job, string path)
    {
        long size = new FileInfo(path).Length;

        lock (gate)
        {
            if (!job.InBrowser || job.Ended) return;
            (job.Name, job.AdoptedFrom, job.PartPath, job.Size, job.Transferred) = (Path.GetFileName(path), path, path, size, true);
            job.ActiveSeconds = (DateTime.Now - job.Added).TotalSeconds;
            (job.Parts, job.InBrowser, job.State) = ([new Part { End = size - 1, Done = size, Saved = size }], false, JobState.Queued);
        }

        Pump();
    }

    public void Lose(DownloadJob job)
    {
        lock (gate) if (!job.InBrowser || job.Ended || !jobs.Remove(job)) return;
        Log.Add(job, "Stopped in the browser");
        dirty = true;
    }

    public void Pause(DownloadJob job)
    {
        lock (gate)
        {
            if (job.State is not (JobState.Queued or JobState.Running or JobState.Waiting) || job.Saving) return;
            job.State = JobState.Paused;
            job.Stop.Cancel();
        }

        Pump();
    }

    public void Resume(DownloadJob job)
    {
        lock (gate)
        {
            if (job.State is not (JobState.Paused or JobState.Failed or JobState.Waiting)) return;
            (job.State, job.Error) = (job.InBrowser ? JobState.Running : JobState.Queued, null);
            job.Stop.Cancel(); // drops a question still open
        }

        Pump();
    }

    // enum order pauses waiting jobs first, so none sneak in
    public void PauseAll() { lock (gate) jobs.Where(j => j.State is JobState.Queued or JobState.Running).OrderBy(j => j.State).ToList().ForEach(Pause); }

    public void ResumeAll() { lock (gate) jobs.FindAll(j => j.State == JobState.Paused).ForEach(Resume); }

    public void Move(DownloadJob job, int place)
    {
        lock (gate)
        {
            if (!job.InLine || !jobs.Remove(job)) return;

            var line = jobs.FindAll(j => j.InLine);
            int at = line.Count == 0 ? jobs.Count : place < line.Count ? jobs.IndexOf(line[Math.Max(0, place)]) : jobs.IndexOf(line[^1]) + 1;
            jobs.Insert(at, job);
        }

        dirty = true;
    }

    public bool Relocate(DownloadJob job, string folder)
    {
        lock (gate)
        {
            if (job.Ended || job.Saving) return false;
            job.OneTimeFolder = folder; // this job only, by law
        }

        dirty = true;
        return true;
    }

    public async Task Cancel(DownloadJob job)
    {
        Task run;

        lock (gate)
        {
            if (job.Ended) return;
            if (!job.Saving) job.State = JobState.Cancelled;
            job.Stop.Cancel();
            run = job.Run;
        }

        await run;
        if (job.State == JobState.Complete) return; // it won the race

        job.State = JobState.Cancelled;
        DropPart(job);
        Log.Add(job, "Cancelled");
        Pump();
    }

    public async Task Remove(DownloadJob job)
    {
        await Cancel(job);
        lock (gate) jobs.Remove(job); // finished files are never touched
        dirty = true;
    }

    public async Task Clear(IEnumerable<DownloadJob> picks)
    {
        DownloadJob[] gone;

        lock (gate) { gone = [.. picks.Where(j => !j.Active)]; jobs.RemoveAll(gone.Contains); } // off the list, can't start
        await Task.WhenAll(gone.Select(Cancel));
        dirty = true;
    }

    static void DropPart(DownloadJob job)
    {
        try
        {
            if (job.AdoptedFrom != null && job.PartPath != null && job.PartPath != job.AdoptedFrom) File.Move(job.PartPath, Toolbox.FreeName(job.AdoptedFrom)); // give it back whole
            else if (job.AdoptedFrom == null && job.PartPath != null) File.Delete(job.PartPath);
            job.PartPath = null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Toolbox.Debug($"partial file stuck: {e.Message}"); }
    }

    void Pump()
    {
        lock (gate)
        {
            // in: open slot, waiting job, out: neither
            while (!closing.IsCancellationRequested && jobs.Count(j => j.State == JobState.Running && !j.InBrowser) < Math.Max(1, settings.FilesAtOnce) && jobs.Find(j => j.State == JobState.Queued) is { } job)
            {
                job.State = JobState.Running;
                job.Stop = CancellationTokenSource.CreateLinkedTokenSource(closing.Token);
                var (last, stop) = (job.Run, job.Stop.Token);
                job.Run = Task.Run(() => Run(job, last, stop));
            }
        }

        dirty = true;
    }

    async Task Run(DownloadJob job, Task last, CancellationToken stop)
    {
        await last; // the old run must let go first
        if (stop.IsCancellationRequested || job.State != JobState.Running) return;

        try
        {
            if (job.AdoptedFrom != null && !File.Exists(job.PartPath)) throw new FileNotFoundException("The file your browser saved is gone.");
            if (job.MustRestart) { DropPart(job); job.Reset(); }
            if ((job.Done > 0 || job.Transferred) && !File.Exists(job.PartPath)) throw new RestartNeeded("The partial file is gone.");
            job.PartPath ??= Path.Combine(Directory.CreateDirectory(Path.Combine(Root, "VDM Incomplete")).FullName, job.Id + ".vdmpart");
            (job.Resumed, job.LastDone, job.Speed) = (job.Done > 0, job.Done, 0);
            lock (gate) shrugged.Remove(job.Id);

            if (!job.Transferred) await Timed(job, () => downloader.Transfer(job, settings.Streams, () => { dirty = true; _ = AskEarly(job, stop); }, stop));
            await Finish(job, stop);
            Log.Add(job, "Complete");
        }
        catch (Exception) when (stop.IsCancellationRequested) { } // whoever stopped it owns the state
        catch (NotAnswered) { Settle(job, JobState.Waiting, null, stop); }
        catch (Exception e)
        {
            job.MustRestart = e is RestartNeeded;
            Settle(job, JobState.Failed, e.Message, stop);
            Log.Add(job, $"Failed: {e.Message}");
        }

        job.Speed = 0;
        Save();
        Pump();
    }

    static async Task Timed(DownloadJob job, Func<Task> work)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();

        try { await work(); }
        finally { job.ActiveSeconds += clock.Elapsed.TotalSeconds; }
    }

    void Settle(DownloadJob job, JobState state, string? error, CancellationToken stop) { lock (gate) if (!stop.IsCancellationRequested) (job.State, job.Error) = (state, error); }

    bool HasQuestion(DownloadJob job) => FolderFor(job) is not { } folder || (settings.Duplicates == DuplicateRule.Ask && File.Exists(Path.Combine(folder, job.Name)));

    async Task AskEarly(DownloadJob job, CancellationToken stop)
    {
        try { if (HasQuestion(job)) await Ask(job, stop); }
        catch (Exception e) { Toolbox.Debug($"early question dropped: {e.Message}"); }
    }

    async Task<bool> Ask(DownloadJob job, CancellationToken stop)
    {
        await askGate.WaitAsync(stop); // one question on screen, ever

        try
        {
            lock (gate) if (shrugged.Contains(job.Id)) return false;

            // in: no home for type, out: folder picked
            if (FolderFor(job) == null)
            {
                if (await host.AskFolder(job, Toolbox.TypeOf(job.Name), stop) is not { } pick) return Shrug(job);
                if (pick.Always) Change(s => s.Locations.Assign(Toolbox.TypeOf(job.Name), pick, s.SubFolders));
                else Relocate(job, pick.Path ?? PathOf(pick.FolderId!));
            }

            // in: first duplicate ever, out: rule set
            if (HasQuestion(job))
            {
                if (await host.AskDuplicate(job, Path.Combine(FolderFor(job)!, job.Name), stop) is not { } keep) return Shrug(job);
                Change(s => s.Duplicates = keep ? DuplicateRule.Append : DuplicateRule.Replace);
            }

            return true;
        }
        finally { askGate.Release(); }
    }

    bool Shrug(DownloadJob job) { lock (gate) shrugged.Add(job.Id); return false; }

    string PathOf(string id) { lock (gate) return settings.Locations.PathOf(settings.Locations.Find(id)!, Root, settings.SubFolders); }

    async Task Finish(DownloadJob job, CancellationToken stop)
    {
        // in: file is whole, out: file is home
        while (HasQuestion(job) || !await Release(job, stop))
        {
            Settle(job, JobState.Waiting, null, stop);
            Pump(); // someone else can use the slot
            if (!await Ask(job, stop)) throw new NotAnswered();
            Settle(job, JobState.Running, null, stop);
        }
    }

    async Task<bool> Release(DownloadJob job, CancellationToken stop)
    {
        string folder;

        lock (gate) { stop.ThrowIfCancellationRequested(); folder = FolderFor(job)!; job.Saving = true; }

        try
        {
            string staged = Path.Combine(Directory.CreateDirectory(folder).FullName, job.Id + ".vdmpart"), target = Path.Combine(folder, job.Name);

            if (job.PartPath != staged) { File.Move(job.PartPath!, staged, true); job.PartPath = staged; Save(); } // slow part goes first
            host.MarkFromWeb(staged);

            await releaseGate.WaitAsync(CancellationToken.None);
            try { return Land(job, staged, target); }
            finally { releaseGate.Release(); }
        }
        finally { job.Saving = false; }
    }

    bool Land(DownloadJob job, string staged, string target)
    {
        // in: name is taken, out: rule applied
        if (Path.Exists(target))
        {
            if (settings.Duplicates == DuplicateRule.Ask && File.Exists(target)) return false; // folders just get a number
            if (settings.Duplicates == DuplicateRule.Append || !File.Exists(target) || !host.Recycle(target)) target = Toolbox.FreeName(target); // never overwrites blind
        }

        File.Move(staged, target, false);
        lock (gate) (job.SavedPath, job.PartPath, job.State, job.Error) = (target, null, JobState.Complete, null);

        return true;
    }

    void Save()
    {
        try { lock (saveGate) Toolbox.Save(jobsPath, Jobs); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { dirty = true; Toolbox.Debug($"jobs not saved: {e.Message}"); } // next tick tries again
    }

    async Task Tick()
    {
        using var clock = new PeriodicTimer(TimeSpan.FromMilliseconds(500));
        int beat = 0;

        // in: queue open, out: queue closing
        while (!closing.IsCancellationRequested && await clock.WaitForNextTickAsync().ConfigureAwait(false))
        {
            var running = Jobs.Where(j => j.State == JobState.Running).ToArray();

            // in: each running job, out: speeds measured
            foreach (var job in running)
            {
                long done = job.Done;
                job.Speed = job.Speed * 0.7 + Math.Max(0, done - job.LastDone) * 2 * 0.3;
                job.LastDone = done;
            }

            if (++beat % 10 == 0) Array.ForEach(running, Proof); // every five seconds
            if (dirty || (beat % 10 == 0 && running.Length > 0)) { dirty = false; Save(); }
        }
    }

    static void Proof(DownloadJob job)
    {
        try { job.Checkpoint(); }
        catch (Exception e) when (e is IOException or ObjectDisposedException) { Toolbox.Debug($"checkpoint failed: {e.Message}"); }
    }

    public async ValueTask DisposeAsync()
    {
        closing.Cancel();
        await Task.WhenAny(Task.WhenAll(Jobs.Select(j => j.Run).Append(ticker)), Task.Delay(8000)).ConfigureAwait(false);
        Save();
    }
}
