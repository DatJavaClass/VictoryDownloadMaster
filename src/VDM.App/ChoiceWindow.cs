/* File Name: ChoiceWindow | Creator: VDM | Associated Files: WindowsHost, MainWindow, DownloadWindow, SettingsWindow | Exposed Vars: Answer | Exposed Funcs: Confirm, Tell | Desc: One small glass window for every yes or no question and every notice. */
using System.Windows;
using System.Windows.Controls;

namespace VDM.App;

public sealed class ChoiceWindow : GlassWindow
{
    public bool? Answer { get; private set; } // null is closed without choosing

    public ChoiceWindow(string title, string question, string? detail, string yes, string? no)
    {
        StackPanel keys = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 24, 0, 0) }, body = new() { Margin = new Thickness(28, 12, 28, 26) };

        (Title, Width, SizeToContent, ResizeMode) = (title, 520, SizeToContent.Height, ResizeMode.NoResize);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        body.Children.Add(new TextBlock { Text = question, FontSize = 16, TextWrapping = TextWrapping.Wrap });
        if (detail != null) body.Children.Add(new TextBlock { Text = detail, Style = (Style)FindResource("Note"), Margin = new Thickness(0, 12, 0, 0) });
        keys.Children.Add(Key(yes, true, null));
        if (no != null) keys.Children.Add(Key(no, false, "GreyButton"));
        body.Children.Add(keys);

        Content = body;
        Loaded += async (_, _) =>
        {
            if (Owner != null) return;
            keys.IsEnabled = false; // it just jumped under your mouse
            await Task.Delay(800);
            keys.IsEnabled = true;
        };
    }

    Button Key(string text, bool answer, string? style)
    {
        var key = new Button { Content = text, MinWidth = 90, Margin = new Thickness(10, 0, 0, 0) };

        if (style != null) key.Style = (Style)FindResource(style);
        key.Click += (_, _) => { Answer = answer; Close(); };
        return key;
    }

    static ChoiceWindow Over(Window owner, ChoiceWindow window) { (window.Owner, window.WindowStartupLocation) = (owner, WindowStartupLocation.CenterOwner); window.ShowDialog(); return window; }

    public static bool Confirm(Window owner, string title, string question, string? detail, string yes, string no) => Over(owner, new ChoiceWindow(title, question, detail, yes, no)).Answer == true;

    public static void Tell(Window owner, string title, string text) => Over(owner, new ChoiceWindow(title, text, null, "OK", null));
}
