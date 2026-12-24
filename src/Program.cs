using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;

[assembly: AssemblyTitle("G7 Pro Turbo")]
[assembly: AssemblyProduct("G7 Pro Turbo")]
[assembly: AssemblyVersion("3.6.0.0")]
// Without this, WPF imitates .NET 4.0 and is blurry on a second screen.
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace G7ProTurbo
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            bool hidden = args.Length == 1 && args[0] == WithWindows.Argument;
            if (args.Length == 2 && (args[0] == MouseSide.Keep || args[0] == MouseSide.GiveBack)) return MouseSide.Set(args[1], args[0] == MouseSide.Keep);
            if (args.Length > 0 && !hidden) return Tests.Run(args);
            try { WithWindows.Follow(); return Open("G7ProTurbo", Services.DefaultFolder, hidden); }
            catch (Exception e)
            {
                MessageBox.Show(L.T("The tool could not open.") + "\n\n" + e, "G7 Pro Turbo");
                return 1;
            }
        }

        internal static int Open(string name, string folder, bool hidden = false)
        {
            L.Use(ReadLanguage(folder));
            return Run(name, () =>
            {
                var here = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
                try { Services.Adopt(folder, here, System.IO.Path.GetDirectoryName(here)); }
                catch (Exception e) { if (!(e is System.IO.IOException || e is UnauthorizedAccessException)) throw; }
                var window = new MainWindow(new Services(folder));
                if (hidden) window.StartInTray();
                return window;
            });
        }

        static string ReadLanguage(string folder)
        {
            try { return Config.Load(System.IO.Path.Combine(folder, "config.json")).Language; }
            catch (Exception) { return L.English; }
        }

        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int process);

        internal static int Run(string name, Func<MainWindow> create)
        {
            bool first;
            var signal = name + "-show" + typeof(Program).Assembly.GetName().Version.ToString(2);
            using (new Mutex(true, name + "-single-instance", out first))
            {
                if (!first)
                {
                    EventWaitHandle other;
                    if (!EventWaitHandle.TryOpenExisting(signal, out other))
                    {
                        MessageBox.Show(L.T("Another version is still open. Close its window, then start this one again."), "G7 Pro Turbo");
                        return 1;
                    }
                    AllowSetForegroundWindow(-1);
                    using (other) other.Set();
                    return 0;
                }
                using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, signal))
                {
                    var app = Ui.Start();
                    app.DispatcherUnhandledException += (s, e) =>
                    {
                        // Keep going: closing here would leave the real controller hidden.
                        e.Handled = true;
                        MessageBox.Show(L.T("Something unexpected happened, but the tool keeps running.") + "\n\n" + e.Exception, "G7 Pro Turbo");
                    };
                    var window = create();
                    var wait = ThreadPool.RegisterWaitForSingleObject(show, (s, timeout) => app.Dispatcher.BeginInvoke(new Action(window.ShowAgain)), null, -1, false);
                    int code = app.Run(window);
                    wait.Unregister(null);
                    return code;
                }
            }
        }
    }
}
