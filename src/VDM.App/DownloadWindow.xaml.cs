/* File Name: DownloadWindow | Creator: VDM | Associated Files: PieChart, DownloadQueue, ChoiceWindow, Native | Exposed Vars: Job | Exposed Funcs: None | Desc: One download up close: data, a pie per stream, user info and the commands. Collapses when done. */
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using VDM.Engine;

namespace VDM.App;

public partial class DownloadWindow : GlassWindow
{
    readonly DownloadQueue queue;
    readonly DispatcherTimer clock;
    bool collapsed;

    public DownloadJob Job { get; }

    public DownloadWindow(DownloadQueue queue, DownloadJob job)
    {
        InitializeComponent();
        (this.queue, Job) = (queue, job);
        clock = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) => Refresh(), Dispatcher);
        Closed += (_, _) => clock.Stop();
        Refresh();
    }

    string StatusText() => Job.State switch
    {
        // in: job state, out: words for people
        JobState.Running => Job.Saving ? "Saving" : Job.Resumed ? "Resumed" : "Fresh",
        JobState.Waiting => "Downloaded, and waiting for your answer",
        JobState.Failed => $"Failed. {Job.Error}",
        _ => Job.State.ToString(),
    };

    string Spot()
    {
        string label = queue.LabelFor(Job);
        bool inside = !Path.IsPathRooted(label) && (Job.SavedPath ?? queue.FolderFor(Job)) != null;

        return inside ? $"{Path.GetFileName(queue.Root)} \\ {label}" : label;
    }

    void Refresh()
    {
        bool done = Job.State == JobState.Complete, running = Job.State == JobState.Running;

        if (!queue.Jobs.Contains(Job)) { Close(); return; }
        Title = FileTitle.Text = Job.Name;
        Link.Text = Job.Url;
        Ip.Text = Job.Ip ?? "Not available";
        Total.Text = Toolbox.Size(Job.Size);
        Pies.ItemsSource = Job.Parts.Select(p => p.Progress).ToArray();

        Eta.Text = done ? "Done" : running ? Toolbox.Eta(Job.Eta) : "Not running";
        Pace.Text = done ? $"{Toolbox.Speed(Job.Average)} average" : Toolbox.Speed(Job.Speed);
        OnDisk.Text = Toolbox.Size(Job.Done);
        Goal.Text = Spot();
        Status.Text = StatusText();

        PauseKey.Content = Job.State switch { JobState.Queued or JobState.Running => "Pause Download", JobState.Waiting => "Answer", _ => Job.MustRestart ? "Start Over" : "Resume Download" }; // in: state, out: next move
        CancelKey.Content = Job.Ended ? "Close" : "Cancel Download";
        PauseKey.IsEnabled = MoveKey.IsEnabled = !Job.Ended && !Job.Saving;

        if (done != collapsed) Collapse(done);
        DoneKeys.Visibility = done ? Visibility.Visible : Visibility.Collapsed;
        Commands.Visibility = done ? Visibility.Collapsed : Visibility.Visible;
    }

    void Collapse(bool done)
    {
        collapsed = done;
        DataPart.Visibility = done ? Visibility.Collapsed : Visibility.Visible;
        (MinWidth, Width, Height) = done ? (440, 500, 340) : (700, 740, 660);
    }

    void Pause_Click(object sender, RoutedEventArgs e)
    {
        if (Job.State is JobState.Queued or JobState.Running) queue.Pause(Job); else queue.Resume(Job);
        Refresh();
    }

    void Move_Click(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFolderDialog { Title = "Send this one download here" };

        if (picker.ShowDialog(this) == true && !queue.Relocate(Job, picker.FolderName)) ChoiceWindow.Tell(this, "Too late", $"{Job.Name} was already saved to {queue.LabelFor(Job)}.");
        Refresh();
    }

    async void Cancel_Click(object sender, RoutedEventArgs e)
    {
        if (Job.Ended) { Close(); return; }
        if (!ChoiceWindow.Confirm(this, "Cancel download", $"Cancel {Job.Name}?", "The part that was downloaded will be deleted. Pause keeps it for later.", "Cancel download", "Keep going")) return;

        await queue.Cancel(Job);
        Refresh();
    }

    void View_Click(object sender, RoutedEventArgs e) => Native.ShowInFolder(Job.SavedPath!);

    void Close_Click(object sender, RoutedEventArgs e) => Close();
}
