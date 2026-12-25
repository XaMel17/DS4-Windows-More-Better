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
        static readonly string[] Quiet = new string[0];

        static void Health(string folder)
        {
            HealthCounts();
            HealthLife(folder);
            HealthWindow(folder);
        }

        static void HealthCounts()
        {
            var m = new PadMeter { Rear = new Dictionary<string, string> { { "KEY:97", "L4" } } };
            double now = 0;
            Action<double, Pad, string[]> hold = (ms, p, rear) => { for (double end = now + ms; now < end; now++) m.Tick(now, p, rear); };
            hold(50, With(Btn.Menu), Quiet);
            var t = m.Take();
            Check(t == null || t.Presses.Count == 0, "a button already held when it arrives isn't a press");
            hold(50, new Pad(), Quiet);
            for (int i = 0; i < 3; i++) { hold(60, With(Btn.A), Quiet); hold(60, new Pad(), Quiet); }
            hold(40, With(Btn.B), Quiet); hold(6, new Pad(), Quiet); hold(60, With(Btn.B), Quiet); hold(60, new Pad(), Quiet);
            foreach (byte v in new byte[] { 20, 70, 60, 68, 58, 66, 200, 255, 30, 0 }) hold(10, new Pad { RT = v }, Quiet);
            hold(60, new Pad(), new[] { "KEY:97" }); hold(60, new Pad(), Quiet); hold(60, new Pad(), new[] { "KEY:80" }); hold(60, new Pad(), Quiet);
            hold(300, new Pad(), Quiet);
            t = m.Take();
            Check(t.Presses["A"] == 3 && !t.Doubles.ContainsKey("A") && t.Presses["B"] == 2 && t.Doubles["B"] == 1, "presses, and the one that comes back too fast for a finger");
            Check(t.Presses["RT"] == 1, "a trigger that trembles around the middle: one press");
            Check(t.Presses["L4"] == 1 && t.Presses.Count == 4, "rear buttons by their name, never another key: " + string.Join(" ", t.Presses.Keys));
            Check(t.Ms > 900 && t.Ms < 1400 && m.Take() == null, "time in the hands, told once: " + t.Ms);
            hold(9000, new Pad(), Quiet); m.Take(); hold(60000, new Pad(), Quiet);
            var idle = m.Take();
            Check(idle == null || idle.Ms < 2000, "on the table: it doesn't count");

            hold(200, Sticks(32767, 0), Quiet); hold(4000, Sticks(1966, 0), Quiet); hold(20000, Sticks(1966, 0), Quiet);
            t = m.Take();
            Check(t.Left.Count == 1 && Math.Abs(t.Left[0] - 6) < .1, "where a stick stops once let go, once: " + string.Join(" ", t.Left));
            hold(200, Sticks(32767, 0), Quiet);
            for (int i = 0; i < 100; i++) hold(100, Sticks(4000 + i % 7 * 300, 0), Quiet);
            hold(200, Sticks(32767, 0), Quiet); hold(6000, Sticks(20000, 0), Quiet); hold(200, Sticks(32767, 0), Quiet);
            hold(6000, new Pad { LX = 3000, Buttons = With(Btn.LB).Buttons }, Quiet);
            t = m.Take();
            Check(t.Left.Count == 0, "not one that is held: " + t.Left.Count);
            hold(50, With(Btn.X), Quiet); m.Forget(); m.Tick(now, new Pad(), Quiet); m.Tick(++now, With(Btn.X), Quiet);
            hold(300, new Pad(), Quiet);
            Check(!m.Take().Doubles.ContainsKey("X"), "a link that drops isn't a worn button");
        }

        static Tally Played(int a, int twice, double left, double right, double minutes)
        {
            var t = new Tally { Ms = minutes * 60000 };
            t.Presses["A"] = a;
            if (twice > 0) t.Doubles["A"] = twice;
            if (left >= 0) t.Left.Add(left);
            if (right >= 0) t.Right.Add(right);
            return t;
        }

        static void HealthLife(string folder)
        {
            var life = new PadLife { Model = "M" };
            var day = new DateTime(2026, 3, 1);
            life.Add(Played(300, 0, 1, 2, 30), day); life.Add(Played(100, 4, 3, -1, 15), day.AddHours(5));
            Check(life.Days.Count == 1 && life.Total() == 400 && life.Days[0].Left == 2 && life.Days[0].Right == 2 && Math.Abs(life.Minutes - 45) < .001 && life.Since == "2026-03-01", "one day, two games");
            Check(life.Worn().Count == 0, "four times is not enough to say");
            life.Add(Played(50, 3, -1, 9, 5), day.AddDays(1));
            Check(life.Worn().Single() == "A" && life.Rests(false).Count == 1 && life.Rests(true).Last().Right == 9, "seven in 450: worn");
            life.Add(Played(100000, 0, -1, -1, 5), day.AddDays(2));
            Check(life.Worn().Count == 0, "seven in a hundred thousand: chance");
            for (int i = 3; i < 900; i++) life.Add(Played(1, 0, 1, 1, 1), day.AddDays(i));
            Check(life.Days.Count == 730 && life.Days[0].On == "2026-03-01" && life.Days.Last().Day == day.AddDays(899), "two years are kept, and the first day");

            var path = Path.Combine(folder, "lives", "health.json");
            if (File.Exists(path)) File.Delete(path);
            Check(PadLife.Load(path).Count == 0, "no file yet");
            PadLife.Save(path, new List<PadLife> { life }); PadLife.Save(path, new List<PadLife> { life });
            var read = PadLife.Load(path).Single();
            Check(read.Total() == life.Total() && read.Days.Count == 730 && read.Days[1].On == life.Days[1].On && read.Doubles["A"] == 7, "written and read again, " + new FileInfo(path).Length / 1024 + " KB for two years");
            File.WriteAllText(path, "[{\"Model\":\"M\",\"Days\":[null,{\"On\":null},{\"On\":\"x\",\"Left\":5}],\"Presses\":null}]");
            Check(PadLife.Load(path).Single().Rests(false).Count == 0 && PadLife.Load(path).Single().Total() == 0, "a file with holes");
            File.WriteAllText(path, "{oops");
            Check(PadLife.Load(path).Count == 0 && File.Exists(path + ".bak"), "a damaged file: put aside");

            var all = new List<PadLife>();
            var pad = new PadInfo { Vid = Models.GameSir, Pid = 0x6700 };
            var one = PadLife.For(all, pad, new[] { "", "" });
            Check(PadLife.For(all, pad, new[] { "ab", "ab" }) == one && one.Unit == "ab" && PadLife.For(all, pad, new[] { "", "" }) == one && PadLife.For(all, pad, new string[] { null, null }) == one, "known before its number is");
            Check(PadLife.For(all, pad, new[] { "cd", "cd" }) != one && all.Count == 2 && PadLife.For(all, pad, new[] { "ab", "ab" }) == one, "two of the same model: two lives");
        }

        static void HealthWindow(string folder)
        {
            var work = Path.Combine(folder, "health");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Directory.CreateDirectory(work);
            var path = Path.Combine(work, "health.json");
            new Config { HideRealController = false }.Save(Path.Combine(work, "config.json"));
            Motion.Force = false;
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var pads = new FakePads();
            Func<MainWindow> open = () => OpenWindow(new SafeServices(work) { Pads = pads, HidHide = new FakeHidHide(), CanHide = () => false, HasBus = () => true, NewPad = kind => new FakeOut { Kind = kind } });
            var w = open();
            var root = (FrameworkElement)w.Content;
            Func<string, TextBlock> text = name => Find<TextBlock>(root, name);
            var bars = Find<StackPanel>(root, "HealthBars");
            var notes = Find<StackPanel>(root, "HealthNotes");
            Click(Find<RadioButton>(root, "TabControllers"));
            Pump(1500);
            Check(!Find<StackPanel>(root, "HealthBody").IsVisible && text("HealthHelp").Text.StartsWith("Start the tool and play"), "nothing counted yet: what it is for");
            var ignored = w.StartAsync();
            WaitFor(() => !w.Busy && w.Host != null, 8000);
            for (int i = 0; i < 4; i++) { pads.Now = With(Btn.A); Pump(60); pads.Now = new Pad(); Pump(60); }
            Check(WaitFor(() => text("HealthPresses").Text == "4" && bars.IsVisible && bars.Children.Count == 1) && text("HealthHours").Text == "0 min", "counted while playing");
            Check(All<TextBlock>(notes).Any(x => x.Text.StartsWith("Too early")), "too early to judge");
            w.Close();
            Pump(300);
            Check(PadLife.Load(path).Single().Presses["A"] == 4, "saved when it closes");

            // Four months of play, a worn button and a stick that drifts more and more.
            var life = PadLife.Load(path).Single();
            life.Presses.Clear(); life.Days.Clear(); life.Since = "";
            var random = new Random(4);
            var from = DateTime.Today.AddDays(-117);
            foreach (var b in new Dictionary<Btn, int> { { Btn.RT, 81240 }, { Btn.LT, 40877 }, { Btn.A, 23114 }, { Btn.LB, 9120 }, { Btn.X, 7702 }, { Btn.B, 5209 }, { Btn.L3, 4100 }, { Btn.Y, 3120 }, { Btn.RB, 2890 }, { Btn.R3, 512 }, { Btn.Menu, 401 } })
            {
                var t = new Tally { Ms = 1000 * 60 * 14 };
                t.Presses[b.Key.ToString()] = b.Value;
                if (b.Key == Btn.B) t.Doubles["B"] = 139;
                life.Add(t, from);
            }
            for (int i = 0; i < 117; i += random.Next(1, 4)) life.Add(new Tally { Ms = 60000 * random.Next(20, 160), Left = { 1.4 + random.NextDouble() * .8 }, Right = { 2 + i * i * .0006 + random.NextDouble() * 1.4 } }, from.AddDays(i));
            PadLife.Save(path, new List<PadLife> { life });
            w = open();
            root = (FrameworkElement)w.Content;
            bars = Find<StackPanel>(root, "HealthBars");
            notes = Find<StackPanel>(root, "HealthNotes");
            Click(Find<RadioButton>(root, "TabControllers"));
            Pump(1300);
            var said = All<TextBlock>(notes).Select(x => x.Text).ToList();
            Check(said.Any(x => x.StartsWith("B sometimes presses twice for one press (139 times)")) && said.Any(x => x.StartsWith("The right stick rests")) && !said.Any(x => x.StartsWith("The left")), "what is worn is said: " + string.Join(" / ", said));
            Check(bars.Children.Count == 6 && All<TextBlock>(bars).First().Text == "RT" && All<TextBlock>(bars).ElementAt(1).Text == "81,240", "the six most pressed first");
            var card = Find<Border>(root, "HealthCard");
            card.BringIntoView();
            Pump(100);
            var scroll = Find<ScrollViewer>(root, "ControllersPage");
            scroll.ScrollToVerticalOffset(scroll.VerticalOffset + card.TransformToAncestor(scroll).Transform(new Point()).Y - 10);
            Shoot(w, Path.Combine(folder, "1-months.png"));
            var line = All<RestLine>(card).Last();
            line.Point(3);
            Check(All<TextBlock>(Find<StackPanel>(root, "HealthRests")).Last().Text == Math.Round(life.Rests(true)[3].Right) + "% on " + life.Rests(true)[3].Day.ToString("d", L.Culture), "one day under the mouse: " + All<TextBlock>(Find<StackPanel>(root, "HealthRests")).Last().Text);
            Shoot(w, Path.Combine(folder, "2-day.png"));
            line.Point(-1);
            Check(All<TextBlock>(Find<StackPanel>(root, "HealthRests")).Last().Text.StartsWith("It was "), "then the first one again");
            Click(Find<Button>(root, "AllButtons"));
            Check(bars.Children.Count == 11 && (string)Find<Button>(root, "AllButtons").Content == "Fewer buttons", "all the buttons");
            Shoot(w, Path.Combine(folder, "3-all.png"));
            Click(All<Button>(notes).First());
            Pump(100);
            Check(w.Config.Profile.Debounce == 20 && All<TextBlock>(notes).First(x => x.Text.StartsWith("B sometimes")).Text.EndsWith("The filter for worn buttons is on."), "one click filters it");
            Click(Find<Button>(root, "ResetHealth"));
            Pump(50);
            Check(!Find<StackPanel>(root, "HealthBody").IsVisible, "from zero, after a repair");
            Click(Find<Button>(root, "ToastAction"));
            Pump(50);
            Check(Find<StackPanel>(root, "HealthBody").IsVisible && text != null && Find<TextBlock>(root, "HealthPresses").Text == life.Total().ToString("N0", L.Culture), "or not, after all");
            Click(All<Button>(notes).Last());
            Pump(200);
            Check(w.DriftOpen, "a drifting stick: its test is one click away");
            Click(Find<Button>(w.DriftPage.Root, "Back"));
            Click(Find<RadioButton>(root, "TabControllers"));
            w.Width = w.MinWidth;
            var cut = "";
            foreach (var l in L.All.Select(x => x.Key).Where(x => x != L.English))
            {
                w.SetLanguage(l);
                Pump(1200);
                scroll.ScrollToVerticalOffset(scroll.VerticalOffset + card.TransformToAncestor(scroll).Transform(new Point()).Y - 10);
                Shoot(w, Path.Combine(folder, "4-" + l + ".png"));
                cut += Cut(card);
            }
            Check(cut.Length == 0, "smallest window, in every language: no text is cut " + cut);
            Check(L.Missing.Count == 0, "every text is translated " + string.Join(" / ", L.Missing));
            w.Close();
            Pump(200);
        }
    }
}
