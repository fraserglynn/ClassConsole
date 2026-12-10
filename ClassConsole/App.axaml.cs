using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Avalonia.Threading;
using ClassConsole.Filtering;
using ClassConsole.Models;
using ClassConsole.Services;
using ClassConsole.Services.Google;
using ClassConsole.Services.Settings;
using ClassConsole.Services.Updates;
using ClassConsole.Stores;
using ClassConsole.ViewModels;
using ClassConsole.ViewModels.Dialogs;
using ClassConsole.ViewModels.Filtering;
using ClassConsole.Views;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using System;
using System.Threading.Tasks;

namespace ClassConsole
{
    public partial class App : Application
    {
        private static readonly ILogger _logger = Log.ForContext<App>();

        private ServiceProvider? _serviceProvider;

        public override void Initialize()
        {
            AvaloniaXamlLoader.Load(this);
        }

        public override void OnFrameworkInitializationCompleted()
        {
            RegisterUnhandledExceptionHandlers();

            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                string[] args = desktop.Args ?? Array.Empty<string>();
                string? localUpdateSource = ReadArgument(args, "--update-source");

                ServiceCollection services = new();
                ConfigureServices(services, localUpdateSource);
                _serviceProvider = services.BuildServiceProvider();

                // Applied before the window opens so it doesn't flash the wrong theme
                ISettingsService settingsService = _serviceProvider.GetRequiredService<ISettingsService>();
                ApplyTheme(settingsService.Current.Theme);
                settingsService.SettingsChanged += SettingsService_SettingsChanged;

                MainViewModel mainViewModel = _serviceProvider.GetRequiredService<MainViewModel>();
                MainWindow mainWindow = new() { DataContext = mainViewModel };
                mainWindow.Opened += async (sender, e) => await mainViewModel.StartAsync();

                desktop.MainWindow = mainWindow;
                desktop.Exit += Desktop_Exit;

                SingleInstance.ListenForShowRequests(mainWindow);
            }

            base.OnFrameworkInitializationCompleted();
        }

        private static void ConfigureServices(IServiceCollection services, string? localUpdateSource)
        {
            if (OperatingSystem.IsWindows())
            {
                services.AddSingleton<ISecretStore, WindowsCredentialSecretStore>();
            }
            else
            {
                services.AddSingleton<ISecretStore, UnsupportedSecretStore>();
            }

            services.AddSingleton<ISettingsService, SettingsService>();
            services.AddSingleton<IFileDialogService, FileDialogService>();
            services.AddSingleton<IUpdateService>(serviceProvider => new VelopackUpdateService(localUpdateSource));

            services.AddSingleton<IGoogleRequestPolicy, DefaultGoogleRequestPolicy>();
            services.AddSingleton<GoogleServiceProvider>();
            services.AddSingleton<IClassroomClient, ClassroomClient>();
            services.AddSingleton<IDirectoryClient, DirectoryClient>();
            services.AddSingleton<IClassroomInteraction, ClassroomInteraction>();
            services.AddSingleton<IDirectoryInteraction, DirectoryInteraction>();

            services.AddSingleton<ClassroomsStore>();
            services.AddSingleton<SelectedClassroomsStore>();
            services.AddSingleton<ClassroomFilterManager>();
            services.AddSingleton<DialogNavigationStore>();
            services.AddSingleton<UserPhotoStore>();
            services.AddSingleton<DialogFactory>();

            services.AddSingleton<ClassroomListViewModel>();
            services.AddSingleton<ClassroomFilterBarViewModel>();
            services.AddSingleton<SelectionBarViewModel>();
            services.AddSingleton<MainViewModel>();
        }

        // e.g. --update-source D:\Releases returns D:\Releases
        private static string? ReadArgument(string[] args, string name)
        {
            int index = Array.IndexOf(args, name);
            if (index == -1 || index + 1 >= args.Length)
            {
                return null;
            }

            return args[index + 1];
        }

        private void SettingsService_SettingsChanged(object? sender, EventArgs e)
        {
            if (sender is ISettingsService settingsService)
            {
                ApplyTheme(settingsService.Current.Theme);
            }
        }

        private void ApplyTheme(AppTheme theme)
        {
            switch (theme)
            {
                case AppTheme.Light:
                    RequestedThemeVariant = ThemeVariant.Light;
                    break;
                case AppTheme.Dark:
                    RequestedThemeVariant = ThemeVariant.Dark;
                    break;
                default:
                    RequestedThemeVariant = ThemeVariant.Default;
                    break;
            }
        }

        private void Desktop_Exit(object? sender, ControlledApplicationLifetimeExitEventArgs e)
        {
            // An update that was downloaded but not installed yet is installed once ClassConsole has closed
            _serviceProvider?.GetService<IUpdateService>()?.InstallOnExit();
            _serviceProvider?.Dispose();
        }

        private static void RegisterUnhandledExceptionHandlers()
        {
            AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
            TaskScheduler.UnobservedTaskException += TaskScheduler_UnobservedTaskException;
            Dispatcher.UIThread.UnhandledException += Dispatcher_UnhandledException;
        }

        private static void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            _logger.Fatal(e.ExceptionObject as Exception, "Unhandled error");
            Log.CloseAndFlush();
        }

        private static void TaskScheduler_UnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
        {
            _logger.Error(e.Exception, "Unobserved error in a background task");
            e.SetObserved();
        }

        private static void Dispatcher_UnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            // Logged here, but left unhandled so the app still closes rather than carrying on in an unknown state
            _logger.Fatal(e.Exception, "Unhandled error on the UI thread");
        }
    }
}
