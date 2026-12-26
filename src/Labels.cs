using System;
using System.Collections.Generic;
using System.Linq;

namespace MoreBetter
{
    static class Labels
    {
        // Names given to the rear buttons by the profile shown.
        public static Func<Dictionary<string, string>> Given = () => new Dictionary<string, string>();
        public static Dictionary<string, string> Names { get { return Given(); } }
        public static Dictionary<string, string> Rear = new Dictionary<string, string>();
        // The same button, as the profile shown writes it.
        public static Func<string, string> Kept = signal => signal;
        public static string NameOf(string signal) { string name; return signal != null && (Names.TryGetValue(signal, out name) || Names.TryGetValue(Kept(signal), out name)) ? name : null; }

        static readonly Dictionary<int, string> Media = new Dictionary<int, string>
        {
            { 0xB5, "Next" }, { 0xB6, "Previous" }, { 0xB7, "Stop" }, { 0xCD, "Play/Pause" }, { 0xE2, "Mute" }, { 0xE9, "Volume +" }, { 0xEA, "Volume -" }
        };

        static readonly string[] ShortNames = { "A", "B", "X", "Y", "LB", "RB", "LT", "RT", "L3", "R3", "↑", "↓", "←", "→", "View", "Menu", "Guide", "Touchpad", "LS ↑", "LS ↓", "LS ←", "LS →", "RS ↑", "RS ↓", "RS ←", "RS →" };
        static readonly string[] LongNames =
        {
            "A", "B", "X", "Y", "LB", "RB", "LT", "RT", "L3 (left stick click)", "R3 (right stick click)",
            "D-pad up", "D-pad down", "D-pad left", "D-pad right", "View", "Menu", "Guide (Xbox)", "Touchpad (PS4)",
            "Left stick up", "Left stick down", "Left stick left", "Left stick right",
            "Right stick up", "Right stick down", "Right stick left", "Right stick right"
        };

        static readonly string[] PlayStationNames = { "\u2715", "\u25CB", "\u2610", "\u25B3", "L1", "R1", "L2", "R2", "L3", "R3", "\u2191", "\u2193", "\u2190", "\u2192", "Share", "Options", "PS", "Touchpad" };
        static readonly string[] PlayStationLong = { "Cross", "Circle", "Square", "Triangle", "L1", "R1", "L2", "R2", "L3 (left stick click)", "R3 (right stick click)", "D-pad up", "D-pad down", "D-pad left", "D-pad right", "Share", "Options", "PS", "Touchpad click" };

        // True when games see a PS4 or PS5 controller, and a PS5 one.
        public static bool PlayStation, DualSense;
        public static PadKind Seen { set { PlayStation = value != PadKind.Xbox; DualSense = value == PadKind.DualSense; } }
        public static string NameOf(PadKind kind) { return kind == PadKind.DualSense ? "PS5" : kind == PadKind.PlayStation ? "PS4" : "Xbox 360"; }

        // The controller in your hands. HeldSony: drawn and named like a PlayStation one, as a phone can be.
        public static bool HeldPlayStation, HeldSony, HeldDualSense, HeldNintendo, HeldMotion, HeldPhone;
        internal static PadShape HeldShape;

        // False when it is drawn and named like the one before. A phone has no shape of its own: it takes the one that games see.
        public static bool Hold(PadInfo p, PadKind seen = PadKind.Xbox)
        {
            bool nintendo = p.IsNintendo && !p.IsHalf, moves = p.IsReadHere || p.IsPhone || DirectGyro.Fits(p), sony = p.IsPlayStation || p.IsPhone && seen != PadKind.Xbox;
            var shape = sony ? PadShape.PlayStation : p.Shape;
            if (p.IsPlayStation == HeldPlayStation && sony == HeldSony && p.IsDualSense == HeldDualSense && nintendo == HeldNintendo && moves == HeldMotion && p.IsPhone == HeldPhone && shape == HeldShape) return false;
            HeldPlayStation = p.IsPlayStation;
            HeldSony = sony;
            HeldDualSense = p.IsDualSense;
            HeldNintendo = nintendo;
            HeldMotion = moves;
            HeldPhone = p.IsPhone;
            HeldShape = shape;
            return true;
        }

