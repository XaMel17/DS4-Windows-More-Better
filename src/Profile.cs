using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace MoreBetter
{
    static class Fields
    {
        public static void Copy(object from, object to)
        {
            foreach (var f in from.GetType().GetFields().Where(f => !f.IsStatic)) f.SetValue(to, f.GetValue(from));
        }
    }

    public enum StickUse { Stick, Mouse, Scroll, Keys, Arrows, Flick }

    // Percentages. The defaults change nothing.
    public class StickSettings
    {
        public const int MaxDeadZone = 40, MinOuter = 60, MaxAntiDead = 30, MaxCurve = 100, MinMax = 40, MaxTurn = 45, MaxCentre = 20, MaxSteady = 10;

        public int DeadZone;
        public int Outer = 100;
        // negative = faster, positive = more precise
        public int Curve;
        // cancels the game's own dead zone
        public int AntiDead;
        public bool InvertX, InvertY;
        // Highest value sent, and rotation in degrees to the right.
        public int Max = 100, Turn;
        // Position at rest of a worn stick, and size of the trembling to ignore.
        public int CentreX, CentreY, Steady;
        // Square: the corners reach the maximum both ways. Cross: a dead zone for each direction. Snap: no rebound when let go.
        public bool Square, Cross, Snap;
        public StickUse Use;
        // Of the mouse or the scrolling. FlickTurn: mouse distance of a full turn in the game, in pixels.
        public int Speed = 100, FlickTurn = 5000;

        public bool IsDefault() { return Use == StickUse.Stick && IsPlain() && Steady == 0 && !Snap; }
        bool IsPlain() { return DeadZone == 0 && Outer == 100 && Curve == 0 && AntiDead == 0 && !InvertX && !InvertY && Max == 100 && Turn == 0 && CentreX == 0 && CentreY == 0 && !Square && !Cross; }
        // Settings shown under "More settings".
        public bool HasMore() { return Max != 100 || Turn != 0 || CentreX != 0 || CentreY != 0 || Steady != 0 || Square || Cross || Snap; }

        static int Within(int v, int low, int high) { return Math.Max(low, Math.Min(high, v)); }

        public void Repair()
        {
            DeadZone = Within(DeadZone, 0, MaxDeadZone);
            Outer = Within(Outer, MinOuter, 100);
            Curve = Within(Curve, -MaxCurve, MaxCurve);
            AntiDead = Within(AntiDead, 0, MaxAntiDead);
            Max = Within(Max, MinMax, 100);
            Turn = Within(Turn, -MaxTurn, MaxTurn);
            CentreX = Within(CentreX, -MaxCentre, MaxCentre);
            CentreY = Within(CentreY, -MaxCentre, MaxCentre);
            Steady = Within(Steady, 0, MaxSteady);
            if (!Enum.IsDefined(typeof(StickUse), Use)) Use = StickUse.Stick;
            Speed = Within(Speed, 10, 400);
            FlickTurn = Within(FlickTurn, 500, 30000);
        }

        public static double Tilt(short x, short y) { return Math.Sqrt((double)x * x + (double)y * y) / short.MaxValue; }

        public double Respond(double tilt)
        {
            double low = DeadZone / 100.0, high = Outer / 100.0, first = AntiDead / 100.0;
            if (tilt <= low) return 0;
            double t = Math.Pow(Math.Min(1, (tilt - low) / (high - low)), Math.Pow(2, Curve * 1.5 / 100));
            return first + t * (Max / 100.0 - first);
        }

        // From the real centre, which may not be zero, to each end.
        static double Recentre(double v, int centre)
        {
            double c = centre / 100.0;
            return c == 0 ? v : (v - c) / (v > c ? 1 - c : 1 + c);
        }

        double OneWay(double v) { double low = DeadZone / 100.0; return Math.Abs(v) <= low ? 0 : (v - Math.Sign(v) * low) / (1 - low); }

        public void Apply(ref short x, ref short y)
        {
            if (IsPlain()) return;
            double a = Recentre(x / 32767.0, CentreX), b = Recentre(y / 32767.0, CentreY);
            if (Turn != 0)
            {
                double angle = -Turn * Math.PI / 180, cos = Math.Cos(angle), sin = Math.Sin(angle), old = a;
                a = a * cos - b * sin;
                b = old * sin + b * cos;
            }
            if (Cross) { a = OneWay(a); b = OneWay(b); }
            double tilt = Math.Sqrt(a * a + b * b);
            // The dead zone is already taken away from each direction.
            double wanted = tilt <= 0 ? 0 : Respond(Cross ? (DeadZone + tilt * (100 - DeadZone)) / 100 : tilt);
            double k = tilt <= 0 ? 0 : (wanted >= 1 ? Math.Max(1, tilt) : wanted) / tilt;
            if (Square && tilt > 0) { double most = Math.Max(Math.Abs(a), Math.Abs(b)); k = Math.Min(k * tilt, 1) / most; }
            x = Limit(a * k * 32767 * (InvertX ? -1 : 1));
            y = Limit(b * k * 32767 * (InvertY ? -1 : 1));
        }

        static short Limit(double v) { return (short)Math.Round(Math.Max(-short.MaxValue, Math.Min(short.MaxValue, v))); }
    }

    // Resistance added to the triggers of a PS5 controller.
    public enum TriggerFeel { None, Stiff, Click, Shake }

    public class TriggerSettings
    {
        public const int MaxStart = 60, MinEnd = 20, MinTravel = 10, MaxFirst = 60, MinMax = 40;

        public int Start, End = 100;
        public bool Instant;
        // First and highest value sent, and response like the one of the sticks.
        public int First, Max = 100, Curve;
        public TriggerFeel Feel;
        public int Force = 60;

        public bool IsDefault() { return IsPlain() && Feel == TriggerFeel.None; }
        bool IsPlain() { return Start == 0 && End == 100 && !Instant && First == 0 && Max == 100 && Curve == 0; }
        public bool HasMore() { return First != 0 || Max != 100 || Curve != 0; }

        public void Repair()
        {
            Start = Math.Max(0, Math.Min(MaxStart, Start));
            End = Math.Max(Math.Max(MinEnd, Start + MinTravel), Math.Min(100, End));
            Max = Math.Max(MinMax, Math.Min(100, Max));
            First = Math.Max(0, Math.Min(Math.Min(MaxFirst, Max), First));
            Curve = Math.Max(-StickSettings.MaxCurve, Math.Min(StickSettings.MaxCurve, Curve));
            if (!Enum.IsDefined(typeof(TriggerFeel), Feel)) Feel = TriggerFeel.None;
            Force = Math.Max(10, Math.Min(100, Force));
        }

        public byte Apply(byte v, ref bool on)
        {
            if (IsPlain()) return v;
            double p = v * 100 / 255.0;
            // Released a little lower than pressed, so a trembling finger does not fire twice.
            on = v > 0 && p > (on ? Start - 3 : Start);
            if (Instant) return on ? (byte)Math.Round(Max * 255 / 100.0) : (byte)0;
            if (p <= Start) return 0;
            double t = Math.Pow(Math.Min(1, (p - Start) / (End - Start)), Math.Pow(2, Curve * 1.5 / 100));
            return (byte)Math.Round((First + t * (Max - First)) * 255 / 100);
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
        public const int MaxVibration = 200;
        public int Vibration = 100;
        // The two motors exchanged, and a vibration that a game forgot to end cut after a few seconds.
        public bool SwapMotors, EndVibration;
        public GyroSettings Gyro = new GyroSettings();
        public TouchSettings Touch = new TouchSettings();
        // Colour of the light when each profile has its own.
        public string Light = "";
        // Started when the profile comes on.
        public string Program = "";

        public bool HasMotion() { return !Gyro.IsDefault() || !Touch.IsDefault(); }

        public bool IsPlain()
        {
            return !HasMotion() && !SwapMotors && !EndVibration && LeftStick.IsDefault() && RightStick.IsDefault() && LeftTrigger.IsDefault() && RightTrigger.IsDefault() && !SwapSticks && !SwapTriggers && Vibration == 100;
        }

        // The file can be edited by hand or come from someone else.
        public void Repair()
        {
            Name = string.IsNullOrWhiteSpace(Name) ? L.T("Profile") : Name.Trim();
            if (Name.Length > 40) Name = Name.Substring(0, 40);
            Game = Game ?? ""; GameTitle = GameTitle ?? ""; Program = Program ?? "";
            if (!LightShow.Knows(Light)) Light = "";
            Rules = (Rules ?? new List<Rule>()).Where(r => r != null).ToList();
            foreach (var r in Rules) r.Repair();
            LeftStick = LeftStick ?? new StickSettings(); RightStick = RightStick ?? new StickSettings();
            LeftTrigger = LeftTrigger ?? new TriggerSettings(); RightTrigger = RightTrigger ?? new TriggerSettings();
            LeftStick.Repair(); RightStick.Repair(); LeftTrigger.Repair(); RightTrigger.Repair();
            Gyro = Gyro ?? new GyroSettings(); Touch = Touch ?? new TouchSettings();
            Gyro.Repair(); Touch.Repair();
            Vibration = Math.Max(0, Math.Min(MaxVibration, Vibration));
        }

        public Profile Clone()
        {
            var json = new JavaScriptSerializer();
            return json.Deserialize<Profile>(json.Serialize(this));
        }
    }

    // What a stick does when it is not a stick for the game.
    public sealed class StickMotion
    {
        const double MouseSpeed = 1.4, Notches = .014, Pressed = .4, Flicked = .85, Unflicked = .7, FlickMs = 90, SnapMs = 60, SnapFrom = .6;

        public double X, Y, Wheel;
        public readonly HashSet<Btn> Keys = new HashSet<Btn>();
        static readonly Btn[] Letters = { Pc.At(0x11), Pc.At(0x1F), Pc.At(0x1E), Pc.At(0x20) }, Arrows = { Pc.Key(0x26), Pc.Key(0x28), Pc.Key(0x25), Pc.Key(0x27) };

        short keptX, keptY;
        double farAt = -1000, farX, farY, angle, left;
        bool flicking;

        // Before the settings: trembling and rebound need to know where the stick was.
        public void Calm(double now, StickSettings s, ref short x, ref short y)
        {
            if (s.Steady > 0)
            {
                double limit = s.Steady * 327.67, dx = x - keptX, dy = y - keptY;
                bool end = StickSettings.Tilt(x, y) >= .98 || x == 0 && y == 0;
                if (!end && dx * dx + dy * dy < limit * limit) { x = keptX; y = keptY; } else { keptX = x; keptY = y; }
            }
            if (!s.Snap) return;
            double a = x / 32767.0, b = y / 32767.0;
            if (Math.Sqrt(a * a + b * b) >= SnapFrom && (now - farAt > SnapMs || a * farX + b * farY > 0)) { farAt = now; farX = a; farY = b; return; }
            if (now - farAt <= SnapMs && a * farX + b * farY < 0) x = y = 0;
        }

        public void Tick(double ms, StickSettings s, ref short x, ref short y)
        {
            X = Y = Wheel = 0;
            Keys.Clear();
            if (s.Use == StickUse.Stick) return;
            double a = x / 32767.0, b = y / 32767.0, speed = s.Speed / 100.0;
            x = y = 0;
            if (s.Use == StickUse.Mouse) { X = a * MouseSpeed * speed * ms; Y = -b * MouseSpeed * speed * ms; }
            else if (s.Use == StickUse.Scroll) Wheel = b * Notches * speed * ms;
            else if (s.Use == StickUse.Flick) Flick(ms, s, a, b);
            else
            {
                var keys = s.Use == StickUse.Keys ? Letters : Arrows;
                if (b > Pressed) Keys.Add(keys[0]);
                if (b < -Pressed) Keys.Add(keys[1]);
                if (a < -Pressed) Keys.Add(keys[2]);
                if (a > Pressed) Keys.Add(keys[3]);
            }
        }

        // The view turns to where the stick points, then follows it around.
        void Flick(double ms, StickSettings s, double a, double b)
        {
            double tilt = Math.Sqrt(a * a + b * b), now = Math.Atan2(a, b);
            if (flicking && tilt < Unflicked) flicking = false;
            else if (flicking)
            {
                double moved = Math.IEEERemainder(now - angle, 2 * Math.PI);
                angle = now;
                left += moved;
            }
            else if (tilt >= Flicked) { flicking = true; angle = now; left += now; }
            if (left == 0) return;
            double part = Math.Abs(left) < .002 ? left : left * Math.Min(1, 3 * ms / FlickMs);
            left -= part;
            X = part / (2 * Math.PI) * s.FlickTurn;
        }
    }

    public class Shaper
    {
        bool left, right;
        double last = -1;
        public readonly StickMotion LeftMotion = new StickMotion(), RightMotion = new StickMotion();

        public Pad Shape(Pad p, Profile s, double now = 0)
        {
            double ms = last < 0 ? 0 : Math.Min(50, now - last);
            last = now;
            LeftMotion.Calm(now, s.LeftStick, ref p.LX, ref p.LY);
            RightMotion.Calm(now, s.RightStick, ref p.RX, ref p.RY);
            s.LeftStick.Apply(ref p.LX, ref p.LY);
            s.RightStick.Apply(ref p.RX, ref p.RY);
            LeftMotion.Tick(ms, s.LeftStick, ref p.LX, ref p.LY);
            RightMotion.Tick(ms, s.RightStick, ref p.RX, ref p.RY);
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
        // The controller shown by the window when there are several, empty for the first one.
        public string Controller = "";
        public List<PadSetup> Pads = new List<PadSetup>();
        public string Theme = "", Accent = "";
        // Light bar of PS4 and PS5 controllers, empty to leave it alone. See LightShow.
        public string Light = "";
        public bool LightPerProfile, BatteryAlert = true, Notices = true;
        // Bluetooth: turned off after this many minutes without a press (0 never), or when the tool stops.
        public int IdleMinutes;
        public bool OffOnStop;
        // Gives the gyroscope to emulators.
        public bool MotionServer;
        // Reads the gyroscope of a GameSir controller without Nexus.
        public bool DirectGyro;
        // Mouse movements for one degree of a GameSir controller, 0 when it was never measured.
        public double GyroScale;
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
            Rear = Clean(Rear);
            Pads = (Pads ?? new List<PadSetup>()).Where(p => p != null && !string.IsNullOrEmpty(p.Id)).GroupBy(p => p.Id).Select(g => g.First()).ToList();
            foreach (var p in Pads) { p.Rear = Clean(p.Rear); p.Profile = p.Profile ?? ""; }
            Window = Window ?? new double[0];
            Controller = Controller ?? "";
            if (!(GyroScale >= MouseGyro.LeastScale && GyroScale <= MouseGyro.MostScale)) GyroScale = 0;
            Theme = Palette.Find(Theme).Id;
            System.Windows.Media.Color ignored;
            if (!Palette.TryParse(Accent, out ignored)) Accent = "";
            if (!LightShow.Knows(Light)) Light = "";
            IdleMinutes = Math.Max(0, Math.Min(120, IdleMinutes));
        }

        static Dictionary<string, string> Clean(Dictionary<string, string> rear)
        {
            return (rear ?? new Dictionary<string, string>()).Where(r => (GamepadView.RearNames.Contains(r.Key) || GamepadView.MoreNames.Contains(r.Key)) && !string.IsNullOrEmpty(r.Value)).GroupBy(r => r.Value).ToDictionary(g => g.First().Key, g => g.Key);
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

        // Comes from someone else: nothing in it may start a program before the user has seen it.
        public static List<Profile> Import(string text)
        {
            var found = Read(text);
            foreach (var p in found)
            {
                p.Program = "";
                foreach (var r in p.Rules) if (r.Mode == RuleMode.Action && r.Action == Act.Run) r.Enabled = false;
            }
            return found;
        }

        static List<Profile> Read(string text)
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
