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
        internal const string After = "--after", GoOn = "--go-on", Owner = "https://github.com/XaMel17/", Project = "DS4-Windows-More-Better";
        const string Latest = "https://api.github.com/repos/XaMel17/" + Project + "/releases/latest";

        // This program has just replaced another version, which was running.
        internal static bool Resumes;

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

        public virtual void Restart(string exe, bool running) { using (Process.Start(new ProcessStartInfo(exe, After + " " + Process.GetCurrentProcess().Id + (running ? " " + GoOn : "")) { UseShellExecute = false })) { } }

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
            Option("Updates", on => { config.Updates = on; SaveConfig(); if (on) LookForUpdate(true); else ShowOffer(false); });
            Get<Button>("CheckUpdate").Click += async (s, e) => await UpdateNow();
            Get<Button>("OfferInstall").Click += async (s, e) => await UpdateNow();
            Get<Button>("OfferNews").Click += (s, e) => Process.Start(found.Page);
            Get<Button>("OfferLater").Click += (s, e) => PutOff();
            Get<Button>("OfferClose").Click += (s, e) => PutOff();
        }

        static string Today { get { return DateTime.Now.ToString("yyyy-MM-dd"); } }

        void PutOff()
        {
            ShowOffer(false);
            config.LaterOn = Today;
            SaveConfig();
        }

        void ShowOffer(bool show)
        {
            var offer = Get<FrameworkElement>("Offer");
            bool was = offer.Visibility == Visibility.Visible;
            offer.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (show && !was) Motion.Enter(offer, 0, 16);
            PlaceToast();
        }

        // Above the offer and the buttons of the editor.
        void PlaceToast()
        {
            var offer = Get<FrameworkElement>("Offer");
            double free = EditorOpen ? 84 : 24;
            offer.Margin = new Thickness(0, 0, 24, free);
            offer.UpdateLayout();
            toast.Margin = new Thickness(0, 0, 0, free + (offer.Visibility == Visibility.Visible ? offer.ActualHeight + 12 : 0));
        }

        void ShowUpdate()
        {
            Get<CheckBox>("Updates").IsChecked = config.Updates;
            bool newer = Updater.IsNewer(found);
            var install = newer && found.Address == null ? L.T("Open the page") : L.T("Install");
            foreach (var name in new[] { "CheckUpdate", "OfferInstall" }) { Get<Button>(name).Content = install; Get<Button>(name).IsEnabled = !updating; }
            Get<Button>("CheckUpdate").Visibility = newer ? Visibility.Visible : Visibility.Collapsed;
            Get<Button>("OfferLater").IsEnabled = Get<Button>("OfferClose").IsEnabled = !updating;
            var text = Get<TextBlock>("UpdateText");
            text.Text = !newer ? "" : updating ? updateText : L.T("Version {0} is available.", found.Number);
            text.Visibility = text.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            Get<TextBlock>("OfferText").Text = !newer ? "" : updating ? updateText : L.T("Version {0} is out, you have {1}. You can also keep yours.", found.Number, Release.Short(Updater.Mine));
            Get<FrameworkElement>("OfferTrack").Visibility = updating ? Visibility.Visible : Visibility.Collapsed;
        }

        // The page is asked when the tool opens, then once a day if it stays open.
        async void LookForUpdate(bool opening)
        {
            if (!config.Updates || !opening && config.AskedOn == Today) return;
            if (!await AskForUpdate()) return;
            config.AskedOn = Today;
            if (File.Exists(ConfigPath)) SaveConfig(); // nothing is written before the first setting
        }

        internal async Task<bool> AskForUpdate()
        {
            if (asking || updating) return false;
            asking = true;
            bool answered = false;
            try { found = await Task.Run(() => services.Updater.Ask()); answered = true; }
            catch (Exception) { } // no network: asked again later
            asking = false;
            ShowUpdate();
            if (answered) ShowOffer(config.Updates && Updater.IsNewer(found) && config.LaterOn != Today);
            return answered;
        }

        internal async Task UpdateNow()
        {
            if (updating || !Updater.IsNewer(found)) return;
            if (found.Address == null) { Process.Start(found.Page); return; }
            if (Installing || Busy) { Toast(L.T("One moment"), isProblem: true); return; }
            updating = true;
            updateText = L.T("Downloading, {0}%", 0);
            Get<FrameworkElement>("OfferDone").Width = 0;
            ShowUpdate();
            Exception error = null;
            try { await Task.Run(() => services.Updater.Install(found, exe, p => Dispatcher.BeginInvoke(new Action(() => Downloading(p))))); }
            catch (Exception e) { error = e; }
            updating = false;
            updateText = "";
            ShowUpdate();
            if (error != null) { NotInstalled(error); return; }
            bool was = state == RunState.Running;
            await StopAsync();
            try { services.Updater.Restart(exe, was); }
            catch (Exception e) { error = e; }
            if (error == null) { Close(); return; }
            try { services.Updater.Undo(exe); }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }
            if (was) ToggleRun();
            NotInstalled(error);
        }

        void Downloading(double part)
        {
            if (!updating) return;
            updateText = L.T("Downloading, {0}%", Math.Round(part * 100));
            Get<FrameworkElement>("OfferDone").Width = Get<FrameworkElement>("OfferTrack").ActualWidth * part;
            ShowUpdate();
        }

        void NotInstalled(Exception error) { Toast(L.T("The new version could not be installed: {0}", error.Message), L.T("Open the page"), () => Process.Start(found.Page), true); }
    }
}
