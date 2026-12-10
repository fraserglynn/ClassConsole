using Avalonia;
using ClassConsole.Services.Settings;
using ClassConsole.Styles;
using Serilog;
using System;
using System.IO;
using System.Threading;
using Velopack;

namespace ClassConsole
{
    public sealed class Program
    {
        // Avalonia isn't ready until AppMain runs, so nothing here should touch Avalonia apart from building the app.
        [STAThread]
        public static void Main(string[] args)
        {
            // Has to be first, as when Velopack is installing or removing ClassConsole it does its work here and then exits
            VelopackApp velopackApp = VelopackApp.Build();
            if (OperatingSystem.IsWindows())
            {
                velopackApp.OnBeforeUninstallFastCallback(version => DeleteUserData());
            }

            velopackApp.Run();

            ConfigureLogging();
            Log.Information("ClassConsole {Version} starting", AppVersion.Full);

            // Held until ClassConsole closes, so that a second copy can tell this one is already open
            using (Mutex singleInstanceMutex = new(true, SingleInstance.MutexName, out bool isFirstInstance))
            {
                if (isFirstInstance == false)
                {
                    Log.Information("ClassConsole is already open, so showing that window and closing this copy");
                    SingleInstance.ShowOpenWindow();
                    Log.CloseAndFlush();
                    return;
                }

                Motion.ReadSystemSetting();
                if (Motion.IsReduced)
                {
                    Log.Information("Animation effects are turned off in Windows, so ClassConsole won't animate either");
                }

                try
                {
                    BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
                }
                catch (Exception ex)
                {
                    Log.Fatal(ex, "ClassConsole closed because of an unhandled error");
                    throw;
                }
                finally
                {
                    Log.Information("ClassConsole closing");
                    Log.CloseAndFlush();
                }
            }
        }

        // Also used by the XAML previewer in Visual Studio and Rider, so don't remove it.
        public static AppBuilder BuildAvaloniaApp()
        {
            return AppBuilder.Configure<App>()
                .UsePlatformDetect()
#if DEBUG
                .WithDeveloperTools()
#endif
                .LogToTrace();
        }

        // Uninstalling only removes the app's own folder, so the settings and saved key would otherwise be left behind
        private static void DeleteUserData()
        {
            try
            {
                if (OperatingSystem.IsWindows())
                {
                    SettingsService settingsService = new(new WindowsCredentialSecretStore());
                    settingsService.ClearSecrets();
                }

                if (Directory.Exists(ApplicationPaths.SettingsFolder))
                {
                    Directory.Delete(ApplicationPaths.SettingsFolder, recursive: true);
                }
            }
            catch (Exception)
            {
                // Uninstalling shouldn't fail because of this, and there's nowhere to report it
            }
        }

        private static void ConfigureLogging()
        {
            Log.Logger = new LoggerConfiguration()
#if DEBUG
                .MinimumLevel.Debug()
#else
                .MinimumLevel.Information()
#endif
                .WriteTo.File(
                    Path.Combine(ApplicationPaths.LogsFolder, "ClassConsole-.log"),
                    rollingInterval: RollingInterval.Day,
                    retainedFileCountLimit: 14,
                    // Lets a second copy of the app log to the same file rather than losing everything
                    shared: true,
                    outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}")
                .CreateLogger();
        }
    }
}
