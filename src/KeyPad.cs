using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;

namespace MoreBetter
{
    // The keyboard and the mouse in place of a controller: which key is which button, for one profile.
    public class KeyLayout
    {
        public const int LeastSpeed = 10, MostSpeed = 500, MostSmall = 40, UsualSmall = 20;

        // K17 => LUp, M1 => RT. Null for the usual keys.
        public Dictionary<string, string> Map;
        // The mouse moves the right stick.
        public bool Aims = true, Invert;
        // In percent. Small: where the stick starts, because games ignore the first part of its way.
        public int Speed = 100, Small = UsualSmall;

        public bool IsDefault() { return Map == null && Aims && !Invert && Speed == 100 && Small == UsualSmall; }

        public void Repair()
        {
            Btn b;
            Speed = Math.Max(LeastSpeed, Math.Min(MostSpeed, Speed));
            Small = Math.Max(0, Math.Min(MostSmall, Small));
            if (Map != null) Map = Map.Where(m => KeyNames.Knows(m.Key) && KeyPad.TryTarget(m.Value, out b)).ToDictionary(m => m.Key, m => m.Value);
            if (Map != null && Same(Map, Usual)) Map = null;
        }

        internal Dictionary<string, string> Keys { get { return Map ?? Usual; } }

        internal static bool Same(Dictionary<string, string> a, Dictionary<string, string> b)
        {
            string v;
            return a.Count == b.Count && a.All(m => b.TryGetValue(m.Key, out v) && v == m.Value);
        }

        // By their place on the keyboard: W is Z on a French one.
        internal static readonly Dictionary<string, string> Usual = Read(
            "K17 LUp K31 LDown K30 LLeft K32 LRight K57 A K28 A K29 B K46 B K14 B K19 X K33 X K2 Y M3 Y K16 LB K18 RB W+ LB W- RB M1 RT M2 LT " +
            "K42 L3 K47 R3 M4 R3 M5 L3 K3 Up K4 Right K5 Down K6 Left K328 Up K333 Right K336 Down K331 Left K15 View K1 Menu K58 Slow");

        internal static readonly Dictionary<string, string> Racing = Read(
            "K17 RT K31 LT K30 LLeft K32 LRight K328 RT K336 LT K331 LLeft K333 LRight K57 A K28 A K18 B K14 B K16 X K19 Y K46 RB K47 R3 K42 LB " +
            "M1 A M2 B K3 Up K4 Right K5 Down K6 Left K15 View K1 Menu K58 Slow");

        static Dictionary<string, string> Read(string text)
        {
            var words = text.Split(' ');
            return Enumerable.Range(0, words.Length / 2).ToDictionary(i => words[2 * i], i => words[2 * i + 1]);
        }

        // Never changed in place: the loop may be reading it.
        internal KeyLayout With(Dictionary<string, string> map)
        {
            var next = (KeyLayout)MemberwiseClone();
            next.Map = Same(map, Usual) ? null : map;
            return next;
        }
        internal KeyLayout With(Action<KeyLayout> change)
        {
            var next = (KeyLayout)MemberwiseClone();
            change(next);
            return next;
        }
    }

    // For the whole tool.
    public class KeySetup
    {
        public const string UsualStart = "K66"; // F8

        public bool On;
        // For another player. Otherwise it plays together with the first controller, as one.
        public bool Apart;
        // Gives the keyboard and the mouse to the game as a controller, then gives them back.
        public string Start = UsualStart;

        public void Repair() { if (!KeyNames.Knows(Start) || Start[0] != 'K') Start = UsualStart; }
    }

    // K17: the key with this number, plus 256 for the second ones like the arrows. M1 to M5: buttons of the mouse. W+ and W-: its wheel.
    static class KeyNames
    {
        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint kind);

        public const int Second = 256, Win = 0x5B + Second, RightWin = 0x5C + Second, Alt = 0x38, AltGr = 0x38 + Second, Tab = 0x0F, Escape = 1, F4 = 0x3E, RightShift = 0x36;
        static readonly int[] Numpad = { 7, 8, 9, -1, 4, 5, 6, -1, 1, 2, 3, 0 }; // from 0x47 on

