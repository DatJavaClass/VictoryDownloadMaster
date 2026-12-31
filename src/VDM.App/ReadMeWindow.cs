/* File Name: ReadMeWindow | Creator: VDM | Associated Files: MainWindow, README.md | Exposed Vars: None | Exposed Funcs: None | Desc: Shows the guide half of the read-me as native text. No web page, no browser. */
using System.Windows;
using System.Windows.Controls;

namespace VDM.App;

public sealed class ReadMeWindow : GlassWindow
{
    public ReadMeWindow()
    {
        var page = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };
        using StreamReader text = new(Application.GetResourceStream(new Uri("Assets/README.md", UriKind.Relative)).Stream);

        (Title, Width, Height, MinWidth, MinHeight) = ("Read me", 680, 640, 420, 300);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        // in: each paragraph, out: heading or text
        foreach (string block in text.ReadToEnd().ReplaceLineEndings("\n").Split("\n---\n")[^1].Split("\n\n", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Where(b => !b.StartsWith("![")))
        {
            bool head = block.StartsWith('#');
            page.Children.Add(new TextBlock { Text = block.TrimStart('#', ' ').Replace("**", ""), TextWrapping = TextWrapping.Wrap, LineHeight = 23, FontSize = head ? 18 : 15, Margin = new Thickness(0, head ? 10 : 0, 0, 12) });
        }

        Content = new ScrollViewer { Content = page, Margin = new Thickness(32, 8, 14, 24), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }
}
