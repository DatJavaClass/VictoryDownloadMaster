/* File Name: App | Creator: VDM | Associated Files: MainWindow, WindowsHost, DownloadQueue | Exposed Vars: Leaving | Exposed Funcs: HintTray | Desc: Starts VDM, keeps it to one copy, owns the tray icon and shuts down cleanly. */
using System.Windows;
using VDM.Engine;
using VDM.Shared;
using Tray = System.Windows.Forms;

namespace VDM.App;

public partial class App : Application
{
    static App Me => (App)Current;

    DownloadQueue? queue;
    MainWindow? main;
    Tray.NotifyIcon? tray;
    EventWaitHandle? knock;
    bool hinted;

    public static bool Leaving { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        int at = Array.IndexOf(e.Args, "--data"); // lets tests live elsewhere
        string data = at >= 0 && at + 1 < e.Args.Length ? Path.GetFullPath(e.Args[at + 1]) : BrowserTie.DataFolder, pipe = BrowserTie.PipeFor(data);
        bool hidden = e.Args.Contains("--tray"); // the browser woke us

        base.OnStartup(e);
        knock = new EventWaitHandle(false, EventResetMode.AutoReset, pipe + "-knock", out bool first);
        if (!first && (hidden || !Relieve(pipe))) { if (!hidden) knock.Set(); Shutdown(); return; } // already running, wake that one

        DispatcherUnhandledException += (_, fault) => { Toolbox.Debug(fault.Exception.ToString()); fault.Handled = true; new ChoiceWindow("Something went wrong", fault.Exception.Message, "Your downloads are still running.", "OK", null).Show(); };
        ThreadPool.RegisterWaitForSingleObject(knock, (_, _) => Dispatcher.InvokeAsync(() => main?.Front()), null, -1, false);

        var host = new WindowsHost();
        host.Queue = queue = new DownloadQueue(data, host);
        main = new MainWindow(queue);
        tray = MakeTray();
        _ = new BrowserLink(queue, pipe, Say, () => Dispatcher.InvokeAsync(main.Front), () => Dispatcher.InvokeAsync(Leave));
        Tie(data);
        if (!hidden) main.Front();
        if (e.Args.Contains("--extension")) new ExtensionWindow().Front(); // fresh installs start here
    }

    static void Tie(string data)
    {
        string messenger = Path.Combine(AppContext.BaseDirectory, "VDM Link.exe");

        try { if (File.Exists(messenger) && !BrowserTie.HandedBack) BrowserTie.Connect(messenger, data); } // moved folders heal here
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { Toolbox.Debug($"browsers not linked: {e.Message}"); }
    }

    void Say(string title, string words) => Dispatcher.InvokeAsync(() => { if (main is { IsActive: false }) tray?.ShowBalloonTip(3000, title, words, Tray.ToolTipIcon.None); });

    // a different version steps aside for this one
    bool Relieve(string pipe)
    {
        if (BrowserLink.Ask(pipe, "hello") is not { } old || old["version"]?.GetValue<string>() == BrowserLink.Mine) return false;

        if (BrowserLink.Ask(pipe, "leave")?["ok"]?.GetValue<bool>() != true)
        {
            new ChoiceWindow("Another VDM is still running", "Right-click the dice in the tray and choose Exit.", "Then start this one again.", "OK", null).ShowDialog();
            return false;
        }

        // in: old one packing up, out: its name is free
        for (int tries = 0; tries < 60; tries++)
        {
            knock!.Dispose();
            Thread.Sleep(200);
            knock = new EventWaitHandle(false, EventResetMode.AutoReset, pipe + "-knock", out bool free);
            if (free) return true;
        }

        return false;
    }

    Tray.NotifyIcon MakeTray()
    {
        var icon = new Tray.NotifyIcon { Text = $"VDM {BrowserLink.Label}", Icon = new System.Drawing.Icon(GetResourceStream(new Uri("Assets/VDM.ico", UriKind.Relative)).Stream, Tray.SystemInformation.SmallIconSize), ContextMenuStrip = new Tray.ContextMenuStrip(), Visible = true };

        icon.ContextMenuStrip.Items.Add("Open VDM", null, (_, _) => main!.Front());
        icon.ContextMenuStrip.Items.Add("Exit", null, (_, _) => Leave());
        icon.MouseClick += (_, click) => { if (click.Button == Tray.MouseButtons.Left) main!.Front(); };
        return icon;
    }

    public static void HintTray()
    {
        if (!Me.hinted) Me.tray?.ShowBalloonTip(4000, "VDM is still running", "Downloads carry on. Right-click the dice to exit.", Tray.ToolTipIcon.None);
        Me.hinted = true;
    }

    async void Leave()
    {
        Leaving = true;
        tray!.Visible = false;
        foreach (Window window in Windows.Cast<Window>().ToList()) window.Hide(); // in: every window, out: none visible
        await queue!.DisposeAsync(); // partial files get flushed
        Shutdown();
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        base.OnSessionEnding(e);
        queue?.DisposeAsync().AsTask().Wait(4000); // Windows is not patient
    }
}
