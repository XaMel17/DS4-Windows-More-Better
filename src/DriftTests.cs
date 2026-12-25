using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Path = System.IO.Path;

namespace MoreBetter
{
    static partial class Tests
    {
        // A stick with its faults, and the thumb that does what the tool asks for.
        sealed class WornStick
        {
            // Where it rests, how far it stops from there depending on the last push, trembling, corners of the gate, and a side that stays short.
            public double X, Y, Sticky, Noise, Corners, ShortBy, ShortAt;
            // Turns in a second.
            public double Speed = .7;
            // Counts the pushes that the thumb brings back halfway instead of letting go.
            public int Clumsy;

            readonly Random chance;
            double handX, handY, stopX, stopY, since, angle;
            bool held;
            public WornStick(int seed) { chance = new Random(seed); }

            double Noisy() { return Noise * (chance.NextDouble() + chance.NextDouble() + chance.NextDouble() - 1.5) / 1.5; }

            public void Hold(double x, double y) { handX = x; handY = y; held = true; }

            public void LetGo()
            {
                if (!held) return;
                held = false;
                since = 0;
                double far = Math.Sqrt(handX * handX + handY * handY), some = Sticky * (.6 + .4 * chance.NextDouble());
                stopX = far == 0 ? 0 : handX / far * some;
                stopY = far == 0 ? 0 : handY / far * some;
                if (Clumsy > 0) { Clumsy--; stopX = stopX * 0 + handX * 16; stopY = stopY * 0 + handY * 16; }
            }

            public void Read(double ms, out double x, out double y)
            {
                since += ms;
                double back = held ? 1 : Math.Exp(-since / 14), a = handX * back, b = handY * back, tilt = Math.Sqrt(a * a + b * b), turn = Math.Atan2(b, a);
                double reach = 100 * (1 + Corners * Math.Abs(Math.Sin(2 * turn))) * (1 - ShortBy * Math.Max(0, Math.Cos(turn - ShortAt)));
                x = a * reach + (held ? 0 : stopX * (1 - back)) + X + Noisy();
                y = b * reach + (held ? 0 : stopY * (1 - back)) + Y + Noisy();
                x = Math.Max(-100, Math.Min(100, x));
                y = Math.Max(-100, Math.Min(100, y));
            }

            double at, pushFrom = -1;

            // One moment of the thumb.
            public void Obey(DriftTest t, double ms)
            {
                at += ms;
                if (t.Now == DriftTest.Step.Turn) { angle += ms / 1000 * Speed * 2 * Math.PI; Hold(Math.Cos(angle), Math.Sin(angle)); return; }
                if (t.Now != DriftTest.Step.Flick || t.Says == DriftTest.Ask.Wait) { LetGo(); pushFrom = -1; return; }
                if (pushFrom < 0) pushFrom = at + 120;
                double part = Math.Min(1, (at - pushFrom) / 60), side = Math.Max(0, t.Next) * Math.PI / 4;
                if (part <= 0) return;
                if (at - pushFrom > 200) { LetGo(); if (at - pushFrom > 260) pushFrom = -1; return; }
                Hold(Math.Cos(side) * part, Math.Sin(side) * part);
            }
        }

        static DriftTest Measured(WornStick s, out double ms)
        {
            var t = new DriftTest();
            for (ms = 0; ms < 120000 && t.Now != DriftTest.Step.Done; ms += 16) { double x, y; s.Obey(t, 16); s.Read(16, out x, out y); t.See(ms, x, y); }
            return t;
        }

        static short Raw(double percent) { return (short)Math.Round(Math.Max(-100, Math.Min(100, percent)) * 327.67); }

        // What the game gets after many pushes: the worst value at rest, and the weakest one at the edge.
        static void Afterwards(WornStick s, StickWear w, out double rest, out double edge, out double step)
        {
            var chance = new Random(5);
            double kx = 0, ky = 0, x, y;
            rest = 0; edge = 1000; step = 0;
            for (int i = 0; i < 300; i++)
            {
                double side = chance.NextDouble() * 2 * Math.PI, last = -1;
                for (int j = 0; j <= 120; j++)
                {
                    double part = Math.Min(1, j / 100.0);
                    s.Hold(Math.Cos(side) * part, Math.Sin(side) * part);
                    s.Read(4, out x, out y);
                    short a = Raw(x), b = Raw(y);
                    w.Fix(ref a, ref b, ref kx, ref ky);
                    double now = StickSettings.Tilt(a, b) * 100;
                    if (last >= 0) step = Math.Max(step, now - last);
                    last = now;
                }
                edge = Math.Min(edge, last);
                s.LetGo();
                for (int j = 0; j < 60; j++)
                {
                    s.Read(4, out x, out y);
                    short a = Raw(x), b = Raw(y);
                    w.Fix(ref a, ref b, ref kx, ref ky);
                    if (j > 35) rest = Math.Max(rest, StickSettings.Tilt(a, b) * 100);
                }
            }
        }

