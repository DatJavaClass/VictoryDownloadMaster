/* File Name: ExtensionWindow | Creator: VDM | Associated Files: App, BrowserLink, SettingsWindow | Exposed Vars: None | Exposed Funcs: None | Desc: Walks the user through loading the browser extension by hand, and says so the moment it connects. */
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;

namespace VDM.App;

public partial class ExtensionWindow : GlassWindow
{
    const string Guide = "https://github.com/DatJavaClass/VictoryDownloadMaster#adding-the-extension"; // the one copy to update

    public ExtensionWindow()
    {
        InitializeComponent();
        Show(BrowserLink.Extension);
        BrowserLink.Heard += Show;
        Closed += (_, _) => BrowserLink.Heard -= Show;
    }

    static string Folder => Path.Combine(AppContext.BaseDirectory, "Chrome Extension");

    void Show(string? version) => Dispatcher.InvokeAsync(() =>
    {
        bool here = version == BrowserLink.Mine;

        State.Text = !Directory.Exists(Folder) ? "The Chrome Extension folder is missing. It should sit next to VDM.exe." : here ? "Connected. Your downloads go to VDM now." : version == null ? "Waiting for the extension..." : "Your browser has a different version of the extension. Press its reload arrow, or remove it and load this folder.";
        DoneKey.Content = here ? "Done" : "Later";
    });

    void Copy(Button key, string text)
    {
        try { Clipboard.SetText(text); key.Content = "Copied"; }
        catch (System.Runtime.InteropServices.COMException) { State.Text = $"The clipboard is busy. Type this instead: {text}"; }
    }

    void Page_Click(object sender, RoutedEventArgs e) => Copy(CopyPage, "chrome://extensions");

    void Folder_Click(object sender, RoutedEventArgs e) => Copy(CopyFolder, Folder);

    void Guide_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(Guide) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception) { State.Text = $"No browser would open. The guide is at {Guide}"; }
    }

    void Done_Click(object sender, RoutedEventArgs e) => Close();
}
