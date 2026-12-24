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
        const int LowBattery = LightShow.LowBattery;
        const double BatteryMs = 5000;
        static readonly int[] IdleMinutes = { 0, 5, 15, 30 };
        readonly Senses senses = new Senses();
        MotionPage motion;
        MotionServer server;
        CheckBox withWindows, notices, offOnStop, lightPerProfile, batteryAlert, swapMotors, endVibration;
        double nextBattery, nextTurnOff;
        string gyroPad;
        bool directSeen;
        bool lowTold;
        int battery = -1;
        bool charging;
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
            pads.Direct.Held += names => raw.Hold(RawInput.DirectButtons, names.Where(directNames.ContainsKey).Select(n => directNames[n]).ToList());
            raw.Moved += (x, y) => pads.FromMouse.Add(x, y, true);
            services.MouseSide.Moved += (x, y) => pads.FromMouse.Add(x, y, false);
            services.MouseSide.Held += buttons => raw.Hold(RawInput.KeptMouse, buttons);
            swapMotors = Option("SwapMotors", on => { config.Profile.SwapMotors = on; Tuned(); });
            endVibration = Option("EndVibration", on => { config.Profile.EndVibration = on; Tuned(); });
            offOnStop = Option("OffOnStop", on => { config.OffOnStop = on; SaveConfig(); });
            notices = Option("Notices", on => { config.Notices = on; SaveConfig(); });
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
            motion.Show(connected ? Seen : null, services.MouseSide.Found, services.MouseSide.Kept, senses, h != null && h.GyroOff, now, input, rearDown, shownLight);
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
            notices.IsChecked = config.Notices;
            batteryAlert.IsChecked = config.BatteryAlert;
            lightPerProfile.IsChecked = config.LightPerProfile;
            withWindows.IsChecked = services.WithWindows();
            for (int i = 0; i < IdleMinutes.Length; i++) IdleButton(i).IsChecked = IdleMinutes[i] == config.IdleMinutes;
            Get<FrameworkElement>("BluetoothBox").Visibility = Labels.HeldPlayStation ? Visibility.Visible : Visibility.Collapsed;
            motion.ShowServer(server != null);
        }

        void OpenExtras(Profile p)
        {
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
        void Notify(string text)
        {
            Toast(text);
            if (!IsActive && ShowActivated && config.Notices) tray.Say(text);
        }

        // A special action asked by a rule.
        void Do(Rule rule)
        {
            var h = host;
            if (h == null || EditorOpen) return;
            int i = config.Current, n = config.Profiles.Count;
            switch (rule.Action)
            {
                case Act.Profile:
                    var wanted = config.Profiles.FirstOrDefault(p => p.Name == rule.Argument);
                    if (wanted == null) Toast(L.T("There is no profile “{0}” any more.", rule.Argument), isProblem: true);
                    else if (wanted != config.Profile) Change(wanted);
                    break;
                case Act.Hold:
                    if (config.Profiles.All(p => p.Name != rule.Argument)) Toast(L.T("There is no profile “{0}” any more.", rule.Argument), isProblem: true);
                    break;
                case Act.Next: if (n > 1) Change(config.Profiles[(i + 1) % n]); break;
                case Act.Previous: if (n > 1) Change(config.Profiles[(i + n - 1) % n]); break;
                case Act.Run: Launch(rule.Argument, false); break;
                case Act.Battery: nextBattery = 0; ReadBattery(); Notify(battery < 0 ? L.T("This controller doesn't give its battery level.") : L.T("Battery: {0}", BatteryText())); break;
                case Act.Gyro: Notify(h.GyroOff ? L.T("Gyroscope off") : L.T("Gyroscope on")); break;
                case Act.Off: if (!pads.TurnOff(Slot)) Toast(L.T("Only a PS4 or PS5 controller connected over Bluetooth can be turned off from here."), isProblem: true); break;
            }
        }

        void Change(Profile p)
        {
            SwitchProfile(p, null);
            Notify(L.T("Profile “{0}”", p.Name));
        }

        void RecoilAdjusted(Rule rule, int notches)
        {
            if (!Rules.Contains(rule)) return;
            rule.Adjust(notches);
            var steps = RecoilText.Parse(rule.Recoil);
            Toast(L.T("Recoil: strength {0}%", steps.Count == 1 ? steps[0].Down : rule.Power));
            if (!EditorOpen) BuildRules();
            saveTimer.Stop();
            saveTimer.Start();
        }

        string BatteryText() { return L.T("{0}%", battery) + (charging ? " " + L.T("(charging)") : ""); }

        void ReadBattery()
        {
            double now = clock.Elapsed.TotalMilliseconds;
            if (now < nextBattery) return;
            nextBattery = now + BatteryMs;
            int slot = Slot;
            var pad = slot < 0 ? null : pads.List().FirstOrDefault(p => p.Slot == slot);
            battery = pad == null ? -1 : pad.Battery;
            charging = pad != null && pad.Charging;
            if (pad != null && battery < 0 && pad.IsGameSir && pads.Direct.Live) { battery = pads.Direct.Battery; charging = pads.Direct.Charging; }
            var seen = Seen;
            if (seen != null && pad != null) { seen.Battery = battery; seen.Charging = charging; }
            bool low = battery >= 0 && battery <= LowBattery && !charging;
            if (low && !lowTold && config.BatteryAlert) Notify(L.T("The battery of the controller is low: {0}%", battery));
            lowTold = low || lowTold && battery < 0;
        }

        // Every 400 ms.
        void WatchExtras(double now)
        {
            ReadBattery();
            var seen = Seen;
            if (seen != null && seen.Id != gyroPad) { gyroPad = seen.Id; pads.FromMouse.Forget(); }
            services.MouseSide.Watch(seen);
            pads.Direct.Watch(seen, config.DirectGyro);
            if (pads.Direct.Live != directSeen) { directSeen = !directSeen; nextBattery = 0; BuildRear(); }
            int slot = Slot;
            if (config.IdleMinutes > 0 && slot >= 0 && now >= nextTurnOff && pads.RestingMs(slot) > config.IdleMinutes * 60000) { nextTurnOff = now + 10000; pads.TurnOff(slot); }
        }

        internal string LightChosen
        {
            get { return config.LightPerProfile ? config.Profile.Light : config.Light; }
            set { if (config.LightPerProfile) config.Profile.Light = value; else config.Light = value; }
        }

        void ShowLightNow(double now)
        {
            if (!Labels.HeldPlayStation) return;
            var h = host;
            var layer = h != null ? h.Layer : null;
            var light = LightShow.At(config.LightPerProfile && layer != null ? layer.Light : LightChosen, now, battery, charging, h != null ? h.GameLight : null, config.BatteryAlert);
            pads.Light = light;
            if (light == shownLight) return;
            shownLight = light;
            padView.LightBar = map.View.LightBar = light;
        }

        bool LightMoves { get { return Labels.HeldPlayStation && (LightShow.Moves(LightChosen) || battery >= 0 && battery <= LowBattery); } }

        void UseFeel()
        {
            var p = config.Profile;
            bool on = state == RunState.Running && !Simple;
            pads.Feel(on ? p.LeftTrigger : new TriggerSettings(), on ? p.RightTrigger : new TriggerSettings());
        }

        void UseServer()
        {
            if (config.MotionServer && server == null)
            {
                try { server = services.NewServer(); }
                catch (System.Net.Sockets.SocketException e) { config.MotionServer = false; Toast(L.T("The motion server can't start: {0}", e.Message), isProblem: true); }
            }
            else if (!config.MotionServer && server != null) { server.Dispose(); server = null; }
            var h = host;
            if (h != null) h.Server = server;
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
