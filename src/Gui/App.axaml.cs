using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using DetectorQALab.Gui.Views;

namespace DetectorQALab.Gui
{
    public sealed class App : Application
    {
        public override void Initialize()
        {
            AvaloniaXamlLoader.Load(this);
        }

        public override void OnFrameworkInitializationCompleted()
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                string initialTheme = Program.Runtime.ConfigStore?.GetSnapshot().Theme ?? "dark";
                RequestedThemeVariant = initialTheme == "light" ? ThemeVariant.Light : ThemeVariant.Dark;

                desktop.MainWindow = new MainWindow(Program.Runtime);
            }

            base.OnFrameworkInitializationCompleted();
        }
    }
}
