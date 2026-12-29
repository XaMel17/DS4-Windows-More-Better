using System;
using System.Collections.Generic;

namespace MoreBetter
{
    // Gyroscope and touchpad of a PS4 or PS5 controller, in plain units, and the extra buttons made from them.
    public sealed class Senses
    {
        public const int PadWidth = 1920, PadHeight = 942;
        const double DegreesPerUnit = 2000.0 / 32768, UnitsPerG = 8192;
        const double Full = 250, Ring = .92, LeanAt = 25, LeanBack = 20;
        const double RestMs = 1000, Shaking = 1.6, MostDrift = 8, AskedShaking = 6, AskedDrift = 20, AskedMs = 3000;
        const double KnownDrift = 1; // what heat can add to a calibration
        const double Quick = 320, Calm = 90, TurnPulseMs = 80, CalmMs = 120, Upright = .35;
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
        // Held like a steering wheel: degrees to the right, more than one turn included.
        public double Wheel { get { return wheel - straight; } }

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
        double wheel, straight, turnedAt = -1, turnUntil = -1, calmFrom, askedAt = -1;
        Btn turned;
        bool asked, armed = true;

        // Slower movements than this are only trembling: known once the controller was calibrated.
        public double Trembling { get { return known == null ? 0 : known.Shake; } }
        Calibration known;

        // The way the controller is held now becomes straight ahead, and its mistakes at rest are measured again.
        public void Centre() { straight = wheel; asked = true; askedAt = restFrom = -1; }

        static short Word(byte[] m, int at) { return BitConverter.ToInt16(m, at); }
        internal static double[] TurningOf(byte[] m) { return new[] { Word(m, 12) * DegreesPerUnit, Word(m, 14) * DegreesPerUnit, Word(m, 16) * DegreesPerUnit }; }
        internal static double[] GravityOf(byte[] m) { return new[] { Word(m, 18) / UnitsPerG, Word(m, 20) / UnitsPerG, Word(m, 22) / UnitsPerG }; }

        // Tuned: the calibration that was already used on these movements.
        public void Read(double now, ref Pad pad, byte[] motion, bool corrected = false, Calibration tuned = null)
        {
            if (tuned != null && tuned.Off) tuned = null;
            if (tuned != known) { known = tuned; Array.Clear(drift, 0, 3); restFrom = -1; }
            if (pad.LT >= Full) pad.Set(Btn.LTFull, true);
            if (pad.RT >= Full) pad.Set(Btn.RTFull, true);
            if (StickSettings.Tilt(pad.LX, pad.LY) >= Ring) pad.Set(Btn.LRing, true);
            if (StickSettings.Tilt(pad.RX, pad.RY) >= Ring) pad.Set(Btn.RRing, true);
            if (motion == null) { if (seen != null) Forget(); return; }
            if (motion != seen) { seen = motion; Decode(now, motion, corrected); }
            if (pad.IsDown(Btn.Touchpad) && Count > 0) pad.Set(Zone(), true);
            if (now < swipeUntil) pad.Set(swipe, true);
            foreach (var b in leaning) if (b != Btn.A) pad.Set(b, true);
            if (now < turnUntil) pad.Set(turned, true);
        }

        void Forget()
        {
            seen = null;
            HasMotion = false;
            Pitch = Yaw = Roll = LeanRight = LeanUp = 0;
            Fingers[0] = Fingers[1] = new Finger();
            leaning[0] = leaning[1] = Btn.A;
            touchedAt = restFrom = turnedAt = -1;
            wheel = straight = 0;
        }

        Btn Zone() { return Count > 1 ? Btn.TouchTwo : Fingers[0].Y < PadHeight * .28 ? Btn.TouchTop : Fingers[0].X < PadWidth / 2 ? Btn.TouchLeft : Btn.TouchRight; }

        void Decode(double now, byte[] m, bool corrected)
        {
            GravityOf(m).CopyTo(G, 0);
            HasMotion = G[0] != 0 || G[1] != 0 || G[2] != 0;
            if (HasMotion) { var v = TurningOf(m); Turn(now, v[0], v[1], v[2], corrected); }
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
            Steer(now);
            Jerk(now);
        }

        // The gyroscope follows the movement, gravity says where down is when the controller is not flat.
        void Steer(double now)
        {
            double seconds = turnedAt < 0 ? 0 : Math.Min(.05, (now - turnedAt) / 1000);
            bool first = turnedAt < 0;
            turnedAt = now;
            wheel -= Yaw * seconds;
            if (Math.Sqrt(G[0] * G[0] + G[2] * G[2]) < Upright) return;
            double off = Math.IEEERemainder(Math.Atan2(-G[0], -G[2]) * 180 / Math.PI - wheel, 360);
            wheel += first ? off : off * Math.Min(1, seconds * 6);
        }

