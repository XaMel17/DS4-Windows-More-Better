using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace G7ProTurbo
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
        protected static string Percent(double v) { return L.T("{0}%", Math.Round(v)); }
    }

    class StickCard : Card
    {
        const double MeasureMs = 1500;
        static readonly int[] Curves = { 0, 50, -50 };
        static readonly string[] CurveNames = { "CurveLinear", "CurvePrecise", "CurveFast" };
        StickSettings s = new StickSettings();
        readonly StickView live;
        readonly CurveView curve;
        readonly TextBlock liveText;
        readonly Button measure;
        double measureStart = -1, worst;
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
                Get<RadioButton>(CurveNames[i]).Click += (o, e) => { s.Curve = value; Edited(); };
            }
            Watch(Get<Slider>("AntiDead"), v => s.AntiDead = v);
            Watch(Get<CheckBox>("InvertX"), v => s.InvertX = v);
            Watch(Get<CheckBox>("InvertY"), v => s.InvertY = v);
            curve.Dragged += Edited;
            measure.Click += (o, e) =>
            {
                if (!connected) { Say(L.T("Plug in the controller first."), isProblem: true); return; }
                measureStart = 0;
                worst = 0;
                measure.IsEnabled = false;
            };
        }

        public void Open(StickSettings settings) { s = settings; Fill(); }

        protected override void Fill()
        {
            Filling = true;
            Get<Slider>("DeadZone").Value = s.DeadZone; Get<Slider>("Response").Value = s.Curve;
            Get<Slider>("Outer").Value = s.Outer; Get<Slider>("AntiDead").Value = s.AntiDead;
            Get<CheckBox>("InvertX").IsChecked = s.InvertX; Get<CheckBox>("InvertY").IsChecked = s.InvertY;
            for (int i = 0; i < Curves.Length; i++) Get<RadioButton>(CurveNames[i]).IsChecked = s.Curve == Curves[i];
            Filling = false;
            Get<RangeTrack>("Range").Show(s.DeadZone, s.Outer);
            Get<TextBlock>("DeadZoneText").Text = s.DeadZone == 0 ? L.T("No dead zone") : L.T("Dead zone {0}", Percent(s.DeadZone));
            Get<TextBlock>("ResponseText").Text = s.Curve == 0 ? L.T("original") : s.Curve > 0 ? L.T("more precise, {0}", Percent(s.Curve)) : L.T("faster, {0}", Percent(-s.Curve));
            Get<TextBlock>("OuterText").Text = L.T("Maximum at {0}", Percent(s.Outer));
            Get<TextBlock>("AntiDeadText").Text = s.AntiDead == 0 ? L.T("normal") : Percent(s.AntiDead);
            Get<Button>("Reset").IsEnabled = !s.IsDefault();
            live.Change(s);
            curve.Change(s);
        }

        static void Copy(StickSettings from, StickSettings to)
        {
            to.DeadZone = from.DeadZone; to.Outer = from.Outer; to.Curve = from.Curve; to.AntiDead = from.AntiDead; to.InvertX = from.InvertX; to.InvertY = from.InvertY;
        }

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

        public TriggerCard(string title, string copyHelp, Say say) : base("Trigger.xaml", title, copyHelp, say)
        {
            live = Get<TriggerView>("Live"); liveText = Get<TextBlock>("LiveText");
            Pair(Get<Slider>("Start"), Get<Slider>("End"));
            Watch(Get<Slider>("Start"), v => { s.Start = Math.Min(v, TriggerSettings.MaxStart); s.Repair(); });
            Watch(Get<Slider>("End"), v => { v = Math.Max(v, TriggerSettings.MinEnd); s.End = v; s.Start = Math.Min(s.Start, Math.Max(0, v - TriggerSettings.MinTravel)); });
            Watch(Get<CheckBox>("Instant"), v => { s.Instant = v; if (v && s.Start == 0) s.Start = 5; }); // 0 would fire on a trembling finger
        }

        public void Open(TriggerSettings settings) { s = settings; Fill(); }

        protected override void Fill()
        {
            Filling = true;
            Get<Slider>("Start").Value = s.Start; Get<Slider>("End").Value = s.End; Get<CheckBox>("Instant").IsChecked = s.Instant;
            Filling = false;
            Get<RangeTrack>("Range").Show(s.Start, s.Instant ? 100 : s.End);
            Get<TextBlock>("StartText").Text = L.T("Starts at {0}", Percent(s.Start));
            Get<TextBlock>("EndText").Text = s.Instant ? L.T("Full right away") : L.T("Full at {0}", Percent(s.End));
            Get<Slider>("End").IsEnabled = !s.Instant;
            Get<Slider>("End").Visibility = s.Instant ? Visibility.Hidden : Visibility.Visible;
            Get<Button>("Reset").IsEnabled = !s.IsDefault();
            live.Change(s);
        }

        static void Copy(TriggerSettings from, TriggerSettings to) { to.Start = from.Start; to.End = from.End; to.Instant = from.Instant; }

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
