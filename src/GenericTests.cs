using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace MoreBetter
{
    static partial class Tests
    {
        class GenericFake { public PadParts Parts; public volatile RawState Raw; public string Layout = ""; }

        static PadParts Parts(int buttons, int hats, params int[] axes) { return new PadParts { Axes = axes, Hats = hats, Buttons = Enumerable.Range(1, buttons).ToArray() }; }

        // Sticks in the middle, triggers at their lowest value.
        static RawState Resting(PadParts p, params int[] low)
        {
            var s = new RawState(p);
            for (int i = 0; i < p.Axes.Length; i++) if (low.Contains(p.Axes[i])) s.SetAxis(i, 0, 0, 255); else s.SetAxis(i, 128, 0, 255);
            return s;
        }

        // Moves what a layout calls by this name, as a hand would.
        static RawState Moved(RawState rest, PadLayout.Source from, double level)
        {
            var s = rest.Clone();
            if (from.Kind == 'b') s.Buttons |= 1UL << from.At;
            else if (from.Kind == 'h') s.Hats[from.At] = from.Part == 1 ? 0 : from.Part == 2 ? 2 : from.Part == 4 ? 4 : 6;
            else if (from.Kind == 'k') { if (from.At == PadLayout.HomeKey) s.Home = true; else s.Back = true; }
            else
            {
                double v = from.Part != 0 ? from.Part * level : from.Turned ? -level : level;
                s.SetAxis(from.At, (long)Math.Round(v < 0 ? 128 + v * 128 : 128 + v * 127), 0, 255);
            }
            return s;
        }

        static Dictionary<string, PadLayout.Source> SourcesOf(string layout)
        {
            var all = new Dictionary<string, PadLayout.Source>();
            foreach (var part in layout.Split(',')) { PadLayout.Source s; var two = part.Split(':'); if (PadLayout.Source.TryRead(two[1], out s) && !all.ContainsKey(two[0])) all[two[0]] = s; }
            return all;
        }

        // Shows a controller to the teacher, one part after the other.
        static PadTeacher Taught(PadParts parts, RawState rest, Dictionary<string, PadLayout.Source> has, out int asked)
        {
            var t = new PadTeacher(parts);
            double now = 0;
            Action<RawState, int> hold = (s, ms) => { for (int i = 0; i < ms; i += 16, now += 16) t.See(s, now); };
            hold(rest, 700);
            asked = 0;
            while (!t.Done && asked++ < 200)
            {
                PadLayout.Source from;
                int at = t.At;
                if (!has.TryGetValue(t.Target, out from)) { t.Skip(); continue; }
                bool stick = t.Target.EndsWith("y") && t.Target.Length > 1;
                for (int i = 1; i <= 4; i++) hold(Moved(rest, from, (stick ? -1 : 1) * i / 4.0), 32);
                hold(rest, 64);
                if (t.At == at) t.Skip();
            }
            return t;
        }

        static void Generics(string folder)
        {
            // The list.
            var all = PadLayouts.All.ToList();
            var whole = Parts(64, 4, Enumerable.Repeat(PadParts.Slider, 24).ToArray());
            Check(all.Count > 800 && all.Select(k => k.Key).Distinct().Count() == all.Count, all.Count + " controllers in the list");
            var bad = all.Where(k => PadLayout.Read(k.Value, whole) == null || PadLayout.Read(k.Value, whole).Text != k.Value).Select(k => k.Key).ToList();
            Check(bad.Count == 0, "each line can be read: " + string.Join(" ", bad.Take(5)));
            Check(PadLayouts.NameOf("3537:1022") == null || PadLayouts.NameOf("3537:1022").Contains("GameSir"), "the G7 Pro: " + PadLayouts.NameOf("3537:1022"));
            foreach (var wrong in new[] { "", "a", "a:", ":b0", "a:b64", "a:c1", "a:h0.3", "a:b0;b:b1", "leftx:a0~~", null }) if (PadLayout.Read(wrong, null) != null) Check(false, "refused: " + wrong);
            Check(PadLayout.Read("a:b12", Parts(12, 1, PadParts.X, PadParts.Y)) == null && PadLayout.Read("leftx:a2", Parts(12, 1, PadParts.X, PadParts.Y)) == null, "a layout about parts that aren't there is refused");

            // The same values as the other readers.
            var one = Parts(1, 0, PadParts.X, PadParts.Y);
            var plain = PadLayout.Read("leftx:a0,lefty:a1", one);
            var same = Enumerable.Range(0, 256).All(v => { var s = new RawState(one); s.SetAxis(0, v, 0, 255); s.SetAxis(1, v, 0, 255); var p = plain.Play(s); return Math.Abs(p.LX - SonyReport.Side((byte)v)) <= 1 && Math.Abs(p.LY - SonyReport.Height((byte)v)) <= 1; });
            Check(same, "sticks: the same values as a PlayStation controller");
            var state = new RawState(one);
            state.SetAxis(0, 65535, 0, 65535); state.SetAxis(1, 0, 0, 65535);
            Check(plain.Play(state).LX == 32767 && plain.Play(state).LY == 32767, "16 bits, all the way");
            state.SetAxis(0, -127, -127, 127); state.SetAxis(1, 127, -127, 127);
            Check(plain.Play(state).LX == -32768 && plain.Play(state).LY == -32767, "signed values");
            state.SetAxis(0, 900, 0, 255);
            Check(plain.Play(state).LX == 32767, "a value out of its range stops at the end");

            // The G7 Pro over Bluetooth, with messages it really sent.
            var g7 = Parts(16, 1, PadParts.X, PadParts.Y, PadParts.Gas, PadParts.Z, PadParts.Rz, PadParts.Brake);
            Func<string, RawState> says = hex =>
            {
                var r = hex.Split('-').Select(h => Convert.ToByte(h, 16)).ToArray();
                var s = new RawState(g7) { Buttons = (ulong)(r[6] | r[7] << 8) };
                s.SetAxis(0, r[1], 0, 255); s.SetAxis(1, r[2], 0, 255); s.SetAxis(2, r[8], 0, 255); s.SetAxis(3, r[3], 0, 255); s.SetAxis(4, r[4], 0, 255); s.SetAxis(5, r[9], 0, 255);
                s.Hats[0] = r[5] < 8 ? r[5] : -1;
                return s;
            };
            const string AtRest = "07-80-80-80-80-0F-00-00-00-00-00";
            bool guessed;
            var layout = PadLayouts.For("3537:FFFF", g7, says(AtRest), out guessed);
            Check(guessed, "unknown model: guessed as " + layout.Text);
            foreach (var g in new[] { layout, PadLayouts.For("3537:1022", g7, says(AtRest), out guessed) })
            {
                Check(g.Play(says(AtRest)).Held().Count == 0 && g.Play(says(AtRest)).LX == 0 && g.Play(says(AtRest)).RY == 0, "nothing at rest");
                Func<string, Btn, bool> gives = (hex, b) => g.Play(says(hex)).Held().SequenceEqual(new[] { b });
                Check(gives("07-80-80-80-80-0F-01-00-00-00-00", Btn.A) && gives("07-80-80-80-80-0F-02-00-00-00-00", Btn.B) && gives("07-80-80-80-80-0F-08-00-00-00-00", Btn.X) && gives("07-80-80-80-80-0F-10-00-00-00-00", Btn.Y), "A, B, X, Y");
                Check(gives("07-80-80-80-80-0F-40-00-00-00-00", Btn.LB) && gives("07-80-80-80-80-0F-80-00-00-00-00", Btn.RB) && gives("07-80-80-80-80-0F-00-20-00-00-00", Btn.L3) && gives("07-80-80-80-80-0F-00-40-00-00-00", Btn.R3)
                    && gives("07-80-80-80-80-0F-00-04-00-00-00", Btn.View) && gives("07-80-80-80-80-0F-00-08-00-00-00", Btn.Menu), "the others");
                Check(gives("07-80-80-80-80-00-00-00-00-00-00", Btn.Up) && gives("07-80-80-80-80-02-00-00-00-00-00", Btn.Right) && gives("07-80-80-80-80-04-00-00-00-00-00", Btn.Down) && gives("07-80-80-80-80-06-00-00-00-00-00", Btn.Left)
                    && g.Play(says("07-80-80-80-80-01-00-00-00-00-00")).Held().Count == 2, "the cross, and between two arrows");
                var half = g.Play(says("07-80-80-80-80-0F-00-02-80-00-00"));
                Check(half.RT == 128 && half.LT == 0, "right trigger: as far as the finger, " + half.RT);
                Check(g.Play(says("07-FF-00-00-FF-0F-00-00-00-00-00")).LX == 32767 && g.Play(says("07-FF-00-00-FF-0F-00-00-00-00-00")).LY == 32767 && g.Play(says("07-FF-00-00-FF-0F-00-00-00-00-00")).RX == -32768 && g.Play(says("07-FF-00-00-FF-0F-00-00-00-00-00")).RY == -32767, "sticks");
                var home = says(AtRest); home.Home = true;
                Check(g.Play(home).Held().SequenceEqual(new[] { Btn.Guide }), "the Home key is the middle button");
            }

            // Guesses.
            Func<PadParts, int[], Dictionary<string, PadLayout.Source>> guess = (p, low) => SourcesOf(PadLayouts.Guess(p, Resting(p, low)));
            Func<Dictionary<string, PadLayout.Source>, string, string> of = (m, key) => m.ContainsKey(key) ? m[key].ToString() : "-";
            var usual = guess(Parts(12, 1, PadParts.X, PadParts.Y, PadParts.Z, PadParts.Rz), None32);
            Check(of(usual, "a") == "b1" && of(usual, "x") == "b0" && of(usual, "lefttrigger") == "b6" && of(usual, "rightx") == "a2" && of(usual, "righty") == "a3" && of(usual, "guide") == "-", "12 buttons, four axes");
            var ps4 = guess(Parts(14, 1, PadParts.X, PadParts.Y, PadParts.Z, PadParts.Rx, PadParts.Ry, PadParts.Rz), new[] { PadParts.Rx, PadParts.Ry });
            Check(of(ps4, "a") == "b1" && of(ps4, "rightx") == "a2" && of(ps4, "righty") == "a5" && of(ps4, "lefttrigger") == "a3" && of(ps4, "also") == "b6", "like a PS4 one");
            var xbox = guess(Parts(10, 1, PadParts.X, PadParts.Y, PadParts.Z, PadParts.Rx, PadParts.Ry, PadParts.Rz), new[] { PadParts.Z, PadParts.Rz });
            Check(of(xbox, "a") == "b0" && of(xbox, "back") == "b6" && of(xbox, "rightx") == "a3" && of(xbox, "righty") == "a4" && of(xbox, "lefttrigger") == "a2" && of(xbox, "righttrigger") == "a5", "like an Xbox one");
            var shared = guess(Parts(10, 1, PadParts.X, PadParts.Y, PadParts.Z, PadParts.Rx, PadParts.Ry), None32);
            Check(of(shared, "lefttrigger") == "+a2" && of(shared, "righttrigger") == "-a2" && of(shared, "a") == "b0", "both triggers on one axis");
            var small = guess(Parts(8, 0, PadParts.X, PadParts.Y), None32);
            Check(of(small, "dpup") == "-" && of(small, "rightx") == "-" && of(small, "leftx") == "a0" && of(small, "start") == "-", "only what it has");
            foreach (var p in new[] { Parts(12, 1, PadParts.X, PadParts.Y, PadParts.Z, PadParts.Rz), Parts(20, 0, PadParts.X, PadParts.Y), Parts(4, 1), Parts(2, 0, PadParts.X, PadParts.Y), g7 })
                Check(p.Plays && PadLayout.Read(PadLayouts.Guess(p, Resting(p)), p) != null && PadLayout.Read(PadLayouts.Guess(p, null), p).Play(Resting(p)).Held().Count == 0, "always something to play with: " + p.Buttons.Length + " buttons, " + p.Axes.Length + " axes");
            Check(!Parts(1, 0, PadParts.X, PadParts.Y).Plays && !Parts(12, 0, PadParts.Z).Plays && !Parts(0, 0).Plays, "a thing without sticks nor cross is no controller");

            // Pedals that don't rest at zero are something else.
            var wrongRest = Resting(g7);
            layout = PadLayouts.For("0001:0001", g7, wrongRest, out guessed);
            layout.Play(wrongRest);
            Check(layout.Play(wrongRest).RT == 0, "an axis that waits in the middle is not a trigger");

            // Every controller of the list, taught by hand: the tool has to learn the same thing.
            int done = 0, parts2 = 0;
            var lost = new List<string>();
            foreach (var text in all.Select(k => k.Value).Distinct())
            {
                var has = SourcesOf(text);
                var parts = Parts(40, 4, Enumerable.Repeat(PadParts.Slider, 16).ToArray());
                var rest = Resting(parts);
                foreach (var name in new[] { "lefttrigger", "righttrigger" }) if (has.ContainsKey(name) && has[name].Kind == 'a' && has[name].Part == 0) rest.SetAxis(has[name].At, has[name].Turned ? 255 : 0, 0, 255);
                int asked;
                var learned = SourcesOf(Taught(parts, rest, has, out asked).Layout);
                foreach (var target in PadTeacher.Targets.Where(has.ContainsKey))
                {
                    parts2++;
                    if (learned.ContainsKey(target) && learned[target].ToString() == has[target].ToString()) done++;
                    else lost.Add(target + ":" + has[target] + "=" + (learned.ContainsKey(target) ? learned[target].ToString() : "-"));
                }
            }
            Check(done > parts2 * .97, "guided setup of every layout of the list: " + done + " parts of " + parts2 + " found again");
            report.Add("      not the same: " + string.Join(" ", lost.GroupBy(l => l).OrderByDescending(g => g.Count()).Take(14).Select(g => g.Key + (g.Count() > 1 ? "*" + g.Count() : ""))));

            // The teacher's manners.
            var teacher = new PadTeacher(g7);
            var quiet = says(AtRest);
            double t0 = 0;
            Action<RawState, int> wait = (s, ms) => { for (int i = 0; i < ms; i += 16, t0 += 16) teacher.See(s, t0); };
            wait(quiet, 200);
            Check(teacher.Now == PadTeacher.Says.Rest, "it first looks at rest");
            wait(quiet, 500);
            Check(teacher.Now == PadTeacher.Says.Press && teacher.Target == "a", "then asks for A");
            wait(Moved(quiet, SourcesOf("a:b0")["a"], 1), 64);
            Check(teacher.Now == PadTeacher.Says.LetGo && teacher.Target == "a", "held: let go");
            wait(quiet, 32);
            Check(teacher.Target == "b" && teacher.Now == PadTeacher.Says.Press, "let go: the next one");
            wait(Moved(quiet, SourcesOf("a:b0")["a"], 1), 64); wait(quiet, 32);
            Check(teacher.Target == "b" && teacher.Now == PadTeacher.Says.Taken && teacher.TakenBy == "a", "the same one again: said");
            wait(Moved(quiet, SourcesOf("leftx:a0")["leftx"], 1), 64); wait(quiet, 32);
            Check(teacher.Target == "b", "a stick is no answer for B");
            teacher.Previous();
            Check(teacher.Target == "a" && teacher.Layout == "", "one step back");
            wait(Moved(quiet, SourcesOf("a:b0")["a"], 1), 64); wait(quiet, 32);
            Check(teacher.Target == "b" && !teacher.Enough, "and again");
            foreach (var i in new[] { "b1", "b3", "b4", "b6", "b7" }) { wait(Moved(quiet, SourcesOf("a:" + i)["a"], 1), 64); wait(quiet, 32); }
            var both = Moved(Moved(quiet, SourcesOf("a:b8")["a"], 1), SourcesOf("a:a5")["a"], 1);
            both.SetAxis(5, 255, 0, 255);
            quiet = says(AtRest);
            wait(both, 64); wait(quiet, 32);
            Check(teacher.Target == "righttrigger" && teacher.Layout.EndsWith("lefttrigger:a5,also:b8"), "a trigger that also has a button: " + teacher.Layout);
            var finished = PadLayout.Read(teacher.Layout, g7);
            Check(!finished.Uses(9) && finished.Uses(8), "its button is not an extra one");

            // The Home key.
            Check(!HomeKeys.Keep(0x41) && !HomeKeys.Keep(0xAC), "the keys of a keyboard go through");
            HomeKeys.Note(true);
            Check(HomeKeys.Keep(0xAC) && !HomeKeys.Keep(0x41), "the one of the controller stays here");
            Thread.Sleep(400);
            Check(HomeKeys.Keep(0xAC), "as long as it is held");
            HomeKeys.Note(false);
            Check(HomeKeys.Keep(0xAC), "and when it is let go");
            Thread.Sleep(400);
            Check(!HomeKeys.Keep(0xAC), "then the keyboard has it back");
            ThreadPool.QueueUserWorkItem(x => { Thread.Sleep(8); HomeKeys.Note(true); HomeKeys.Note(false); });
            Check(HomeKeys.Keep(0xAC), "even when Windows is faster than the controller");

            // Settings.
            var c = Config.Parse("{\"Layouts\":{\"0079:0006\":\"a:b0,b:b1\",\"x\":\"a:b0\",\"0079:0007\":\"nothing\",\"0079:0008\":null}}");
            Check(c.Layouts.Count == 1 && c.Layouts["0079:0006"] == "a:b0,b:b1" && new Config().Layouts.Count == 0, "kept in the settings, without what can't be read");
            PadLayouts.Taught = c.Layouts;
            Check(PadLayouts.For("0079:0006", Parts(12, 1, PadParts.X, PadParts.Y, PadParts.Z, PadParts.Rz), null, out guessed).Text == "a:b0,b:b1" && !guessed, "what the user taught comes first");
            PadLayouts.Taught = new Dictionary<string, string>();
            var known = PadLayouts.For("0079:0006", Parts(12, 1, PadParts.X, PadParts.Y, PadParts.Z, PadParts.Rz), null, out guessed);
            Check(!guessed && known.Text.StartsWith("y:b0,b:b1,a:b2,x:b3") && known.Text.Contains("rightx:a2,righty:a3"), "then what is known: " + known.Text);
            known = PadLayouts.For("0079:181A", Parts(12, 1, PadParts.X, PadParts.Y, PadParts.Z, PadParts.Rz), null, out guessed);
            Check(PadLayout.Read("a:b0,b:b12", Parts(12, 1, PadParts.X, PadParts.Y), 2) == null && PadLayout.Read("a:b0,guide:b12", Parts(12, 1, PadParts.X, PadParts.Y), 2).Text == "a:b0", "a lesser button may be missing, not one of the four");
            Check(!guessed && PadLayouts.NameOf("0079:181A") == "Venom PS4 Arcade Joystick", "and the list: " + known.Text);

            // What the rest of the tool thinks of one.
            var info = new PadInfo { Slot = HidPads.FirstSlot, Vid = 0x0079, Pid = 0x0006, Called = "PS3/PC Gamepad" };
            Check(info.IsGeneric && !info.UsesSlot && !info.IsReadHere && info.LooksSony && info.Shape == PadShape.PlayStation && info.Name == "PS3/PC Gamepad" && !info.CanLeave && !info.InStandardMode, "described: " + info.Name);
            var g7Info = new PadInfo { Slot = HidPads.FirstSlot, Vid = Models.GameSir, Pid = 0x1022, Wireless = true, Unit = @"BTHENUM\{00001124-0000-1000-8000-00805F9B34FB}_VID&00023537_PID&1022\7&1&0&001122334455_C00000000" };
            Check(g7Info.IsGeneric && g7Info.CanLeave && !g7Info.InStandardMode && !DirectGyro.Fits(g7Info) && g7Info.Shape == PadShape.Xbox && g7Info.Name.Contains("G7 Pro"), "the G7 Pro over Bluetooth: " + g7Info.Name);
            Check(!new PadInfo { Slot = 0, Vid = 0x1234, Pid = 1 }.IsGeneric && !new PadInfo { Slot = HidPads.FirstSlot, Vid = Models.Sony, Pid = 0x05C4 }.IsGeneric && !new PadInfo { Slot = KeyPad.Slot }.IsGeneric, "the others are not");
            Check(new PadInfo { Slot = HidPads.FirstSlot, Vid = 0x1234, Pid = 1 }.Name == "Controller", "one without any name");
        }
        static readonly int[] None32 = new int[0];

        static void TeachWindow(string folder)
        {
            var work = Path.Combine(folder, "teach");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Directory.CreateDirectory(work);
            var first = new Config { HideRealController = false };
            first.Save(Path.Combine(work, "config.json"));
            Motion.Force = false;
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var pads = new FakePads { Present = false };
            FakeOut game = null;
            var services = new SafeServices(work) { Pads = pads, HidHide = new FakeHidHide(), CanHide = () => true, HasBus = () => true, NewPad = kind => game = new FakeOut { Kind = kind } };
            var w = OpenWindow(services);
            var root = (FrameworkElement)w.Content;
            var rows = Find<StackPanel>(root, "PadRows");
            var here = Find<Button>(root, "TeachHere");
            Func<string, TextBlock> text = x => (TextBlock)w.TeachPage.Root.FindName(x);
            Func<string, Button> button = x => (Button)w.TeachPage.Root.FindName(x);
            Func<Config> saved = () => Config.Load(Path.Combine(work, "config.json"));
            Func<string> name = () => Find<TextBlock>(root, "PadText").Text;
            Check(!here.IsVisible && pads.Lessons > 0, "no controller: nothing to show");

            // One that nobody knows.
            var parts = Parts(12, 1, PadParts.X, PadParts.Y, PadParts.Z, PadParts.Rz);
            var quiet = Resting(parts);
            var fake = new GenericFake { Parts = parts, Raw = quiet, Layout = PadLayouts.Guess(parts, quiet) };
            lock (pads.Generic) pads.Generic[4] = fake;
            var mine = Other(4, 0x1234, 0x5678);
            mine.Called = "USB Gamepad"; mine.Guessed = true; mine.SendsKeys = true;
            Plug(pads, mine);
            Check(WaitFor(() => w.ToastMessage.StartsWith("New controller. If a button"), 6000), "plugged in: the tool says that it guessed its buttons");
            Check(here.IsVisible && name() == "USB Gamepad", "and offers to be shown: " + name());
            Shoot(w, Path.Combine(folder, "1-new.png"));
            Check(saved().Pads.Single().GuessTold && !saved().Pads.Single().Off, "said once");
            Check(services.HomeFilters == 0, "stopped: the keyboard is left alone");
            var ignored = w.StartAsync();
            Check(WaitFor(() => !w.Busy && game != null && w.StatusSummary.StartsWith("Active"), 8000), "started");
            Check(WaitFor(() => services.HomeFilters == 1), "started: its Home button no longer opens the browser");
            lock (pads.Held) pads.Held[4] = With(Btn.A);
            Check(WaitFor(() => game.Last.IsDown(Btn.A)), "simple mode: the game gets a whole controller, not only the rules");
            lock (pads.Held) pads.Held[4] = new Pad();
            Shoot(w, Path.Combine(folder, "2-active.png"));

            Click(Find<RadioButton>(root, "TabControllers"));
            Pump(400);
            var line = All<Button>((DependencyObject)rows.Children[0]).ToList();
            Check(line.Count == 2 && line.Any(b => (string)b.Content == "Show its buttons"), "also on its line");
            Shoot(w, Path.Combine(folder, "3-row.png"));

            // The whole setup, by hand.
            Click(here);
            Check(WaitFor(() => w.TeachOpen && text("Order").Text == "Put the controller down"), "open: " + text("Order").Text);
            Check(WaitFor(() => text("Order").Text == "Press A" && text("Which").Text == "1 of 21"), "then: " + text("Order").Text + ", " + text("Which").Text);
            Pump(200);
            Shoot(w, Path.Combine(folder, "4-ask.png"));
            var has = SourcesOf("a:b2,b:b1,x:b3,y:b0,leftshoulder:b4,rightshoulder:b5,lefttrigger:b6,righttrigger:b7,back:b8,start:b9,dpup:h0.1,dpdown:h0.4,dpleft:h0.8,dpright:h0.2,leftstick:b10,rightstick:b11,leftx:a0,lefty:a1,rightx:a3,righty:a2");
            Action<string> press = x => { fake.Raw = Moved(quiet, has[x], x.EndsWith("y") && x.Length > 1 ? -1 : 1); Pump(70); };
            Action release = () => { fake.Raw = quiet; Pump(70); };
            game.Clear();
            press("a");
            Check(text("Order").Text == "Now let go", "held: " + text("Order").Text);
            release();
            Check(text("Order").Text == "Press B" && text("Why").Text.Length > 10, "let go: " + text("Order").Text);
            press("a"); release();
            Check(text("Why").Text.StartsWith("You already gave this one: A"), "the same one: " + text("Why").Text);
            Shoot(w, Path.Combine(folder, "5-taken.png"));
            Click(button("Previous"));
            Pump(60);
            Check(text("Order").Text == "Press A", "one step back");
            foreach (var asks in PadTeacher.Targets)
            {
                if (asks == "leftx") Shoot(w, Path.Combine(folder, "6-stick.png"));
                if (!has.ContainsKey(asks)) { Click(button("Skip")); Pump(60); continue; }
                press(asks); release();
            }
            Check(w.TeachPage.Trying && button("KeepIt").IsEnabled && button("KeepIt").IsVisible, "all of them: now try");
            Check(game.Presses(Btn.A) == 0 && game.Presses(Btn.B) == 0, "the game got nothing meanwhile");
            fake.Raw = Moved(Moved(quiet, has["a"], 1), has["righty"], -1);
            Pump(200);
            Check(((GamepadView)w.TeachPage.Root.FindName("Tried")).LightOf(Btn.A) == 1, "the drawing follows");
            Shoot(w, Path.Combine(folder, "7-try.png"));
            fake.Raw = quiet;
            int lessons = pads.Lessons;
            Click(button("KeepIt"));
            Check(WaitFor(() => !w.TeachOpen && w.ToastMessage.StartsWith("Buttons kept")) && pads.Lessons > lessons, "kept: " + w.ToastMessage);
            Check(saved().Layouts.Count == 1 && saved().Layouts["1234:5678"].StartsWith("a:b2,b:b1,x:b3,y:b0") && saved().Layouts["1234:5678"].Contains("rightx:a3,righty:a2"), saved().Layouts["1234:5678"]);
            mine.Guessed = false;
            Check(WaitFor(() => !here.IsVisible), "no longer offered");
            Click(All<Button>((DependencyObject)rows.Children[0]).First(b => (string)b.Content == "Show its buttons"));
            Check(WaitFor(() => w.TeachOpen && button("Forget").IsVisible), "again from its line: can be forgotten");
            Click(button("Forget"));
            Check(WaitFor(() => !w.TeachOpen) && saved().Layouts.Count == 0, "forgotten");

            // Unplugged in the middle, and what depends on the kind of controller.
            Click(All<Button>((DependencyObject)rows.Children[0]).First(b => (string)b.Content == "Show its buttons"));
            Pump(200);
            Unplug(pads, 4);
            lock (pads.Generic) pads.Generic.Clear();
            Check(WaitFor(() => !w.TeachOpen && w.ToastMessage.StartsWith("The controller left"), 5000), "unplugged: " + w.ToastMessage);
            Check(WaitFor(() => services.HomeFilters == 1), "one filter in all");
            Pump(500);
            lock (pads.Generic) pads.Generic[4] = fake;
            Plug(pads, mine);
            Pump(1200);
            Click(Find<Button>(root, "OpenTest"));
            Pump(300);
            Check(w.TestOpen && !((FrameworkElement)w.TestPage.Root.FindName("Shakes")).IsVisible && ((FrameworkElement)w.TestPage.Root.FindName("NoShake")).IsVisible, "test page: no vibration, and why");
            Shoot(w, Path.Combine(folder, "8-test.png"));
            Click((Button)w.TestPage.Root.FindName("Back"));
            Click(Find<Button>(root, "TestVibration"));
            Check(WaitFor(() => w.ToastMessage.StartsWith("The tool can't make this controller vibrate")), "vibration: " + w.ToastMessage);
            Check(w.Report().Contains("known: ") && w.Report().Contains("buttons 12, hats 1"), "the report says how it is read");

            // A stick to fly with is not taken for a controller.
            var fly = Other(5, 0x044F, 0xB10A);
            fly.Called = "T.16000M"; fly.Guessed = fly.IsJoystick = true;
            lock (pads.Generic) pads.Generic[5] = new GenericFake { Parts = Parts(16, 1, PadParts.X, PadParts.Y, PadParts.Rz, PadParts.Slider), Raw = Resting(Parts(16, 1, PadParts.X, PadParts.Y, PadParts.Rz, PadParts.Slider)) };
            Plug(pads, fly);
            Check(WaitFor(() => w.SeatCount == 2) && saved().Pads.All(p => p.Id != "044F:B10A" || p.Off), "a joystick is left alone until it is shown");
            Click(All<RadioButton>(Find<StackPanel>(root, "PadTabs")).Last());
            Check(WaitFor(() => w.ToastMessage.StartsWith("New controller: show the tool its buttons once"), 5000), "and the tool says how: " + w.ToastMessage);
            Unplug(pads, 5);
            Pump(1200);

            // The G7 Pro over Bluetooth.
            Unplug(pads, 4);
            Pump(600);
            var g7 = Other(4, Models.GameSir, 0x1022);
            g7.Wireless = true;
            Plug(pads, g7);
            Check(WaitFor(() => name().StartsWith("GameSir G7 Pro"), 6000), "G7 Pro over Bluetooth: " + name());
            Pump(300);
            Check(!here.IsVisible && Find<TextBlock>(root, "RearHelp").Text.StartsWith("Over Bluetooth, this controller only sends its rear buttons once"), "its rear buttons: " + Find<TextBlock>(root, "RearHelp").Text);
            Shoot(w, Path.Combine(folder, "9-g7.png"));

            string cut = "";
            w.Width = w.MinWidth; w.Height = w.MinHeight;
            foreach (var l in L.All)
            {
                w.SetLanguage(l.Key);
                Click(Find<RadioButton>(root, "TabControllers"));
                Pump(300);
                cut += Said(l.Key, Cut((FrameworkElement)w.Content));
                Click(All<Button>((DependencyObject)rows.Children[0]).ElementAt(1));
                Pump(900);
                for (int i = 0; i < PadTeacher.Targets.Length; i++)
                {
                    cut += Said(l.Key, Cut(w.TeachPage.Root));
                    if (i == 0) Shoot(w, Path.Combine(folder, "10-" + l.Key + ".png"));
                    if (i < 4) { fake.Raw = Moved(quiet, SourcesOf("a:b" + i)["a"], 1); Pump(50); fake.Raw = quiet; Pump(50); }
                    else { Click(button("Skip")); Pump(30); }
                }
                Pump(100);
                cut += Said(l.Key, Cut(w.TeachPage.Root));
                Shoot(w, Path.Combine(folder, "11-" + l.Key + ".png"));
                Click(button("Back"));
            }
            Check(cut.Length == 0, "nothing cut in any language " + cut);
            Check(L.Missing.Count == 0, "every text is translated: " + string.Join(" | ", L.Missing.Take(40)));
            w.Close();
            Pump(200);
        }
        static string Said(string language, string cut) { return cut.Length > 0 ? language + ": " + cut + " " : ""; }

        // The controllers that this PC has now, only listened to.
        static void GenericLive(int seconds)
        {
            using (var pads = new HidPads())
            {
                var touched = new HashSet<string>();
                pads.Touched += (slot, held) => { lock (touched) touched.UnionWith(held); };
                Until(() => pads.List().Any(p => p.IsGeneric));
                var seen = pads.List().Where(p => p.IsGeneric).ToList();
                Check(seen.Count > 0, "found: " + string.Join(", ", seen.Select(p => p.Name + " (" + p.Id + ")")));
                foreach (var p in seen)
                {
                    var parts = pads.PartsOf(p.Slot);
                    report.Add("      " + p.Name + ": slot " + p.Slot + ", Bluetooth " + p.Wireless + ", guessed " + p.Guessed + ", joystick " + p.IsJoystick + ", keys " + p.SendsKeys + ", can leave " + p.CanLeave + ", unit " + p.Unit.Length);
                    report.Add("      axes " + string.Join(" ", parts.Axes.Select(a => a.ToString("X5"))) + ", hats " + parts.Hats + ", buttons " + string.Join(" ", parts.Buttons));
                    report.Add("      layout " + pads.LayoutOf(p.Slot));
                }
                var most = new Dictionary<int, HashSet<Btn>>();
                int from = Environment.TickCount;
                while (seconds > 0 && Environment.TickCount - from < seconds * 1000)
                {
                    foreach (var p in seen)
                    {
                        Pad now;
                        if (!pads.TryRead(p.Slot, out now)) continue;
                        HashSet<Btn> held;
                        if (!most.TryGetValue(p.Slot, out held)) most[p.Slot] = held = new HashSet<Btn>();
                        held.UnionWith(now.Held());
                    }
                    Thread.Sleep(4);
                }
                foreach (var p in seen)
                {
                    Pad now;
                    Check(pads.TryRead(p.Slot, out now), p.Name + " at rest: " + now.LX + " " + now.LY + " " + now.RX + " " + now.RY + " " + now.LT + " " + now.RT + ", held during the test: " + (most.ContainsKey(p.Slot) ? string.Join(" ", most[p.Slot]) : ""));
                }
                if (seen.Count > 0) report.Add("      " + Math.Round(pads.BeatOf(seen[0].Slot).Rate) + " messages per second, extra buttons: " + string.Join(" ", touched));
            }
        }
    }
}