        // One quick turn of the wrists gives one press. The way back does not count.
        void Jerk(double now)
        {
            double fastest = Math.Max(Math.Abs(Yaw), Math.Abs(Pitch));
            if (fastest > Calm) calmFrom = now;
            if (!armed) { armed = now - calmFrom > CalmMs; return; }
            if (fastest < Quick) return;
            armed = false;
            turned = Math.Abs(Yaw) > Math.Abs(Pitch) ? (Yaw > 0 ? Btn.TurnLeft : Btn.TurnRight) : Pitch > 0 ? Btn.TurnUp : Btn.TurnDown;
            turnUntil = now + TurnPulseMs;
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
            // Only right after the button: later on, a slow and steady aim would pass for a mistake.
            if (asked && askedAt < 0) askedAt = now;
            if (asked && now - askedAt > AskedMs) { asked = false; restFrom = -1; }
            if (restFrom < 0) { restFrom = now; samples = 0; for (int i = 0; i < 3; i++) { low[i] = high[i] = v[i]; sum[i] = 0; } }
            samples++;
            bool still = true;
            double shaking = asked ? AskedShaking : Math.Max(Shaking, 3 * Trembling), most = asked ? AskedDrift : known != null ? KnownDrift : MostDrift;
            for (int i = 0; i < 3; i++)
            {
                low[i] = Math.Min(low[i], v[i]);
                high[i] = Math.Max(high[i], v[i]);
                sum[i] += v[i];
                if (high[i] - low[i] > shaking || Math.Abs(v[i]) > most) still = false;
            }
            if (!still) { restFrom = -1; return; }
            if (now - restFrom < RestMs) return;
            for (int i = 0; i < 3; i++) drift[i] = sum[i] / samples;
            restFrom = -1;
            asked = false;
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
    public enum GyroWhen { Always, Held, NotHeld, Toggle }
    public enum GyroWay { Both, Side, Up }
    public enum WheelOn { LeftStick, RightStick, Triggers }
    // Point: the place of the finger is the place of the pointer.
    public enum TouchUse { Game, Mouse, Stick, Point }

    public class GyroSettings
    {
        public GyroUse Use;
        public GyroWhen When;
        public Btn Button = Btn.LT;
        // Several buttons, as in "LT+R3": any of them, or all together with Every. Empty: only the one above.
        public string Buttons = "";
        public bool Every;
        // Percentages, except Still in degrees per second, Smooth in milliseconds and Angle in degrees.
        public int Speed = 100, Vertical = 100, Still = 1, Smooth, First = 10, Angle = 60, Max = 100, Middle = 3;
        public const int Upright = 85, MaxAngle = 900; // above Upright, the controller is held like a wheel and turns further
        public bool Lean, InvertX, InvertY;
        // Left: the left stick. Quick: only slow movements are smoothed.
        public bool Left, Quick;
        public GyroWay Way;
        public WheelOn Wheel;
        // Mouse distance of a full turn in the game, in pixels, once it was measured: 100% then turns the view as much as the hands.
        public int GameTurn;

        public List<Btn> Held() { return string.IsNullOrEmpty(Buttons) ? new List<Btn> { Button } : MacroText.ParseButtons(Buttons); }

        public void Hold(Btn b, bool on)
        {
            var list = Held();
            list.Remove(b);
            if (on) list.Add(b);
            if (list.Count == 0) return;
            Button = list[0];
            Buttons = list.Count == 1 ? "" : MacroText.Join(list);
        }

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
            Angle = Math.Max(20, Math.Min(MaxAngle, Angle));
            Max = Math.Max(20, Math.Min(100, Max));
            Middle = Math.Max(0, Math.Min(20, Middle));
            if (!Enum.IsDefined(typeof(GyroWay), Way)) Way = GyroWay.Both;
            if (!Enum.IsDefined(typeof(WheelOn), Wheel)) Wheel = WheelOn.LeftStick;
            GameTurn = GameTurn <= 0 ? 0 : Math.Max(StickSettings.LeastTurn, Math.Min(StickSettings.MostTurn, GameTurn));
            Buttons = Buttons ?? "";
            try { Held(); } catch (FormatException) { Buttons = ""; }
        }
    }

    public class TouchSettings
    {
        public TouchUse Use;
        public int Speed = 100;
        public bool Tap = true, Scroll = true;
        // Drag: a tap, then the finger back at once, keeps the click. Corner: a press at the bottom right is a right click. Left: the left stick.
        public bool Drag, Corner, Left, InvertX, InvertY;
        // Glide: the pointer keeps rolling when the finger leaves. Turn: degrees, for a thumb that comes from the side.
        public int Glide, Turn;

        public bool IsDefault() { return Use == TouchUse.Game; }