        static void DriftMath()
        {
            var sticks = new Dictionary<string, Func<int, WornStick>>
            {
                { "new", n => new WornStick(n) { X = 1, Y = -.8, Sticky = .8, Noise = .3 } },
                { "new, square corners", n => new WornStick(n) { X = 2, Sticky = 1, Noise = .3, Corners = .15 } },
                { "off to the left", n => new WornStick(n) { X = -14, Y = 3, Sticky = 1.5, Noise = .4 } },
                { "sticky", n => new WornStick(n) { X = 4, Y = 5, Sticky = 7, Noise = .4 } },
                { "trembling", n => new WornStick(n) { X = 6, Y = -6, Sticky = 2, Noise = 3.5 } },
                { "short to the right", n => new WornStick(n) { X = -5, Sticky = 2, Noise = .4, ShortBy = .3 } },
                { "very worn", n => new WornStick(n) { X = 25, Y = 18, Sticky = 6, Noise = 2, ShortBy = .15, ShortAt = 2 } }
            };
            foreach (var s in sticks)
            {
                double worstRest = 0, worstEdge = 1000, worstMs = 0, worstStep = 0, zone = 0;
                bool done = true;
                for (int seed = 1; seed <= 12; seed++)
                {
                    double ms, rest, edge, step;
                    var t = Measured(s.Value(seed), out ms);
                    done &= t.Now == DriftTest.Step.Done && !t.TooWorn && t.Result().IsValid();
                    if (!done) { report.Add("      " + s.Key + " seed " + seed + ": " + t.Now + " " + t.TooWorn + " rest " + t.Result().Rest + " reach " + t.Result().Reach.Min()); break; }
                    Afterwards(s.Value(seed + 100), t.Result(), out rest, out edge, out step);
                    worstRest = Math.Max(worstRest, rest); worstEdge = Math.Min(worstEdge, edge); worstMs = Math.Max(worstMs, ms); worstStep = Math.Max(worstStep, step); zone = Math.Max(zone, t.Result().Rest);
                }
                Check(done && worstRest == 0 && worstEdge >= 99, "worn stick, " + s.Key + ": nothing at rest (" + worstRest.ToString("0.0") + "), everything at the edge (" + worstEdge.ToString("0.0") + "), dead zone " + zone.ToString("0.0") + ", biggest step " + worstStep.ToString("0.0") + ", " + Math.Round(worstMs / 1000) + " s");
            }

            double took;
            var clumsy = new WornStick(3) { X = 5, Sticky = 1.5, Noise = .4, Clumsy = 1 };
            var c = Measured(clumsy, out took);
            Check(c.Now == DriftTest.Step.Done && c.Result().Rest < 5, "one push brought back by the thumb is asked for again: dead zone " + c.Result().Rest);
            var fast = Measured(new WornStick(4) { X = 5, Noise = .3, Speed = 3 }, out took);
            Check(fast.Now == DriftTest.Step.Done && !fast.TooWorn, "turned too fast: it only takes longer");
            var slower = new DriftTest();
            var hurried = new WornStick(4) { Speed = 3 };
            bool told = false;
            for (double ms = 0; ms < 60000 && slower.Now != DriftTest.Step.Done; ms += 16) { double x, y; hurried.Obey(slower, 16); hurried.Read(16, out x, out y); slower.See(ms, x, y); told |= slower.Says == DriftTest.Ask.Slower; }
            Check(told, "and the tool says so");
            var broken = new DriftTest();
            for (double ms = 0; ms < 20000 && broken.Now != DriftTest.Step.Done; ms += 16) broken.See(ms, 80, 20);
            Check(broken.Now == DriftTest.Step.Done && broken.TooWorn, "stick that stays far to one side: said to be too worn");
            var random = new WornStick(5) { X = 40, Y = 10, Sticky = 25, Noise = 8 };
            var hopeless = Measured(random, out took);
            Check(hopeless.TooWorn || hopeless.Now != DriftTest.Step.Done, "stick that stops anywhere: no correction pretended");

            // One that never moves, and one touched during the first step.
            var still = new DriftTest();
            for (double ms = 0; ms < 5000; ms += 16) still.See(ms, 3, 0);
            Check(still.Now == DriftTest.Step.Flick && still.Says == DriftTest.Ask.Push && still.Next == 2, "waits for the first push, upwards");
            var early = new DriftTest();
            for (double ms = 0; ms < 2000; ms += 16) early.See(ms, 90, 0);
            Check(early.Now == DriftTest.Step.Rest && early.Says == DriftTest.Ask.Leave, "held stick: asks to let go first");

            double radius;
            var circle = DriftTest.Circle(new[] { new DriftTest.Spot { X = 0, Y = 0 }, new DriftTest.Spot { X = 4, Y = 0 }, new DriftTest.Spot { X = 2, Y = 2 }, new DriftTest.Spot { X = 2, Y = -1 } }, out radius);
            Check(Math.Abs(circle.X - 2) < .01 && Math.Abs(circle.Y) < .01 && Math.Abs(radius - 2) < .01, "smallest circle around the stops");

            // The memory: each controller finds its own correction again.
            Func<string, string, bool, double, StickWear> wear = (model, unit, right, x) => new StickWear { Model = model, Id = model, Unit = unit, Right = right, X = x, Rest = 2, Reach = Enumerable.Repeat(100.0, StickWear.Sides).ToArray() };
            var xbox = new PadInfo { Vid = Models.Microsoft, Pid = 0x0B12 };
            var g7 = new PadInfo { Vid = Models.GameSir, Pid = 0x090B };
            var g7Advanced = new PadInfo { Vid = Models.GameSir, Pid = 0x6700 };
            var one = wear(xbox.Model, "aaaa", false, 5);
            var two = wear(xbox.Model, "bbbb", false, 9);
            var all = new[] { one, two, wear(xbox.Model, "aaaa", true, 7) };
            Check(StickWear.For(all, xbox, "aaaa", false) == one && StickWear.For(all, xbox, "bbbb", false) == two && StickWear.For(all, xbox, "aaaa", true).X == 7, "two controllers of the same model: each one its correction");
            Check(StickWear.For(all, xbox, "cccc", false) == null && StickWear.For(all, xbox, "bbbb", true) == null, "a third one gets none");
            Check(StickWear.For(all, xbox, null, false) == null && StickWear.For(all, xbox, "", false) == null, "none either while nothing tells them apart");
            var mine = wear(g7.Model, "1234", false, 5);
            mine.Id = g7.Id;
            Check(StickWear.For(new[] { mine }, g7Advanced, "", false) == mine && StickWear.For(new[] { mine }, g7, "1234", false) == mine && StickWear.For(new[] { mine }, g7, "9999", false) == null, "G7 Pro: found again in its other mode, never given to another one");
            var plain = wear(xbox.Model, "", false, 3);
            Check(StickWear.For(new[] { plain }, xbox, "", false) == plain && StickWear.For(new[] { plain }, xbox, "", true) == null, "controller without a number: known by its model");

            var kept = Config.Parse(new Config { Worn = new List<StickWear> { one, new StickWear { Model = "bad", X = double.NaN }, null, new StickWear() } }.ToText());
            Check(kept.Worn.Count == 1 && kept.Worn[0].Unit == "aaaa" && kept.Worn[0].X == 5 && kept.Worn[0].Reach.Length == StickWear.Sides, "kept in the settings, wrong ones left out");

            Check(DeviceTree.OwnNumber(@"USB\VID_3537&PID_090B\30394D3830343A31") == "30394D3830343A31" && DeviceTree.OwnNumber(@"USB\VID_3537&PID_6700\6&1A2B3C&0&2") == "" && DeviceTree.OwnNumber(@"USB\VID_045E&PID_028E\01") == "", "number of a USB controller, or only its place");
            Check(DeviceTree.OwnNumber(@"BTHENUM\{00001124-0000-1000-8000-00805f9b34fb}_VID&0002057e_PID&2006\7&d022d0&0&0011223344AA_C00000000") == "0011223344AA", "number of a Joy-Con");
            Check(DeviceTree.OwnNumber(@"BTHLEDEVICE\{00001812-0000-1000-8000-00805F9B34FB}_DEV_VID&02045E_PID&0B13_REV&0509_0011223344BB\9&1&0&0010") == "0011223344BB", "number of an Xbox controller over Bluetooth");
            Check(DeviceTree.OwnNumber(@"HID\VID_045E&PID_02FF&IG_00\8&1&0&0000") == "" && DeviceTree.OwnNumber(null) == "", "nothing made up for the others");
            Check(DeviceTree.Code("0011223344AA").Length == 8 && !DeviceTree.Code("0011223344AA").Contains("AA") && DeviceTree.Code("0011223344AA") != DeviceTree.Code("0011223344AB") && DeviceTree.Code("") == "", "only a code made from it is written down");
        }

