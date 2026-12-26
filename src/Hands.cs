using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;

namespace MoreBetter
{
    // Keyboard keys and mouse buttons are numbered after the buttons of the controller, so that a rule can mix them. Written K65 or M1.
    public static class Pc
    {
        const int Keyboard = 1000, Mouse = 1300;
        public const Btn LeftClick = (Btn)1301, RightClick = (Btn)1302, MiddleClick = (Btn)1303, Back = (Btn)1304, Forward = (Btn)1305,
            WheelUp = (Btn)1306, WheelDown = (Btn)1307, MoveUp = (Btn)1308, MoveDown = (Btn)1309, MoveLeft = (Btn)1310, MoveRight = (Btn)1311;

        static readonly string[] MouseNames = { "Left click", "Right click", "Middle click", "Mouse back", "Mouse forward", "Wheel up", "Wheel down", "Mouse up", "Mouse down", "Mouse left", "Mouse right" };

        // Windows calls these keys Prior, Capital or OemPeriod.
        static readonly Dictionary<int, string> Known = new Dictionary<int, string>
        {
            { 0x08, "Backspace" }, { 0x09, "Tab" }, { 0x0D, "Enter" }, { 0x10, "Shift" }, { 0x11, "Ctrl" }, { 0x12, "Alt" }, { 0x13, "Pause" }, { 0x14, "Caps Lock" }, { 0x1B, "Esc" }, { 0x20, "Space" },
            { 0x21, "Page Up" }, { 0x22, "Page Down" }, { 0x23, "End" }, { 0x24, "Home" }, { 0x25, "Left arrow" }, { 0x26, "Up arrow" }, { 0x27, "Right arrow" }, { 0x28, "Down arrow" },
            { 0x2C, "Print Screen" }, { 0x2D, "Insert" }, { 0x2E, "Delete key" }, { 0x5B, "Windows" }, { 0x5C, "Windows" }, { 0x5D, "Menu key" }, { 0x90, "Num Lock" }, { 0x91, "Scroll Lock" },
            { 0xA0, "Shift" }, { 0xA1, "Right Shift" }, { 0xA2, "Ctrl" }, { 0xA3, "Right Ctrl" }, { 0xA4, "Alt" }, { 0xA5, "Alt Gr" },
            { 0xAD, "Mute sound" }, { 0xAE, "Volume -" }, { 0xAF, "Volume +" }, { 0xB0, "Next track" }, { 0xB1, "Previous track" }, { 0xB2, "Stop music" }, { 0xB3, "Play/Pause" }
        };

        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint kind);
        [DllImport("user32.dll")] static extern uint MapVirtualKeyEx(uint code, uint kind, IntPtr layout);
        [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(uint thread);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, IntPtr process);

        const int LayoutMs = 200;
        static IntPtr layout;
        static int layoutAt;

        // The keyboard of the window in front. A thread without a window keeps the one it started with, even when the user chooses another in Windows.
        public static IntPtr Layout
        {
            get
            {
                int now = Environment.TickCount;
                var known = layout;
                if (known != IntPtr.Zero && unchecked(now - layoutAt) <= LayoutMs) return known;
                known = GetKeyboardLayout(GetWindowThreadProcessId(GetForegroundWindow(), IntPtr.Zero));
                if (known == IntPtr.Zero) known = GetKeyboardLayout(0);
                layoutAt = now;
                return layout = known;
            }
        }
        internal static void ForgetLayout() { layout = IntPtr.Zero; }
        internal static uint Map(uint code, uint kind) { return MapVirtualKeyEx(code, kind, Layout); }

        public static bool Is(Btn b) { return (int)b > Keyboard; }
        public static bool IsKey(Btn b) { return (int)b > Keyboard && (int)b < Mouse; }
        public static Btn Key(int vk) { return (Btn)(Keyboard + vk); }
        // The key at this place on the keyboard, whatever is written on it.
        public static Btn At(int scan) { return Key((int)Map((uint)scan, 1)); }
        public static int Code(Btn b) { return (int)b - (IsKey(b) ? Keyboard : Mouse); }

        public static bool IsModifier(Btn b)
        {
            int vk = IsKey(b) ? Code(b) : 0;
            return vk >= 0x10 && vk <= 0x12 || vk >= 0xA0 && vk <= 0xA5 || vk == 0x5B || vk == 0x5C;
        }

        // The way people say it: Ctrl + C.
        public static List<Btn> Sort(IEnumerable<Btn> buttons) { return buttons.Distinct().OrderBy(b => !Is(b) ? 0 : IsModifier(b) ? 1 : 2).ThenBy(b => b).ToList(); }

