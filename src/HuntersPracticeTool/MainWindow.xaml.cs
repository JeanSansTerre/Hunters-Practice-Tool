using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using HuntersPracticeTool.ViewModels;

namespace HuntersPracticeTool;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;

    public MainWindow()
    {
        InitializeComponent();
        _vm = new MainViewModel();
        DataContext = _vm;
        UpdateActiveTab();

        if (_vm.Settings.WindowLeft is { } l && _vm.Settings.WindowTop is { } t
            && l >= SystemParameters.VirtualScreenLeft && t >= SystemParameters.VirtualScreenTop
            && l < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 50
            && t < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 50)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = l;
            Top = t;
        }
        // The size the user left it at (Romain kept widening it at every start).
        // Layout 6 is packed tighter (Romain): older saved sizes are dropped once, so the window starts at its new, smaller size.
        if (_vm.Settings.LayoutVersion < 6) _vm.Settings.WindowWidth = _vm.Settings.WindowHeight = null;
        _vm.Settings.LayoutVersion = 6;
        if (_vm.Settings.WindowWidth is { } w && w >= MinWidth) Width = Math.Min(w, SystemParameters.VirtualScreenWidth);
        if (_vm.Settings.WindowHeight is { } h && h >= MinHeight) Height = Math.Min(h, SystemParameters.VirtualScreenHeight);
    }

    private void LampList_DoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (_vm.WarpLampCommand.CanExecute(null)) _vm.WarpLampCommand.Execute(null);
    }

    private void BossList_DoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (_vm.WarpBossCommand.CanExecute(null)) _vm.WarpBossCommand.Execute(null);
    }

    private void CustomList_DoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (_vm.WarpCustomCommand.CanExecute(null)) _vm.WarpCustomCommand.Execute(null);
    }

    private void HpBox_GotFocus(object sender, RoutedEventArgs e) => _vm.HpBoxEditing = true;
    private void HpBox_LostFocus(object sender, RoutedEventArgs e) => _vm.HpBoxEditing = false;
    private void EchoesBox_GotFocus(object sender, RoutedEventArgs e) => _vm.EchoesBoxEditing = true;
    private void EchoesBox_LostFocus(object sender, RoutedEventArgs e) => _vm.EchoesBoxEditing = false;

    private void HpBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter) { _vm.ApplyHpBox(); Keyboard.ClearFocus(); e.Handled = true; }
        else if (e.Key == System.Windows.Input.Key.Escape) { _vm.HpBoxEditing = false; Keyboard.ClearFocus(); e.Handled = true; }
    }

    private void EchoesBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter) { _vm.ApplyEchoesBox(); Keyboard.ClearFocus(); e.Handled = true; }
        else if (e.Key == System.Windows.Input.Key.Escape) { _vm.EchoesBoxEditing = false; Keyboard.ClearFocus(); e.Handled = true; }
    }

    private void Spin(object sender, int direction)
    {
        var name = (sender as FrameworkElement)?.Tag as string;
        var big = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1;
        if (name == "HpBox") _vm.StepHp(direction * big);
        else if (name == "EchoesBox") _vm.StepEchoes(direction * 1000 * big);
        else if (name == "ItemCountBox") _vm.StepItemCount(direction * big);
        else if (name == "ItemLevelBox") _vm.StepItemLevel(direction);
    }

    private void ItemList_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_vm.GiveItemCommand.CanExecute(null)) _vm.GiveItemCommand.Execute(null);
    }

    private static ViewModels.StatRow? RowOf(object sender) => (sender as FrameworkElement)?.DataContext as ViewModels.StatRow;
    private void Stat_Up(object sender, RoutedEventArgs e) { if (RowOf(sender) is { } r) _vm.StepStat(r, +1); }
    private void Stat_Down(object sender, RoutedEventArgs e) { if (RowOf(sender) is { } r) _vm.StepStat(r, -1); }
    private void Stat_Wheel(object sender, MouseWheelEventArgs e) { if (!WheelArmed(sender)) return; if (RowOf(sender) is { } r) _vm.StepStat(r, e.Delta > 0 ? +1 : -1); e.Handled = true; }
    private void Stat_GotFocus(object sender, RoutedEventArgs e) { if (RowOf(sender) is { } r) r.Editing = true; }
    private void Stat_LostFocus(object sender, RoutedEventArgs e) { if (RowOf(sender) is { } r) r.Editing = false; }
    private void Stat_KeyDown(object sender, KeyEventArgs e)
    {
        if (RowOf(sender) is not { } r) return;
        if (e.Key == Key.Enter) { _vm.ApplyStatBox(r); Keyboard.ClearFocus(); e.Handled = true; }
        else if (e.Key == Key.Escape) { r.Editing = false; Keyboard.ClearFocus(); e.Handled = true; }
    }

    private static ViewModels.SpeedSpin? SpinOf(object sender) => (sender as FrameworkElement)?.DataContext as ViewModels.SpeedSpin;
    private void Speed_Wheel(object sender, MouseWheelEventArgs e) { if (!WheelArmed(sender)) return; SpinOf(sender)?.Step(e.Delta > 0 ? +1 : -1); e.Handled = true; }
    private void Speed_GotFocus(object sender, RoutedEventArgs e) { if (SpinOf(sender) is { } s) s.Editing = true; }
    private void Speed_LostFocus(object sender, RoutedEventArgs e) { if (SpinOf(sender) is { } s && s.Editing) s.Commit(); }
    private void Speed_KeyDown(object sender, KeyEventArgs e)
    {
        if (SpinOf(sender) is not { } s) return;
        if (e.Key == Key.Enter) { s.Commit(); Keyboard.ClearFocus(); e.Handled = true; }
        else if (e.Key == Key.Escape) { s.Editing = false; s.Box = s.Text; Keyboard.ClearFocus(); e.Handled = true; }
    }

    private void Spin_Up(object sender, RoutedEventArgs e) => Spin(sender, +1);
    private void Spin_Down(object sender, RoutedEventArgs e) => Spin(sender, -1);

    /// <summary>
    /// The mouse wheel only changes a number box once it has been clicked (has the caret); otherwise the
    /// wheel scrolls the page as usual, so scrolling past a box never changes a value by accident (Romain, M5).
    /// </summary>
    private static bool WheelArmed(object sender) => sender is UIElement u && u.IsKeyboardFocusWithin;

    private void Spin_Wheel(object sender, MouseWheelEventArgs e)
    {
        if (!WheelArmed(sender)) return;
        Spin(sender, e.Delta > 0 ? +1 : -1);
        e.Handled = true;
    }

    // Own title bar buttons (WindowChrome).
    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Maximize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
    // A maximized chrome-less window hangs a few pixels past the screen edges; pad it back in.
    private void Window_StateChanged(object? sender, EventArgs e)
    {
        BorderThickness = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(1);
        UpdateActiveTab();
    }

    // Also raised by the lists and tabs inside: harmless, the result is the same.
    private void Tabs_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) => UpdateActiveTab();

    /// <summary>Tells the tool which tab is on screen, so it reads only what that tab shows.</summary>
    private void UpdateActiveTab()
    {
        if (_vm is null) return; // raised once while the window is being built
        _vm.ActiveTab = WindowState == WindowState.Minimized ? "" : (Tabs.SelectedItem as System.Windows.Controls.TabItem)?.Header as string ?? "";
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _vm.Settings.WindowLeft = Left;
        _vm.Settings.WindowTop = Top;
        if (WindowState == WindowState.Normal) { _vm.Settings.WindowWidth = Width; _vm.Settings.WindowHeight = Height; }
        _vm.Dispose();
        base.OnClosing(e);
    }
}
