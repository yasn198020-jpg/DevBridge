using System.Windows;
using MarfaWidgetDesigner.Services;

namespace MarfaWidgetDesigner;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var chooser = new ProjectTypeWindow();
        MainWindow = chooser;
        chooser.Show();

        // Check updates in the background so the editor opens immediately.
        _ = UpdaterService.CheckAndOfferUpdateAsync();
    }
}
