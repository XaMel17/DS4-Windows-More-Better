using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace MoreBetter
{
    // Copies of the settings made while they change, to go back to those of the last days.
    class History
    {
        const string Form = "yyyy-MM-dd HH-mm-ss";
        const int Recent = 6, Days = 10;
        internal static int EveryMinutes = 30;

        public class Copy { public string File; public DateTime On; }

        readonly string folder;
        public History(string folder) { this.folder = folder; }

        // The newest first.
        public List<Copy> All()
        {
            if (!Directory.Exists(folder)) return new List<Copy>();
            DateTime on;
            return Directory.GetFiles(folder, "*.json")
                .Select(f => DateTime.TryParseExact(Path.GetFileNameWithoutExtension(f), Form, CultureInfo.InvariantCulture, DateTimeStyles.None, out on) ? new Copy { File = f, On = on } : null)
                .Where(c => c != null).OrderByDescending(c => c.On).ToList();
        }

        // Keeps the file as it is before the new settings replace it, except when little time has passed or nothing real changes.
        public void Keep(string file, Config next)
        {
            if (!File.Exists(file)) return;
            var all = All();
            if (all.Count > 0 && Math.Abs((DateTime.Now - all[0].On).TotalMinutes) < EveryMinutes) return;
            var text = File.ReadAllText(file);
            string before = Matter(text);
            if (before == null || before == Matter(next.ToText()) || all.Count > 0 && before == Matter(File.ReadAllText(all[0].File))) return;
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, File.GetLastWriteTime(file).ToString(Form, CultureInfo.InvariantCulture) + ".json"), text);
            Sort();
        }

        // The last ones, then one a day.
        void Sort()
        {
            var all = All();
            var kept = all.Take(Recent).Concat(all.GroupBy(c => c.On.Date).Select(g => g.First()).Take(Days)).ToList();
            foreach (var c in all.Except(kept)) File.Delete(c.File);
        }

        // Without what changes by itself: the window, the profile in use, the questions already asked. Null when it can't be read.
        static string Matter(string text)
        {
            Config c;
            try { c = Config.ParseBackup(text); }
            catch (Exception) { return null; }
            c.Window = new double[0];
            c.Maximized = c.ShowMap = false;
            c.Controller = c.AskedOn = c.LaterOn = "";
            c.Current = 0;
            foreach (var p in c.Pads) p.Profile = "";
            return c.ToText();
        }
    }
}
