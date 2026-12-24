using System;

namespace MoreBetter
{
    // Gyroscope and touchpad of a PS4 or PS5 controller, in plain units, and the extra buttons made from them.
    public sealed class Senses
    {
        public const int PadWidth = 1920, PadHeight = 942;
        const double DegreesPerUnit = 2000.0 / 32768, UnitsPerG = 8192;
        const double Full = 250, Ring = .92, LeanAt = 25, LeanBack = 20;
        const double RestMs = 1000, Shaking = 1.6, MostDrift = 8;
        const double SwipeMs = 500, SwipePulseMs = 80, SwipeX = 420, SwipeY = 260;

        public bool HasMotion { get; private set; }
        // Degrees per second: front rising, turning left, leaning left.
        public double Pitch { get; private set; }
        public double Yaw { get; private set; }
        public double Roll { get; private set; }
        // Degrees from flat: right side down, front up.
        public double LeanRight { get; private set; }
        public double LeanUp { get; private set; }
        public readonly double[] G = new double[3];

        public struct Finger { public bool Down; public int Id, X, Y; }
        public readonly Finger[] Fingers = new Finger[2];
        public int Count { get { return (Fingers[0].Down ? 1 : 0) + (Fingers[1].Down ? 1 : 0); } }

        readonly double[] drift = new double[3], low = new double[3], high = new double[3], sum = new double[3];
        double restFrom = -1, touchedAt = -1, swipeUntil = -1;
        int samples, startX, startY, lastX, lastY;
        bool several;
        Btn swipe;
        byte[] seen;
        Btn[] leaning = new Btn[2];

        static short Word(byte[] m, int at) { return BitConverter.ToInt16(m, at); }

        public void Read(double now, ref Pad pad, byte[] motion, bool corrected = false)
        {
            if (pad.LT >= Full) pad.Set(Btn.LTFull, true);
            if (pad.RT >= Full) pad.Set(Btn.RTFull, true);
            if (StickSettings.Tilt(pad.LX, pad.LY) >= Ring) pad.Set(Btn.LRing, true);
            if (StickSettings.Tilt(pad.RX, pad.RY) >= Ring) pad.Set(Btn.RRing, true);
            if (motion == null) { if (seen != null) Forget(); return; }
            if (motion != seen) { seen = motion; Decode(now, motion, corrected); }
            if (pad.IsDown(Btn.Touchpad) && Count > 0) pad.Set(Zone(), true);
            if (now < swipeUntil) pad.Set(swipe, true);
            foreach (var b in leaning) if (b != Btn.A) pad.Set(b, true);
        }

        void Forget()
        {
            seen = null;
            HasMotion = false;
            Pitch = Yaw = Roll = LeanRight = LeanUp = 0;
            Fingers[0] = Fingers[1] = new Finger();
            leaning[0] = leaning[1] = Btn.A;
            touchedAt = restFrom = -1;
        }

        Btn Zone() { return Count > 1 ? Btn.TouchTwo : Fingers[0].Y < PadHeight * .28 ? Btn.TouchTop : Fingers[0].X < PadWidth / 2 ? Btn.TouchLeft : Btn.TouchRight; }

        void Decode(double now, byte[] m, bool corrected)
        {
            for (int i = 0; i < 3; i++) G[i] = Word(m, 18 + 2 * i) / UnitsPerG;
            HasMotion = G[0] != 0 || G[1] != 0 || G[2] != 0;
            if (HasMotion) Turn(now, Word(m, 12) * DegreesPerUnit, Word(m, 14) * DegreesPerUnit, Word(m, 16) * DegreesPerUnit, corrected);
            for (int i = 0; i < 2; i++)
            {
                int at = 34 + 4 * i;
                var f = new Finger { Id = m[at] & 0x7F, X = m[at + 1] | (m[at + 2] & 15) << 8, Y = m[at + 2] >> 4 | m[at + 3] << 4 };
                f.Down = (m[at] & 0x80) == 0 && (f.Id | f.X | f.Y) != 0; // a controller without touchpad sends zeros
                Fingers[i] = f;
            }
            if (!Fingers[0].Down && Fingers[1].Down) { Fingers[0] = Fingers[1]; Fingers[1] = new Finger(); }
            Swipe(now);
        }

        void Turn(double now, double x, double y, double z, bool corrected)
        {
            if (corrected) Array.Clear(drift, 0, 3); else FindDrift(now, x, y, z);
            Pitch = x - drift[0]; Yaw = y - drift[1]; Roll = z - drift[2];
            LeanRight = Degrees(-G[0], G[1], G[2]);
            LeanUp = Degrees(-G[2], G[0], G[1]);
            leaning[0] = Lean(leaning[0], LeanRight, Btn.TiltRight, Btn.TiltLeft);
            leaning[1] = Lean(leaning[1], LeanUp, Btn.TiltUp, Btn.TiltDown);
        }

        static double Degrees(double along, double a, double b) { return Math.Atan2(along, Math.Sqrt(a * a + b * b)) * 180 / Math.PI; }

