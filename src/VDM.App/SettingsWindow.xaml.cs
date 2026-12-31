/* File Name: SettingsWindow | Creator: VDM | Associated Files: ChangeList, EditFolderWindow, ChoiceWindow, DownloadQueue, Settings | Exposed Vars: None | Exposed Funcs: None | Desc: Every setting, with a list of pending changes underneath. Nothing is real until Apply. */
using System.Globalization;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using VDM.Engine;

namespace VDM.App;

public sealed class FolderNode(SaveFolder folder, IEnumerable<FolderNode> subs)
{
    public SaveFolder Folder => folder;

    public List<FolderNode> Subs { get; } = [.. subs];

    public bool Open { get; set; }

    public bool Picked { get; set; }

    public Thickness Indent => new(folder.ParentId == null ? 14 : 44, 0, 8, 0);

    public string Detail => string.Join("  ", folder.Types.Select(t => "." + t).Prepend(folder.Path ?? "").Where(t => t != ""));
}

public sealed record LogRow(DateTime Date, string Name, string Url, string Detail);

public partial class SettingsWindow : GlassWindow
{
    const double Mega = 1024 * 1024;
    static readonly string[] KeyNames = ["Alt", "Ctrl", "Shift", "Insert", "Delete"];
    readonly DownloadQueue queue;
    readonly ChangeList changes;
    readonly List<LogRow> log;
    readonly FrameworkElement[] tabs;
    bool filling = true; // our own edits don't count

    public SettingsWindow(DownloadQueue queue)
    {
        InitializeComponent();
        (this.queue, changes) = (queue, new ChangeList(queue));
        tabs = [DownloadsTab, LocationsTab, OrganizationTab, BrowserTab, LogTab];
        ForceKeys.ItemsSource = SkipKeys.ItemsSource = KeyNames;
        log = [.. queue.Log.Read().Select(e => new LogRow(e.Date, e.Name, e.Url, $"{e.Result}  |  {Toolbox.Size(e.Size)}{(e.Destination == null ? "" : $"  |  {e.Destination}")}"))];

        Changes.ItemsSource = changes.Items;
        CardNote.Text = $"0 is full speed. {CardSpeed()}";
        Tabs_Changed(this, null);
        Fill();
        Search_Changed(this, null);
    }

    SaveFolder? Picked => (Tree.SelectedItem as FolderNode)?.Folder;

