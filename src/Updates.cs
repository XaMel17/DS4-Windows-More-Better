using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;

namespace MoreBetter
{
    public class Release
    {
        public Version Version;
        // The program itself is null when the page has no file that can be checked.
        public string Page, Address, Sha256;
        public int Bytes;
        public string Number { get { return Short(Version); } }
        internal static string Short(Version v) { return v.ToString(v.Build > 0 ? 3 : 2); }
    }

    // Newer versions, from the page of the project on GitHub.
    public class Updater
    {
        internal const string After = "--after", Owner = "https://github.com/XaMel17/", Project = "DS4-Windows-More-Better";
        const string Latest = "https://api.github.com/repos/XaMel17/" + Project + "/releases/latest";

        // Null when nothing was ever published.
        public virtual Release Ask()
        {
            var request = (HttpWebRequest)WebRequest.Create(Latest);
            request.UserAgent = "DS4WindowsMoreBetter";
            request.Accept = "application/vnd.github+json";
            request.Timeout = request.ReadWriteTimeout = 15000;
            try
            {
                using (var answer = request.GetResponse())
                using (var text = new StreamReader(answer.GetResponseStream())) return Read(text.ReadToEnd());
            }
            catch (WebException e)
            {
                var answer = e.Response as HttpWebResponse;
                if (answer != null && answer.StatusCode == HttpStatusCode.NotFound) return null;
                throw;
            }
        }

        internal static Release Read(string json)
        {
            var root = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
            Func<Dictionary<string, object>, string, string> text = (from, name) => { object v; return from != null && from.TryGetValue(name, out v) ? v as string ?? "" : ""; };
            var number = Regex.Match(text(root, "tag_name"), @"\d+(\.\d+){1,3}");
            if (!number.Success) return null;
            var release = new Release { Version = new Version(number.Value), Page = text(root, "html_url") };
            if (!release.Page.StartsWith(Owner)) release.Page = Owner + Project + "/releases";
            object files;
            if (!root.TryGetValue("assets", out files) || !(files is IEnumerable)) return release;
            foreach (var file in ((IEnumerable)files).OfType<Dictionary<string, object>>())
            {
                var address = text(file, "browser_download_url");
                var digest = Regex.Match(text(file, "digest"), "^sha256:([0-9a-fA-F]{64})$");
                object size;
                if (!text(file, "name").EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !address.StartsWith(Owner) || !digest.Success || !file.TryGetValue("size", out size) || !(size is int)) continue;
                release.Address = address; release.Sha256 = digest.Groups[1].Value.ToUpperInvariant(); release.Bytes = (int)size;
                break;
            }
            return release;
        }

        internal static Version Mine { get { return typeof(Updater).Assembly.GetName().Version; } }
        static Version Whole(Version v) { return new Version(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision)); }
        internal static bool IsNewer(Release r) { return r != null && Whole(r.Version) > Whole(Mine); }

        // The new file takes the name of this one, which Windows lets us rename while it runs.
        public virtual void Install(Release r, string exe, Action<double> progress)
        {
            string next = exe + ".new", old = exe + ".old";
            try
            {
                using (var file = File.Create(next)) Installer.Fetch(new Driver { Address = r.Address, Bytes = r.Bytes }, file, progress);
                using (var file = File.OpenRead(next)) if (Installer.Hash(file) != r.Sha256) throw new InvalidDataException(L.T("the downloaded file is not the official one"));
                File.Delete(old);
                File.Move(exe, old);
                try { File.Move(next, exe); }
                catch { File.Move(old, exe); throw; }
            }
            finally { if (File.Exists(next)) File.Delete(next); }
        }

        public virtual void Restart(string exe) { using (Process.Start(new ProcessStartInfo(exe, After + " " + Process.GetCurrentProcess().Id) { UseShellExecute = false })) { } }

        internal static void WaitFor(string process)
        {
            int id;
            if (!int.TryParse(process, out id)) return;
            try { using (var p = Process.GetProcessById(id)) p.WaitForExit(20000); }
            catch (ArgumentException) { } // already closed
        }

        // The file before the update takes its name back.
        public virtual void Undo(string exe)
        {
            if (!File.Exists(exe + ".old")) return;
            File.Delete(exe);
            File.Move(exe + ".old", exe);
        }

        internal static void CleanUp(string exe)
        {
            try { File.Delete(exe + ".old"); }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }
        }
    }

    public partial class MainWindow
    {
        Release found;
        string updateText = "";
        bool asking, updating;
        double nextUpdate;

        void BuildUpdates()
        {
            Option("Updates", on => { config.Updates = on; SaveConfig(); });
            Get<Button>("CheckUpdate").Click += async (s, e) => { if (Updater.IsNewer(found)) await UpdateNow(); else await AskForUpdate(true); };
        }

        void ShowUpdate()
        {
            Get<CheckBox>("Updates").IsChecked = config.Updates;
            var button = Get<Button>("CheckUpdate");
            bool newer = Updater.IsNewer(found);
            button.Content = newer ? (found.Address != null ? L.T("Update") : L.T("Open the page")) : L.T("Check now");
            button.Style = Ui.Res<Style>(newer ? "Primary" : "Button");
            button.IsEnabled = !asking && !updating;
            var text = Get<TextBlock>("UpdateText");
            text.Text = updating || !newer ? updateText : L.T("Version {0} is available.", found.Number);
            text.Visibility = text.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        async void LookForUpdate()
        {
            var today = DateTime.Now.ToString("yyyy-MM-dd");
            if (!config.Updates || config.AskedOn == today) return;
            if (!await AskForUpdate(false)) return;
            config.AskedOn = today;
            if (File.Exists(ConfigPath)) SaveConfig(); // nothing is written before the first setting
        }

        internal async Task<bool> AskForUpdate(bool wanted)
        {
            if (asking || updating) return false;
            asking = true;
            updateText = wanted ? L.T("One moment") : "";
            ShowUpdate();
            Exception error = null;
            try { found = await Task.Run(() => services.Updater.Ask()); }
            catch (Exception e) { error = e; }
            asking = false;
            updateText = !wanted ? "" : error != null ? L.T("GitHub can't be reached: {0}", error.Message) : L.T("You have the latest version.");
            ShowUpdate();
            if (!wanted && Updater.IsNewer(found)) Toast(L.T("Version {0} is available.", found.Number), found.Address != null ? L.T("Update") : L.T("Open the page"), async () => await UpdateNow());
            return error == null;
        }

        internal async Task UpdateNow()
        {
            if (updating || !Updater.IsNewer(found)) return;
            if (found.Address == null) { Process.Start(found.Page); return; }
            if (Installing || Busy) { Toast(L.T("One moment"), isProblem: true); return; }
            updating = true;
            Exception error = null;
            try { await Task.Run(() => services.Updater.Install(found, exe, p => Dispatcher.BeginInvoke(new Action(() => { updateText = L.T("Downloading, {0}%", Math.Round(p * 100)); if (updating) ShowUpdate(); })))); }
            catch (Exception e) { error = e; }
            updating = false;
            updateText = "";
            ShowUpdate();
            if (error != null) { NotInstalled(error); return; }
            bool was = state == RunState.Running;
            await StopAsync();
            try { services.Updater.Restart(exe); }
            catch (Exception e) { error = e; }
            if (error == null) { Close(); return; }
            try { services.Updater.Undo(exe); }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }
            if (was) ToggleRun();
            NotInstalled(error);
        }

        void NotInstalled(Exception error) { Toast(L.T("The new version could not be installed: {0}", error.Message), L.T("Open the page"), () => Process.Start(found.Page), true); }
    }
}
