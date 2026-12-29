using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MoreBetter
{
    // The way of a stick since the test began.
    public class TraceView : FrameworkElement
    {
        const int Kept = 90;
        readonly List<Point> way = new List<Point>();
        StickProbe probe = new StickProbe();

        internal void Show(StickProbe p)
        {
            probe = p;
            var at = new Point(p.X, p.Y);
            if (way.Count > 0 && way.All(w => (w - at).Length < .002)) return;
            way.Add(at);
            if (way.Count > Kept) way.RemoveAt(0);
            InvalidateVisual();
        }
        internal void Clear() { way.Clear(); InvalidateVisual(); }

        protected override void OnRender(DrawingContext dc)
        {
            double half = Math.Min(ActualWidth, ActualHeight) / 2, r = half * .86;
            if (r <= 0) return;
            var c = new Point(ActualWidth / 2, ActualHeight / 2);
            Func<double, double, Point> at = (x, y) => new Point(c.X + x * r, c.Y - y * r);
            dc.DrawEllipse(Ui.Brush("Bg"), Ui.Pen("LineStrong", 1.5), c, r, r);
            dc.DrawLine(Ui.Pen("Line", 1), at(-1, 0), at(1, 0));
            dc.DrawLine(Ui.Pen("Line", 1), at(0, -1), at(0, 1));
            var edge = Ui.Pen("Accent", 2);
            for (int i = 0; i < StickProbe.Sides; i++)
            {
                double a = probe.At(i), b = probe.At(i + 1), turn = 2 * Math.PI / StickProbe.Sides;
                if (a > 0 && b > 0) dc.DrawLine(edge, at(a * Math.Cos(i * turn), a * Math.Sin(i * turn)), at(b * Math.Cos((i + 1) * turn), b * Math.Sin((i + 1) * turn)));
            }
            var trail = Ui.Pen("Muted", 1.5);
            for (int i = 1; i < way.Count; i++)
            {
                dc.PushOpacity(.7 * i / way.Count);
                dc.DrawLine(trail, at(way[i - 1].X, way[i - 1].Y), at(way[i].X, way[i].Y));
                dc.Pop();
            }
            dc.DrawEllipse(Ui.Brush("Text"), null, at(probe.X, probe.Y), 5, 5);
        }
    }

    // Every part of a controller, one by one, as it answers before any setting.
    sealed class TestPage
    {
        const double RestLimit = .08, ReachLimit = .94, TriggerRest = .03, TriggerReach = .97;

        public readonly FrameworkElement Root = (FrameworkElement)Ui.Load("Test.xaml");
        public event Action Closed, DriftAsked;
        // The two motors of the grips and those of the triggers, or an effect by its name.
        public event Action<string> ShakeAsked;

        readonly GamepadView view;
        readonly TraceView[] traces;
        readonly StickProbe[] sticks = { new StickProbe(), new StickProbe() };
        readonly TriggerProbe[] triggers = { new TriggerProbe(), new TriggerProbe() };
        readonly HashSet<Btn> pressed = new HashSet<Btn>();
        readonly HashSet<string> pressedRear = new HashSet<string>();
        List<Btn> wanted = new List<Btn>();
        List<string> wantedRear = new List<string>();
        bool mends;
        string shown = "";

        public TestPage()
        {
            view = Get<GamepadView>("View");
            traces = new[] { Get<TraceView>("LeftTrace"), Get<TraceView>("RightTrace") };
            Get<Button>("Back").Click += (s, e) => Closed();
            Get<Button>("Again").Click += (s, e) => Clear();
            foreach (var b in new[] { "LeftMend", "RightMend" }) Get<Button>(b).Click += (s, e) => DriftAsked();
            foreach (var b in new[] { "Strong", "Light", "LeftMotor", "RightMotor", "Shot", "Engine", "Heart", "Rain" }) { var name = b; Get<Button>(b).Click += (s, e) => ShakeAsked(name); }
        }

        T Get<T>(string name) where T : class
        {
            var x = Root.FindName(name) as T;
            if (x == null) throw new InvalidOperationException("Missing from Test.xaml: " + name);
            return x;
        }

        internal bool Complete { get { return wanted.All(pressed.Contains) && wantedRear.All(pressedRear.Contains); } }

        public void Open(string name, PadShape shape, ICollection<string> rear, bool withTriggers, bool canMend, bool shakes)
        {
            Get<TextBlock>("PadName").Text = name;
            view.Kind = shape;
            if (Labels.HeldPhone) view.WithoutRear();
            view.SetRear(rear.Where(GamepadView.RearNames.Contains).ToList(), new string[0], null);
            wanted = GamepadView.ButtonsOf(shape);
            wantedRear = rear.OrderBy(r => r).ToList();
            mends = canMend;
            Get<FrameworkElement>("Shakes").Visibility = shakes ? Visibility.Visible : Visibility.Collapsed;
            Get<FrameworkElement>("NoShake").Visibility = shakes ? Visibility.Collapsed : Visibility.Visible;
            Get<FrameworkElement>("LeftMotor").Visibility = Get<FrameworkElement>("RightMotor").Visibility = withTriggers ? Visibility.Visible : Visibility.Collapsed;
            Get<FrameworkElement>("RightStick").Visibility = wanted.Contains(Btn.R3) ? Visibility.Visible : Visibility.Collapsed;
            Clear();
        }

        internal void Clear()
        {
            pressed.Clear();
            pressedRear.Clear();
            foreach (var s in sticks) s.Clear();
            foreach (var t in triggers) t.Clear();
            foreach (var t in traces) t.Clear();
            shown = "";
            view.Prove(pressed, pressedRear);
        }

        public void Tick(Pad p, ICollection<string> rear, double now, bool apart)
        {
            Get<TextBlock>("Apart").Visibility = apart ? Visibility.Visible : Visibility.Hidden;
            int before = pressed.Count + pressedRear.Count;
            foreach (var b in wanted.Concat(new[] { Btn.Guide })) if (p.IsDown(b)) pressed.Add(b);
            pressedRear.UnionWith(rear);
            if (pressed.Count + pressedRear.Count != before) view.Prove(pressed, pressedRear);
            view.Show(true, p, new Btn[0], null, now);
            view.ShowRear(rear);
            sticks[0].Add(p.LX / 32767.0, p.LY / 32767.0, now);
            sticks[1].Add(p.RX / 32767.0, p.RY / 32767.0, now);
            triggers[0].Add(p.LT / 255.0, now);
            triggers[1].Add(p.RT / 255.0, now);
            for (int i = 0; i < 2; i++) traces[i].Show(sticks[i]);
            Write();
        }

        static string Percent(double v) { return L.T("{0}%", Math.Round(Math.Min(1, Math.Max(0, v)) * 100)); }

        void Write()
        {
            var lines = new List<string>();
            foreach (var s in sticks)
            {
                lines.Add(!s.Seen ? L.T("Turn it slowly along the edge, all the way round.") : "\u2190 " + Percent(s.Left) + "   \u2192 " + Percent(s.Right) + "   \u2191 " + Percent(s.Up) + "   \u2193 " + Percent(s.Down));
                lines.Add(s.Off < 0 ? s.Seen ? L.T("Edge followed: {0}", Percent(s.Turned)) : "" : L.T("Distance to a perfect circle: {0}", Percent(s.Off)));
                lines.Add(s.Rest < 0 ? s.Seen ? L.T("Let it go to see where it rests.") : "" : L.T("Let go, it rests {0} from the middle.", Percent(s.Rest)));
                lines.Add(s.Rest > RestLimit ? L.T("It doesn't come back to the middle.") : s.Off >= 0 && s.Least < ReachLimit ? L.T("It no longer goes all the way on one side.") : s.Off >= 0 && s.Rest >= 0 ? L.T("This stick is fine.") : "");
            }
            foreach (var t in triggers)
            {
                lines.Add(Percent(t.Now));
                lines.Add(t.Most < .5 ? L.T("Press it all the way, then let it go.") : t.Rest < 0 ? L.T("Highest: {0}", Percent(t.Most)) : t.Rest > TriggerRest ? L.T("It doesn't come back to zero: {0}.", Percent(t.Rest))
                    : t.Most < TriggerReach ? L.T("It doesn't go all the way: {0}.", Percent(t.Most)) : L.T("From 0% to 100%: this trigger is fine."));
            }
            var left = wanted.Where(b => !pressed.Contains(b)).Select(b => Labels.Short(b)).Concat(wantedRear.Where(r => !pressedRear.Contains(r))).ToList();
            int all = wanted.Count + wantedRear.Count;
            lines.Add(left.Count == 0 ? L.T("All {0} buttons work", all) : L.T("{0} of {1} buttons", all - left.Count, all));
            lines.Add(left.Count == 0 ? "" : left.Count == all ? L.T("Press every button once: it turns green.") : L.T("Still to press: {0}", string.Join(", ", left)));
            for (int i = 0; i < 2; i++) Get<ScaleTransform>(i == 0 ? "LeftLevel" : "RightLevel").ScaleX = triggers[i].Now;
            var now = string.Join("\n", lines);
            if (now == shown) return;
            shown = now;
            for (int i = 0; i < 2; i++)
            {
                var side = i == 0 ? "Left" : "Right";
                var s = sticks[i];
                var t = triggers[i];
                Get<TextBlock>(side + "Reach").Text = lines[i * 4];
                Get<TextBlock>(side + "Round").Text = lines[i * 4 + 1];
                Get<TextBlock>(side + "Rest").Text = lines[i * 4 + 2];
                bool bad = s.Rest > RestLimit || s.Off >= 0 && s.Least < ReachLimit;
                var verdict = Get<TextBlock>(side + "Verdict");
                verdict.Text = lines[i * 4 + 3];
                verdict.Foreground = Ui.Brush(bad ? "Amber" : "Accent");
                Get<Button>(side + "Mend").Visibility = bad && mends ? Visibility.Visible : Visibility.Collapsed;
                Get<TextBlock>(side + "Now").Text = lines[8 + i * 2];
                var told = Get<TextBlock>(side + "Told");
                told.Text = lines[9 + i * 2];
                told.Foreground = Ui.Brush(t.Rest < 0 ? "Muted" : t.Rest > TriggerRest || t.Most < TriggerReach ? "Amber" : "Accent");
            }
            var count = Get<TextBlock>("Count");
            count.Text = lines[12];
            count.Foreground = Ui.Brush(left.Count == 0 ? "Accent" : "Text");
            Get<TextBlock>("Missing").Text = lines[13];
        }
    }

    public partial class MainWindow
    {
        ContentControl testHost;
        TestPage testPage;
        IMotors testMotors;
        int shakes; // the last vibration asked: it stops the one before

        internal bool TestOpen { get { return testHost != null && testHost.Visibility == Visibility.Visible; } }
        internal TestPage TestPage { get { return testPage; } }

        void BuildTest()
        {
            testPage = new TestPage();
            testHost = Get<ContentControl>("TestHost");
            testHost.Content = testPage.Root;
            testPage.Closed += LeaveTest;
            testPage.DriftAsked += () => { LeaveTest(); FindDrift(); };
            testPage.ShakeAsked += name => { var ignored = Try(name); };
            Get<Button>("OpenTest").Click += (s, e) => OpenTest();
        }

        internal void OpenTest()
        {
            if (Slot < 0 || chosen.Pad.IsKeys) { Toast(L.T("Plug in the controller first."), isProblem: true); return; }
            if (EditorOpen || TestOpen) return;
            LeaveGuides();
            StopLearning();
            HideToast();
            testPage.Open(NameOf(chosen), Labels.HeldShape, StandardMode ? new string[0] : RearOwned, TriggerMotors.MayFit(Seen) && chosen.Setup.Triggers != TriggerMotors.None, !Seen.IsUnseen, !Seen.IsGeneric);
            testHost.Visibility = Visibility.Visible;
            pagesBox.Visibility = side.Visibility = Visibility.Collapsed;
            Motion.Enter(testHost, 28, 0);
        }

        void LeaveTest()
        {
            if (!TestOpen) return;
            shakes++;
            var old = testMotors;
            testMotors = null;
            if (old != null) Task.Run((Action)old.Dispose);
            if (Slot >= 0) pads.Rumble(Slot, 0, 0);
            testHost.Visibility = Visibility.Collapsed;
            pagesBox.Visibility = Visibility.Visible;
            ShowPage(false);
            Motion.Enter(pagesBox, -28, 0);
            if (side.Visibility == Visibility.Visible) Motion.Enter(side, -28, 0);
        }

        void TickTest(double now)
        {
            if (Slot < 0) { LeaveTest(); Toast(L.T("The controller left: the test is closed."), isProblem: true); return; }
            testPage.Tick(ReadRaw(), RearDown(raw.DownAt(Slot)), now, state == RunState.Running && !AddsOnly);
        }

        // One motor alone, or a short effect.
        internal async Task Try(string name)
        {
            const int StepMs = 25, OneMs = 700;
            int mine = ++shakes, slot = Slot;
            if (slot < 0) return;
            var pad = Seen;
            Func<bool> goOn = () => mine == shakes && TestOpen && Slot == slot;
            if (name == "LeftMotor" || name == "RightMotor")
            {
                pads.Rumble(slot, 0, 0);
                bool fresh = testMotors == null && chosen.Motors == null;
                if (fresh) testMotors = services.NewMotors();
                var by = chosen.Motors ?? testMotors;
                by.Set(pad, 0, 0, 0, 0);
                if (fresh) await Task.Delay(ReadyMs);
                if (!goOn()) return;
                by.Set(pad, name == "LeftMotor" ? (byte)255 : (byte)0, name == "RightMotor" ? (byte)255 : (byte)0, 0, 0);
                await Task.Delay(OneMs);
                if (mine == shakes) by.Set(pad, 0, 0, 0, 0);
                if (by.Error != 0 && goOn()) Toast(L.T("Windows can't reach the triggers of this controller (error {0}).", by.Error), isProblem: true);
                return;
            }
            Func<double, double[]> feel = name == "Shot" ? Feelings.Shot : name == "Engine" ? Feelings.Engine : name == "Heart" ? Feelings.Heart : name == "Rain" ? Feelings.Rain : name == "Strong" ? (Func<double, double[]>)(t => new[] { 1.0, 0 }) : t => new[] { 0, 1.0 };
            int length = name == "Strong" || name == "Light" ? OneMs : Feelings.LengthMs;
            for (double from = clock.Elapsed.TotalMilliseconds, t = 0; t < length && goOn(); t = clock.Elapsed.TotalMilliseconds - from)
            {
                var now = feel(t);
                pads.Rumble(slot, (byte)(255 * Math.Max(0, Math.Min(1, now[0]))), (byte)(255 * Math.Max(0, Math.Min(1, now[1]))));
                await Task.Delay(StepMs);
            }
            if (mine == shakes && Slot == slot) pads.Rumble(slot, 0, 0);
        }
    }
}
