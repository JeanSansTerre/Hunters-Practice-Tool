using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace HuntersPracticeTool;

/// <summary>
/// Small always-on-top question shown over the game. It never takes focus, so the game keeps its input.
/// </summary>
public sealed class ConfirmPopup : Window
{
    private const int GWL_EXSTYLE = -20, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOOLWINDOW = 0x80, WS_EX_TRANSPARENT = 0x20;

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr h, int i, int v);

    private readonly TextBlock _title = new() { FontSize = 20, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center };
    private readonly TextBlock _hint = new() { FontSize = 14, Margin = new Thickness(0, 8, 0, 0), TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };

    public ConfirmPopup()
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowActivated = false;
        ShowInTaskbar = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;
        _title.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        _hint.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        var frame = new Border
        {
            BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(28, 18, 28, 18),
            MinWidth = 360,
            Child = new StackPanel { Children = { _title, _hint } },
        };
        frame.SetResourceReference(Border.BackgroundProperty, "Panel");
        frame.SetResourceReference(Border.BorderBrushProperty, "SoftBlue");
        Content = frame;
        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            SetWindowLong(h, GWL_EXSTYLE, GetWindowLong(h, GWL_EXSTYLE) | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT);
        };
        Loaded += (_, _) => Center();
    }

    public void Ask(string title, string hint)
    {
        _title.Text = title;
        _hint.Text = hint;
        if (!IsVisible) Show();
        Center();
    }

    private void Center()
    {
        UpdateLayout();
        var area = SystemParameters.WorkArea;
        Left = area.Left + (area.Width - ActualWidth) / 2;
        Top = area.Top + area.Height * 0.3;
    }
}