    static string CardSpeed()
    {
        var card = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) && n.GetIPProperties().GatewayAddresses.Count > 0).MaxBy(n => n.Speed);

        return card is { Speed: > 0 } ? $"Your network card last reported {card.Speed / 1e6:N0} Mbps, or about {Toolbox.Speed(card.Speed / 8.0)}." : "";
    }

    static void Write(TextBox box, string text) { if (!box.IsKeyboardFocused) box.Text = text; } // never fight the typist

    void Fill()
    {
        var draft = changes.Draft;

        filling = true;
        Write(Streams, draft.Streams.ToString());
        Write(Files, draft.FilesAtOnce.ToString());
        Write(Limit, (draft.SpeedLimit / Mega).ToString("0.##"));
        Subs.IsChecked = draft.SubFolders;
        Append.IsChecked = draft.Duplicates switch { DuplicateRule.Append => true, DuplicateRule.Replace => false, _ => null }; // in: rule, out: tick or dash
        AppendNote.Text = draft.Duplicates switch { DuplicateRule.Append => "Keeps every copy: File, File(2), File(3).", DuplicateRule.Replace => "The new file replaces the old one, which goes to the Recycle Bin.", _ => "Not decided yet. VDM asks the first time a name repeats." }; // in: rule, out: what it does
        AskAgain.Visibility = draft.Duplicates == DuplicateRule.Ask ? Visibility.Collapsed : Visibility.Visible;
        (Takeover.IsChecked, Sembler.IsChecked) = (draft.Takeover, draft.Queuesembler);
        (ForceKeys.SelectedItem, SkipKeys.SelectedItem) = (draft.ForceKey, draft.SkipKey);
        RootPath.Text = draft.Root ?? Native.DownloadsFolder();
        NoChanges.Visibility = changes.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        FillTree(draft.Locations);
        filling = false;
    }

    void FillTree(SaveLocations all)
    {
        var open = (Tree.ItemsSource as List<FolderNode> ?? []).Where(n => n.Open).Select(n => n.Folder.Id).ToHashSet();
        string? pick = Picked?.Id;

        FolderNode Node(SaveFolder f) => new(f, all.Folders.Where(s => s.ParentId == f.Id).Select(Node)) { Open = open.Contains(f.Id), Picked = f.Id == pick };

        Tree.ItemsSource = all.Folders.Where(f => f.ParentId == null).Select(Node).ToList();
        Tree_Changed(this, null);
    }

    void Tabs_Changed(object sender, SelectionChangedEventArgs? e)
    {
        if (tabs != null) for (int i = 0; i < tabs.Length; i++) tabs[i].Visibility = i == Tabs.SelectedIndex ? Visibility.Visible : Visibility.Collapsed; // in: each tab, out: one showing
    }

    void Number(TextBox box, int most, Action<int> set)
    {
        if (filling || !int.TryParse(box.Text, out int n) || n < 1 || n > most) return; // half typed numbers wait
        set(n);
        Fill();
    }

    void Streams_Changed(object sender, TextChangedEventArgs e) => Number(Streams, 32, n => changes.Set("Streams per file", s => s.Streams, (s, v) => s.Streams = v, n, v => $"{v}"));

    void Files_Changed(object sender, TextChangedEventArgs e) => Number(Files, 20, n => changes.Set("Files at once", s => s.FilesAtOnce, (s, v) => s.FilesAtOnce = v, n, v => $"{v}"));

    void Limit_Changed(object sender, TextChangedEventArgs e)
    {
        if (filling || !double.TryParse(Limit.Text, NumberStyles.AllowDecimalPoint, CultureInfo.CurrentCulture, out double mb) || mb > 100000) return;
        changes.Set("Download speed limit", s => s.SpeedLimit, (s, v) => s.SpeedLimit = v, (long)(mb * Mega), v => v == 0 ? "full speed" : Toolbox.Speed(v));
        Fill();
    }

    void Subs_Click(object sender, RoutedEventArgs e) { if (filling) return; changes.Set("Sub-folders", s => s.SubFolders, (s, v) => s.SubFolders = v, !changes.Draft.SubFolders, OnOff); Fill(); }

    void Append_Click(object sender, RoutedEventArgs e)
    {
        if (!filling) Repeat(changes.Draft.Duplicates == DuplicateRule.Append ? DuplicateRule.Replace : DuplicateRule.Append);
    }

    void AskAgain_Click(object sender, RoutedEventArgs e) => Repeat(DuplicateRule.Ask);

    void Repeat(DuplicateRule rule)
    {
        changes.Set("Duplicates", s => s.Duplicates, (s, v) => s.Duplicates = v, rule, v => v switch { DuplicateRule.Append => "keep every copy", DuplicateRule.Replace => "replace the old file", _ => "ask me" }); // in: rule, out: plain words
        Fill();
    }

    static string OnOff(bool on) => on ? "on" : "off";

    void Takeover_Click(object sender, RoutedEventArgs e) { if (filling) return; changes.Set("Browser takeover", s => s.Takeover, (s, v) => s.Takeover = v, !changes.Draft.Takeover, OnOff); Fill(); }

    void Sembler_Click(object sender, RoutedEventArgs e) { if (filling) return; changes.Set("Queuesembler", s => s.Queuesembler, (s, v) => s.Queuesembler = v, !changes.Draft.Queuesembler, OnOff); Fill(); }

    void PickKeys(string force, string skip)
    {
        if (filling) return;
        changes.Set("Send to VDM key", s => s.ForceKey, (s, v) => s.ForceKey = v, force, v => v);
        changes.Set("Skip VDM key", s => s.SkipKey, (s, v) => s.SkipKey = v, skip, v => v);
        Fill();
    }

    // same key twice means they trade places
    void ForceKey_Changed(object sender, SelectionChangedEventArgs e) { if (ForceKeys.SelectedItem is string pick) PickKeys(pick, pick == changes.Draft.SkipKey ? changes.Draft.ForceKey : changes.Draft.SkipKey); }

    void SkipKey_Changed(object sender, SelectionChangedEventArgs e) { if (SkipKeys.SelectedItem is string pick) PickKeys(pick == changes.Draft.ForceKey ? changes.Draft.SkipKey : changes.Draft.ForceKey, pick); }

    void Extension_Click(object sender, RoutedEventArgs e) => new ExtensionWindow { Owner = this }.ShowDialog();

    void Root_Click(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFolderDialog { Title = "Pick the download folder", InitialDirectory = RootPath.Text };

        if (picker.ShowDialog(this) != true) return;
        string? pick = picker.FolderName.Equals(Native.DownloadsFolder(), StringComparison.OrdinalIgnoreCase) ? null : picker.FolderName;
        changes.Set("Download folder", s => s.Root, (s, v) => s.Root = v, pick, v => v ?? "Downloads");
        Fill();
    }

    void Tree_Changed(object sender, RoutedPropertyChangedEventArgs<object>? e) => AddSub.IsEnabled = EditFolder.IsEnabled = RemoveFolder.IsEnabled = Picked != null;

    void PutFolder(SaveFolder folder, string title, Func<SaveFolder, string> say)
    {
        var window = new EditFolderWindow(changes.Draft.Locations, folder, title) { Owner = this };

        if (window.ShowDialog() != true) return;
        var (was, now, fresh) = (Toolbox.Clone(folder), window.Folder, IsNew(folder));
        string? under = folder.ParentId is { } home && queue.Peek().Locations.Find(home) == null ? home : null;

        changes.PutLast(new Change(folder.Id, say(now), s => s.Locations.Amend(was, now, fresh), under));
        if (Tree.ItemsSource is List<FolderNode> nodes && nodes.Find(n => n.Folder.Id == folder.ParentId) is { } parent) parent.Open = true; // show the new arrival
        Fill();
    }

    void AddFolder_Click(object sender, RoutedEventArgs e) => PutFolder(new SaveFolder(), "Add folder", f => $"Added folder {f.Name}");

    void AddSub_Click(object sender, RoutedEventArgs e)
    {
        var home = changes.Draft.Locations.Find(Picked!.ParentId) ?? Picked;

        PutFolder(new SaveFolder { ParentId = home.Id }, $"Add sub-folder to {home.Name}", f => $"Added sub-folder {f.Name} to {home.Name}");
    }

    bool IsNew(SaveFolder folder) => queue.Peek().Locations.Find(folder.Id) == null;

    void EditFolder_Click(object sender, RoutedEventArgs e)
    {
        var folder = Picked!;
        string label = changes.Draft.Locations.LabelOf(folder);

        PutFolder(folder, $"Edit {folder.Name}", f => IsNew(f) ? $"Added {changes.Draft.Locations.LabelOf(f)}" : $"Changed {label}");
    }

    void RemoveFolder_Click(object sender, RoutedEventArgs e)
    {
        var folder = Picked!;

        if (IsNew(folder)) changes.Drop(folder.Id); // never existed, never mind
        else changes.Put(new Change(folder.Id, $"Removed {changes.Draft.Locations.LabelOf(folder)} from Save Locations", s => s.Locations.Remove(folder.Id)));
        Fill();
    }

    void Search_Changed(object sender, TextChangedEventArgs? e)
    {
        var found = log.Where(r => $"{r.Name} {r.Url} {r.Detail}".Contains(Search.Text.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();

        Entries.ItemsSource = found;
        LogEmpty.Text = found.Count > 0 ? "" : log.Count > 0 ? "Nothing matches." : "No downloads yet.";
    }

    void ClearLog_Click(object sender, RoutedEventArgs e) { changes.Put(new Change("log", "Clear the download log", _ => true)); Fill(); }

    void Undo_Click(object sender, RoutedEventArgs e) { changes.Drop(((Change)((Button)sender).DataContext).Key); Fill(); }

    void Cancel_Click(object sender, RoutedEventArgs e) => Close();

    void Apply_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            changes.Commit();
            if (changes.Items.Any(c => c.Key == "log")) queue.Log.Clear();
            Close();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { ChoiceWindow.Tell(this, "Not saved", $"Windows wouldn't save the settings. {error.Message}"); }
    }
}
