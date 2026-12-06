using System.Windows;
using HuntersPracticeTool.Updates;

namespace HuntersPracticeTool;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        Updater.CleanUpOldExe();
        base.OnStartup(e);
    }
}