        static Btn Lean(Btn before, double angle, Btn plus, Btn minus)
        {
            double limit = before == Btn.A ? LeanAt : LeanBack;
            return angle > limit ? plus : angle < -limit ? minus : Btn.A;
        }

        // A gyroscope never reads exactly zero. Lying still for a second is enough to learn by how much.
        void FindDrift(double now, double x, double y, double z)
        {
            var v = new[] { x, y, z };
            if (restFrom < 0) { restFrom = now; samples = 0; for (int i = 0; i < 3; i++) { low[i] = high[i] = v[i]; sum[i] = 0; } }
            samples++;
            bool still = true;
            for (int i = 0; i < 3; i++)
            {
                low[i] = Math.Min(low[i], v[i]);
                high[i] = Math.Max(high[i], v[i]);
                sum[i] += v[i];
                if (high[i] - low[i] > Shaking || Math.Abs(v[i]) > MostDrift) still = false;
            }
            if (!still) { restFrom = -1; return; }
            if (now - restFrom < RestMs) return;
            for (int i = 0; i < 3; i++) drift[i] = sum[i] / samples;
            restFrom = -1;
        }

        void Swipe(double now)
        {
            if (Fingers[0].Down)
            {
                if (touchedAt < 0) { touchedAt = now; startX = Fingers[0].X; startY = Fingers[0].Y; several = false; }
                several |= Fingers[1].Down;
                lastX = Fingers[0].X;
                lastY = Fingers[0].Y;
                return;
            }
            if (touchedAt < 0) return;
            int x = lastX - startX, y = lastY - startY;
            bool wide = Math.Abs(x) / SwipeX > Math.Abs(y) / SwipeY;
            if (now - touchedAt < SwipeMs && !several && (Math.Abs(x) >= SwipeX || Math.Abs(y) >= SwipeY))
            {
                swipe = wide ? (x > 0 ? Btn.SwipeRight : Btn.SwipeLeft) : y > 0 ? Btn.SwipeDown : Btn.SwipeUp;
                swipeUntil = now + SwipePulseMs;
            }
            touchedAt = -1;
        }
    }

    public enum GyroUse { Game, Mouse, Stick, Wheel }
    public enum GyroWhen { Always, Held, NotHeld }
    public enum TouchUse { Game, Mouse, Stick }

    public class GyroSettings
    {
        public GyroUse Use;
        public GyroWhen When;
        public Btn Button = Btn.LT;
        // Percentages, except Still in degrees per second, Smooth in milliseconds and Angle in degrees.
        public int Speed = 100, Vertical = 100, Still = 1, Smooth, First = 10, Angle = 60;
        public bool Lean, InvertX, InvertY;

        public bool IsDefault() { return Use == GyroUse.Game; }

        public void Repair()
        {
            if (!Enum.IsDefined(typeof(GyroUse), Use)) Use = GyroUse.Game;
            if (!Enum.IsDefined(typeof(GyroWhen), When)) When = GyroWhen.Always;
            if (!Enum.IsDefined(typeof(Btn), Button)) Button = Btn.LT;
            Speed = Math.Max(10, Math.Min(400, Speed));
            Vertical = Math.Max(0, Math.Min(200, Vertical));
            Still = Math.Max(0, Math.Min(10, Still));
            Smooth = Math.Max(0, Math.Min(100, Smooth));
            First = Math.Max(0, Math.Min(30, First));
            Angle = Math.Max(20, Math.Min(85, Angle));
        }
    }

    public class TouchSettings
    {
        public TouchUse Use;
        public int Speed = 100;
        public bool Tap = true, Scroll = true;

        public bool IsDefault() { return Use == TouchUse.Game; }

        public void Repair()
        {
            if (!Enum.IsDefined(typeof(TouchUse), Use)) Use = TouchUse.Game;
            Speed = Math.Max(10, Math.Min(400, Speed));
        }
    }

    // Turns the gyroscope and the touchpad into mouse movements or into a stick.
    public sealed class Aim
    {
        const double PixelsPerDegree = 25, FullTurn = 180, FastFinger = 2.2, TapMs = 220, TapMove = 35, ClickMs = 45, UnitsPerNotch = 75;

        public double X, Y, Wheel; // since the last Tick
        public readonly System.Collections.Generic.HashSet<Btn> Clicks = new System.Collections.Generic.HashSet<Btn>();
        // Turned on and off by a rule.
        public volatile bool GyroOff;
        // The controller already moves the mouse of Windows by itself.
        public bool MouseMoves;

        double last = -1, side, lift, stickX, stickY, clickUntil = -1, touchedAt = -1, travel;
        int id = -1, x, y;
        bool several;
        Btn click;
        byte[] seen, cleaned;
        bool cleanGyro, cleanTouch;

        static double Limit(double v) { return Math.Max(-1, Math.Min(1, v)); }

