/* File Name: AskFolderWindow | Creator: VDM | Associated Files: WindowsHost, SaveLocations | Exposed Vars: Answer | Exposed Funcs: None | Desc: Asks where an unknown file type goes, and keeps always and just once well apart. */
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using VDM.Engine;

namespace VDM.App;

public partial class AskFolderWindow : GlassWindow
{
    readonly Settings settings;
    readonly string type, root;
    string? path;

    public FolderPick? Answer { get; private set; }

    public AskFolderWindow(DownloadQueue queue, DownloadJob job, string type)
    {
        InitializeComponent();
        (settings, root, this.type) = (queue.Peek(), queue.Root, type);

        Question.Text = type == "" ? $"{job.Name} has no file type. Where should it go?" : $"VDM has no folder for .{type} files yet. Where should {job.Name} go?";
        AlwaysKey.Content = $"Always save .{type} files here";
        if (type == "") AlwaysKey.Visibility = Visibility.Collapsed; // nothing to remember
        Homes.ItemsSource = settings.Locations.Folders.Where(f => f.ParentId == null).ToList();
    }

    void Aim(string folder)
    {
        path = folder;
        Where.Text = $"Saves to {folder}";
        AlwaysKey.IsEnabled = OnceKey.IsEnabled = true;
    }

    void Homes_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (Homes.SelectedItem is not SaveFolder home) return;

        var trial = Toolbox.Clone(settings); // rehearse the rule, show the result
        if (type != "") trial.Locations.Assign(type, new FolderPick(home.Id, null, true), trial.SubFolders);
        Aim(trial.Locations.PathOf(trial.Locations.Resolve(type) ?? home, root, trial.SubFolders));
    }

    void Other_Click(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFolderDialog { Title = "Pick or create a folder", InitialDirectory = Directory.Exists(root) ? root : "" };

        if (picker.ShowDialog(this) != true) return;
        Homes.SelectedItem = null;
        Aim(picker.FolderName);
    }

    void Always_Click(object sender, RoutedEventArgs e) { Answer = new FolderPick((Homes.SelectedItem as SaveFolder)?.Id, path, true); Close(); }

    void Once_Click(object sender, RoutedEventArgs e) { Answer = new FolderPick(null, path, false); Close(); }
}
