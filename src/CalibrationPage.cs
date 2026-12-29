using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MoreBetter
{
    // The controller seen from above, that turns with the real one.
    public class CalibrationView : FrameworkElement
    {
        const double Top = Math.PI / 2, RoundMs = 5000;
        CalibrationTest test;
        string kind = "Xbox";
        double now, moved, angle;

        internal string Kind { set { kind = value; } }

        internal void Follow(CalibrationTest t, double ms)
        {
            if (Math.Abs(t.Angle - angle) > 1) { angle = t.Angle; moved = ms; }
            test = t;
            now = ms;
            InvalidateVisual();
        }

        void Icon(DrawingContext dc, Point c, double r, double turned, string color)
        {
            var shape = PadIcon.Outline(kind);
            var box = shape.Bounds;
            double k = r * 1.15 / Math.Max(box.Width, box.Height);
            dc.PushTransform(new TranslateTransform(c.X, c.Y));
            dc.PushTransform(new RotateTransform(-turned));
            dc.PushTransform(new ScaleTransform(k, k));
            dc.PushTransform(new TranslateTransform(-box.X - box.Width / 2, -box.Y - box.Height / 2));
            dc.DrawGeometry(Ui.Brush(color), null, shape);
            for (int i = 0; i < 4; i++) dc.Pop();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double r = Math.Min(ActualWidth, ActualHeight) / 2 - 12;
            if (r <= 20 || test == null) return;
            var c = new Point(ActualWidth / 2, ActualHeight / 2);
            dc.DrawEllipse(Ui.Brush("Bg"), Ui.Pen("LineStrong", 6), c, r, r);
            if (test.Now == CalibrationTest.Step.Rest)
            {
                Icon(dc, c, r, 0, test.Says == CalibrationTest.Ask.Wait ? "Text" : "Muted");
                if (test.Progress > 0) DriftView.Arc(dc, Ui.Pen("Accent", 6), c, r, Top - 2 * Math.PI * test.Progress, Top);
                return;
            }
            if (test.Now == CalibrationTest.Step.Done)
            {
                Icon(dc, c, r, test.Before, "LineStrong");
                Icon(dc, c, r, test.After, "Accent");
                dc.DrawEllipse(Ui.Brush("Muted"), null, DriftView.On(c, r, Top + test.Before * Math.PI / 180), 7, 7);
                dc.DrawEllipse(Ui.Brush("Accent"), null, DriftView.On(c, r, Top + test.After * Math.PI / 180), 7, 7);
                return;
            }
            double far = Math.Max(-359.9, Math.Min(359.9, test.Angle)) * Math.PI / 180;
            if (far != 0) DriftView.Arc(dc, Ui.Pen("Accent", 6), c, r, Top + Math.Min(0, far), Top + Math.Max(0, far));
            // Where it started from.
            dc.DrawLine(Ui.Pen("Text", 2.5), DriftView.On(c, r - 9, Top), DriftView.On(c, r + 9, Top));
            Icon(dc, c, r, test.Angle, test.Says == CalibrationTest.Ask.Lifted ? "Muted" : "Text");
            if (Motion.Allowed && now - moved > 900 && Math.Abs(test.Angle) < 6 && test.Says != CalibrationTest.Ask.Lifted)
                dc.DrawEllipse(null, Ui.Pen("Muted", 2), DriftView.On(c, r, Top + now % RoundMs / RoundMs * 2 * Math.PI), 9, 9);
            else
            {
                var text = Ui.Text(L.T("{0}°", Math.Round(Math.Abs(test.Angle))), 20, Ui.Brush("Text"));
                dc.DrawText(text, new Point(c.X - text.Width / 2, c.Y + r * .78 - text.Height / 2));
            }
        }
    }

    // Guides the hands through the calibration: on the table, then a full turn. The game comes after.
    sealed class CalibrationPage
    {
        const double Lost = 1500;

        public readonly FrameworkElement Root = (FrameworkElement)Ui.Load("Calibration.xaml");
        public event Action Closed, Left;
        // The last one: to go on with the game.
        public event Action<Calibration, bool> Kept;

        CalibrationTest test = new CalibrationTest();
        readonly StackPanel steps;
        Calibration old;
        PadInfo pad;
        double goneAt = -1;
        string shown = "";
        bool done, held;

        public CalibrationPage()
        {
            steps = Get<StackPanel>("Steps");
            Get<Button>("Back").Click += (s, e) => Closed();
            Get<Button>("Skip").Click += (s, e) => { if (test.Now == CalibrationTest.Step.Turn) test.Skip(old); };
            Get<Button>("Again").Click += (s, e) => Restart();
            Get<Button>("Redo").Click += (s, e) => Restart();
            Get<Button>("KeepIt").Click += (s, e) => Kept(test.Result(), false);
            Get<Button>("InGame").Click += (s, e) => Kept(test.Result(), true);
        }

        internal CalibrationTest Current { get { return test; } }
        internal void Present(CalibrationTest t) { test = t; shown = ""; if (t.Now == CalibrationTest.Step.Done) Finish(); else Guide(); }

        T Get<T>(string name) where T : class { return (T)Root.FindName(name); }
        void Show(string name, bool on) { Get<FrameworkElement>(name).Visibility = on ? Visibility.Visible : Visibility.Collapsed; }

        public void Open(string name, PadInfo of, Calibration known)
        {
            Get<TextBlock>("PadName").Text = name;
            pad = of;
            old = known;
            Get<CalibrationView>("View").Kind = Get<CalibrationView>("Proof").Kind = of.IsJoyCon && !of.IsHalf ? "Right" : PadIcon.KindOf(of);
            Restart();
        }

        void Restart()
        {
            test = new CalibrationTest();
            goneAt = -1;
            done = false;
            held = true;
            shown = "";
            Show("Doing", true); Show("Done", false);
        }

        // The movements as the controller sends them since the last time, without any correction.
        public void Tick(List<KeyValuePair<double, byte[]>> heard, Pad p, double now)
        {
            bool a = p.IsDown(Btn.A), pressed = a && !held;
            held = a;
            foreach (var m in heard)
            {
                if (m.Value == null) { if (goneAt < 0) goneAt = m.Key; continue; }
                goneAt = -1;
                test.See(m.Key, m.Value, pressed);
                pressed = false;
            }
            if (goneAt >= 0) { if (now - goneAt > Lost) Left(); return; }
            Get<CalibrationView>(done ? "Proof" : "View").Follow(test, now);
            if (done) return;
            if (test.Now == CalibrationTest.Step.Done) Finish(); else Guide();
        }

        string Order()
        {
            switch (test.Says)
            {
                case CalibrationTest.Ask.Leave: return pad.IsPhone ? L.T("Lay the phone on a table and let go") : pad.IsJoyCon && !pad.IsHalf ? L.T("Lay the right Joy-Con on a table and let go") : L.T("Lay the controller on a table and let go");
                case CalibrationTest.Ask.Shaky: return L.T("It still moves");
                case CalibrationTest.Ask.Back: return L.T("Back exactly where it was? Press {0}", Labels.Short(Btn.A));
                case CalibrationTest.Ask.Early: return L.T("All the way around first");
                case CalibrationTest.Ask.Again: return L.T("Once more");
                case CalibrationTest.Ask.Lifted: return L.T("Put it back down");
                case CalibrationTest.Ask.Turn: return L.T("Turn it all the way around, flat on the table");
                default: return L.T("Leave it alone");
            }
        }

        string Why()
        {
            switch (test.Says)
            {
                case CalibrationTest.Ask.Leave: return L.T("Lay it along something straight, like the edge of a book: you will bring it back exactly there.");
                case CalibrationTest.Ask.Shaky: return L.T("Choose a place that doesn't vibrate, away from the keyboard and the speakers.");
                case CalibrationTest.Ask.Back: return L.T("The closer it is to where it started, the better the measure.");
                case CalibrationTest.Ask.Again: return L.T("The tool counted {0}°. A second turn tells whether it comes from the controller or from the hand.", Math.Round(test.Last));
                case CalibrationTest.Ask.Lifted: return L.T("It has to stay flat while it turns. This turn starts again.");
                case CalibrationTest.Ask.Early:
                case CalibrationTest.Ask.Turn: return L.T("To the left or to the right, at your own pace. You can let go and take it again.");
                default: return L.T("The tool looks at what it says while nothing moves. It takes three seconds.");
            }
        }

        void Guide()
        {
            var now = test.Now + " " + test.Says + " " + Math.Round(test.Last) + L.Language;
            if (now == shown) return;
            shown = now;
            bool turn = test.Now == CalibrationTest.Step.Turn;
            Get<TextBlock>("Which").Text = L.T("Step {0} of {1}", turn ? 2 : 1, 3);
            Get<TextBlock>("Order").Text = Order();
            Get<TextBlock>("Why").Text = Why();
            Show("Skip", turn);
            var names = new[] { L.T("On the table, without touching it"), L.T("A full turn on the table"), L.T("In the game, if you want") };
            steps.Children.Clear();
            for (int i = 0; i < names.Length; i++) steps.Children.Add(DriftPage.StepRow(names[i], i < (turn ? 1 : 0), i == (turn ? 1 : 0)));
        }

        internal static string Degrees(double v) { return v.ToString(v < 10 ? "0.##" : "0", L.Culture) + "°"; }

        void Finish()
        {
            done = true;
            var c = test.Result();
            Get<TextBlock>("RestNumber").Text = Degrees(c.Rest) + " → 0°";
            Get<TextBlock>("RestText").Text = c.Rest * 60 < 2 ? L.T("Almost nothing to correct: this gyroscope is a good one.") : L.T("Each second, while nobody touches it: the view would turn by {0}° in a minute on its own.", Math.Round(c.Rest * 60));
            Get<TextBlock>("ShakeNumber").Text = Degrees(c.Shake);
            Get<TextBlock>("TurnNumber").Text = c.Counted == 0 ? L.T("not measured") : c.Scale == 1 ? "360°" : Degrees(c.Counted) + " → 360°";
            Get<TextBlock>("TurnText").Text = c.Counted == 0 ? L.T("Its speed stays the one it had.") : c.Scale == 1 ? L.T("Its speed is right: nothing to correct.")
                : c.Scale > 1 ? L.T("The view turned {0}% less than your hands.", Math.Round((1 - 1 / c.Scale) * 100)) : L.T("The view turned {0}% more than your hands.", Math.Round((1 / c.Scale - 1) * 100));
            Show("Doing", false); Show("Done", true);
            Motion.Enter(Get<FrameworkElement>("Done"), 0, 14);
        }
    }

    public partial class MainWindow
    {
        CalibrationPage calibrationPage;
        ContentControl calibrationHost;
        string shownCalibration = "";
        MotionTape tape;

        internal bool CalibrationOpen { get { return calibrationHost.Visibility == Visibility.Visible; } }
        internal CalibrationPage CalibrationPage { get { return calibrationPage; } }
        // One of the guided pages that measure a controller.
        bool GuideOpen { get { return DriftOpen || CalibrationOpen; } }
        void LeaveGuides() { LeaveDrift(); LeaveCalibration(); }

        Calibration TunedNow { get { return chosen == null || Slot < 0 || pads.Corrected(Slot) ? null : chosen.Tuned; } }

        void BuildCalibration()
        {
            calibrationPage = new CalibrationPage();
            calibrationHost = Get<ContentControl>("CalibrationHost");
            calibrationHost.Content = calibrationPage.Root;
            calibrationPage.Closed += LeaveCalibration;
            calibrationPage.Left += CalibrationLost;
            calibrationPage.Kept += KeepCalibration;
            motion.CalibrateAsked += Calibrate;
            motion.TunedAsked += on => { if (chosen == null || chosen.Tuned == null) return; chosen.Tuned.Off = !on; SaveConfig(); ShowCalibration(); };
            motion.TurnAsked += SetGyroInGame;
        }

        internal void Calibrate()
        {
            if (EditorOpen) return;
            if (Slot < 0 || pads.Corrected(Slot) || pads.Motion(Slot) == null) { Toast(L.T("No movement received from this controller."), isProblem: true); return; }
            HideToast();
            var s = chosen;
            tape = new MotionTape(() => { int at = s.Slot; return at < 0 || pads.Corrected(at) ? null : pads.Motion(at); }, () => clock.Elapsed.TotalMilliseconds);
            calibrationPage.Open(NameOf(chosen), chosen.Pad, chosen.Tuned);
            calibrationHost.Visibility = Visibility.Visible;
            pagesBox.Visibility = Visibility.Collapsed;
            Motion.Enter(calibrationHost, 28, 0);
        }

        void LeaveCalibration()
        {
            if (calibrationHost == null || !CalibrationOpen) return;
            tape.Dispose();
            calibrationHost.Visibility = Visibility.Collapsed;
            pagesBox.Visibility = Visibility.Visible;
            Motion.Enter(pagesBox, -28, 0);
        }

        void CalibrationLost() { LeaveCalibration(); Toast(L.T("The movements stopped coming: the calibration was stopped."), isProblem: true); }

        void KeepCalibration(Calibration c, bool inGame)
        {
            var s = chosen;
            LeaveCalibration();
            if (s == null) return;
            c.Belongs(s.Pad, s.Units[1]);
            config.Calibrations.Remove(s.Tuned);
            config.Calibrations.RemoveAll(o => o.Model == c.Model && o.Unit == c.Unit);
            config.Calibrations.Add(c);
            Mend(s);
            SaveConfig();
            ShowCalibration();
            var g = config.Profile.Gyro;
            if (inGame)
            {
                if (g.Use != GyroUse.Mouse) { g.Use = GyroUse.Mouse; motion.Fill(); Tuned(); }
                SetGyroInGame();
                return;
            }
            int enough = Math.Max(1, (int)Math.Ceiling(c.Shake));
            if (AddsOnly && g.Use == GyroUse.Game) Toast(L.T("Correction kept, but in simple mode games read the real controller."), L.T("Hide it completely"), () => Get<Button>("LeaveSimple").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)));
            else if (state == RunState.Stopped) Toast(L.T("Correction kept. Games get it once the tool is started."), L.T("Start"), ToggleRun);
            else if (g.Still > enough) Toast(L.T("Correction kept. \"Ignore trembling\" can go down from {0}° to {1}°.", g.Still, enough), L.T("Lower it"), () => { g.Still = enough; motion.Fill(); Tuned(); });
            else Toast(L.T("Correction kept. It comes back by itself each time this controller is connected."));
        }

        // The view turns as much as the hands, once the tool knows how far the mouse goes for a full turn.
        void SetGyroInGame()
        {
            var g = config.Profile.Gyro;
            AskTurn(found => { g.GameTurn = found; g.Speed = 100; }, L.T("The view now turns exactly like your hands."));
        }

        void ShowCalibration()
        {
            var s = chosen;
            bool there = s != null && senses.HasMotion && !pads.Corrected(Slot), unsure = s != null && s.Units.Any(u => u == null);
            var c = s == null ? null : s.Tuned;
            var twin = s != null && s.Units.Any(u => u == "") && seats.Any(o => o != s && o.Pad.Model == s.Pad.Model);
            var now = there + " " + unsure + twin + (s == null ? "" : s.Pad.Id) + (c == null ? "" : c.On + c.Off + c.Rest + "/" + c.Counted) + L.Language;
            if (now == shownCalibration) return;
            shownCalibration = now;
            string text;
            if (unsure) text = L.T("Press any button on this controller first, so that the tool knows which of the two it is.");
            else if (c == null) text = L.T("Does the view turn on its own, or not as far as your hands? In one minute, on a table, the tool finds what this gyroscope gets wrong, then corrects it.");
            else if (c.Off) text = L.T("The correction of this controller is off.");
            else
            {
                text = L.T("At rest: {0} → 0° per second.", CalibrationPage.Degrees(c.Rest)) + " " + (c.Counted > 0 && c.Scale != 1 ? L.T("Full turn: {0} → 360°.", CalibrationPage.Degrees(c.Counted)) + " " : "") + (c.Day().Length > 0 ? c.Day() + " " : "")
                    + (twin ? L.T("Nothing tells your two identical controllers apart: both get this correction.") : L.T("It comes back by itself each time this controller is connected."));
            }
            motion.ShowCalibration(there, c, unsure, text);
        }
    }
}