        // Name on the controller seen by the game. The one in your hands keeps its own names.
        public static string Sent(Btn b) { return DualSense && b == Btn.View ? "Create" : ShortOf(b, PlayStation); }
        public static string Sent(IEnumerable<Btn> buttons) { return string.Join(" + ", buttons.Select(Sent)); }
        // The macro step in a few characters: "A + LS \u2197 80%".
        public static string Sent(Step s) { return Named(s, Sent); }
        public static string Short(Step s) { return Named(s, Short); }
        static string Named(Step s, Func<Btn, string> name)
        {
            var words = s.Buttons.Select(name).ToList();
            if (!s.Left.AtRest) words.Add("LS " + Way(s.Left));
            if (!s.Right.AtRest) words.Add("RS " + Way(s.Right));
            return words.Count == 0 ? L.T("Pause") : string.Join(" + ", words);
        }

        const string Arrows = "\u2192\u2198\u2193\u2199\u2190\u2196\u2191\u2197";
        // Closest of the eight directions, and how far when it is not all the way.
        public static string Way(StickAt at)
        {
            int eighth = (int)Math.Round(Math.Atan2(at.Down, at.Side) / (Math.PI / 4));
            return Arrows[(eighth + 8) % 8] + (at.Tilt < 100 ? " " + L.T("{0}%", at.Tilt) : "");
        }

        public static string LongSent(Btn b) { return DualSense && b == Btn.View ? "Create" : LongOf(b, PlayStation); }

        // Buttons that only trigger rules, from LTFull on. {0} is the button they come from.
        static readonly Btn[] From = { Btn.LT, Btn.RT };
        static readonly string[] ExtraShort =
        {
            "{0} full", "{0} full", "LS edge", "RS edge", "Mute", "Fn left", "Fn right", "Back left", "Back right", "Pad left", "Pad right", "Pad top", "Two fingers",
            "Swipe \u2191", "Swipe \u2193", "Swipe \u2190", "Swipe \u2192", "Tilt \u2191", "Tilt \u2193", "Tilt \u2190", "Tilt \u2192",
            "Flick \u2191", "Flick \u2193", "Flick \u2190", "Flick \u2192", "Capture", "SL left", "SR left", "SL right", "SR right"
        };
        static readonly string[] ExtraLong =
        {
            "{0} fully pressed", "{0} fully pressed", "Left stick pushed all the way", "Right stick pushed all the way", "Mute button", "Fn button, left", "Fn button, right", "Back button, left", "Back button, right",
            "Touchpad click, left side", "Touchpad click, right side", "Touchpad click, top", "Touchpad click with two fingers",
            "Swipe up on the touchpad", "Swipe down on the touchpad", "Swipe left on the touchpad", "Swipe right on the touchpad",
            "Controller tilted up", "Controller tilted down", "Controller tilted left", "Controller tilted right",
            "Quick turn of the controller, up", "Quick turn of the controller, down", "Quick turn of the controller, left", "Quick turn of the controller, right",
            "Capture button (Switch)", "SL button of the left Joy-Con", "SR button of the left Joy-Con", "SL button of the right Joy-Con", "SR button of the right Joy-Con"
        };

        static string Extra(string[] names, Btn b, bool playStation)
        {
            int i = b - Btn.LTFull;
            return i < From.Length ? L.T(names[i], ShortOf(From[i], playStation)) : L.T(names[i]);
        }

        static string ShortOf(Btn b, bool playStation)
        {
            if (Pc.Is(b)) return Pc.Name(b);
            if (Pad.IsExtra(b)) return Extra(ExtraShort, b, playStation);
            return playStation && (int)b < PlayStationNames.Length ? PlayStationNames[(int)b] : ShortNames[(int)b];
        }

        static string LongOf(Btn b, bool playStation)
        {
            if (Pc.Is(b)) return Pc.Name(b);
            if (Pad.IsExtra(b)) return Extra(ExtraLong, b, playStation);
            return Translated(playStation && (int)b < PlayStationLong.Length ? PlayStationLong[(int)b] : LongNames[(int)b]);
        }