        static void Drift(string folder)
        {
            var work = Path.Combine(folder, "app");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            var path = Path.Combine(work, "config.json");
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Motion.Force = false;
            var pads = new FakePads { Vid = Models.Microsoft, Product = 0x0B12 };
            pads.Units[0] = "mine";
            var outs = new List<FakeOut>();
            Func<SafeServices> make = () => new SafeServices(work) { Pads = pads, HidHide = new FakeHidHide(), CanHide = () => true, HasBus = () => true, FrontProcess = () => 1, ProcessName = id => "other", NewPad = kind => { var x = new FakeOut { Kind = kind }; outs.Add(x); return x; } };
            var w = OpenWindow(make());
            var root = (FrameworkElement)w.Content;
            Func<string, bool> toast = text => Find<FrameworkElement>(root, "Toast").IsVisible && w.ToastMessage.Contains(text);
            Func<string> says = () => Find<TextBlock>(root, "DriftText").Text;

            // Both sticks move by themselves, as a real controller would.
            var left = new WornStick(1) { X = -14, Y = 3, Sticky = 2, Noise = .4 };
            var right = new WornStick(2) { X = 1, Y = 1, Sticky = 1, Noise = .3 };
            WornStick held = null;
            var hand = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(8) };
            var clock = System.Diagnostics.Stopwatch.StartNew();
            double last = 0;
            hand.Tick += (s, e) =>
            {
                double now = clock.Elapsed.TotalMilliseconds, ms = now - last, x, y, a, b;
                last = now;
                var t = w.DriftOpen ? w.DriftPage.Current : null;
                foreach (var one in new[] { left, right }) if (t != null && held != one && one == (w.DriftPage.Stick == 0 ? left : right)) one.Obey(t, ms); else if (held != one) one.LetGo();
                left.Read(ms, out x, out y); right.Read(ms, out a, out b);
                pads.Now = new Pad { LX = Raw(x), LY = Raw(y), RX = Raw(a), RY = Raw(b) };
            };
            hand.Start();

