using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace G7ProTurbo
{
    // Percentages. The defaults change nothing.
    public class StickSettings
    {
        public const int MaxDeadZone = 40, MinOuter = 60, MaxAntiDead = 30, MaxCurve = 100;

        public int DeadZone;
        public int Outer = 100;
        // negative = faster, positive = more precise
        public int Curve;
        // cancels the game's own dead zone
        public int AntiDead;
        public bool InvertX, InvertY;

        public bool IsDefault() { return DeadZone == 0 && Outer == 100 && Curve == 0 && AntiDead == 0 && !InvertX && !InvertY; }

        public void Repair()
        {
            DeadZone = Math.Max(0, Math.Min(MaxDeadZone, DeadZone));
            Outer = Math.Max(MinOuter, Math.Min(100, Outer));
            Curve = Math.Max(-MaxCurve, Math.Min(MaxCurve, Curve));
            AntiDead = Math.Max(0, Math.Min(MaxAntiDead, AntiDead));
        }

        public static double Tilt(short x, short y) { return Math.Sqrt((double)x * x + (double)y * y) / short.MaxValue; }

        public double Respond(double tilt)
        {
            double low = DeadZone / 100.0, high = Outer / 100.0;
            if (tilt <= low) return 0;
            double t = Math.Pow(Math.Min(1, (tilt - low) / (high - low)), Math.Pow(2, Curve * 1.5 / 100));
            return AntiDead / 100.0 + t * (1 - AntiDead / 100.0);
        }

        public void Apply(ref short x, ref short y)
        {
            if (IsDefault()) return;
            double tilt = Tilt(x, y), wanted = Respond(tilt);
            double k = tilt <= 0 ? 0 : (wanted >= 1 ? Math.Max(1, tilt) : wanted) / tilt;
            x = Limit(x * k * (InvertX ? -1 : 1));
            y = Limit(y * k * (InvertY ? -1 : 1));
        }

        static short Limit(double v) { return (short)Math.Round(Math.Max(-short.MaxValue, Math.Min(short.MaxValue, v))); }
    }

    public class TriggerSettings
    {
        public const int MaxStart = 60, MinEnd = 20, MinTravel = 10;

        public int Start, End = 100;
        public bool Instant;

        public bool IsDefault() { return Start == 0 && End == 100 && !Instant; }

        public void Repair()
        {
            Start = Math.Max(0, Math.Min(MaxStart, Start));
            End = Math.Max(Math.Max(MinEnd, Start + MinTravel), Math.Min(100, End));
        }

        public byte Apply(byte v, ref bool on)
        {
            if (IsDefault()) return v;
            double p = v * 100 / 255.0;
            // Released a little lower than pressed, so a trembling finger does not fire twice.
            on = v > 0 && p > (on ? Start - 3 : Start);
            if (Instant) return on ? (byte)255 : (byte)0;
            return p <= Start ? (byte)0 : p >= End ? (byte)255 : (byte)Math.Round((p - Start) / (End - Start) * 255);
        }
    }

    public class Profile
    {
        public string Name = "Main";
        public string Game = "", GameTitle = "";
        public List<Rule> Rules = new List<Rule>();
        public StickSettings LeftStick = new StickSettings(), RightStick = new StickSettings();
        public TriggerSettings LeftTrigger = new TriggerSettings(), RightTrigger = new TriggerSettings();
        public bool SwapSticks, SwapTriggers;
        public int Vibration = 100;

        public bool IsPlain()
        {
            return LeftStick.IsDefault() && RightStick.IsDefault() && LeftTrigger.IsDefault() && RightTrigger.IsDefault() && !SwapSticks && !SwapTriggers && Vibration == 100;
        }

        // The file can be edited by hand or come from someone else.
        public void Repair()
        {
            Name = string.IsNullOrWhiteSpace(Name) ? L.T("Profile") : Name.Trim();
            if (Name.Length > 40) Name = Name.Substring(0, 40);
            Game = Game ?? ""; GameTitle = GameTitle ?? "";
            Rules = (Rules ?? new List<Rule>()).Where(r => r != null).ToList();
            foreach (var r in Rules) { r.Source = r.Source ?? ""; r.Target = r.Target ?? ""; r.Macro = r.Macro ?? ""; if (r.Validate() != null) r.Enabled = false; }
            LeftStick = LeftStick ?? new StickSettings(); RightStick = RightStick ?? new StickSettings();
            LeftTrigger = LeftTrigger ?? new TriggerSettings(); RightTrigger = RightTrigger ?? new TriggerSettings();
            LeftStick.Repair(); RightStick.Repair(); LeftTrigger.Repair(); RightTrigger.Repair();
            Vibration = Math.Max(0, Math.Min(100, Vibration));
        }

        public Profile Clone()
        {
            var json = new JavaScriptSerializer();
            return json.Deserialize<Profile>(json.Serialize(this));
        }
    }

    public class Shaper
    {
        bool left, right;

        public Pad Shape(Pad p, Profile s)
        {
            s.LeftStick.Apply(ref p.LX, ref p.LY);
            s.RightStick.Apply(ref p.RX, ref p.RY);
            p.LT = s.LeftTrigger.Apply(p.LT, ref left);
            p.RT = s.RightTrigger.Apply(p.RT, ref right);
            if (s.SwapSticks) { short x = p.LX, y = p.LY; p.LX = p.RX; p.LY = p.RY; p.RX = x; p.RY = y; }
            if (s.SwapTriggers) { byte t = p.LT; p.LT = p.RT; p.RT = t; }
            return p;
        }
    }

    public class Config
    {
        public bool HideRealController = true;
        public string Language = L.English;
        public bool StartOnOpen, MinimizeToTray, ShowMap;
        // Games see a PS4 controller instead of an Xbox 360 one.
        public bool PlayStation;
        // Product ID of the preferred controller, empty for automatic.
        public string Controller = "";
        public string Theme = "", Accent = "";
        public List<Profile> Profiles = new List<Profile>();
        public int Current;
        public Dictionary<string, string> Names = new Dictionary<string, string>();
        // Rear buttons recognised by the user: L4 => KEY:97.
        public Dictionary<string, string> Rear = new Dictionary<string, string>();
        public double[] Window = new double[0];
        public bool Maximized;
        // Versions before 3 had a single list of rules.
        public List<Rule> Rules;

        [ScriptIgnore] public Profile Profile { get { return Profiles[Current]; } }

        public Config() { Repair(); }

        void Repair()
        {
            Profiles = (Profiles ?? new List<Profile>()).Where(p => p != null).ToList();
            if (Rules != null && Profiles.All(p => p.Rules == null || p.Rules.Count == 0)) Profiles = new List<Profile> { new Profile { Rules = Rules } };
            Rules = null;
            if (Profiles.Count == 0) Profiles.Add(new Profile());
            foreach (var p in Profiles) p.Repair();
            Language = Language == L.French ? L.French : L.English;
            Current = Math.Max(0, Math.Min(Profiles.Count - 1, Current));
            Names = Names ?? new Dictionary<string, string>();
            Rear = (Rear ?? new Dictionary<string, string>()).Where(r => GamepadView.RearNames.Contains(r.Key) && !string.IsNullOrEmpty(r.Value)).GroupBy(r => r.Value).ToDictionary(g => g.First().Key, g => g.Key);
            Window = Window ?? new double[0];
            Controller = Controller ?? "";
            Theme = Palette.Find(Theme).Id;
            System.Windows.Media.Color ignored;
            if (!Palette.TryParse(Accent, out ignored)) Accent = "";
        }

        public static Config Parse(string text)
        {
            var c = new JavaScriptSerializer().Deserialize<Config>(text) ?? new Config();
            c.Repair();
            return c;
        }

        public static Config Load(string path) { return File.Exists(path) ? Parse(File.ReadAllText(path)) : new Config(); }

        public void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, ToText());
            if (!File.Exists(path)) { File.Move(tmp, path); return; }
            try { File.Replace(tmp, path, null); }
            catch (IOException) { File.Copy(tmp, path, true); File.Delete(tmp); } // an antivirus can hold the old file for a moment
        }

        public string ToText() { return new JavaScriptSerializer().Serialize(this); }

        public static Config ParseBackup(string text)
        {
            var root = new JavaScriptSerializer().DeserializeObject(text) as Dictionary<string, object>;
            if (root == null || !root.ContainsKey("Profiles") || !root.ContainsKey("HideRealController")) throw new FormatException();
            return Parse(text);
        }

        // Everything but the place of the window.
        public void Take(Config from)
        {
            foreach (var field in GetType().GetFields().Where(f => f.Name != "Window" && f.Name != "Maximized" && !f.IsStatic)) field.SetValue(this, field.GetValue(from));
        }

        public static List<Profile> Import(string text)
        {
            var json = new JavaScriptSerializer();
            var root = json.DeserializeObject(text) as Dictionary<string, object>;
            if (root == null) throw new FormatException(L.T("This file doesn't contain a profile."));
            if (root.ContainsKey("Profiles") || root.ContainsKey("HideRealController")) return Parse(text).Profiles;
            if (!root.ContainsKey("Rules") && !root.ContainsKey("LeftStick")) throw new FormatException(L.T("This file doesn't contain a profile."));
            var p = json.Deserialize<Profile>(text);
            p.Repair();
            return new List<Profile> { p };
        }
    }
}
