using System.ComponentModel;
using System.Windows;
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

        if (_vm.Settings.WindowLeft is { } l && _vm.Settings.WindowTop is { } t
            && l >= SystemParameters.VirtualScreenLeft && t >= SystemParameters.VirtualScreenTop
            && l < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 50
            && t < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 50)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = l;
            Top = t;
        }
    }

    private void LampList_DoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (_vm.WarpLampCommand.CanExecute(null)) _vm.WarpLampCommand.Execute(null);
    }

    private void BossList_DoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (_vm.WarpBossCommand.CanExecute(null)) _vm.WarpBossCommand.Execute(null);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _vm.Settings.WindowLeft = Left;
        _vm.Settings.WindowTop = Top;
        _vm.Dispose();
        base.OnClosing(e);
    }
}
