/* File Name: JobView | Creator: VDM | Associated Files: MainWindow, DownloadWindow, DownloadQueue | Exposed Vars: Job, Place, Mark, Drop, Name, Folder, Percent, Status | Exposed Funcs: Refresh | Desc: Turns a download into the words and numbers the windows show. */
using System.ComponentModel;
using System.Windows;
using VDM.Engine;

namespace VDM.App;

public sealed class JobView(DownloadQueue queue, DownloadJob job) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public DownloadJob Job => job;

    public int Place { get; set; } // 1 is next, 0 is nowhere

    public int Drop { get; set; } // -1 line above, 1 line below

    public string Mark => job.Active ? "\uE735" : Place > 0 ? $"{Place}" : "";

    public string MarkHint => job.Active ? "Active" : Place > 0 ? "Drag to change its place, or press Alt and an arrow key" : "";

    public Thickness Edge => new(0, Drop < 0 ? 2 : 0, 0, Drop > 0 ? 2 : 0);

    public string Name => job.Name;

    public string Folder => job.InBrowser ? "Your browser is fetching this one" : queue.LabelFor(job);

    public double Progress => job.Progress;

    public string Percent => job.Size > 0 || job.Transferred ? $"{Math.Floor(job.Progress * 100)}%" : job.Done > 0 ? Toolbox.Size(job.Done) : "";

    public Visibility Bar => job.State is JobState.Queued or JobState.Cancelled or JobState.Complete && job.Done == 0 || job.State == JobState.Cancelled ? Visibility.Hidden : Visibility.Visible;

    public string Status => job switch
    {
        // in: job state, out: words for people
        { Saving: true } => "Saving",
        { State: JobState.Running } => Toolbox.Speed(job.Speed),
        { State: JobState.Waiting } => "Needs an answer",
        { State: JobState.Paused, InBrowser: true } => "Paused in browser",
        _ => job.State.ToString(),
    };

    public string? Trouble => job.Error;

    public void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null)); // null means everything
}