        public void Repair()
        {
            if (!Enum.IsDefined(typeof(TouchUse), Use)) Use = TouchUse.Game;
            Speed = Math.Max(10, Math.Min(400, Speed));
            Glide = Math.Max(0, Math.Min(100, Glide));
            Turn = Math.Max(-45, Math.Min(45, Turn));
        }
    }

    // Turns the gyroscope and the touchpad into mouse movements or into a stick.
    public sealed class Aim
    {
        const double PixelsPerDegree = 25, FullTurn = 180, FastFinger = 2.2, TapMs = 220, TapMove = 35, ClickMs = 45, UnitsPerNotch = 75;
        const double DragMs = 260, RollFrom = .12, RollEnd = .015, Border = .08, QuickSpeed = 25;

        public double X, Y, Wheel; // since the last Tick
        public readonly HashSet<Btn> Clicks = new HashSet<Btn>();
        // Place of the pointer from 0 to 1, when the touchpad chooses it.
        public bool Points;
        public double PointX, PointY;
        // Turned on and off by a rule.
        public volatile bool GyroOff;
        // The controller already moves the mouse of Windows by itself.
        public bool MouseMoves;

        double last = -1, side, lift, stickX, stickY, clickUntil = -1, touchedAt = -1, travel;
        int id = -1, x, y;
        bool several, wasHeld, switched, dragging;
        double turn, rollX, rollY, tappedAt = -1000;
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
            Points = false;
            Clicks.Clear();
            if (p.Gyro.Use != GyroUse.Game && !(MouseMoves && p.Gyro.Use == GyroUse.Mouse)) Gyro(ms, s, held, p.Gyro, ref pad);
            if (p.Touch.Use != TouchUse.Game) Touch(now, ms, s, p.Touch, ref pad); else id = -1;
        }

        GyroSettings read;
        string readFrom;
        List<Btn> buttons;

        bool On(Pad held, GyroSettings g)
        {
            if (g.When == GyroWhen.Always) return true;
            var from = g.Buttons + "/" + g.Button;
            if (read != g || readFrom != from) { read = g; readFrom = from; buttons = g.Held(); }
            bool now = g.Every;
            foreach (var b in buttons) if (held.IsDown(b) != g.Every) now = !g.Every;
            if (g.When != GyroWhen.Toggle) return now == (g.When == GyroWhen.Held);
            if (now && !wasHeld) switched = !switched;
            wasHeld = now;
            return switched;
        }

        void Gyro(double ms, Senses s, Pad held, GyroSettings g, ref Pad pad)
        {
            if (!On(held, g) || !s.HasMotion || GyroOff) { side = lift = 0; return; }
            double wait = g.Smooth;
            if (g.Quick) wait /= 1 + Math.Sqrt(s.Yaw * s.Yaw + s.Pitch * s.Pitch + s.Roll * s.Roll) / QuickSpeed;
            double keep = g.Smooth == 0 ? 0 : Math.Exp(-ms / wait);
            if (g.Use == GyroUse.Wheel)
            {
                turn = turn * keep + Limit((g.Angle > GyroSettings.Upright ? s.Wheel : s.LeanRight) / g.Angle) * (g.InvertX ? -1 : 1) * (1 - keep);
                double sent = Math.Abs(turn) < g.Middle / 100.0 ? 0 : turn;
                if (g.Wheel == WheelOn.LeftStick) pad.LX = Add(pad.LX, sent);
                else if (g.Wheel == WheelOn.RightStick) pad.RX = Add(pad.RX, sent);
                else if (sent > 0) pad.RT = Math.Max(pad.RT, (byte)Math.Round(sent * 255));
                else if (sent < 0) pad.LT = Math.Max(pad.LT, (byte)Math.Round(-sent * 255));
                return;
            }
            side = side * keep + -(g.Lean ? s.Roll : s.Yaw) * (1 - keep);
            lift = lift * keep + s.Pitch * (1 - keep);
            double speed = Math.Sqrt(side * side + lift * lift), still = Math.Max(g.Still, s.Trembling), k = speed <= still ? 0 : (speed - still) / speed;
            // Nothing is taken from a real movement when the view has to turn as much as the hands.
            bool same = g.Use == GyroUse.Mouse && g.GameTurn > 0;
            if (same) k = Math.Min(1, k * 1.5);
            k *= g.Speed / 100.0;
            double right = g.Way == GyroWay.Up ? 0 : side * k * (g.InvertX ? -1 : 1), up = g.Way == GyroWay.Side ? 0 : lift * k * g.Vertical / 100 * (g.InvertY ? -1 : 1);
            double far = (same ? g.GameTurn / 360.0 : PixelsPerDegree) * ms / 1000;
            if (g.Use == GyroUse.Mouse) { X += right * far; Y -= up * far; }
            else Push(ref pad, right / FullTurn, up / FullTurn, g.First / 100.0, g.Max / 100.0, g.Left);
        }

