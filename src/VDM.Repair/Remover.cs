/* File Name: Remover | Creator: VDM | Associated Files: Program, Home, BrowserTie, Look | Exposed Vars: None | Exposed Funcs: Hop, Ask | Desc: The uninstaller. Hands downloads back to the browsers first, then removes only what Setup put there. */
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using VDM.Shared;

namespace VDM.Repair;

static class Remover
{
    static readonly string[] Kept = ["settings.json", "jobs.json", "log.jsonl"];

    static string Self => Process.GetCurrentProcess().MainModule.FileName;

    // a program can't delete itself
    public static bool Hop(string[] args)
    {
        if (!Self.StartsWith(Home.Folder, StringComparison.OrdinalIgnoreCase)) return false;

        string away = Path.Combine(Path.GetTempPath(), $"VDM Uninstall {Guid.NewGuid():N}.exe");
        File.Copy(Self, away);
        Process.Start(new ProcessStartInfo(away, string.Join(" ", args)) { UseShellExecute = false, WorkingDirectory = Path.GetTempPath() });

        return true;
    }

    static void Remove(bool everything)
    {
        string data = BrowserTie.DataFolder;

        Home.Quit();
        BrowserTie.Disconnect(); // browsers get their downloads back
        Home.Sweep([.. Home.Installed(), "installed.txt"]);
        File.Delete(Home.Shortcut);
        Registry.CurrentUser.DeleteSubKeyTree(Home.Uninstaller, false);
        Registry.CurrentUser.DeleteSubKeyTree(@"Software\VDM", false);

        if (!Directory.Exists(data)) return;
        File.Delete(Path.Combine(data, "browser link.json"));
        if (everything) foreach (string file in Directory.GetFiles(data).Where(f => Kept.Any(k => Path.GetFileName(f).StartsWith(k, StringComparison.OrdinalIgnoreCase)))) File.Delete(file); // in: VDM's own files, out: gone
        if (!Directory.EnumerateFileSystemEntries(data).Any()) Directory.Delete(data);
    }

    // waits for us to close, then tidies
    static void Vanish()
    {
        if (Path.GetFileName(Self).StartsWith("VDM Uninstall ")) Process.Start(new ProcessStartInfo("cmd.exe", $"/c ping -n 3 127.0.0.1 >nul & del \"{Self}\"") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath() });
    }

    public static void Ask(string[] args)
    {
        if (args.Contains("--quiet")) { Remove(args.Contains("--everything")); Vanish(); return; }

        TextBlock result = Look.Line("", 14);
        WrapPanel keys = new();
        CheckBox all = new() { Content = "Also delete my settings, queue and download log", Foreground = Look.Paint("#F4F8FA"), FontSize = 14, Margin = new Thickness(0, 0, 0, 18) };

        async void Go()
        {
            bool everything = all.IsChecked == true;

            keys.IsEnabled = all.IsEnabled = false;
            result.Text = "Removing VDM...";
            try
            {
                await Task.Run(() => Remove(everything));
                keys.Children.Clear();
                keys.Children.Add(Look.Key("Close", Look.Grey, () => Application.Current.Shutdown()));
                result.Text = "VDM is gone, and your browser does its own downloading again.\n\nOne thing is left for you: open chrome://extensions and press Remove on Victory Download Master. Chrome won't let a program do that.";
            }
            catch (Exception e) { result.Text = e.Message; all.IsEnabled = true; } // shown, so you can retry
            keys.IsEnabled = true;
        }

        keys.Children.Add(Look.Key("Uninstall", Look.Teal, Go));
        keys.Children.Add(Look.Key("Cancel", Look.Grey, () => Application.Current.Shutdown()));

        StackPanel body = new() { Children = { Look.Line("Uninstall VDM?", 20), Look.Line("Your downloads go back to the browser. Files you already downloaded stay where they are.", 14), all, keys, result } };
        new Application().Run(Look.Frame("Uninstall VDM", body));
        Vanish();
    }
}