        // Letters printed on a Nintendo controller, for our A, B, X, Y and the others.
        static readonly Dictionary<Btn, string> Nintendo = new Dictionary<Btn, string>
        {
            { Btn.A, "B" }, { Btn.B, "A" }, { Btn.X, "Y" }, { Btn.Y, "X" }, { Btn.LB, "L" }, { Btn.RB, "R" }, { Btn.LT, "ZL" }, { Btn.RT, "ZR" }, { Btn.View, "\u2212" }, { Btn.Menu, "+" }, { Btn.Guide, "Home" }
        };
        static string OnNintendo(Btn b) { string s; return HeldNintendo && Nintendo.TryGetValue(b, out s) ? s : null; }

        public static string Short(Btn b) { return OnNintendo(b) ?? (HeldDualSense && b == Btn.View ? "Create" : ShortOf(b, HeldSony)); }
        public static string Short(IEnumerable<Btn> buttons) { return string.Join(" + ", buttons.Select(Short)); }

        public static string Long(Btn b) { return OnNintendo(b) ?? (HeldDualSense && b == Btn.View ? "Create" : LongOf(b, HeldSony)); }

        static readonly string[] Words = { "Cross", "Circle", "Square", "Triangle" };
        static string Translated(string name)
        {
            return name.Contains("stick") || name.StartsWith("D-pad") || name.StartsWith("Touchpad") || Words.Contains(name) ? L.T(name) : name;
        }

        public static string Source(string s)
        {
            string name;
            var parts = Rule.Parts(s);
            if (parts.Length > 1) return string.Join(" + ", parts.Select(Source));
            return NameOf(s) ?? (s != null && Rear.TryGetValue(s, out name) ? name : Models.OwnRearName(s) ?? Signal(s));
        }

        public static string With(string source, string hold) { return hold.Length == 0 ? source : L.T("{0} with {1} held", source, Source(hold)); }
        public static string Source(Rule r) { return With(Source(r.Source), r.While); }

        public static string Signal(string s)
        {
            if (string.IsNullOrEmpty(s)) return L.T("No button");
            var parts = Rule.Parts(s);
            if (parts.Length > 1) return string.Join(" + ", parts.Select(p => IsPad(p) ? Short(ButtonOf(p)) : Signal(p)));
            if (s == Telemetry.ShareSignal) return L.T("Share button");
            if (s.StartsWith(BitSignal.Prefix)) return L.T("Extra button");
            if (s.StartsWith(Phones.Signal)) return L.T("Phone button {0}", s.Substring(Phones.Signal.Length));
            var v = s.Substring(s.IndexOf(':') + 1);
            Btn b;
            if (IsPad(s)) return Rule.TryButton(s, out b) ? Long(b) : v;
            int n;
            if (!int.TryParse(v, out n)) return s;
            if (s.StartsWith("KEY:")) return Key(n);
            if (s.StartsWith("MOUSE:")) return L.T("Mouse button {0}", v);
            if (s.StartsWith("MEDIA:")) { string name; return L.T("Media {0}", !Media.TryGetValue(n, out name) ? v : name.StartsWith("Volume") || name == "Stop" ? name : L.T(name)); }
            return L.T("HID button {0}", v);
        }

        public static bool IsPad(string s) { return s != null && s.StartsWith("PAD:"); }

        static Btn ButtonOf(string part) { Btn b; Rule.TryButton(part, out b); return b; }

        static string Key(int vk)
        {
            if (vk >= 96 && vk <= 105) return L.T("Numpad {0}", vk - 96);
            if (vk >= 48 && vk <= 57) return L.T("Key {0}", vk - 48);
            return L.T("Key {0}", (System.Windows.Forms.Keys)vk);
        }

        public static string Duration(int ms) { return ms < 1000 ? ms + " ms" : (ms / 1000.0).ToString("0.##", L.Culture) + " s"; }

        public static string Push(Step s)
        {
            var words = new List<string>();
            if (s.Down != 0) words.Add(L.T(s.Down > 0 ? "down {0}%" : "up {0}%", Math.Abs(s.Down)));
            if (s.Side != 0) words.Add(L.T(s.Side > 0 ? "right {0}%" : "left {0}%", Math.Abs(s.Side)));
            return words.Count == 0 ? L.T("no push") : string.Join(", ", words);
        }

        public static string Push(StickAt at) { return Push(new Step { Side = at.Side, Down = at.Down }); }

