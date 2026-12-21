using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace SoundAmp.Desktop;

public partial class App : Application
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args is ["--audio-check"]) { Output.SelfTest(); return 0; }
        if (args is ["--output-check"]) { Output.SelfTest(true); return 0; }
        using var watchdog = args is ["--ui-check"] ? new System.Threading.Timer(_ =>
        {
            Console.Error.WriteLine("Timed out waiting for the UI test to finish and exit");
            Environment.Exit(1);
        }, null, 90000, Timeout.Infinite) : null;
        return AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont()
            .StartWithClassicDesktopLifetime(args, ShutdownMode.OnMainWindowClose);
    }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new PlayerWindow(desktop.Args ?? []);
        base.OnFrameworkInitializationCompleted();
    }
}
