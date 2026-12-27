using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace MoreBetter
{
    // A profile of the library, made by someone for a game.
    sealed class Book
    {
        public const int MostGame = 60, MostName = 40, MostAbout = 400;

        public string Id, Game, Name, About, By, Keys, Code;
        // False: made from the usual keys of the game, by someone who didn't play it with this profile.
        public bool Tried;
        // As it is for this keyboard. Only to look at: Open gives one to keep.
        public Profile Inside;

        public Profile Open(string keyboard, List<Rule> off)
        {
            var p = Config.Import(ShareCode.Read(Code), off)[0];
            Letters.Move(p, Keys, keyboard);
            p.Name = Name;
            p.GameTitle = p.Game.Length > 0 ? Game : "";
            p.Repair();
            return p;
        }

        // The profiles of the players have the number of their request. The others came with the library.
        public int Request { get { int n; return int.TryParse(Id, NumberStyles.None, CultureInfo.InvariantCulture, out n) ? n : 0; } }

        public bool Matches(string text)
        {
            var asked = Lookup.Cut(text);
            var words = Lookup.Cut(Game + " " + Name + " " + About + " " + By);
            return asked.All(a => words.Any(w => w.StartsWith(a, StringComparison.Ordinal) || a.Length > 3 && Lookup.Near(a, w)));
        }

        // For the running programs and the profiles that already have a game.
        public bool IsFor(ICollection<string> programs) { return Inside.Game.Length > 0 && programs.Contains(Inside.Game, StringComparer.OrdinalIgnoreCase); }
    }

    // Letters are not at the same place on every keyboard, and games look at the place.
    static class Letters
    {
        static readonly int[] Places = new[] { 0x29 }.Concat(Enumerable.Range(0x02, 12)).Concat(Enumerable.Range(0x10, 12)).Concat(Enumerable.Range(0x1E, 11)).Concat(new[] { 0x2B }).Concat(Enumerable.Range(0x2C, 10)).Concat(new[] { 0x56 }).ToArray();

        // The key at each place, two characters for each.
        public static string Mine() { return string.Concat(Places.Select(p => (Pc.Map((uint)p, 1) & 0xFF).ToString("X2"))); }

        static bool IsValid(string keys) { return keys != null && keys.Length == Places.Length * 2 && Regex.IsMatch(keys, "^[0-9A-F]+$"); }

        // Written next to a code.
        public static string In(string text) { return Regex.Match(text ?? "", "(?<![A-Za-z0-9+/-])[0-9A-F]{" + Places.Length * 2 + "}(?![A-Za-z0-9+/])").Value; }

        // Nothing changes when one of the keyboards is not known.
        public static bool Differ(string from, string to) { return IsValid(from) && IsValid(to) && from != to; }

        public static bool Move(Profile p, string from, string to)
        {
            if (!Differ(from, to)) return false;
            var moved = new Dictionary<int, int>();
            for (int i = 0; i < from.Length; i += 2)
            {
                int a = int.Parse(from.Substring(i, 2), NumberStyles.HexNumber), b = int.Parse(to.Substring(i, 2), NumberStyles.HexNumber);
                if (a != 0 && b != 0 && !moved.ContainsKey(a)) moved[a] = b;
            }
            bool changed = false;
            Func<string, string> move = text => Regex.Replace(text ?? "", @"(?<![A-Za-z0-9])K(\d{1,3})(?![0-9])", m =>
            {
                int to2;
                if (!moved.TryGetValue(int.Parse(m.Groups[1].Value), out to2) || "K" + to2 == m.Value) return m.Value;
                changed = true;
                return "K" + to2;
            });
            foreach (var r in p.Rules)
            {
                r.Target = move(r.Target);
                r.Macro = move(r.Macro);
                // The names of the choices of a radial menu are left alone.
                r.Wheel = string.Join(",", (r.Wheel ?? "").Split(',').Select(s => { int at = s.IndexOf('='); return at < 0 ? s : s.Substring(0, at) + move(s.Substring(at)); }));
            }
            return changed;
        }
    }

    // The list of the library, a file next to the website.
    public class Librarian
    {
        const string Place = "docs/library/list.json";
        internal static readonly string[] Addresses = { "https://raw.githubusercontent.com/XaMel17/" + Updater.Project + "/main/" + Place, "https://xamel17.github.io/" + Updater.Project + "/library/list.json" };
        const int MostBytes = 8000000;

        // Nothing about this PC or its controllers is in the request.
        public virtual string Fetch()
        {
            for (int i = 0; ; i++)
            {
                try
                {
                    var request = (HttpWebRequest)WebRequest.Create(Addresses[i]);
                    request.UserAgent = "DS4WindowsMoreBetter";
                    request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                    request.Timeout = request.ReadWriteTimeout = 12000;
                    using (var answer = request.GetResponse())
                    using (var from = answer.GetResponseStream())
                    using (var text = new MemoryStream())
                    {
                        var part = new byte[16384];
                        for (int n; (n = from.Read(part, 0, part.Length)) > 0; text.Write(part, 0, n)) if (text.Length > MostBytes) throw new InvalidDataException();
                        return Encoding.UTF8.GetString(text.ToArray());
                    }
                }
                catch (Exception e) { if (!(e is WebException || e is IOException || e is InvalidDataException) || i == Addresses.Length - 1) throw; }
            }
        }

        // What can't be read is left out: it may be for a newer version of the tool.
        internal static List<Book> Read(string json, string language, string keyboard)
        {
            var root = new JavaScriptSerializer { MaxJsonLength = MostBytes }.DeserializeObject(json) as Dictionary<string, object>;
            object list;
            if (root == null || !root.TryGetValue("profiles", out list) || !(list is IEnumerable)) throw new FormatException();
            var books = new List<Book>();
            foreach (var x in ((IEnumerable)list).OfType<Dictionary<string, object>>())
            {
                object tried, words;
                var book = new Book { Id = Text(x, "id", 60), Game = Text(x, "game", Book.MostGame), Name = Text(x, "name", Book.MostName), About = Text(x, "about", Book.MostAbout), By = Text(x, "by", 40), Keys = Text(x, "keys", 200), Code = Text(x, "code", int.MaxValue) };
                book.Tried = !x.TryGetValue("tried", out tried) || !false.Equals(tried);
                // The first ones come with their translations: game, name, about.
                if (x.TryGetValue("in", out words) && words is Dictionary<string, object> && ((Dictionary<string, object>)words).TryGetValue(language, out words))
                {
                    var own = words is IEnumerable ? ((IEnumerable)words).OfType<string>().ToList() : new List<string>();
                    if (own.Count == 3) { book.Game = Tidy(own[0], Book.MostGame); book.Name = Tidy(own[1], Book.MostName); book.About = Tidy(own[2], Book.MostAbout); }
                }
                if (book.Id.Length == 0 || book.Game.Length == 0 || book.Name.Length == 0) continue;
                try { book.Inside = book.Open(keyboard, null); }
                catch (Exception e) { if (!(e is FormatException || e is ArgumentException || e is InvalidOperationException)) throw; continue; }
                books.Add(book);
            }
            return books.GroupBy(b => b.Id).Select(g => g.Last()).ToList();
        }

        static string Text(Dictionary<string, object> from, string name, int most) { object v; return from.TryGetValue(name, out v) ? Tidy(v as string, most) : ""; }

        // Written by anybody: no hidden characters, none that turns a line around, and not too long.
        internal static string Tidy(string text, int most)
        {
            text = Regex.Replace((text ?? "").Replace("\r\n", "\n"), @"[\p{Cc}\p{Cf}\p{Co}\p{Cn}-[\n]]|[\uD800-\uDBFF](?![\uDC00-\uDFFF])|(?<![\uD800-\uDBFF])[\uDC00-\uDFFF]", "").Trim();
            return text.Length <= most ? text : text.Substring(0, char.IsHighSurrogate(text[most - 1]) ? most - 1 : most).TrimEnd();
        }
    }

    // What a profile does, read in the profile itself and not in what its author says.
    static class Contents
    {
        public static List<KeyValuePair<string, string>> Of(Profile p)
        {
            var lines = new List<KeyValuePair<string, string>>();
            Action<string, string> add = (what, does) => lines.Add(new KeyValuePair<string, string>(what, does));
            Action<string, StickSettings> stick = (name, s) => { if (!s.IsDefault()) add(name, s.Use != StickUse.Stick ? StickCard.NameOf(s.Use) : L.T("own settings")); };
            stick(L.T("Left stick"), p.LeftStick);
            stick(L.T("Right stick"), p.RightStick);
            if (!p.LeftTrigger.IsDefault() || !p.RightTrigger.IsDefault() || p.SwapTriggers) add(L.T("Triggers"), L.T("own settings"));
            if (!p.Gyro.IsDefault()) add(L.T("Gyroscope"), p.Gyro.Use == GyroUse.Mouse ? L.T("Mouse") : p.Gyro.Use == GyroUse.Wheel ? L.T("Steering wheel") : L.T("Stick"));
            if (!p.Touch.IsDefault()) add(L.T("Touchpad"), p.Touch.Use == TouchUse.Stick ? L.T("Stick") : L.T("Mouse"));
            if (p.Vibration != 100 || p.SwapMotors || p.EndVibration || p.TriggerShake || !p.Sound.IsDefault()) add(L.T("Vibration"), L.T("own settings"));
            foreach (var r in p.Rules) add(Labels.Source(r), Labels.Action(r, true));
            return lines;
        }
    }

    // A profile offered to the library: a page of GitHub already filled in, that its author sends.
    static class Offer
    {
        internal const string PasteHere = "(paste the code of the profile here)";

        public static string Title(string game, string name) { return "Library: " + game + ", " + name; }

        public static string Body(string game, string name, string about, string keys, string code)
        {
            // A line that starts with ### would look like a title of this page.
            about = Regex.Replace(about, "(?m)^[#\\s]+", "");
            return "### Game\n\n" + game + "\n\n### Name\n\n" + name + "\n\n### What it does\n\n" + about + "\n\n### Keyboard\n\n" + keys + "\n\n### Code\n\n```\n" + (code ?? PasteHere) + "\n```\n";
        }
    }
}
