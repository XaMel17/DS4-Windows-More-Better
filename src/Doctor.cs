using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace MoreBetter
{
    // Look: it works, with something to know. Idle: nothing can be said yet.
    enum Sign { Good, Bad, Look, Idle }
    enum Repair { None, Install, Use, Start, Again, Hide, Replug, NewRule, GiveRule, RuleOn, Detect }

    sealed class Finding
    {
        public string Title, Text;
        public Sign Sign;
        public Repair Repair;
        public string Button { get { return Doctor.Label(Repair); } }
    }

    // What the window knows, all at once. The diagnosis only depends on this.
    sealed class Facts
    {
        public bool Bus, HidHide, BusWaits, HideWaits;
        public bool Found, Off, Keys, Phone, Wireless, Unseen, Several;
        public bool Whole; // the tool makes a whole controller from it, even in simple mode
        public string Name = "", Special = ""; // Special: why some of its buttons can't be seen, or nothing
        public bool Running, Busy;
        public string Problem;
        public bool Made, WantsSimple, NoPad;
        public PadKind Kind;
        // Asked to HidHide: null when it can't find the controller.
        public bool Asked, Replugged, CanCycle;
        public bool? Covered;
        public string Profile = "";
        public int Rules, On;
        public List<string> Rivals = new List<string>();
        public bool Simple { get { return WantsSimple || !HidHide || HideWaits; } }
    }

    // The last button pressed, and what became of it.
    sealed class PressFacts
    {
        public string Signal; // null: nothing was pressed
        public Rule Rule;     // the one it starts, or could start
        public bool Fired, Late, Running, Simple;
        public string Special = "";
    }

    static class Doctor
    {
        public static string Label(Repair r)
        {
            switch (r)
            {
                case Repair.Install: return L.T("Install");
                case Repair.Use: return L.T("Use it");
                case Repair.Start: return L.T("Start");
                case Repair.Again: return L.T("Restart it");
                case Repair.Hide: return L.T("Hide it");
                case Repair.Replug: return L.T("Do it for me");
                case Repair.NewRule: return L.T("New rule");
                case Repair.GiveRule: return L.T("Give it a rule");
                case Repair.RuleOn: return L.T("Turn it on");
                case Repair.Detect: return L.T("Detect");
                default: return "";
            }
        }

        // In the order of the way: what comes first is what to repair first.
        public static List<Finding> Look(Facts f)
        {
            return new List<Finding> { Drivers(f), Controller(f), Tool(f), Made(f), Hidden(f), Others(f), Rules(f) };
        }

        static Finding Say(string title, Sign sign, string text, Repair repair = Repair.None) { return new Finding { Title = title, Sign = sign, Text = text, Repair = repair }; }

        static Finding Drivers(Facts f)
        {
            var title = L.T("Drivers");
            var waits = string.Join(" + ", new[] { f.BusWaits ? "ViGEmBus" : "", f.HideWaits ? "HidHide" : "" }.Where(n => n.Length > 0));
            if (waits.Length > 0) return Say(title, Sign.Bad, L.T("Restart Windows to finish installing {0}.", waits));
            if (!f.Bus) return Say(title, Sign.Bad, L.T("ViGEmBus is missing: it creates the virtual controller that games see."), Repair.Install);
            if (!f.HidHide) return f.WantsSimple ? Say(title, Sign.Good, L.T("ViGEmBus is installed. Simple mode doesn't need HidHide.")) : Say(title, Sign.Bad, L.T("HidHide is missing: without it, games also see your real controller."), Repair.Install);
            return Say(title, Sign.Good, L.T("ViGEmBus and HidHide are installed."));
        }

        static Finding Controller(Facts f)
        {
            var title = L.T("Controller");
            if (!f.Found) return Say(title, Sign.Bad, L.T("The PC sees no controller. Try another cable or another USB port. Over Bluetooth, connect it again in the settings of Windows."));
            if (f.Off) return Say(title, Sign.Bad, L.T("{0} is there, but the tool was told to leave it alone.", f.Name), Repair.Use);
            var text = f.Keys ? L.T("The keyboard and the mouse.") : f.Phone ? L.T("{0}, over Wi-Fi.", f.Name) : f.Wireless ? L.T("{0}, over Bluetooth.", f.Name) : L.T("{0}, with its cable.", f.Name);
            if (f.Several) text += " " + L.T("Another one? Choose it at the top of the window.");
            return f.Special.Length > 0 ? Say(title, Sign.Look, text + "\n" + f.Special) : Say(title, Sign.Good, text);
        }

        static Finding Tool(Facts f)
        {
            var title = L.T("Started");
            if (f.Busy) return Say(title, Sign.Idle, L.T("One moment"));
            if (f.Running) return Say(title, Sign.Good, L.T("The tool is running."));
            return Say(title, Sign.Bad, f.Problem != null ? L.T("The tool stopped: {0}", f.Problem) : L.T("The tool is stopped: your settings do nothing."), f.Found && !f.Off && f.Bus && !f.BusWaits ? Repair.Start : Repair.None);
        }

        static Finding Made(Facts f)
        {
            var title = L.T("Controller seen by games");
            if (!f.Running) return Say(title, Sign.Idle, L.T("It is made when you click Start."));
            if (!f.Made) return Say(title, Sign.Bad, L.T("It was not made."), Repair.Again);
            if (f.NoPad) return Say(title, Sign.Look, L.T("This profile only sends the keyboard and the mouse: games see a controller that does nothing. The switch is in the Triggers tab."));
            var kind = Labels.NameOf(f.Kind);
            return Say(title, Sign.Good, f.Simple && !f.Whole ? L.T("Games see an extra {0} controller, that only sends your rules.", kind) : L.T("Games see the {0} controller made by the tool.", kind));
        }

        static Finding Hidden(Facts f)
        {
            var title = L.T("Real controller hidden");
            if (f.Found && f.Unseen) return Say(title, Sign.Good, L.T("Games can't see this one by themselves: there is nothing to hide."));
            if (f.Simple && f.Whole) return Say(title, Sign.Look, L.T("Simple mode: some games also read the real one. If each press counts twice, hide it."), f.HidHide && !f.HideWaits ? Repair.Hide : Repair.None);
            if (f.Simple) return Say(title, Sign.Look, L.T("Simple mode: games keep the real controller. The settings of the sticks, triggers and vibration do nothing, and a button with a rule also sends itself."), f.HidHide && !f.HideWaits ? Repair.Hide : Repair.None);
            if (!f.Running) return Say(title, Sign.Idle, L.T("It is hidden when you click Start."));
            if (!f.Asked || !f.Found) return Say(title, Sign.Idle, L.T("One moment"));
            if (f.Covered == null) return Say(title, Sign.Bad, L.T("HidHide can't find it. Unplug the controller, then plug it back in."));
            if (f.Covered == false) return Say(title, Sign.Bad, L.T("Games still see it, next to the one made by the tool."), Repair.Again);
            if (!f.Replugged) return Say(title, Sign.Bad, f.Wireless ? L.T("A game that was already open still has it, and receives everything twice. Turn the controller off, then on again.") : L.T("A game that was already open still has it, and receives everything twice. Unplug the controller, then plug it back in."), f.CanCycle ? Repair.Replug : Repair.None);
            return Say(title, Sign.Good, L.T("Games only see the one made by the tool."));
        }

        static Finding Others(Facts f)
        {
            var title = L.T("Other programs");
            return f.Rivals.Count == 0 ? Say(title, Sign.Good, L.T("None of the known ones that also change controllers is open.")) : Say(title, Sign.Look, L.T("{0} also changes controllers: close it while you play.", string.Join(", ", f.Rivals)));
        }

        static Finding Rules(Facts f)
        {
            var title = L.T("Rules");
            if (f.Rules == 0) return Say(title, Sign.Look, L.T("The profile “{0}” has none: every button does what it usually does.", f.Profile), Repair.NewRule);
            if (f.On == 0) return Say(title, Sign.Bad, L.T("Those of the profile “{0}” are all turned off.", f.Profile), Repair.RuleOn);
            return Say(title, Sign.Good, L.T("Profile “{0}”: {1} of {2} turned on.", f.Profile, f.On, f.Rules));
        }

        public static Finding Press(PressFacts p)
        {
            if (p.Signal == null) return Say(L.T("Press the button that does nothing in your game."), Sign.Idle, p.Special.Length > 0 ? p.Special : L.T("If nothing changes here, the PC doesn't receive it. For a paddle or a rear button, click Detect."), p.Special.Length > 0 ? Repair.None : Repair.Detect);
            var name = Labels.Source(p.Signal);
            var title = L.T("{0} reaches the tool.", name);
            var r = p.Rule;
            if (r == null) return Say(title, Sign.Look, L.T("No rule uses it: the game receives it as it is."), Repair.GiveRule);
            if (!r.Enabled) return Say(title, Sign.Bad, L.T("Its rule is turned off."), Repair.RuleOn);
            if (!p.Running) return Say(title, Sign.Bad, L.T("It has a rule, but the tool is stopped."), Repair.Start);
            if (p.Fired)
            {
                var limit = p.Simple ? Labels.SimpleLimit(r) : null;
                return Say(title, limit != null ? Sign.Look : Sign.Good, L.T("Its rule plays: {0}.", Labels.Action(r)) + "\n" + (limit ?? L.T("Your game receives it. If it doesn't react, look at the controls chosen in the game.")));
            }
            if (!p.Late) return Say(title, Sign.Idle, L.T("One moment"));
            if (Rule.Parts(r.Source).Length > 1 || r.While.Length > 0) return Say(title, Sign.Look, L.T("Its rule needs all of these at the same time: {0}.", string.Join(" + ", Rule.Parts(r.Source).Concat(Rule.Parts(r.While)).Select(Labels.Source))));
            if (r.Gesture == Gesture.Long) return Say(title, Sign.Look, L.T("Its rule waits for a long press: hold it for a third of a second."));
            if (r.Gesture == Gesture.Double) return Say(title, Sign.Look, L.T("Its rule waits for two quick presses."));
            return Say(title, Sign.Bad, L.T("Its rule doesn't play."), Repair.Again);
        }

        // Known to change controllers too, by the name of their process.
        static readonly Dictionary<string, string> Known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "DS4Windows", "DS4Windows" }, { "reWASDUI", "reWASD" }, { "reWASDEngine", "reWASD" }, { "JoyToKey", "JoyToKey" }, { "Xpadder", "Xpadder" }, { "antimicrox", "AntiMicroX" }, { "antimicro", "AntiMicro" },
            { "x360ce", "x360ce" }, { "BetterJoy", "BetterJoy" }, { "BetterJoyForCemu", "BetterJoy" }, { "JoyShockMapper", "JoyShockMapper" }, { "InputMapper", "InputMapper" }, { "DSX", "DSX" }, { "ControllerCompanion", "Controller Companion" }, { "GameSir Nexus", "GameSir Nexus" }
        };

        public static List<string> Rivals(IEnumerable<string> processes)
        {
            string name;
            return processes.Select(p => Known.TryGetValue(p, out name) ? name : null).Where(n => n != null).Distinct().OrderBy(n => n).ToList();
        }

        public static List<string> ReadRivals()
        {
            var names = new List<string>();
            foreach (var p in Process.GetProcesses()) using (p) names.Add(p.ProcessName);
            return Rivals(names);
        }
    }

    // A question already written on the page of the project. The one who asks reads it, then sends it.
    static class Ticket
    {
        public const string Page = "https://github.com/XaMel17/DS4-Windows-More-Better/issues/new";
        // GitHub first asks to sign in, and writes the address inside another one on the way: it nearly doubles.
        const int MostAddress = 4500, MostTitle = 90;

        public static string Title(string words, IEnumerable<Finding> all, string controller)
        {
            var said = (words ?? "").Trim().Split('\n')[0].Trim();
            var wrong = all.FirstOrDefault(f => f.Sign == Sign.Bad);
            var text = said.Length > 0 ? said : wrong != null ? wrong.Title + ": " + wrong.Text.Split('\n')[0] : "It doesn't work with " + (controller.Length > 0 ? controller : "my controller");
            return text.Length <= MostTitle ? text : text.Substring(0, MostTitle - 1).TrimEnd() + "…";
        }

        public static string Body(string words, IEnumerable<Finding> all, string report)
        {
            var said = (words ?? "").Trim();
            var b = new StringBuilder();
            b.Append("**What happens**\n\n").Append(said.Length > 0 ? said : "(what should happen, and what happens instead)").Append("\n\n**What the tool checked**\n\n");
            foreach (var f in all) b.Append(f.Sign == Sign.Good ? "- OK: " : f.Sign == Sign.Bad ? "- **WRONG**: " : f.Sign == Sign.Look ? "- NOTE: " : "- not known: ").Append(f.Title).Append(". ").Append(f.Text.Replace("\n", " ")).Append('\n');
            return b.Append("\n**Report**\n\n```\n").Append(report.Replace("\r\n", "\n").Replace("```", "'''")).Append("\n```\n").ToString();
        }

        static string Write(string text) { return Uri.EscapeDataString(text).Replace("%20", "+"); }

        static string Start(string title) { return Page + "?title=" + Write(title) + "&body="; }
        public static bool Fits(string title, string body) { return Start(title).Length + Write(body).Length <= MostAddress; }

        // The end of the report is left out when there is too much for an address.
        public static string Address(string title, string body)
        {
            var start = Start(title);
            if (Fits(title, body)) return start + Write(body);
            const string end = "\n(cut)\n```\n";
            int low = 0, high = body.Length;
            while (low < high)
            {
                int half = (low + high + 1) / 2;
                if (start.Length + Write(Cut(body, half) + end).Length <= MostAddress) low = half; else high = half - 1;
            }
            return start + Write(Cut(body, low) + end);
        }

        // Never in the middle of a character made of two.
        static string Cut(string text, int length) { return text.Substring(0, length > 0 && char.IsHighSurrogate(text[length - 1]) ? length - 1 : length); }

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int AssocQueryString(int flags, int what, string of, string verb, StringBuilder found, ref int length);

        // Windows only passes short addresses to the browser. A long one is given to the browser itself.
        public static void Open(string address)
        {
            const int Protocol = 0x1000, Command = 1, Short = 2000;
            int length = 2048;
            var command = new StringBuilder(length);
            if (address.Length > Short && AssocQueryString(Protocol, Command, "https", "open", command, ref length) == 0)
            {
                string program, rest;
                if (Split(command.ToString(), address, out program, out rest)) { using (Process.Start(new ProcessStartInfo(program, rest) { UseShellExecute = false })) { } return; }
            }
            using (Process.Start(address)) { }
        }

        // "C:\...\brave.exe" --single-argument %1
        internal static bool Split(string command, string address, out string program, out string rest)
        {
            program = rest = "";
            command = command.Trim();
            int end = command.StartsWith("\"") ? command.IndexOf('"', 1) : command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase) + 3;
            if (end < 4 || !command.Contains("%1")) return false;
            program = command.Substring(0, end + 1).Trim('"');
            rest = command.Substring(end + 1).Trim().Replace("%1", address);
            return program.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
        }
    }
}