        public static string Steps(int n) { return n == 1 ? L.T("1 step") : L.T("{0} steps", n); }

        public static string Rate(double hz) { return hz.ToString("0.#", L.Culture); }

        public static string Trigger(TriggerMode t)
        {
            return t == TriggerMode.Hold ? L.T("while held") : t == TriggerMode.Toggle ? L.T("on / off") : L.T("once per press");
        }

        public static string Action(Rule r, bool capital = false)
        {
            if (r.Validate() != null) return L.T("rule to fix");
            if (r.Mode == RuleMode.Block) return L.T("disabled");
            if (r.Mode == RuleMode.Macro) return L.T("macro");
            if (r.Mode == RuleMode.Recoil) return L.T("recoil");
            if (r.Mode == RuleMode.Wheel) return L.T("radial menu");
            if (r.Mode == RuleMode.Action) return capital ? Special(r) : Lower(Special(r));
            var target = Sent(MacroText.ParseButtons(r.Target));
            return r.Mode == RuleMode.Turbo ? L.T("turbo {0}", target) : L.T("sends {0}", target);
        }

        static string Lower(string s) { return s.Length > 1 && char.IsUpper(s[1]) ? s : char.ToLower(s[0]) + s.Substring(1); }

        // Name of a special action, in a list or complete.
        public static string Special(string act)
        {
            switch (act)
            {
                case Act.Hold: return L.T("Another profile while I hold it");
                case Act.Profile: return L.T("Switch to a profile");
                case Act.Next: return L.T("Next profile");
                case Act.Previous: return L.T("Previous profile");
                case Act.Run: return L.T("Start a program");
                case Act.Battery: return L.T("Show the battery");
                case Act.Overlay: return L.T("Show or hide my controller over the game");
                case Act.Gyro: return L.T("Gyroscope on / off");
                case Act.Centre: return L.T("Recentre the gyroscope");
                case Act.Picture: return L.T("Take a picture of the game");
                case Act.Film: return L.T("Film the game, or stop");
                case Act.Off: return L.T("Turn the controller off");
                default: return L.T("Choose an action");
            }
        }

        static string FileName(string path) { var n = path.TrimEnd('\\', '/'); n = n.Substring(n.LastIndexOfAny(new[] { '\\', '/' }) + 1); return n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? n.Substring(0, n.Length - 4) : n; }
        public static string Argument(Rule r) { return r.Action == Act.Run ? FileName(r.Argument) : r.Argument; }

        static string Special(Rule r)
        {
            var on = Argument(r);
            return r.Action == Act.Hold ? L.T("Profile “{0}” while held", on) : r.Action == Act.Profile ? L.T("Profile “{0}”", on) : r.Action == Act.Run ? L.T("Start {0}", on) : Special(r.Action);
        }

        public static string Detail(Rule r)
        {
            if (r.Mode == RuleMode.Block) return L.T("Disabled: the game no longer receives it");
            var words = new List<string>();
            if (r.Gesture != Gesture.Press) words.Add(r.Gesture == Gesture.Long ? L.T("long press") : L.T("double press"));
            if (r.Mode == RuleMode.Action)
            {
                words.Add(L.T("special action"));
                return Capital(string.Join(", ", words));
            }
            if (r.Mode == RuleMode.Wheel)
            {
                words.Add(string.Join(", ", WheelText.Parse(r.Wheel).Select(s => s.Title)));
                return Capital(string.Join(": ", words));
            }
            if (r.Mode == RuleMode.Macro)
            {
                var steps = MacroText.Parse(r.Macro);
                words.Add(Steps(steps.Count));
                words.Add(Duration(steps.Sum(s => s.Ms)));
            }
            else if (r.Mode == RuleMode.Recoil)
            {
                var steps = RecoilText.Parse(r.Recoil);
                words.Add(steps.Count == 1 ? L.T("right stick: {0}", Push(steps[0])) : L.T("right stick: {0}", Steps(steps.Count)) + (r.Power == 100 ? "" : ", " + L.T("strength {0}%", r.Power)));
                if (r.Live) words.Add(L.T("adjusted with the D-pad"));
            }
            else words.Add(r.Mode == RuleMode.Turbo ? L.T("turbo {0} times per second", Rate(r.RateHz)) : L.T("other button"));
            words.Add(Trigger(r.Trigger));
            return Capital(string.Join(", ", words));
        }