        static void Push(ref Pad pad, double right, double up, double first, double most, bool left)
        {
            double tilt = Math.Sqrt(right * right + up * up);
            if (tilt == 0) return;
            double k = (first + (Math.Max(first, most) - first) * Math.Min(1, tilt)) / tilt;
            if (left) { pad.LX = Add(pad.LX, right * k); pad.LY = Add(pad.LY, up * k); return; }
            pad.RX = Add(pad.RX, right * k);
            pad.RY = Add(pad.RY, up * k);
        }

        static short Add(short axis, double push) { return (short)Math.Round(Limit(axis / 32767.0 + push) * 32767); }

        void Touch(double now, double ms, Senses s, TouchSettings t, ref Pad pad)
        {
            var f = s.Fingers[0];
            double dx = 0, dy = 0;
            if (f.Down && f.Id == id) { dx = f.X - x; dy = f.Y - y; }
            bool landed = f.Down && touchedAt < 0;
            if (landed) { touchedAt = now; travel = 0; several = false; rollX = rollY = 0; dragging = t.Drag && t.Use == TouchUse.Mouse && now - tappedAt < DragMs; }
            if (f.Down) { several |= s.Count > 1; travel += Math.Abs(dx) + Math.Abs(dy); }
            id = f.Down ? f.Id : -1;
            x = f.X;
            y = f.Y;
            if (t.Turn != 0)
            {
                double angle = t.Turn * Math.PI / 180, cos = Math.Cos(angle), sin = Math.Sin(angle), old = dx;
                dx = dx * cos - dy * sin;
                dy = old * sin + dy * cos;
            }
            if (t.InvertX) dx = -dx;
            if (t.InvertY) dy = -dy;
            if (t.Use == TouchUse.Stick)
            {
                // The speed of the finger, averaged over a few reports.
                double keep = Math.Exp(-ms / 30);
                stickX = stickX * keep + dx * t.Speed / 100;
                stickY = stickY * keep + dy * t.Speed / 100;
                if (!f.Down || Math.Abs(stickX) + Math.Abs(stickY) < 1) { if (!f.Down) stickX = stickY = 0; }
                else Push(ref pad, stickX / (FastFinger * 30), -stickY / (FastFinger * 30), .1, 1, t.Left);
                if (!f.Down) touchedAt = -1;
                return;
            }
            if (s.Count > 1) { if (t.Scroll) Wheel -= dy / UnitsPerNotch; rollX = rollY = 0; }
            else if (t.Use == TouchUse.Point)
            {
                Points = f.Down;
                PointX = Inside(f.X / (double)Senses.PadWidth);
                PointY = Inside(f.Y / (double)Senses.PadHeight);
            }
            else
            {
                X += dx * t.Speed / 100;
                Y += dy * t.Speed / 100;
                Roll(ms, t, f.Down, dx, dy);
            }
            if (!f.Down && touchedAt >= 0)
            {
                if (t.Tap && now - touchedAt < TapMs && travel < TapMove) { click = several ? Pc.RightClick : Pc.LeftClick; clickUntil = now + ClickMs; tappedAt = now; rollX = rollY = 0; }
                touchedAt = -1;
                dragging = false;
            }
            if (now < clickUntil) Clicks.Add(click);
            if (dragging) Clicks.Add(Pc.LeftClick);
            if (!pad.IsDown(Btn.Touchpad)) return;
            bool corner = t.Corner && f.Down && f.X > Senses.PadWidth * .6 && f.Y > Senses.PadHeight * .6;
            Clicks.Add(s.Count > 1 || corner ? Pc.RightClick : Pc.LeftClick);
            pad.Set(Btn.Touchpad, false);
        }

        // The very edge of a touchpad is hard to reach.
        static double Inside(double v) { return Math.Max(0, Math.Min(1, (v - Border) / (1 - 2 * Border))); }

        // Like a ball that keeps rolling. Speeds are in pixels per millisecond.
        void Roll(double ms, TouchSettings t, bool down, double dx, double dy)
        {
            if (t.Glide == 0 || ms <= 0) return;
            if (down)
            {
                double keep = Math.Exp(-ms / 25);
                rollX = rollX * keep + dx * t.Speed / 100 / ms * (1 - keep);
                rollY = rollY * keep + dy * t.Speed / 100 / ms * (1 - keep);
                return;
            }
            double speed = Math.Sqrt(rollX * rollX + rollY * rollY);
            if (touchedAt >= 0 && speed < RollFrom || speed < RollEnd) { rollX = rollY = 0; return; }
            X += rollX * ms;
            Y += rollY * ms;
            double slower = Math.Exp(-ms / (60 + 9 * t.Glide));
            rollX *= slower;
            rollY *= slower;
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
