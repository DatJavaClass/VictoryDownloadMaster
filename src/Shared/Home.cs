/* File Name: Home | Creator: VDM | Associated Files: BrowserTie, VDM.Setup, VDM.Repair | Exposed Vars: Folder, Shortcut, Uninstaller, Receipt | Exposed Funcs: Quit, Patient, Installed, Sweep | Desc: Where an installed VDM lives, how to close it politely, and how to remove exactly what was installed. */
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading;

namespace VDM.Shared;

static class Home
{
    public const string Uninstaller = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\VictoryDownloadMaster";

    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Victory Download Master");

    public static string Shortcut => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Victory Download Master.lnk");

    public static string Receipt => Path.Combine(Folder, "installed.txt"); // every file we put there

    static NamedPipeClientStream Call()
    {
        var pipe = new NamedPipeClientStream(".", BrowserTie.PipeFor(BrowserTie.DataFolder), PipeDirection.InOut);

        try { pipe.Connect(700); return pipe; }
        catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException) { pipe.Dispose(); return null; }
    }

    static bool Ours(Process one)
    {
        try { return one.MainModule.FileName.StartsWith(Folder, StringComparison.OrdinalIgnoreCase); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { return false; } // someone else's
    }

    static bool Running() { using var pipe = Call(); return pipe != null || Process.GetProcessesByName("VDM").Any(Ours); }

    // VDM saves its queue before it goes
    public static void Quit()
    {
        byte[] ask = Encoding.UTF8.GetBytes("{\"do\":\"leave\",\"from\":\"Setup\"}");

        try
        {
            using var pipe = Call();
            if (pipe != null) { pipe.Write(BitConverter.GetBytes(ask.Length), 0, 4); pipe.Write(ask, 0, ask.Length); pipe.Flush(); pipe.ReadByte(); }
        }
        catch (IOException) { } // it left mid sentence

        for (int tries = 0; Running(); tries++) if (tries > 20) throw new IOException("VDM is still running. Right-click the dice in the tray, choose Exit, then try again."); else Thread.Sleep(500); // in: VDM up, out: gone
    }

    // the browser may hold a file briefly
    public static void Patient(Action work)
    {
        // in: first try, out: worked or gave up
        for (int tries = 0; ; tries++)
        {
            try { work(); return; }
            catch (Exception e) when ((e is IOException or UnauthorizedAccessException) && tries < 12) { Thread.Sleep(400); }
        }
    }

    public static string[] Installed() => File.Exists(Receipt) ? File.ReadAllLines(Receipt) : [];

    static string Inside(string name) => Path.GetFullPath(Path.Combine(Folder, name)) is var full && full.StartsWith(Folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ? full : null;

    // only what we installed, nothing else
    public static void Sweep(string[] names)
    {
        var files = names.Select(Inside).Where(f => f != null).ToList();

        foreach (string file in files) Patient(() => { if (File.Exists(file)) File.Delete(file); }); // in: each file, out: gone
        foreach (string dir in files.Select(Path.GetDirectoryName).SelectMany(d => new[] { d, Path.GetDirectoryName(d) }).Where(d => d.StartsWith(Folder)).Distinct().OrderByDescending(d => d.Length)) if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir); // in: deepest first, out: empty ones gone
    }
}
