using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace MoreBetter
{
    // A second copy of the program, without a window, that waits for the first one to end.
    // If it was killed while the real controller was hidden, games see that controller again at once.
    static class Guard
    {
        public const string Argument = "--guard", First = "--guard-first";
        const int Tries = 5, TryAgainMs = 1000;

        static string NameOf(string process) { return "MoreBetter-guard-" + process; }
        static string MarkIn(string folder) { return Path.Combine(folder, "closed-by-surprise.txt"); }

        public static void Start(string folder)
        {
            string me = Process.GetCurrentProcess().Id.ToString();
            Mutex there;
            if (Mutex.TryOpenExisting(NameOf(me), out there)) { there.Dispose(); return; }
            try { Open(First, me, folder); }
            catch (Win32Exception) { } // the next opening does it, like before
        }

        // Through a copy that ends at once: the Task Manager would end a child with its parent.
        static void Open(string argument, string process, string folder)
        {
            using (Process.Start(new ProcessStartInfo(System.Windows.Forms.Application.ExecutablePath, argument + " " + process + " \"" + folder.TrimEnd('\\') + "\"") { UseShellExecute = false })) { }
        }

        public static int Run(string argument, string process, string folder)
        {
            if (argument == First) { Open(Argument, process, folder); return 0; }
            bool first;
            using (new Mutex(true, NameOf(process), out first))
            {
                if (!first) return 0;
                WaitFor(process);
                var hidden = new HidHide(HidHide.JournalIn(folder));
                for (int i = 0; i < Tries && hidden.HasPendingUndo; i++)
                {
                    try { hidden.Restore(); File.WriteAllText(MarkIn(folder), DateTime.Now.ToString("s")); }
                    catch (Exception e)
                    {
                        if (!(e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException || e is TimeoutException || e is Win32Exception)) throw;
                        Thread.Sleep(TryAgainMs);
                    }
                }
            }
            return 0;
        }

        static void WaitFor(string process)
        {
            try { using (var p = Process.GetProcessById(int.Parse(process))) p.WaitForExit(); }
            catch (ArgumentException) { } // already closed
        }

        // Did it have to act since the last opening?
        public static bool Acted(string folder)
        {
            if (!File.Exists(MarkIn(folder))) return false;
            File.Delete(MarkIn(folder));
            return true;
        }
    }
}
