using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.IO.Path;

namespace G7ProTurbo
{
    public class Services
    {
        // Always the same place, so the exe can be moved or replaced.
        public static readonly string DefaultFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "G7 Pro Turbo", Environment.UserName);

        public readonly string Folder;
        public Pads Pads = new Pads();
        public Func<IVirtualPad> NewPad = () => new VirtualPad();
        public Func<bool> HasBus = () => VirtualPad.Installed;
        public HidHide HidHide;
        public bool CanHide = HidHide.Installed;
        public Func<int> FrontProcess = MainWindow.ReadFrontProcess;
        public Func<int, string> ProcessName = MainWindow.ReadProcessName;
        public Func<Dictionary<string, string>> Programs = MainWindow.ReadPrograms;

        public Services(string folder)
        {
            Folder = folder;
            HidHide = new HidHide(Path.Combine(folder, "hidhide-undo.txt"));
        }

        // Versions before 3 kept their files next to the exe.
        public static bool Adopt(string folder, params string[] oldFolders)
        {
            Directory.CreateDirectory(folder);
            foreach (var old in oldFolders.Where(x => x != null))
            {
                string undo = Path.Combine(old, "hidhide-undo.txt"), newUndo = Path.Combine(folder, "hidhide-undo.txt");
                if (File.Exists(undo) && !File.Exists(newUndo)) { File.Copy(undo, newUndo); File.Delete(undo); }
            }
            if (File.Exists(Path.Combine(folder, "config.json"))) return false;
            var source = oldFolders.Where(x => x != null).Select(x => Path.Combine(x, "config.json"))
                .FirstOrDefault(f => File.Exists(f) && File.ReadAllText(f).Contains("\"HideRealController\"")); // any program can own a config.json
            if (source == null) return false;
            File.Copy(source, Path.Combine(folder, "config.json"));
            return true;
        }
    }

    public partial class MainWindow : Window
    {
        const string AppName = "G7 Pro Turbo";
        const int AdvancedMode = 0x6700;
        enum RunState { Stopped, Busy, Running }

        readonly Services services;
        readonly Pads pads;
        readonly HidHide hidHide;
        readonly object hidGate = new object(); // one HidHide command at a time
        readonly string exe = System.Windows.Forms.Application.ExecutablePath;
        readonly Config config;
        readonly RawInput raw = new RawInput();
        readonly Editor editor;
        readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Input);
        readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        readonly DispatcherTimer toastTimer = new DispatcherTimer();
        readonly TrayIcon tray;

        readonly FrameworkElement root, rulesPage, emptyState, skipReplug;
        readonly TextBlock statusIcon, statusTitle, statusText, padText, rearHelp, ruleCount, toastText, toastIcon;
        readonly Ellipse statusHalo, padDot;
        readonly Button start, toastAction;
        readonly CheckBox autoStart, toTray, swapSticks, swapTriggers;
        readonly RadioButton modeHidden, modeSimple;
        readonly RadioButton[] tabs;
        readonly FrameworkElement[] pages;
        readonly StickCard[] cards;
        readonly TriggerCard[] triggerCards;
        readonly Slider vibration;
        readonly TextBlock vibrationText;
        readonly StackPanel profileList;
        readonly DispatcherTimer saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        readonly GamepadView padView;
        readonly WrapPanel rearList;
        readonly StackPanel ruleList;
        readonly ContentControl editorHost;
        readonly Border toast;

        readonly Dictionary<Rule, Ellipse> lights = new Dictionary<Rule, Ellipse>();
        readonly Dictionary<string, Border> rearChips = new Dictionary<string, Border>();
        readonly HashSet<string> heardSignals = new HashSet<string>();

        volatile bool wantHidden;
        RunState state = RunState.Stopped;
        Host host;
        bool replugged; // unplugged since it was hidden, so no program still has it open
        bool starting, checkingReplug, closeWhenReady, autoPending, loading = true;
        int seenReconnections, slot = -1, productId;
        double nextSlow;
        Rule editing;
        Profile editingIn;
        string lastProblem;
        Action toastClick;

        internal RawInput Raw { get { return raw; } }
        internal Host Host { get { return host; } }
        internal Editor Editor { get { return editor; } }
        internal Config Config { get { return config; } }
        internal List<Rule> Rules { get { return config.Profile.Rules; } }
        internal bool Busy { get { return state == RunState.Busy || checkingReplug; } }
        internal string StatusSummary { get { return statusTitle.Text + " : " + statusText.Text; } }
        internal string ToastMessage { get { return toast.Visibility == Visibility.Visible ? toastText.Text : ""; } }
        string ConfigPath { get { return Path.Combine(services.Folder, "config.json"); } }

        T Get<T>(string name) where T : class
        {
            var x = root.FindName(name) as T;
            if (x == null) throw new InvalidOperationException("Missing from Main.xaml: " + name);
            return x;
        }

        public MainWindow(Services services)
        {
            this.services = services;
            pads = services.Pads;
            hidHide = services.HidHide;
            string problem = null;
            try { config = Config.Load(ConfigPath); }
            catch (Exception e)
            {
                var backup = ConfigPath + "." + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".bak";
                File.Copy(ConfigPath, backup);
                config = new Config();
                problem = L.T("config.json can't be read ({0}). A copy was kept: {1}", e.Message, Path.GetFileName(backup));
            }
            Labels.Names = config.Names;
            L.Use(config.Language);

            Title = AppName;
            Width = 1180; Height = Math.Min(880, SystemParameters.WorkArea.Height - 40); MinWidth = 1020; MinHeight = 600;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Ui.Brush("Bg");
            using (var s = GetType().Assembly.GetManifestResourceStream("app.ico")) Icon = System.Windows.Media.Imaging.BitmapFrame.Create(s, System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
            RestorePlace();

            root = (FrameworkElement)Ui.Load("Main.xaml");
            Content = root;
            rulesPage = Get<FrameworkElement>("RulesPage"); emptyState = Get<FrameworkElement>("EmptyState"); skipReplug = Get<Button>("SkipReplug");
            statusIcon = Get<TextBlock>("StatusIcon"); statusTitle = Get<TextBlock>("StatusTitle"); statusText = Get<TextBlock>("StatusText"); statusHalo = Get<Ellipse>("StatusHalo");
            padText = Get<TextBlock>("PadText"); padDot = Get<Ellipse>("PadDot"); padView = Get<GamepadView>("PadView");
            rearList = Get<WrapPanel>("RearList"); rearHelp = Get<TextBlock>("RearHelp");
            ruleCount = Get<TextBlock>("RuleCount"); ruleList = Get<StackPanel>("RuleList"); editorHost = Get<ContentControl>("EditorHost");
            start = Get<Button>("StartButton");
            modeHidden = Get<RadioButton>("ModeHidden"); modeSimple = Get<RadioButton>("ModeSimple"); autoStart = Get<CheckBox>("AutoStart"); toTray = Get<CheckBox>("ToTray");
            toast = Get<Border>("Toast"); toastText = Get<TextBlock>("ToastText"); toastIcon = Get<TextBlock>("ToastIcon"); toastAction = Get<Button>("ToastAction");

            editor = new Editor(ReadPad, KnownRear, () => raw.Down, (s, g) => Rules.Any(r => r != editing && r.Enabled && r.Gesture == g && Rule.Key(r.Source) == Rule.Key(s)), () => Simple, Toast);
            editorHost.Content = editor.Root;
            editor.Saved += Save;
            editor.Closed += () => ShowEditor(false);
            editor.Resumed += (rule, title) =>
            {
                if (config.Profile != editingIn) SwitchProfile(editingIn, null);
                ShowEditor(true);
                editor.Open(rule, title);
            };

            tabs = new[] { Get<RadioButton>("TabRules"), Get<RadioButton>("TabSticks"), Get<RadioButton>("TabTriggers"), Get<RadioButton>("TabOptions") };
            pages = new[] { rulesPage, Get<FrameworkElement>("SticksPage"), Get<FrameworkElement>("TriggersPage"), Get<FrameworkElement>("OptionsPage") };
            foreach (var t in tabs) t.Checked += (s, e) => { ShowPage(!EditorOpen); ShowMode(); };

            Say say = Toast;
            cards = new[] { new StickCard("Left stick", "Copy these settings to the right stick", say), new StickCard("Right stick", "Copy these settings to the left stick", say) };
            triggerCards = new[] { new TriggerCard("LT trigger", "Copy these settings to RT", say), new TriggerCard("RT trigger", "Copy these settings to LT", say) };
            Get<ContentControl>("LeftStick").Content = cards[0].Root; Get<ContentControl>("RightStick").Content = cards[1].Root;
            Get<ContentControl>("LeftTrigger").Content = triggerCards[0].Root; Get<ContentControl>("RightTrigger").Content = triggerCards[1].Root;
            foreach (var c in cards.Cast<Card>().Concat(triggerCards)) c.Changed += Tuned;
            cards[0].CopyAsked += () => cards[1].Take(config.Profile.LeftStick, L.T("Settings copied to the right stick"));
            cards[1].CopyAsked += () => cards[0].Take(config.Profile.RightStick, L.T("Settings copied to the left stick"));
            triggerCards[0].CopyAsked += () => triggerCards[1].Take(config.Profile.LeftTrigger, L.T("Settings copied to RT"));
            triggerCards[1].CopyAsked += () => triggerCards[0].Take(config.Profile.RightTrigger, L.T("Settings copied to LT"));
            swapSticks = Get<CheckBox>("SwapSticks"); swapTriggers = Get<CheckBox>("SwapTriggers");
            swapSticks.Click += (s, e) => { config.Profile.SwapSticks = swapSticks.IsChecked == true; Tuned(); };
            swapTriggers.Click += (s, e) => { config.Profile.SwapTriggers = swapTriggers.IsChecked == true; Tuned(); };
            vibration = Get<Slider>("Vibration"); vibrationText = Get<TextBlock>("VibrationText");
            vibration.ValueChanged += (s, e) => { if (config.Profile.Vibration == (int)vibration.Value) return; config.Profile.Vibration = (int)vibration.Value; Tuned(); };
            Get<Button>("TestVibration").Click += async (s, e) => await TestVibration();
            saveTimer.Tick += (s, e) =>
            {
                saveTimer.Stop();
                SaveConfig();
                if (!(Keyboard.FocusedElement is TextBox)) BuildProfiles();
            };

            profileList = Get<StackPanel>("ProfileList");
            Get<Button>("AddProfile").Click += (s, e) => NewProfile();
            Get<Button>("ImportProfile").Click += (s, e) => Import();
            padView.Picked += PickOnDrawing;
            padView.Describe = Describe;
            BuildMap();
            Get<Button>("OpenFolder").Click += (s, e) => System.Diagnostics.Process.Start("explorer.exe", "\"" + services.Folder + "\"");
            Get<TextBlock>("Version").Text = AppName + " " + GetType().Assembly.GetName().Version.ToString(2);

            start.Click += (s, e) => ToggleRun();
            ((Button)skipReplug).Click += (s, e) => { replugged = true; UpdateStatus(); };
            Get<Button>("AddButton").Click += (s, e) => NewRule();
            Get<Button>("EmptyAdd").Click += (s, e) => NewRule();
            Get<Button>("ToastClose").Click += (s, e) => HideToast();
            toastAction.Click += (s, e) => { var a = toastClick; HideToast(); if (a != null) a(); };
            toastTimer.Tick += (s, e) => { if (!toast.IsMouseOver && WindowState != WindowState.Minimized) HideToast(); };

            autoStart.IsChecked = config.StartOnOpen;
            toTray.IsChecked = config.MinimizeToTray;
            modeHidden.Click += async (s, e) => await SetMode(true);
            modeSimple.Click += async (s, e) => await SetMode(false);
            Get<Button>("LeaveSimple").Click += async (s, e) => { if (services.CanHide) await SetMode(true); else tabs[3].IsChecked = true; };
            Get<RadioButton>("LanguageEn").Click += (s, e) => SetLanguage(L.English);
            Get<RadioButton>("LanguageFr").Click += (s, e) => SetLanguage(L.French);
            autoStart.Click += (s, e) => { config.StartOnOpen = autoStart.IsChecked == true; SaveConfig(); };
            toTray.Click += (s, e) => { config.MinimizeToTray = toTray.IsChecked == true; SaveConfig(); };

            tray = new TrayIcon(AppName, ShowAgain, ToggleRun, Close);
            raw.Pressed += OnSignal;
            Localize();
            Microsoft.Win32.SystemEvents.SessionSwitch += SessionSwitched;
            timer.Tick += (s, e) => Tick();
            timer.Interval = TimeSpan.FromMilliseconds(16);
            timer.Start();
            autoPending = config.StartOnOpen;
            if (problem != null) Toast(problem, isProblem: true);
        }

        internal void SetLanguage(string language)
        {
            config.Language = language;
            L.Use(language);
            SaveConfig();
            HideToast();
            Localize();
        }

        void Localize()
        {
            L.Refresh(root);
            Get<RadioButton>(L.Language == L.French ? "LanguageFr" : "LanguageEn").IsChecked = true;
            foreach (var c in cards.Cast<Card>().Concat(triggerCards)) c.Localize();
            Get<TextBlock>("FolderText").Text = services.Folder + "\n" + L.T("The program is a single file: move it wherever you like, your settings follow.");
            BuildDrivers();
            OpenProfile();
            ShowMode();
            UpdateStatus();
        }

        bool Simple { get { return !config.HideRealController || !services.CanHide; } }

        internal async Task SetMode(bool hidden)
        {
            if (config.HideRealController == hidden || state == RunState.Busy || checkingReplug) { ShowMode(); return; }
            config.HideRealController = hidden;
            SaveConfig();
            ShowMode();
            BuildRules();
            if (state != RunState.Running) { UpdateStatus(); return; }
            await StopAsync();
            if (state == RunState.Stopped && !closeWhenReady) await StartAsync();
        }

        void ShowMode()
        {
            modeHidden.IsChecked = !Simple;
            modeSimple.IsChecked = Simple;
            Get<TextBlock>("ModeHelp").Text = !services.CanHide ? L.T("HidHide must be installed to hide the controller. Without it, only simple mode is available.")
                : Simple ? L.T("Nothing to unplug: your game keeps the real controller and the tool only adds what your rules send. Best for rear buttons. Stick, trigger and vibration settings do nothing here, and a front button with a rule still sends itself.")
                : L.T("Every setting works. If your game is already running when you click Start, unplug the controller and plug it back in once.");
            Get<FrameworkElement>("SimpleNote").Visibility = Simple && (tabs[1].IsChecked == true || tabs[2].IsChecked == true) ? Visibility.Visible : Visibility.Collapsed;
        }

        void RestorePlace()
        {
            var w = config.Window;
            if (w.Length != 4 || w.Any(x => double.IsNaN(x) || double.IsInfinity(x)) || w[2] < MinWidth || w[3] < MinHeight) return;
            var screen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
            if (!screen.Contains(new Point(w[0] + 60, w[1] + 20)) || !screen.Contains(new Point(w[0] + w[2] - 60, w[1] + 20))) return;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = w[0]; Top = w[1]; Width = w[2]; Height = w[3];
            if (config.Maximized) WindowState = WindowState.Maximized;
        }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            var handle = new WindowInteropHelper(this).Handle;
            int dark = 1, caption = 0x1E1916;
            DwmSetWindowAttribute(handle, 20, ref dark, 4);
            DwmSetWindowAttribute(handle, 35, ref caption, 4); // ignored before Windows 11
            HwndSource.FromHwnd(handle).AddHook(Hook);
            raw.Register(handle);
        }

        IntPtr Hook(IntPtr window, int message, IntPtr w, IntPtr l, ref bool handled)
        {
            if (message == RawInput.WmInput) raw.Handle(l);
            else if (message == RawInput.WmDeviceChange) raw.Forget(l);
            return IntPtr.Zero;
        }

        protected override async void OnContentRendered(EventArgs e)
        {
            base.OnContentRendered(e);
            if (!loading) return;
            loading = false;
            if (!hidHide.HasPendingUndo) return;
            try
            {
                await Task.Run(() => { lock (hidGate) if (!wantHidden) hidHide.Restore(); });
                Toast(L.T("The tool closed unexpectedly last time: the real controller is visible again."));
            }
            catch (Exception ex) { Toast(ex.Message, isProblem: true); }
        }

        protected override void OnStateChanged(EventArgs e)
        {
            base.OnStateChanged(e);
            if (WindowState != WindowState.Minimized || !config.MinimizeToTray) return;
            Hide();
            tray.Show(state == RunState.Running, ShowActivated);
        }

        internal void ShowAgain()
        {
            Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            if (ShowActivated) Activate();
            tray.Hide();
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (state == RunState.Busy) { closeWhenReady = true; e.Cancel = true; }
            else
            {
                config.Maximized = WindowState == WindowState.Maximized;
                var b = RestoreBounds;
                if (!b.IsEmpty && b.Width >= MinWidth) { config.Window = new[] { b.Left, b.Top, b.Width, b.Height }; }
                saveTimer.Stop();
                SaveConfig();
            }
            base.OnClosing(e);
        }

        protected override void OnClosed(EventArgs e)
        {
            timer.Stop();
            Microsoft.Win32.SystemEvents.SessionSwitch -= SessionSwitched;
            tray.Dispose();
            try { StopCore(); }
            catch (Exception ex) { MessageBox.Show(L.T("The real controller could not be shown again: {0}", ex.Message) + "\n" + L.T("Open the tool again to retry."), AppName); }
            base.OnClosed(e);
        }

        // Releases are not reported on the lock screen.
        void SessionSwitched(object sender, Microsoft.Win32.SessionSwitchEventArgs e) { raw.Clear(); }

        protected override void OnDeactivated(EventArgs e)
        {
            base.OnDeactivated(e);
            if (EditorOpen) editor.Unfocused();
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            // A rear button also types its key: it must not write or press anything here.
            if (raw.IsTyping) { e.Handled = true; return; }
            int page = e.Key - Key.D1;
            if (EditorOpen && editor.Capturing && e.Key != Key.Escape) { e.Handled = true; return; }
            bool ctrl = Keyboard.Modifiers == ModifierKeys.Control;
            if (e.Key == Key.Escape && EditorOpen) editor.Escape();
            else if (e.Key == Key.S && ctrl && EditorOpen) editor.Save();
            else if (e.Key == Key.N && ctrl && !EditorOpen) NewRule();
            else if (page >= 0 && page < tabs.Length && ctrl && !EditorOpen) tabs[page].IsChecked = true;
            else if (e.Key == Key.F5 && !e.IsRepeat) ToggleRun();
            else { base.OnPreviewKeyDown(e); return; }
            e.Handled = true;
        }

        async void ToggleRun() { if (state == RunState.Stopped) await StartAsync(); else if (state == RunState.Running) await StopAsync(); }

        internal async Task StartAsync()
        {
            if (state != RunState.Stopped) return;
            autoPending = false;
            if (!services.HasBus()) { Toast(L.T("The ViGEmBus driver, which creates the virtual controller, is missing."), L.T("Show"), () => tabs[3].IsChecked = true, true); return; }
            if (pads.Find() < 0) { Toast(L.T("G7 Pro not found. Plug it in and try again."), isProblem: true); return; }
            state = RunState.Busy;
            starting = true;
            lastProblem = null;
            HideToast();
            raw.Clear();
            replugged = false;
            seenReconnections = 0;
            wantHidden = !Simple;
            UpdateStatus();
            var profile = config.Profile;
            Exception error = null;
            try
            {
                host = await Task.Run(() =>
                {
                    if (wantHidden) lock (hidGate) hidHide.Hide(exe);
                    return new Host(profile, pads, () => raw.Down, services.NewPad, !wantHidden);
                });
            }
            catch (Exception e) { error = e; }
            if (error != null)
            {
                try { await Task.Run((Action)StopCore); } catch (Exception e) { error = e; }
                Problem(error.Message);
            }
            else if (config.Profile != profile) host.SetProfile(config.Profile);
            Ready(error == null ? RunState.Running : RunState.Stopped);
        }

        internal async Task StopAsync()
        {
            if (state != RunState.Running) return;
            state = RunState.Busy;
            starting = false;
            UpdateStatus();
            try { await Task.Run((Action)StopCore); }
            catch (Exception e) { Toast(L.T("The real controller could not be shown again: {0}", e.Message), isProblem: true); }
            Ready(RunState.Stopped);
        }

        void Problem(string message)
        {
            lastProblem = message;
            Toast(message, isProblem: true);
            tray.Warn(L.T("The tool stopped: {0}", message));
        }

        void Ready(RunState next)
        {
            state = next;
            slot = -1;
            nextSlow = 0;
            UpdateStatus();
            if (closeWhenReady) Close();
        }

        void StopCore()
        {
            wantHidden = false;
            var h = host;
            host = null;
            if (h != null) h.Dispose();
            lock (hidGate) hidHide.Restore();
        }

        async void CheckReplug()
        {
            checkingReplug = true;
            Exception error = null;
            bool covered = true;
            try
            {
                covered = await Task.Run(() =>
                {
                    lock (hidGate)
                    {
                        if (!wantHidden || hidHide.CoversConnected()) return true;
                        hidHide.Hide(exe);
                        return false;
                    }
                });
            }
            catch (Exception e) { error = e; }
            checkingReplug = false;
            if (state != RunState.Running) return;
            if (error != null) { Problem(error.Message); await StopAsync(); return; }
            replugged = covered;
            if (!covered) Toast(L.T("This is not the same USB port: unplug and replug it once more."), isProblem: true);
            UpdateStatus();
        }

        Pad ReadPad()
        {
            var h = host;
            int s = h != null ? h.Slot : slot;
            Pad p;
            return s >= 0 && pads.TryRead(s, out p) ? p : new Pad();
        }

        void Tick()
        {
            double now = clock.Elapsed.TotalMilliseconds;
            var h = host;
            if (now >= nextSlow)
            {
                nextSlow = now + 400;
                Pad ignored;
                if (h == null && (slot < 0 || !pads.TryRead(slot, out ignored))) slot = pads.Find();
                int current = h != null ? h.Slot : slot;
                productId = current >= 0 ? pads.ProductId(current) : 0;
                if (h != null && h.Failure != null) { Problem(h.Failure.Message); ToggleRun(); }
                else if (h != null && state == RunState.Running && !checkingReplug && h.Slot >= 0 && h.Reconnections != seenReconnections)
                {
                    seenReconnections = h.Reconnections;
                    if (wantHidden) CheckReplug();
                }
                WatchGames();
                if (autoPending && state == RunState.Stopped && current >= 0 && !loading) ToggleRun();
                UpdateStatus();
            }
            bool visible = IsVisible && WindowState != WindowState.Minimized;
            // Slower behind a game.
            timer.Interval = TimeSpan.FromMilliseconds(!visible ? 250 : IsActive || EditorOpen ? 16 : 50);
            if (h != null) h.Muted = EditorOpen && editor.Capturing;
            if (!visible) return;

            var input = ReadPad();
            ICollection<Btn> sent = h != null ? h.TakeSent() : new List<Btn>();
            Pad? output = h != null ? h.Output : (Pad?)null;
            if (EditorOpen)
            {
                var shown = editor.Tick(input, now);
                if (shown.HasValue) { sent = shown.Value.Held(); output = shown; }
            }
            bool connected = h != null ? h.Slot >= 0 : slot >= 0;
            if (pages[1].IsVisible) { cards[0].Show(connected, input.LX, input.LY, now); cards[1].Show(connected, input.RX, input.RY, now); }
            if (pages[2].IsVisible) { triggerCards[0].Show(connected, input.LT); triggerCards[1].Show(connected, input.RT); }
            var down = raw.Down;
            if (map.IsVisible) map.Show(connected, input, sent, output, now, RearDown(down));
            else { padView.Show(connected, input, sent, output, now); padView.ShowRear(RearDown(down)); }
            foreach (var c in rearChips) Highlight(c.Value, down.Contains(c.Key));
            foreach (var l in lights) l.Value.Fill = Ui.Brush(h != null && h.IsActive(l.Key) ? "Green" : "LineStrong");
        }

        static void Highlight(Border chip, bool on)
        {
            chip.Background = Ui.Brush(on ? "Text" : "Raised");
            ((TextBlock)chip.Child).Foreground = on ? Ui.Brush("OnLight") : Ui.Neutral;
        }

        void OnSignal(string signal)
        {
            if (heardSignals.Add(signal)) BuildRear();
            if (Learned(signal)) return;
            if (EditorOpen) editor.OnSignal(signal);
        }

        void Tuned()
        {
            ShowTuning();
            saveTimer.Stop();
            saveTimer.Start();
        }

        void ShowTuning()
        {
            var p = config.Profile;
            tabs[1].Tag = p.LeftStick.IsDefault() && p.RightStick.IsDefault() && !p.SwapSticks ? null : "changed";
            tabs[2].Tag = p.LeftTrigger.IsDefault() && p.RightTrigger.IsDefault() && !p.SwapTriggers && p.Vibration == 100 ? null : "changed";
            vibrationText.Text = p.Vibration == 0 ? L.T("none") : L.T("{0}%", p.Vibration);
        }

        async Task TestVibration()
        {
            int s = host != null ? host.Slot : slot;
            if (s < 0) { Toast(L.T("Plug in the controller first."), isProblem: true); return; }
            byte power = (byte)(255 * config.Profile.Vibration / 100);
            pads.Rumble(s, power, power);
            await Task.Delay(500);
            pads.Rumble(s, 0, 0);
        }

        void BuildDrivers()
        {
            var list = Get<StackPanel>("DriverList");
            list.Children.Clear();
            Driver(list, "ViGEmBus", L.T("Creates the virtual controller that games see."), services.HasBus(), VirtualPad.DownloadPage);
            Driver(list, "HidHide", L.T("Hides the real controller. Not needed in simple mode."), services.CanHide, HidHide.DownloadPage);
        }

        void Driver(Panel list, string name, string use, bool there, string page)
        {
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 6) };
            if (!there)
            {
                var get = new Button { Style = Ui.Res<Style>("Button"), Content = L.T("Official page"), Tag = "\uE896", ToolTip = page };
                get.Click += (s, e) => System.Diagnostics.Process.Start(page);
                DockPanel.SetDock(get, Dock.Right);
                row.Children.Add(get);
            }
            var icon = Ui.Icon(there ? "\uE73E" : "\uE7BA", there ? "Green" : "Amber");
            icon.Margin = new Thickness(0, 0, 12, 0);
            row.Children.Add(icon);
            var texts = new StackPanel();
            texts.Children.Add(new TextBlock { Text = there ? L.T("{0}: installed", name) : L.T("{0}: missing. Install it, then restart the tool.", name) });
            texts.Children.Add(new TextBlock { Text = use, Style = Ui.Res<Style>("Help") });
            row.Children.Add(texts);
            list.Children.Add(row);
        }

        IEnumerable<Rule> RulesOf(string signal) { return Rules.Where(r => Rule.Parts(r.Source).Contains(signal)); }

        void PickOnDrawing(Btn b) { if (EditorOpen) editor.Pick(b); else OpenFor("PAD:" + b); }

        internal void OpenFor(string signal)
        {
            var rule = RulesOf(signal).OrderBy(r => Rule.Parts(r.Source).Length).FirstOrDefault();
            if (rule != null) Edit(rule); else NewRule(signal);
        }

        string Describe(Btn b)
        {
            if (EditorOpen) return Labels.Long(b);
            var actions = RulesOf("PAD:" + b).Where(r => r.Enabled).Select(r => (Rule.Parts(r.Source).Length > 1 ? Labels.Source(r.Source) + " : " : "") + Labels.Action(r)).ToList();
            return Labels.Long(b) + "\n" + (actions.Count > 0 ? string.Join("\n", actions) + "\n" + L.T("Click to edit.") : L.T("Click to give it an action."));
        }

        void UpdateStatus()
        {
            var h = host;
            bool running = state == RunState.Running && h != null, found = running ? h.Slot >= 0 : slot >= 0;
            string icon, color, title, text;
            if (state == RunState.Busy) { icon = "\uE895"; color = "Muted"; title = L.T("One moment"); text = !starting ? L.T("Putting the controller back as before.") : wantHidden ? L.T("Hiding the real controller from games.") : L.T("Creating the virtual controller."); }
            else if (!found) { icon = "\uE88E"; color = "Red"; title = L.T("Controller not found"); text = running ? L.T("Plug the G7 Pro back in by USB: everything will resume on its own.") : L.T("Plug in the G7 Pro by USB."); }
            else if (!running && lastProblem != null) { icon = "\uE7BA"; color = "Amber"; title = L.T("Stopped because of a problem"); text = lastProblem; }
            else if (!running) { icon = "\uE71A"; color = "Muted"; title = L.T("Stopped"); text = L.T("Your settings do nothing until the tool is started."); }
            else if (!wantHidden) { icon = "\uE73E"; color = "Green"; title = L.T("Active, simple mode"); text = L.T("Profile “{0}”. Your game keeps its controller and receives your rules on top.", config.Profile.Name); }
            else if (!replugged) { icon = "\uE88E"; color = "Amber"; title = L.T("Unplug the controller, then plug it back in"); text = L.T("Same USB port, so that nothing is doubled. To avoid this step, choose simple mode in Options."); }
            else { icon = "\uE73E"; color = "Green"; title = L.T("Active"); text = L.T("Profile “{0}”. You can play, keep the tool open.", config.Profile.Name); }
            if (statusIcon.Text != icon && !loading) Motion.Pop(statusIcon);
            statusIcon.Text = icon;
            statusIcon.Foreground = statusHalo.Fill = Ui.Brush(color);
            statusTitle.Text = title;
            statusText.Text = text;
            skipReplug.Visibility = running && found && wantHidden && !replugged ? Visibility.Visible : Visibility.Collapsed;

            bool on = running || state == RunState.Busy && !starting;
            start.Content = on ? L.T("Stop") : L.T("Start");
            start.Tag = on ? "\uE71A" : "\uE768";
            start.Style = Ui.Res<Style>(on ? "Button" : "Go");
            start.IsEnabled = state == RunState.Running || state == RunState.Stopped && found;
            Get<FrameworkElement>("ModeChoice").IsEnabled = services.CanHide && !Busy;
            padDot.Fill = Ui.Brush(found ? "Green" : "Red");
            padText.Text = found ? L.T("Plugged in") : L.T("Not plugged in");
            bool standard = found && StandardMode;
            rearHelp.Text = standard ? L.T("The controller is in standard mode: the PC can't see its rear buttons. Close GameSir Nexus if it is open, or hold View + X for 3 seconds.")
                : rearChips.Count == 0 ? L.T("Press a rear button: it will show up here. If not, assign it a key in GameSir Nexus.") : "";
            rearHelp.Foreground = Ui.Brush(standard ? "Amber" : "Muted");
            rearHelp.Visibility = rearHelp.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            Title = running && found ? L.T("{0} (active)", AppName) : AppName;
            tray.Update(running, title);
        }

        bool EditorOpen { get { return editorHost.Visibility == Visibility.Visible; } }

        void ShowEditor(bool show)
        {
            bool was = EditorOpen;
            StopLearning();
            editorHost.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            pagesBox.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
            if (show) { editingIn = config.Profile; tabs[0].IsChecked = true; }
            ShowPage(false);
            if (show != was) { if (show) Motion.Enter(editorHost, 28, 0); else Motion.Enter(pagesBox, -28, 0); }
            toast.Margin = new Thickness(0, 0, 0, show ? 84 : 24);
            if (show) HideToast(); else Keyboard.ClearFocus();
        }

        internal void NewRule(string source = null) { editing = null; ShowEditor(true); editor.Open(new Rule { Source = source, Target = "" }, L.T("New rule")); }

        internal void Edit(Rule rule) { editing = rule; ShowEditor(true); editor.Open(rule, L.T("Edit rule")); }

        void Duplicate(Rule rule)
        {
            editing = null;
            var copy = rule.Clone();
            copy.Source = null;
            copy.Enabled = true;
            ShowEditor(true);
            editor.Open(copy, L.T("New rule (copy)"));
        }

        void Save(Rule rule)
        {
            int i = editing == null ? -1 : Rules.IndexOf(editing);
            if (i >= 0) Rules[i] = rule; else Rules.Add(rule);
            ShowEditor(false);
            Changed();
            if (i < 0) Motion.Enter(ruleList.Children[Rules.Count - 1], 0, 14, 260, 80);
            if (state == RunState.Stopped && slot >= 0) Toast(L.T("Rule saved"), L.T("Start"), async () => await StartAsync());
            else Toast(L.T("Rule saved"));
        }

        internal void Delete(Rule rule)
        {
            var list = Rules;
            int i = list.IndexOf(rule);
            if (i < 0) return;
            double height = HeightOf(i);
            list.RemoveAt(i);
            Changed();
            CloseUp(i, height);
            Toast(L.T("Rule deleted"), L.T("Cancel"), () =>
            {
                int at = Math.Min(i, list.Count);
                list.Insert(at, rule);
                Changed();
                if (Rules != list) return;
                CloseUp(at + 1, -height);
                Motion.Enter(ruleList.Children[at], 0, 0);
            });
        }

        double HeightOf(int card) { var c = (FrameworkElement)ruleList.Children[card]; return c.ActualHeight + c.Margin.Bottom; }
        void CloseUp(int from, double height) { for (int i = from; i < ruleList.Children.Count; i++) Motion.Shift(ruleList.Children[i], height); }

        void Changed()
        {
            BuildRules();
            BuildProfiles();
            Apply();
        }

        void Apply()
        {
            SaveConfig();
            var h = host;
            try { if (h != null) h.SetProfile(config.Profile); }
            catch (FormatException e) { Toast(e.Message, isProblem: true); }
            UpdateStatus();
        }

        void SaveConfig()
        {
            try { config.Save(ConfigPath); }
            catch (Exception e)
            {
                if (!(e is IOException || e is UnauthorizedAccessException)) throw;
                Toast(L.T("Settings not saved: {0}", e.Message), isProblem: true);
            }
        }

        IEnumerable<string> KnownRear()
        {
            return config.Names.Keys.Concat(config.Rear.Values).Concat(config.Profiles.SelectMany(p => p.Rules).SelectMany(r => Rule.Parts(r.Source))).Concat(heardSignals).Where(s => !string.IsNullOrEmpty(s) && !Labels.IsPad(s)).Distinct().OrderBy(Labels.Source).Take(12).ToList();
        }

        void BuildRear()
        {
            FindRear();
            FillMap();
            rearList.Children.Clear();
            rearChips.Clear();
            foreach (var s in KnownRear())
            {
                var chip = Ui.Chip(Labels.Source(s), Ui.Neutral);
                var signal = s;
                var first = RulesOf(s).FirstOrDefault(r => r.Enabled);
                chip.ToolTip = Labels.Signal(s) + "\n" + (first != null ? Labels.Action(first) + "\n" + L.T("Click to edit.") : L.T("Click to give it an action."));
                chip.Cursor = Cursors.Hand;
                chip.MouseLeftButtonUp += (o, e) => { if (!EditorOpen) OpenFor(signal); };
                rearChips[s] = chip;
                rearList.Children.Add(chip);
            }
            rearList.Visibility = rearChips.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        void BuildRules()
        {
            BuildRear();
            lights.Clear();
            ruleList.Children.Clear();
            foreach (var r in Rules) ruleList.Children.Add(RuleCard(r));
            padView.Marked = MarkedButtons();
            CountRules();
            emptyState.Visibility = Rules.Count == 0 && !MapShown ? Visibility.Visible : Visibility.Collapsed;
        }

        IEnumerable<Btn> MarkedButtons() { return Rules.Where(r => r.Enabled).SelectMany(r => Rule.Parts(r.Source)).Where(Labels.IsPad).SelectMany(x => MacroText.ParseButtons(x.Substring(4))); }

        void CountRules()
        {
            int n = Rules.Count, on = Rules.Count(r => r.Enabled);
            ruleCount.Text = n == 0 ? "" : L.T("{0} of {1} active", on, n);
        }

        FrameworkElement RuleCard(Rule rule)
        {
            var light = new Ellipse { Width = 8, Height = 8, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 10, 0), ToolTip = L.T("Lights up while the rule is playing") };
            lights[rule] = light;
            var line = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            line.Children.Add(light);
            line.Children.Add(new TextBlock { Text = Labels.Source(rule.Source), FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            var arrow = Ui.Icon("\uE72A", "Muted", 11);
            arrow.Margin = new Thickness(12, 2, 12, 0);
            line.Children.Add(arrow);

            FrameworkElement strip = null;
            var problem = rule.Validate();
            if (problem != null) { }
            else if (rule.Mode == RuleMode.Macro)
            {
                line.Children.Add(new TextBlock { Text = L.T("Macro"), FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 5, 0, 7) });
                strip = new Timeline { Height = 30, Margin = new Thickness(0, 6, 0, 2), IsHitTestVisible = false };
                ((Timeline)strip).Show(MacroText.Parse(rule.Macro), -1);
            }
            else if (rule.Mode == RuleMode.Block) line.Children.Add(new TextBlock { Text = L.T("Nothing"), FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 5, 0, 7) });
            else Ui.AddChips(line, MacroText.ParseButtons(rule.Target));

            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            texts.Children.Add(line);
            if (strip != null) texts.Children.Add(strip);
            texts.Children.Add(new TextBlock { Text = problem ?? Labels.Detail(rule), Style = Ui.Res<Style>("Help"), Foreground = Ui.Brush(problem != null ? "Amber" : "Muted"), Margin = new Thickness(0, 3, 0, 0) });
            var limit = Simple && problem == null ? Labels.SimpleLimit(rule) : null;
            if (limit != null) texts.Children.Add(new TextBlock { Text = limit, Style = Ui.Res<Style>("Help"), Foreground = Ui.Brush("Amber"), Margin = new Thickness(0, 3, 0, 0) });

            var tools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            tools.Children.Add(Ui.IconButton("\uE70F", L.T("Edit"), () => Edit(rule)));
            tools.Children.Add(Ui.IconButton("\uE8C8", L.T("Duplicate for another button"), () => Duplicate(rule)));
            tools.Children.Add(Ui.IconButton("\uE74D", L.T("Delete"), () => Delete(rule)));
            var enabled = new CheckBox { Style = Ui.Res<Style>("Switch"), IsChecked = rule.Enabled, IsEnabled = problem == null, Margin = new Thickness(12, 0, 0, 0), ToolTip = L.T("Turn this rule on or off") };
            System.Windows.Automation.AutomationProperties.SetName(enabled, L.T("Rule active: {0}", Labels.Source(rule.Source)));
            texts.Opacity = rule.Enabled ? 1 : .5;
            enabled.Click += (s, e) =>
            {
                rule.Enabled = enabled.IsChecked == true;
                texts.Opacity = rule.Enabled ? 1 : .5;
                CountRules();
                BuildRear();
                BuildProfiles();
                padView.Marked = MarkedButtons();
                Apply();
            };
            tools.Children.Add(enabled);
            DockPanel.SetDock(tools, Dock.Right);

            var row = new DockPanel();
            row.Children.Add(tools);
            row.Children.Add(texts);
            var card = new Border { Style = Ui.Res<Style>("Card"), Padding = new Thickness(18, 12, 14, 12), Margin = new Thickness(0, 0, 0, 8), Child = row, Cursor = Cursors.Hand };
            card.MouseEnter += (s, e) => card.BorderBrush = Ui.Brush("LineStrong");
            card.MouseLeave += (s, e) => card.BorderBrush = Ui.Brush("Line");
            card.MouseLeftButtonUp += (s, e) => Edit(rule);
            return card;
        }

        internal void Toast(string text, string label = null, Action action = null, bool isProblem = false)
        {
            StopLearning();
            toastText.Text = text;
            toastIcon.Text = isProblem ? "\uE7BA" : "\uE73E";
            toastIcon.Foreground = Ui.Brush(isProblem ? "Amber" : "Green");
            toastIcon.Visibility = isProblem || label == null ? Visibility.Visible : Visibility.Collapsed;
            toastClick = action;
            toastAction.Content = label;
            toastAction.Visibility = label != null ? Visibility.Visible : Visibility.Collapsed;
            toast.Visibility = Visibility.Visible;
            Slide(0, 1, 220, null);
            toastTimer.Stop();
            toastTimer.Interval = TimeSpan.FromSeconds(isProblem || label != null ? 7 : 3);
            toastTimer.Start();
        }

        void HideToast()
        {
            StopLearning();
            if (toast.Visibility != Visibility.Visible) return;
            toastTimer.Stop();
            Slide(16, 0, 140, () => { if (!toastTimer.IsEnabled && Learning == null) toast.Visibility = Visibility.Collapsed; });
        }

        void Slide(double y, double opacity, int ms, Action done)
        {
            var move = (TranslateTransform)toast.RenderTransform;
            bool animate = Motion.Allowed;
            var fade = new DoubleAnimation(opacity, TimeSpan.FromMilliseconds(ms));
            if (done != null) fade.Completed += (s, e) => done();
            toast.BeginAnimation(OpacityProperty, fade);
            move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(animate ? y : 0, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new QuinticEase() });
        }
    }
}