        public static string Switched(Rule r, bool on)
        {
            var what = (r.Mode == RuleMode.Turbo ? L.T("Turbo") : r.Mode == RuleMode.Macro ? L.T("Macro") : r.Mode == RuleMode.Recoil ? L.T("Recoil") : L.T("Rule")) + " " + Source(r);
            return on ? L.T("{0}: on", what) : L.T("{0}: off", what);
        }

        static string Capital(string s) { return char.ToUpper(s[0]) + s.Substring(1); }

        public static string SimpleLimit(Rule r)
        {
            Btn b;
            var front = Rule.Parts(r.Source).Where(p => Rule.TryButton(p, out b) && !Pad.IsDirection(b)).Select(ButtonOf).ToList();
            if (r.Mode == RuleMode.Recoil) return L.T("In simple mode the game sees two right sticks and may ignore this one. “Completely hidden” works better.");
            if (r.Mode == RuleMode.Wheel) return L.T("Simple mode: the stick that chooses also moves the view in the game.");
            if (front.Count == 0) return null;
            bool useless = r.Mode == RuleMode.Block || (r.Mode == RuleMode.Turbo || r.Mode == RuleMode.Remap) && r.Gesture == Gesture.Press && r.Validate() == null && MacroText.ParseButtons(r.Target).All(front.Contains);
            return useless ? L.T("No effect in simple mode: the game still receives {0}.", Short(front)) : L.T("Simple mode: the game also receives {0}.", Short(front));
        }

        public static string Summary(Rule r, string source)
        {
            if (r.Mode == RuleMode.Block) return L.T("{0} is no longer sent to the game.", source);
            bool isLong = r.Gesture == Gesture.Long, isDouble = r.Gesture == Gesture.Double;
            string start, end;
            if (r.Trigger == TriggerMode.Toggle)
                start = isLong ? L.T("One long press of {0} starts, another stops:", source) : isDouble ? L.T("One double press of {0} starts, another stops:", source) : L.T("One press of {0} starts, another stops:", source);
            else if (r.Trigger == TriggerMode.Once)
                start = isLong ? L.T("On each long press of {0},", source) : isDouble ? L.T("On each double press of {0},", source) : L.T("On each press of {0},", source);
            else
                start = isLong ? L.T("When you keep {0} held for a moment,", source) : isDouble ? L.T("When you press {0} twice and keep holding,", source) : L.T("While you hold {0},", source);
            if (r.Mode == RuleMode.Action)
            {
                start = isLong ? L.T("A long press of {0}:", source) : isDouble ? L.T("A double press of {0}:", source) : r.Action == Act.Hold ? L.T("While you hold {0}:", source) : L.T("A press of {0}:", source);
                return start + " " + (r.Action == Act.Hold ? L.T("profile “{0}”, then back to this one.", Argument(r)) : Lower(Special(r)) + ".");
            }
            if (r.Mode == RuleMode.Wheel) end = L.T(r.WheelLeft ? "a wheel shows up. Push the left stick towards a choice, then let go." : "a wheel shows up. Push the right stick towards a choice, then let go.");
            else if (r.Mode == RuleMode.Recoil)
            {
                var steps = RecoilText.Parse(r.Recoil);
                end = steps.Count == 1 ? L.T("the right stick is pushed: {0}.", Push(steps[0])) : L.T("the right stick is pushed in {0} steps, then keeps the last one.", steps.Count);
            }
            else if (r.Mode == RuleMode.Macro)
            {
                var length = Duration(MacroText.Parse(r.Macro).Sum(s => s.Ms));
                end = r.Trigger == TriggerMode.Once ? L.T("the {0} macro plays once.", length) : L.T("the {0} macro plays in a loop.", length);
            }
            else
            {
                var target = Sent(MacroText.ParseButtons(r.Target));
                end = r.Mode == RuleMode.Turbo ? L.T("{0} is pressed {1} times per second.", target, Rate(r.RateHz)) : L.T("{0} stays pressed.", target);
            }
            return start + " " + end;
        }
    }
}
