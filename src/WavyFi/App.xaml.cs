using System.Windows;
using WavyFi.Localization;
using WavyFi.Settings;
using WavyFi.Ui;

namespace WavyFi;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // English on first start; afterwards whatever the language picker
        // saved. The command line starts from the same choice (--lang overrides).
        Loc.SetLanguage(UserSettings.LoadLanguage());

        // Any command-line argument switches to console mode; a plain start
        // (double-click) opens the GUI. `--demo` alone opens the GUI on
        // synthetic data, for screenshots that expose no real networks.
        bool demo = e.Args.Length == 1 &&
                    e.Args[0].Equals("--demo", StringComparison.OrdinalIgnoreCase);
        if (e.Args.Length > 0 && !demo)
        {
            int exitCode = Cli.CliRunner.Run(e.Args);
            Shutdown(exitCode);
            return;
        }

        // Dark on first start; afterwards whatever the theme switch saved.
        ThemeManager.Apply(UserSettings.LoadTheme());

        new MainWindow(demo).Show();
    }
}
