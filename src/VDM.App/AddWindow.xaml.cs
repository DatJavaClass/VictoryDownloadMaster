/* File Name: AddWindow | Creator: VDM | Associated Files: MainWindow, DownloadQueue | Exposed Vars: None | Exposed Funcs: None | Desc: Adds one or many links by hand, with an optional one-time destination. */
using System.Windows;
using Microsoft.Win32;
using VDM.Engine;

namespace VDM.App;

public partial class AddWindow : GlassWindow
{
    readonly DownloadQueue queue;
    string? folder; // null sorts as usual

    public AddWindow(DownloadQueue queue)
    {
        InitializeComponent();
        this.queue = queue;

        try { if (Clipboard.GetText().Trim() is var text && text.StartsWith("http") && !text.Contains(' ')) Links.Text = text; }
        catch (System.Runtime.InteropServices.COMException) { } // clipboard is busy, no loss
        Loaded += (_, _) => { Links.Focus(); Links.SelectAll(); };
    }

    void Else_Click(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFolderDialog { Title = "Save here, this time only" };

        if (picker.ShowDialog(this) != true) return;
        folder = picker.FolderName;
        Where.Text = $"Saves to {folder}, this time only.";
    }

    void Go_Click(object sender, RoutedEventArgs e)
    {
        var bad = new List<string>();

        // in: each line, out: added or bad
        foreach (string link in Links.Text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            try { queue.Add(link, folder); }
            catch (ArgumentException) { bad.Add(link); }
        }

        if (bad.Count == 0 && Links.Text.Trim() != "") { Close(); return; }
        Links.Text = string.Join(Environment.NewLine, bad);
        Where.Text = "That is not a web link. It should start with http:// or https://.";
    }
}
