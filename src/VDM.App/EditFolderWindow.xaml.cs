/* File Name: EditFolderWindow | Creator: VDM | Associated Files: SettingsWindow, SaveLocations | Exposed Vars: Folder | Exposed Funcs: None | Desc: Adds or edits one save folder: its name, file types and location. */
using System.Windows;
using Microsoft.Win32;
using VDM.Engine;

namespace VDM.App;

public partial class EditFolderWindow : GlassWindow
{
    readonly SaveLocations all;

    public SaveFolder Folder { get; }

    public EditFolderWindow(SaveLocations all, SaveFolder folder, string title)
    {
        InitializeComponent();
        (this.all, Folder, Title) = (all, Toolbox.Clone(folder), title);

        (Label.Text, Types.Text, Spot.Text) = (folder.Name, string.Join(", ", folder.Types), folder.Path ?? "");
        Hint.Text = folder.ParentId != null ? "Separate them with commas. Blank uses the name, so MD catches .md files." : "Separate them with commas. Types listed here skip the sub-folders.";
        if (folder.ParentId != null) Place.Visibility = Visibility.Collapsed; // subs live with their parent
        Loaded += (_, _) => { Label.Focus(); Label.SelectAll(); };
    }

    void Browse_Click(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFolderDialog { Title = "Pick or create a folder" };

        if (picker.ShowDialog(this) == true) Spot.Text = picker.FolderName;
    }

    string? Problem()
    {
        string name = Label.Text.Trim(), spot = Spot.Text.Trim();

        if (name == "" || name != Toolbox.SafeName(name)) return "Windows can't use that name for a folder.";
        if (all.Folders.Any(f => f.Id != Folder.Id && f.ParentId == Folder.ParentId && f.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) return "There is already a folder with that name here.";
        if (spot != "" && !Path.IsPathFullyQualified(spot)) return "The location needs a full path, like D:\\Files.";
        return null;
    }

    void Ok_Click(object sender, RoutedEventArgs e)
    {
        Trouble.Text = Problem() ?? "";
        if (Trouble.Text != "") return;

        (Folder.Name, Folder.Types, Folder.Path) = (Label.Text.Trim(), SaveLocations.CleanTypes(Types.Text), Spot.Text.Trim() is { Length: > 0 } spot ? spot : null);
        if (Folder.ParentId != null && Folder.Types.Count == 0 && !Folder.Name.Contains(' ')) Folder.Types = SaveLocations.CleanTypes(Folder.Name);
        DialogResult = true;
    }
}
