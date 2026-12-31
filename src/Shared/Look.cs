/* File Name: Look | Creator: VDM | Associated Files: VDM.Repair, VDM.Setup | Exposed Vars: None | Exposed Funcs: Paint, Line, Key, Frame | Desc: The plain VDM look for the two small programs that run without VDM. */
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VDM.Shared;

static class Look
{
    public const string Teal = "#4A93A9", Grey = "#4C5866";

    public static SolidColorBrush Paint(string hex) => (SolidColorBrush)new BrushConverter().ConvertFrom(hex);

    public static TextBlock Line(string text, double size) => new() { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 14) };

    public static Button Key(string text, string color, Action work)
    {
        var (face, words) = (new FrameworkElementFactory(typeof(Border)), new FrameworkElementFactory(typeof(ContentPresenter)));
        Button key = new() { Content = text, Background = Paint(color), Foreground = Brushes.White, FontSize = 15, Margin = new Thickness(0, 0, 10, 14) };

        face.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        face.SetValue(Border.PaddingProperty, new Thickness(18, 7, 18, 7));
        face.SetValue(Border.CornerRadiusProperty, new CornerRadius(2));
        face.AppendChild(words);
        key.Template = new ControlTemplate(typeof(Button)) { VisualTree = face };
        key.Click += (_, _) => work();

        return key;
    }

    public static Window Frame(string title, Panel body)
    {
        body.Margin = new Thickness(28);
        TextBlock.SetForeground(body, Paint("#F4F8FA"));

        return new Window { Title = title, Content = body, Background = Paint("#12263A"), Width = 540, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.CanMinimize, FontFamily = new FontFamily("Segoe UI"), Icon = BitmapFrame.Create(new Uri("pack://application:,,,/VDM.ico")), WindowStartupLocation = WindowStartupLocation.CenterScreen };
    }
}
