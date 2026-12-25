using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace MoreBetter
{
    // Sticks in macros: text, playing, recording and the page.
    static partial class Tests
    {
        static Pad Push(double side, double down, double side2 = 0, double down2 = 0)
        {
            var p = new Pad();
            Func<double, short> axis = v => (short)Math.Round(Math.Max(-100, Math.Min(100, v)) * 327.67);
            p.LX = axis(side); p.LY = axis(-down); p.RX = axis(side2); p.RY = axis(-down2);
            return p;
        }

        static List<Step> Recorded(int length, Func<int, Pad> hand, bool sticks = true, int every = 1)
        {
            var r = new Recorder(sticks);
            for (int t = 0; t <= length; t += every) r.See(hand(t), t);
            return r.Finish();
        }

        // What a camera turned by the right stick would have done.
        static double Turned(IEnumerable<Step> steps) { return steps.Sum(s => (double)s.Right.Side * s.Ms); }

        static void StickMacros()
        {
            const string text = "A+LS 0/-100:300, RS 45/-30:50, LS -100/0+RS 0/7:80, -:20, B:10";
            Check(MacroText.Format(MacroText.Parse(text)) == text, "macro with sticks, there and back: " + MacroText.Format(MacroText.Parse(text)));
            Check(MacroText.Format(MacroText.Parse("ls 10 / -20 + a : 50")) == "A+LS 10/-20:50", "written freely");
            Check(MacroText.Parse("LS 0/0:50")[0].IsPause && MacroText.Format(MacroText.Parse("LS 0/0:50")) == "-:50", "a stick in the middle is a pause");
            foreach (var bad in new[] { "LS:50", "LS 10:50", "LS 101/0:50", "RS 0/-101:50", "LS 1/2/3:50", "LS 0/50+:50", "XS 0/50:50" })
            {
                bool refused = false;
                try { MacroText.Parse(bad); } catch (FormatException) { refused = true; }
                Check(refused, "refused: \"" + bad + "\"");
            }
            var old = MacroText.Parse("LUp+LRight+A:50, RLeft:20, B:30");
            Check(MacroText.Format(old) == "A+LUp+LRight:50, RLeft:20, B:30" || MacroText.Format(old) == "LUp+LRight+A:50, RLeft:20, B:30", "macros of the older versions are still read: " + MacroText.Format(old));
            Check(MacroText.Format(old.Select(s => s.Tidy())) == "A+LS 100/-100:50, RS -100/0:20, B:30", "and become positions in the page: " + MacroText.Format(old));

            var rule = new Rule { Source = "KEY:97", Mode = RuleMode.Macro, Trigger = TriggerMode.Once, Macro = "LS 0/-100:100, A+RS 50/-50:100, -:50, LS -30/40:50" };
            Check(rule.Validate() == null, "a macro of sticks can be saved");
            var e = new Engine(new[] { rule });
            var on = new[] { "KEY:97" };
            var mine = Push(20, 10, -40, 0);
            e.Tick(0, mine, None);
            var o = e.Tick(1, mine, on);
            Check(o.LX == 0 && o.LY == 32767 && o.RX == mine.RX && o.RY == mine.RY, "left stick forward, the right one still follows the thumb");
            o = e.Tick(150, mine, None);
            Check(o.LX == mine.LX && o.LY == mine.LY && Math.Abs(o.RX - 16384) < 2 && Math.Abs(o.RY - 16384) < 2 && o.IsDown(Btn.A), "then A with the right stick, up and right by half");
            Check(e.Tick(220, mine, None).SameAs(mine), "pause: both sticks are free");
            o = e.Tick(270, mine, None);
            Check(o.LX == -9830 && o.LY == -13107, "any direction, any strength: " + o.LX + " " + o.LY);
            Check(e.Tick(400, mine, None).SameAs(mine), "end: both sticks are free");
            e = new Engine(new[] { rule });
            e.Tick(0, new Pad(), None, true);
            o = e.Tick(1, new Pad { RX = 5000 }, on, true);
            Check(o.LY == 32767 && o.RX == 0, "simple mode: only what the macro moves is sent");

            var s1 = Recorded(1500, t => t < 200 ? new Pad() : t < 1000 ? Push(0, -100) : new Pad());
            Check(s1.Count == 1 && s1[0].Left.Side == 0 && s1[0].Left.Down == -100 && Math.Abs(s1[0].Ms - 800) <= 2, "one clear push is one step: " + MacroText.Format(s1));
            Func<int, double> ramp = t => Math.Max(0, Math.Min(100, Math.Min((t - 100) * 2.0, (900 - t) * 2.0)));
            s1 = Recorded(1200, t => Push(ramp(t), 0));
            Check(s1.Count <= 5 && s1.Max(s => s.Left.Side) == 100 && s1.All(s => s.Left.Down == 0), "a thumb takes 50 ms to push and to let go: " + MacroText.Format(s1));
            var random = new Random(3);
            s1 = Recorded(10000, t => t < 50 ? new Pad() : Push(random.Next(-3, 4), -97 + random.Next(-3, 4)));
            Check(s1.Count <= 2 && s1[0].Left.Tilt == 100 && Math.Abs(s1[0].Left.Side) <= 1, "a trembling thumb stays one step for 10 s: " + MacroText.Format(s1));
            Func<int, Pad> quarter = t => { double a = Math.PI / 2 * Math.Max(0, Math.Min(1, (t - 300) / 200.0)); return t < 100 || t > 700 ? new Pad() : Push(100 * Math.Sin(a), 100 * Math.Cos(a)); };
            s1 = Recorded(900, quarter);
            var ways = string.Concat(s1.Select(s => Labels.Way(s.Left)[0]));
            Check(ways.StartsWith("\u2193") && ways.Contains("\u2198") && ways.EndsWith("\u2192") && s1.Count <= 8, "down, then round to the right: " + ways + "  " + MacroText.Format(s1));
            Func<int, double> look = t => t < 100 || t > 1700 ? 0 : 55 * Math.Sin((t - 100) / 1600.0 * Math.PI);
            foreach (int every in new[] { 1, 4, 15 })
            {
                s1 = Recorded(2000, t => Push(0, 0, look(t), 0), true, every);
                double real = Enumerable.Range(0, 2000).Sum(look);
                Check(Math.Abs(Turned(s1) / real - 1) < .03 && s1.Count <= 12, "the camera turns as much as the real movement, read every " + every + " ms: " + (Turned(s1) / real * 100).ToString("0.0") + " %, " + s1.Count + " steps");
            }
            s1 = Recorded(1000, t => { var p = t < 100 ? new Pad() : Push(0, -100); p.Set(Btn.A, t >= 400 && t < 480); return p; });
            Check(s1.Count == 3 && s1[1].Buttons.SequenceEqual(new[] { Btn.A }) && s1.All(s => s.Left.Down == -100) && Math.Abs(s1[1].Ms - 80) <= 2, "a jump while running: " + MacroText.Format(s1));
            s1 = Recorded(1000, t => { var p = Push(0, -100); p.Set(Btn.A, t >= 400 && t < 480); return p; });
            Check(s1.Count == 2 && s1[0].Buttons.Count == 1 && s1[0].Left.Down == -100, "a stick already pushed doesn't start the recording: " + MacroText.Format(s1));
            s1 = Recorded(1000, t => { var p = Push(14, 3); p.Set(Btn.A, t >= 400 && t < 480); return p; });
            Check(s1.Count == 1 && s1[0].Left.AtRest, "a worn stick is not taken for a movement: " + MacroText.Format(s1));
            Check(Recorded(1000, t => Push(t % 300 < 150 ? 8 : 0, 0)).Count == 0, "a brushed stick records nothing");
            s1 = Recorded(1000, t => { var p = t < 100 ? new Pad() : Push(0, -100); p.Set(Btn.A, t >= 400 && t < 480); return p; }, false);
            Check(s1.Count == 1 && s1[0].Left.AtRest && s1[0].Ms >= 78, "sticks not wanted: only the buttons, as before: " + MacroText.Format(s1));
            var clock = Stopwatch.StartNew();
            s1 = Recorded(60000, t => { var p = Push(100 * Math.Sin(t / 300.0), 100 * Math.Cos(t / 300.0), 60 * Math.Sin(t / 170.0), 0); return t < 50 ? new Pad() : p; });
            Check(s1.Count <= MacroText.MaxSteps && clock.ElapsedMilliseconds < 3000, "both sticks turning without a stop: " + s1.Count + " steps for " + Labels.Duration(s1.Sum(s => s.Ms)) + ", read in " + clock.ElapsedMilliseconds + " ms");

            Check(new StickAt(2, -97).Neat().ToString() == "0/-100" && new StickAt(68, -73).Neat().ToString() == "71/-71" && new StickAt(8, 5).Neat().AtRest && new StickAt(40, 18).Neat().ToString() == "40/18", "close to a direction: exactly that one");
            Check(Labels.Way(new StickAt(0, -100)) == "\u2191" && Labels.Way(new StickAt(40, 40)) == "\u2198 57%" && Labels.Way(new StickAt(-60, 3)) == "\u2190 60%" && Labels.Way(new StickAt(100, -100)) == "\u2197", "arrows");
        }

        static void StickPage(string folder)
        {
            StickMacros();
            var work = Path.Combine(folder, "sticks");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Motion.Force = false;
            var pads = new FakePads();
            var outs = new List<FakeOut>();
            var services = new SafeServices(work) { Pads = pads, HidHide = new FakeHidHide(), CanHide = () => true, HasBus = () => true, FrontProcess = () => 1, ProcessName = id => "other", NewPad = kind => { var o = new FakeOut { Kind = kind }; outs.Add(o); return o; } };
            var w = OpenWindow(services);
            var ed = w.Editor.Root;
            Func<string, string> text = name => Find<TextBlock>(ed, name).Text;
            Func<List<Step>> saved = () => MacroText.Parse(Config.Load(Path.Combine(work, "config.json")).Profile.Rules.Single().Macro);
            var list = Find<StackPanel>(ed, "StepList");
            var left = Find<StickPad>(ed, "LeftAt");
            var right = Find<StickPad>(ed, "RightAt");
            var grid = Find<ButtonGrid>(ed, "TargetGrid");

            w.NewRule("KEY:97");
            Click(Find<RadioButton>(ed, "ModeMacro"));
            Click(Find<RadioButton>(ed, "TriggerOnce"));
            Pump(50);
            Check(Find<CheckBox>(ed, "RecordSticks").IsVisible && w.Editor.RecordSticks && !text("MacroHelp").Contains("not recorded"), "the sticks are recorded unless told otherwise");
            Shoot(w, Path.Combine(folder, "1-empty.png"));
            Click(Find<Button>(ed, "Record"));
            Check(text("MacroHelp").Contains("push a stick"), "says that a stick starts the recording");
            Pump(120);
            pads.Now = Push(0, -60); Pump(16);
            pads.Now = Push(0, -100); Pump(400);
            var jump = Push(0, -100); jump.Set(Btn.A, true);
            pads.Now = jump; Pump(100);
            pads.Now = Push(0, -100, 70, 0); Pump(300);
            Shoot(w, Path.Combine(folder, "2-recording.png"));
            pads.Now = Push(-50, 50); Pump(200);
            pads.Now = new Pad(); Pump(100);
            Click(Find<Button>(ed, "Record"));
            Pump(50);
            Check(list.Children.Count >= 4 && list.Children.Count <= 6, "recorded with both sticks: " + list.Children.Count + " steps");
            Shoot(w, Path.Combine(folder, "3-recorded.png"));
            w.Editor.Save();
            Pump(50);
            var steps = saved();
            var with = steps.Find(s => s.Buttons.Contains(Btn.A));
            Check(with != null && with.Left.Down == -100 && steps.Any(s => s.Right.Side >= 66 && s.Right.Side <= 74 && s.Left.Down <= -95) && steps.Last().Left.Is(new StickAt(-50, 50)), "directions and strengths kept: " + MacroText.Format(steps));
            Shoot(w, Path.Combine(folder, "4-list.png"));

            w.StartAsync().Wait(1);
            WaitFor(() => !w.Busy && outs.Count == 1);
            pads.Present = false; WaitFor(() => w.StatusSummary.Contains("not found")); pads.Present = true;
            Check(WaitFor(() => w.StatusSummary.StartsWith("Active")), "started: " + w.StatusSummary);
            var game = outs[0];
            var keys = RearKeys();
            Action<ushort, bool> rear = (vk, down) => w.Raw.Process(Message(1, keys, Key(vk, !down)));
            rear(97, true); Pump(40); rear(97, false); Pump(80);
            Check(game.Last.LY > 32000 && game.Last.LX == 0, "played: the game gets the left stick forward");
            Check(WaitFor(() => Math.Abs(game.Last.RX - 22937) < 1400, 3000), "then the right stick at 70%: " + game.Last.RX);
            Check(WaitFor(() => game.Last.LX < -16000 && game.Last.LY < -16000, 3000), "then the diagonal");
            Check(WaitFor(() => game.Last.SameAs(new Pad()), 3000), "and everything back in the middle");

            w.Edit(w.Rules.Single());
            Pump(30);
            Find<FrameworkElement>(ed, "ButtonsRow").BringIntoView();
            Pump(30);
            Check(left.IsVisible && left.At.Down <= -55 && right.At.AtRest && text("LeftAtText").StartsWith("\u2191") && text("RightAtText") == "free", "the step shows its sticks: " + text("ButtonsTitle"));
            int before = list.Children.Count;
            double r = left.ActualWidth / 2;
            right.Follow(new Point(r + 60, r - 62));
            Pump(30);
            Check(right.At.ToString() == "71/-71" && text("RightAtText") == "\u2197" && text("ButtonsTitle").EndsWith("RS \u2197") && list.Children.Count == before, "dragged to a corner: " + text("ButtonsTitle"));
            Shoot(w, Path.Combine(folder, "5-step.png"));
            var source = PresentationSource.FromVisual(right);
            Action<StickPad, System.Windows.Input.Key> press = (pad, key) => pad.RaiseEvent(new KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = System.Windows.Input.Keyboard.KeyDownEvent });
            press(right, System.Windows.Input.Key.Left);
            Check(right.At.ToString() == "66/-71", "moved with the keyboard");
            press(right, System.Windows.Input.Key.Delete);
            Check(right.At.AtRest && text("RightAtText") == "free", "and freed again");
            left.Follow(new Point(r + 3, r));
            Check(left.At.AtRest, "back in the middle: free");
            w.Editor.Pick(Btn.B);
            Check(text("ButtonsTitle") == "Step 1: B", "the buttons still work: " + text("ButtonsTitle"));
            Check(grid.Selected.SequenceEqual(new[] { Btn.B }) && All<FrameworkElement>(grid).OfType<System.Windows.Controls.Primitives.ToggleButton>().Count(b => b.IsVisible && ((string)b.ToolTip).Contains("stick ") && !((string)b.ToolTip).Contains("click")) == 0, "no second way to choose the directions");

            Click(Find<Button>(ed, "DetectButtons"));
            Pump(60);
            Check(text("ButtonsHelp").Contains("push a stick"), "detection: a stick counts too");
            pads.Now = Push(0, 0, -40, 40); Pump(40);
            pads.Now = Push(0, 0, -69, 72); Pump(60);
            Check(w.Editor.Capturing && right.At.ToString() == "-71/71", "shown while it is pushed");
            pads.Now = Push(0, 0, -30, 20); Pump(20);
            pads.Now = new Pad(); Pump(60);
            Check(right.At.ToString() == "-71/71" && text("ButtonsTitle") == "Step 1: RS \u2199", "direction taken from the controller: " + text("ButtonsTitle"));
            Click(Find<Button>(ed, "AddPress"));
            Pump(60);
            pads.Now = With(Btn.X); Pump(60); pads.Now = new Pad(); Pump(60);
            Check(text("ButtonsTitle") == "Step 2: X" && left.At.AtRest && right.At.AtRest, "a button alone leaves the sticks free");
            w.Editor.Save();
            Pump(50);
            steps = saved();
            Check(steps[0].Right.ToString() == "-71/71" && steps[0].Buttons.Count == 0 && steps[1].Buttons.Single() == Btn.X, "saved: " + MacroText.Format(steps));

            w.Config.Profile.RightStick.InvertY = true;
            w.Edit(w.Rules.Single());
            Click(Find<Button>(ed, "DetectButtons"));
            Pump(60);
            pads.Now = Push(0, 0, 0, -100); Pump(60); pads.Now = new Pad(); Pump(60);
            Check(right.At.Down == 100, "with an inverted stick: what the game gets, " + text("ButtonsTitle"));
            w.Config.Profile.RightStick.InvertY = false;

            Click(Find<CheckBox>(ed, "RecordSticks"));
            Check(!Config.Load(Path.Combine(work, "config.json")).RecordSticks, "choice remembered");
            Click(Find<Button>(ed, "Record"));
            Pump(60);
            pads.Now = Push(0, -100); Pump(100);
            jump = Push(0, -100); jump.Set(Btn.A, true);
            pads.Now = jump; Pump(100);
            pads.Now = new Pad(); Pump(60);
            Click(Find<Button>(ed, "Record"));
            Check(list.Children.Count == 1 && text("ButtonsTitle") == "Step 1: A", "without the sticks: " + text("ButtonsTitle"));

            w.Editor.PasteText("LUp+LRight:50, LS 0/-55:100");
            Check(text("ButtonsTitle") == "Step 1: LS \u2197" && list.Children.Count == 2, "a pasted macro of an older version: " + text("ButtonsTitle"));
            Click(Find<Button>(ed, "Preview"));
            Check(Find<Button>(ed, "Preview").IsEnabled, "sticks alone can be previewed");
            WaitFor(() => (string)Find<Button>(ed, "Preview").Content == "Preview");

            var many = string.Join(", ", Enumerable.Range(0, MacroText.MaxSteps).Select(i => "LS " + (i % 100) + "/-50:20"));
            var page = (FrameworkElement)w.Content;
            var clock = Stopwatch.StartNew();
            w.Editor.PasteText(many);
            page.UpdateLayout();
            long all = clock.ElapsedMilliseconds;
            Shoot(w, Path.Combine(folder, "8-long.png"));
            clock.Restart();
            for (int i = 0; i < 10; i++) { left.Follow(new Point(r + 30 + i, r)); page.UpdateLayout(); }
            Check(all < 1500 && clock.ElapsedMilliseconds < 800, MacroText.MaxSteps + " steps shown after " + all + " ms, a stick dragged in " + clock.ElapsedMilliseconds / 10 + " ms");
            Check(WaitFor(() => list.Children.Count == MacroText.MaxSteps, 15000), "the others follow while the window answers");
            Func<int, string> number = i => All<TextBlock>(list.Children[i]).Select(x => x.Text).First(x => x.Length > 0 && x.All(char.IsDigit));
            Func<int, string, Button> tool = (i, name) => All<Button>(list.Children[i]).First(b => (string)b.ToolTip == name);
            Click(tool(299, "Delete"));
            Click(tool(299, "Move up"));
            Click(tool(298, "Duplicate"));
            page.UpdateLayout();
            Check(list.Children.Count == MacroText.MaxSteps && Enumerable.Range(0, list.Children.Count).All(i => number(i) == (i + 1).ToString()) && text("ButtonsTitle").StartsWith("Step 300:"), "deleted, moved and copied far down the list: " + text("ButtonsTitle"));
            Click(tool(499, "Delete"));
            Check(!tool(498, "Move down").IsEnabled && tool(0, "Move down").IsEnabled && !tool(0, "Move up").IsEnabled, "the arrows stop at both ends");
            w.Editor.PasteText(many);
            w.Editor.PasteText("A:120");
            Pump(200);
            Check(list.Children.Count == 1, "a shorter macro in the meantime: only its own steps");
            w.Editor.PasteText("A:120, LS 0/-100:400, B+LS 71/-71+RS -60/10:300, -:80, RS 100/0:250");
            foreach (var language in new[] { L.French, "de", "pt" })
            {
                w.Editor.Save();
                w.SetLanguage(language);
                w.Edit(w.Rules.Single());
                Pump(60);
                Find<FrameworkElement>(ed, "MacroRow").BringIntoView();
                Shoot(w, Path.Combine(folder, "6-" + language + ".png"));
                Find<FrameworkElement>(ed, "StickRow").BringIntoView();
                Shoot(w, Path.Combine(folder, "7-" + language + ".png"));
            }
            w.Close();
            Pump(100);
        }
    }
}
