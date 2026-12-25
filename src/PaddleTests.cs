using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace MoreBetter
{
    static partial class Tests
    {
        class FakeEars : IEars
        {
            public PadInfo Pad;
            public ICollection<string> Sides;
            public volatile bool Started, Disposed;
            public event Action<string, byte[]> Heard;
            public void Start() { Started = true; }
            public void Dispose() { Disposed = true; }
            public void Say(string side, params byte[] report) { if (Started && !Disposed && Heard != null) Heard(side, report); }
        }

        // A controller that talks every 8 ms: a counter, a trembling stick, a still stick, a hat, then its buttons.
        class Talker
        {
            public readonly PaddleFinder Finder;
            public double Now;
            public byte Low, High, Stick = 128, Hat = 8, Twin;
            public Btn[] Pads = new Btn[0];
            public bool OnlyChanges;
            byte count;
            byte[] last = new byte[0];
            readonly Random random = new Random(5);

            public Talker(params string[] taken) { Finder = new PaddleFinder(0, taken); }

            public void Run(double ms)
            {
                for (double end = Now + ms; Now < end; Now += 8)
                {
                    count++;
                    var own = new byte[] { 6, count, (byte)(127 + random.Next(3)), Stick, Hat, Low, High, 0 };
                    if (OnlyChanges) { own[1] = own[2] = 0; }
                    if (!OnlyChanges || !own.SequenceEqual(last)) Finder.Hear(Now, "MI_01&COL04", own);
                    last = own;
                    int buttons = Pads.Aggregate(0, (v, b) => v | 1 << (int)b);
                    // A second side that repeats a button next to a counter.
                    if (!OnlyChanges) Finder.Hear(Now, "MI_02", new byte[] { 4, (byte)(count & 15 | Twin) });
                    if (!OnlyChanges) Finder.Hear(Now, "IG", new byte[] { 0, 128, 128, (byte)buttons, (byte)(buttons >> 8) });
                    Finder.See(Now, With(Pads));
                    Finder.Tick(Now);
                }
            }

            public void Twice(Action press, Action release) { for (int i = 0; i < 2; i++) { press(); Run(110); release(); Run(160); } Run(400); }
        }

        static void Paddles(string folder)
        {
            Finding();
            PaddleWindow(folder);
            SameButton(folder);
            KnownPaddles(folder);
            NamesOfAProfile(folder);
        }

        // Settings of 6.2, where a name was the same in all the profiles.
        static void NamesOfAProfile(string folder)
        {
            const string old = "{\"Names\":{\"KEY:97\":\"Loot\",\"KEY:100\":\"Slide\",\"KEY:105\":\"Unused\"},\"Current\":1,\"Profiles\":[{\"Name\":\"First\",\"Rules\":[{\"Source\":\"KEY:97\",\"Target\":\"X\"},{\"Source\":\"PAD:A+KEY:100\",\"Target\":\"B\"}]},{\"Name\":\"Second\",\"Rules\":[{\"Source\":\"PAD:RT\",\"Target\":\"A\"}]},{\"Name\":\"Third\",\"Rules\":[{\"Source\":\"KEY:97\",\"Target\":\"Y\"}]}]}";
            var read = Config.Parse(old);
            Func<Profile, string> names = p => string.Join(",", p.Names.Select(n => n.Key + "=" + n.Value));
            Check(names(read.Profiles[0]) == "KEY:97=Loot,KEY:100=Slide" && names(read.Profiles[1]) == "KEY:105=Unused" && names(read.Profiles[2]) == "KEY:97=Loot" && read.Names == null, "names of before: each one goes to the profiles that use it");
            Check(names(Config.Parse(read.ToText()).Profiles[0]) == names(read.Profiles[0]) && names(Config.Import(new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(read.Profiles[0])).Single()) == names(read.Profiles[0]) && names(read.Profiles[0].Clone()) == names(read.Profiles[0]), "they follow the profile: saved, shared, duplicated");

            foreach (var product in new[] { Models.TarantulaPro, 0x6700 })
            {
                bool tells = product == Models.TarantulaPro;
                var work = Path.Combine(folder, "names-" + product.ToString("x"));
                if (Directory.Exists(work)) Directory.Delete(work, true);
                Directory.CreateDirectory(work);
                read = Config.Parse(old.Replace("\"KEY:105\":\"Unused\"", "\"KEY:98\":\"\""));
                read.Current = 0;
                read.Save(Path.Combine(work, "config.json"));
                var w = OpenWindow(new SafeServices(work) { Pads = new FakePads { Product = product }, HidHide = new FakeHidHide(), CanHide = () => true, HasBus = () => true, FrontProcess = () => 1, ProcessName = id => "other" });
                var root = (FrameworkElement)w.Content;
                Func<string> chips = () => string.Join(",", Find<Panel>(root, "RearList").Children.Cast<Border>().Select(b => ((TextBlock)b.Child).Text));
                string first = tells ? "Loot,R4" : "Loot,Slide", second = tells ? "L4,R4" : "L4,R5";
                Check(WaitFor(() => chips() == first, 3000), product.ToString("x") + ", first profile: " + chips());
                Shoot(w, Path.Combine(folder, "6-" + product.ToString("x") + "-first.png"));
                w.SwitchProfile(w.Config.Profiles[1], null);
                Check(WaitFor(() => chips() == second, 1000), "second profile, nothing left of the first: " + chips());
                Shoot(w, Path.Combine(folder, "6-" + product.ToString("x") + "-second.png"));
                w.NewRule("KEY:97");
                w.Editor.Pick(Btn.B);
                Find<TextBox>(w.Editor.Root, "NameBox").Text = "Jump";
                w.Editor.Save();
                Check(WaitFor(() => !w.EditorOpen) && chips().Contains("Jump") && !chips().Contains("Loot"), "same button, another name here: " + chips());
                w.SwitchProfile(w.Config.Profiles[0], null);
                Check(chips() == first && Config.Load(Path.Combine(work, "config.json")).Profiles[1].Names["KEY:97"] == "Jump", "back to the first one: its own names " + chips());
                w.Close();
                Pump(50);
            }
        }

        // Rules made with one controller, played with another one.
        static void SameButton(string folder)
        {
            const string left = "BIT:MI_01&COL04:6:13:0", right = "BIT:MI_01&COL04:6:13:1";
            Func<string, string, Rule> rule = (source, target) => new Rule { Source = source, Mode = RuleMode.Remap, Target = target };
            Func<RearMap, Rule[], string, string> play = (m, rules, pressed) => MacroText.Join(new Engine(rules, null, new RearLinks(m, rules)).Tick(0, new Pad(), pressed.Split(' ')).Held());
            var paddles = Models.KnownRear;
            var usual = RearMap.Names.Zip(RearMap.UsualKeys, (n, k) => new { n, k }).ToDictionary(x => x.n, x => x.k);
            var tarantula = new RearMap(paddles, new[] { new Dictionary<string, string>() });
            var g7 = new RearMap(usual, new[] { paddles });
            var old = new[] { rule("KEY:97", "X"), rule("KEY:98+PAD:A", "Y"), rule("KEY:100", "B") };
            Check(play(tarantula, old, left) == "X" && play(tarantula, old, right) == "" && play(tarantula, old, "KEY:97") == "X", "a rule made on L4 of the G7 Pro plays with L4 of the Tarantula Pro");
            Check(tarantula.Here("KEY:100") == null && tarantula.NameAway("KEY:100") == "R5" && tarantula.NameAway(left) == null, "a button that it doesn't have is only named");
            Check(play(g7, new[] { rule(left, "X") }, "KEY:97") == "X" && play(g7, new[] { rule(left, "X") }, "KEY:98") == "", "and the other way round");
            var both = new[] { rule("KEY:97", "X"), rule(left, "Y") };
            Check(play(tarantula, both, left) == "Y" && play(g7, both, "KEY:97") == "X", "one rule for each: each controller plays its own");
            both[1].Enabled = false;
            Check(play(tarantula, both, left) == "X", "its own turned off: the other one is used");
            var third = new RearMap(new Dictionary<string, string> { { "L4", "KEY:98" }, { "R4", "KEY:97" } }, new[] { paddles, usual });
            Check(play(third, new[] { rule("KEY:97", "X") }, "KEY:97") == "X" && play(third, new[] { rule("KEY:97", "X") }, "KEY:98") == "" && play(third, new[] { rule(left, "X") }, "KEY:98") == "X", "the keys of a controller keep the meaning they were taught with");
            var unclear = new RearMap(paddles, new[] { new Dictionary<string, string> { { "L4", "KEY:120" } }, new Dictionary<string, string> { { "R4", "KEY:120" } } });
            Check(unclear.Here("KEY:120") == null, "a key that means two things on two controllers is left alone");
            var held = new Rule { Source = "PAD:A", While = "KEY:97", Mode = RuleMode.Remap, Target = "Y" };
            var e = new Engine(new[] { held }, null, new RearLinks(tarantula, new[] { held }));
            Check(MacroText.Join(e.Tick(0, With(Btn.A), new[] { left }).Held()) == "Y", "also as the button to hold");
            var links = new RearLinks(tarantula, new Rule[0], new[] { "KEY:97" });
            Check(links.Kept(left) == "KEY:97" && links.Mine("KEY:97") == left && links.Kept(rule(left + "+PAD:LB", "A")).Source == "KEY:97+PAD:LB" && links.Kept(right) == right, "a profile keeps writing a button in the same way");

            // The other profile must be left when the button that brought it is let go.
            var second = new Profile { Name = "Aim", Rules = { rule(left, "Y"), rule("PAD:B", "X") } };
            var main = new Profile { Name = "Main", Rules = { new Rule { Source = "KEY:97", Mode = RuleMode.Action, Action = Act.Hold, Argument = "Aim" } } };
            var down = new HashSet<string>();
            var layered = new FakePads();
            FakeOut made = null;
            using (var host = new Host(main, layered, () => { lock (down) return down.ToArray(); }, () => made = new FakeOut(), false, null, new[] { main, second }))
            {
                host.SetProfile(main, null, tarantula);
                lock (down) down.Add(left);
                Check(WaitFor(() => host.Layer == second), "another profile while L4 is held");
                layered.Now = With(Btn.B);
                Check(WaitFor(() => made.Last.SameAs(With(Btn.X))), "its rules play, not the one of the same L4");
                lock (down) down.Clear();
                Check(WaitFor(() => host.Layer == null), "and it is left when L4 is let go");
            }
        }

        // A Tarantula Pro on its cable, with messages of a real one.
        static void KnownPaddles(string folder)
        {
            const string side = "MI_01&COL04", rest = "061a0a03787e7a820000000000004000d706870ff5013afdaa013e00", left = "061a0a03787e7a820000000000014000d706870ff5013afdaa013e00", right = "061a0a03787e7a820000000000024000d706870ff5013afdaa013e00";
            var work = Path.Combine(folder, "tarantula");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            var pads = new FakePads { Product = Models.TarantulaPro };
            var outs = new List<FakeOut>();
            var services = new SafeServices(work) { Pads = pads, HidHide = new FakeHidHide(), CanHide = () => true, HasBus = () => true, FrontProcess = () => 1, ProcessName = id => "other", NewPad = kind => { var o = new FakeOut { Kind = kind }; outs.Add(o); return o; } };
            var w = OpenWindow(services);
            var root = (FrameworkElement)w.Content;
            Action<string> say = hex => { var r = new byte[64]; for (int i = 0; i < hex.Length / 2; i++) r[i] = Convert.ToByte(hex.Substring(2 * i, 2), 16); services.Ears.Last().Say(side, r); Pump(40); };
            Check(WaitFor(() => services.Ears.Count == 1 && services.Ears[0].Started, 2000) && services.Ears[0].Sides.Single() == side && w.Learning == null, "Tarantula Pro on its cable: read at once, nothing asked");
            Check(Labels.Source("BIT:" + side + ":6:13:0") == "L4" && Labels.Source("BIT:" + side + ":6:13:1") == "R4" && Find<Panel>(root, "RearList").Children.Count == 2, "its two paddles are there by themselves");
            Shoot(w, Path.Combine(folder, "4-tarantula.png"));
            w.Config.Profile.Rules.Add(new Rule { Source = "BIT:" + side + ":6:13:0", Mode = RuleMode.Remap, Target = "X" });
            w.Config.Profile.Rules.Add(new Rule { Source = "BIT:" + side + ":6:13:1", Mode = RuleMode.Remap, Target = "B" });
            w.SwitchProfile(w.Config.Profile, null);
            w.StartAsync().Wait(1);
            WaitFor(() => !w.Busy && outs.Count == 1);
            say(rest); say(left);
            Check(outs[0].Last.SameAs(With(Btn.X)), "left paddle: its rule");
            say(right);
            Check(outs[0].Last.SameAs(With(Btn.B)), "right paddle: its own");
            say(rest);
            Check(outs[0].Last.SameAs(new Pad()), "let go: nothing left");

            var p = w.Config.Profile;
            p.Rules.Clear();
            p.Rules.Add(new Rule { Source = "KEY:97", Mode = RuleMode.Remap, Target = "Y" });
            p.Rules.Add(new Rule { Source = "KEY:100", Mode = RuleMode.Remap, Target = "A" });
            p.Names["KEY:97"] = "Loot";
            w.SwitchProfile(p, null);
            say(left);
            Check(outs[0].Last.SameAs(With(Btn.Y)), "a rule made with the L4 of another controller plays with its L4");
            say(rest);
            Func<string> chips = () => string.Join(",", All<TextBlock>(Find<Panel>(root, "RearList")).Select(x => x.Text));
            var cards = All<TextBlock>(Find<StackPanel>(root, "RuleList")).Select(x => x.Text).ToList();
            Check(chips().Split(',').OrderBy(x => x).SequenceEqual(new[] { "Loot", "R4" }), "a single L4 is shown, with its name: " + chips());
            Check(cards.Contains("Loot") && cards.Contains("This controller has no R5."), "a rule on a button that it doesn't have says so");
            Check(w.Map.ActionOf("L4").Contains("Y"), "the controller view shows it: " + w.Map.ActionOf("L4"));
            w.OpenFor("BIT:" + side + ":6:13:0");
            Pump(50);
            var ed = w.Editor.Root;
            Check(Find<TextBox>(ed, "NameBox").Text == "Loot" && Find<TextBlock>(ed, "SourceName").Text == "Loot" && All<System.Windows.Controls.Primitives.ToggleButton>(Find<Panel>(ed, "RearChoices")).Any(b => b.IsChecked == true) , "its L4 opens that rule");
            Shoot(w, Path.Combine(folder, "6-same-button.png"));
            Find<TextBox>(ed, "NameBox").Text = "Loot fast";
            Click(Find<Button>(ed, "Save"));
            Pump(50);
            Check(w.Rules.Count == 2 && w.Rules[0].Source == "KEY:97" && p.Names.Count == 1 && p.Names["KEY:97"] == "Loot fast", "saved from this controller: still the same rule for the other one");
            Click(Find<RadioButton>(root, "ViewList"));
            Pump(50);
            Shoot(w, Path.Combine(folder, "7-list.png"));
            p.Rules.Clear();
            p.Names.Clear();
            p.Rules.Add(new Rule { Source = "BIT:" + side + ":6:13:1", Mode = RuleMode.Remap, Target = "B" });
            w.SwitchProfile(p, null);
            w.StopAsync().Wait(1);
            WaitFor(() => !w.Busy);

            pads.Present = false;
            WaitFor(() => services.Ears.All(x => x.Disposed), 2000);
            var fake = new PadInfo { Slot = HidPads.FirstSlot, Vid = Models.Sony, Pid = Models.DualShock4, Wireless = true, Poses = true };
            lock (pads.Others) pads.Others.Add(fake);
            var help = Find<TextBlock>(root, "RearHelp");
            Check(WaitFor(() => help.Text.StartsWith("Over Bluetooth"), 3000) && help.IsVisible && !Find<Button>(root, "DetectRear").IsVisible, "the same one over Bluetooth, disguised as a PS4 one: the cable is advised");
            Check(Labels.Source("BIT:" + side + ":6:13:1") == "R4", "its rules keep the names of the paddles");
            Shoot(w, Path.Combine(folder, "5-bluetooth.png"));
            lock (pads.Others) { pads.Others.Clear(); pads.Others.Add(new PadInfo { Slot = HidPads.FirstSlot, Vid = Models.Sony, Pid = Models.DualShock4, Wireless = true }); }
            Check(WaitFor(() => !Find<FrameworkElement>(root, "RearBox").IsVisible, 3000), "a real PS4 controller: nothing about paddles");
            w.SetLanguage(L.French);
            Pump(50);
            Check(L.Missing.Count == 0, "no missing translation " + string.Join(" / ", L.Missing));
            w.SetLanguage(L.English);
            w.Close();
            Pump(50);
        }

        static void Finding()
        {
            var s = BitSignal.Read("BIT:MI_02:4:9:3");
            Check(s != null && s.ToString() == "BIT:MI_02:4:9:3" && s.IsDown(new byte[] { 4, 0, 0, 0, 0, 0, 0, 0, 0, 8 }) && !s.IsDown(new byte[] { 4, 8 }) && BitSignal.Read("BIT:IG:0:3:1:0").IsDown(new byte[] { 0, 0, 0, 0xFD }) && BitSignal.Read("KEY:97") == null && BitSignal.Read("BIT:IG:0:3:9") == null, "one bit of a message, as text and back");
            Check(Ears.NameOf(@"HID\VID_3537&PID_1050&MI_01&COL04\8&2") == "MI_01&COL04" && Ears.NameOf(@"HID\VID_3537&PID_1050&MI_00&IG_01\8&2") == "IG" && Ears.NameOf(@"HID\VID_0F0D&PID_0063\7&1") == "HID" && Ears.NameOf(@"HID\VID_0F0D&PID_0063&COL02\7&1") == "COL02", "sides of a controller named the same on every port");
            Check(Rule.Parts("BIT:MI_01&COL04:6:14:0+PAD:A").Length == 2, "usable in a combination");

            var t = new Talker();
            t.Run(1300);
            Check(t.Finder.Now == PaddleFinder.Step.Press, "listens first, to know what moves by itself");
            t.Twice(() => t.High = 4, () => t.High = 0);
            Check(t.Finder.Now == PaddleFinder.Step.Found && t.Finder.Signal == "BIT:MI_01&COL04:6:6:2", "a paddle with its own bit: " + t.Finder.Signal);
            t.Finder.Again(t.Now);
            t.Twice(() => t.High = 4, () => t.High = 0);
            Check(t.Finder.Now == PaddleFinder.Step.Press, "the same one again is not another button");
            t.Twice(() => t.Low = 128, () => t.Low = 0);
            Check(t.Finder.Now == PaddleFinder.Step.Found && t.Finder.Signal == "BIT:MI_01&COL04:6:5:7", "the next one: " + t.Finder.Signal);

            t = new Talker();
            t.Run(1300);
            t.Twice(() => { t.High = 1; t.Pads = new[] { Btn.A }; }, () => { t.High = 0; t.Pads = new Btn[0]; });
            Check(t.Finder.Now == PaddleFinder.Step.Compare && t.Finder.Copied == Btn.A, "a paddle that also sends A: the real A is asked");
            t.Twice(() => t.Pads = new[] { Btn.A }, () => t.Pads = new Btn[0]);
            Check(t.Finder.Now == PaddleFinder.Step.Found && t.Finder.Signal == "BIT:MI_01&COL04:6:6:0", "what the real A doesn't move is the paddle: " + t.Finder.Signal);

            t = new Talker();
            t.Run(1300);
            Action press = () => { t.Low = 2; t.Pads = new[] { Btn.B }; }, release = () => { t.Low = 0; t.Pads = new Btn[0]; };
            t.Twice(press, release);
            if (t.Finder.Now == PaddleFinder.Step.Compare) t.Twice(press, release);
            Check(t.Finder.Now == PaddleFinder.Step.Copy && t.Finder.Copied == Btn.B, "a paddle that is only a copy of B: said, never invented");

            t = new Talker();
            t.Run(1300);
            Action tremble = () => { for (int i = 0; i < 2; i++) { t.Stick = 129; t.Run(40); t.Stick = 128; t.Run(40); } };
            tremble();
            t.Twice(() => t.Pads = new[] { Btn.B }, () => t.Pads = new Btn[0]);
            if (t.Finder.Now == PaddleFinder.Step.Compare) t.Twice(() => t.Pads = new[] { Btn.B }, () => t.Pads = new Btn[0]);
            Check(t.Finder.Now == PaddleFinder.Step.Copy, "a stick that trembles meanwhile is not taken for the paddle");

            t = new Talker();
            t.Run(1300);
            tremble();
            t.Twice(() => t.High = 32, () => t.High = 0);
            Check(t.Finder.Now == PaddleFinder.Step.Repeat, "two things moved: asked again, to be sure");
            t.Twice(() => t.High = 32, () => t.High = 0);
            Check(t.Finder.Now == PaddleFinder.Step.Found && t.Finder.Signal == "BIT:MI_01&COL04:6:6:5", "only the paddle moved both times: " + t.Finder.Signal);

            t = new Talker();
            t.Run(1300);
            t.Twice(() => { t.High = 1; t.Twin = 64; }, () => t.High = t.Twin = 0);
            Check(t.Finder.Now == PaddleFinder.Step.Found && t.Finder.Signal == "BIT:MI_01&COL04:6:6:0", "sent on two sides at once: found the first time");
            t.Finder.Again(t.Now);
            t.Twice(() => { t.High = 1; t.Twin = 64; }, () => t.High = t.Twin = 0);
            Check(t.Finder.Now == PaddleFinder.Step.Press, "and its other side is not taken for the next paddle");
            t.Twice(() => t.Twin = 128, () => t.Twin = 0);
            Check(t.Finder.Now == PaddleFinder.Step.Found && t.Finder.Signal == "BIT:MI_02:4:1:7", "a button that shares its byte with a counter: " + t.Finder.Signal);

            t = new Talker();
            t.Run(1300);
            for (int i = 0; i < 2; i++) { t.High = 1; t.Run(100); t.High = 0; t.Run(160); }
            while (t.Finder.Now != PaddleFinder.Step.Found && t.Now < 9000) t.Run(8);
            t.Finder.Again(t.Now);
            t.Twice(() => t.High = 2, () => t.High = 0);
            Check(t.Finder.Now == PaddleFinder.Step.Found && t.Finder.Signal == "BIT:MI_01&COL04:6:6:1", "the next paddle pressed at once is not missed");

            t = new Talker();
            t.Run(1300);
            t.High = 1; t.Run(20);
            t.Finder.Again(t.Now);
            t.Run(90); t.High = 0; t.Run(160);
            t.Twice(() => t.High = 1, () => t.High = 0);
            Check(t.Finder.Now == PaddleFinder.Step.Press, "a paddle known by its key is not found a second time by its bit");
            t.Twice(() => t.High = 2, () => t.High = 0);
            Check(t.Finder.Signal == "BIT:MI_01&COL04:6:6:1", "the next paddle is");

            t = new Talker();
            t.Run(1300);
            t.Twice(() => t.Stick = 150, () => t.Stick = 128);
            t.Twice(() => t.Low = 3, () => t.Low = 0);
            t.High = 1; t.Run(100); t.High = 0; t.Run(500);
            Check(t.Finder.Now == PaddleFinder.Step.Press, "a stick, two bits at once or a single press prove nothing");
            t.Run(16000);
            Check(t.Finder.Now == PaddleFinder.Step.Nothing, "nothing comes: it gives up after a while");

            t = new Talker();
            t.Run(1300);
            t.Pads = new[] { Btn.A }; t.Run(100); t.Pads = new Btn[0]; t.Run(300);
            t.Twice(() => t.High = 2, () => t.High = 0);
            Check(t.Finder.Now == PaddleFinder.Step.Found && t.Finder.Signal == "BIT:MI_01&COL04:6:6:1", "an ordinary button pressed once before doesn't stop the search: " + t.Finder.Signal);

            t = new Talker("BIT:MI_01&COL04:6:6:3", "KEY:98");
            t.Run(1300);
            t.Twice(() => t.High = 8, () => t.High = 0);
            Check(t.Finder.Now == PaddleFinder.Step.Press, "a paddle known from before is not proposed again");
            t.High = 64; t.Run(100); t.High = 0; t.Run(100);
            t.Twice(() => t.High = 16, () => t.High = 0);
            Check(t.Finder.Now == PaddleFinder.Step.Found && t.Finder.Signal == "BIT:MI_01&COL04:6:6:4", "one wrong press before doesn't matter: " + t.Finder.Signal);

            t = new Talker { OnlyChanges = true };
            t.Run(1300);
            t.Twice(() => t.High = 16, () => t.High = 0);
            Check(t.Finder.Now == PaddleFinder.Step.Found && t.Finder.Signal == "BIT:MI_01&COL04:6:6:4", "a controller that only speaks when something changes");
            t = new Talker { Low = 255 };
            t.Run(1300);
            t.Twice(() => t.Low = 254, () => t.Low = 255);
            Check(t.Finder.Signal == "BIT:MI_01&COL04:6:5:0:0", "a bit that goes down with the button");
        }

        static void PaddleWindow(string folder)
        {
            var work = Path.Combine(folder, "app");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Directory.CreateDirectory(work);
            var path = Path.Combine(work, "config.json");
            Motion.Force = false;
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var pads = new FakePads { Vid = 0x0F0D, Product = 0x0063 };
            var outs = new List<FakeOut>();
            var services = new SafeServices(work) { Pads = pads, HidHide = new FakeHidHide(), CanHide = () => true, HasBus = () => true, FrontProcess = () => 1, ProcessName = id => "other", NewPad = kind => { var o = new FakeOut { Kind = kind }; outs.Add(o); return o; } };
            var w = OpenWindow(services);
            var root = (FrameworkElement)w.Content;
            Check(Find<FrameworkElement>(root, "RearBox").IsVisible && Find<TextBlock>(root, "RearHelp").Text.StartsWith("Paddles") && services.Ears.Count == 0, "a controller nobody knows: detection offered, nothing read before");
            Click(Find<Button>(root, "DetectRear"));
            Pump(80);
            Check(w.Learning == "L4" && w.ToastMessage.StartsWith("Let go") && services.Ears.Count == 1 && services.Ears[0].Started && services.Ears[0].Sides == null, "every side of the controller is read");
            var ears = services.Ears[0];
            byte count = 0;
            Action<byte, int> say = (buttons, ms) => { for (int i = 0; i < ms; i += 20) { ears.Say("MI_02", 4, ++count, 0, buttons, 0); Pump(15); } };
            Action<Func<bool>> rest = until => { for (int i = 0; i < 250 && !until(); i++) say(0, 20); };
            rest(() => w.ToastMessage.StartsWith("Press"));
            Check(w.ToastMessage == "Press L4 twice.", "then the button is asked: " + w.ToastMessage);
            Shoot(w, Path.Combine(folder, "1-ask.png"));
            Action<byte> twice = b => { var asked = w.Learning; say(b, 120); say(0, 160); say(b, 120); rest(() => w.Learning != asked); };
            twice(1);
            Check(w.Learning == "R4" && w.ToastMessage == "Press R4 twice.", "found: the next one is asked: " + w.ToastMessage);
            twice(2);
            Check(w.Learning == "L5" && (string)Find<Button>(root, "ToastAction").Content == "Finish", "and the next");
            Click(Find<Button>(root, "ToastAction"));
            Check(w.Learning == null && WaitFor(() => ears.Disposed, 1000), "only two paddles: finished, no longer read");
            var saved = Config.Load(path).Pads.Single();
            Check(saved.Id == "0F0D:0063" && saved.Rear["L4"] == "BIT:MI_02:4:3:0" && saved.Rear["R4"] == "BIT:MI_02:4:3:1", "remembered for this controller: " + string.Join(", ", saved.Rear.Select(x => x.Key + "=" + x.Value)));
            Check(WaitFor(() => services.Ears.Count == 2 && services.Ears[1].Started, 2000) && services.Ears[1].Sides.Single() == "MI_02", "from now on, only the side that matters is read");
            ears = services.Ears[1];

            w.Config.Profile.Rules.Add(new Rule { Source = "BIT:MI_02:4:3:0", Mode = RuleMode.Remap, Target = "X" });
            w.SwitchProfile(w.Config.Profile, null);
            Check(Labels.Source("BIT:MI_02:4:3:0") == "L4", "the rule says L4");
            w.StartAsync().Wait(1);
            WaitFor(() => !w.Busy && outs.Count == 1);
            say(1, 100);
            Check(outs[0].Last.SameAs(With(Btn.X)), "the paddle plays its rule");
            Shoot(w, Path.Combine(folder, "2-known.png"));
            say(0, 60);
            Check(outs[0].Last.SameAs(new Pad()), "and stops with it");

            Click(Find<Button>(root, "AddRear"));
            Pump(80);
            Check(w.Learning == "B1", "one more button, anywhere on the controller");
            ears = services.Ears.Last();
            Action<int> both = ms => { for (int i = 0; i < ms; i += 20) { ears.Say("MI_02", 4, ++count, 0, 0, 0); Pump(15); } };
            for (int i = 0; i < 250 && w.ToastMessage.StartsWith("Let go"); i++) both(20);
            for (int i = 0; i < 12 && w.Learning != null; i++) { if (i % 4 < 2) pads.Now = With(Btn.B); both(120); pads.Now = new Pad(); both(200); }
            Check(w.Learning == null && w.ToastMessage.StartsWith("This button sends B"), "a copy of B is said plainly: " + w.ToastMessage);
            Shoot(w, Path.Combine(folder, "3-copy.png"));
            Check(WaitFor(() => services.Ears.Last() != ears && services.Ears.Last().Started && ears.Disposed, 2000), "the known paddles are read again");
            Check(outs[0].Last.SameAs(new Pad()), "nothing sent to the game meanwhile");
            pads.Present = false;
            Check(WaitFor(() => services.Ears.All(x => x.Disposed), 2000), "unplugged: nothing is read any more");
            w.SetLanguage(L.French);
            Pump(50);
            Check(L.Missing.Count == 0, "no missing translation " + string.Join(" / ", L.Missing));
            w.SetLanguage(L.English);
            w.StopAsync().Wait(1);
            WaitFor(() => !w.Busy);
            w.Close();
            Pump(50);
        }
    }
}
