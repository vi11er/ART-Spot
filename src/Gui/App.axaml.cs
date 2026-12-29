using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using DetectorQALab.Gui.Views;

namespace DetectorQALab.Gui
{
    public sealed class App : Application
    {
        private TrayIcon? _webTrayIcon;

        public override void Initialize()
        {
            AvaloniaXamlLoader.Load(this);
        }

        public override void OnFrameworkInitializationCompleted()
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                if (Program.Runtime.WebOnly)
                {
                    desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                    _webTrayIcon = TrayHelper.CreateWebTrayIcon(Program.Runtime, () =>
                    {
                        TrayHelper.SafeDispose(ref _webTrayIcon);
                        desktop.Shutdown();
                    });
                    desktop.Exit += (_, __) => TrayHelper.SafeDispose(ref _webTrayIcon);
                }
                else
                {
                    string initialTheme = Program.Runtime.ConfigStore?.GetSnapshot().Theme ?? "dark";
                    RequestedThemeVariant = initialTheme == "light" ? ThemeVariant.Light : ThemeVariant.Dark;

                    if (Program.Runtime.StandOnly)
                    {
                        var standApi = new Services.ApiClient(Program.Runtime.BaseUrl);
                        var standWin = new StandWindow(standApi);
                        standWin.EnableStandaloneMode();
                        desktop.MainWindow = standWin;
                    }
                    else
                    {
                        desktop.MainWindow = new MainWindow(Program.Runtime);
                    }
                }
            }

            base.OnFrameworkInitializationCompleted();
        }
    }
}
