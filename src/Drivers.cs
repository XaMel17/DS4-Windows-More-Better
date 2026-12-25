using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;

namespace MoreBetter
{
    public class Driver
    {
        public string Name, File, Address, Sha256, Page, Arguments = "/exenoui /qn /norestart";
        // A program that needs no installation is only put there.
        public string Kept;
        public int Bytes;
        public double Megabytes { get { return Bytes / 1048576.0; } }

        public static readonly Driver ViGEmBus = new Driver
        {
            Name = "ViGEmBus", File = "ViGEmBus_1.22.0_x64_x86_arm64.exe", Bytes = 6278576,
            Address = "https://github.com/nefarius/ViGEmBus/releases/download/v1.22.0/ViGEmBus_1.22.0_x64_x86_arm64.exe",
            Sha256 = "89220A7865076B342892F98865F3499FB7C4CFD673159E89D352C360FD014C6A",
            Page = "https://github.com/nefarius/ViGEmBus/releases/latest"
        };

        public static readonly Driver HidHide = new Driver
        {
            Name = "HidHide", File = "HidHide_1.5.230_x64.exe", Bytes = 8078016,
            Address = "https://github.com/nefarius/HidHide/releases/download/v1.5.230.0/HidHide_1.5.230_x64.exe",
            Sha256 = "F4BBBCB82E6258641B887C74BC81C4C5F66E4AA811808DFC304347687B7605F6",
            Page = "https://github.com/nefarius/HidHide/releases/latest"
        };
    }

    public enum InstallStep { Download, Check, Install }

    // Official installers only: a file that isn't exactly the expected one is never started.
    public class Installer
    {
        const int Cancelled = 1223, UserExit = 1602, NeedsRestart = 3010, Restarting = 1641;

        // Returns true when Windows must restart to finish.
        public virtual bool Install(Driver d, Action<InstallStep, double> say)
        {
            var folder = Path.Combine(Path.GetTempPath(), "g7-" + Guid.NewGuid().ToString("N"));
            var path = Path.Combine(folder, d.File);
            Directory.CreateDirectory(folder);
            try
            {
                using (var file = File.Create(path)) Fetch(d, file, p => say(InstallStep.Download, p));
                // Kept open so that nothing can replace the file between the check and the start.
                using (var held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    say(InstallStep.Check, 1);
                    if (Hash(held) != d.Sha256) throw new InvalidDataException(L.T("the downloaded file is not the official one"));
                    say(InstallStep.Install, 1);
                    if (d.Kept != null)
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(d.Kept));
                        File.Copy(path, d.Kept, true);
                        return false;
                    }
                    int code = Run(path, d.Arguments);
                    if (code == Cancelled || code == UserExit) throw new OperationCanceledException();
                    if (code != 0 && code != NeedsRestart && code != Restarting) throw new InvalidOperationException(L.T("the installer stopped with error {0}", code));
                    return code != 0;
                }
            }
            finally
            {
                try { Directory.Delete(folder, true); }
                catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; } // the installer can hold it for a moment
            }
        }

        protected virtual int Run(string path, string arguments)
        {
            try
            {
                using (var p = Process.Start(new ProcessStartInfo(path, arguments) { UseShellExecute = true, Verb = "runas" }))
                {
                    p.WaitForExit();
                    return p.ExitCode;
                }
            }
            catch (Win32Exception e) { if (e.NativeErrorCode == Cancelled) return Cancelled; throw; }
        }

        internal static void Fetch(Driver d, Stream to, Action<double> progress)
        {
            var request = WebRequest.Create(d.Address);
            request.Timeout = 20000;
            var web = request as HttpWebRequest;
            if (web != null) web.ReadWriteTimeout = 20000;
            using (var answer = request.GetResponse())
            using (var from = answer.GetResponseStream())
            {
                var buffer = new byte[65536];
                long total = 0;
                for (int n; (n = from.Read(buffer, 0, buffer.Length)) > 0; )
                {
                    total += n;
                    if (total > d.Bytes) break; // already wrong, the check will say so
                    to.Write(buffer, 0, n);
                    progress((double)total / d.Bytes);
                }
            }
        }

        internal static string Hash(Stream file)
        {
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "");
        }
    }
}
