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

            if (args != null && args.Length >= 4 && string.Equals(args[0], "--screenshot", StringComparison.OrdinalIgnoreCase))
            {
                string ultraPath = args[1];
                string compactPath = args[2];
                string workPath = args[3];
                var app = new Application();
                var settings = new PetSettings { ViewMode = MeterViewMode.UltraMinimal, AlwaysOnTop = false };
                var win = new PetWindow(settings);
                win.Left = -2000;
                win.Top = -2000;
                win.Loaded += (s, e) =>
                {
                    win.PrepareCaptureState(MeterViewMode.UltraMinimal, CatPose.Idle, null);
                    win.Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(() =>
                    {
                        win.RenderWindowToPng(ultraPath);
                        win.PrepareCaptureState(MeterViewMode.Compact, CatPose.Working, "Writing code · Gemini Neon");
                        win.Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(() =>
                        {
                            win.RenderWindowToPng(compactPath);
                            win.PrepareCaptureState(MeterViewMode.UltraMinimal, CatPose.Sleeping, null);
                            win.Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(() =>
                            {
                                win.RenderWindowToPng(workPath);
                                win.Close();
                                app.Shutdown();
                            }));
                        }));
                    }));
                };
                app.Run(win);
                return 0;
            }

            bool createdNew;
            using (var mutex = new Mutex(true, "Local\\AntigravityCyberCatPet_Mutex", out createdNew))
            {
                if (!createdNew) return 0;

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