            Click(Find<Button>(root, "StartButton"));
            Check(WaitFor(() => outs.Count == 1 && !w.Busy), "started");
            var game = outs[0];
            Click(Find<RadioButton>(root, "TabSticks"));
            Check(WaitFor(() => game.Last.LX < -3500) && !Find<FrameworkElement>(root, "UseDrift").IsVisible && says().StartsWith("Does a stick"), "worn stick: the game sees it move, the page offers to look at it");
            Check(WaitFor(() => toast("The left stick moves on its own, by 1"), 8000), "after a few seconds the tool notices by itself: " + w.ToastMessage);
            Shoot(w, Path.Combine(folder, "1-noticed.png"));
            Click(Find<Button>(root, "ToastAction"));
            Check(w.DriftOpen && !Find<FrameworkElement>(root, "SticksPage").IsVisible && w.DriftPage.Current.Now == DriftTest.Step.Rest, "its button opens the measurement");
            Check(WaitFor(() => w.DriftPage.Current != null && w.DriftPage.Current.Now == DriftTest.Step.Flick, 5000), "at rest: done by itself");
            game.Clear();
            WaitFor(() => w.DriftPage.Current.Flicked.Count(f => f) >= 3, 9000);
            Shoot(w, Path.Combine(folder, "2-push.png"));
            Check(WaitFor(() => w.DriftPage.Current.Now == DriftTest.Step.Turn, 20000), "let go from the eight sides");
            Check(game.Last.LX == 0 && game.Last.LY == 0, "the game gets nothing meanwhile");
            Pump(900);
            Shoot(w, Path.Combine(folder, "3-turn.png"));
            Check(WaitFor(() => w.DriftPage.Stick == 1, 15000) && WaitFor(() => Find<TextBlock>(w.DriftPage.Root, "Which").Text.StartsWith("Right stick")), "then the other stick");
            Check(WaitFor(() => Find<FrameworkElement>(w.DriftPage.Root, "Done").IsVisible, 40000), "both measured");
            Pump(200);
            Shoot(w, Path.Combine(folder, "4-result.png"));
            var page = w.DriftPage.Root;
            Check(Find<TextBlock>(page, "LeftVerdict").Text == "Worn" && Find<TextBlock>(page, "RightVerdict").Text == "In good shape" && Find<TextBlock>(page, "LeftNumbers").Text.EndsWith("→ 0%"), "said: " + Find<TextBlock>(page, "LeftNumbers").Text + ", " + Find<TextBlock>(page, "LeftFound").Text.Replace("\n", " "));
            Check(Find<TextBlock>(page, "LeftFound").Text.Contains("to the left"), "where the stick leans");
            w.Config.Profile.LeftStick.DeadZone = 20;
            w.Config.Profile.LeftStick.CentreX = -14;
            Click(Find<Button>(page, "KeepIt"));
            Check(!w.DriftOpen && w.Config.Worn.Count == 2 && w.Config.Worn.All(o => o.Unit == "mine" && o.Model == "045E:0B12") && w.Config.Profile.LeftStick.CentreX == 0, "kept for this controller, the old centre taken away");
            Check(toast("dead zone of 20%"), "the dead zone that hid the drift is pointed out: " + w.ToastMessage);
            Click(Find<Button>(root, "ToastAction"));
            Check(w.Config.Profile.LeftStick.DeadZone == 0, "and removed when asked");
            Check(WaitFor(() => game.Last.LX == 0 && game.Last.LY == 0 && game.Last.RX == 0 && game.Last.RY == 0), "game: nothing left at rest");
            held = left;
            left.Hold(-1, 0); Pump(150);
            Check(game.Last.LX <= -32700, "all the way to the left: " + game.Last.LX);
            left.Hold(1, 0); Pump(150);
            Check(game.Last.LX >= 32700, "all the way to the right: " + game.Last.LX);
            left.Hold(0, .1); Pump(150);
            Check(game.Last.LY > 800 && game.Last.LY < 5000, "a small movement stays a small movement: " + game.Last.LY);
            held = null;
            Pump(300);
            Check(WaitFor(() => says().Contains("→ 0%")) && Find<CheckBox>(root, "UseDrift").IsChecked == true, "said on the page: " + says());
            Shoot(w, Path.Combine(folder, "5-kept.png"));
            Click(Find<CheckBox>(root, "UseDrift"));
            Check(WaitFor(() => game.Last.LX < -3000), "turned off: the drift is back");
            Click(Find<CheckBox>(root, "UseDrift"));
            Check(WaitFor(() => game.Last.LX == 0), "turned on again");

