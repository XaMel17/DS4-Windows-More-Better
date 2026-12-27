using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace MoreBetter
{
    // What a controller declares, counted from 0. Axes are in the order that DirectInput gives them, which the known layouts follow.
    public class PadParts
    {
        public const int X = 0x10030, Y = 0x10031, Z = 0x10032, Rx = 0x10033, Ry = 0x10034, Rz = 0x10035, Slider = 0x10036, Hat = 0x10039, Gas = 0x200C4, Brake = 0x200C5;
        const int Dial = 0x10037, Wheel = 0x10038, Rudder = 0x200BA, Throttle = 0x200BB, Steering = 0x200C8;
        static readonly int[] Order = { X, Steering, Y, Gas, Z, Rx, Ry, Rz, Rudder, Brake, Slider, Throttle, Dial, Wheel };

        // The axes by their HID usage, page included, and the number that each button has for Windows.
        public int[] Axes = new int[0], Buttons = new int[0];
        public int Hats;
        // A stick to fly with, a wheel, or an old controller.
        public bool IsJoystick;

        public int At(int usage) { return Array.IndexOf(Axes, usage); }
        public bool Plays { get { return Buttons.Length >= 2 && (At(X) >= 0 && At(Y) >= 0 || Hats > 0); } }
        internal static int PlaceOf(int usage) { return Array.IndexOf(Order, usage); }
    }

    // What it says now.
    public sealed class RawState
    {
        public ulong Buttons;
        // The same axes twice: -1 to 1 around the middle, and 0 to 1 from the lowest value.
        public double[] Axes, Levels;
        // Eighths of a turn from the top, below 0 in the middle.
        public int[] Hats;
        // Two keys that some controllers send in place of buttons, as phones expect.
        public bool Home, Back;

        public RawState(PadParts p)
        {
            Axes = new double[p.Axes.Length];
            Levels = new double[p.Axes.Length];
            Hats = Enumerable.Repeat(-1, p.Hats).ToArray();
        }

        public RawState Clone()
        {
            var c = (RawState)MemberwiseClone();
            c.Axes = (double[])Axes.Clone();
            c.Levels = (double[])Levels.Clone();
            c.Hats = (int[])Hats.Clone();
            return c;
        }

        internal void SetAxis(int i, long v, long min, long max)
        {
            long mid = (min + max + 1) / 2;
            v = Math.Max(min, Math.Min(max, v));
            Axes[i] = v >= mid ? (v - mid) / (double)Math.Max(1, max - mid) : (v - mid) / (double)Math.Max(1, mid - min);
            Levels[i] = (v - min) / (double)(max - min);
        }
    }

    // Reads the messages with what Windows knows about the device.
    sealed class HidShape : PadParts
    {
        const int CapSize = 72, MostButtons = 64;
        const ushort ButtonPage = 9, MediaPage = 12;

        sealed class Value { public ushort Page, Usage, Link; public byte Report; public int Bits; public long Min, Max; }

        readonly IntPtr data;
        readonly Value[] axes, hats;
        readonly int[] places = new int[byte.MaxValue + 1];
        readonly ushort[] held = new ushort[128];
        readonly byte report;
        public readonly int Length;

        // "data" has to stay there as long as this is used.
        public HidShape(IntPtr data)
        {
            this.data = data;
            var caps = new ushort[32];
            if (Hid.HidP_GetCaps(data, caps) != Hid.Ok) { axes = hats = new Value[0]; return; }
            IsJoystick = caps[1] == 1 && caps[0] == 4;
            Length = caps[2];
            var values = ValuesOf(caps[24]);
            // Several kinds of messages: only the one with the sticks counts.
            values = values.GroupBy(v => new { v.Report, v.Page, v.Usage, v.Link }).Select(g => g.First()).ToList(); // declared twice, read once
            var main = values.OrderBy(v => (uint)PlaceOf(v.Page << 16 | v.Usage)).FirstOrDefault();
            report = main == null ? (byte)0 : main.Report;
            axes = values.Where(v => v.Report == report && PlaceOf(v.Page << 16 | v.Usage) >= 0).OrderBy(v => PlaceOf(v.Page << 16 | v.Usage)).ToArray();
            hats = values.Where(v => v.Report == report && (v.Page << 16 | v.Usage) == Hat).ToArray();
            Axes = axes.Select(v => v.Page << 16 | v.Usage).ToArray();
            Hats = hats.Length;
            Buttons = ButtonsOf(caps[23]);
            for (int i = 0; i < Buttons.Length; i++) places[Buttons[i]] = i + 1;
        }

        List<Value> ValuesOf(ushort count)
        {
            var found = new List<Value>();
            var raw = new byte[CapSize * Math.Max(1, (int)count)];
            if (count == 0 || Hid.HidP_GetValueCaps(0, raw, ref count, data) != Hid.Ok) return found;
            for (int i = 0; i < count; i++)
            {
                int at = i * CapSize, bits = BitConverter.ToUInt16(raw, at + 18), first = BitConverter.ToUInt16(raw, at + 56);
                int last = raw[at + 12] != 0 ? BitConverter.ToUInt16(raw, at + 58) : first;
                if (raw[at + 3] != 0 || raw[at + 15] == 0 || bits == 0 || bits > 32) continue; // another name for the same one, or a movement
                long min = BitConverter.ToInt32(raw, at + 40), max = BitConverter.ToInt32(raw, at + 44);
                if (max <= min) { min = 0; max = (1L << bits) - 1; } // written as if it had a sign
                for (int usage = first; usage <= last && found.Count < 64; usage++)
                    found.Add(new Value { Page = BitConverter.ToUInt16(raw, at), Usage = (ushort)usage, Link = BitConverter.ToUInt16(raw, at + 6), Report = raw[at + 2], Bits = bits, Min = min, Max = max });
            }
            return found;
        }

        int[] ButtonsOf(ushort count)
        {
            var found = new SortedSet<int>();
            var raw = new byte[CapSize * Math.Max(1, (int)count)];
            if (count == 0 || Hid.HidP_GetButtonCaps(0, raw, ref count, data) != Hid.Ok) return new int[0];
            for (int i = 0; i < count; i++)
            {
                int at = i * CapSize, first = BitConverter.ToUInt16(raw, at + 56), last = raw[at + 12] != 0 ? BitConverter.ToUInt16(raw, at + 58) : first;
                if (BitConverter.ToUInt16(raw, at) != ButtonPage || raw[at + 2] != report) continue;
                for (int usage = Math.Max(1, first); usage <= Math.Min(last, byte.MaxValue) && found.Count < MostButtons; usage++) found.Add(usage);
            }
            return found.ToArray();
        }

        // False for a message about something else.
        public bool Read(byte[] r, RawState s)
        {
            if (r[0] != report) return false;
            uint raw;
            for (int i = 0; i < axes.Length; i++) if (Hid.HidP_GetUsageValue(0, axes[i].Page, axes[i].Link, axes[i].Usage, out raw, data, r, (uint)r.Length) == Hid.Ok) s.SetAxis(i, Signed(raw, axes[i]), axes[i].Min, axes[i].Max);
            for (int i = 0; i < hats.Length; i++)
            {
                if (Hid.HidP_GetUsageValue(0, hats[i].Page, hats[i].Link, hats[i].Usage, out raw, data, r, (uint)r.Length) != Hid.Ok) continue;
                long v = Signed(raw, hats[i]), ways = hats[i].Max - hats[i].Min + 1;
                s.Hats[i] = v < hats[i].Min || v > hats[i].Max ? -1 : (int)((v - hats[i].Min) * 8 / ways);
            }
            s.Buttons = 0;
            uint n = (uint)held.Length;
            if (Buttons.Length > 0 && Hid.HidP_GetUsages(0, ButtonPage, 0, held, ref n, data, r, (uint)r.Length) == Hid.Ok)
                for (int i = 0; i < n; i++) if (held[i] < places.Length && places[held[i]] > 0) s.Buttons |= 1UL << places[held[i]] - 1;
            return true;
        }

        static long Signed(uint raw, Value v) { return v.Min < 0 ? (int)(raw << 32 - v.Bits) >> 32 - v.Bits : (long)raw; }

        // The two keys, for the side of the controller that sends them.
        public static bool ReadKeys(IntPtr data, byte[] r, ushort[] room, out bool home, out bool back)
        {
            uint n = (uint)room.Length;
            home = back = false;
            if (Hid.HidP_GetUsages(0, MediaPage, 0, room, ref n, data, r, (uint)r.Length) != Hid.Ok) return false;
            for (int i = 0; i < n; i++) { home |= room[i] == PadLayout.HomeKey; back |= room[i] == PadLayout.BackKey; }
            return true;
        }

        public enum Side { Other, Pad, Keys }

        // Asked without opening it for good: Windows answers even for the devices that it keeps for itself.
        public static Side SideOf(string path)
        {
            using (var h = Hid.Open(path, 0))
            {
                IntPtr data;
                if (h.IsInvalid || !Hid.HidD_GetPreparsedData(h, out data)) return Side.Other;
                try
                {
                    var caps = new ushort[32];
                    if (Hid.HidP_GetCaps(data, caps) != Hid.Ok) return Side.Other;
                    if (caps[1] == MediaPage && caps[0] == 1) return Side.Keys;
                    return caps[1] == 1 && (caps[0] == 4 || caps[0] == 5) && new HidShape(data).Plays ? Side.Pad : Side.Other;
                }
                finally { Hid.HidD_FreePreparsedData(data); }
            }
        }
    }

    // Which part is which button, written as SDL does: "a:b0,leftx:a0,dpup:h0.1".
    public sealed class PadLayout
    {
        public const int HomeKey = 0x223, BackKey = 0x224;

        // b3: a button. a2: an axis, +a2 one half of it, a2~ turned around. h0.4: a side of a hat. k547: a key.
        public struct Source
        {
            public char Kind;
            public int At, Part;
            public bool Turned;

            static readonly Regex Form = new Regex(@"^(?:(b)(\d{1,2})|([+-]?)(a)(\d{1,2})(~?)|(h)(\d)\.([1248])|(k)(\d{3}))$", RegexOptions.Compiled);

            public static bool TryRead(string text, out Source s)
            {
                s = new Source();
                var m = Form.Match(text);
                if (!m.Success) return false;
                Func<int, int> number = g => int.Parse(m.Groups[g].Value, CultureInfo.InvariantCulture);
                if (m.Groups[1].Success) { s.Kind = 'b'; s.At = number(2); }
                else if (m.Groups[4].Success) { s.Kind = 'a'; s.At = number(5); s.Part = m.Groups[3].Value == "+" ? 1 : m.Groups[3].Value == "-" ? -1 : 0; s.Turned = m.Groups[6].Length > 0; }
                else if (m.Groups[7].Success) { s.Kind = 'h'; s.At = number(8); s.Part = number(9); }
                else { s.Kind = 'k'; s.At = number(11); }
                return s.Kind != 'b' || s.At < 64;
            }

            public override string ToString()
            {
                return Kind == 'h' ? "h" + At + "." + Part : (Kind == 'a' && Part != 0 ? Part > 0 ? "+" : "-" : "") + Kind + At + (Turned ? "~" : "");
            }

            public bool Fits(PadParts p) { return Kind == 'b' ? At < p.Buttons.Length : Kind == 'a' ? At < p.Axes.Length : Kind == 'h' ? At < p.Hats : At == HomeKey || At == BackKey; }

            // 0 to 1, as a button or a trigger.
            public double Level(RawState s)
            {
                if (Kind == 'b') return s.Buttons >> At & 1;
                if (Kind == 'h') return s.Hats[At] >= 0 && (Sides[s.Hats[At]] & Part) != 0 ? 1 : 0;
                if (Kind == 'k') return (At == HomeKey ? s.Home : s.Back) ? 1 : 0;
                double v = Part == 0 ? s.Levels[At] : Math.Max(0, Part * s.Axes[At]);
                return Turned ? 1 - v : v;
            }

            // -1 to 1, as a stick.
            public double Side(RawState s) { return Kind == 'a' && Part == 0 ? Turned ? -s.Axes[At] : s.Axes[At] : Level(s) * 2 - 1; }
        }

        // Up 1, right 2, down 4, left 8, for each eighth of a turn.
        static readonly int[] Sides = { 1, 3, 2, 6, 4, 12, 8, 9 };
        static readonly Dictionary<string, Btn> Named = new Dictionary<string, Btn>
        {
            { "a", Btn.A }, { "b", Btn.B }, { "x", Btn.X }, { "y", Btn.Y }, { "leftshoulder", Btn.LB }, { "rightshoulder", Btn.RB }, { "back", Btn.View }, { "start", Btn.Menu }, { "guide", Btn.Guide },
            { "leftstick", Btn.L3 }, { "rightstick", Btn.R3 }, { "dpup", Btn.Up }, { "dpdown", Btn.Down }, { "dpleft", Btn.Left }, { "dpright", Btn.Right }, { "touchpad", Btn.Touchpad }
        };
        static readonly string[] Sticks = { "leftx", "lefty", "rightx", "righty" }, Triggers = { "lefttrigger", "righttrigger" };
        static readonly Dictionary<string, string> Rear = new Dictionary<string, string> { { "paddle1", "R4" }, { "paddle2", "L4" }, { "paddle3", "R5" }, { "paddle4", "L5" } };
        // A button that comes with another part, and that is not one more button.
        public const string Also = "also";
        const double PressedFrom = .5, MovesFrom = .02, RestsUnder = .1;

        struct Line { public string Target; public Source From; public Btn? Button; public int Stick, Half, Trigger; }

        readonly List<Line> lines = new List<Line>();
        // The two pedals of a car: most controllers made for phones send their triggers as those, besides a button.
        readonly int[] pedals = { -1, -1 };
        readonly bool[] pedalLives = new bool[2];
        readonly bool keyed;
        bool rested;

        public string Text { get { return string.Join(",", lines.Select(l => l.Target + ":" + l.From)); } }

        PadLayout(List<Line> lines, PadParts parts)
        {
            this.lines = lines;
            keyed = lines.Any(l => l.From.Kind == 'k');
            if (parts == null) return;
            var usages = new[] { PadParts.Brake, PadParts.Gas };
            for (int i = 0; i < 2; i++) { int at = parts.At(usages[i]); if (at >= 0 && !lines.Any(l => l.From.Kind == 'a' && l.From.At == at)) pedals[i] = at; }
        }

        static readonly string[] Needed = { "a", "b", "x", "y", "leftx", "lefty" };

        // Null when it can't be read, or when it is about another controller. "absent": how many of the lesser parts this one may lack.
        public static PadLayout Read(string text, PadParts parts, int absent = 0)
        {
            var lines = new List<Line>();
            foreach (var part in (text ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int colon = part.IndexOf(':');
                var line = new Line { Stick = -1, Trigger = -1 };
                if (colon <= 0 || !Source.TryRead(part.Substring(colon + 1), out line.From)) return null;
                line.Target = part.Substring(0, colon);
                if (parts != null && !line.From.Fits(parts)) { if (absent-- <= 0 || Needed.Contains(line.Target)) return null; continue; }
                Btn b;
                if (Named.TryGetValue(line.Target, out b)) line.Button = b;
                line.Trigger = Array.IndexOf(Triggers, line.Target);
                line.Half = line.Target[0] == '+' ? 1 : line.Target[0] == '-' ? -1 : 0;
                line.Stick = Array.IndexOf(Sticks, line.Target.TrimStart('+', '-'));
                lines.Add(line);
            }
            return lines.Count == 0 ? null : new PadLayout(lines, parts);
        }

        public bool Uses(int button) { return lines.Any(l => l.From.Kind == 'b' && l.From.At == button && !Spare(l.Target)); }
        // Paddles and the like: not on a usual controller, so they stay free for the rules.
        static bool Spare(string target) { return target.StartsWith("paddle") || target.StartsWith("misc"); }

        // Rear buttons that this layout names: L4 => the place of a button.
        public Dictionary<string, int> Paddles { get { return lines.Where(l => l.From.Kind == 'b' && Rear.ContainsKey(l.Target)).GroupBy(l => Rear[l.Target]).ToDictionary(g => g.Key, g => g.First().From.At); } }

        public Pad Play(RawState s)
        {
            var pad = new Pad();
            var stick = new double[4];
            var trigger = new double[2];
            foreach (var l in lines)
            {
                if (l.Button.HasValue) { if (l.From.Level(s) >= PressedFrom) pad.Set(l.Button.Value, true); }
                else if (l.Trigger >= 0) trigger[l.Trigger] = Math.Max(trigger[l.Trigger], l.From.Level(s));
                else if (l.Stick >= 0) stick[l.Stick] += l.Half == 0 ? l.From.Side(s) : l.Half * l.From.Level(s);
            }
            for (int i = 0; i < 2; i++)
            {
                if (pedals[i] < 0) continue;
                double level = s.Levels[pedals[i]];
                if (!rested && level > RestsUnder) { pedals[i] = -1; continue; } // not at rest from the start: not a trigger
                if (level > MovesFrom) pedalLives[i] = true;
                if (pedalLives[i]) trigger[i] = level;
            }
            rested = true;
            pad.LX = Across(stick[0]);
            pad.LY = Upwards(stick[1]);
            pad.RX = Across(stick[2]);
            pad.RY = Upwards(stick[3]);
            pad.LT = (byte)Math.Round(255 * Math.Min(1, trigger[0]));
            pad.RT = (byte)Math.Round(255 * Math.Min(1, trigger[1]));
            if (!keyed && s.Home) pad.Set(Btn.Guide, true);
            if (!keyed && s.Back) pad.Set(Btn.View, true);
            return pad;
        }

        static int Scaled(double v) { v = Math.Max(-1, Math.Min(1, v)); return (int)Math.Round(v < 0 ? v * 32768 : v * 32767); }
        static short Across(double v) { return (short)Scaled(v); }
        static short Upwards(double v) { return (short)Math.Min(32767, -Scaled(v)); }
    }

    // Where the layouts come from: the user, then a public list, then what most controllers do.
    static class PadLayouts
    {
        // Those that the user taught, by "vendor:product".
        public static volatile Dictionary<string, string> Taught = new Dictionary<string, string>();

        struct Known { public string Name, Layout; }
        static readonly Lazy<Dictionary<string, Known>> list = new Lazy<Dictionary<string, Known>>(Load);

        static Dictionary<string, Known> Load()
        {
            var all = new Dictionary<string, Known>();
            using (var r = new StreamReader(typeof(PadLayouts).Assembly.GetManifestResourceStream("controllers.txt")))
            {
                string line, layout = "";
                while ((line = r.ReadLine()) != null)
                {
                    if (line.Length == 0 || line[0] == '#') continue;
                    if (line[0] != ' ') layout = line;
                    else all[line.Substring(1, 4) + ":" + line.Substring(5, 4)] = new Known { Name = line.Substring(10), Layout = layout };
                }
            }
            return all;
        }

        internal static IEnumerable<KeyValuePair<string, string>> All { get { return list.Value.Select(k => new KeyValuePair<string, string>(k.Key, k.Value.Layout)); } }
        public static string NameOf(string id) { Known k; return list.Value.TryGetValue(id, out k) ? k.Name : null; }

        public static PadLayout For(string id, PadParts parts, RawState rest, out bool guessed)
        {
            string text;
            Known known;
            guessed = false;
            var found = Taught.TryGetValue(id, out text) ? PadLayout.Read(text, parts) : null;
            if (found == null && list.Value.TryGetValue(id, out known)) found = PadLayout.Read(known.Layout, parts, 2); // the same model without its middle button, for example
            if (found != null) return found;
            guessed = !Triangle.Contains(id);
            return PadLayout.Read(Guess(parts, rest, !guessed), parts);
        }

        const string Cross = "dpup:h0.1,dpright:h0.2,dpdown:h0.4,dpleft:h0.8";
        // As phones, Xbox ones and most of the others count them.
        const string AndroidOrder = "a:b0,b:b1,x:b3,y:b4,leftshoulder:b6,rightshoulder:b7,lefttrigger:b8,righttrigger:b9,back:b10,start:b11,guide:b12,leftstick:b13,rightstick:b14";
        const string XboxOrder = "a:b0,b:b1,x:b2,y:b3,leftshoulder:b4,rightshoulder:b5,back:b6,start:b7,leftstick:b8,rightstick:b9,guide:b10";
        const string UsualOrder = "x:b0,a:b1,b:b2,y:b3,leftshoulder:b4,rightshoulder:b5,lefttrigger:b6,righttrigger:b7,back:b8,start:b9,leftstick:b10,rightstick:b11,guide:b12";

        // The most common of the cheap ones counts its four buttons from the top. The list has it for other systems, with the same buttons.
        const string TriangleOrder = "y:b0,b:b1,a:b2,x:b3,leftshoulder:b4,rightshoulder:b5,lefttrigger:b6,righttrigger:b7,back:b8,start:b9,leftstick:b10,rightstick:b11,guide:b12";
        static readonly string[] Triangle = { "0079:0006" };

        // "rest" is what it says when nobody touches it, or null.
        internal static string Guess(PadParts p, RawState rest, bool triangle = false)
        {
            int z = p.At(PadParts.Z), rz = p.At(PadParts.Rz), rx = p.At(PadParts.Rx), ry = p.At(PadParts.Ry);
            bool pedals = p.At(PadParts.Gas) >= 0 && p.At(PadParts.Brake) >= 0, many = p.Buttons.Length >= 15, turns = rx >= 0 && ry >= 0;
            // Four axes besides the left stick: the two that wait at their lowest value are the triggers.
            bool low = rest != null && z >= 0 && rz >= 0 && rest.Levels[z] < .1 && rest.Levels[rz] < .1;
            bool xbox = turns && (rz < 0 || low);
            string buttons = many && (pedals || xbox) ? AndroidOrder : xbox ? XboxOrder : triangle ? TriangleOrder : UsualOrder, axes = "leftx:a" + p.At(PadParts.X) + ",lefty:a" + p.At(PadParts.Y);
            if (xbox)
            {
                axes += ",rightx:a" + rx + ",righty:a" + ry;
                if (z >= 0) axes += rz >= 0 ? ",lefttrigger:a" + z + ",righttrigger:a" + rz : ",lefttrigger:+a" + z + ",righttrigger:-a" + z;
            }
            else
            {
                if (z >= 0 && rz >= 0) axes += ",rightx:a" + z + ",righty:a" + rz;
                if (turns) axes += ",lefttrigger:a" + rx + ",righttrigger:a" + ry;
            }
            // Only what this controller has.
            var all = (buttons + "," + Cross + "," + axes).Split(',').Where(part => { PadLayout.Source s; return PadLayout.Source.TryRead(part.Substring(part.IndexOf(':') + 1), out s) && s.Fits(p); }).ToList();
            var analog = all.Where(part => part.Contains("trigger:a") || part.Contains("trigger:+") || part.Contains("trigger:-")).Select(part => part.Split(':')[0]).ToList();
            return string.Join(",", all.Select(part => analog.Contains(part.Split(':')[0]) && part.Contains(":b") ? PadLayout.Also + ":" + part.Split(':')[1] : part));
        }
    }

    // A controller that nothing else in this tool reads. It is only listened to: nothing is ever sent to it.
    sealed class GenericPad : IHidPad
    {
        public string Path { get; private set; }
        public int Slot { get; private set; }
        public int Vid { get; private set; }
        public int Pid { get; private set; }
        public bool Bluetooth { get; private set; }
        public bool Ended { get { return ended; } }
        // One that nobody knows is only believed once it says something: some keyboards and mice declare a controller that isn't there.
        public bool Connected { get { return ready && !ended; } }
        public int Battery { get { return -1; } }
        public bool Charging { get { return false; } }
        public int RestingMs { get { return unchecked(Environment.TickCount - activeAt); } }
        public byte[] Motion { get { return null; } }
        readonly Beat beat = new Beat();
        public Beat Beat { get { return beat; } }

        // Its slot, and the buttons held that are not on a usual controller.
        public event Action<int, ICollection<string>> Touched;
        public string Name { get; private set; }
        public bool Guessed { get; private set; }
        public PadParts Parts { get { return shape; } }
        public string Layout { get { lock (gate) return layout == null ? "" : layout.Text; } }
        public string Id { get { return Vid.ToString("X4") + ":" + Pid.ToString("X4"); } }
        public bool SendsKeys { get { return keyPaths.Length > 0; } }

        readonly object gate = new object();
        readonly string[] keyPaths;
        readonly List<Thread> threads = new List<Thread>();
        readonly List<SafeFileHandle> handles = new List<SafeFileHandle>();
        volatile bool stop, ended, ready;
        volatile int activeAt = Environment.TickCount;
        volatile HidShape shape;
        PadLayout layout;
        RawState state;
        Pad pad;
        ulong spare, spareHeld;

        // "keys" are the ways in of the same controller for the keys that it sends.
        public GenericPad(string path, int vid, int pid, int slot, IEnumerable<string> keys)
        {
            Path = path; Vid = vid; Pid = pid; Slot = slot;
            Bluetooth = path.IndexOf("{00001124-", StringComparison.OrdinalIgnoreCase) >= 0 || path.IndexOf("{00001812-", StringComparison.OrdinalIgnoreCase) >= 0;
            Name = "";
            keyPaths = keys.ToArray();
            threads.Add(Work.Make("controller read", ReadLoop, ThreadPriority.AboveNormal));
            threads[0].Start();
        }

        public bool TryRead(out Pad now)
        {
            bool ok = Connected;
            lock (gate) now = ok ? pad : new Pad();
            return ok;
        }

        public RawState Raw { get { lock (gate) return state == null ? null : state.Clone(); } }

        // L4 => the signal of its button.
        public Dictionary<string, string> Paddles
        {
            get { lock (gate) return layout == null ? new Dictionary<string, string>() : layout.Paddles.ToDictionary(p => p.Key, p => SignalOf(p.Value)); }
        }

        string SignalOf(int button) { return "HID:" + shape.Buttons[button]; }

        public void Shake(byte large, byte small) { }

        // After the user taught it, or changed their mind.
        public void Learn()
        {
            if (shape == null) return;
            lock (gate) Settle();
            Changed();
        }

        void Settle()
        {
            bool guessed;
            layout = PadLayouts.For(Id, shape, state, out guessed);
            Guessed = guessed;
            spare = 0;
            for (int i = 0; i < shape.Buttons.Length; i++) if (!layout.Uses(i)) spare |= 1UL << i;
        }

        void Changed()
        {
            List<string> held = null;
            lock (gate)
            {
                var now = layout.Play(state);
                if (SonyPad.Moved(now, pad)) activeAt = Environment.TickCount;
                pad = now;
                var free = state.Buttons & spare;
                if (free != spareHeld) { spareHeld = free; held = Enumerable.Range(0, shape.Buttons.Length).Where(i => (free >> i & 1) != 0).Select(SignalOf).ToList(); }
            }
            var touched = Touched;
            if (held != null && touched != null) touched(Slot, held);
        }

        SafeFileHandle Enter(string path)
        {
            var h = Hid.Open(path, Hid.Read);
            lock (handles) handles.Add(h);
            return h;
        }

        void ReadLoop()
        {
            var data = IntPtr.Zero;
            try
            {
                using (var h = Enter(Path))
                {
                    if (h.IsInvalid || !Hid.HidD_GetPreparsedData(h, out data)) return;
                    var found = new HidShape(data);
                    if (!found.Plays) return;
                    Name = NameOf(h);
                    lock (gate)
                    {
                        shape = found;
                        state = new RawState(found);
                        Settle();
                    }
                    if (!Guessed) ready = true;
                    foreach (var k in keyPaths) { var path = k; var t = Work.Make("controller keys", () => ListenKeys(path)); lock (threads) threads.Add(t); t.Start(); }
                    Listen(h, found);
                }
            }
            finally
            {
                ended = true;
                Cancel(); // the keys are read by their own threads
                if (data != IntPtr.Zero) lock (gate) Hid.HidD_FreePreparsedData(data);
                var touched = Touched;
                if (touched != null) touched(Slot, new string[0]);
            }
        }

        void Listen(SafeFileHandle h, HidShape found)
        {
            var report = new byte[found.Length];
            int read;
            while (!stop && Hid.ReadFile(h, report, report.Length, out read, IntPtr.Zero))
            {
                lock (gate)
                {
                    if (!found.Read(report, state)) continue;
                    if (!ready) Settle(); // now it is known where its axes rest
                }
                Changed();
                beat.Note();
                ready = true;
            }
        }

        void ListenKeys(string path)
        {
            using (var h = Enter(path))
            {
                IntPtr data;
                if (h.IsInvalid || !Hid.HidD_GetPreparsedData(h, out data)) return;
                try
                {
                    var caps = new ushort[32];
                    if (Hid.HidP_GetCaps(data, caps) != Hid.Ok || caps[2] == 0) return;
                    var report = new byte[caps[2]];
                    var room = new ushort[64];
                    int read;
                    while (!stop && !ended && Hid.ReadFile(h, report, report.Length, out read, IntPtr.Zero))
                    {
                        bool home, back;
                        if (!HidShape.ReadKeys(data, report, room, out home, out back)) continue;
                        lock (gate) { if (state.Home == home && state.Back == back) continue; state.Home = home; state.Back = back; }
                        HomeKeys.Note(home || back);
                        Changed();
                    }
                }
                finally
                {
                    Hid.HidD_FreePreparsedData(data);
                    HomeKeys.Note(false);
                }
            }
        }

        string NameOf(SafeFileHandle h)
        {
            var known = PadLayouts.NameOf(Id);
            if (known != null) return known;
            var text = new char[128];
            var own = Hid.HidD_GetProductString(h, text, text.Length * 2) ? Regex.Replace(new string(text).Split('\0')[0], @"[\s\p{C}]+", " ").Trim() : "";
            return own.Length > 1 && own.Length < 60 ? own : "";
        }

        public bool TurnOff()
        {
            if (!Bluetooth) return false;
            SafeFileHandle h;
            lock (handles) h = handles.FirstOrDefault();
            var address = DeviceTree.Radio(DeviceTree.Unit(Hid.DeviceOf(Path)));
            return address != 0 ? BluetoothRadio.Disconnect(address) : h != null && !h.IsClosed && BluetoothRadio.TurnOff(h);
        }

        void Cancel()
        {
            lock (handles)
                foreach (var h in handles)
                {
                    try { if (!h.IsInvalid && !h.IsClosed) Hid.CancelIoEx(h, IntPtr.Zero); }
                    catch (ObjectDisposedException) { }
                }
        }

        public void Dispose()
        {
            stop = true;
            for (int i = 0; i < 20; i++)
            {
                Thread[] left;
                lock (threads) left = threads.Where(t => t.IsAlive).ToArray();
                if (left.Length == 0) return;
                Cancel();
                left[0].Join(25);
            }
        }
    }
}
