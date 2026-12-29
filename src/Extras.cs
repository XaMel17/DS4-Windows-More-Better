using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MoreBetter
{
    // Opens the tool with Windows, for this user only.
    static class WithWindows
    {
        public const string Argument = "--tray";
        const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "DS4 Windows More Better", OldName = "G7 Pro Turbo";

        static string Command { get { return "\"" + System.Windows.Forms.Application.ExecutablePath + "\" " + Argument; } }

        public static bool Get()
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Key)) return k != null && k.GetValue(Name) != null;
        }

        public static void Set(bool on)
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Key))
                if (on) k.SetValue(Name, Command); else k.DeleteValue(Name, false);
        }

        // The exe may have been moved or replaced by a newer one since, or by this one when it had another name.
        public static void Follow()
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Key, true))
            {
                if (k != null && k.GetValue(OldName) != null) { k.SetValue(Name, Command); k.DeleteValue(OldName, false); }
                if (k != null && k.GetValue(Name) != null && (string)k.GetValue(Name) != Command) k.SetValue(Name, Command);
            }
        }
    }

    public partial class MainWindow
    {
        const double BatteryMs = 5000;
        static readonly int[] IdleMinutes = { 0, 5, 15, 30 }, AlertLevels = { 10, 15, 20, 30 };
        TextBlock readings;
        bool openingProfile;
        byte[] countedMotion;
        int motions;
        double motionsFrom, motionRate;
        readonly Senses senses = new Senses();
        readonly Calibrator calibrator = new Calibrator();
        MotionPage motion;
        MotionServer server;
        CheckBox withWindows, notices, noticeShake, offOnStop, lightPerProfile, batteryAlert, swapMotors, endVibration;
        double nextBattery;
        string gyroPad;
        bool directSeen;
        Color? shownLight;

        internal MotionPage MotionTab { get { return motion; } }

        void BuildExtras()
        {
            if (config.GyroScale > 0) pads.FromMouse.Scale = config.GyroScale;
            motion = new MotionPage(Toast, pads.FromMouse, pads.Direct, config.GyroScale > 0);
            Get<ContentControl>("MotionHost").Content = motion.Root;
            motion.Changed += Tuned;
            motion.ServerAsked += on => { config.MotionServer = on; UseServer(); SaveConfig(); };
            motion.Measured += scale => { config.GyroScale = scale; SaveConfig(); };
            motion.KeepAsked += KeepGyro;
            motion.DirectAsked += UseDirect;
            motion.RemoveAsked += RemoveDirect;
            motion.CentreAsked += () => { var h = host; if (h != null) h.Centre(); senses.Centre(); };
            pads.Direct.Held += names => Play(RawInput.DirectButtons, names.Where(directNames.ContainsKey).Select(n => directNames[n]).ToList());
            raw.Moved += (x, y, slot) => { if (pads.GyroSlot < 0 || slot < 0 || slot == pads.GyroSlot) pads.FromMouse.Add(x, y, true); };
            services.MouseSide.Moved += (x, y) => pads.FromMouse.Add(x, y, false);
            services.MouseSide.Held += buttons => Play(RawInput.KeptMouse, buttons);
            swapMotors = Option("SwapMotors", on => { config.Profile.SwapMotors = on; Tuned(); });
            endVibration = Option("EndVibration", on => { config.Profile.EndVibration = on; Tuned(); });
            Option("MouseRush", on => { config.Profile.MouseRush = on; Tuned(); });
            Option("KeysOnly", on => { config.Profile.NoPad = on; Tuned(); });
            Get<Slider>("Debounce").ValueChanged += (s, e) => { if (openingProfile) return; config.Profile.Debounce = (int)Get<Slider>("Debounce").Value; Tuned(); };
            Get<Slider>("MouseSpeed").ValueChanged += (s, e) => { if (openingProfile) return; config.Profile.MouseSpeed = (int)Get<Slider>("MouseSpeed").Value; Tuned(); };
            var levels = Get<Panel>("AlertChoice").Children.Cast<RadioButton>().ToArray();
            for (int i = 0; i < AlertLevels.Length; i++) { int at = AlertLevels[i]; levels[i].Click += (s, e) => { config.AlertAt = at; SaveConfig(); }; }
            readings = Get<TextBlock>("Readings");
            Get<Button>("ShowReadings").Click += (s, e) => { readings.Visibility = readings.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible; NameReadings(); };
            BuildUpdates();
            BuildJoin();
            BuildTogether();
            BuildSound();
            BuildMotors();
            BuildCode();
            BuildPace();
            offOnStop = Option("OffOnStop", on => { config.OffOnStop = on; SaveConfig(); });
            BuildOver();
            batteryAlert = Option("BatteryAlert", on => { config.BatteryAlert = on; SaveConfig(); });
            lightPerProfile = Option("LightPerProfile", on =>
            {
                config.LightPerProfile = on;
                if (on && config.Profile.Light.Length == 0) config.Profile.Light = config.Light;
                ShowLight();
                SaveConfig();
            });
            withWindows = Option("WithWindows", on =>
            {
                try { services.SetWithWindows(on); }
                catch (Exception e)
                {
                    if (!(e is UnauthorizedAccessException || e is System.Security.SecurityException || e is IOException)) throw;
                    withWindows.IsChecked = !on;
                    Toast(e.Message, isProblem: true);
                }
            });
            for (int i = 0; i < IdleMinutes.Length; i++)
            {
                int minutes = IdleMinutes[i];
                IdleButton(i).Click += (s, e) => { config.IdleMinutes = minutes; SaveConfig(); };
            }
            editor.Profiles = () => config.Profiles.Select(p => p.Name);
            editor.AskProgram = () => services.AskProgram(this);
            UseServer();
        }

        // Buttons read outside Windows, on the controller that has the gyroscope.
        void Play(int from, ICollection<string> buttons) { if (pads.GyroSlot >= 0) raw.Hold(from, buttons, pads.GyroSlot); else raw.Hold(from, buttons); }

        async void KeepGyro(bool keep)
        {
            int code = await System.Threading.Tasks.Task.Run(() => services.MouseSide.Change(keep));
            nextSlow = 0;
            motion.Answered();
            if (code == MouseSide.Cancelled) return;
            Toast(code == 0 ? (keep ? L.T("The movements are kept for the tool") : L.T("The movements move the pointer of Windows again"))
                : code == MouseSide.Restart ? L.T("Restart Windows to finish.")
                : code == MouseSide.NotReadable ? L.T("Windows doesn't let the tool read these movements. Everything was put back.")
                : L.T("Windows refused the change (error {0}).", code), isProblem: code != 0);
        }

        async void UseDirect(bool on)
        {
            if (on && !pads.Direct.Installed)
            {
                int code = await System.Threading.Tasks.Task.Run(() => pads.Direct.Change(true));
                motion.Answered();
                if (code == MouseSide.Cancelled) return;
                if (code != 0) { Toast(L.T("Windows refused the change (error {0}).", code), isProblem: true); return; }
                var pad = Seen;
                try { await System.Threading.Tasks.Task.Run(() => { lock (hidGate) if (wantHidden && pad != null) hidHide.Hide(exe, pad); }); } // the service must see it too
                catch (Exception e) { Problem(e.Message); }
            }
            config.DirectGyro = on;
            SaveConfig();
            nextSlow = 0;
        }

        async void RemoveDirect()
        {
            pads.Direct.Watch(null, false);
            int code = await System.Threading.Tasks.Task.Run(() => pads.Direct.Change(false));
            motion.Answered();
            if (code == MouseSide.Cancelled) return;
            Toast(code == 0 ? L.T("The service was removed") : L.T("Windows refused the change (error {0}).", code), isProblem: code != 0);
        }

        void ShowMotion(bool connected, double now, Pad input, ICollection<string> rearDown)
        {
            var h = host;
            ShowCalibration();
            motion.Show(connected ? Seen : null, services.MouseSide.Found, services.MouseSide.Kept, senses, h != null && h.GyroOff, now, input, rearDown, RearOwned, shownLight, pads.Phones.MuteOf(Slot), pads.Phones.BrowserOf(Slot));
        }

        RadioButton IdleButton(int i) { return (RadioButton)Get<Panel>("IdleChoice").Children[i]; }

        CheckBox Option(string name, Action<bool> set)
        {
            var box = Get<CheckBox>(name);
            box.Click += (s, e) => set(box.IsChecked == true);
            return box;
        }

        void ShowExtras()
        {
            offOnStop.IsChecked = config.OffOnStop;
            UsePace();
            ShowOver();
            batteryAlert.IsChecked = config.BatteryAlert;
            lightPerProfile.IsChecked = config.LightPerProfile;
            withWindows.IsChecked = services.WithWindows();
            for (int i = 0; i < IdleMinutes.Length; i++) IdleButton(i).IsChecked = IdleMinutes[i] == config.IdleMinutes;
            Get<FrameworkElement>("BluetoothBox").Visibility = Labels.HeldPlayStation ? Visibility.Visible : Visibility.Collapsed;
            motion.ShowServer(server != null);
            var levels = Get<Panel>("AlertChoice").Children.Cast<RadioButton>().ToArray();
            for (int i = 0; i < AlertLevels.Length; i++) levels[i].IsChecked = AlertLevels[i] == config.AlertAt;
            NameReadings();
            ShowUpdate();
            Get<CheckBox>("JoyConsApart").IsChecked = config.JoyConsApart;
            pads.Apart = config.JoyConsApart;
            ShowSearch();
        }

        void NameReadings() { Get<Button>("ShowReadings").Content = readings.IsVisible || readings.Visibility == Visibility.Visible ? L.T("Hide") : L.T("Show"); }

        // Numbers only, for someone who wants to check the controller itself.
        void ShowReadings(bool connected, double now, Pad p)
        {
            var tuned = TunedNow;
            var motion = connected ? calibrator.Fix(tuned, pads.Motion(Slot)) : null;
            if (!ReferenceEquals(motion, countedMotion)) { countedMotion = motion; motions++; }
            if (now - motionsFrom >= 1000) { motionRate = motions * 1000 / (now - motionsFrom); motions = 0; motionsFrom = now; }
            var copy = p;
            senses.Read(now, ref copy, motion, pads.Corrected(Slot), tuned);
            Func<short, string> axis = v => (v / 327.67).ToString("0.0", L.Culture).PadLeft(7) + " %";
            var lines = new List<string> { L.T("Left stick").PadRight(16) + axis(p.LX) + axis(p.LY), L.T("Right stick").PadRight(16) + axis(p.RX) + axis(p.RY), L.T("Triggers").PadRight(16) + p.LT.ToString().PadLeft(7) + "  " + p.RT.ToString().PadLeft(7) };
            if (senses.HasMotion)
            {
                Func<double, string> number = v => v.ToString("0.0", L.Culture).PadLeft(7) + "  ";
                lines.Add(L.T("Turning, °/s").PadRight(16) + number(senses.Pitch) + number(senses.Yaw) + number(senses.Roll));
                lines.Add(L.T("Gravity, g").PadRight(16) + string.Concat(senses.G.Select(g => g.ToString("0.00", L.Culture).PadLeft(7) + "  ")));
            }
            for (int i = 0; i < 2; i++) if (senses.Fingers[i].Down) lines.Add(L.T("Finger {0}", i + 1).PadRight(16) + senses.Fingers[i].X.ToString().PadLeft(7) + "  " + senses.Fingers[i].Y.ToString().PadLeft(7));
            if (motionRate >= 1 && motion != null) lines.Add(L.T("At least {0} messages per second", Math.Round(motionRate)));
            readings.Text = connected ? string.Join("\n", lines) : L.T("Plug in the controller first.");
        }

        void OpenExtras(Profile p)
        {
            openingProfile = true;
            Get<Slider>("Debounce").Value = p.Debounce;
            Get<Slider>("MouseSpeed").Value = p.MouseSpeed;
            Get<CheckBox>("MouseRush").IsChecked = p.MouseRush;
            Get<CheckBox>("KeysOnly").IsChecked = p.NoPad;
            OpenSound(p.Sound);
            OpenMotors(p);
            openingProfile = false;
            motion.Open(p.Gyro, p.Touch);
            swapMotors.IsChecked = p.SwapMotors;
            endVibration.IsChecked = p.EndVibration;
        }

        internal static string ReadProgram(Window owner)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = L.T("Programs (*.exe;*.lnk;*.bat)|*.exe;*.lnk;*.bat"), DereferenceLinks = false };
            return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
        }

        internal static void RunProgram(string path, bool unlessRunning)
        {
            if (unlessRunning)
            {
                var same = Process.GetProcessesByName(System.IO.Path.GetFileNameWithoutExtension(path));
                foreach (var p in same) p.Dispose();
                if (same.Length > 0) return;
            }
            using (Process.Start(new ProcessStartInfo(path) { WorkingDirectory = System.IO.Path.GetDirectoryName(path) })) { }
        }

        void Launch(string path, bool unlessRunning)
        {
            try { services.Launch(path, unlessRunning); }
            catch (Exception e)
            {
                if (!(e is System.ComponentModel.Win32Exception || e is IOException || e is ArgumentException || e is InvalidOperationException)) throw;
                Toast(L.T("This program can't be started: {0}", e.Message), isProblem: true);
            }
        }

        // Also seen when the window is behind a game.
        void Notify(string text, string sign = SignPad, Seat of = null)
        {
            Toast(text);
            Over(text, sign, of);
        }

        // A special action asked by a rule, for the controller that has it.
        void Do(Seat s, Rule rule)
        {
            var h = s.Host;
            if (h == null || EditorOpen) return;
            var mine = ProfileOf(s);
            int i = config.Profiles.IndexOf(mine), n = config.Profiles.Count;
            switch (rule.Action)
            {
                case Act.Profile:
                    var wanted = config.Profiles.FirstOrDefault(p => p.Name == rule.Argument);
                    if (wanted == null) Toast(L.T("There is no profile “{0}” any more.", rule.Argument), isProblem: true);
                    else if (wanted != mine) Change(s, wanted);
                    break;
                case Act.Hold:
                    if (config.Profiles.All(p => p.Name != rule.Argument)) Toast(L.T("There is no profile “{0}” any more.", rule.Argument), isProblem: true);
                    break;
                case Act.Next: if (n > 1) Change(s, config.Profiles[(i + 1) % n]); break;
                case Act.Previous: if (n > 1) Change(s, config.Profiles[(i + n - 1) % n]); break;
                case Act.Run: Launch(rule.Argument, false); break;
                case Act.Battery: nextBattery = 0; ReadBattery(); Notify(Of(s, s.Battery < 0 ? L.T("This controller doesn't give its battery level.") : L.T("Battery: {0}", BatteryText(s))), SignBattery, s); break;
                case Act.Gyro: Notify(Of(s, h.GyroOff ? L.T("Gyroscope off") : L.T("Gyroscope on")), SignTurn, s); break;
                case Act.Overlay: ShowPadOver(!config.PadOver); break;
                case Act.Off: var leaving = SendAway(s); break;
            }
        }

        void Change(Seat s, Profile p)
        {
            Give(s, p);
            Notify(Of(s, L.T("Profile “{0}”", p.Name)), SignPad, s);
        }

        // The one shown changes the whole window, another one only plays differently.
        void Give(Seat s, Profile p)
        {
            if (s == chosen) { SwitchProfile(p, null); return; }
            s.Setup.Profile = p.Name;
            if (s.Host != null) s.Host.SetProfile(p, config.Profiles, RearOf(s));
            SaveConfig();
            ShowPads();
            if (p.Program.Length > 0) Launch(p.Program, true);
        }

        void RecoilAdjusted(Rule rule, int notches)
        {
            if (!config.Profiles.Any(p => p.Rules.Contains(rule))) return;
            rule.Adjust(notches);
            var steps = RecoilText.Parse(rule.Recoil);
            var text = L.T("Recoil: strength {0}%", steps.Count == 1 ? steps[0].Down : rule.Power);
            Toast(text);
            Over(text, SignAim, null, false); // felt already
            if (!EditorOpen) BuildRules();
            saveTimer.Stop();
            saveTimer.Start();
        }

        string BatteryText() { return BatteryText(chosen); }
        static string BatteryText(Seat s) { return L.T("{0}%", s.Battery) + (s.Charging ? " " + L.T("(charging)") : ""); }

        void ReadBattery()
        {
            double now = clock.Elapsed.TotalMilliseconds;
            if (now < nextBattery) return;
            nextBattery = now + BatteryMs;
            var list = pads.List();
            var moving = GyroSeat;
            foreach (var s in seats)
            {
                int slot = s.Slot;
                var pad = slot < 0 ? null : list.FirstOrDefault(p => p.Slot == slot);
                s.Battery = pad == null ? -1 : pad.Battery;
                s.Charging = pad != null && pad.Charging;
                if (pad != null && s.Battery < 0 && s == moving && pads.Direct.Live) { s.Battery = pads.Direct.Battery; s.Charging = pads.Direct.Charging; }
                if (pad != null) { s.Pad.Battery = s.Battery; s.Pad.Charging = s.Charging; }
                bool low = s.Battery >= 0 && s.Battery <= config.AlertAt && !s.Charging;
                if (low && !s.LowTold && config.BatteryAlert) Notify(Of(s, L.T("The battery of the controller is low: {0}%", s.Battery)), SignBattery, s);
                s.LowTold = low || s.LowTold && s.Battery < 0;
            }
        }

        // Every 400 ms.
        void WatchExtras(double now)
        {
            ReadBattery();
            if (!loading && now >= nextUpdate) { LookForUpdate(nextUpdate == 0); nextUpdate = now + 3600000; }
            var seat = GyroSeat;
            var moving = seat != null ? seat.Pad : Several ? null : Seen;
            if (moving != null && moving.Id != gyroPad) { gyroPad = moving.Id; pads.FromMouse.Forget(); }
            services.MouseSide.Watch(moving);
            pads.Direct.Watch(moving, config.DirectGyro);
            if (pads.Direct.Live != directSeen) { directSeen = !directSeen; nextBattery = 0; BuildRear(); }
            if (config.IdleMinutes <= 0) return;
            foreach (var s in seats.Where(x => x.Slot >= 0 && now >= x.NextTurnOff && pads.RestingMs(x.Slot) > config.IdleMinutes * 60000)) { s.NextTurnOff = now + 10000; pads.TurnOff(s.Slot); }
        }

        internal string LightChosen
        {
            get { return config.LightPerProfile ? config.Profile.Light : config.Light; }
            set { if (config.LightPerProfile) config.Profile.Light = value; else config.Light = value; }
        }

        string LightOf(Seat s) { return !config.LightPerProfile ? config.Light : (s.Host != null && s.Host.Layer != null ? s.Host.Layer : ProfileOf(s)).Light; }

        void ShowLightNow(double now)
        {
            foreach (var s in seats.Where(x => x.Slot >= 0 && x.Pad.IsPlayStation))
            {
                var light = LightShow.At(LightOf(s), now, s.Battery, s.Charging, s.Host != null ? s.Host.GameLight : null, config.BatteryAlert, config.AlertAt);
                pads.SetLight(s.Slot, s.Setup.Off ? null : light);
                if (s != chosen || light == shownLight) continue;
                shownLight = light;
                padView.LightBar = map.View.LightBar = light;
                if (padOver != null) padOver.Picture.Light = light;
            }
        }

        bool LightMoves { get { return seats.Any(s => s.Slot >= 0 && s.Pad.IsPlayStation && (LightShow.Moves(LightOf(s)) || s.Battery >= 0 && s.Battery <= config.AlertAt)); } }

        void UseFeel()
        {
            foreach (var s in seats.Where(x => x.Slot >= 0))
            {
                var p = ProfileOf(s);
                bool on = state == RunState.Running && s.Host != null && !Simple;
                pads.Feel(s.Slot, on ? p.LeftTrigger : new TriggerSettings(), on ? p.RightTrigger : new TriggerSettings());
            }
        }

        void UseServer()
        {
            if (config.MotionServer && server == null)
            {
                try { server = services.NewServer(); }
                catch (System.Net.Sockets.SocketException e) { config.MotionServer = false; Toast(L.T("The motion server can't start: {0}", e.Message), isProblem: true); }
            }
            else if (!config.MotionServer && server != null) { server.Dispose(); server = null; }
            foreach (var h in Hosts) h.Server = server;
            motion.ShowServer(server != null);
        }

        // Straight next to the clock, when Windows opens the tool.
        internal void StartInTray()
        {
            WindowState = WindowState.Minimized;
            ShowInTaskbar = false;
            Loaded += (s, e) => Dispatcher.BeginInvoke(new Action(() =>
            {
                Hide();
                ShowInTaskbar = true;
                tray.Show(false, false);
                Opened();
            }));
        }

        static int KeyOf(KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.Key;
            return KeyInterop.VirtualKeyFromKey(key);
        }

        protected override void OnPreviewKeyUp(KeyEventArgs e)
        {
            if (EditorOpen && editor.Typing) { e.Handled = true; editor.OnKey(KeyOf(e), false); return; }
            base.OnPreviewKeyUp(e);
        }
    }
}
