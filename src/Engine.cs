using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace MoreBetter
{
    public enum Btn
    {
        A, B, X, Y, LB, RB, LT, RT, L3, R3, Up, Down, Left, Right, View, Menu, Guide, Touchpad,
        LUp, LDown, LLeft, LRight, RUp, RDown, RLeft, RRight,
        // These only trigger rules: a game knows nothing about them.
        LTFull, RTFull, LRing, RRing, Mute, FnLeft, FnRight, BackLeft, BackRight,
        TouchLeft, TouchRight, TouchTop, TouchTwo, SwipeUp, SwipeDown, SwipeLeft, SwipeRight, TiltUp, TiltDown, TiltLeft, TiltRight,
        TurnUp, TurnDown, TurnLeft, TurnRight, Capture, LeftSL, LeftSR, RightSL, RightSR
    }
    public enum RuleMode { Turbo, Macro, Remap, Block, Recoil, Action, Wheel }
    public enum TriggerMode { Hold, Toggle, Once }
    public enum Gesture { Press, Long, Double }

    // Same layout as XINPUT_GAMEPAD and XUSB_REPORT. Touchpad only exists on the virtual PS4 controller: it uses the free bit.
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct Pad
    {
        public ushort Buttons;
        public byte LT, RT;
        public short LX, LY, RX, RY;
        // One bit for each button from LTFull on.
        public uint More;

        const byte TriggerThreshold = 64;
        const short StickThreshold = 19660;
        public const int ButtonCount = (int)Btn.Touchpad + 1;

        static readonly ushort[] Masks =
        {
            0x1000, 0x2000, 0x4000, 0x8000, 0x0100, 0x0200, 0, 0, 0x0040, 0x0080,
            0x0001, 0x0002, 0x0004, 0x0008, 0x0020, 0x0010, 0x0400, 0x0800
        };

        // The game keeps receiving these when they trigger a rule.
        public static bool IsDirection(Btn b) { return b > Btn.Touchpad; }
        public static bool IsExtra(Btn b) { return b >= Btn.LTFull && !Pc.Is(b); }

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
                default: return b >= Btn.LTFull ? !Pc.Is(b) && (More & 1u << (b - Btn.LTFull)) != 0 : (Buttons & Masks[(int)b]) != 0;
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
                default:
                    if (Pc.Is(b)) return;
                    if (b >= Btn.LTFull) { uint bit = 1u << (b - Btn.LTFull); More = down ? More | bit : More & ~bit; return; }
                    Buttons = down ? (ushort)(Buttons | Masks[(int)b]) : (ushort)(Buttons & ~Masks[(int)b]); break;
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
            if (More != 0) for (var b = Btn.Mute; b <= Btn.RightSR; b++) if ((b <= Btn.BackRight || b >= Btn.Capture) && IsDown(b)) list.Add(b);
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

        // Two controllers that play as one: every button counts, and the sticks add up.
        public Pad With(Pad o)
        {
            var p = this;
            p.Buttons |= o.Buttons;
            p.More |= o.More;
            p.LT = Math.Max(LT, o.LT); p.RT = Math.Max(RT, o.RT);
            Sum(ref p.LX, ref p.LY, o.LX, o.LY);
            Sum(ref p.RX, ref p.RY, o.RX, o.RY);
            return p;
        }

        // A stick at rest is never quite in the middle: below this it doesn't disturb the other one.
        const double Rest = .08;

        static void Sum(ref short x, ref short y, short a, short b)
        {
            double tilt = StickSettings.Tilt(a, b), part = Math.Max(0, Math.Min(1, (tilt - Rest) / Rest));
            if (part == 0) return;
            double most = Math.Max(1, Math.Max(tilt, StickSettings.Tilt(x, y))), sx = x + a * part, sy = y + b * part;
            double over = Math.Max(1, Math.Sqrt(sx * sx + sy * sy) / (most * short.MaxValue));
            x = (short)Math.Max(-short.MaxValue, Math.Min(short.MaxValue, sx / over));
            y = (short)Math.Max(-short.MaxValue, Math.Min(short.MaxValue, sy / over));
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
        // Macro only: where the sticks go.
        public StickAt Left, Right;
        // Recoil only: push of the right stick, in percent.
        public int Side, Down;

        public bool IsPause { get { return Buttons.Count == 0 && Left.AtRest && Right.AtRest; } }
        public Step Copy() { return new Step { Buttons = Buttons.ToList(), Ms = Ms, Left = Left, Right = Right, Side = Side, Down = Down }; }
        public bool SendsLike(Step o) { return Left.Is(o.Left) && Right.Is(o.Right) && Buttons.SequenceEqual(o.Buttons); }

        // Directions chosen as buttons, as up to 7.2, become a position of the stick.
        public Step Tidy()
        {
            if (!Buttons.Any(StickAt.IsDirection)) return this;
            if (Left.AtRest) Left = StickAt.From(Buttons, Btn.LUp);
            if (Right.AtRest) Right = StickAt.From(Buttons, Btn.RUp);
            Buttons = Buttons.Where(b => !StickAt.IsDirection(b)).ToList();
            return this;
        }
    }

    public static class MacroText
    {
        public const int MaxSteps = 500, MaxStepMs = 60000;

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
                if (name != "-")
                {
                    var words = new List<string>();
                    foreach (var word in name.Split('+'))
                    {
                        bool left;
                        StickAt at;
                        if (!StickAt.TryParse(word, out left, out at)) words.Add(word); else if (left) step.Left = at; else step.Right = at;
                    }
                    if (words.Count > 0) step.Buttons = ParseButtons(string.Join("+", words));
                }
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
                if (Pc.TryParse(name, out b)) { if (!list.Contains(b)) list.Add(b); continue; }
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
                if (last != null && last.SendsLike(s)) last.Ms = Math.Min(MaxStepMs, last.Ms + s.Ms + carry);
                else { last = s.Copy(); last.Ms = Math.Min(MaxStepMs, s.Ms + carry); result.Add(last); }
                carry = 0;
            }
            if (carry > 0 && result.Count > 0) result[result.Count - 1].Ms = Math.Min(MaxStepMs, result[result.Count - 1].Ms + carry);
            return result;
        }

        public static string Join(IEnumerable<Btn> buttons) { return string.Join("+", buttons.Select(Pc.Text)); }

        static IEnumerable<string> Words(Step s)
        {
            foreach (var b in s.Buttons) yield return Pc.Text(b);
            if (!s.Left.AtRest) yield return "LS " + s.Left;
            if (!s.Right.AtRest) yield return "RS " + s.Right;
        }

        public static string Format(IEnumerable<Step> steps)
        {
            return string.Join(", ", steps.Select(s => (s.IsPause ? "-" : string.Join("+", Words(s))) + ":" + s.Ms));
        }
    }

    // What a rule can do besides pressing buttons.
    public static class Act
    {
        public const string Hold = "hold", Profile = "profile", Next = "next", Previous = "previous", Run = "run", Battery = "battery", Overlay = "overlay", Gyro = "gyro", Centre = "centre", Picture = "picture", Film = "film", Off = "off";
        public static readonly string[] All = { Hold, Profile, Next, Previous, Run, Battery, Overlay, Gyro, Centre, Picture, Film, Off };
        public static bool NeedsProfile(string act) { return act == Hold || act == Profile; }
    }

    public class Rule
    {
        public bool Enabled = true;
        // "PAD:A", "KEY:124", "MEDIA:183", "MOUSE:4" or "HID:12", joined by "+" when held together.
        public string Source = "PAD:A";
        // Another button that must be held, written like the source. The game keeps receiving that one.
        public string While = "";
        public Gesture Gesture = Gesture.Press;
        public RuleMode Mode = RuleMode.Turbo;
        public TriggerMode Trigger = TriggerMode.Hold;
        public string Target = "A";
        public double RateHz = 12;
        public int Duty = 50;
        public string Macro = "", Recoil = "";
        // Strength of the recoil steps in percent, dead zone of the game made up for, and D-pad to change the strength while playing.
        public int Power = 100, GameDead;
        public bool Live;
        // One of Act, with the name of a profile or the path of a program.
        public string Action = "", Argument = "";
        // Choices of a radial menu, and the stick that chooses.
        public string Wheel = "";
        public bool WheelLeft;

        public const double MinRate = 1, MaxRate = 30;
        public const int MinDuty = 20, MaxDuty = 80, MaxParts = 3, MinPower = 10, MaxPower = 200, MaxGameDead = 30;

        public Rule Clone() { return (Rule)MemberwiseClone(); }

        // One push of the D-pad while playing. A single step changes itself, several keep their proportions.
        public void Adjust(int notches)
        {
            var steps = RecoilText.Parse(Recoil);
            if (steps.Count != 1) { Power = Math.Max(MinPower, Math.Min(MaxPower, Power + 5 * notches)); return; }
            steps[0].Down = Stronger(steps[0].Down, notches);
            Recoil = RecoilText.Format(steps);
        }

        internal static int Stronger(int down, int notches) { return Math.Max(1, Math.Min(100, down + 2 * notches)); }

        public void Repair()
        {
            Source = Source ?? ""; While = While ?? ""; Target = Target ?? ""; Macro = Macro ?? ""; Recoil = Recoil ?? ""; Action = Action ?? ""; Argument = Argument ?? ""; Wheel = Wheel ?? "";
            Power = Math.Max(MinPower, Math.Min(MaxPower, Power));
            GameDead = Math.Max(0, Math.Min(MaxGameDead, GameDead));
            if (Validate() != null) Enabled = false;
        }

        public static string[] Parts(string source) { return (source ?? "").Split(new[] { '+' }, StringSplitOptions.RemoveEmptyEntries); }

        public static string Key(string source) { return string.Join("+", Parts(source).OrderBy(p => p, StringComparer.Ordinal)); }
        // The same for two rules that start in the same way.
        public string Start { get { return Key(Source) + (While.Length > 0 ? " while " + While : ""); } }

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
                foreach (var p in parts.Concat(Parts(While))) if (p.StartsWith("PAD:") && !TryButton(p, out b)) return L.T("Unknown trigger button: {0}", p);
                if (Parts(While).Length > 1 || parts.Contains(While)) return L.T("The button to hold must be another one, on its own.");
                if (Mode == RuleMode.Block)
                    return parts.Any(p => TryButton(p, out b) && !Pad.IsDirection(b)) ? null : L.T("Only a front button can be disabled.");
                if (Mode == RuleMode.Action)
                {
                    if (!Act.All.Contains(Action)) return L.T("Choose what this button does.");
                    if (Act.NeedsProfile(Action) && Argument.Length == 0) return L.T("Choose a profile.");
                    return Action == Act.Run && Argument.Length == 0 ? L.T("Choose a program.") : null;
                }
                if (Mode == RuleMode.Wheel) return WheelText.Check(WheelText.Parse(Wheel));
                if (Mode == RuleMode.Recoil)
                {
                    var steps = RecoilText.Parse(Recoil);
                    if (steps.Count == 0) return L.T("Add a step first.");
                    if (steps.All(s => s.Side == 0 && s.Down == 0)) return L.T("The stick does not move: change its strength.");
                    return Trigger == TriggerMode.Once ? L.T("“Once per press” only works with macros.") : null;
                }
                if (Mode == RuleMode.Macro)
                {
                    var steps = MacroText.Parse(Macro);
                    if (steps.Count == 0) return L.T("The macro is empty.");
                    if (steps.Any(s => s.Buttons.Any(Pad.IsExtra))) return L.T("This button can only trigger a rule.");
                }
                else
                {
                    if (MacroText.ParseButtons(Target).Any(Pad.IsExtra)) return L.T("This button can only trigger a rule.");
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
            public string[] Parts, Signals, Alike; // Alike: the same buttons on the controller in use
            public Btn[] Buttons;
            public string HoldSignal, HoldAlike; // the other button to hold: a signal or a button, or neither
            public Btn? Hold;
            public int Weight { get { return Parts.Length * 2 + (IsHeld ? 1 : 0); } }
            public bool IsHeld { get { return Hold.HasValue || HoldSignal != null; } }
            public bool HasPress, HasLong, HasDouble;
            public bool Passive; // recoil: the game still receives the buttons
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
            public List<Slice> Slices;
            public int TotalMs, Power, Choice = -1;
            public bool WasDown, Active, Fresh; // Fresh: a button already held when the profile changed must not act again
            public double Start;
        }

        readonly List<Running> rules = new List<Running>();
        readonly Dictionary<string, Input> inputs = new Dictionary<string, Input>();
        readonly List<Input> ordered; // those that need another button come last, and decide
        readonly bool[] swallowed = new bool[Pad.ButtonCount];
        readonly bool zones; // parts of the touchpad used as buttons
        bool upWas, downWas;

        // Results of the last Tick, besides the controller.
        public readonly HashSet<Btn> Keys = new HashSet<Btn>();
        public readonly List<Rule> Started = new List<Rule>(), Ended = new List<Rule>();
        public readonly List<KeyValuePair<Rule, int>> Notches = new List<KeyValuePair<Rule, int>>();

        // The radial menu on the screen, and the choice aimed at.
        public Rule Open { get; private set; }
        public int Aimed { get { return Open == null ? -1 : hand.At; } }
        // The stick that chooses doesn't reach the game until it is back in the middle.
        enum Grip { None, Left, Right }
        Grip grip;
        double letGo;
        WheelHand hand = new WheelHand();
        const int ChoiceMs = 80, GripMs = 1000;

        // Rules that were already in the previous engine keep playing.
        // Something happens when this trigger is pressed all the way.
        public readonly bool LeftFull, RightFull;

        public Engine(IEnumerable<Rule> source, Engine previous = null, RearLinks links = null)
        {
            foreach (var r in source.Where(x => x.Enabled))
            {
                LeftFull |= Rule.Parts(r.Source).Contains("PAD:LTFull");
                RightFull |= Rule.Parts(r.Source).Contains("PAD:RTFull");
                var error = r.Validate();
                if (error != null) throw new FormatException(error);
                var run = new Running { Rule = r, Power = r.Power };
                bool passive = r.Mode == RuleMode.Recoil;
                var key = (passive ? "recoil " : "") + r.Start;
                if (!inputs.TryGetValue(key, out run.Input)) inputs[key] = run.Input = Read(r.Source, r.While, links);
                run.Input.Passive = passive;
                if (r.Gesture == Gesture.Long) run.Input.HasLong = true;
                else if (r.Gesture == Gesture.Double) run.Input.HasDouble = true;
                else run.Input.HasPress = true;
                if (r.Mode == RuleMode.Macro || passive)
                {
                    run.Steps = passive ? RecoilText.Parse(r.Recoil) : MacroText.Parse(r.Macro);
                    run.TotalMs = run.Steps.Sum(s => s.Ms);
                }
                else if (r.Mode == RuleMode.Wheel) run.Slices = WheelText.Parse(r.Wheel);
                else if (r.Mode != RuleMode.Block && r.Mode != RuleMode.Action) run.Targets = MacroText.ParseButtons(r.Target);
                rules.Add(run);
            }
            ordered = inputs.Values.OrderBy(i => i.IsHeld).ToList();
            zones = inputs.Values.Any(i => i.Buttons.Any(IsZone));
            if (previous == null) return;
            upWas = previous.upWas; downWas = previous.downWas;
            grip = previous.grip; letGo = previous.letGo;
            if (previous.Open != null && rules.Any(x => ReferenceEquals(x.Rule, previous.Open))) { Open = previous.Open; hand = previous.hand; }
            previous.swallowed.CopyTo(swallowed, 0);
            foreach (var i in inputs) { Input old; if (previous.inputs.TryGetValue(i.Key, out old)) i.Value.Continue(old); }
            foreach (var r in rules)
            {
                var old = previous.rules.Find(x => ReferenceEquals(x.Rule, r.Rule));
                if (old != null) { r.Active = old.Active; r.Start = old.Start; r.WasDown = old.WasDown; r.Choice = old.Choice; }
                else r.Fresh = r.Rule.Mode == RuleMode.Action || r.Rule.Mode == RuleMode.Wheel;
            }
        }

        static bool IsZone(Btn b) { return b >= Btn.TouchLeft && b <= Btn.TouchTwo; }

        static Input Read(string source, string hold, RearLinks links)
        {
            Btn b;
            var parts = Rule.Parts(source);
            bool button = Rule.TryButton(hold, out b);
            Func<string, string> mine = s => links == null ? s : links.Mine(s);
            return new Input
            {
                Hold = button ? b : (Btn?)null, HoldSignal = button || hold.Length == 0 ? null : hold, HoldAlike = button || hold.Length == 0 ? null : mine(hold),
                Parts = parts,
                Signals = parts.Where(p => !Rule.TryButton(p, out b)).ToArray(),
                Alike = parts.Where(p => !Rule.TryButton(p, out b)).Select(mine).ToArray(),
                Buttons = parts.Where(p => Rule.TryButton(p, out b)).Select(p => { Btn x; Rule.TryButton(p, out x); return x; }).ToArray()
            };
        }

        public bool IsActive(Rule rule)
        {
            foreach (var r in rules) if (ReferenceEquals(r.Rule, rule)) return r.Active;
            return false;
        }

        static double Tilt(Pad p, Grip side) { return side == Grip.Left ? WheelHand.Tilt(p.LX, p.LY) : WheelHand.Tilt(p.RX, p.RY); }

        // Takes the stick that chooses out of what the game receives.
        public void Hold(ref Pad p) { if (grip == Grip.Left) p.LX = p.LY = 0; else if (grip == Grip.Right) p.RX = p.RY = 0; }

        // True while it is on the screen or its choice is being sent.
        bool Choose(double now, Running r, bool pressed, bool down, Pad sticks, ref Pad output)
        {
            var side = r.Rule.WheelLeft ? Grip.Left : Grip.Right;
            if (pressed && Open == null)
            {
                Open = r.Rule;
                hand = new WheelHand();
                grip = side;
                r.Choice = -1;
                Hold(ref output);
            }
            if (Open == r.Rule)
            {
                if (down)
                {
                    if (side == Grip.Left) hand.Move(now, sticks.LX, sticks.LY, r.Slices.Count); else hand.Move(now, sticks.RX, sticks.RY, r.Slices.Count);
                    return true;
                }
                r.Choice = hand.At;
                r.Start = letGo = now;
                Open = null;
            }
            if (r.Choice >= 0 && now - r.Start >= ChoiceMs) r.Choice = -1;
            if (r.Choice >= 0) Press(ref output, r.Slices[r.Choice].Buttons);
            return r.Choice >= 0;
        }

        // addOnly: only what the rules press, for a game that reads the real controller by itself.
        // sticks: the real ones, when they were hidden from the rest. own: the part of the input that the game can't read by itself.
        public Pad Tick(double nowMs, Pad input, ICollection<string> extras, bool addOnly = false, Pad? sticks = null, Pad own = new Pad())
        {
            var output = addOnly ? own : input;
            var free = sticks ?? input;
            if (Open == null && grip != Grip.None && (Tilt(free, grip) < .25 || nowMs - letGo > GripMs)) grip = Grip.None;
            Hold(ref output);
            Keys.Clear(); Started.Clear(); Ended.Clear(); Notches.Clear();
            if (zones) output.Set(Btn.Touchpad, false);
            foreach (var i in inputs.Values)
            {
                i.All = true;
                foreach (var b in i.Buttons) if (!input.IsDown(b)) i.All = false;
                for (int n = 0; n < i.Signals.Length; n++) if (!extras.Contains(i.Signals[n]) && !extras.Contains(i.Alike[n])) i.All = false;
                if (i.Hold.HasValue && !input.IsDown(i.Hold.Value) || i.HoldSignal != null && !extras.Contains(i.HoldSignal) && !extras.Contains(i.HoldAlike)) i.All = false;
                if (!i.All || i.Passive) i.Blocked = false;
            }
            foreach (var big in inputs.Values)
            {
                if (big.Weight < 3 || !big.All) continue;
                if (!big.Passive) foreach (var b in big.Buttons) if (!Pad.IsDirection(b)) swallowed[(int)b] = true;
                foreach (var small in inputs.Values)
                    if (small.Weight < big.Weight && small.All && (small.Passive || !big.Passive) && small.Parts.All(big.Parts.Contains)) small.Blocked = true;
            }
            for (int b = 0; b < swallowed.Length; b++)
            {
                if (!swallowed[b]) continue;
                if (input.IsDown((Btn)b)) output.Set((Btn)b, false); else swallowed[b] = false;
            }
            foreach (var i in ordered)
            {
                i.Update(nowMs);
                if (i.IsHeld && !i.Raw && !i.Press) continue; // the button is itself again
                if (i.Passive || i.Parts.Length > 1 || i.Buttons.Length == 0 || Pad.IsDirection(i.Buttons[0]) || addOnly && !own.IsDown(i.Buttons[0])) continue; // a stick used as a trigger still moves
                output.Set(i.Buttons[0], !i.HasPress && i.Press); // a short press stays itself
            }

            double side = 0, lower = 0;
            int dead = 0;
            bool pushed = false, live = false;
            foreach (var r in rules)
            {
                bool down = r.Rule.Gesture == Gesture.Long ? r.Input.Long : r.Rule.Gesture == Gesture.Double ? r.Input.Double : r.Input.Press;
                if (r.Fresh) { r.WasDown = down; r.Fresh = false; }
                bool pressed = down && !r.WasDown;
                bool released = !down && r.WasDown;
                r.WasDown = down;
                if (r.Rule.Mode == RuleMode.Action)
                {
                    r.Active = down;
                    if (pressed) Started.Add(r.Rule); else if (released) Ended.Add(r.Rule);
                    continue;
                }

                if (r.Rule.Mode == RuleMode.Wheel) { r.Active = Choose(nowMs, r, pressed, down, free, ref output); continue; }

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
                if (r.Rule.Mode == RuleMode.Recoil)
                {
                    // The last step stays until the button is released.
                    int n = 0;
                    while (n < r.Steps.Count - 1 && t >= r.Steps[n].Ms) t -= r.Steps[n++].Ms;
                    if (r.Rule.Live) { live = true; Listen(input, r); }
                    side += r.Steps[n].Side * r.Power / 100.0;
                    lower += r.Steps[n].Down * r.Power / 100.0;
                    dead = Math.Max(dead, r.Rule.GameDead);
                    pushed = true;
                }
                else if (r.Rule.Mode == RuleMode.Macro)
                {
                    if (r.Rule.Trigger == TriggerMode.Once && t >= r.TotalMs) { r.Active = false; continue; }
                    t %= r.TotalMs;
                    foreach (var s in r.Steps)
                    {
                        if (t < s.Ms)
                        {
                            Press(ref output, s.Buttons);
                            s.Left.Put(ref output.LX, ref output.LY);
                            s.Right.Put(ref output.RX, ref output.RY);
                            break;
                        }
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
            bool up = input.IsDown(Btn.Up), low = input.IsDown(Btn.Down);
            if (live)
            {
                if (up) swallowed[(int)Btn.Up] = true;
                if (low) swallowed[(int)Btn.Down] = true;
                output.Set(Btn.Up, false);
                output.Set(Btn.Down, false);
            }
            upWas = up;
            downWas = low;
            if (!pushed) return output;
            // Added to the stick of the player, who keeps aiming.
            if (addOnly && output.RX == 0 && output.RY == 0) { output.RX = input.RX; output.RY = input.RY; }
            if (dead > 0) PushPast(ref output, side / 100, -lower / 100, dead / 100.0);
            else
            {
                output.RX = Push(output.RX, side);
                output.RY = Push(output.RY, -lower);
            }
            return output;
        }

        // The strength of a running recoil follows the D-pad at once, the rule itself is changed by the window.
        void Listen(Pad input, Running r)
        {
            int notch = (input.IsDown(Btn.Up) && !upWas ? 1 : 0) - (input.IsDown(Btn.Down) && !downWas ? 1 : 0);
            if (notch == 0) return;
            if (r.Steps.Count == 1) r.Steps[0].Down = Rule.Stronger(r.Steps[0].Down, notch);
            else r.Power = Math.Max(Rule.MinPower, Math.Min(Rule.MaxPower, r.Power + 5 * notch));
            Notches.Add(new KeyValuePair<Rule, int>(r.Rule, notch));
        }

        static short Push(short axis, double percent) { return Short((axis + percent * 327.67) / 32767); }
        static short Short(double v) { return (short)Math.Round(Math.Max(-1, Math.Min(1, v)) * 32767); }

        // A game ignores the first part of the stick. The push is added to what it would understand, then turned back into a stick position.
        static void PushPast(ref Pad p, double x, double y, double dead)
        {
            if (x == 0 && y == 0) return;
            double px = p.RX / 32767.0, py = p.RY / 32767.0, tilt = Math.Sqrt(px * px + py * py);
            double k = tilt <= dead ? 0 : (tilt - dead) / (1 - dead) / tilt;
            x += px * k;
            y += py * k;
            tilt = Math.Sqrt(x * x + y * y);
            k = tilt == 0 ? 0 : (dead + (1 - dead) * Math.Min(1, tilt)) / tilt;
            p.RX = Short(x * k);
            p.RY = Short(y * k);
        }

        void Press(ref Pad p, List<Btn> buttons)
        {
            foreach (var b in buttons) if (Pc.Is(b)) Keys.Add(b); else p.Set(b, true);
        }
    }
}
