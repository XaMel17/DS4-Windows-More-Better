using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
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
        // Up and down compared to left and right, and its own dead zone with Cross (-1: the same one).
        public int Vertical = 100, CrossY = Same;
        public const int Same = -1;
        // Response drawn by hand: two points that pull the curve.
        public bool Bent;
        public int BendX1 = 30, BendY1 = 10, BendX2 = 70, BendY2 = 90;
        // A quick movement of the stick goes further, by up to this much.
        public int Kick;
        // Where the edge of the stick starts, for the rules. Inside: they start before the edge instead.
        public int Edge = 92;
        public bool Inside;
        public StickUse Use;
        // Of the mouse or the scrolling. FlickTurn: mouse distance of a full turn in the game, in pixels.
        public const int LeastTurn = 500, MostTurn = 30000;
        public int Speed = 100, FlickTurn = 5000;
        // The mouse goes faster the longer the stick is pushed all the way.
        public bool Rush;
        // Flick stick: tilt that starts it, time of the turn in milliseconds, and angle around the front that does nothing.
        public int FlickFrom = 85, FlickMs = 90, FlickSkip;

        public bool IsDefault() { return Use == StickUse.Stick && IsPlain() && Steady == 0 && !Snap && Kick == 0 && Edge == 92 && !Inside; }
        bool IsPlain() { return DeadZone == 0 && Outer == 100 && Curve == 0 && !Bent && AntiDead == 0 && !InvertX && !InvertY && Max == 100 && Vertical == 100 && Turn == 0 && CentreX == 0 && CentreY == 0 && !Square && !Cross; }
        // Settings shown under "More settings".
        public bool HasMore() { return Max != 100 || Vertical != 100 || Turn != 0 || CentreX != 0 || CentreY != 0 || Steady != 0 || Square || Cross || Snap || Kick != 0 || Edge != 92 || Inside; }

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
            Vertical = Within(Vertical, 0, 200);
            CrossY = Within(CrossY, Same, MaxDeadZone);
            BendX1 = Within(BendX1, 0, 100); BendX2 = Within(BendX2, 0, 100);
            BendY1 = Within(BendY1, 0, 100); BendY2 = Within(BendY2, 0, 100);
            Kick = Within(Kick, 0, 100);
            Edge = Within(Edge, 20, 98);
            FlickFrom = Within(FlickFrom, 50, 95);
            FlickMs = Within(FlickMs, 0, 500);
            FlickSkip = Within(FlickSkip, 0, 60);
            if (!Enum.IsDefined(typeof(StickUse), Use)) Use = StickUse.Stick;
            Speed = Within(Speed, 10, 400);
            FlickTurn = Within(FlickTurn, LeastTurn, MostTurn);
        }

        public static double Tilt(short x, short y) { return Math.Sqrt((double)x * x + (double)y * y) / short.MaxValue; }

        public double Respond(double tilt)
        {
            double low = DeadZone / 100.0, high = Outer / 100.0, first = AntiDead / 100.0;
            if (tilt <= low) return 0;
            double t = Math.Min(1, (tilt - low) / (high - low));
            t = Bent ? Bend(t, BendX1 / 100.0, BendY1 / 100.0, BendX2 / 100.0, BendY2 / 100.0) : Math.Pow(t, Math.Pow(2, Curve * 1.5 / 100));
            return first + t * (Max / 100.0 - first);
        }

        // A curve from corner to corner, pulled by two points like in a drawing program.
        internal static double Bend(double x, double x1, double y1, double x2, double y2)
        {
            double low = 0, high = 1, t = x;
            for (int i = 0; i < 24; i++)
            {
                t = (low + high) / 2;
                if (3 * (1 - t) * (1 - t) * t * x1 + 3 * (1 - t) * t * t * x2 + t * t * t < x) low = t; else high = t;
            }
            return 3 * (1 - t) * (1 - t) * t * y1 + 3 * (1 - t) * t * t * y2 + t * t * t;
        }

        // From the real centre, which may not be zero, to each end.
        static double Recentre(double v, int centre)
        {
            double c = centre / 100.0;
            return c == 0 ? v : (v - c) / (v > c ? 1 - c : 1 + c);
        }

        static double OneWay(double v, int dead) { double low = dead / 100.0; return Math.Abs(v) <= low ? 0 : (v - Math.Sign(v) * low) / (1 - low); }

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
            if (Cross) { a = OneWay(a, DeadZone); b = OneWay(b, CrossY == Same ? DeadZone : CrossY); }
            double tilt = Math.Sqrt(a * a + b * b);
            // The dead zone is already taken away from each direction.
            double wanted = tilt <= 0 ? 0 : Respond(Cross ? (DeadZone + tilt * (100 - DeadZone)) / 100 : tilt);
            double k = tilt <= 0 ? 0 : (wanted >= 1 ? Math.Max(1, tilt) : wanted) / tilt;
            if (Square && tilt > 0) { double most = Math.Max(Math.Abs(a), Math.Abs(b)); k = Math.Min(k * tilt, 1) / most; }
            x = Limit(a * k * 32767 * (InvertX ? -1 : 1));
            y = Limit(b * k * 32767 * Vertical / 100 * (InvertY ? -1 : 1));
        }

        static short Limit(double v) { return (short)Math.Round(Math.Max(-short.MaxValue, Math.Min(short.MaxValue, v))); }
    }

    // Resistance added to the triggers of a PS5 controller.
    public enum TriggerFeel { None, Stiff, Click, Shake }

    // What happens to the normal press of a trigger that also has an action when pressed all the way.
    // Both: it stays. Replace: it is let go. Choose: a quick press all the way skips it. One: also, and then only one of the two counts.
    public enum TriggerStage { Both, Replace, Choose, One }

    public class TriggerSettings
    {
        public const int MaxStart = 60, MinEnd = 20, MinTravel = 10, MaxFirst = 60, MinMax = 40;

        public int Start, End = 100;
        public bool Instant;
        // First and highest value sent, and response like the one of the sticks.
        public int First, Max = 100, Curve;
        public TriggerFeel Feel;
        public int Force = 60;
        public TriggerStage Stage;
        // Time left to press all the way, and where that starts.
        public int StageMs = 100, FullAt = 98;

        public bool IsDefault() { return IsPlain() && Feel == TriggerFeel.None && Stage == TriggerStage.Both && FullAt == 98; }
        bool IsPlain() { return Start == 0 && End == 100 && !Instant && First == 0 && Max == 100 && Curve == 0; }
        public bool HasMore() { return First != 0 || Max != 100 || Curve != 0 || FullAt != 98; }

        public void Repair()
        {
            Start = Math.Max(0, Math.Min(MaxStart, Start));
            End = Math.Max(Math.Max(MinEnd, Start + MinTravel), Math.Min(100, End));
            Max = Math.Max(MinMax, Math.Min(100, Max));
            First = Math.Max(0, Math.Min(Math.Min(MaxFirst, Max), First));
            Curve = Math.Max(-StickSettings.MaxCurve, Math.Min(StickSettings.MaxCurve, Curve));
            if (!Enum.IsDefined(typeof(TriggerFeel), Feel)) Feel = TriggerFeel.None;
            Force = Math.Max(10, Math.Min(100, Force));
            if (!Enum.IsDefined(typeof(TriggerStage), Stage)) Stage = TriggerStage.Both;
            StageMs = Math.Max(40, Math.Min(400, StageMs));
            FullAt = Math.Max(50, Math.Min(99, FullAt));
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

    // The two levels of a trigger: tells when it is pressed all the way, and what is left of the normal press.
    public sealed class Stages
    {
        const double PulseMs = 60;
        const int Lightest = 5;
        enum Kept { Nothing, Normal, Full }

        Kept kept;
        bool pressed, full;
        double since, pulseEnd = -1;

        public bool Tick(double now, TriggerSettings s, byte raw, ref byte sent, bool acts = true)
        {
            double p = raw * 100 / 255.0;
            // Let go a little lower than pressed, so that it does not tremble.
            full = p >= (full ? s.FullAt - 4 : s.FullAt);
            if (s.Stage == TriggerStage.Both || !acts) return full; // without a second action, there is nothing to choose
            if (s.Stage == TriggerStage.Replace) { if (full) sent = 0; return full; }

            bool was = pressed;
            pressed = p > Math.Max(Lightest, s.Start) - (was ? 2 : 0);
            if (!pressed)
            {
                if (was && kept == Kept.Nothing) pulseEnd = now + PulseMs; // too short to choose: a normal press
                kept = Kept.Nothing;
                sent = now < pulseEnd ? (byte)255 : (byte)0;
                return false;
            }
            if (!was) since = now;
            if (kept == Kept.Nothing) kept = full ? Kept.Full : now - since >= s.StageMs ? Kept.Normal : Kept.Nothing;
            if (kept != Kept.Normal) sent = 0;
            return full && (kept == Kept.Full || s.Stage == TriggerStage.Choose);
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
        public SoundSettings Sound = new SoundSettings();
        // Light vibrations and shots felt in the triggers of the controllers that have a motor there.
        public bool TriggerShake;
        public int TriggerPower = 100;
        public const int LeastTriggerPower = 20, MostTriggerPower = 200;
        // Time during which a button that has just changed cannot change again, for a worn one that presses twice.
        public int Debounce;
        public const int MaxDebounce = 60;
        // The mouse moved by buttons.
        public int MouseSpeed = 100;
        public bool MouseRush;
        // Only the keyboard and the mouse: the virtual controller stays still.
        public bool NoPad;
        public GyroSettings Gyro = new GyroSettings();
        public TouchSettings Touch = new TouchSettings();
        // Played with the keyboard and the mouse.
        public KeyLayout Keys = new KeyLayout();
        // Colour of the light when each profile has its own.
        public string Light = "";
        // Started when the profile comes on.
        public string Program = "";
        // Names given to the rear buttons: KEY:97 => Reload.
        public Dictionary<string, string> Names = new Dictionary<string, string>();

        public bool HasMotion() { return !Gyro.IsDefault() || !Touch.IsDefault(); }

        public bool IsPlain()
        {
            return !HasMotion() && Keys.IsDefault() && Sound.IsDefault() && Debounce == 0 && MouseSpeed == 100 && !MouseRush && !NoPad && !SwapMotors && !EndVibration && !TriggerShake && TriggerPower == 100 && LeftStick.IsDefault() && RightStick.IsDefault() && LeftTrigger.IsDefault() && RightTrigger.IsDefault() && !SwapSticks && !SwapTriggers && Vibration == 100;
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
            Names = (Names ?? new Dictionary<string, string>()).Where(n => !string.IsNullOrWhiteSpace(n.Value)).ToDictionary(n => n.Key, n => n.Value.Trim());
            LeftStick = LeftStick ?? new StickSettings(); RightStick = RightStick ?? new StickSettings();
            LeftTrigger = LeftTrigger ?? new TriggerSettings(); RightTrigger = RightTrigger ?? new TriggerSettings();
            LeftStick.Repair(); RightStick.Repair(); LeftTrigger.Repair(); RightTrigger.Repair();
            Gyro = Gyro ?? new GyroSettings(); Touch = Touch ?? new TouchSettings();
            Gyro.Repair(); Touch.Repair();
            Keys = Keys ?? new KeyLayout();
            Keys.Repair();
            Sound = Sound ?? new SoundSettings();
            Sound.Repair();
            Vibration = Math.Max(0, Math.Min(MaxVibration, Vibration));
            TriggerPower = Math.Max(LeastTriggerPower, Math.Min(MostTriggerPower, TriggerPower));
            Debounce = Math.Max(0, Math.Min(MaxDebounce, Debounce));
            MouseSpeed = Math.Max(10, Math.Min(400, MouseSpeed));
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
        const double MouseSpeed = 1.4, Notches = .014, Pressed = .4, Unflicked = .15, SnapMs = 60, SnapFrom = .6;
        const double RushFrom = .95, RushMs = 700, RushMost = 1.5, KickEveryMs = 12, KickSlow = .003, KickFast = .013, KickMs = 90, KickMost = 1.5;

        public double X, Y, Wheel;
        public readonly HashSet<Btn> Keys = new HashSet<Btn>();
        static readonly int[] Ways = { 0x11, 0x1F, 0x1E, 0x20 };
        static readonly Btn[] Arrows = { Pc.Key(0x26), Pc.Key(0x28), Pc.Key(0x25), Pc.Key(0x27) };

        IntPtr lettersOf;
        Btn[] letters;

        // W, S, A, D on an English keyboard: the same places on the others.
        Btn[] Letters()
        {
            var now = Pc.Layout;
            if (letters == null || now != lettersOf) { lettersOf = now; letters = Ways.Select(w => Pc.At(w)).ToArray(); }
            return letters;
        }

        short keptX, keptY;
        double farAt = -1000, farX, farY, angle, left;
        bool flicking;
        double pushedMs, kickAt = -1, kickX, kickY, kick;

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

        // After the settings: a quick push outwards counts for more, for a moment.
        public void Kick(double now, double ms, StickSettings s, ref short x, ref short y)
        {
            if (s.Kick == 0) return;
            double a = x / 32767.0, b = y / 32767.0, tilt = Math.Sqrt(a * a + b * b);
            kick *= Math.Exp(-ms / KickMs);
            if (kickAt < 0 || now - kickAt >= KickEveryMs)
            {
                double speed = kickAt < 0 || now - kickAt > 5 * KickEveryMs ? 0 : (tilt - Math.Sqrt(kickX * kickX + kickY * kickY)) / (now - kickAt);
                kick = Math.Max(kick, Math.Min(1, (speed - KickSlow) / (KickFast - KickSlow)));
                kickAt = now; kickX = a; kickY = b;
            }
            if (kick <= .01 || tilt == 0) return;
            double k = Math.Min(Math.Max(1, tilt), tilt * (1 + kick * KickMost * s.Kick / 100)) / tilt;
            x = (short)Math.Max(-32767, Math.Min(32767, x * k));
            y = (short)Math.Max(-32767, Math.Min(32767, y * k));
        }

        public void Tick(double ms, StickSettings s, ref short x, ref short y)
        {
            X = Y = Wheel = 0;
            Keys.Clear();
            if (s.Use == StickUse.Stick) return;
            double a = x / 32767.0, b = y / 32767.0, speed = s.Speed / 100.0;
            x = y = 0;
            pushedMs = s.Rush && Math.Max(Math.Abs(a), Math.Abs(b)) >= RushFrom ? Math.Min(RushMs, pushedMs + ms) : 0;
            speed *= 1 + RushMost * pushedMs / RushMs;
            if (s.Use == StickUse.Mouse) { X = a * MouseSpeed * speed * ms; Y = -b * MouseSpeed * speed * ms; }
            else if (s.Use == StickUse.Scroll) Wheel = b * Notches * speed * ms;
            else if (s.Use == StickUse.Flick) Flick(ms, s, a, b);
            else
            {
                var keys = s.Use == StickUse.Keys ? Letters() : Arrows;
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
            if (flicking && tilt < s.FlickFrom / 100.0 - Unflicked) flicking = false;
            else if (flicking)
            {
                double moved = Math.IEEERemainder(now - angle, 2 * Math.PI);
                angle = now;
                left += moved;
            }
            else if (tilt >= s.FlickFrom / 100.0) { flicking = true; angle = now; if (Math.Abs(now) * 180 / Math.PI > s.FlickSkip) left += now; }
            if (left == 0) return;
            double part = Math.Abs(left) < .002 ? left : left * Math.Min(1, 3 * ms / Math.Max(1, s.FlickMs));
            left -= part;
            X = part / (2 * Math.PI) * s.FlickTurn;
        }
    }

    // The edge of a stick, for the rules.
    struct Rim
    {
        bool on;

        public bool Tick(StickSettings s, short x, short y)
        {
            double tilt = StickSettings.Tilt(x, y) * 100;
            if (!s.Inside) return on = tilt >= (on ? s.Edge - 3 : s.Edge);
            return on = tilt > s.DeadZone + 10 && tilt < s.Edge;
        }
    }

    // A worn button that trembles between pressed and released only changes once.
    public sealed class Steady
    {
        readonly double[] until = new double[16];
        ushort kept;

        public ushort Tick(double now, int ms, ushort buttons)
        {
            int changed = ms <= 0 ? 0 : kept ^ buttons;
            for (int i = 0; changed != 0 && i < until.Length; i++)
            {
                int bit = 1 << i;
                if ((changed & bit) == 0) continue;
                if (now < until[i]) buttons ^= (ushort)bit; else until[i] = now + ms;
            }
            return kept = buttons;
        }
    }

    public class Shaper
    {
        bool left, right;
        Rim leftRim, rightRim;
        readonly Stages leftStages = new Stages(), rightStages = new Stages();
        double last = -1;
        public readonly StickMotion LeftMotion = new StickMotion(), RightMotion = new StickMotion();

        public Pad Shape(Pad p, Profile s, double now = 0, Engine rules = null)
        {
            double ms = last < 0 ? 0 : Math.Min(50, now - last);
            last = now;
            p.Set(Btn.LRing, leftRim.Tick(s.LeftStick, p.LX, p.LY));
            p.Set(Btn.RRing, rightRim.Tick(s.RightStick, p.RX, p.RY));
            LeftMotion.Calm(now, s.LeftStick, ref p.LX, ref p.LY);
            RightMotion.Calm(now, s.RightStick, ref p.RX, ref p.RY);
            s.LeftStick.Apply(ref p.LX, ref p.LY);
            s.RightStick.Apply(ref p.RX, ref p.RY);
            LeftMotion.Kick(now, ms, s.LeftStick, ref p.LX, ref p.LY);
            RightMotion.Kick(now, ms, s.RightStick, ref p.RX, ref p.RY);
            LeftMotion.Tick(ms, s.LeftStick, ref p.LX, ref p.LY);
            RightMotion.Tick(ms, s.RightStick, ref p.RX, ref p.RY);
            byte rawLeft = p.LT, rawRight = p.RT;
            p.LT = s.LeftTrigger.Apply(rawLeft, ref left);
            p.RT = s.RightTrigger.Apply(rawRight, ref right);
            p.Set(Btn.LTFull, leftStages.Tick(now, s.LeftTrigger, rawLeft, ref p.LT, rules == null || rules.LeftFull));
            p.Set(Btn.RTFull, rightStages.Tick(now, s.RightTrigger, rawRight, ref p.RT, rules == null || rules.RightFull));
            // The edge of a stick and the end of a trigger stay those of the hand that moves them.
            if (s.SwapSticks) { short x = p.LX, y = p.LY; p.LX = p.RX; p.LY = p.RY; p.RX = x; p.RY = y; }
            if (s.SwapTriggers) { byte t = p.LT; p.LT = p.RT; p.RT = t; }
            return p;
        }
    }

    public class Config
    {
        public bool HideRealController = true;
        public string Language = L.English;
        public bool StartOnOpen, MinimizeToTray, StayOpen, ShowMap;
        // Games see a PS4 controller instead of an Xbox 360 one, or a PS5 one when both are set.
        public bool PlayStation, DualSense;
        // The controller shown by the window when there are several, empty for the first one.
        public string Controller = "";
        public List<PadSetup> Pads = new List<PadSetup>();
        // Which button is which, for the controllers that the user taught: "0079:0006" => "a:b0,b:b1". See PadLayout.
        public Dictionary<string, string> Layouts = new Dictionary<string, string>();
        // Corrections of worn sticks, one for each stick of each controller.
        public List<StickWear> Worn = new List<StickWear>();
        public List<Calibration> Calibrations = new List<Calibration>();
        // Background is empty for the one of the theme.
        public string Theme = "", Accent = "", Background = "";
        // Light bar of PS4 and PS5 controllers, empty to leave it alone. See LightShow.
        public string Light = "";
        public bool LightPerProfile, BatteryAlert = true, Notices = true;
        // Messages over the game (Notices) and the controller drawn over it.
        public bool NoticeShake, PadOver;
        public OverLook NoticeLook = OverLook.OfMessages(), PadLook = OverLook.OfController();
        public KeySetup Keys = new KeySetup();
        public PhoneSetup Phone = new PhoneSetup();
        // Battery level that starts the warnings, in percent.
        public int AlertAt = LightShow.LowBattery;
        // Asks GitHub once a day whether there is a newer version.
        public bool Updates = true;
        // Two Joy-Con for two players instead of one controller.
        public bool JoyConsApart;
        // Several controllers for one player: games see a single one.
        public bool Together;
        public string AskedOn = "";
        // The day the last offer was put off: it comes back the next one.
        public string LaterOn = "";
        // Bluetooth: turned off after this many minutes without a press (0 never), or when the tool stops.
        public int IdleMinutes;
        public bool OffOnStop;
        // A macro recorded on the controller also has the movements of the sticks.
        public bool RecordSticks = true;
        // The loop turns twice per millisecond instead of once in two.
        public bool FastResponse = true;
        // Gives the gyroscope to emulators.
        public bool MotionServer;
        // Reads the gyroscope of a GameSir controller without Nexus.
        public bool DirectGyro;
        // Mouse movements for one degree of a GameSir controller, 0 when it was never measured.
        public double GyroScale;
        public List<Profile> Profiles = new List<Profile>();
        public int Current;
        // The profile that comes back after a game, by its name.
        public string Home = "";
        // Up to 6.2 the names were the same in all the profiles.
        public Dictionary<string, string> Names;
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
            if (!L.Knows(Language)) Language = L.English;
            AlertAt = Math.Max(5, Math.Min(50, AlertAt));
            NoticeLook = NoticeLook ?? OverLook.OfMessages();
            PadLook = PadLook ?? OverLook.OfController();
            Phone = Phone ?? new PhoneSetup();
            Phone.Repair();
            Keys = Keys ?? new KeySetup();
            Keys.Repair();
            NoticeLook.Repair();
            PadLook.Repair();
            Current = Math.Max(0, Math.Min(Profiles.Count - 1, Current));
            if (Profiles.All(p => p.Name != Home)) Home = "";
            foreach (var n in Names ?? new Dictionary<string, string>())
            {
                var users = Profiles.Where(p => p.Rules.Any(r => Rule.Parts(r.Source).Contains(n.Key) || Rule.Parts(r.While).Contains(n.Key))).ToList();
                foreach (var p in users.Count > 0 ? users : new List<Profile> { Profile })
                    if (!string.IsNullOrWhiteSpace(n.Value) && !p.Names.ContainsKey(n.Key)) p.Names[n.Key] = n.Value.Trim();
            }
            Names = null;
            Rear = Clean(Rear);
            Layouts = (Layouts ?? new Dictionary<string, string>()).Where(l => Regex.IsMatch(l.Key, "^[0-9A-F]{4}:[0-9A-F]{4}$") && PadLayout.Read(l.Value, null) != null).ToDictionary(l => l.Key, l => l.Value);
            Pads = (Pads ?? new List<PadSetup>()).Where(p => p != null && !string.IsNullOrEmpty(p.Id)).GroupBy(p => p.Id).Select(g => g.First()).ToList();
            foreach (var p in Pads) { p.Rear = Clean(p.Rear); p.Profile = p.Profile ?? ""; if (p.Triggers != TriggerMotors.Felt && p.Triggers != TriggerMotors.None) p.Triggers = ""; }
            Worn = (Worn ?? new List<StickWear>()).Where(w => w != null && w.IsValid()).ToList();
            foreach (var w in Worn) w.Clean();
            Calibrations = (Calibrations ?? new List<Calibration>()).Where(c => c != null && c.IsValid()).ToList();
            foreach (var c in Calibrations) c.Clean();
            Window = Window ?? new double[0];
            Controller = Controller ?? "";
            AskedOn = AskedOn ?? "";
            LaterOn = LaterOn ?? "";
            if (!(GyroScale >= MouseGyro.LeastScale && GyroScale <= MouseGyro.MostScale)) GyroScale = 0;
            Theme = Palette.Find(Theme).Id;
            System.Windows.Media.Color ignored;
            if (!Palette.TryParse(Accent, out ignored)) Accent = "";
            if (!Palette.TryParse(Background, out ignored)) Background = "";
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
        public static List<Profile> Import(string text, List<Rule> off = null)
        {
            var found = Read(text);
            foreach (var p in found)
            {
                p.Program = "";
                foreach (var r in p.Rules.Where(r => r.Enabled && Starts(r))) { r.Enabled = false; if (off != null) off.Add(r); }
            }
            return found;
        }

        // By itself, or with the Start menu: the Windows key, the two "open" keys of some keyboards, Ctrl + Esc.
        internal static bool Starts(Rule r)
        {
            if (r.Mode == RuleMode.Action) return r.Action == Act.Run;
            var sent = r.Mode == RuleMode.Wheel ? r.Wheel : r.Mode == RuleMode.Macro ? r.Macro : r.Target;
            Func<string, bool> has = keys => Regex.IsMatch(sent ?? "", "(?<![A-Za-z0-9])K0*(" + keys + ")(?![0-9])");
            return has("91|92|182|183") || has("27") && has("17|162|163");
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
