using System;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;

[assembly: AssemblyTitle("DS4 Windows More Better")]
[assembly: AssemblyProduct("DS4 Windows More Better")]
[assembly: AssemblyVersion("8.5.1.0")]
// Without this, WPF imitates .NET 4.0 and is blurry on a second screen.
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace MoreBetter
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            bool hidden = args.Length == 1 && args[0] == WithWindows.Argument;
            if (args.Length == 2 && (args[0] == MouseSide.Keep || args[0] == MouseSide.GiveBack)) return MouseSide.Set(args[1], args[0] == MouseSide.Keep);
            if (args.Length >= 2 && args[0] == UsbPort.Again) return UsbPort.Run(args.Skip(1));
            if (args.Length >= 2 && (args[0] == SpeedSetup.On || args[0] == SpeedSetup.Off)) return SpeedSetup.Run(args);
            if (args.Length == 3 && (args[0] == Guard.First || args[0] == Guard.Argument)) return Guard.Run(args[0], args[1], args[2]);
            if (args.Length == 1 && args[0] == Door.Argument) return Door.Open();
            if (args.Length == 1 && args[0] == GyroService.Argument) return GyroService.Run();
            if (args.Length == 1 && (args[0] == GyroSetup.Add || args[0] == GyroSetup.Remove)) return GyroSetup.Run(args[0] == GyroSetup.Add);
            if (args.Length >= 2 && args[0] == Updater.After) { Updater.WaitFor(args[1]); Updater.Resumes = args.Length > 2; args = new string[0]; }
            if (args.Length > 0 && !hidden) return Tests.Run(args);
            // The name of the first versions, so that one of them still open is noticed.
            try { WithWindows.Follow(); return Open("G7ProTurbo", Services.DefaultFolder, hidden, Services.OldFolder); }
            catch (Exception e)
            {
                MessageBox.Show(L.T("The tool could not open.") + "\n\n" + e, MainWindow.AppName);
                return 1;
            }
        }

        internal static int Open(string name, string folder, bool hidden = false, string oldFolder = null)
        {
            return Run(name, () =>
            {
                var here = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
                try { Services.Adopt(folder, oldFolder, here, System.IO.Path.GetDirectoryName(here)); }
                catch (Exception e) { if (!(e is System.IO.IOException || e is UnauthorizedAccessException)) throw; }
                L.Use(ReadLanguage(folder));
                Pace.KeepClock();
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
                        L.Use(System.IO.File.Exists(System.IO.Path.Combine(Services.DefaultFolder, "config.json")) ? ReadLanguage(Services.DefaultFolder) : ReadLanguage(Services.OldFolder));
                        MessageBox.Show(L.T("Another version is still open, maybe next to the clock. Quit it, then start this one again."), MainWindow.AppName);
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
                        MessageBox.Show(L.T("Something unexpected happened, but the tool keeps running.") + "\n\n" + e.Exception, MainWindow.AppName);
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
