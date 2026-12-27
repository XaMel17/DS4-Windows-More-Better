using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MoreBetter
{
    // Shows what to do with the stick, then what was found.
    public class DriftView : FrameworkElement
    {
        const double GhostMs = 1500, RoundMs = 2400;
        DriftTest test;
        StickWear wear;
        Point raw, sent;
        double now, moved;

        internal void Follow(DriftTest t, double x, double y, double ms)
        {
            if (Math.Abs(x - raw.X) + Math.Abs(y - raw.Y) > 6) moved = ms;
            test = t; wear = null; raw = new Point(x, y); now = ms;
            InvalidateVisual();
        }

        internal void Prove(DriftTest t, StickWear w, Point thumb, Point game)
        {
            if (test == t && wear == w && (thumb - raw).Length < .4 && (game - sent).Length < .4) return;
            test = t; wear = w; raw = thumb; sent = game;
            InvalidateVisual();
        }

        static Point On(Point c, double r, double angle) { return new Point(c.X + Math.Cos(angle) * r, c.Y - Math.Sin(angle) * r); }

        static void Arc(DrawingContext dc, Pen pen, Point c, double r, double from, double to)
        {
            if (to - from >= 2 * Math.PI - .01) { dc.DrawEllipse(null, pen, c, r, r); return; }
            var g = new StreamGeometry();
            using (var s = g.Open())
            {
                s.BeginFigure(On(c, r, from), false, false);
                s.ArcTo(On(c, r, to), new Size(r, r), 0, to - from > Math.PI, SweepDirection.Counterclockwise, true, false);
            }
            dc.DrawGeometry(null, pen, g);
        }

        // One part of the ring for each side, with the ones already done in colour.
        static void Ring(DrawingContext dc, Point c, double r, int sides, double gap, Func<int, string> color)
        {
            double part = 2 * Math.PI / sides;
            for (int i = 0; i < sides; i++) Arc(dc, Ui.Pen(color(i), 6), c, r, i * part - part / 2 + gap, i * part + part / 2 - gap);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double r = Math.Min(ActualWidth, ActualHeight) / 2 - 5, f = r * (wear == null ? .78 : .84);
            if (r <= 20) return;
            var c = new Point(ActualWidth / 2, ActualHeight / 2);
            Func<double, double, Point> at = (x, y) => new Point(c.X + x / 100 * f, c.Y - y / 100 * f);
            dc.DrawEllipse(Ui.Brush("Bg"), Ui.Pen("LineStrong", 1.5), c, f, f);
            dc.DrawLine(Ui.Pen("Line", 1), new Point(c.X - f, c.Y), new Point(c.X + f, c.Y));
            dc.DrawLine(Ui.Pen("Line", 1), new Point(c.X, c.Y - f), new Point(c.X, c.Y + f));
            if (test == null) return;
            if (wear != null)
            {
                for (int i = 0; i < StickWear.Sides; i++)
                {
                    double a = i * 2 * Math.PI / StickWear.Sides, b = a + 2 * Math.PI / StickWear.Sides;
                    int j = (i + 1) % StickWear.Sides;
                    dc.DrawLine(Ui.Pen("Muted", 1.5, true), at(wear.X + Math.Cos(a) * wear.Reach[i], wear.Y + Math.Sin(a) * wear.Reach[i]), at(wear.X + Math.Cos(b) * wear.Reach[j], wear.Y + Math.Sin(b) * wear.Reach[j]));
                }
                dc.DrawEllipse(null, Ui.Pen("Amber", 1.5), at(wear.X, wear.Y), wear.Rest / 100 * f, wear.Rest / 100 * f);
                if (sent.X != 0 || sent.Y != 0) dc.DrawLine(Ui.Pen("Accent", 1.5), c, at(sent.X, sent.Y));
                dc.DrawEllipse(Ui.Brush("Accent"), null, at(sent.X, sent.Y), 6, 6);
                dc.DrawEllipse(null, Ui.Pen("Text", 2), at(raw.X, raw.Y), 9, 9);
                return;
            }

            foreach (var s in test.Rests) dc.DrawEllipse(Ui.Brush("Amber"), null, at(s.X, s.Y), 2.5, 2.5);
            bool shows = Motion.Allowed && now - moved > 500;
            if (test.Now == DriftTest.Step.Rest)
            {
                Arc(dc, Ui.Pen("LineStrong", 6), c, r, 0, 2 * Math.PI);
                if (test.Progress > 0) Arc(dc, Ui.Pen("Accent", 6), c, r, Math.PI / 2 - 2 * Math.PI * test.Progress, Math.PI / 2);
            }
            else if (test.Now == DriftTest.Step.Flick)
            {
                int next = test.Next;
                Ring(dc, c, r, DriftTest.Ways, .07, i => test.Flicked[i] ? "Accent" : i == next ? "Text" : "LineStrong");
                if (next >= 0 && test.Says != DriftTest.Ask.Wait)
                {
                    double side = next * Math.PI / 4;
                    var tip = On(c, f - 10, side);
                    dc.DrawLine(Ui.Pen("Muted", 2, true), On(c, 16, side), tip);
                    dc.DrawLine(Ui.Pen("Muted", 2), tip, On(tip, 11, side + Math.PI * .8));
                    dc.DrawLine(Ui.Pen("Muted", 2), tip, On(tip, 11, side - Math.PI * .8));
                    double t = now % GhostMs, part = t < 300 ? 1 - Math.Pow(1 - t / 300, 3) : t < 650 ? 1 : t < 720 ? 1 - (t - 650) / 70 : 0;
                    if (shows) dc.DrawEllipse(null, Ui.Pen("Muted", 2), On(c, f * part, side), 9, 9);
                }
                if (test.Says == DriftTest.Ask.Wait && test.Progress > 0) Arc(dc, Ui.Pen("Accent", 3), at(raw.X, raw.Y), 16, Math.PI / 2 - 2 * Math.PI * test.Progress, Math.PI / 2);
            }
            else
            {
                Ring(dc, c, r, StickWear.Sides, .025, i => test.Covered(i) ? "Accent" : "LineStrong");
                if (shows) dc.DrawEllipse(null, Ui.Pen("Muted", 2), On(c, f, Math.PI / 2 - now / RoundMs * 2 * Math.PI), 9, 9);
            }
            dc.DrawEllipse(Ui.Brush("Surface"), Ui.Pen("Text", 2.5), at(raw.X, raw.Y), 9, 9);
        }
    }

    // Guides the hand from one step to the next, for one stick then the other.
    sealed class DriftPage
    {
        const double Lost = 1500, Fine = 6, Worn = 12, FullFrom = 88;

        public readonly FrameworkElement Root = (FrameworkElement)Ui.Load("Drift.xaml");
        public event Action Closed, Left;
        // The corrections of the left and right sticks, null for one that was skipped or can't be corrected.
        public event Action<StickWear[]> Kept;

        readonly DriftTest[] tests = new DriftTest[2];
        readonly StickWear[] found = new StickWear[2];
        readonly Mender[] menders = { new Mender(), new Mender() };
        readonly StackPanel steps;
        int stick, count = 2;
        double goneAt = -1;
        string shown = "";
        bool done;

        public DriftPage()
        {
            steps = Get<StackPanel>("Steps");
            Get<Button>("Back").Click += (s, e) => Closed();
            Get<Button>("Skip").Click += (s, e) => { tests[stick] = null; Next(); };
            Get<Button>("Again").Click += (s, e) => { tests[stick] = new DriftTest(); shown = ""; };
            Get<Button>("Redo").Click += (s, e) => Restart();
            Get<Button>("KeepIt").Click += (s, e) => Kept(found.ToArray());
        }

        // For the tests: the one being done, and the end with measures made elsewhere.
        internal DriftTest Current { get { return done ? null : tests[stick]; } }
        internal int Stick { get { return stick; } }
        internal void Present(DriftTest t) { shown = ""; Guide(t); }
        internal void Finish(DriftTest left, DriftTest right) { tests[0] = left; tests[1] = right; stick = count - 1; Next(); }

        T Get<T>(string name) where T : class { return (T)Root.FindName(name); }
        void Show(string name, bool on) { Get<FrameworkElement>(name).Visibility = on ? Visibility.Visible : Visibility.Collapsed; }

        // A Joy-Con alone only has one stick.
        public void Open(string pad, bool two)
        {
            Get<TextBlock>("PadName").Text = pad;
            count = two ? 2 : 1;
            Restart();
        }

        void Restart()
        {
            tests[0] = new DriftTest();
            tests[1] = null;
            found[0] = found[1] = null;
            stick = 0;
            goneAt = -1;
            done = false;
            shown = "";
            Show("Doing", true); Show("Done", false);
        }

        void Next()
        {
            shown = "";
            if (++stick < count) { tests[stick] = new DriftTest(); Motion.Enter(Get<FrameworkElement>("Doing"), 28, 0); return; }
            if (tests.All(t => t == null)) { Closed(); return; }
            done = true;
            for (int i = 0; i < 2; i++) Report(i);
            Get<Button>("KeepIt").IsEnabled = found.Any(w => w != null);
            Show("Doing", false); Show("Done", true);
            Motion.Enter(Get<FrameworkElement>("Done"), 0, 14);
        }

        public void Tick(bool connected, Pad p, double now)
        {
            if (!connected)
            {
                if (goneAt < 0) goneAt = now;
                if (now - goneAt > Lost) Left();
                return;
            }
            goneAt = -1;
            if (done) { for (int i = 0; i < 2; i++) if (tests[i] != null) Prove(i, i == 0 ? p.LX : p.RX, i == 0 ? p.LY : p.RY); return; }
            var t = tests[stick];
            double x = (stick == 0 ? p.LX : p.RX) / 327.67, y = (stick == 0 ? p.LY : p.RY) / 327.67;
            t.See(now, x, y);
            if (t.Now == DriftTest.Step.Done) { Next(); return; }
            Get<DriftView>("View").Follow(t, x, y, now);
            Guide(t);
        }

        void Prove(int i, short x, short y)
        {
            var pad = new Pad { LX = x, LY = y };
            menders[i].Fix(new[] { found[i], null }, ref pad);
            Get<DriftView>(i == 0 ? "LeftView" : "RightView").Prove(tests[i], found[i], new Point(x / 327.67, y / 327.67), new Point(pad.LX / 327.67, pad.LY / 327.67));
        }

        internal static string Way(double angle)
        {
            switch (((int)Math.Round(angle / Math.PI * 4) % 8 + 8) % 8)
            {
                case 0: return L.T("to the right");
                case 1: return L.T("up and to the right");
                case 2: return L.T("up");
                case 3: return L.T("up and to the left");
                case 4: return L.T("to the left");
                case 5: return L.T("down and to the left");
                case 6: return L.T("down");
                default: return L.T("down and to the right");
            }
        }

        static string Order(DriftTest t)
        {
            switch (t.Says)
            {
                case DriftTest.Ask.Leave: return L.T("Let go of the sticks");
                case DriftTest.Ask.Further: return L.T("Push it all the way");
                case DriftTest.Ask.LetGo: return L.T("Now let go at once");
                case DriftTest.Ask.Wait: return L.T("Don't touch it");
                case DriftTest.Ask.Turn: return L.T("Turn it all the way around, slowly");
                case DriftTest.Ask.Slower: return L.T("A bit slower");
                default: return L.T("Push it {0}, then let go at once", Way(t.Next * Math.PI / 4));
            }
        }

        static string Why(DriftTest t)
        {
            if (t.Now == DriftTest.Step.Rest) return L.T("The tool looks at where it rests by itself. It only takes a second.");
            if (t.Now == DriftTest.Step.Turn) return L.T("Keep it against the edge until the circle is full.");
            return t.Says == DriftTest.Ask.Again ? L.T("Once more on this side: let it snap back by itself, without guiding it with your thumb.") : L.T("Let it snap back by itself: what matters is where it stops.");
        }

        void Guide(DriftTest t)
        {
            var now = stick + " " + t.Now + " " + t.Says + " " + t.Next + L.Language;
            if (now == shown) return;
            shown = now;
            Get<TextBlock>("Which").Text = L.T("{0}, step {1} of 3", L.T(stick == 0 ? "Left stick" : "Right stick"), (int)t.Now + 1);
            Get<TextBlock>("Order").Text = Order(t);
            Get<TextBlock>("Why").Text = Why(t);
            var names = new[] { L.T("At rest"), L.T("Let go from every side"), L.T("All the way around") };
            steps.Children.Clear();
            for (int i = 0; i < names.Length; i++)
            {
                bool past = i < (int)t.Now, current = i == (int)t.Now;
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 5, 0, 5) };
                var icon = Ui.Icon(past ? "\uE73E" : "\uEA3A", past ? "Accent" : current ? "Text" : "LineStrong", 13);
                icon.Width = 24;
                icon.HorizontalAlignment = HorizontalAlignment.Left;
                row.Children.Add(icon);
                row.Children.Add(new TextBlock { Text = names[i], Foreground = Ui.Brush(current ? "Text" : "Muted"), FontWeight = current ? FontWeights.SemiBold : FontWeights.Normal });
                steps.Children.Add(row);
            }
        }

        static string Percent(double v) { return L.T("{0}%", Math.Round(v)); }

        void Report(int i)
        {
            var side = i == 0 ? "Left" : "Right";
            var t = tests[i];
            Show(side + "Card", t != null);
            if (t == null) return;
            var w = found[i] = t.TooWorn ? null : t.Result();
            Show(side + "View", w != null); Show(side + "Numbers", w != null); Show(side + "NumbersHelp", w != null);
            var verdict = Get<TextBlock>(side + "Verdict");
            if (w == null)
            {
                verdict.Text = L.T("Too worn");
                verdict.Foreground = Ui.Brush("Red");
                Get<TextBlock>(side + "Found").Text = L.T("This stick no longer says where it is. No setting can correct that: it has to be repaired.");
                return;
            }
            double at, least = t.Shortest(out at);
            bool still = t.Shiver < StickWear.FollowFrom, whole = least >= FullFrom;
            bool good = t.Found < Fine && still && whole;
            verdict.Text = good ? L.T("In good shape") : t.Found < Worn ? L.T("A little worn") : L.T("Worn");
            verdict.Foreground = Ui.Brush(good ? "Accent" : "Amber");
            Get<TextBlock>(side + "Numbers").Text = Percent(t.Found) + " → " + Percent(0);
            var says = new List<string>();
            if (t.Centre.Tilt >= 2) says.Add(L.T("It rests {0} off, {1}.", Percent(t.Centre.Tilt), Way(Math.Atan2(t.Centre.Y, t.Centre.X))));
            if (t.Around >= 2) says.Add(L.T("It doesn't always stop at the same place: up to {0} apart.", Percent(2 * t.Around)));
            if (!still) says.Add(L.T("It trembles by {0}.", Percent(t.Shiver)));
            if (!whole) says.Add(L.T("It only goes to {0} {1}, but the game gets the maximum.", Percent(least), Way(at)));
            if (says.Count == 0) says.Add(L.T("It comes back to the middle every time."));
            Get<TextBlock>(side + "Found").Text = string.Join("\n", says);
        }
    }

    public partial class MainWindow
    {
        // A stick that nobody holds: it stays at the same place for this long, this far from the middle.
        const double DriftMs = 5000, DriftFrom = 12, DriftLeft = 4, DriftMost = 45, DriftStill = 1.5;
        DriftPage driftPage;
        ContentControl driftHost;
        CheckBox useDrift;
        string shownDrift = "";
        readonly double[] stillSince = { -1, -1 };
        readonly Point[] stillAt = new Point[2];

        internal bool DriftOpen { get { return driftHost.Visibility == Visibility.Visible; } }
        internal DriftPage DriftPage { get { return driftPage; } }

        void BuildDrift()
        {
            driftPage = new DriftPage();
            driftHost = Get<ContentControl>("DriftHost");
            driftHost.Content = driftPage.Root;
            driftPage.Closed += LeaveDrift;
            driftPage.Left += DriftLost;
            driftPage.Kept += KeepDrift;
            Get<Button>("FindDrift").Click += (s, e) => FindDrift();
            useDrift = Get<CheckBox>("UseDrift");
            useDrift.Click += (s, e) =>
            {
                if (chosen == null) return;
                foreach (var w in chosen.Wear.Where(w => w != null)) w.Off = useDrift.IsChecked != true;
                SaveConfig();
                ShowDrift();
            };
        }

        // Which controller this is, and the corrections kept for it.
        void Mend(Seat s)
        {
            if (s.Slot < 0 || s.Pad.IsUnseen) { s.UnitsKey = null; return; }
            var told = raw.UnitOf(s.Slot);
            var key = s.Slot + s.Pad.Id + told + " " + (s.Host == null ? 0 : s.Host.Reconnections) + " " + seats.Count(o => o.Pad.Id == s.Pad.Id);
            if (key != s.UnitsKey) { s.UnitsKey = key; s.UnitTries = 0; }
            // Windows can take a moment to describe a controller that has just arrived.
            if (s.UnitTries < 5 && (s.UnitTries == 0 || s.Units.Any(u => u == ""))) { s.UnitTries++; s.Units = pads.UnitsOf(s.Pad, told); }
            else if (s.Units.Any(u => u == null)) s.Units = pads.UnitsOf(s.Pad, told);
            var wear = new[] { StickWear.For(config.Worn, s.Pad, s.Units[0], false), StickWear.For(config.Worn, s.Pad, s.Units[1], true) };
            if (!wear.SequenceEqual(s.Wear)) s.Wear = wear;
            if (s.Host != null) s.Host.Wear = s.Wear;
        }

        internal void FindDrift()
        {
            if (Slot < 0 || chosen.Pad.IsUnseen) { Toast(L.T("Plug in the controller first."), isProblem: true); return; }
            if (EditorOpen) return;
            HideToast();
            driftPage.Open(NameOf(chosen), !chosen.Pad.IsHalf);
            driftHost.Visibility = Visibility.Visible;
            pagesBox.Visibility = Visibility.Collapsed;
            Motion.Enter(driftHost, 28, 0);
        }

        void LeaveDrift()
        {
            if (driftHost == null || !DriftOpen) return;
            driftHost.Visibility = Visibility.Collapsed;
            pagesBox.Visibility = Visibility.Visible;
            Motion.Enter(pagesBox, -28, 0);
            stillSince[0] = stillSince[1] = -1;
        }

        void DriftLost() { LeaveDrift(); Toast(L.T("The controller left: the measurement was stopped."), isProblem: true); }

        void KeepDrift(StickWear[] found)
        {
            var s = chosen;
            LeaveDrift();
            if (s == null) return;
            for (int i = 0; i < 2; i++)
            {
                var w = found[i];
                if (w == null) continue;
                w.Model = s.Pad.Model; w.Id = s.Pad.Id; w.Unit = s.Units[i] ?? ""; w.Right = i == 1;
                w.On = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                config.Worn.Remove(s.Wear[i]);
                config.Worn.RemoveAll(o => o.Right == w.Right && o.Model == w.Model && o.Unit == w.Unit);
                config.Worn.Add(w);
                // The centre measured for a profile would move the stick a second time.
                foreach (var p in config.Profiles) { var stick = i == 0 ? p.LeftStick : p.RightStick; stick.CentreX = stick.CentreY = 0; }
            }
            Mend(s);
            s.DriftTold = false;
            SaveConfig();
            OpenProfile();
            ShowDrift();
            var zones = new[] { config.Profile.LeftStick, config.Profile.RightStick }.Where((z, i) => found[i] != null && z.DeadZone > 0).ToList();
            if (AddsOnly) Toast(L.T("Correction kept, but in simple mode games read the real controller."), L.T("Hide it completely"), () => Get<Button>("LeaveSimple").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)));
            else if (state == RunState.Stopped) Toast(L.T("Correction kept. Games get it once the tool is started."), L.T("Start"), ToggleRun);
            else if (zones.Count > 0) Toast(L.T("Correction kept. Your dead zone of {0}% is no longer needed.", zones.Max(z => z.DeadZone)), L.T("Remove it"), () => { foreach (var z in zones) z.DeadZone = 0; OpenProfile(); Tuned(); });
            else Toast(L.T("Correction kept. It comes back by itself each time this controller is connected."));
        }

        // The line at the top of the Sticks page.
        void ShowDrift()
        {
            if (useDrift == null) return;
            var s = chosen;
            var wear = s == null ? new StickWear[2] : s.Wear;
            var known = wear.Where(w => w != null).ToList();
            bool on = known.Any(w => !w.Off), unsure = s != null && s.Units.Any(u => u == null);
            var twin = s != null && s.Units.Any(u => u == "") && seats.Any(o => o != s && o.Pad.Model == s.Pad.Model);
            var now = string.Join("|", known.Select(w => w.Right + " " + w.Found + w.On + w.Off)) + unsure + twin + (s == null ? "" : s.Pad.Id) + L.Language;
            if (now == shownDrift) return;
            shownDrift = now;
            Get<Button>("FindDrift").Content = known.Count > 0 ? L.T("Measure again") : L.T("Measure and correct");
            Get<Button>("FindDrift").IsEnabled = !unsure;
            useDrift.Visibility = known.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            useDrift.IsChecked = on;
            string text;
            if (unsure) text = L.T("Press any button on this controller first, so that the tool knows which of the two it is.");
            else if (known.Count == 0) text = L.T("Does a stick move on its own? In one minute, a few movements show where and how it is worn, then the tool corrects it.");
            else if (!on) text = L.T("The correction of this controller is off.");
            else
            {
                DateTime day;
                text = string.Concat(known.Select(w => L.T(w.Right ? "Right stick" : "Left stick") + L.T(": {0}% → 0%.", Math.Round(w.Found)) + " "));
                if (DateTime.TryParseExact(known[0].On, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day)) text += L.T("Measured on {0}.", day.ToString("d", L.Culture)) + " ";
                text += twin ? L.T("Nothing tells your two identical controllers apart: both get this correction.") : L.T("It comes back by itself each time this controller is connected.");
            }
            Get<Hint>("DriftText").Text = text;
            Get<Hint>("DriftText").Stays = unsure;
        }

        // A stick that nobody touches and that still moves something: the tool offers to look at it, once.
        void WatchDrift(double now, Pad p)
        {
            var s = chosen;
            if (s == null || s.DriftTold || s.Setup.Off || s.Slot < 0 || DriftOpen || TestOpen || EditorOpen || Busy || s.Units.Any(u => u == null)) return;
            bool quiet = p.Held().Count == 0;
            for (int i = 0; i < 2; i++)
            {
                var at = i == 0 ? new Point(p.LX / 327.67, p.LY / 327.67) : new Point(p.RX / 327.67, p.RY / 327.67);
                double tilt = new Vector(at.X, at.Y).Length;
                bool corrected = s.Wear[i] != null && !s.Wear[i].Off && !AddsOnly;
                if (!quiet || tilt < (corrected ? DriftLeft : DriftFrom) || tilt > DriftMost || stillSince[i] < 0 || (at - stillAt[i]).Length > DriftStill) { stillSince[i] = now; stillAt[i] = at; continue; }
                if (now - stillSince[i] < DriftMs || toast.Visibility == Visibility.Visible) continue;
                s.DriftTold = true;
                var text = i == 0 ? L.T("The left stick moves on its own, by {0}%.", Math.Round(tilt)) : L.T("The right stick moves on its own, by {0}%.", Math.Round(tilt));
                Toast(text, L.T("Correct it"), FindDrift);
                return;
            }
        }
    }
}
