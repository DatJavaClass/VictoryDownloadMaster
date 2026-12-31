/* File Name: Program | Creator: VDM | Associated Files: BrowserTie, Look, Remover | Exposed Vars: None | Exposed Funcs: None | Desc: VDM Repair. Rebuilds the links between VDM and the browsers, or hands every download back to them. Starts the uninstaller too. */
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using VDM.Shared;

namespace VDM.Repair;

static class Program
{
    static readonly TextBlock State = Look.Line("", 15), Result = Look.Line("", 14);

    static void Refresh() => State.Text = string.Join("\n", BrowserTie.Browsers.Select(b => $"{b.Split('\\').Last()}: {(BrowserTie.Tied(b) ? "linked to VDM" : "not linked")}"));

    static void Try(Func<string> work)
    {
        try { Result.Text = work(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { Result.Text = $"Windows said no. {e.Message}"; }
        Refresh();
    }

    static string Reconnect()
    {
        string messenger = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "VDM Link.exe");

        if (!File.Exists(messenger)) return "VDM Link.exe is missing. Put VDM Repair back in the same folder as VDM, then try again.";
        BrowserTie.Connect(messenger, BrowserTie.DataFolder);
        BrowserTie.HandedBack = false;

        return "Done. New downloads go to VDM again, as long as the extension is on.";
    }

    static string HandBack()
    {
        BrowserTie.Disconnect();
        BrowserTie.HandedBack = true; // or VDM relinks on start

        return "Done. Your browsers keep their own downloads now. Reconnect brings VDM back.";
    }

    [STAThread]
    static void Main(string[] args)
    {
        if (args.Contains("--uninstall")) { if (!Remover.Hop(args)) Remover.Ask(args); return; }

        WrapPanel keys = new() { Children = { Look.Key("Reconnect", Look.Teal, () => Try(Reconnect)), Look.Key("Hand back", Look.Grey, () => Try(HandBack)) } };
        StackPanel body = new() { Children = { Look.Line("Browser links", 18), State, keys, Look.Line("Reconnect rebuilds the link between VDM and each browser. Hand back removes every link, so the browsers do their own downloading.", 14), Result } };

        Refresh();
        new Application().Run(Look.Frame("VDM Repair", body));
    }
}
