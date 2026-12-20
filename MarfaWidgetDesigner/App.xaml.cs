using System.Windows;

namespace MarfaWidgetDesigner;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var chooser = new ProjectTypeWindow();
        MainWindow = chooser;
        chooser.Show();
    }
}
