using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace MoreBetter
{
    // One bit of one message of a controller, for the buttons that Windows has no name for.
    // BIT:MI_02:4:9:0 is bit 0 of byte 9 of message 4, on the side MI_02. One more :0 when the bit goes down with the button.
    public sealed class BitSignal
    {
        public const string Prefix = "BIT:";
        public string Side;
        public int Report, At, Bit;
        public bool Low;

        public override string ToString() { return Prefix + Side + ":" + Report + ":" + At + ":" + Bit + (Low ? ":0" : ""); }

        public static BitSignal Read(string text)
        {
            var parts = (text ?? "").Split(':');
            int report, at, bit;
            if (parts.Length < 5 || parts.Length > 6 || parts[0] + ":" != Prefix || !int.TryParse(parts[2], out report) || !int.TryParse(parts[3], out at) || !int.TryParse(parts[4], out bit) || at < 1 || bit < 0 || bit > 7) return null;
            return new BitSignal { Side = parts[1], Report = report, At = at, Bit = bit, Low = parts.Length == 6 };
        }

        public bool IsDown(byte[] report) { return At < report.Length && ((report[At] >> Bit & 1) != 0) != Low; }
    }

    public interface IEars : IDisposable
    {
        // Raised by the reading threads: the side, then the message, always the same array for one side.
        event Action<string, byte[]> Heard;
        void Start();
    }

    // Reads what a controller says, on all its sides or on some of them.
    public sealed class Ears : IEars
    {
        sealed class Side { public string Name, Path; public SafeFileHandle Handle; public Thread Thread; public byte[] Off; }

        // Some controllers only talk about their extra buttons when asked, as their own app does. Forgotten once unplugged.
        static readonly byte[] TellOn = { 7, 4, 0x0A, 2, 1 }, TellOff = { 7, 4, 0x0A, 2, 0 };
        const string TellSide = "MI_01&COL04";
        static bool MustBeAsked(PadInfo pad) { return pad.IsGameSir && pad.Pid == Models.TarantulaPro; }

        static readonly Regex Place = new Regex(@"(MI_\d+)?&?(COL\d+)?(?=\\)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        readonly List<Side> sides;
        volatile bool stop;
        public event Action<string, byte[]> Heard;

        public Ears(PadInfo pad, string unit, ICollection<string> only)
        {
            sides = Find(pad, unit).Where(s => only == null || only.Contains(s.Key)).Select(s => new Side { Name = s.Key, Path = s.Value }).ToList();
            foreach (var s in sides) if (s.Name == TellSide && MustBeAsked(pad)) s.Off = TellOff;
        }

        internal static string NameOf(string device)
        {
            if (device.IndexOf("&IG_", StringComparison.OrdinalIgnoreCase) >= 0) return "IG";
            var m = Place.Matches(device).Cast<Match>().FirstOrDefault(x => x.Length > 0);
            return m == null ? "HID" : m.Value.Trim('&').ToUpperInvariant();
        }

        static List<KeyValuePair<string, string>> Find(PadInfo pad, string unit)
        {
            var found = new List<KeyValuePair<string, string>>();
            foreach (var path in Hid.Paths())
            {
                int vid, pid;
                var device = Hid.DeviceOf(path);
                if (!DeviceTree.TryId(device, out vid, out pid)) continue;
                bool shared = vid == Models.Microsoft && pid == Models.AnyXboxOne;
                if (!shared && vid != pad.Vid) continue;
                var above = DeviceTree.Unit(device);
                if (unit != null ? !string.Equals(unit, above, StringComparison.OrdinalIgnoreCase) : shared && !(DeviceTree.TryId(above, out vid, out pid) && vid == pad.Vid && pid == pad.Pid) || !shared && pid != pad.Pid) continue;
                if (DeviceTree.IsVirtual(device)) continue;
                found.Add(new KeyValuePair<string, string>(NameOf(device), path));
            }
            return found;
        }

        public void Start()
        {
            foreach (var side in sides)
            {
                var s = side;
                s.Thread = Work.Make("ears " + s.Name, () => Listen(s));
                s.Thread.Start();
            }
        }

        static void Say(SafeFileHandle h, byte[] what, int length)
        {
            var all = new byte[Math.Max(length, what.Length)];
            what.CopyTo(all, 0);
            int written;
            Hid.WriteFile(h, all, all.Length, out written, IntPtr.Zero);
        }

        // Windows keeps keyboards and mice for itself: those can't be opened, and come as keys anyway.
        void Listen(Side s)
        {
            using (var h = Hid.Open(s.Path, s.Off != null ? Hid.Read | Hid.Write : Hid.Read))
            {
                IntPtr data;
                if (h.IsInvalid || !Hid.HidD_GetPreparsedData(h, out data)) return;
                var caps = new ushort[32]; // usage, page, input, output and feature lengths
                Hid.HidP_GetCaps(data, caps);
                Hid.HidD_FreePreparsedData(data);
                if (caps[2] == 0) return;
                s.Handle = h;
                if (s.Off != null) Say(h, TellOn, caps[3]);
                var report = new byte[caps[2]];
                int read;
                while (!stop && Hid.ReadFile(h, report, report.Length, out read, IntPtr.Zero)) { var heard = Heard; if (heard != null && !stop) heard(s.Name, report); }
                if (s.Off != null) Say(h, s.Off, caps[3]);
                s.Handle = null;
            }
        }

        public void Dispose()
        {
            stop = true;
            foreach (var s in sides.Where(x => x.Thread != null))
                for (int i = 0; i < 20 && s.Thread.IsAlive; i++)
                {
                    try { var h = s.Handle; if (h != null && !h.IsClosed) Hid.CancelIoEx(h, IntPtr.Zero); }
                    catch (ObjectDisposedException) { }
                    s.Thread.Join(25);
                }
        }
    }

    // Finds which bit belongs to a button that nobody knows: the one that moves with it, twice, and with nothing else.
    public sealed class PaddleFinder
    {
        public enum Step { Quiet, Press, Repeat, Compare, Found, Copy, Nothing }
        public const int QuietMs = 1200, PatienceMs = 15000;
        const int CalmMs = 250, ShortestMs = 25, LongestMs = 3000, Presses = 2, MostRuns = 14, TogetherMs = 120, SameButtonMs = 300, EchoMs = 150;

        struct Run { public byte Value; public double Ms, End; }

        sealed class Cell
        {
            public byte Value, Noise;
            public double Since;
            public readonly List<Run> Runs = new List<Run>();
        }

        sealed class Talk { public string Side; public int Report; public Cell[] Cells; }

        sealed class Mover { public string Signal; public Cell Cell; public int Bit; public double[] Ends; public bool Doubtful; }

        readonly object gate = new object();
        readonly Dictionary<string, Talk> talks = new Dictionary<string, Talk>();
        readonly Dictionary<Btn, double> held = new Dictionary<Btn, double>();
        readonly Dictionary<Btn, List<double>> presses = new Dictionary<Btn, List<double>>();
        readonly List<BitSignal> taken;
        List<string> candidates = new List<string>();
        double started, releasedAt, echoUntil;
        Step step = Step.Quiet;

        public Step Now { get { return step; } }
        public string Signal { get; private set; }
        // The ordinary button that the controller sends for this one.
        public Btn Copied { get; private set; }

        public PaddleFinder(double now, IEnumerable<string> taken) { started = now; this.taken = taken.Select(BitSignal.Read).Where(b => b != null).ToList(); }

        // These bits are noise, or belong to a known button.
        static void Ignore(Cell c, int bits)
        {
            c.Noise |= (byte)bits;
            c.Value = (byte)(c.Value & ~c.Noise);
        }

        public void Hear(double now, string side, byte[] report)
        {
            lock (gate)
            {
                Talk t;
                var key = side + ":" + report[0] + ":" + report.Length;
                if (!talks.TryGetValue(key, out t))
                {
                    talks[key] = t = new Talk { Side = side, Report = report[0], Cells = report.Select(b => new Cell { Value = b, Since = now }).ToArray() };
                    foreach (var b in taken) if (b.Side == side && b.Report == report[0] && b.At < report.Length) Ignore(t.Cells[b.At], 1 << b.Bit);
                    return;
                }
                for (int i = 1; i < report.Length; i++)
                {
                    var c = t.Cells[i];
                    var v = (byte)(report[i] & ~c.Noise);
                    if (c.Value == v) continue;
                    int moved = v ^ c.Value;
                    if (step != Step.Quiet && now >= echoUntil)
                    {
                        c.Runs.Add(new Run { Value = c.Value, Ms = now - c.Since, End = now });
                        if (c.Runs.Count > MostRuns + 1) c.Runs.RemoveAt(0);
                    }
                    c.Value = v;
                    if (step == Step.Quiet ? now >= started : now < echoUntil) Ignore(c, moved);
                    c.Since = now;
                }
            }
        }

        // What XInput says, to notice the buttons that copy another one.
        public void See(double now, Pad pad)
        {
            lock (gate)
            {
                var down = pad.Held().Where(b => !Pad.IsDirection(b) && !Pad.IsExtra(b)).ToList();
                foreach (var b in held.Keys.Where(k => !down.Contains(k)).ToList())
                {
                    if (step != Step.Quiet)
                    {
                        if (!presses.ContainsKey(b)) presses[b] = new List<double>();
                        presses[b].Add(now);
                    }
                    held.Remove(b);
                    releasedAt = now;
                }
                foreach (var b in down) if (!held.ContainsKey(b)) held[b] = now;
            }
        }

        static bool OneBit(int v) { return v != 0 && (v & (v - 1)) == 0; }

        List<Mover> Moved(double now)
        {
            var found = new List<Mover>();
            foreach (var talk in talks.Values)
                for (int i = 1; i < talk.Cells.Length; i++)
                {
                    var c = talk.Cells[i];
                    if (now - c.Since < CalmMs) continue;
                    var all = c.Runs.Where(r => r.Value != c.Value).ToList();
                    var other = all.Skip(all.Count - Presses).ToList();
                    if (other.Count < Presses || other.Any(r => r.Value != other[0].Value || r.Ms < ShortestMs || r.Ms > LongestMs) || !OneBit(other[0].Value ^ c.Value)) continue;
                    int bit = 0;
                    while ((other[0].Value ^ c.Value) >> bit != 1) bit++;
                    // A stick that trembles moves the lowest bits of a byte that isn't empty.
                    found.Add(new Mover { Signal = new BitSignal { Side = talk.Side, Report = talk.Report, At = i, Bit = bit, Low = (other[0].Value >> bit & 1) == 0 }.ToString(), Cell = c, Bit = 1 << bit, Ends = other.Select(r => r.End).ToArray(), Doubtful = c.Runs.Count > MostRuns || bit < 3 && c.Value != 0 && c.Value != 255 });
                }
            // The gamepad side is the one that Windows and its drivers change the most.
            return found.OrderBy(f => f.Doubtful).ThenBy(f => f.Signal.StartsWith(BitSignal.Prefix + "IG")).ThenBy(f => f.Signal, StringComparer.Ordinal).ToList();
        }

        static bool Together(double[] a, IEnumerable<double> b)
        {
            return a.Zip(b.Reverse().Take(Presses).Reverse(), (x, y) => Math.Abs(x - y)).All(d => d <= TogetherMs);
        }

        void Forget(double now)
        {
            foreach (var c in talks.Values.SelectMany(t => t.Cells)) { c.Runs.Clear(); c.Since = now; }
            presses.Clear();
            started = releasedAt = now;
        }

        // The next button, with what was learned about the noise. All that moved with the last one belongs to it.
        public void Again(double now)
        {
            lock (gate)
            {
                candidates.Clear();
                if (step == Step.Quiet) { talks.Clear(); started = now + SameButtonMs; return; }
                foreach (var m in Moved(now)) Ignore(m.Cell, m.Bit);
                foreach (var c in talks.Values.SelectMany(t => t.Cells))
                    if (c.Runs.Count > 0 && now - c.Since < SameButtonMs) Ignore(c, c.Runs[c.Runs.Count - 1].Value ^ c.Value);
                Forget(now);
                // Known by its key, it is still held: its own bits may come a little later.
                echoUntil = step == Step.Found ? 0 : now + EchoMs;
                step = Step.Press;
            }
        }

        public Step Tick(double now)
        {
            lock (gate)
            {
                if (step == Step.Quiet) { if (now - started >= QuietMs) { Forget(now); step = Step.Press; } return step; }
                if (step != Step.Press && step != Step.Repeat && step != Step.Compare) return step;
                bool calm = held.Count == 0 && now - releasedAt >= CalmMs + 100;
                var copies = presses.Where(p => p.Value.Count >= Presses).Select(p => p.Key).ToList();
                var moved = Moved(now);
                if (step == Step.Compare)
                {
                    if (calm && copies.Contains(Copied))
                    {
                        var own = candidates.Except(moved.Select(m => m.Signal)).ToList();
                        return own.Count > 0 ? Find(own[0]) : step = Step.Copy;
                    }
                    if (now - started > PatienceMs) step = Step.Copy;
                    return step;
                }
                if (calm && copies.Count > 0)
                {
                    Copied = copies.Min();
                    candidates = moved.Where(m => Together(m.Ends, presses[Copied])).Select(m => m.Signal).ToList();
                    if (candidates.Count == 0) return step = Step.Copy;
                    Forget(now);
                    return step = Step.Compare;
                }
                if (held.Count == 0 && copies.Count == 0 && moved.Count > 0)
                {
                    var both = moved.Where(m => candidates.Contains(m.Signal)).ToList();
                    if (both.Count > 0) return Find(both[0].Signal);
                    if (!moved[0].Doubtful && moved.All(m => Together(m.Ends, moved[0].Ends))) return Find(moved[0].Signal);
                    if (presses.Count > 0) return step; // an ordinary button may be on its way to a second press
                    candidates = moved.Select(m => m.Signal).ToList();
                    Forget(now);
                    return step = Step.Repeat;
                }
                if (now - started > PatienceMs) step = Step.Nothing;
                return step;
            }
        }

        Step Find(string signal) { Signal = signal; return step = Step.Found; }
    }
}
