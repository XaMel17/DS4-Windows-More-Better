using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace G7ProTurbo
{
    public enum Btn
    {
        A, B, X, Y, LB, RB, LT, RT, L3, R3, Up, Down, Left, Right, View, Menu, Guide, Touchpad,
        LUp, LDown, LLeft, LRight, RUp, RDown, RLeft, RRight
    }
    public enum RuleMode { Turbo, Macro, Remap, Block }
    public enum TriggerMode { Hold, Toggle, Once }
    public enum Gesture { Press, Long, Double }

    // Same layout as XINPUT_GAMEPAD and XUSB_REPORT. Touchpad only exists on the virtual PS4 controller: it uses the free bit.
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct Pad
    {
        public ushort Buttons;
        public byte LT, RT;
        public short LX, LY, RX, RY;

        const byte TriggerThreshold = 64;
        const short StickThreshold = 19660;
        public const int ButtonCount = (int)Btn.Touchpad + 1;

        static readonly ushort[] Masks =
        {
            0x1000, 0x2000, 0x4000, 0x8000, 0x0100, 0x0200, 0, 0, 0x0040, 0x0080,
            0x0001, 0x0002, 0x0004, 0x0008, 0x0020, 0x0010, 0x0400, 0x0800
        };

        public static bool IsDirection(Btn b) { return b > Btn.Touchpad; }

        public bool IsDown(Btn b)
        {
            switch (b)
            {
                case Btn.LT: return LT >= TriggerThreshold;
                case Btn.RT: return RT >= TriggerThreshold;
                case Btn.LUp: return LY >= StickThreshold;
                case Btn.LDown: return LY <= -StickThreshold;
                case Btn.LLeft: return LX <= -StickThreshold;
                case Btn.LRight: return LX >= StickThreshold;
                case Btn.RUp: return RY >= StickThreshold;
                case Btn.RDown: return RY <= -StickThreshold;
                case Btn.RLeft: return RX <= -StickThreshold;
                case Btn.RRight: return RX >= StickThreshold;
                default: return (Buttons & Masks[(int)b]) != 0;
            }
        }

        public void Set(Btn b, bool down)
        {
            switch (b)
            {
                case Btn.LT: LT = down ? (byte)255 : (byte)0; break;
                case Btn.RT: RT = down ? (byte)255 : (byte)0; break;
                case Btn.LUp: Push(ref LY, 1, down); break;
                case Btn.LDown: Push(ref LY, -1, down); break;
                case Btn.LLeft: Push(ref LX, -1, down); break;
                case Btn.LRight: Push(ref LX, 1, down); break;
                case Btn.RUp: Push(ref RY, 1, down); break;
                case Btn.RDown: Push(ref RY, -1, down); break;
                case Btn.RLeft: Push(ref RX, -1, down); break;
                case Btn.RRight: Push(ref RX, 1, down); break;
                default: Buttons = down ? (ushort)(Buttons | Masks[(int)b]) : (ushort)(Buttons & ~Masks[(int)b]); break;
            }
        }

        static void Push(ref short axis, int way, bool down)
        {
            if (down) axis = (short)(way * short.MaxValue);
            else if (Math.Sign(axis) == way) axis = 0;
        }

        public List<Btn> Held()
        {
            var list = new List<Btn>();
            if (Buttons == 0 && LT < TriggerThreshold && RT < TriggerThreshold) return list;
            for (int i = 0; i < ButtonCount; i++) if (IsDown((Btn)i)) list.Add((Btn)i);
            return list;
        }

        public List<Btn> HeldWithSticks()
        {
            var list = Held();
            if (Math.Max(Math.Abs((int)LX), Math.Abs((int)LY)) >= StickThreshold) list.Add(Math.Abs((int)LX) > Math.Abs((int)LY) ? (LX > 0 ? Btn.LRight : Btn.LLeft) : LY > 0 ? Btn.LUp : Btn.LDown);
            if (Math.Max(Math.Abs((int)RX), Math.Abs((int)RY)) >= StickThreshold) list.Add(Math.Abs((int)RX) > Math.Abs((int)RY) ? (RX > 0 ? Btn.RRight : Btn.RLeft) : RY > 0 ? Btn.RUp : Btn.RDown);
            return list;
        }

        public Pad Plus(Pad o)
        {
            var p = this;
            p.Buttons |= o.Buttons;
            p.LT = Math.Max(LT, o.LT); p.RT = Math.Max(RT, o.RT);
            if (o.LX != 0 || o.LY != 0) { p.LX = o.LX; p.LY = o.LY; }
            if (o.RX != 0 || o.RY != 0) { p.RX = o.RX; p.RY = o.RY; }
            return p;
        }

        public bool SameAs(Pad o)
        {
            return Buttons == o.Buttons && LT == o.LT && RT == o.RT && LX == o.LX && LY == o.LY && RX == o.RX && RY == o.RY;
        }
    }

    public class Step
    {
        public List<Btn> Buttons = new List<Btn>();
        public int Ms;
    }

    public static class MacroText
    {
        public const int MaxSteps = 200, MaxStepMs = 60000;

        public static List<Step> Parse(string text)
        {
            var steps = new List<Step>();
            foreach (var raw in (text ?? "").Split(new[] { ',', ';', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var part = raw.Trim();
                if (part.Length == 0) continue;
                int colon = part.LastIndexOf(':');
                int ms;
                if (colon < 1 || !int.TryParse(part.Substring(colon + 1).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out ms) || ms < 1 || ms > MaxStepMs)
                    throw new FormatException(L.T("Invalid step: “{0}”. Expected BUTTON:length in ms, for example A:50", part));
                var name = part.Substring(0, colon).Trim();
                var step = new Step { Ms = ms };
                if (name != "-") step.Buttons = ParseButtons(name);
                steps.Add(step);
            }
            if (steps.Count > MaxSteps) throw new FormatException(L.T("A macro can have {0} steps at most.", MaxSteps));
            return steps;
        }

        public static List<Btn> ParseButtons(string text)
        {
            var list = new List<Btn>();
            foreach (var n in text.Split('+'))
            {
                Btn b;
                var name = n.Trim();
                if (name.Length == 0 || char.IsDigit(name[0]) || !Enum.TryParse(name, true, out b) || !Enum.IsDefined(typeof(Btn), b))
                    throw new FormatException(L.T("Unknown button: “{0}”. Possible buttons: {1}", name, string.Join(", ", Enum.GetNames(typeof(Btn)))));
                if (!list.Contains(b)) list.Add(b);
            }
            return list;
        }

        // Shorter states only appear while fingers land on several buttons.
        public const int MinRecordedMs = 15;

        public static List<Step> Clean(IEnumerable<Step> steps)
        {
            var result = new List<Step>();
            int carry = 0;
            foreach (var s in steps)
            {
                if (s.Ms < MinRecordedMs) { carry += s.Ms; continue; }
                var last = result.LastOrDefault();
                if (last != null && last.Buttons.SequenceEqual(s.Buttons)) last.Ms = Math.Min(MaxStepMs, last.Ms + s.Ms + carry);
                else result.Add(new Step { Buttons = s.Buttons.ToList(), Ms = Math.Min(MaxStepMs, s.Ms + carry) });
                carry = 0;
            }
            if (carry > 0 && result.Count > 0) result[result.Count - 1].Ms = Math.Min(MaxStepMs, result[result.Count - 1].Ms + carry);
            return result;
        }

        public static string Format(IEnumerable<Step> steps)
        {
            return string.Join(", ", steps.Select(s => (s.Buttons.Count == 0 ? "-" : string.Join("+", s.Buttons)) + ":" + s.Ms));
        }
    }

    public class Rule
    {
        public bool Enabled = true;
        // "PAD:A", "KEY:124", "MEDIA:183", "MOUSE:4" or "HID:12", joined by "+" when held together.
        public string Source = "PAD:A";
        public Gesture Gesture = Gesture.Press;
        public RuleMode Mode = RuleMode.Turbo;
        public TriggerMode Trigger = TriggerMode.Hold;
        public string Target = "A";
        public double RateHz = 12;
        public int Duty = 50;
        public string Macro = "";

        public const double MinRate = 1, MaxRate = 30;
        public const int MinDuty = 20, MaxDuty = 80, MaxParts = 3;

        public Rule Clone() { return (Rule)MemberwiseClone(); }

        public static string[] Parts(string source) { return (source ?? "").Split(new[] { '+' }, StringSplitOptions.RemoveEmptyEntries); }

        public static string Key(string source) { return string.Join("+", Parts(source).OrderBy(p => p, StringComparer.Ordinal)); }

        public static bool TryButton(string part, out Btn b)
        {
            b = Btn.A;
            return part.StartsWith("PAD:") && part.Length > 4 && !char.IsDigit(part[4]) && Enum.TryParse(part.Substring(4), out b) && Enum.IsDefined(typeof(Btn), b);
        }

        public string Validate()
        {
            try
            {
                Btn b;
                var parts = Parts(Source);
                if (parts.Length == 0) return L.T("Choose a trigger button.");
                if (parts.Length > MaxParts) return L.T("A combination can have {0} buttons at most.", MaxParts);
                if (parts.Distinct().Count() != parts.Length) return L.T("The same button is used twice.");
                foreach (var p in parts) if (p.StartsWith("PAD:") && !TryButton(p, out b)) return L.T("Unknown trigger button: {0}", p);
                if (Mode == RuleMode.Block)
                    return parts.Any(p => TryButton(p, out b) && !Pad.IsDirection(b)) ? null : L.T("Only a front button can be disabled.");
                if (Mode == RuleMode.Macro)
                {
                    if (MacroText.Parse(Macro).Count == 0) return L.T("The macro is empty.");
                }
                else
                {
                    MacroText.ParseButtons(Target);
                    if (Trigger == TriggerMode.Once) return L.T("“Once per press” only works with macros.");
                }
                if (Mode == RuleMode.Turbo && !(RateHz >= MinRate && RateHz <= MaxRate)) return L.T("Turbo speed must be between {0} and {1} per second.", MinRate, MaxRate);
                if (Mode == RuleMode.Turbo && (Duty < MinDuty || Duty > MaxDuty)) return L.T("Turbo press length must be between {0} and {1}%.", MinDuty, MaxDuty);
                return null;
            }
            catch (FormatException e) { return e.Message; }
        }
    }

    public class Engine
    {
        public const int LongMs = 350, DoubleMs = 280, TapMs = 60;

        class Input
        {
            public string[] Parts, Signals;
            public Btn[] Buttons;
            public bool HasPress, HasLong, HasDouble;
            public bool All, Blocked, Raw; // Blocked: a longer combination took over until this one is released
            public bool Press, Long, Double;
            double pressedAt, tapAt = -1, pulseEnd = -1;

            // Waits only when a rule needs to tell a short press from a long or double one.
            public void Update(double now)
            {
                bool raw = All && !Blocked, pressed = raw && !Raw, released = !raw && Raw;
                Raw = raw;
                if (!HasLong && !HasDouble) { Press = raw; return; }
                if (pressed)
                {
                    pressedAt = now;
                    Double = HasDouble && tapAt >= 0;
                    tapAt = -1;
                }
                double held = now - pressedAt;
                if (released)
                {
                    bool tap = !Double && !Long && held < (HasLong ? LongMs : DoubleMs) && !Blocked;
                    if (tap && HasDouble) tapAt = now; else if (tap) pulseEnd = now + TapMs;
                    Double = Long = false;
                }
                if (raw && HasLong && !Double && held >= LongMs) Long = true;
                if (tapAt >= 0 && now - tapAt >= DoubleMs) { tapAt = -1; pulseEnd = now + TapMs; }
                Press = now < pulseEnd || raw && !HasLong && !Double && held >= DoubleMs;
            }

            public void Continue(Input o)
            {
                All = o.All; Blocked = o.Blocked; Raw = o.Raw; Press = o.Press; Long = o.Long; Double = o.Double;
                pressedAt = o.pressedAt; tapAt = o.tapAt; pulseEnd = o.pulseEnd;
            }
        }

        class Running
        {
            public Rule Rule;
            public Input Input;
            public List<Btn> Targets;
            public List<Step> Steps;
            public int TotalMs;
            public bool WasDown, Active;
            public double Start;
        }

        readonly List<Running> rules = new List<Running>();
        readonly Dictionary<string, Input> inputs = new Dictionary<string, Input>();
        readonly bool[] swallowed = new bool[Pad.ButtonCount];

        // Rules that were already in the previous engine keep playing.
        public Engine(IEnumerable<Rule> source, Engine previous = null)
        {
            foreach (var r in source.Where(x => x.Enabled))
            {
                var error = r.Validate();
                if (error != null) throw new FormatException(error);
                var run = new Running { Rule = r };
                var key = Rule.Key(r.Source);
                if (!inputs.TryGetValue(key, out run.Input)) inputs[key] = run.Input = Read(r.Source);
                if (r.Gesture == Gesture.Long) run.Input.HasLong = true;
                else if (r.Gesture == Gesture.Double) run.Input.HasDouble = true;
                else run.Input.HasPress = true;
                if (r.Mode == RuleMode.Macro)
                {
                    run.Steps = MacroText.Parse(r.Macro);
                    run.TotalMs = run.Steps.Sum(s => s.Ms);
                }
                else if (r.Mode != RuleMode.Block) run.Targets = MacroText.ParseButtons(r.Target);
                rules.Add(run);
            }
            if (previous == null) return;
            previous.swallowed.CopyTo(swallowed, 0);
            foreach (var i in inputs) { Input old; if (previous.inputs.TryGetValue(i.Key, out old)) i.Value.Continue(old); }
            foreach (var r in rules)
            {
                var old = previous.rules.Find(x => ReferenceEquals(x.Rule, r.Rule));
                if (old != null) { r.Active = old.Active; r.Start = old.Start; r.WasDown = old.WasDown; }
            }
        }

        static Input Read(string source)
        {
            Btn b;
            var parts = Rule.Parts(source);
            return new Input
            {
                Parts = parts,
                Signals = parts.Where(p => !Rule.TryButton(p, out b)).ToArray(),
                Buttons = parts.Where(p => Rule.TryButton(p, out b)).Select(p => { Btn x; Rule.TryButton(p, out x); return x; }).ToArray()
            };
        }

        public bool IsActive(Rule rule)
        {
            foreach (var r in rules) if (ReferenceEquals(r.Rule, rule)) return r.Active;
            return false;
        }

        // addOnly: only what the rules press, for a game that reads the real controller by itself.
        public Pad Tick(double nowMs, Pad input, ICollection<string> extras, bool addOnly = false)
        {
            var output = addOnly ? new Pad() : input;
            foreach (var i in inputs.Values)
            {
                i.All = true;
                foreach (var b in i.Buttons) if (!input.IsDown(b)) i.All = false;
                foreach (var s in i.Signals) if (!extras.Contains(s)) i.All = false;
                if (!i.All) i.Blocked = false;
            }
            foreach (var big in inputs.Values)
            {
                if (big.Parts.Length < 2 || !big.All) continue;
                foreach (var b in big.Buttons) if (!Pad.IsDirection(b)) swallowed[(int)b] = true;
                foreach (var small in inputs.Values)
                    if (small.Parts.Length < big.Parts.Length && small.All && small.Parts.All(big.Parts.Contains)) small.Blocked = true;
            }
            for (int b = 0; b < swallowed.Length; b++)
            {
                if (!swallowed[b]) continue;
                if (input.IsDown((Btn)b)) output.Set((Btn)b, false); else swallowed[b] = false;
            }
            foreach (var i in inputs.Values)
            {
                i.Update(nowMs);
                if (addOnly || i.Parts.Length > 1 || i.Buttons.Length == 0 || Pad.IsDirection(i.Buttons[0])) continue; // a stick used as a trigger still moves
                output.Set(i.Buttons[0], !i.HasPress && i.Press); // a short press stays itself
            }

            foreach (var r in rules)
            {
                bool down = r.Rule.Gesture == Gesture.Long ? r.Input.Long : r.Rule.Gesture == Gesture.Double ? r.Input.Double : r.Input.Press;
                bool pressed = down && !r.WasDown;
                r.WasDown = down;

                switch (r.Rule.Trigger)
                {
                    case TriggerMode.Hold:
                        if (pressed) r.Start = nowMs;
                        r.Active = down;
                        break;
                    case TriggerMode.Toggle:
                        if (pressed) { r.Active = !r.Active; r.Start = nowMs; }
                        break;
                    case TriggerMode.Once:
                        if (pressed && !r.Active) { r.Active = true; r.Start = nowMs; }
                        break;
                }
                if (!r.Active || r.Rule.Mode == RuleMode.Block) continue;

                double t = nowMs - r.Start;
                if (r.Rule.Mode == RuleMode.Macro)
                {
                    if (r.Rule.Trigger == TriggerMode.Once && t >= r.TotalMs) { r.Active = false; continue; }
                    t %= r.TotalMs;
                    foreach (var s in r.Steps)
                    {
                        if (t < s.Ms) { Press(ref output, s.Buttons); break; }
                        t -= s.Ms;
                    }
                }
                else if (r.Rule.Mode == RuleMode.Remap) Press(ref output, r.Targets);
                else
                {
                    double period = 1000.0 / r.Rule.RateHz;
                    if (t % period < period * r.Rule.Duty / 100) Press(ref output, r.Targets);
                }
            }
            return output;
        }

        static void Press(ref Pad p, List<Btn> buttons)
        {
            foreach (var b in buttons) p.Set(b, true);
        }
    }
}
