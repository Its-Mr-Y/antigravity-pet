using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace AntigravityPet
{
    public static class Program
    {
        private static void LogError(string context, Exception ex)
        {
            try
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    ".gemini", "antigravity-pet"
                );
                Directory.CreateDirectory(dir);
                File.AppendAllText(
                    Path.Combine(dir, "app.log"),
                    string.Format("[{0:u}] {1}: {2}\r\n", DateTime.UtcNow, context, ex)
                );
            }
            catch { }
        }

        [STAThread]
        public static int Main(string[] args)
        {
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                LogError("UnhandledException", e.ExceptionObject as Exception);
            };

            if (args != null && args.Length >= 3 && string.Equals(args[0], "--screenshot", StringComparison.OrdinalIgnoreCase))
            {
                string compactPath = args[1];
                string expandedPath = args[2];
                var app = new Application();
                var settings = new PetSettings { Expanded = false, AlwaysOnTop = false };
                var win = new PetWindow(settings);
                win.Left = -2000;
                win.Top = -2000;
                win.Loaded += (s, e) =>
                {
                    win.PrepareCaptureState(false, CatPose.Idle, LedTheme.Cyan, null);
                    win.Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(() =>
                    {
                        win.RenderWindowToPng(compactPath);
                        win.PrepareCaptureState(true, CatPose.Working, LedTheme.Electric, "Writing code · Gemini Neon");
                        win.Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(() =>
                        {
                            win.RenderWindowToPng(expandedPath);
                            win.Close();
                            app.Shutdown();
                        }));
                    }));
                };
                app.Run(win);
                return 0;
            }

            bool createdNew;
            using (var mutex = new Mutex(true, "Local\\AntigravityCyberCatPet_Mutex", out createdNew))
            {
                if (!createdNew)
                {
                    return 0;
                }

                var app = new Application();
                app.DispatcherUnhandledException += (s, e) =>
                {
                    LogError("DispatcherUnhandledException", e.Exception);
                };
                app.ShutdownMode = ShutdownMode.OnMainWindowClose;
                var settings = PetSettings.Load();
                var win = new PetWindow(settings);
                app.Run(win);
            }
            return 0;
        }
    }
}