            // It leaves and comes back, then another one of the same model takes its place.
            pads.Present = false;
            Pump(900);
            pads.Present = true;
            game.Clear();
            Check(WaitFor(() => w.ChosenSlot == 0) && WaitFor(() => { Pump(60); return game.Last.LX == 0; }) && says().Contains("→ 0%"), "unplugged and back: corrected without doing anything");
            pads.Present = false;
            Pump(900);
            lock (pads.Units) pads.Units[0] = "another";
            pads.Present = true;
            Check(WaitFor(() => game.Last.LX < -3000 && says().StartsWith("Does a stick")), "another one of the same model: not corrected with the wear of the first");
            lock (pads.Units) pads.Units[0] = null;
            pads.Present = false; Pump(900); pads.Present = true;
            Check(WaitFor(() => says().StartsWith("Press any button")) && !Find<Button>(root, "FindDrift").IsEnabled, "two alike: asks for a button first");
            lock (pads.Units) pads.Units[0] = "mine";
            Check(WaitFor(() => game.Last.LX == 0 && says().Contains("→ 0%")), "known again: corrected again");

            // Leaving in the middle.
            Click(Find<Button>(root, "FindDrift"));
            Pump(300);
            Check(w.DriftOpen, "measured again");
            w.NewRule();
            Check(!w.DriftOpen && w.EditorOpen, "a rule opened meanwhile takes its place");
            w.Editor.Leave();
            Click(Find<RadioButton>(root, "TabSticks"));
            Click(Find<Button>(root, "FindDrift"));
            Pump(200);
            Click(Find<Button>(page, "Back"));
            Check(!w.DriftOpen && Find<FrameworkElement>(root, "SticksPage").IsVisible && w.Config.Worn.Count == 2, "left: nothing changed");
            Click(Find<Button>(root, "FindDrift"));
            Pump(200);
            pads.Present = false;
            Check(WaitFor(() => !w.DriftOpen, 5000) && toast("The controller left"), "controller gone: stopped, and said");
            pads.Present = true;
            WaitFor(() => w.ChosenSlot == 0);
            Click(Find<Button>(root, "FindDrift"));
            Click(Find<Button>(page, "Skip"));
            Click(Find<Button>(page, "Skip"));
            Check(!w.DriftOpen, "both sticks skipped: nothing to show");