        public static bool Knows(string id)
        {
            int n;
            if (id == "W+" || id == "W-") return true;
            return id != null && id.Length > 1 && int.TryParse(id.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out n) && n > 0 && (id[0] == 'K' ? n < 2 * Second : id[0] == 'M' && n <= 5);
        }

        public static string Of(int key) { return "K" + key.ToString(CultureInfo.InvariantCulture); }

        // As it is written on the keyboard used now.
        public static string Name(string id)
        {
            if (id[0] == 'W') return Pc.Name(id == "W+" ? Pc.WheelUp : Pc.WheelDown);
            int n = int.Parse(id.Substring(1), CultureInfo.InvariantCulture);
            if (id[0] == 'M') return Pc.Name((Btn)((int)Pc.LeftClick - 1 + n));
            if (n >= 0x47 && n < 0x47 + Numpad.Length && Numpad[n - 0x47] >= 0) return Pc.Name(Pc.Key(0x60 + Numpad[n - 0x47]));
            int vk = (int)MapVirtualKey((uint)(n >= Second ? 0xE000 + n - Second : n), 3);
            return vk == 0 ? L.T("Key {0}", n) : Pc.Name(Pc.Key(vk));
        }
    }

    // The movements of the mouse become the tilt of a stick: the faster, the further.
    // What the stick could not give yet is kept for a moment, so that a turn goes as far as the hand did.
    public sealed class MouseStick
    {
        const double FullSpeed = 4; // movements per millisecond that push the stick all the way, at 100%
        const double LeastMs = 10, MostMs = 26, KeptMs = 60, Still = .01, Steps = 2.5;

        double x, y; // milliseconds of a stick pushed all the way that are left to give
        double gap = 4, lastAt = -1000;
        public double X { get; private set; }
        public double Y { get; private set; }

        public void Add(int dx, int dy, double now, int speed)
        {
            // A slow mouse speaks 125 times per second: its movements are spread more.
            double since = now - lastAt;
            if (since < 30) gap += (since - gap) * .1;
            lastAt = now;
            x += dx * speed / 100.0 / FullSpeed;
            y += dy * speed / 100.0 / FullSpeed;
            double left = Math.Sqrt(x * x + y * y);
            if (left > KeptMs) { x *= KeptMs / left; y *= KeptMs / left; }
        }

        public void Step(double ms)
        {
            double over = Math.Max(LeastMs, Math.Min(MostMs, gap * Steps)), left = Math.Sqrt(x * x + y * y), tilt = left / over;
            if (tilt < Still) { x = y = X = Y = 0; return; }
            double given = tilt >= 1 ? Math.Min(left, ms) : left * (1 - Math.Exp(-ms / over));
            tilt = Math.Min(1, tilt);
            X = x / left * tilt;
            Y = y / left * tilt;
            x -= x / left * given;
            y -= y / left * given;
        }

        public void Stop() { x = y = X = Y = 0; }
    }

    public sealed class KeyPad
    {
        public const int Slot = 100; // among the controllers
        internal const Btn Slow = (Btn)900; // halves the left stick
        const double Diagonal = .7071, HalfTilt = .5, NotchMs = 50, BetweenMs = 35, MostMs = 50;
        const int MostNotches = 4;

        class Notches { public int Left; public double Until; public bool Down; }

        readonly object gate = new object();
        readonly Func<double> clock;
        // Held now, among those with a button. Then those whose press nobody else saw, and those whose press went to Windows: the release has to do the same.
        readonly HashSet<string> down = new HashSet<string>(), eaten = new HashSet<string>(), passed = new HashSet<string>();
        readonly Notches up = new Notches(), back = new Notches();
        readonly MouseStick stick = new MouseStick();
        KeyLayout layout = new KeyLayout();
        Dictionary<string, Btn> map;
        string start = KeySetup.UsualStart;
        bool on, away, armed, here, alt, win;
        int playedIn, seenFront;
        double last;
        Pad now;
        Action<string> wanted;

        // The process of the window in front, and this one.
        public Func<int> Front = () => 0;
        public int Own = Process.GetCurrentProcess().Id;
        // Told each time the keyboard and the mouse become a controller, or themselves again.
        public event Action<bool> Switched;

        public KeyPad() { var watch = Stopwatch.StartNew(); clock = () => watch.Elapsed.TotalMilliseconds; map = Read(layout); }
        internal KeyPad(Func<double> clock) { this.clock = clock; map = Read(layout); }

        public static bool TryTarget(string text, out Btn b)
        {
            b = Slow;
            return text == "Slow" || text != null && Enum.TryParse(text, out b) && Enum.IsDefined(typeof(Btn), b) && b <= Btn.RRight && b.ToString() == text;
        }

        static Dictionary<string, Btn> Read(KeyLayout from)
        {
            var read = new Dictionary<string, Btn>();
            Btn b;
            foreach (var m in from.Keys) if (TryTarget(m.Value, out b)) read[m.Key] = b;
            return read;
        }

        // Games get them right now. Not in another window than the one it was started in.
        public bool Live { get { lock (gate) return on && !away; } }
        public bool On { get { lock (gate) return on; } }
        public string Start { get { lock (gate) return start; } set { lock (gate) start = value; } }
        // The tool runs with them, so that the start key works in games. Here: the page of the keys is in front, where they can be tried.
        public bool Armed { get { lock (gate) return armed; } set { lock (gate) armed = value; Settle(); } }
        public bool Here { get { lock (gate) return here; } set { lock (gate) { if (here == value) return; here = value; if (!value) wanted = null; if (!on) down.Clear(); } Settle(); } }
        // The next key pressed goes there and nowhere else.
        public Action<string> Wanted { set { lock (gate) wanted = value; } }
        internal bool Asking { get { lock (gate) return wanted != null; } }

        void Settle()
        {
            bool stop;
            lock (gate) stop = on && !(armed && playedIn != Own || here && playedIn == Own);
            if (stop) Stop();
        }

        public void Stop()
        {
            lock (gate) { if (!on) return; on = away = false; Release(); }
            Say(false);
        }

        void Say(bool now) { var told = Switched; if (told != null) told(now); }

        void Release()
        {
            down.Clear();
            up.Left = back.Left = 0;
            up.Down = back.Down = false;
            stick.Stop();
            now = new Pad();
        }

        // Another window came in front, or the game came back.
        public void Look()
        {
            int front = Front();
            lock (gate)
            {
                // The lock screen keeps the releases for itself.
                if (front != seenFront) { seenFront = front; alt = win = false; if (front == 0) { eaten.Clear(); passed.Clear(); } }
                if (!on) return;
                bool before = away;
                away = front != playedIn;
                if (away && !before) Release();
            }
        }

        // The answer: true when nobody else must get it.
        public bool Key(int key, bool pressed)
        {
            if (key == KeyNames.Second + KeyNames.RightShift) key = KeyNames.RightShift;
            bool isAlt = key == KeyNames.Alt || key == KeyNames.AltGr, isWin = key == KeyNames.Win || key == KeyNames.RightWin;
            if (isAlt) alt = pressed;
            if (isWin) { win = pressed; return false; }
            // Alt + Tab and everything with the Windows key always work.
            if (pressed && (win || alt && (key == KeyNames.Tab || key == KeyNames.Escape || key == KeyNames.F4))) return false;
            var eat = Press(KeyNames.Of(key), pressed);
            return eat && !isAlt;
        }

        public bool Button(int n, bool pressed) { return Press("M" + n, pressed); }

        bool Press(string id, bool pressed)
        {
            Action<string> told = null;
            bool switched = false, state = false;
            lock (gate)
            {
                if (!pressed) { down.Remove(id); passed.Remove(id); return eaten.Remove(id); }
                if (wanted != null)
                {
                    told = wanted;
                    wanted = null;
                    eaten.Add(id);
                }
                else if (id == start)
                {
                    if (eaten.Contains(id)) return true; // held
                    int front = Front();
                    bool leaves = on && front == playedIn;
                    if (!leaves)
                    {
                        if (front == 0 || (front == Own ? !here : !armed)) return Pass(id);
                        playedIn = front;
                        away = false;
                    }
                    eaten.Add(id);
                    on = state = !leaves;
                    switched = true;
                    Release();
                }
                else if (!map.ContainsKey(id)) return Pass(id);
                else if (on && !away) { down.Add(id); if (passed.Contains(id)) return false; eaten.Add(id); return true; }
                else { if (here && !on) down.Add(id); return Pass(id); }
            }
            if (told != null) told(id);
            if (switched) Say(state);
            return true;
        }

        bool Pass(string id)
        {
            if (eaten.Contains(id)) return true;
            passed.Add(id);
            return false;
        }

        public bool Turn(int notches)
        {
            lock (gate)
            {
                if (!on || away || !map.ContainsKey(notches > 0 ? "W+" : "W-")) return false;
                var n = notches > 0 ? up : back;
                n.Left = Math.Min(MostNotches, n.Left + Math.Abs(notches));
                return true;
            }
        }

        public bool Aims { get { lock (gate) return on && !away && layout.Aims; } }

        public void Move(int dx, int dy) { lock (gate) if (on && !away && layout.Aims) stick.Add(dx, dy, clock(), layout.Speed); }

        static bool Beat(Notches n, double at)
        {
            if (at < n.Until) return n.Down;
            if (n.Down) { n.Down = false; n.Until = at + BetweenMs; }
            else if (n.Left > 0) { n.Down = true; n.Left--; n.Until = at + NotchMs; }
            return n.Down;
        }

        // What the controller sends now, with the keys of this profile.
        public Pad Step(KeyLayout wantedLayout)
        {
            lock (gate)
            {
                if (wantedLayout != layout) { layout = wantedLayout; map = Read(layout); }
                double at = clock(), ms = Math.Min(MostMs, at - last);
                last = at;
                var p = new Pad();
                int lx = 0, ly = 0, rx = 0, ry = 0;
                bool slow = false;
                foreach (var id in down) Add(id, ref p, ref lx, ref ly, ref rx, ref ry, ref slow);
                if (Beat(up, at)) Add("W+", ref p, ref lx, ref ly, ref rx, ref ry, ref slow);
                if (Beat(back, at)) Add("W-", ref p, ref lx, ref ly, ref rx, ref ry, ref slow);
                Tilt(Math.Sign(lx), Math.Sign(ly), slow ? HalfTilt : 1, ref p.LX, ref p.LY);
                Tilt(Math.Sign(rx), Math.Sign(ry), 1, ref p.RX, ref p.RY);
                if (layout.Aims)
                {
                    stick.Step(ms);
                    double tilt = Math.Sqrt(stick.X * stick.X + stick.Y * stick.Y), first = layout.Small / 100.0;
                    if (tilt > 0)
                    {
                        double k = (first + (1 - first) * tilt) / tilt * short.MaxValue;
                        p.RX = (short)Math.Round(stick.X * k);
                        p.RY = (short)Math.Round(stick.Y * k * (layout.Invert ? 1 : -1));
                    }
                }
                now = p;
                return on && !away ? p : new Pad();
            }
        }

        // The last one made by Step, also when the keys are only tried on their page.
        public Pad Now { get { lock (gate) return now; } }

        static void Tilt(int x, int y, double size, ref short toX, ref short toY)
        {
            if (x != 0 && y != 0) size *= Diagonal;
            toX = (short)(x * size * short.MaxValue);
            toY = (short)(y * size * short.MaxValue);
        }

        // A key held while the profile changes may have nothing to do in the new one.
        void Add(string id, ref Pad p, ref int lx, ref int ly, ref int rx, ref int ry, ref bool slow)
        {
            Btn b;
            if (!map.TryGetValue(id, out b)) return;
            switch (b)
            {
                case Slow: slow = true; break;
                case Btn.LUp: ly++; break;
                case Btn.LDown: ly--; break;
                case Btn.LLeft: lx--; break;
                case Btn.LRight: lx++; break;
                case Btn.RUp: ry++; break;
                case Btn.RDown: ry--; break;
                case Btn.RLeft: rx--; break;
                case Btn.RRight: rx++; break;
                default: p.Set(b, true); break;
            }
        }
    }
}
