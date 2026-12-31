/* File Name: GlassWindow | Creator: VDM | Associated Files: Native, Theme, every window | Exposed Vars: None | Exposed Funcs: Front | Desc: The frosted glass base that every VDM window is built on. */
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace VDM.App;

public class GlassWindow : Window
{
    const int NcActivate = 0x86; // WM_NCACTIVATE
    static readonly bool Quiet = Environment.GetCommandLineArgs().Contains("--quiet"); // tests never grab focus

    public GlassWindow()
    {
        SetResourceReference(StyleProperty, typeof(GlassWindow));
        ShowActivated = !Quiet;
        CommandBindings.Add(new CommandBinding(SystemCommands.CloseWindowCommand, (_, _) => Close()));
        CommandBindings.Add(new CommandBinding(SystemCommands.MinimizeWindowCommand, (_, _) => SystemCommands.MinimizeWindow(this)));
        CommandBindings.Add(new CommandBinding(SystemCommands.MaximizeWindowCommand, (_, _) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized));
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        var source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);

        base.OnSourceInitialized(e);
        source.CompositionTarget.BackgroundColor = Colors.Transparent;
        source.AddHook(StayGlass);
        Background = Native.Glass(source.Handle) ? Brushes.Transparent : (Brush)FindResource("Solid"); // old Windows gets plain paint
    }

    public void Front()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        if (!Quiet) Activate();
    }

    static IntPtr StayGlass(IntPtr window, int message, IntPtr w, IntPtr l, ref bool handled)
    {
        if (message != NcActivate) return IntPtr.Zero;

        handled = true;
        return Native.DefWindowProc(window, message, 1, -1); // always active, so glass stays
    }
}
