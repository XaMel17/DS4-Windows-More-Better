using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace MoreBetter
{
    delegate void Say(string text, string label = null, Action action = null, bool isProblem = false);

    abstract class Card
    {
        public readonly FrameworkElement Root;
        public event Action Changed;
        public event Action CopyAsked;
        protected readonly Say Say;
        protected bool Filling;
        readonly string title, copyHelp;

        protected Card(string file, string title, string copyHelp, Say say)
        {
            Root = (FrameworkElement)Ui.Load(file);
            Say = say;
            this.title = title;
            this.copyHelp = copyHelp;
            Get<Button>("Copy").Click += (s, e) => { if (CopyAsked != null) CopyAsked(); };
            Get<Button>("Reset").Click += (s, e) => Reset();
        }

        public void Localize()
        {
            Get<TextBlock>("Title").Text = L.T(title);
            var copy = Get<Button>("Copy");
            copy.ToolTip = L.T(copyHelp);
            AutomationProperties.SetName(copy, L.T(copyHelp));
        }

        protected T Get<T>(string name) where T : class
        {
            var x = Root.FindName(name) as T;
            if (x == null) throw new InvalidOperationException("Missing: " + name);
            return x;
        }

        protected void Watch(Slider s, Action<int> set) { s.ValueChanged += (o, e) => { if (Filling) return; set((int)Math.Round(s.Value)); Touched(); }; }
        protected void Watch(CheckBox c, Action<bool> set) { c.Click += (o, e) => { set(c.IsChecked == true); Touched(); }; }

        // A click on the track moves the nearest handle.
        protected void Pair(Slider low, Slider high)
        {
            Get<RangeTrack>("Range").Picked += v => { if (!high.IsEnabled || Math.Abs(v - low.Value) <= Math.Abs(v - high.Value)) low.Value = v; else high.Value = v; };
        }

        void Touched() { Fill(); if (Changed != null) Changed(); }
        protected void Edited() { Touched(); }

        protected abstract void Fill();
        protected abstract void Reset();
        // Rarely needed settings, behind a button.
        bool open;
        protected void HideMore() { Get<Button>("More").Click += (s, e) => { open = !open; ShowMore(false); }; }
        protected void ShowMore(bool needed)
        {
            open |= needed;
            Shown("MoreRow", open);
            var more = Get<Button>("More");
            more.Content = open ? L.T("Fewer settings") : L.T("More settings");
            more.Tag = open ? "\uE70E" : "\uE70D";
        }
        protected void CloseMore() { open = false; }
        protected void Shown(string name, bool on) { Get<FrameworkElement>(name).Visibility = on ? Visibility.Visible : Visibility.Collapsed; }
        protected void Set(string name, int value, string text) { Get<Slider>(name).Value = value; Get<TextBlock>(name + "Text").Text = text; }

        protected static string Percent(double v) { return L.T("{0}%", Math.Round(v)); }
    }

    class StickCard : Card
    {
        const double MeasureMs = 1500, WornFrom = 6;
        static readonly int[] Curves = { 0, 50, -50 };
        static readonly string[] CurveNames = { "CurveLinear", "CurvePrecise", "CurveFast" };
        StickSettings s = new StickSettings();
        readonly StickView live;
        readonly CurveView curve;
        readonly TextBlock liveText;
        readonly Button measure;
        double measureStart = -1, worst, sumX, sumY;
        // The full turn is to be found in the game, or no longer.
        public event Action<StickSettings> TurnAsked;
        public bool Turning { set { var b = Get<Button>("FindTurn"); b.Content = value ? L.T("Cancel") : L.T("Set it in the game"); b.Tag = value ? "\uE711" : "\uE7AD"; } }
        int measured;
        bool connected;

        public StickCard(string title, string copyHelp, Say say) : base("Stick.xaml", title, copyHelp, say)
        {
            live = Get<StickView>("Live"); curve = Get<CurveView>("Curve"); liveText = Get<TextBlock>("LiveText"); measure = Get<Button>("Measure");
            Watch(Get<Slider>("DeadZone"), v => s.DeadZone = Math.Min(v, StickSettings.MaxDeadZone));
            Watch(Get<Slider>("Response"), v => s.Curve = v);
            Watch(Get<Slider>("Outer"), v => s.Outer = Math.Max(v, StickSettings.MinOuter));
            Pair(Get<Slider>("DeadZone"), Get<Slider>("Outer"));
            for (int i = 0; i < Curves.Length; i++)
            {
                int value = Curves[i];
                Get<RadioButton>(CurveNames[i]).Click += (o, e) => { s.Curve = value; s.Bent = false; Edited(); };
            }
            Get<RadioButton>("CurveOwn").Click += (o, e) => { s.Bent = true; Edited(); };
            Watch(Get<Slider>("AntiDead"), v => s.AntiDead = v);
            Watch(Get<CheckBox>("InvertX"), v => s.InvertX = v);
            Watch(Get<CheckBox>("InvertY"), v => s.InvertY = v);
            curve.Dragged += Edited;
            HideMore();
            Watch(Get<CheckBox>("Rush"), v => s.Rush = v);
            Watch(Get<Slider>("FlickFrom"), v => s.FlickFrom = v); Watch(Get<Slider>("FlickMs"), v => s.FlickMs = v); Watch(Get<Slider>("FlickSkip"), v => s.FlickSkip = v);
            Watch(Get<Slider>("Vertical"), v => s.Vertical = v); Watch(Get<Slider>("Kick"), v => s.Kick = v); Watch(Get<Slider>("CrossY"), v => s.CrossY = v);
            Watch(Get<Slider>("Edge"), v => s.Edge = v); Watch(Get<CheckBox>("Inside"), v => s.Inside = v);
            Watch(Get<Slider>("Speed"), v => s.Speed = v); Watch(Get<Slider>("FlickTurn"), v => s.FlickTurn = v);
            Watch(Get<Slider>("Max"), v => s.Max = v); Watch(Get<Slider>("Turn"), v => s.Turn = v); Watch(Get<Slider>("Steady"), v => s.Steady = v);
            Watch(Get<CheckBox>("Square"), v => s.Square = v); Watch(Get<CheckBox>("Cross"), v => s.Cross = v); Watch(Get<CheckBox>("Snap"), v => s.Snap = v);
            Watch(Get<CheckBox>("Centre"), v => s.CentreX = s.CentreY = 0);
            Get<Button>("UseChoice").Click += (o, e) =>
            {
                var menu = MainWindow.Menu((Button)o);
                foreach (StickUse use in Enum.GetValues(typeof(StickUse))) { var u = use; MainWindow.Add(menu, s.Use == u ? "\uE73E" : "", NameOf(u), () => ChooseUse(u)); }
                menu.IsOpen = true;
            };
            Get<Button>("ReadyChoice").Click += (o, e) =>
            {
                var menu = MainWindow.Menu((Button)o);
                var on = Presets.Of(s);
                foreach (Presets.Stick preset in Enum.GetValues(typeof(Presets.Stick))) { var p = preset; MainWindow.Add(menu, on == p ? "\uE73E" : "", Presets.NameOf(p), () => ChooseReady(p)).ToolTip = Presets.HelpOf(p); }
                menu.IsOpen = true;
            };
            Get<Button>("FindTurn").Click += (o, e) => { if (TurnAsked != null) TurnAsked(s); };
            measure.Click += (o, e) =>
            {
                if (!connected) { Say(L.T("Plug in the controller first."), isProblem: true); return; }
                measureStart = 0;
                worst = sumX = sumY = 0;
                measured = 0;
                measure.IsEnabled = false;
            };
        }

        public void Open(StickSettings settings) { s = settings; CloseMore(); Fill(); ShowMore(s.HasMore()); }

        internal void ChooseUse(StickUse use) { s.Use = use; Edited(); }
        internal void ChooseReady(Presets.Stick p) { Take(Presets.With(s, p), Presets.NameOf(p) + ". " + Presets.HelpOf(p)); }

        internal static string NameOf(StickUse use)
        {
            switch (use)
            {
                case StickUse.Mouse: return L.T("Mouse");
                case StickUse.Scroll: return L.T("Mouse wheel");
                case StickUse.Keys: return L.T("Keys {0}", string.Join(" ", new[] { 0x11, 0x1E, 0x1F, 0x20 }.Select(k => Pc.Name(Pc.At(k)))));
                case StickUse.Arrows: return L.T("Arrow keys");
                case StickUse.Flick: return L.T("Flick stick");
                default: return L.T("Stick");
            }
        }

        protected override void Fill()
        {
            Filling = true;
            Get<Slider>("DeadZone").Value = s.DeadZone; Get<Slider>("Response").Value = s.Curve;
            Get<Slider>("Outer").Value = s.Outer; Get<Slider>("AntiDead").Value = s.AntiDead;
            Get<CheckBox>("InvertX").IsChecked = s.InvertX; Get<CheckBox>("InvertY").IsChecked = s.InvertY;
            for (int i = 0; i < Curves.Length; i++) Get<RadioButton>(CurveNames[i]).IsChecked = !s.Bent && s.Curve == Curves[i];
            Get<RadioButton>("CurveOwn").IsChecked = s.Bent;
            Shown("Response", !s.Bent);
            Get<CheckBox>("Rush").IsChecked = s.Rush; Get<CheckBox>("Inside").IsChecked = s.Inside;
            Set("FlickFrom", s.FlickFrom, Percent(s.FlickFrom)); Set("FlickMs", s.FlickMs, s.FlickMs + " ms"); Set("FlickSkip", s.FlickSkip, s.FlickSkip == 0 ? L.T("none") : s.FlickSkip + "°");
            Set("Vertical", s.Vertical, Percent(s.Vertical)); Set("Kick", s.Kick, s.Kick == 0 ? L.T("no") : Percent(s.Kick));
            Set("CrossY", s.CrossY, s.CrossY == StickSettings.Same ? L.T("the same") : Percent(s.CrossY)); Set("Edge", s.Edge, Percent(s.Edge));
            Shown("CrossRow", s.Cross);
            Set("Speed", s.Speed, Percent(s.Speed)); Set("FlickTurn", s.FlickTurn, L.T("{0} pixels", s.FlickTurn));
            Set("Max", s.Max, Percent(s.Max)); Set("Turn", s.Turn, s.Turn == 0 ? L.T("none") : s.Turn + "°"); Set("Steady", s.Steady, s.Steady == 0 ? L.T("none") : Percent(s.Steady));
            Get<CheckBox>("Square").IsChecked = s.Square; Get<CheckBox>("Cross").IsChecked = s.Cross; Get<CheckBox>("Snap").IsChecked = s.Snap;
            Get<CheckBox>("Centre").IsChecked = s.CentreX != 0 || s.CentreY != 0;
            Shown("Centre", s.CentreX != 0 || s.CentreY != 0);
            Shown("SpeedRow", s.Use == StickUse.Mouse || s.Use == StickUse.Scroll);
            Shown("FlickRow", s.Use == StickUse.Flick);
            Get<Button>("UseChoice").Content = Ui.WithArrow(NameOf(s.Use));
            var ready = Presets.Of(s);
            Get<Button>("ReadyChoice").Content = Ui.WithArrow(ready.HasValue ? Presets.NameOf(ready.Value) : L.T("Yours"));
            ShowMore(false);
            Filling = false;
            Get<RangeTrack>("Range").Show(s.DeadZone, s.Outer);
            Get<TextBlock>("DeadZoneText").Text = s.DeadZone == 0 ? L.T("No dead zone") : L.T("Dead zone {0}", Percent(s.DeadZone));
            Get<TextBlock>("ResponseText").Text = s.Bent ? L.T("drawn") : s.Curve == 0 ? L.T("original") : s.Curve > 0 ? L.T("more precise, {0}", Percent(s.Curve)) : L.T("faster, {0}", Percent(-s.Curve));
            Get<TextBlock>("OuterText").Text = L.T("Maximum at {0}", Percent(s.Outer));
            Get<TextBlock>("AntiDeadText").Text = s.AntiDead == 0 ? L.T("normal") : Percent(s.AntiDead);
            Get<Button>("Reset").IsEnabled = !s.IsDefault();
            live.Change(s);
            curve.Change(s);
        }

        static void Copy(StickSettings from, StickSettings to) { Fields.Copy(from, to); }

        public void Take(StickSettings from, string message)
        {
            var target = s;
            var old = new StickSettings();
            Copy(target, old);
            Copy(from, target);
            Edited();
            Say(message, L.T("Cancel"), () => { Copy(old, target); Edited(); });
        }

        protected override void Reset() { Take(new StickSettings(), L.T("Stick back to original")); }

        public void Show(bool isConnected, short x, short y, double now)
        {
            connected = isConnected;
            double tilt = StickSettings.Tilt(x, y);
            if (measureStart >= 0) { sumX += x / 327.67; sumY += y / 327.67; measured++; }
            live.Show(s, x, y);
            curve.Show(tilt);
            if (measureStart >= 0) { Measure(tilt, now); return; }
            var text = !isConnected ? L.T("Plug in the controller to see the result.") : L.T("You {0}   Game {1}", Percent(Math.Min(1, tilt) * 100), Percent(s.Respond(Math.Min(1, tilt)) * 100));
            if (liveText.Text != text) liveText.Text = text;
        }

        void Measure(double tilt, double now)
        {
            if (measureStart == 0) measureStart = now;
            worst = Math.Max(worst, tilt);
            liveText.Text = L.T("Let go of the stick, measuring…");
            if (connected && now - measureStart < MeasureMs) return;
            measureStart = -1;
            measure.IsEnabled = true;
            if (!connected || worst > .3) { Say(L.T("Measurement failed: the stick moved. Let go of it and try again."), isProblem: true); return; }
            int noise = (int)Math.Ceiling(worst * 100);
            int sideways = (int)Math.Round(sumX / measured), upwards = (int)Math.Round(sumY / measured);
            if (Math.Max(Math.Abs(sideways), Math.Abs(upwards)) >= WornFrom)
            {
                s.CentreX = sideways;
                s.CentreY = upwards;
                s.Repair();
                noise = Math.Max(1, noise - (int)Math.Sqrt(sideways * sideways + upwards * upwards));
                s.DeadZone = Math.Min(StickSettings.MaxDeadZone, noise + 2);
                Edited();
                ShowMore(true);
                Say(L.T("This stick doesn't rest in the middle: its centre was corrected, with a dead zone of {0}%.", s.DeadZone));
                return;
            }
            s.DeadZone = Math.Min(StickSettings.MaxDeadZone, noise + 2);
            Edited();
            Say(L.T("Dead zone set to {0}% (the stick moves by {1}% at rest).", s.DeadZone, noise));
        }
    }

    class TriggerCard : Card
    {
        TriggerSettings s = new TriggerSettings();
        readonly TriggerView live;
        readonly TextBlock liveText;
        bool on;

        // What the end of the travel does, or null, and the click that chooses it.
        public Func<string> FullAction = () => null;
        public event Action FullAsked;

        static readonly string[] Feels = { "FeelNone", "FeelStiff", "FeelClick", "FeelShake" };

        public TriggerCard(string title, string copyHelp, Say say) : base("Trigger.xaml", title, copyHelp, say)
        {
            live = Get<TriggerView>("Live"); liveText = Get<TextBlock>("LiveText");
            Pair(Get<Slider>("Start"), Get<Slider>("End"));
            HideMore();
            Watch(Get<Slider>("FullAt"), v => s.FullAt = v); Watch(Get<Slider>("StageMs"), v => s.StageMs = v);
            Get<Button>("FullAction").Click += (o, e) => { if (FullAsked != null) FullAsked(); };
            Get<Button>("StageChoice").Click += (o, e) =>
            {
                var menu = MainWindow.Menu((Button)o);
                foreach (TriggerStage stage in Enum.GetValues(typeof(TriggerStage))) { var x = stage; MainWindow.Add(menu, s.Stage == x ? "\uE73E" : "", NameOf(x), () => ChooseStage(x)); }
                menu.IsOpen = true;
            };
            Get<Button>("ReadyChoice").Click += (o, e) =>
            {
                var menu = MainWindow.Menu((Button)o);
                var now = Presets.Of(s);
                foreach (Presets.Trigger preset in Enum.GetValues(typeof(Presets.Trigger))) { var p = preset; MainWindow.Add(menu, now == p ? "\uE73E" : "", Presets.NameOf(p), () => ChooseReady(p)).ToolTip = Presets.HelpOf(p); }
                menu.IsOpen = true;
            };
            Watch(Get<Slider>("First"), v => { s.First = v; s.Repair(); }); Watch(Get<Slider>("Max"), v => { s.Max = v; s.Repair(); });
            Watch(Get<Slider>("Response"), v => s.Curve = v); Watch(Get<Slider>("Force"), v => s.Force = v);
            for (int i = 0; i < Feels.Length; i++) { var feel = (TriggerFeel)i; Get<RadioButton>(Feels[i]).Click += (o, e) => { s.Feel = feel; Edited(); }; }
            Watch(Get<Slider>("Start"), v => { s.Start = Math.Min(v, TriggerSettings.MaxStart); s.Repair(); });
            Watch(Get<Slider>("End"), v => { v = Math.Max(v, TriggerSettings.MinEnd); s.End = v; s.Start = Math.Min(s.Start, Math.Max(0, v - TriggerSettings.MinTravel)); });
            Watch(Get<CheckBox>("Instant"), v => { s.Instant = v; if (v && s.Start == 0) s.Start = 5; }); // 0 would fire on a trembling finger
        }

        internal void ChooseStage(TriggerStage stage) { s.Stage = stage; Edited(); }
        internal void ChooseReady(Presets.Trigger p) { Take(Presets.With(s, p), Presets.NameOf(p) + ". " + Presets.HelpOf(p)); }

        static string NameOf(TriggerStage stage)
        {
            return stage == TriggerStage.Replace ? L.T("is let go") : stage == TriggerStage.Choose ? L.T("is skipped when I am quick") : stage == TriggerStage.One ? L.T("only one of the two") : L.T("stays on");
        }

        // Also when the rules have changed.
        public void ShowStage()
        {
            var action = FullAction();
            var button = Get<Button>("FullAction");
            button.Content = action ?? L.T("Add");
            button.ToolTip = action != null ? L.T("Click to edit.") : L.T("Click to give it an action.");
            Shown("StageRow", action != null || s.Stage != TriggerStage.Both);
            Shown("StageMsRow", s.Stage == TriggerStage.Choose || s.Stage == TriggerStage.One);
            Get<Button>("StageChoice").Content = Ui.WithArrow(NameOf(s.Stage));
            Get<TextBlock>("StageHelp").Text = s.Stage == TriggerStage.Replace ? L.T("It ends when the trigger gets all the way.")
                : s.Stage == TriggerStage.Choose ? L.T("Pressed all the way at once, only the second action plays. Pressed gently first, both can.")
                : s.Stage == TriggerStage.One ? L.T("The first one reached decides, until you let go.") : L.T("It goes on while the trigger is pressed all the way.");
        }

        public void Open(TriggerSettings settings) { s = settings; CloseMore(); Fill(); ShowMore(s.HasMore()); }

        protected override void Fill()
        {
            Filling = true;
            Get<Slider>("Start").Value = s.Start; Get<Slider>("End").Value = s.End; Get<CheckBox>("Instant").IsChecked = s.Instant;
            Set("FullAt", s.FullAt, Percent(s.FullAt)); Set("StageMs", s.StageMs, s.StageMs + " ms");
            ShowStage();
            Set("First", s.First, s.First == 0 ? L.T("normal") : Percent(s.First)); Set("Max", s.Max, Percent(s.Max)); Set("Force", s.Force, Percent(s.Force));
            Set("Response", s.Curve, s.Curve == 0 ? L.T("original") : s.Curve > 0 ? L.T("more precise, {0}", Percent(s.Curve)) : L.T("faster, {0}", Percent(-s.Curve)));
            for (int i = 0; i < Feels.Length; i++) Get<RadioButton>(Feels[i]).IsChecked = (int)s.Feel == i;
            Shown("FeelRow", Labels.HeldDualSense || s.Feel != TriggerFeel.None);
            Shown("ForceRow", s.Feel != TriggerFeel.None);
            ShowMore(false);
            Filling = false;
            Get<RangeTrack>("Range").Show(s.Start, s.Instant ? 100 : s.End);
            var ready = Presets.Of(s);
            Get<Button>("ReadyChoice").Content = Ui.WithArrow(ready.HasValue ? Presets.NameOf(ready.Value) : L.T("Yours"));
            Get<TextBlock>("StartText").Text = L.T("Starts at {0}", Percent(s.Start));
            Get<TextBlock>("EndText").Text = s.Instant ? L.T("Full right away") : L.T("Full at {0}", Percent(s.End));
            Get<Slider>("End").IsEnabled = !s.Instant;
            Get<Slider>("End").Visibility = s.Instant ? Visibility.Hidden : Visibility.Visible;
            Get<Button>("Reset").IsEnabled = !s.IsDefault();
            live.Change(s);
        }

        static void Copy(TriggerSettings from, TriggerSettings to) { Fields.Copy(from, to); }

        public void Take(TriggerSettings from, string message)
        {
            var target = s;
            var old = new TriggerSettings();
            Copy(target, old);
            Copy(from, target);
            Edited();
            Say(message, L.T("Cancel"), () => { Copy(old, target); Edited(); });
        }

        protected override void Reset() { Take(new TriggerSettings(), L.T("Trigger back to original")); }

        public void Show(bool isConnected, byte level)
        {
            live.Show(s, level);
            var text = !isConnected ? L.T("Plug in the controller to see the result.") : L.T("You {0}   Game {1}", Percent(level / 2.55), Percent(s.Apply(level, ref on) / 2.55));
            if (liveText.Text != text) liveText.Text = text;
        }
    }
}