        // "held" is the controller itself, "pad" what the game will get.
        public void Tick(double now, Senses s, Pad held, Profile p, ref Pad pad)
        {
            double ms = last < 0 ? 0 : Math.Min(50, now - last);
            last = now;
            X = Y = Wheel = 0;
            Clicks.Clear();
            if (p.Gyro.Use != GyroUse.Game && !(MouseMoves && p.Gyro.Use == GyroUse.Mouse)) Gyro(ms, s, held, p.Gyro, ref pad);
            if (p.Touch.Use != TouchUse.Game) Touch(now, ms, s, p.Touch, ref pad); else id = -1;
        }

        void Gyro(double ms, Senses s, Pad held, GyroSettings g, ref Pad pad)
        {
            bool on = s.HasMotion && !GyroOff && (g.When == GyroWhen.Always || held.IsDown(g.Button) == (g.When == GyroWhen.Held));
            if (!on) { side = lift = 0; return; }
            if (g.Use == GyroUse.Wheel)
            {
                double turn = Limit(s.LeanRight / g.Angle) * (g.InvertX ? -1 : 1);
                pad.LX = Add(pad.LX, Math.Abs(turn) < .03 ? 0 : turn);
                return;
            }
            double keep = g.Smooth == 0 ? 0 : Math.Exp(-ms / g.Smooth);
            side = side * keep + -(g.Lean ? s.Roll : s.Yaw) * (1 - keep);
            lift = lift * keep + s.Pitch * (1 - keep);
            double speed = Math.Sqrt(side * side + lift * lift), k = speed <= g.Still ? 0 : (speed - g.Still) / speed * g.Speed / 100;
            double right = side * k * (g.InvertX ? -1 : 1), up = lift * k * g.Vertical / 100 * (g.InvertY ? -1 : 1);
            if (g.Use == GyroUse.Mouse) { X += right * PixelsPerDegree * ms / 1000; Y -= up * PixelsPerDegree * ms / 1000; }
            else Push(ref pad, right / FullTurn, up / FullTurn, g.First / 100.0);
        }

        static void Push(ref Pad pad, double right, double up, double first)
        {
            double tilt = Math.Sqrt(right * right + up * up);
            if (tilt == 0) return;
            double k = (first + (1 - first) * Math.Min(1, tilt)) / tilt;
            pad.RX = Add(pad.RX, right * k);
            pad.RY = Add(pad.RY, up * k);
        }

        static short Add(short axis, double push) { return (short)Math.Round(Limit(axis / 32767.0 + push) * 32767); }

        void Touch(double now, double ms, Senses s, TouchSettings t, ref Pad pad)
        {
            var f = s.Fingers[0];
            double dx = 0, dy = 0;
            if (f.Down && f.Id == id) { dx = f.X - x; dy = f.Y - y; }
            if (f.Down && touchedAt < 0) { touchedAt = now; travel = 0; several = false; }
            if (f.Down) { several |= s.Count > 1; travel += Math.Abs(dx) + Math.Abs(dy); }
            id = f.Down ? f.Id : -1;
            x = f.X;
            y = f.Y;
            if (t.Use == TouchUse.Stick)
            {
                // The speed of the finger, averaged over a few reports.
                double keep = Math.Exp(-ms / 30);
                stickX = stickX * keep + dx * t.Speed / 100;
                stickY = stickY * keep + dy * t.Speed / 100;
                if (!f.Down || Math.Abs(stickX) + Math.Abs(stickY) < 1) { if (!f.Down) stickX = stickY = 0; }
                else Push(ref pad, stickX / (FastFinger * 30), -stickY / (FastFinger * 30), .1);
                if (!f.Down) touchedAt = -1;
                return;
            }
            if (s.Count > 1) { if (t.Scroll) Wheel -= dy / UnitsPerNotch; }
            else { X += dx * t.Speed / 100; Y += dy * t.Speed / 100; }
            if (!f.Down && touchedAt >= 0)
            {
                if (t.Tap && now - touchedAt < TapMs && travel < TapMove) { click = several ? Pc.RightClick : Pc.LeftClick; clickUntil = now + ClickMs; }
                touchedAt = -1;
            }
            if (now < clickUntil) Clicks.Add(click);
            if (pad.IsDown(Btn.Touchpad)) { Clicks.Add(s.Count > 1 ? Pc.RightClick : Pc.LeftClick); pad.Set(Btn.Touchpad, false); }
        }

        // What is used here must not reach the game a second time.
        public byte[] ForGame(byte[] motion, Profile p)
        {
            bool gyro = p.Gyro.Use != GyroUse.Game, touch = p.Touch.Use != TouchUse.Game;
            if (motion == null || !gyro && !touch) return motion;
            if (motion == seen && gyro == cleanGyro && touch == cleanTouch) return cleaned;
            seen = motion;
            cleanGyro = gyro;
            cleanTouch = touch;
            cleaned = (byte[])motion.Clone();
            if (gyro) Array.Clear(cleaned, 12, 6);
            if (touch) { cleaned[34] |= 0x80; cleaned[38] |= 0x80; }
            return cleaned;
        }
    }
}