            // The tool closed and opened again.
            w.Close();
            var kept = File.ReadAllText(path);
            Check(kept.Contains("\"Worn\"") && Config.Load(path).Worn.Count == 2, "written down");
            outs.Clear();
            w = OpenWindow(make());
            root = (FrameworkElement)w.Content;
            Click(Find<Button>(root, "StartButton"));
            Check(WaitFor(() => outs.Count == 1 && !w.Busy) && WaitFor(() => outs[0].Last.LX == 0 && outs[0].Last.LY == 0), "tool opened again: corrected at once");
            Pump(600);
            Check(outs[0].Last.LX == 0, "and it stays so");
            Click(Find<RadioButton>(root, "TabSticks"));
            w.SetMode(false).Wait(1);
            Check(WaitFor(() => outs.Count == 2 && !w.Busy, 6000) && Find<FrameworkElement>(root, "SimpleNote").IsVisible, "simple mode: the page says that these settings do nothing");
            hand.Stop();
            w.Close();
        }

        // Every text of every step, in each language.
        static void DriftWords(string folder)
        {
            var work = Path.Combine(folder, "app");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Motion.Force = false;
            var w = OpenWindow(new SafeServices(work) { Pads = new FakePads { Vid = Models.Microsoft, Product = 0x0B12 }, HidHide = new FakeHidHide(), CanHide = () => true, HasBus = () => true });
            var root = (FrameworkElement)w.Content;
            var page = w.DriftPage.Root;
            WaitFor(() => w.ChosenSlot == 0);
            Click(Find<RadioButton>(root, "TabSticks"));
            double took;
            var worn = Measured(new WornStick(7) { X = -9, Y = -9, Sticky = 4, Noise = 3, ShortBy = .3, ShortAt = 3 * Math.PI / 4 }, out took);
            foreach (var code in new[] { "en", "fr", "es", "de", "it", "pt" })
            {
                w.SetLanguage(code);
                Pump(60);
                var cut = new List<string> { Cut(root) };
                Click(Find<Button>(root, "FindDrift"));
                var t = new DriftTest();
                var thumb = new WornStick(8) { X = 5, Noise = .4, Clumsy = 1, Speed = 1.8 };
                var seen = new HashSet<string>();
                for (double ms = 0; ms < 60000 && t.Now != DriftTest.Step.Done; ms += 16)
                {
                    double x, y;
                    thumb.Obey(t, 16); thumb.Read(16, out x, out y); t.See(ms, x, y);
                    if (t.Now == DriftTest.Step.Done || !seen.Add(t.Now + " " + t.Says + " " + t.Next)) continue;
                    w.DriftPage.Present(t);
                    root.UpdateLayout();
                    cut.Add(Cut(root));
                }
                if (code != "en") Shoot(w, Path.Combine(folder, "step-" + code + ".png"));
                w.DriftPage.Finish(worn, t);
                Pump(60);
                cut.Add(Cut(root));
                Shoot(w, Path.Combine(folder, "result-" + code + ".png"));
                Click(Find<Button>(page, "Back"));
                Check(cut.All(c => c.Length == 0) && seen.Count > 12, code + ": no text is cut in " + seen.Count + " steps " + string.Join(", ", cut.Where(c => c.Length > 0).Distinct()));
            }
            w.SetLanguage("en");
            Check(L.Missing.Count == 0, "every text translated " + string.Join(" | ", L.Missing));
            w.Close();
        }
    }
}
