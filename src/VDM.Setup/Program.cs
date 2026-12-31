/* File Name: Program | Creator: VDM | Associated Files: Home, Look, BrowserTie | Exposed Vars: None | Exposed Funcs: None | Desc: The installer. Puts VDM in your own programs folder, no administrator needed, then opens VDM's walkthrough for the browser extension. */
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using VDM.Shared;

namespace VDM.Setup;

static class Program
{
    static readonly string Label = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>().InformationalVersion;

    static void Unpack()
    {
        using ZipArchive cargo = new(Assembly.GetExecutingAssembly().GetManifestResourceStream("cargo.zip"));
        var files = cargo.Entries.Where(e => e.Name != "").ToList();
        string[] old = Home.Installed(), names = files.Select(e => e.FullName.Replace('/', '\\')).ToArray();

        Directory.CreateDirectory(Home.Folder);
        File.WriteAllLines(Home.Receipt, old.Union(names)); // half done still uninstalls

        // in: each packed file, out: on disk
        for (int n = 0; n < files.Count; n++)
        {
            var (file, to) = (files[n], Path.Combine(Home.Folder, names[n]));
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            Home.Patient(() => file.ExtractToFile(to, true));
        }

        Home.Sweep(old.Except(names, StringComparer.OrdinalIgnoreCase).ToArray()); // leftovers of older versions
        File.WriteAllLines(Home.Receipt, names);
    }

    static void Register()
    {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")), link = shell.CreateShortcut(Home.Shortcut);
        string app = Path.Combine(Home.Folder, "VDM.exe"), repair = Path.Combine(Home.Folder, "VDM Repair.exe");

        link.TargetPath = app;
        link.WorkingDirectory = Home.Folder;
        link.Save();

        using var key = Registry.CurrentUser.CreateSubKey(Home.Uninstaller);
        foreach (var (name, value) in new[] { ("DisplayName", "Victory Download Master"), ("DisplayVersion", Label), ("Publisher", "DatJavaClass"), ("DisplayIcon", app), ("InstallLocation", Home.Folder), ("URLInfoAbout", "https://github.com/DatJavaClass/VictoryDownloadMaster"), ("UninstallString", $"\"{repair}\" --uninstall"), ("ModifyPath", $"\"{repair}\"") }) key.SetValue(name, value); // in: each detail, out: Windows knows
        key.SetValue("NoRepair", 1);
        key.SetValue("EstimatedSize", (int)(Home.Installed().Select(f => new FileInfo(Path.Combine(Home.Folder, f))).Where(f => f.Exists).Sum(f => f.Length) / 1024));
    }

    static void Install()
    {
        Home.Quit();
        Unpack();
        BrowserTie.HandedBack = false; // a fresh start links again
        Register();
        Process.Start(new ProcessStartInfo(Path.Combine(Home.Folder, "VDM.exe"), "--extension") { WorkingDirectory = Home.Folder, UseShellExecute = false });
    }

    [STAThread]
    static void Main(string[] args)
    {
        if (args.Contains("--quiet")) { Install(); return; }

        TextBlock result = Look.Line("", 14);
        WrapPanel keys = new();

        async void Go()
        {
            keys.IsEnabled = false;
            result.Text = "Installing...";
            try { await Task.Run(Install); Application.Current.Shutdown(); }
            catch (Exception e) { result.Text = e.Message; keys.IsEnabled = true; } // shown, so you can retry
        }

        keys.Children.Add(Look.Key(File.Exists(Home.Receipt) ? "Update" : "Install", Look.Teal, Go));
        keys.Children.Add(Look.Key("Cancel", Look.Grey, () => Application.Current.Shutdown()));

        StackPanel body = new() { Children = { Look.Line("Victory Download Master", 20), Look.Line(Label, 15), Look.Line($"VDM goes in {Home.Folder}. It's only for your Windows account, so no administrator is needed. Settings and downloads you already have stay as they are.", 14), Look.Line("After this, VDM walks you through adding its extension to your browser.", 14), keys, result } };
        new Application().Run(Look.Frame("VDM Setup", body));
    }
}
