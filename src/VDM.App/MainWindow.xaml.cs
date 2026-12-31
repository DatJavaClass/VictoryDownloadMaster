/* File Name: MainWindow | Creator: VDM | Associated Files: JobView, AddWindow, DownloadWindow, SettingsWindow, ReadMeWindow, App | Exposed Vars: None | Exposed Funcs: Details | Desc: The toolbar and the queue. Closing it leaves VDM running in the tray. */
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using VDM.Engine;

namespace VDM.App;

public partial class MainWindow : GlassWindow
{
    readonly ObservableCollection<JobView> rows = [];
    readonly DownloadQueue queue;
    JobView? held; // row under the finger
    Point grip;

    public MainWindow(DownloadQueue queue)
    {
        InitializeComponent();
        Title = $"Victory Download Master  {BrowserLink.Label}";
        this.queue = queue;
        Rows.ItemsSource = rows;
        new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) => Refresh(), Dispatcher).Start();
        Refresh();
    }

    void Refresh()
    {
        var jobs = queue.Jobs;
        int before = rows.Count;

        foreach (var gone in rows.Where(r => !jobs.Contains(r.Job)).ToList()) rows.Remove(gone); // in: removed jobs, out: rows match
        foreach (var job in jobs.Except(rows.Select(r => r.Job)).ToList()) rows.Add(new JobView(queue, job)); // in: new jobs, out: rows match
        var newest = rows.Count > before ? rows[^1] : null;
        Arrange(jobs);
        if (newest != null) Rows.ScrollIntoView(newest);
        if (IsVisible) foreach (var row in rows) row.Refresh(); // in: every row, out: repainted

        bool moving = jobs.Any(j => j.State is JobState.Queued or JobState.Running), stuck = jobs.Any(j => j.State == JobState.Paused);
        PauseKey.Content = !moving && stuck ? "Resume all" : "Pause all";
        PauseKey.IsEnabled = moving || stuck;
        ClearKey.IsEnabled = jobs.Any(j => !j.Active);
        Empty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    static int Rank(DownloadJob job) => job.Active ? 0 : job.InLine ? 1 : job.State == JobState.Failed ? 2 : 3; // stars, numbers, trouble, history

    void Arrange(DownloadJob[] jobs)
    {
        var sorted = jobs.OrderBy(Rank).ToArray();
        int place = 0;

        // in: each job in order, out: rows match
        for (int i = 0; i < sorted.Length; i++)
        {
            var row = rows.First(r => r.Job == sorted[i]);
            if (rows[i] != row) rows.Move(rows.IndexOf(row), i);
            row.Place = sorted[i].InLine ? ++place : 0;
        }
    }

    static JobView? RowAt(object spot) => (spot as FrameworkElement)?.DataContext as JobView;

    void Rows_Press(object sender, MouseButtonEventArgs e) => (held, grip) = (RowAt(e.OriginalSource), e.GetPosition(Rows));

    void Rows_Drag(object sender, MouseEventArgs e)
    {
        var moved = e.GetPosition(Rows) - grip;

        if (e.LeftButton != MouseButtonState.Pressed || held is not { Place: > 0 } || Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        DragDrop.DoDragDrop(Rows, new DataObject(typeof(JobView), held), DragDropEffects.Move);
        held = null;
        Aim(null);
    }

    void Aim(JobView? target) { foreach (var row in rows) { row.Drop = row != target || held == null || row == held ? 0 : row.Place > held.Place || row.Place == 0 && !row.Job.Active ? 1 : -1; row.Refresh(); } } // in: every row, out: one line drawn

    void Rows_DragOver(object sender, DragEventArgs e)
    {
        double y = e.GetPosition(Rows).Y;

        e.Effects = held != null && e.Data.GetDataPresent(typeof(JobView)) ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
        if (held == null) return;

        if (RowAt(e.OriginalSource) is { } row) Aim(row);
        if (y < 30) ScrollBar.LineUpCommand.Execute(null, (IInputElement)e.OriginalSource); else if (y > Rows.ActualHeight - 30) ScrollBar.LineDownCommand.Execute(null, (IInputElement)e.OriginalSource); // in: near an edge, out: list scrolls
    }

    void Rows_DragLeave(object sender, DragEventArgs e) => Aim(null);

    void Rows_Drop(object sender, DragEventArgs e)
    {
        if (held == null || RowAt(e.OriginalSource) is not { } target) return;
        queue.Move(held.Job, target.Place > 0 ? target.Place - 1 : target.Job.Active ? 0 : int.MaxValue); // stars mean first, history means last
        Refresh();
    }

    void Rows_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.System || e.SystemKey is not (Key.Up or Key.Down) || Rows.SelectedItem is not JobView { Place: > 0 } row) return;
        e.Handled = true;
        queue.Move(row.Job, Math.Max(0, row.Place - (e.SystemKey == Key.Up ? 2 : 0)));
        Refresh();
    }

    void PauseAll_Click(object sender, RoutedEventArgs e)
    {
        if (queue.Jobs.Any(j => j.State is JobState.Queued or JobState.Running)) queue.PauseAll(); else queue.ResumeAll();
        Refresh();
    }

    async void Clear_Click(object sender, RoutedEventArgs e)
    {
        var picks = queue.Jobs.Where(j => !j.Active).ToArray();
        int undone = picks.Count(j => !j.Ended);

        if (undone > 0 && !ChoiceWindow.Confirm(this, "Clear queue", undone == 1 ? "Clear 1 unfinished download?" : $"Clear {undone} unfinished downloads?", "Whatever they downloaded so far will be deleted. Active downloads keep going, and finished files stay where they are.", "Clear queue", "Keep them")) return;
        await queue.Clear(picks);
        Refresh();
    }

    public void Details(DownloadJob job) => (Application.Current.Windows.OfType<DownloadWindow>().FirstOrDefault(w => w.Job == job) ?? new DownloadWindow(queue, job)).Front();

    void Solo<T>(Func<T> make) where T : GlassWindow
    {
        var window = Application.Current.Windows.OfType<T>().FirstOrDefault() ?? make(); // one of each is plenty

        if (window.Owner == null) window.Owner = this;
        window.Front();
    }

    void Add_Click(object sender, RoutedEventArgs e) => new AddWindow(queue) { Owner = this }.ShowDialog();

    void Settings_Click(object sender, RoutedEventArgs e) => Solo(() => new SettingsWindow(queue));

    void Read_Click(object sender, RoutedEventArgs e) => Solo(() => new ReadMeWindow());

    void Front_Click(object sender, RoutedEventArgs e) { foreach (var window in Application.Current.Windows.OfType<DownloadWindow>().ToList()) Details(window.Job); } // in: each open window, out: all up front

    void Details_Click(object sender, RoutedEventArgs e) => Details(((JobView)((Button)sender).DataContext).Job);

    void Rows_Changed(object sender, SelectionChangedEventArgs e) => RemoveKey.IsEnabled = Rows.SelectedItem != null;

    void Rows_KeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Delete && RemoveKey.IsEnabled) Remove_Click(sender, e); }

    async void Remove_Click(object sender, RoutedEventArgs e)
    {
        var job = ((JobView)Rows.SelectedItem).Job;

        if (!job.Ended && (job.Done > 0 || job.State == JobState.Running) && !ChoiceWindow.Confirm(this, "Remove download", $"Remove {job.Name}?", "It isn't finished. The part that was downloaded will be deleted.", "Remove", "Keep it")) return;
        await queue.Remove(job);
        Refresh();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        e.Cancel = !App.Leaving; // the tray keeps it alive
        if (e.Cancel) { Hide(); App.HintTray(); }
    }
}
