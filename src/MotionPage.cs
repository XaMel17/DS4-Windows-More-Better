using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace MoreBetter
{
    // Gyroscope and touchpad of a PS4 or PS5 controller, gyroscope of a GameSir one.
    class MotionPage
    {
        public readonly FrameworkElement Root = (FrameworkElement)Ui.Load("Motion.xaml");
        public event Action Changed;
        public event Action RemoveAsked;
        public event Action<bool> ServerAsked, KeepAsked, DirectAsked;
        public event Action<double> Measured;

        enum From { Nobody, Sony, GameSir, Other }

        static readonly Btn[] Holds = { Btn.LT, Btn.RT, Btn.LB, Btn.RB, Btn.L3, Btn.R3, Btn.A, Btn.B, Btn.X, Btn.Y, Btn.Up, Btn.Down, Btn.Left, Btn.Right, Btn.Touchpad };
        readonly RadioButton[] uses, whens, touches;
        readonly Button hold, more, keep, measure;
        readonly TextBlock live;
        readonly Say say;
        readonly MouseGyro mouse;
        readonly DirectGyro direct;
        internal readonly PadModel Model = new PadModel();
        GyroSettings gyro = new GyroSettings();
        TouchSettings touch = new TouchSettings();
        bool filling, open, received, found, kept, measured, measuring, waiting, fits, installed, nexus;
        From from;
        DirectGyro.Step step;

        T Get<T>(string name) where T : class
        {
            var x = Root.FindName(name) as T;
            if (x == null) throw new InvalidOperationException("Missing from Motion.xaml: " + name);
            return x;
        }

        public MotionPage(Say say, MouseGyro mouse, DirectGyro direct, bool measured)
        {
            this.say = say;
            this.mouse = mouse;
            this.direct = direct;
            this.measured = measured;
            uses = new[] { "GyroGame", "GyroMouse", "GyroStick", "GyroWheel" }.Select(Get<RadioButton>).ToArray();
            whens = new[] { "WhenAlways", "WhenHeld", "WhenNot" }.Select(Get<RadioButton>).ToArray();
            touches = new[] { "TouchGame", "TouchMouse", "TouchStick" }.Select(Get<RadioButton>).ToArray();
            hold = Get<Button>("GyroButton"); more = Get<Button>("More"); live = Get<TextBlock>("GyroLive");
            Choice(uses, i => gyro.Use = (GyroUse)i);
            Choice(whens, i => gyro.When = (GyroWhen)i);
            Choice(touches, i => touch.Use = (TouchUse)i);
            Watch("GyroSpeed", v => gyro.Speed = v); Watch("Angle", v => gyro.Angle = v); Watch("Vertical", v => gyro.Vertical = v);
            Watch("Still", v => gyro.Still = v); Watch("Smooth", v => gyro.Smooth = v); Watch("First", v => gyro.First = v); Watch("TouchSpeed", v => touch.Speed = v);
            Switch("Lean", on => gyro.Lean = on); Switch("InvertX", on => gyro.InvertX = on); Switch("InvertY", on => gyro.InvertY = on);
            Switch("Tap", on => touch.Tap = on); Switch("Scroll", on => touch.Scroll = on);
            more.Click += (s, e) => { open = !open; Fill(); };
            hold.Click += (s, e) => HoldMenu();
            keep = Get<Button>("Keep"); measure = Get<Button>("Measure");
            keep.Click += (s, e) => { waiting = true; Fill(); if (KeepAsked != null) KeepAsked(!kept); };
            measure.Click += (s, e) => MeasureSpeed();
            Get<ContentControl>("ModelHost").Content = Model;
            Get<Button>("Recenter").Click += (s, e) => Model.Recenter();
            Get<Button>("DirectOn").Click += (s, e) => { bool on = step == DirectGyro.Step.Off; waiting = on && !installed; Fill(); if (DirectAsked != null) DirectAsked(on); };
            Get<Button>("UseNexus").Click += (s, e) => { nexus = !nexus; Fill(); };
            Get<Button>("RemoveService").Click += (s, e) => { waiting = true; Fill(); if (RemoveAsked != null) RemoveAsked(); };
            Get<Button>("ResetGyro").Click += (s, e) => Reset();
            var server = Get<CheckBox>("Server");
            server.Click += (s, e) => { if (ServerAsked != null) ServerAsked(server.IsChecked == true); };
        }

        void Choice(RadioButton[] buttons, Action<int> set) { for (int i = 0; i < buttons.Length; i++) { int n = i; buttons[i].Click += (s, e) => { set(n); Touched(); }; } }
        void Watch(string name, Action<int> set) { var bar = Get<Slider>(name); bar.ValueChanged += (s, e) => { if (filling) return; set((int)Math.Round(bar.Value)); Touched(); }; }
        void Switch(string name, Action<bool> set) { var box = Get<CheckBox>(name); box.Click += (s, e) => { set(box.IsChecked == true); Touched(); }; }

        void Touched() { Fill(); if (Changed != null) Changed(); }

        void HoldMenu()
        {
            var menu = MainWindow.Menu(hold);
            foreach (var b in Holds.Where(b => b != Btn.Touchpad || Labels.HeldPlayStation)) { var button = b; MainWindow.Add(menu, gyro.Button == b ? "\uE73E" : "", Labels.Long(b), () => ChooseButton(button)); }
            menu.IsOpen = true;
        }

        void MeasureSpeed()
        {
            if (!measuring) { measuring = true; mouse.StartMeasure(); }
            else if (!mouse.Measure()) say(L.T("Not enough movement. Turn the controller by a quarter, then click Done."), isProblem: true);
            else
            {
                measuring = false;
                measured = true;
                if (Measured != null) Measured(mouse.Scale);
                say(L.T("Speed measured"));
            }
            Fill();
        }

        // The answer of Windows to KeepAsked has come.
        public void Answered() { waiting = false; Fill(); }

        internal void ChooseButton(Btn b) { gyro.Button = b; Touched(); }

        void Reset()
        {
            var old = new GyroSettings();
            var target = gyro;
            Fields.Copy(target, old);
            Fields.Copy(new GyroSettings(), target);
            Touched();
            say(L.T("Gyroscope back to original"), L.T("Cancel"), () => { Fields.Copy(old, target); Touched(); });
        }

        public void Open(GyroSettings g, TouchSettings t) { gyro = g; touch = t; Fill(); }

        static void Shown(FrameworkElement x, bool on) { x.Visibility = on ? Visibility.Visible : Visibility.Collapsed; }

        void Set(string name, int value, string text) { Get<Slider>(name).Value = value; Get<TextBlock>(name + "Text").Text = text; }
        static string Percent(int v) { return L.T("{0}%", v); }

        public void Fill()
        {
            filling = true;
            bool stick = gyro.Use == GyroUse.Stick, wheel = gyro.Use == GyroUse.Wheel;
            // What the controller does by itself has no settings here.
            bool alone = from == From.GameSir && step == DirectGyro.Step.Off && (wheel || gyro.Use == GyroUse.Mouse && !kept);
            for (int i = 0; i < uses.Length; i++) uses[i].IsChecked = (int)gyro.Use == i;
            for (int i = 0; i < whens.Length; i++) whens[i].IsChecked = (int)gyro.When == i;
            for (int i = 0; i < touches.Length; i++) touches[i].IsChecked = (int)touch.Use == i;
            Set("GyroSpeed", gyro.Speed, Percent(gyro.Speed));
            Set("Angle", gyro.Angle, gyro.Angle + "°");
            Set("Vertical", gyro.Vertical, Percent(gyro.Vertical));
            Set("Still", gyro.Still, gyro.Still == 0 ? L.T("none") : L.T("{0}° per second", gyro.Still));
            Set("Smooth", gyro.Smooth, gyro.Smooth == 0 ? L.T("none") : gyro.Smooth + " ms");
            Set("First", gyro.First, gyro.First == 0 ? L.T("none") : Percent(gyro.First));
            Set("TouchSpeed", touch.Speed, Percent(touch.Speed));
            Get<CheckBox>("Lean").IsChecked = gyro.Lean; Get<CheckBox>("InvertX").IsChecked = gyro.InvertX; Get<CheckBox>("InvertY").IsChecked = gyro.InvertY;
            Get<CheckBox>("Tap").IsChecked = touch.Tap; Get<CheckBox>("Scroll").IsChecked = touch.Scroll;
            filling = false;

            Shown(Get<FrameworkElement>("GyroRow"), gyro.Use != GyroUse.Game && !alone);
            Shown(Get<FrameworkElement>("GyroSpeedRow"), !wheel);
            Shown(Get<FrameworkElement>("AngleRow"), wheel);
            Shown(Get<FrameworkElement>("AimRow"), !wheel);
            Shown(Get<FrameworkElement>("FirstRow"), stick);
            Shown(Get<FrameworkElement>("InvertY"), !wheel);
            Shown(Get<FrameworkElement>("Lean"), from != From.GameSir || step != DirectGyro.Step.Off);
            Shown(Get<FrameworkElement>("MoreRow"), open);
            Shown(Get<FrameworkElement>("TouchRow"), touch.Use != TouchUse.Game);
            Shown(Get<FrameworkElement>("TouchMouseRow"), touch.Use == TouchUse.Mouse);
            Shown(hold, gyro.When != GyroWhen.Always);
            Shown(Get<FrameworkElement>("ResetGyro"), !gyro.IsDefault());
            hold.Content = Ui.WithArrow(Labels.Long(gyro.Button));
            more.Content = open ? L.T("Fewer settings") : L.T("More settings");
            more.Tag = open ? "\uE70E" : "\uE70D";
            Get<TextBlock>("GyroHelp").Text = gyro.Use == GyroUse.Game ? (Labels.PlayStation ? L.T("Sent as it is: the game sees the gyroscope of a PS4 controller.") : L.T("Only reaches the game when it sees a PS4 controller (Options)."))
                : alone ? (wheel ? L.T("In GameSir Nexus, open Motion, then Tilt, and choose Output: Left stick. The game receives it through the tool.")
                    : L.T("The controller moves the mouse by itself, with the speed and the button chosen in Nexus. Keep the movements for the tool to choose them here."))
                : gyro.Use == GyroUse.Mouse ? L.T("Turn the controller to move the mouse. Precise, in games that accept a mouse and a controller together.")
                : stick ? L.T("Turn the controller to move the right stick, on top of your thumb.") : L.T("Tilt the controller like a steering wheel to move the left stick.");
            Get<TextBlock>("TouchHelp").Text = touch.Use == TouchUse.Game ? L.T("The game receives the touchpad when it sees a PS4 controller. Each part of it can also trigger a rule.")
                : touch.Use == TouchUse.Mouse ? L.T("Slide to move the mouse, press for a left click, press with two fingers for a right click.") : L.T("Slide to turn the view, like the right stick.");
            FillSource();
        }

        void FillSource()
        {
            bool other = from == From.Other, gameSir = from == From.GameSir, ready = received && gameSir;
            Shown(Get<FrameworkElement>("NoMotion"), other);
            FillDirect(gameSir);
            Shown(Get<FrameworkElement>("Nexus"), gameSir && step == DirectGyro.Step.Off && (!fits || nexus || ready));
            Shown(Get<FrameworkElement>("GyroCard"), !other);
            Shown(Get<FrameworkElement>("TouchCard"), !other && !gameSir);
            Shown(Get<FrameworkElement>("ServerCard"), !other);
            Shown(Get<FrameworkElement>("NexusDone"), ready);
            Shown(Get<FrameworkElement>("NexusSteps"), !ready);
            Shown(Get<FrameworkElement>("KeepRow"), found && (ready || kept));
            Shown(Get<FrameworkElement>("MeasureRow"), ready);
            Get<TextBlock>("NexusTitle").Text = ready ? L.T("Gyroscope received") : L.T("Turn on the gyroscope in GameSir Nexus");
            Get<TextBlock>("KeepTitle").Text = kept ? L.T("The movements are kept for the tool") : L.T("The movements also move the pointer of Windows");
            Get<TextBlock>("KeepText").Text = kept ? L.T("The mouse buttons chosen in Nexus go through the tool too.") : L.T("Keep them for the tool alone, so that games don't get them twice. Windows asks for your permission, once for each USB port.");
            keep.Content = waiting ? L.T("Waiting for Windows") : kept ? L.T("Give them back") : L.T("Keep them");
            keep.IsEnabled = !waiting;
            Get<TextBlock>("MeasureText").Text = measuring ? L.T("Lay it flat on a table, turn it by a quarter, then click Done.")
                : measured ? L.T("Measured. Do it again if you change the speed in Nexus.") : L.T("Measure it once, so that a quarter turn is a quarter turn in the game.");
            measure.Content = measuring ? L.T("Done") : measured ? L.T("Measure again") : L.T("Measure");
        }

        void FillDirect(bool gameSir)
        {
            bool off = step == DirectGyro.Step.Off, live = step == DirectGyro.Step.Live;
            Shown(Get<FrameworkElement>("Direct"), gameSir && fits);
            Shown(Get<FrameworkElement>("DirectDone"), live);
            Get<TextBlock>("DirectTitle").Text = off ? L.T("Turn on the gyroscope") : live ? L.T("Gyroscope received")
                : step == DirectGyro.Step.Silent ? L.T("The controller doesn't answer") : step == DirectGyro.Step.NoService ? L.T("The service doesn't start") : L.T("The controller is changing mode, one moment.");
            Get<TextBlock>("DirectText").Text = off ? L.T("The tool reads it straight from the controller, without GameSir Nexus. The controller disconnects for a few seconds, then comes back by itself.") + (installed ? "" : " " + L.T("Windows asks for your permission once: it adds a small service that only reads the movements."))
                : live ? L.T("Read straight from the controller. The rear buttons come the same way, without giving them a key in Nexus.")
                : step == DirectGyro.Step.Silent ? L.T("Unplug it for ten seconds, then plug it back in. If GameSir Nexus is open, close it.")
                : step == DirectGyro.Step.NoService ? L.T("Turn the gyroscope off, remove the service, then turn it on again.") : L.T("It disconnects for a few seconds, then comes back by itself.");
            var on = Get<Button>("DirectOn");
            on.Content = waiting ? L.T("Waiting for Windows") : off ? L.T("Turn on") : L.T("Turn off");
            on.Style = Ui.Res<Style>(off ? "Primary" : "Button");
            on.IsEnabled = !waiting;
            Shown(Get<FrameworkElement>("DirectLinks"), off);
            Shown(Get<FrameworkElement>("UseNexus"), !received);
            Get<Button>("UseNexus").Content = nexus ? L.T("Hide the steps in GameSir Nexus") : L.T("Use GameSir Nexus instead");
            Shown(Get<FrameworkElement>("RemoveService"), installed && !waiting);
        }

        public void Show(PadInfo pad, bool mouseFound, bool mouseKept, Senses s, bool off, double time, Pad input, ICollection<string> rear, ICollection<string> has, System.Windows.Media.Color? light)
        {
            var now = pad == null ? From.Nobody : pad.IsPlayStation ? From.Sony : pad.IsGameSir ? From.GameSir : From.Other;
            bool heard = mouse.Received, there = direct.Installed, fit = DirectGyro.Fits(pad) || pad == null && fits;
            var at = direct.Now;
            if (at != step || there != installed || fit != fits || now != from || heard != received || mouseFound != found || mouseKept != kept)
            {
                if (now != from || !heard) measuring = false;
                step = at; installed = there; fits = fit; from = now; received = heard; found = mouseFound; kept = mouseKept;
                Fill();
            }
            var about = pad != null && pad.Vid == Models.Microsoft ? L.T("The Xbox controllers made by Microsoft have no gyroscope.") : L.T("This controller doesn't send its movements to the PC.");
            var box = Get<TextBlock>("NoMotionText");
            if (box.Text != about) box.Text = about;
            bool live = step == DirectGyro.Step.Live;
            bool moving = s.HasMotion && from != From.Other;
            Shown(Get<FrameworkElement>("ModelCard"), moving);
            if (moving) Model.Show(time, s, input, rear, has, from == From.Sony, light);
            var text = from == From.GameSir && !live ? (heard ? L.T("Turning {0}° per second", Math.Round(Math.Sqrt(s.Yaw * s.Yaw + s.Pitch * s.Pitch))) : "")
                : from != From.Sony && !live ? "" : !s.HasMotion ? L.T("No movement received from this controller.")
                : L.T("Turning {0}° per second, leaning {1}°, front {2}°", Math.Round(Math.Abs(s.Yaw)), Math.Round(s.LeanRight), Math.Round(s.LeanUp));
            if (off && text.Length > 0) text = L.T("Turned off by a rule.") + " " + text;
            if (this.live.Text != text) this.live.Text = text;
            Shown(this.live, text.Length > 0);
        }

        public void ShowServer(bool on) { Get<CheckBox>("Server").IsChecked = on; }
    }
}
