using Avalonia.Controls;
using Avalonia.Threading;
using Serilog;
using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace ClassConsole
{
    /// <summary>
    /// Keeps ClassConsole to one copy per Windows user, with a second copy showing the open window instead.
    /// </summary>
    public static class SingleInstance
    {
        // A different name for debug builds, so an installed copy being open doesn't stop it running from Visual Studio
#if DEBUG
        private const string BaseName = "ClassConsole-Debug";
#else
        private const string BaseName = "ClassConsole";
#endif

        // ASFW_ANY in the Windows docs
        private const int AnyProcess = -1;

        private static readonly ILogger _logger = Log.ForContext(typeof(SingleInstance));

        // Local means each user signed in to the same computer can still have their own copy open
        public static string MutexName => $@"Local\{BaseName}";

        private static string ShowWindowEventName => $@"Local\{BaseName}-ShowWindow";

        // Called by the second copy, just before it closes.
        public static void ShowOpenWindow()
        {
            // Named events only work on Windows, so elsewhere the second copy just closes
            if (OperatingSystem.IsWindows() == false)
            {
                return;
            }

            // Windows stops a process from taking focus unless the user just clicked on it, so this passes that on to the open copy
            AllowSetForegroundWindow(AnyProcess);

            using (EventWaitHandle showWindowEvent = new(false, EventResetMode.AutoReset, ShowWindowEventName))
            {
                showWindowEvent.Set();
            }
        }

        // Called by the first copy once its window has been created.
        public static void ListenForShowRequests(Window window)
        {
            if (OperatingSystem.IsWindows() == false)
            {
                return;
            }

            EventWaitHandle showWindowEvent = new(false, EventResetMode.AutoReset, ShowWindowEventName);

            // A background thread so it doesn't keep ClassConsole running once the window has closed
            Thread listener = new(() => WaitForShowRequests(showWindowEvent, window))
            {
                IsBackground = true,
                Name = "SingleInstance listener"
            };
            listener.Start();
        }

        private static void WaitForShowRequests(EventWaitHandle showWindowEvent, Window window)
        {
            while (true)
            {
                showWindowEvent.WaitOne();
                _logger.Information("ClassConsole was opened again, so showing this window instead");
                Dispatcher.UIThread.Post(() => ShowWindow(window));
            }
        }

        private static void ShowWindow(Window window)
        {
            if (window.WindowState == WindowState.Minimized)
            {
                window.WindowState = WindowState.Normal;
            }

            window.Activate();
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AllowSetForegroundWindow(int processId);
    }
}