        public static string Text(Btn b) { return !Is(b) ? b.ToString() : (IsKey(b) ? "K" : "M") + Code(b).ToString(CultureInfo.InvariantCulture); }

        public static bool TryParse(string text, out Btn b)
        {
            int n;
            b = Btn.A;
            if (text.Length < 2 || text[0] != 'K' && text[0] != 'M' || !int.TryParse(text.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out n)) return false;
            bool key = text[0] == 'K';
            if (n < 1 || n > (key ? 254 : MouseNames.Length)) return false;
            b = (Btn)((key ? Keyboard : Mouse) + n);
            return true;
        }

        public static string Name(Btn b)
        {
            int n = Code(b);
            if (!IsKey(b)) return L.T(MouseNames[n - 1]);
            string name;
            if (Known.TryGetValue(n, out name)) return name == "Tab" || name == "Ctrl" || name == "Alt" || name == "Alt Gr" || name == "Windows" ? name : L.T(name);
            if (n >= 0x60 && n <= 0x69) return L.T("Numpad {0}", n - 0x60);
            if (n >= 0x70 && n <= 0x87) return "F" + (n - 0x6F);
            if (n >= 0x41 && n <= 0x5A || n >= 0x30 && n <= 0x39) return ((char)n).ToString();
            uint letter = MapVirtualKey((uint)n, 2) & 0x7FFF;
            return letter > 32 ? char.ToUpper((char)letter).ToString() : ((System.Windows.Forms.Keys)n).ToString();
        }
    }

    public interface IHands
    {
        void Press(Btn key, bool down);
        // One character, even one that this keyboard doesn't have.
        void Write(char c);
        void Move(int x, int y);
        // From 0 to 1 on the main screen.
        void Place(double x, double y);
        // In hundred-twentieths of a notch, upwards.
        void Wheel(int amount);
    }

    // Types and moves the mouse for real.
    sealed class WindowsHands : IHands
    {
        [StructLayout(LayoutKind.Sequential)] struct MouseInput { public int X, Y; public int Data; public uint Flags, Time; public IntPtr Extra; }
        [StructLayout(LayoutKind.Sequential)] struct KeyInput { public ushort Vk, Scan; public uint Flags, Time; public IntPtr Extra; }
        [StructLayout(LayoutKind.Explicit)] struct Either { [FieldOffset(0)] public MouseInput Mouse; [FieldOffset(0)] public KeyInput Key; }
        [StructLayout(LayoutKind.Sequential)] struct Input { public uint Type; public Either What; }

        [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint count, Input[] inputs, int size);

        const uint Extended = 1, Up = 2, ByLetter = 4, ByScan = 8;

        static void Send(Input i) { SendInput(1, new[] { i }, Marshal.SizeOf(typeof(Input))); }

        static void Mouse(uint flags, int data = 0, int x = 0, int y = 0) { Send(new Input { What = new Either { Mouse = new MouseInput { Flags = flags, Data = data, X = x, Y = y } } }); }

        public void Move(int x, int y) { Mouse(1, 0, x, y); }
        public void Place(double x, double y) { Mouse(0x8001, 0, (int)Math.Round(x * 65535), (int)Math.Round(y * 65535)); }
        public void Wheel(int amount) { Mouse(0x800, amount); }

        public void Press(Btn b, bool down)
        {
            int n = Pc.Code(b);
            if (Pc.IsKey(b))
            {
                bool extended;
                int scan = Held(n, down, out extended);
                var key = new KeyInput { Vk = (ushort)n, Scan = (ushort)scan, Flags = (down ? 0 : Up) | (extended ? Extended : 0) };
                if (scan != 0) { key.Flags |= ByScan; key.Vk = 0; }
                Send(new Input { Type = 1, What = new Either { Key = key } });
            }
            else if (n <= 3) Mouse(down ? 2u << (n - 1) * 2 : 4u << (n - 1) * 2);
            else if (n <= 5) Mouse(down ? 0x80u : 0x100u, n - 3);
        }

        public void Write(char c) { foreach (var up in new uint[] { 0, Up }) Send(new Input { Type = 1, What = new Either { Key = new KeyInput { Scan = c, Flags = ByLetter | up } } }); }

        readonly int[] held = new int[256];

        // A key comes up where it went down, even if the user changed the keyboard in between.
        internal int Held(int vk, bool down, out bool extended)
        {
            const int Known = 0x200, Second = 0x100;
            int was = held[vk];
            held[vk] = 0;
            if (!down && was != 0) { extended = (was & Second) != 0; return was & 0xFF; }
            int scan = PlaceOf(vk, out extended);
            if (down) held[vk] = Known | (extended ? Second : 0) | scan;
            return scan;
        }

        // Many games only look at the place of the key. Pause, Num Lock, Print Screen and the music keys have no simple one.
        internal static int PlaceOf(int vk, out bool extended)
        {
            uint scan = vk == 0x13 || vk == 0x2C || vk == 0x90 || vk > 0xA5 && vk < 0xBA ? 0 : Pc.Map((uint)vk, 4);
            extended = scan > 0xFF || IsExtended(vk);
            return (int)(scan & 0xFF);
        }

        // The arrows and their neighbours share their place with the numpad.
        static bool IsExtended(int vk) { return vk >= 0x21 && vk <= 0x28 || vk == 0x2D || vk == 0x2E || vk == 0x5B || vk == 0x5C || vk == 0x5D || vk == 0x6F || vk == 0x90 || vk == 0xA3 || vk == 0xA5; }
    }

    // Remembers what is held on the keyboard and the mouse, and only sends what changes.
    public sealed class Hands
    {
        const double MoveSpeed = 0.9, MoveEveryMs = .9,  NotchMs = 110, FirstNotchMs = 280, RushMs = 700, RushFirst = .35, RushLast = 2.2;
        readonly IHands to;
        readonly HashSet<Btn> down = new HashSet<Btn>();
        double movedAt = -1, restX, restY, restWheel, nextNotch, last = -1, pushedMs, pointX = -1, pointY = -1;

        // Of the mouse moved by buttons, in percent. Rush: slow at first, then faster and faster.
        public int Speed = 100;
        public bool Rush;

        public Hands(IHands to) { this.to = to; }

        // x and y in pixels, wheel in notches, since the last call.
        public void Show(double now, ICollection<Btn> wanted, double x, double y, double wheel)
        {
            if (to == null) return;
            double ms = last < 0 ? 0 : Math.Min(50, now - last);
            last = now;
            if (wanted.Count != down.Count || !down.SetEquals(wanted)) Change(now, wanted);
            if (down.Count > 0)
            {
                bool moves = down.Contains(Pc.MoveUp) || down.Contains(Pc.MoveDown) || down.Contains(Pc.MoveLeft) || down.Contains(Pc.MoveRight);
                pushedMs = moves ? Math.Min(RushMs, pushedMs + ms) : 0;
                double step = MoveSpeed * ms * Speed / 100 * (Rush ? RushFirst + (RushLast - RushFirst) * pushedMs / RushMs : 1);
                x += (down.Contains(Pc.MoveRight) ? step : 0) - (down.Contains(Pc.MoveLeft) ? step : 0);
                y += (down.Contains(Pc.MoveDown) ? step : 0) - (down.Contains(Pc.MoveUp) ? step : 0);
                int turn = (down.Contains(Pc.WheelUp) ? 1 : 0) - (down.Contains(Pc.WheelDown) ? 1 : 0);
                if (turn != 0 && now >= nextNotch) { to.Wheel(turn * 120); nextNotch = now + NotchMs; }
            }
            restX += x; restY += y; restWheel += wheel;
            // Like a good mouse, not faster: some games choke on more.
            bool due = movedAt < 0 || now - movedAt >= MoveEveryMs || now < movedAt;
            int px = due ? (int)restX : 0, py = due ? (int)restY : 0, notches = (int)restWheel;
            restX -= px; restY -= py; restWheel -= notches;
            if (px != 0 || py != 0) { to.Move(px, py); movedAt = now; }
            if (notches != 0) to.Wheel(notches * 120);
        }

        // The pointer goes straight to a place, and only when that place changes.
        public void Point(double x, double y)
        {
            if (to == null || Math.Abs(x - pointX) + Math.Abs(y - pointY) < .0005) return;
            to.Place(pointX = x, pointY = y);
        }

        // Ctrl goes down before C and comes up after it.
        void Change(double now, ICollection<Btn> wanted)
        {
            foreach (var b in down.Where(b => !wanted.Contains(b)).OrderBy(Pc.IsModifier).ToList()) { down.Remove(b); if (!OnlyMoves(b)) to.Press(b, false); }
            foreach (var b in wanted.Where(b => !down.Contains(b)).OrderByDescending(Pc.IsModifier).ToList())
            {
                down.Add(b);
                if (b == Pc.WheelUp || b == Pc.WheelDown) { to.Wheel(b == Pc.WheelUp ? 120 : -120); nextNotch = now + FirstNotchMs; }
                else if (!OnlyMoves(b)) to.Press(b, true);
            }
        }

        static bool OnlyMoves(Btn b) { return b >= Pc.WheelUp; }

        public void Release() { if (to != null) Change(0, new Btn[0]); restX = restY = restWheel = 0; }
    }
}
