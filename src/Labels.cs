using System;
using System.Collections.Generic;
using System.Linq;

namespace G7ProTurbo
{
    static class Labels
    {
        public static Dictionary<string, string> Names = new Dictionary<string, string>();
        public static Dictionary<string, string> Rear = new Dictionary<string, string>();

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

        // True when games see a PS4 controller.
        public static bool PlayStation;

        // Name on the controller seen by the game. The one in your hands keeps its own names.
        public static string Sent(Btn b) { return PlayStation && (int)b < PlayStationNames.Length ? PlayStationNames[(int)b] : Short(b); }
        public static string Sent(IEnumerable<Btn> buttons) { return string.Join(" + ", buttons.Select(Sent)); }
        public static string LongSent(Btn b) { return PlayStation && (int)b < PlayStationLong.Length ? Translated(PlayStationLong[(int)b]) : Long(b); }

        public static string Short(Btn b) { return ShortNames[(int)b]; }
        public static string Short(IEnumerable<Btn> buttons) { return string.Join(" + ", buttons.Select(Short)); }

        public static string Long(Btn b)
        {
            return Translated(LongNames[(int)b]);
        }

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
            return s != null && (Names.TryGetValue(s, out name) || Rear.TryGetValue(s, out name)) ? name : Signal(s);
        }

        public static string Signal(string s)
        {
            if (string.IsNullOrEmpty(s)) return L.T("No button");
            var parts = Rule.Parts(s);
            if (parts.Length > 1) return string.Join(" + ", parts.Select(p => IsPad(p) ? Short(ButtonOf(p)) : Signal(p)));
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

        public static string Steps(int n) { return n == 1 ? L.T("1 step") : L.T("{0} steps", n); }

        public static string Rate(double hz) { return hz.ToString("0.#", L.Culture); }

        public static string Trigger(TriggerMode t)
        {
            return t == TriggerMode.Hold ? L.T("while held") : t == TriggerMode.Toggle ? L.T("on / off") : L.T("once per press");
        }

        public static string Action(Rule r)
        {
            if (r.Validate() != null) return L.T("rule to fix");
            if (r.Mode == RuleMode.Block) return L.T("disabled");
            if (r.Mode == RuleMode.Macro) return L.T("macro");
            var target = Sent(MacroText.ParseButtons(r.Target));
            return r.Mode == RuleMode.Turbo ? L.T("turbo {0}", target) : L.T("sends {0}", target);
        }

        public static string Detail(Rule r)
        {
            if (r.Mode == RuleMode.Block) return L.T("Disabled: the game no longer receives it");
            var words = new List<string>();
            if (r.Gesture != Gesture.Press) words.Add(r.Gesture == Gesture.Long ? L.T("long press") : L.T("double press"));
            if (r.Mode == RuleMode.Macro)
            {
                var steps = MacroText.Parse(r.Macro);
                words.Add(Steps(steps.Count));
                words.Add(Duration(steps.Sum(s => s.Ms)));
            }
            else words.Add(r.Mode == RuleMode.Turbo ? L.T("turbo {0} times per second", Rate(r.RateHz)) : L.T("other button"));
            words.Add(Trigger(r.Trigger));
            var text = string.Join(", ", words);
            return char.ToUpper(text[0]) + text.Substring(1);
        }

        public static string SimpleLimit(Rule r)
        {
            Btn b;
            var front = Rule.Parts(r.Source).Where(p => Rule.TryButton(p, out b) && !Pad.IsDirection(b)).Select(ButtonOf).ToList();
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
            if (r.Mode == RuleMode.Macro)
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
