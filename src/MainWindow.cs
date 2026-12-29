using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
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

namespace MoreBetter
{
    public class Services
    {
        // Always the same place, so the exe can be moved or replaced.
        public static readonly string DefaultFolder = SettingsOf(MainWindow.AppName), OldFolder = SettingsOf("G7 Pro Turbo");
        static string SettingsOf(string name) { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), name, Environment.UserName); }

        public readonly string Folder;
        public Pads Pads = new Pads();
        public Func<PadKind, IVirtualPad> NewPad;
        public Viiper Viiper = new Viiper();
        public Func<bool> HasBus = () => VirtualPad.Installed, CanHide = () => HidHide.Installed;
        public HidHide HidHide;
        public Installer Installer = new Installer();
        public Func<int> FrontProcess = MainWindow.ReadFrontProcess;
        public Func<IntPtr, bool> Covered = MainWindow.IsCovered;
        public Func<System.Drawing.Rectangle> GameScreen = MainWindow.ReadGameScreen;
        public bool Alone; // for the tests: what the user does in other windows changes nothing
        public Func<int, string> ProcessName = MainWindow.ReadProcessName;
        public Func<Dictionary<string, string>> Programs = MainWindow.ReadPrograms;
        public Func<IHands> NewHands = () => new WindowsHands();
        // The open programs that also change controllers, and what shows a page of the internet.
        public Func<List<string>> Rivals = Doctor.ReadRivals;
        public Action<string> Browse = Ticket.Open;
        public Func<Window, string> AskProgram = MainWindow.ReadProgram;
        // The second value: not when it is already running.
        public Action<string, bool> Launch = MainWindow.RunProgram;
        public Func<bool> WithWindows = MoreBetter.WithWindows.Get;
        public Action<bool> SetWithWindows = MoreBetter.WithWindows.Set;
        public Func<MotionServer> NewServer = () => new MotionServer();
        public MouseSide MouseSide = new MouseSide();
        // Unplugs and plugs back in the controllers of these USB devices. 0 when it is done.
        public Func<string[], int> Replug = UsbPort.Ask;
        public Func<string, double> CableInterval = UsbPort.Interval;
        public UsbSpeed Speed = new UsbSpeed();
        public Updater Updater = new Updater();
        public Librarian Librarian = new Librarian();
        public Action<string> Guard = MoreBetter.Guard.Start;
        public Nearby Nearby = new Nearby();
        public Func<GameSound> NewSound = () => new GameSound();
        public Func<IMotors> NewMotors = () => new TriggerMotors();
        public Func<IDisposable> NewHomeKeys = () => new HomeKeys();
        public Func<KeyPad, RawInput, IDisposable> NewKeyEars = (keys, raw) => new KeyEars(keys, raw);
        // Whether the firewall lets phones in, the question asked to change that (0 when it is done), and where to wait for them.
        public Func<bool> PhonesMayEnter = Door.IsOpen;
        public Func<int> LetPhonesIn = () => MouseSide.AsAdministrator(Door.Argument);
        public System.Net.IPAddress PhoneDoor = System.Net.IPAddress.Any;
        public Func<List<string>> PhoneAddresses = Phones.Addresses;
        public Func<PadInfo, string, ICollection<string>, IEars> NewEars = (pad, unit, sides) => new Ears(pad, unit, sides);

        public Services(string folder)
        {
            NewPad = kind => kind == PadKind.DualSense ? new ViiperPad(Viiper) : (IVirtualPad)new VirtualPad(kind);
            Folder = folder;
            HidHide = new HidHide(HidHide.JournalIn(folder));
        }

        // Versions before 4 had another name, those before 3 kept their files next to the exe.
        public static bool Adopt(string folder, params string[] oldFolders)
        {
            Directory.CreateDirectory(folder);
            foreach (var old in oldFolders.Where(x => x != null))
            {
                string undo = HidHide.JournalIn(old), newUndo = HidHide.JournalIn(folder);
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
        internal const string AppName = "DS4 Windows More Better";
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
        readonly Ellipse statusHalo;
        readonly PadIcon padIcon;
        readonly Button start, toastAction;
        readonly CheckBox autoStart, toTray, stayOpen, swapSticks, swapTriggers;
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

        volatile bool wantHidden;
        RunState state = RunState.Stopped;
        bool starting, replugging, closeWhenReady, quitting, autoPending, loading = true;
        double nextSlow;
        string busyText = "";
        Rule editing;
        Profile editingIn;
        string lastProblem, lastError = "";
        Action toastClick;

        internal RawInput Raw { get { return raw; } }
        internal Host Host { get { return host; } }
        internal Editor Editor { get { return editor; } }
        internal TriggerCard LeftTriggerCard { get { return triggerCards[0]; } }
        internal StickCard RightStickCard { get { return cards[1]; } }
        internal Config Config { get { return config; } }
        internal List<Rule> Rules { get { return config.Profile.Rules; } }
        int checks; // questions asked to HidHide right now
        internal bool Busy { get { return state == RunState.Busy || checks > 0 || joining; } }
        internal string StatusSummary { get { return statusTitle.Text + " : " + statusText.Text; } }
        internal string ToastMessage { get { return toast.Visibility == Visibility.Visible ? toastText.Text : ""; } }
        int Slot { get { return chosen != null ? chosen.Slot : -1; } }
        PadInfo Seen { get { return Slot >= 0 ? chosen.Pad : null; } }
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
            UseSettings();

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
            padText = Get<TextBlock>("PadText"); padIcon = Get<PadIcon>("PadIcon"); padView = Get<GamepadView>("PadView");
            rearList = Get<WrapPanel>("RearList"); rearHelp = Get<TextBlock>("RearHelp");
            ruleCount = Get<TextBlock>("RuleCount"); ruleList = Get<StackPanel>("RuleList"); editorHost = Get<ContentControl>("EditorHost");
            start = Get<Button>("StartButton");
            modeHidden = Get<RadioButton>("ModeHidden"); modeSimple = Get<RadioButton>("ModeSimple"); autoStart = Get<CheckBox>("AutoStart"); toTray = Get<CheckBox>("ToTray"); stayOpen = Get<CheckBox>("StayOpen");
            toast = Get<Border>("Toast"); toastText = Get<TextBlock>("ToastText"); toastIcon = Get<TextBlock>("ToastIcon"); toastAction = Get<Button>("ToastAction");

            editor = new Editor(ReadPad, ReadSent, KnownRear, () => raw.DownAt(Slot), x => Rules.Any(r => r != editing && r.Enabled && r.Gesture == x.Gesture && links.Mine(r).Start == links.Mine(x).Start), () => AddsOnly, Toast);
            editorHost.Content = editor.Root;
            editor.SticksChosen += () => { config.RecordSticks = editor.RecordSticks; SaveConfig(); };
            editor.Saved += Save;
            editor.Closed += () => ShowEditor(false);
            editor.Resumed += (rule, title) =>
            {
                if (config.Profile != editingIn) SwitchProfile(editingIn, null);
                ShowEditor(true);
                editor.Open(links.Mine(rule), title);
            };

            tabs = new[] { Get<RadioButton>("TabRules"), Get<RadioButton>("TabSticks"), Get<RadioButton>("TabTriggers"), Get<RadioButton>("TabMotion"), Get<RadioButton>("TabControllers"), Get<RadioButton>("TabApp") };
            pages = new[] { rulesPage, Get<FrameworkElement>("SticksPage"), Get<FrameworkElement>("TriggersPage"), Get<FrameworkElement>("MotionBox"), Get<FrameworkElement>("ControllersPage"), Get<FrameworkElement>("AppPage") };
            foreach (var t in tabs) t.Checked += (s, e) => { ShowPage(!EditorOpen); ShowMode(); };

            Say say = Toast;
            cards = new[] { new StickCard("Left stick", "Copy these settings to the right stick", say), new StickCard("Right stick", "Copy these settings to the left stick", say) };
            triggerCards = new[] { new TriggerCard("Left trigger", "Copy these settings to the right trigger", say), new TriggerCard("Right trigger", "Copy these settings to the left trigger", say) };
            Get<ContentControl>("LeftStick").Content = cards[0].Root; Get<ContentControl>("RightStick").Content = cards[1].Root;
            Get<ContentControl>("LeftTrigger").Content = triggerCards[0].Root; Get<ContentControl>("RightTrigger").Content = triggerCards[1].Root;
            foreach (var c in cards.Cast<Card>().Concat(triggerCards)) c.Changed += Tuned;
            for (int i = 0; i < triggerCards.Length; i++)
            {
                var full = "PAD:" + (i == 0 ? Btn.LTFull : Btn.RTFull);
                triggerCards[i].FullAction = () => ActionOn(full);
                triggerCards[i].FullAsked += () => OpenFor(full);
            }
            foreach (var c in cards) c.TurnAsked += of => AskTurn(found => of.FlickTurn = found, null);
            cards[0].CopyAsked += () => cards[1].Take(config.Profile.LeftStick, L.T("Settings copied to the right stick"));
            cards[1].CopyAsked += () => cards[0].Take(config.Profile.RightStick, L.T("Settings copied to the left stick"));
            triggerCards[0].CopyAsked += () => triggerCards[1].Take(config.Profile.LeftTrigger, L.T("Settings copied to the right trigger"));
            triggerCards[1].CopyAsked += () => triggerCards[0].Take(config.Profile.RightTrigger, L.T("Settings copied to the left trigger"));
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
            Get<Button>("AddProfile").Click += (s, e) => AddMenu((Button)s);
            Get<Button>("ImportProfile").Click += (s, e) => Import();
            padView.Picked += PickOnDrawing;
            padView.Describe = Describe;
            BuildPads();
            BuildMap();
            BuildExtras();
            BuildOptions();
            BuildDrift();
            BuildCalibration();
            BuildTeach();
            BuildHealth();
            BuildKeys();
            BuildPhone();
            BuildTest();
            BuildDoctor();
            BuildLibrary();
            BuildSearch();
            Get<Button>("OpenFolder").Click += (s, e) => System.Diagnostics.Process.Start("explorer.exe", "\"" + services.Folder + "\"");
            Get<TextBlock>("Version").Text = AppName + " " + new Release { Version = Updater.Mine }.Number;

            start.Click += (s, e) => ToggleRun();
            ((Button)skipReplug).Click += (s, e) => { foreach (var x in seats) x.Replugged = true; UpdateStatus(); };
            Get<Button>("AutoReplug").Click += async (s, e) => await ReplugAsync();
            Get<Button>("AddButton").Click += (s, e) => NewRule();
            Get<Button>("EmptyAdd").Click += (s, e) => NewRule();
            Get<Button>("ToastClose").Click += (s, e) => HideToast();
            toastAction.Click += (s, e) => { var a = toastClick; HideToast(); if (a != null) a(); };
            toastTimer.Tick += (s, e) => { if (!toast.IsMouseOver && IsVisible && WindowState != WindowState.Minimized) HideToast(); };

            autoStart.IsChecked = config.StartOnOpen;
            toTray.IsChecked = config.MinimizeToTray;
            stayOpen.IsChecked = config.StayOpen;
            editor.RecordSticks = config.RecordSticks;
            modeHidden.Click += async (s, e) => await SetMode(true);
            modeSimple.Click += async (s, e) => await SetMode(false);
            Get<Button>("LeaveSimple").Click += async (s, e) =>
            {
                if (CanHide) { await SetMode(true); return; }
                config.HideRealController = true;
                SaveConfig();
                if (services.CanHide()) ShowMode(); else await InstallAsync(new[] { Driver.HidHide });
            };
            Get<Button>("LanguageChoice").Click += (s, e) =>
            {
                var menu = Menu((Button)s);
                foreach (var l in L.All) { var id = l.Key; Add(menu, id == L.Language ? "\uE73E" : "", l.Value, () => SetLanguage(id)); }
                menu.IsOpen = true;
            };
            autoStart.Click += (s, e) => { config.StartOnOpen = autoStart.IsChecked == true; SaveConfig(); };
            toTray.Click += (s, e) => { config.MinimizeToTray = toTray.IsChecked == true; SaveConfig(); };
            stayOpen.Click += (s, e) => { config.StayOpen = stayOpen.IsChecked == true; SaveConfig(); };

            tray = new TrayIcon(AppName, ShowAgain, ToggleRun, Quit);
            Application.Current.SessionEnding += WindowsCloses;
            raw.Pressed += (s, slot) => { if (Dispatcher.CheckAccess()) OnSignal(s, slot); else Dispatcher.BeginInvoke(new Action(() => OnSignal(s, slot))); };
            Localize();
            Microsoft.Win32.SystemEvents.SessionSwitch += SessionSwitched;
            timer.Tick += (s, e) => Tick();
            timer.Interval = TimeSpan.FromMilliseconds(16);
            timer.Start();
            autoPending = config.StartOnOpen || Updater.Resumes;
            if (problem != null) Damaged(problem);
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
            Get<Button>("LanguageChoice").Content = Ui.WithArrow(L.NameOf(L.Language));
            foreach (var c in cards.Cast<Card>().Concat(triggerCards)) c.Localize();
            L.Refresh(motion.Root);
            ShowTurning();
            L.Refresh(driftPage.Root);
            L.Refresh(calibrationPage.Root);
            L.Refresh(keyPage.Root);
            L.Refresh(teachPage.Root);
            L.Refresh(testPage.Root);
            if (TestOpen) testPage.Clear();
            L.Refresh(doctorPage.Root);
            ShowKeys();
            if (KeysOpen) FillKeys();
            shownDrift = shownCalibration = shownHealth = "";
            ShowExtras();
            Get<TextBlock>("FolderText").Text = services.Folder + "\n" + L.T("The program is a single file: move it wherever you like, your settings follow.");
            BuildDrivers();
            ShowAppearance();
            shownPads = "";
            ShowPads();
            OpenProfile();
            ShowMode();
            UpdateStatus();
        }

        bool Simple { get { return !config.HideRealController || !CanHide; } }
        // The game keeps the real controller and only gets the rules on top. Not for those that it couldn't read anyway.
        bool AddsOnly { get { return Simple && (chosen == null || !chosen.Pad.IsUnseen && !chosen.Pad.IsGeneric); } }

        internal async Task SetMode(bool hidden)
        {
            if (config.HideRealController == hidden || state == RunState.Busy || checks > 0) { ShowMode(); return; }
            config.HideRealController = hidden;
            SaveConfig();
            ShowMode();
            BuildRules();
            if (state == RunState.Running) await Restart(); else UpdateStatus();
        }

        void ShowMode()
        {
            modeHidden.IsChecked = !Simple;
            modeSimple.IsChecked = Simple;
            Get<Hint>("ModeHelp").Stays = !CanHide;
            Get<Hint>("ModeHelp").Text = !CanHide ? L.T("HidHide must be installed to hide the controller. Without it, only simple mode is available.")
                : Simple && chosen != null && chosen.Pad.IsGeneric ? L.T("Nothing to unplug: your game gets a controller made from yours, with every setting. If it also reads the real one and each press counts twice, hide it completely.")
                : Simple ? L.T("Nothing to unplug: your game keeps the real controller and the tool only adds what your rules send. Best for rear buttons. Stick, trigger and vibration settings do nothing here, and a front button with a rule still sends itself.")
                : L.T("Every setting works. If your game is already running when you click Start, unplug the controller and plug it back in once.");
            ShowKind();
            ShowDriverNote();
            Get<FrameworkElement>("SimpleNote").Visibility = AddsOnly && (tabs[1].IsChecked == true || tabs[2].IsChecked == true || tabs[3].IsChecked == true) ? Visibility.Visible : Visibility.Collapsed;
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

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            var handle = new WindowInteropHelper(this).Handle;
            ColourCaption();
            HwndSource.FromHwnd(handle).AddHook(Hook);
            raw.Register(handle);
        }

        const int WmPlugged = 0x219;

        IntPtr Hook(IntPtr window, int message, IntPtr w, IntPtr l, ref bool handled)
        {
            if (message == RawInput.WmInput) raw.Handle(l);
            else if (message == RawInput.WmDeviceChange) raw.Forget(l);
            else if (message == WmPlugged) nextSlow = 0; // a controller shows up at once, on any port
            return IntPtr.Zero;
        }

        protected override void OnContentRendered(EventArgs e)
        {
            base.OnContentRendered(e);
            Opened();
        }

        async void Opened()
        {
            if (!loading) return;
            loading = false;
            Updater.CleanUp(exe);
            var closed = L.T("The tool closed unexpectedly last time: the real controller is visible again.");
            if (!hidHide.HasPendingUndo) { if (Guard.Acted(services.Folder)) Toast(closed); return; }
            try
            {
                await Task.Run(() => { lock (hidGate) if (!wantHidden) hidHide.Restore(); });
                Toast(closed);
            }
            catch (Exception ex) { Toast(ex.Message, isProblem: true); }
        }

        protected override void OnStateChanged(EventArgs e)
        {
            base.OnStateChanged(e);
            if (WindowState == WindowState.Minimized && config.MinimizeToTray) PutAway();
        }

        void PutAway()
        {
            Hide();
            tray.Show(state == RunState.Running, ShowActivated);
        }

        // Closes for good, even when closing the window only puts it next to the clock.
        internal void Quit()
        {
            quitting = true;
            Close();
        }

        internal void WindowsCloses(object sender, SessionEndingCancelEventArgs e) { quitting = true; SaveHealth(); }

        internal void ShowAgain()
        {
            Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            if (ShowActivated) Activate();
            tray.Hide();
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (Installing)
            {
                e.Cancel = true;
                quitting = false;
                if (!IsVisible) Dispatcher.BeginInvoke(new Action(ShowAgain));
                Toast(L.T("Wait for the installation to finish."), isProblem: true);
            }
            else if (config.StayOpen && !quitting) { e.Cancel = true; KeepPlace(); PutAway(); }
            else if (state == RunState.Busy) { closeWhenReady = true; e.Cancel = true; }
            else KeepPlace();
            base.OnClosing(e);
        }

        void KeepPlace()
        {
            if (WindowState != WindowState.Minimized) config.Maximized = WindowState == WindowState.Maximized;
            var b = RestoreBounds;
            if (!b.IsEmpty && b.Width >= MinWidth) { config.Window = new[] { b.Left, b.Top, b.Width, b.Height }; }
            saveTimer.Stop();
            SaveConfig();
        }

        protected override void OnClosed(EventArgs e)
        {
            timer.Stop();
            Microsoft.Win32.SystemEvents.SessionSwitch -= SessionSwitched;
            if (Application.Current != null) Application.Current.SessionEnding -= WindowsCloses;
            tray.Dispose();
            if (wheel != null) wheel.Close();
            CloseOver();
            if (server != null) server.Dispose();
            EndFinder();
            foreach (var s in seats) { Close(s.Ears); if (s.Motors != null) s.Motors.Dispose(); }
            StopTrial();
            if (homeKeys != null) homeKeys.Dispose();
            foreach (var s in seats.Where(x => x.Host != null && !x.Pad.IsUnseen)) Collect(s);
            SaveHealth();
            keys.Stop();
            sound.Dispose();
            if (keyEars != null) keyEars.Dispose();
            closing.Wait(2000);
            services.MouseSide.Dispose();
            services.Nearby.Dispose();
            if (config.OffOnStop) foreach (var s in seats.Where(x => x.Slot >= 0 && !x.Setup.Off && !x.Pad.IsPhone)) pads.TurnOff(s.Slot);
            try { StopCore(); pads.Dispose(); }
            catch (Exception ex) { MessageBox.Show(L.T("The real controller could not be shown again: {0}", ex.Message) + "\n" + L.T("Open the tool again to retry."), AppName); }
            base.OnClosed(e);
        }

        // Releases are not reported on the lock screen.
        void SessionSwitched(object sender, Microsoft.Win32.SessionSwitchEventArgs e) { raw.Clear(); }

        protected override void OnDeactivated(EventArgs e)
        {
            base.OnDeactivated(e);
            if (EditorOpen && !services.Alone) editor.Unfocused();
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            // A rear button also types its key: it must not write or press anything here.
            if (raw.IsTyping) { e.Handled = true; return; }
            if (EditorOpen && editor.Typing) { e.Handled = true; if (!e.IsRepeat) editor.OnKey(KeyOf(e), true); return; }
            int page = e.Key - Key.D1;
            if (EditorOpen && editor.Capturing && e.Key != Key.Escape) { e.Handled = true; return; }
            bool ctrl = Keyboard.Modifiers == ModifierKeys.Control;
            if (SearchKey(e)) { }
            else if (e.Key == Key.F && ctrl && !EditorOpen) OpenSearch();
            else if (e.Key == Key.Escape && CodeOpen) CloseCode();
            else if (e.Key == Key.Escape && GuideOpen) LeaveGuides();
            else if (e.Key == Key.Escape && TestOpen) LeaveTest();
            else if (e.Key == Key.Escape && TeachOpen) LeaveTeach();
            else if (e.Key == Key.Escape && DoctorOpen) LeaveDoctor();
            else if (e.Key == Key.Escape && LibraryOpen) { if (libraryPage.Offering) libraryPage.HideOffer(); else LeaveLibrary(); }
            else if (e.Key == Key.Escape && KeysOpen) { if (keyPage.Asking) keyPage.Cancel(); else LeaveKeys(); }
            else if (e.Key == Key.Escape && EditorOpen) editor.Escape();
            else if (e.Key == Key.S && ctrl && EditorOpen) editor.Save();
            else if (e.Key == Key.N && ctrl && !EditorOpen) NewRule();
            else if (page >= 0 && page < tabs.Length && ctrl && !EditorOpen) { Home(); tabs[page].IsChecked = true; }
            else if (e.Key == Key.F5 && !e.IsRepeat) ToggleRun();
            else if (PastesCode(e)) { var ignored = PasteCode(); }
            else { base.OnPreviewKeyDown(e); return; }
            e.Handled = true;
        }

        async void ToggleRun() { if (state == RunState.Stopped) await StartAsync(); else if (state == RunState.Running) await StopAsync(); }

        internal async Task StartAsync()
        {
            if (state != RunState.Stopped) return;
            autoPending = false;
            if (Installing) return;
            if (!services.HasBus()) { Toast(L.T("The ViGEmBus driver, which creates the virtual controller, is missing."), L.T("Install"), async () => await InstallAsync(Needed()), true); return; }
            if (!HasBus) { Toast(L.T("Restart Windows to finish installing {0}.", Driver.ViGEmBus.Name), isProblem: true); return; }
            Look();
            var playing = seats.Where(x => x.Slot >= 0 && !x.Setup.Off).ToList();
            if (playing.Count == 0) { Toast(seats.Count > 0 ? L.T("This controller is not used: turn it on in the Controllers tab.") : L.T("Controller not found. Plug it in and try again."), isProblem: true); return; }
            state = RunState.Busy;
            starting = true;
            lastProblem = null;
            HideToast();
            raw.Clear();
            foreach (var x in seats) { x.Replugged = x.Refused = x.HalfChanged = x.HalfSeen = false; x.SeenReconnections = 0; }
            wantHidden = !Simple;
            busyText = wantHidden ? L.T("Hiding the real controller from games.") : playing.Count > 1 ? L.T("Creating the virtual controllers.") : L.T("Creating the virtual controller.");
            UpdateStatus();
            var all = config.Profiles.ToList();
            bool asOne = AsOne;
            var asked = playing.Select(x => new { Pad = x.Pad, Profile = ProfileOf(x), Kind = x.Setup.Kind(), Port = x.Port }).ToList();
            var made = new Host[asked.Count];
            var missing = new List<PadInfo>();
            Exception error = null;
            try
            {
                await Task.Run(() =>
                {
                    if (wantHidden) services.Guard(services.Folder);
                    if (wantHidden) lock (hidGate) missing = HideAll(asked.Select(x => x.Pad).ToList());
                    if (missing.Count == asked.Count) throw new InvalidOperationException(NotSeen(missing));
                    Host lead = null;
                    for (int i = 0; i < made.Length; i++)
                    {
                        if (missing.Contains(asked[i].Pad)) continue;
                        bool joins = asOne && !asked[i].Pad.IsKeys;
                        made[i] = Make(asked[i].Pad, asked[i].Profile, all, asked[i].Kind, asked[i].Port, !wantHidden, made.Where(h => h != null).ToList(), joins ? lead : null);
                        if (joins && lead == null) lead = made[i];
                    }
                });
            }
            catch (Exception e) { error = e; }
            for (int i = 0; i < made.Length; i++) if (made[i] != null) Seated(playing[i], made[i]); else playing[i].Refused = true;
            if (error != null)
            {
                try { await Task.Run((Action)StopCore); } catch (Exception e) { error = e; }
                Problem(error.Message);
            }
            else if (missing.Count > 0) Toast(NotSeen(missing), isProblem: true);
            Ready(error == null ? RunState.Running : RunState.Stopped);
        }

        string NotSeen(IEnumerable<PadInfo> missing) { return L.T("HidHide can't find this controller: {0}. Unplug it and plug it back in, or choose simple mode in the Controllers tab.", string.Join(", ", missing.Select(p => p.Name).Distinct())); }

        const int PatienceMs = 3000, AskAgainMs = 300, CheckMs = 500;
        internal static int Checks = 20;

        // HidHide doesn't see at once a controller that has just been plugged in, or that changes mode. Returns those it never saw.
        List<PadInfo> HideAll(List<PadInfo> asked)
        {
            asked = asked.Where(p => !p.IsUnseen).ToList();
            var left = asked.ToDictionary(p => p, p => p); // as it was, as it is now
            if (left.Count == 0) return asked;
            for (int waited = 0; ; waited += AskAgainMs)
            {
                var unseen = hidHide.Hide(exe, left.Values.ToArray());
                foreach (var p in left.Where(x => !unseen.Contains(x.Value)).Select(x => x.Key).ToList()) left.Remove(p);
                if (left.Count == 0 || waited >= PatienceMs) return left.Keys.ToList();
                Thread.Sleep(AskAgainMs);
                var now = pads.Real(pads.List()).Where(n => asked.All(a => left.ContainsKey(a) || a.Slot != n.Slot)).ToList();
                foreach (var p in left.Keys.ToList()) left[p] = now.Where(n => n.SameModel(p)).OrderBy(n => n.Slot == p.Slot ? 0 : 1).FirstOrDefault() ?? p;
            }
        }

        internal async Task StopAsync()
        {
            if (state != RunState.Running) return;
            state = RunState.Busy;
            starting = false;
            busyText = L.T("Putting the controller back as before.");
            UpdateStatus();
            var slots = seats.Where(s => s.Host != null && s.Slot >= 0 && !s.Pad.IsPhone).Select(s => s.Slot).ToList();
            try
            {
                await Task.Run((Action)StopCore);
                if (config.OffOnStop && !restarting) foreach (int slot in slots) pads.TurnOff(slot);
            }
            catch (Exception e) { Toast(L.T("The real controller could not be shown again: {0}", e.Message), isProblem: true); }
            Ready(RunState.Stopped);
        }

        void Problem(string message)
        {
            lastProblem = message;
            Toast(message, isProblem: true);
            var text = L.T("The tool stopped: {0}", message);
            tray.Warn(text);
            Over(text, SignProblem);
        }

        void Ready(RunState next)
        {
            state = next;
            if (next == RunState.Stopped) HideWheel(); else PrepareWheel();
            PrepareOver();
            nextSlow = nextBattery = 0;
            UseFeel();
            FollowKeys();
            FollowSound();
            FollowMotors();
            ShowPads();
            UpdateStatus();
            if (closeWhenReady) Close();
        }

        void StopCore()
        {
            wantHidden = false;
            foreach (var s in seats.Where(x => x.Host != null).ToList())
            {
                var h = s.Host;
                s.Host = null;
                s.Gone = h.Slot < 0;
                if (h.Current != null) s.Pad = h.Current;
                h.Dispose();
                if (server != null) server.Leave(s.Port);
            }
            lock (hidGate) hidHide.Restore();
        }

        // True when it was already hidden where it is now, null when HidHide doesn't see it.
        bool? Cover(PadInfo pad)
        {
            lock (hidGate)
            {
                if (!wantHidden) return true;
                var covered = hidHide.CoversConnected(pad);
                if (covered == false) hidHide.Hide(exe, pad);
                return covered;
            }
        }

        // It is back. The other controllers keep playing whatever happens here, and one that leaves again is looked at the next time it is back.
        async void CheckReplug(Seat seat, bool whole)
        {
            int times = seat.Host.Reconnections;
            var pad = seat.Pad;
            bool? covered = null;
            Exception error = null;
            seat.Checking = true;
            for (int i = 0; i < Checks && covered == null; i++)
            {
                if (i > 0) await Task.Delay(CheckMs);
                if (state != RunState.Running || seat.Host == null || seat.Host.Slot < 0 || seat.Host.Reconnections != times) { seat.Checking = false; return; }
                pad = seat.Host.Current;
                error = null;
                checks++;
                try { covered = await Task.Run(() => Cover(pad)); }
                catch (Exception e) { error = e; }
                checks--;
            }
            seat.Checking = false;
            if (state != RunState.Running || seat.Host == null) return;
            bool before = seat.Replugged || seat.HalfSeen;
            seat.Replugged = covered == true && (whole || before);
            seat.HalfSeen = covered == false && !whole && before;
            if (covered == null) Toast(error != null ? Of(seat, error.Message) : NotSeen(new[] { pad }), isProblem: true);
            else if (covered == false) Toast(Of(seat, pad.Wireless ? L.T("This controller is new for the tool: turn it off and on again once.") : L.T("This USB port is new for the tool: unplug the controller and plug it back in once more.")), isProblem: true);
            UpdateStatus();
        }

        // Still open in the programs that were running when they were hidden.
        List<Seat> ToReplug() { return state == RunState.Running && wantHidden ? seats.Where(x => x.Host != null && x.Slot >= 0 && !x.Pad.IsUnseen && !x.Replugged).OrderBy(x => x == chosen ? 0 : 1).ToList() : new List<Seat>(); }

        async Task ReplugAsync()
        {
            var units = ToReplug().Where(x => UsbPort.CanCycle(x.Pad)).Select(x => x.Pad.Unit).Distinct().ToArray();
            if (replugging || units.Length == 0) return;
            replugging = true;
            UpdateStatus();
            int error = await Task.Run(() => services.Replug(units));
            replugging = false;
            if (error != 0) Toast(error == MouseSide.Cancelled ? L.T("Windows needs your permission for this. You can also do it by hand.") : L.T("Windows could not do it (error {0}). Do it by hand.", error), isProblem: true);
            UpdateStatus();
        }

        Pad ReadRaw()
        {
            int s = Slot;
            Pad p;
            return s >= 0 && ReadSlot(s, out p) ? p : new Pad();
        }

        bool ReadSlot(int slot, out Pad p)
        {
            if (slot != KeyPad.Slot) return pads.TryRead(slot, out p);
            p = keys.Now;
            return true;
        }

        // As the engine reads it: a worn stick is corrected before anything else.
        Pad ReadPad()
        {
            var p = ReadRaw();
            if (chosen != null && !AddsOnly) mender.Fix(chosen.Wear, ref p);
            return p;
        }
        readonly Mender mender = new Mender();

        // With the sticks as the game gets them: that is what a macro has to send again.
        Pad ReadSent()
        {
            var p = ReadPad();
            if (AddsOnly) return p;
            var s = config.Profile;
            s.LeftStick.Apply(ref p.LX, ref p.LY);
            s.RightStick.Apply(ref p.RX, ref p.RY);
            if (s.SwapSticks) { short x = p.LX, y = p.LY; p.LX = p.RX; p.LY = p.RY; p.RX = x; p.RY = y; }
            return p;
        }

        void Tick()
        {
            double now = clock.Elapsed.TotalMilliseconds;
            if (now >= nextSlow)
            {
                nextSlow = now + 400;
                if (state != RunState.Busy) Look();
                if (!Installing && (hadBus != HasBus || couldHide != CanHide)) { var ignored = DriversChanged(); }
                var error = Work.TakeFailure();
                if (error != null && error.ToString() != lastError) { lastError = error.ToString(); Toast(L.T("Something unexpected happened, but the tool keeps running."), isProblem: true); }
                var failed = Hosts.FirstOrDefault(x => x.Failure != null);
                if (failed != null && state == RunState.Running) { Problem(failed.Failure.Message); ToggleRun(); }
                else if (state == RunState.Running)
                {
                    foreach (var back in seats.Where(x => x.Host != null && x.Host.Slot >= 0 && !x.Pad.IsUnseen && !x.Checking && (x.HalfChanged || x.Host.Reconnections != x.SeenReconnections)).ToList())
                    {
                        bool whole = back.Host.Reconnections != back.SeenReconnections;
                        back.SeenReconnections = back.Host.Reconnections;
                        back.HalfChanged = false;
                        if (wantHidden) CheckReplug(back, whole);
                    }
                    foreach (var x in seats.Where(x => x.Host != null)) x.Host.TakesPlace = wantHidden && !x.Replugged && !x.Pad.IsUnseen;
                }
                WatchGames();
                WatchExtras(now);
                WatchSpeed(now);
                WatchHealth(now);
                WatchPhones(now);
                WatchLibrary(now);
                if (autoPending && state == RunState.Stopped && Seen != null && !pads.Direct.Settling && !loading && !Installing && HasBus) ToggleRun();
                UpdateStatus();
            }
            var h = host;
            // Drawing the controller costs the most: not done for a window that a game hides.
            bool visible = IsVisible && WindowState != WindowState.Minimized && (IsActive || !services.Covered(new WindowInteropHelper(this).Handle));
            ShowLightNow(now);
            WatchSwitches(now);
            WatchTurn(now);
            timer.Interval = TimeSpan.FromMilliseconds(finder != null || GuideOpen || TeachOpen || (KeysOpen || TestOpen || DoctorOpen) && visible ? 16 : !visible ? PadOverWanted ? 16 : LightMoves || turning != null ? 60 : 250 : IsActive || EditorOpen || PadOverWanted ? 16 : 50);
            foreach (var x in Hosts) x.Muted = x == h && (EditorOpen && editor.Muting || finder != null || GuideOpen || TestOpen || TeachOpen);
            WatchFinder(now);
            if (DriftOpen) driftPage.Tick(Slot >= 0, ReadRaw(), now);
            if (CalibrationOpen) calibrationPage.Tick(tape.Take(), ReadRaw(), now);
            if (TeachOpen) TickTeach(now);
            if (KeysOpen && visible) TickKeys(now);
            if (TestOpen && (visible || Slot < 0)) TickTest(now);
            if (!PadOverWanted && padOver != null && padOver.Shown) padOver.Leave();
            if (!visible && !PadOverWanted) return;

            var input = ReadPad();
            if (h != null && h.Typing != null) input = input.Plus(keys.Now);
            ICollection<Btn> sent = h != null ? h.TakeSent() : new List<Btn>();
            Pad? output = h != null ? h.Output : (Pad?)null;
            var down = raw.DownAt(Slot);
            if (PadOverWanted) DrawPadOver(now, input, sent, output, RearDown(down));
            if (!visible) return;
            if (DoctorOpen) TickDoctor(now, input, down);
            ShowDots();
            if (EditorOpen)
            {
                var shown = editor.Tick(input, now);
                if (shown.HasValue) { sent = shown.Value.Held(); output = shown; }
            }
            bool connected = Slot >= 0;
            if (pages[1].IsVisible) { cards[0].Show(connected, input.LX, input.LY, now); cards[1].Show(connected, input.RX, input.RY, now); }
            if (pages[3].IsVisible) { var copy = input; var tuned = TunedNow; senses.Read(now, ref copy, Slot >= 0 ? calibrator.Fix(tuned, pads.Motion(Slot)) : null, pads.Corrected(Slot), tuned); ShowMotion(connected, now, input, RearDown(down)); }
            if (pages[4].IsVisible && readings.IsVisible) ShowReadings(connected, now, ReadRaw());
            if (pages[4].IsVisible && now >= nextPace) { nextPace = now + 200; ShowPace(); }
            if (pages[2].IsVisible) { TickSound(); triggerCards[0].Show(connected, input.LT); triggerCards[1].Show(connected, input.RT); }
            if (map.IsVisible) map.Show(connected, input, sent, output, now, RearDown(down));
            else { padView.Show(connected, input, sent, output, now); padView.ShowRear(RearDown(down)); }
            foreach (var c in rearChips) Highlight(c.Value, down.Contains(c.Key));
            foreach (var l in lights) l.Value.Fill = Ui.Brush(h != null && h.IsActive(l.Key) ? "Accent" : "LineStrong");
            WatchDrift(now, input);
        }

        static void Highlight(Border chip, bool on)
        {
            chip.Background = Ui.Brush(on ? "Text" : "Raised");
            ((TextBlock)chip.Child).Foreground = on ? Ui.Brush("OnLight") : Ui.Neutral;
        }

        // Below 0: the controller is not known, or there is only one.
        void OnSignal(string signal, int slot)
        {
            if (slot >= 0 && slot != Slot || chosen == null) return;
            if (chosen.Heard.Add(signal)) BuildRear();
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
            tabs[2].Tag = p.LeftTrigger.IsDefault() && p.RightTrigger.IsDefault() && !p.SwapTriggers && p.Vibration == 100 && p.Sound.IsDefault() && !p.SwapMotors && !p.EndVibration && !p.TriggerShake && p.Debounce == 0 && p.MouseSpeed == 100 && !p.MouseRush && !p.NoPad ? null : "changed";
            tabs[3].Tag = p.HasMotion() ? "changed" : null;
            UseFeel();
            Get<TextBlock>("DebounceText").Text = p.Debounce == 0 ? L.T("normal") : p.Debounce + " ms";
            Get<TextBlock>("MouseSpeedText").Text = L.T("{0}%", p.MouseSpeed);
            ShowSound();
            ShowMotors();
            ShowPhoneShake();
            vibrationText.Text = p.Vibration == 0 ? L.T("none") : L.T("{0}%", p.Vibration);
        }

        async Task TestVibration()
        {
            int s = Slot;
            if (s < 0) { Toast(L.T("Plug in the controller first."), isProblem: true); return; }
            byte power = (byte)Math.Min(255, 255 * config.Profile.Vibration / 100);
            if (chosen.Pad.IsGeneric) { Toast(L.T("The tool can't make this controller vibrate: it only listens to it.")); return; }
            await TestTriggers();
            if (pads.Phones.Shakes(s) == false) Toast(L.T("This phone can't vibrate: the edges of its screen light up instead."));
            pads.Rumble(s, power, power);
            await Task.Delay(500);
            pads.Rumble(s, 0, 0);
        }

        IEnumerable<Rule> RulesOf(string signal) { return Rules.Where(r => Rule.Parts(r.Source).Any(p => p == signal || links.Mine(p) == signal)); }

        void PickOnDrawing(Btn b) { if (EditorOpen) editor.Pick(b); else OpenFor("PAD:" + b); }

        internal void OpenFor(string signal)
        {
            var rule = RulesOf(signal).OrderBy(r => Rule.Parts(r.Source).Length + (r.While.Length > 0 ? 1 : 0)).FirstOrDefault();
            if (rule != null) Edit(rule); else NewRule(signal);
        }

        string Describe(Btn b)
        {
            if (EditorOpen) return Labels.Long(b);
            var actions = RulesOf("PAD:" + b).Where(r => r.Enabled).Select(r => (Rule.Parts(r.Source).Length > 1 || r.While.Length > 0 ? Labels.Source(r) + " : " : "") + Labels.Action(r)).ToList();
            return Labels.Long(b) + "\n" + (actions.Count > 0 ? string.Join("\n", actions) + "\n" + L.T("Click to edit.") : L.T("Click to give it an action."));
        }

        string HowToReplug(List<Seat> all)
        {
            var one = all[0];
            if (all.Count == 1) return Of(one, one.Pad.Wireless ? L.T("Turn the controller off, then on again") : L.T("Unplug the controller, then plug it back in"));
            return all.Any(x => x.Pad.Wireless) ? L.T("Disconnect the controllers, then connect them again") : L.T("Unplug the controllers, then plug them back in");
        }

        void UpdateStatus()
        {
            var h = host;
            bool running = state == RunState.Running, found = Slot >= 0;
            string icon, color, title, text;
            var seenPad = Seen;
            var waiting = ToReplug();
            bool hiding = running && (replugging || waiting.Count > 0 && waiting.All(x => x.Checking));
            if (hiding) waiting.Clear();
            if (state == RunState.Busy || hiding) { icon = "\uE895"; color = "Muted"; title = L.T("One moment"); text = hiding ? L.T("Hiding the real controller from games.") : busyText; }
            else if (found && chosen.Setup.Off) { icon = "\uE71A"; color = "Muted"; title = L.T("Controller not used"); text = L.T("The tool leaves it alone. Turn it on in the Controllers tab."); }
            else if (running && chosen != null && chosen.Pad.IsKeys) { icon = keys.On ? "\uE7FC" : "\uE73E"; color = "Accent"; title = L.T("Active"); text = keys.On ? L.T("The keyboard and the mouse are a controller. {0} gives them back.", KeyNames.Name(config.Keys.Start)) : L.T("In your game, press {0}: the keyboard and the mouse become a controller.", KeyNames.Name(config.Keys.Start)); }
            else if (!found) { icon = "\uE88E"; color = "Red"; title = L.T("Controller not found"); text = running ? L.T("Plug the controller back in: everything will resume on its own.") : L.T("Plug in your controller, whatever its brand, or connect it over Bluetooth."); }
            else if (!running && lastProblem != null) { icon = "\uE7BA"; color = "Amber"; title = L.T("Stopped because of a problem"); text = lastProblem; }
            else if (!running) { icon = "\uE71A"; color = "Muted"; title = L.T("Stopped"); text = L.T("Your settings do nothing until the tool is started."); }
            else if (!wantHidden) { icon = "\uE73E"; color = "Accent"; title = L.T("Active, simple mode"); text = seenPad.IsGeneric ? L.T("Profile “{0}”. Your game sees a controller made from yours: {1}.", config.Profile.Name, Labels.NameOf(LeadOf(chosen).Setup.Kind())) : L.T("Profile “{0}”. Your game keeps its controller and receives your rules on top.", config.Profile.Name); }
            else if (waiting.Count > 0) { icon = "\uE88E"; color = "Amber"; title = HowToReplug(waiting); text = (waiting.Count > 1 ? string.Join(", ", waiting.Select(NameOf)) + ". " : "") + L.T("So that nothing is doubled in your game. To avoid this step, choose simple mode in the Controllers tab."); }
            else if (AsOne && Partners.Count(x => x.Host != null) > 1) { icon = "\uE73E"; color = "Accent"; title = L.T("Active"); text = L.T("{0} play as one controller.", string.Join(" + ", Partners.Where(x => x.Host != null).Select(NameOf))); }
            else { icon = "\uE73E"; color = "Accent"; title = L.T("Active"); text = L.T("Profile “{0}”. You can play, keep the tool open.", (h != null && h.Layer != null ? h.Layer : config.Profile).Name); }
            if (statusIcon.Text != icon && !loading) Motion.Pop(statusIcon);
            statusIcon.Text = icon;
            statusIcon.Foreground = statusHalo.Fill = Ui.Brush(color);
            statusTitle.Text = title;
            statusText.Text = text;
            skipReplug.Visibility = waiting.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            Get<FrameworkElement>("AutoReplug").Visibility = waiting.Any(x => UsbPort.CanCycle(x.Pad)) ? Visibility.Visible : Visibility.Collapsed;

            bool on = running || state == RunState.Busy && !starting;
            start.Content = on ? L.T("Stop") : L.T("Start");
            start.Tag = on ? "\uE71A" : "\uE768";
            start.Style = Ui.Res<Style>(on ? "Button" : "Go");
            start.IsEnabled = state == RunState.Running || state == RunState.Stopped && seats.Any(x => x.Slot >= 0 && !x.Setup.Off);
            Get<FrameworkElement>("ModeChoice").IsEnabled = CanHide && !Busy;
            Get<FrameworkElement>("KindChoice").IsEnabled = !Busy;
            var seen = seenPad;
            padIcon.Fill = Ui.Brush(found ? "Accent" : "Red");
            padIcon.Kind = PadIcon.KindOf(seen);
            padText.Text = seen != null ? NameOf(chosen) + (battery >= 0 ? ", " + BatteryText() : "") : L.T("Not plugged in");
            var leave = Get<Button>("LeaveHere");
            leave.Visibility = seen != null && seen.CanLeave ? Visibility.Visible : Visibility.Collapsed;
            leave.ToolTip = seen != null && seen.CanLeave ? L.T("Disconnect {0}", NameOf(chosen)) + "\n" + LeaveHelp(chosen) : null;
            bool standard = StandardMode, other = seen != null && !Models.IsG7Pro(seen.Pid);
            bool poses = seen != null && seen.Poses;
            Get<FrameworkElement>("RearBox").Visibility = seen != null && (seen.IsReadHere && !poses || seen.IsKeys) ? Visibility.Collapsed : Visibility.Visible;
            bool phone = seen != null && seen.IsPhone;
            Get<FrameworkElement>("TeachHere").Visibility = seen != null && seen.IsGeneric && seen.Guessed ? Visibility.Visible : Visibility.Collapsed;
            Get<Button>("DetectRear").Visibility = Get<Button>("AddRear").Visibility = poses || phone ? Visibility.Collapsed : Visibility.Visible;
            Get<FrameworkElement>("RearTitle").Visibility = phone ? Visibility.Collapsed : Visibility.Visible;
            Get<FrameworkElement>("PhoneTitle").Visibility = phone ? Visibility.Visible : Visibility.Collapsed;
            rearHelp.Text = poses ? L.T("Over Bluetooth, this controller passes itself off as a PS4 one and doesn't send its paddles. Connect it with its cable, in PC mode, to use them.")
                : standard && pads.Direct.Settling ? L.T("The controller is changing mode, one moment.") : standard ? L.T("The controller is in standard mode: the PC can't see its rear buttons. Close GameSir Nexus if it is open, or hold View + X for 3 seconds.")
                : rearChips.Count == 0 && seen != null && seen.IsGeneric && !other ? L.T("Over Bluetooth, this controller only sends its rear buttons once they have a function in GameSir Nexus. With its cable or its receiver, the tool reads them directly.")
                : rearChips.Count == 0 && other ? L.T("Paddles or other extra buttons? Click Detect, even if the tool doesn't know this controller.")
                : rearChips.Count == 0 ? L.T("Press a rear button: it will show up here. If not, assign it a key in GameSir Nexus.") : "";
            rearHelp.Foreground = Ui.Brush(standard || poses ? "Amber" : "Muted");
            rearHelp.Visibility = rearHelp.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            Title = running && found ? L.T("{0} (active)", AppName) : AppName;
            tray.Update(running, title);
        }

        internal bool EditorOpen { get { return editorHost.Visibility == Visibility.Visible; } }

        void ShowEditor(bool show)
        {
            bool was = EditorOpen;
            Home();
            StopLearning();
            editorHost.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            Get<Button>("SearchHere").IsEnabled = Get<Button>("DoctorHere").IsEnabled = !show;
            pagesBox.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
            if (show) { editingIn = config.Profile; tabs[0].IsChecked = true; }
            ShowPage(false);
            if (show != was) { if (show) Motion.Enter(editorHost, 28, 0); else Motion.Enter(pagesBox, -28, 0); }
            PlaceToast();
            if (show) HideToast(); else Keyboard.ClearFocus();
        }

        internal void NewRule(string source = null) { editing = null; ShowEditor(true); editor.Open(new Rule { Source = source, Target = "" }, L.T("New rule")); }

        internal void Edit(Rule rule) { editing = rule; ShowEditor(true); editor.Open(links.Mine(rule), L.T("Edit rule")); }

        void Duplicate(Rule rule)
        {
            editing = null;
            var copy = links.Mine(rule);
            copy.Source = null;
            copy.Enabled = true;
            ShowEditor(true);
            editor.Open(copy, L.T("New rule (copy)"));
        }

        void Save(Rule rule)
        {
            rule = links.Kept(rule);
            int i = editing == null ? -1 : Rules.IndexOf(editing);
            if (i >= 0) Rules[i] = rule; else Rules.Add(rule);
            ShowEditor(false);
            Changed();
            if (i < 0) Motion.Enter(ruleList.Children[Rules.Count - 1], 0, 14, 260, 80);
            if (state == RunState.Stopped && Slot >= 0) Toast(L.T("Rule saved"), L.T("Start"), async () => await StartAsync());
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
            PrepareWheel();
            try { Spread(); }
            catch (FormatException e) { Toast(e.Message, isProblem: true); }
            UpdateStatus();
        }

        // To every controller that plays with this profile.
        void Spread()
        {
            foreach (var x in seats.Where(x => x.Host != null))
                if (ProfileOf(x) == config.Profile) x.Host.SetProfile(config.Profile, config.Profiles, RearOf(x)); else x.Host.Remember(config.Profiles);
        }

        void SaveConfig()
        {
            try { KeepCopy(); config.Save(ConfigPath); }
            catch (Exception e)
            {
                if (!(e is IOException || e is UnauthorizedAccessException)) throw;
                Toast(L.T("Settings not saved: {0}", e.Message), isProblem: true);
            }
        }

        // Another profile has its own buttons and its own names.
        IEnumerable<string> KnownRear() { return RearIn(new[] { config.Profile }).Select(links.Mine).Distinct().ToList(); }

        IEnumerable<string> RearIn(IEnumerable<Profile> profiles)
        {
            return profiles.SelectMany(p => p.Names.Keys.Concat(p.Rules.SelectMany(r => Rule.Parts(r.Source)))).Concat(Taught(chosen).Values).Concat(rear.Values).Concat(chosen != null ? chosen.Heard : new HashSet<string>()).Where(s => !string.IsNullOrEmpty(s) && !Labels.IsPad(s)).Distinct().OrderBy(Labels.Source).Take(12).ToList();
        }

        void BuildRear()
        {
            FindRear();
            FillMap();
            rearList.Children.Clear();
            rearChips.Clear();
            foreach (var s in KnownRear().Where(s => rearMap.NameAway(s) == null))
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
            foreach (var c in triggerCards) c.ShowStage();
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
            line.Children.Add(new TextBlock { Text = Labels.Source(rule), FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            var arrow = Ui.Icon("\uE72A", "Muted", 11);
            arrow.Margin = new Thickness(12, 2, 12, 0);
            line.Children.Add(arrow);

            FrameworkElement strip = null;
            var problem = rule.Validate();
            if (problem != null) { }
            else if (rule.Mode == RuleMode.Macro || rule.Mode == RuleMode.Recoil)
            {
                bool recoil = rule.Mode == RuleMode.Recoil;
                line.Children.Add(new TextBlock { Text = recoil ? L.T("Recoil") : L.T("Macro"), FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 5, 0, 7) });
                if (!recoil || RecoilText.Parse(rule.Recoil).Count > 1) strip = new Timeline { Height = 30, Recoil = recoil, Margin = new Thickness(0, 6, 0, 2), IsHitTestVisible = false };
                if (strip != null) ((Timeline)strip).Show(recoil ? RecoilText.Parse(rule.Recoil) : MacroText.Parse(rule.Macro), -1);
            }
            else if (rule.Mode == RuleMode.Wheel) line.Children.Add(new TextBlock { Text = L.T("Radial menu"), FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 5, 0, 7) });
            else if (rule.Mode == RuleMode.Action) line.Children.Add(new TextBlock { Text = Labels.Action(rule, true), FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 5, 0, 7) });
            else if (rule.Mode == RuleMode.Block) line.Children.Add(new TextBlock { Text = L.T("Nothing"), FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 5, 0, 7) });
            else Ui.AddChips(line, MacroText.ParseButtons(rule.Target));

            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            texts.Children.Add(line);
            if (strip != null) texts.Children.Add(strip);
            texts.Children.Add(new TextBlock { Text = problem ?? Labels.Detail(rule), Style = Ui.Res<Style>("Help"), Foreground = Ui.Brush(problem != null ? "Amber" : "Muted"), Margin = new Thickness(0, 3, 0, 0) });
            var absent = Rule.Parts(rule.Source).Concat(Rule.Parts(rule.While)).Where(p => rearMap.Here(p) == null).Select(rearMap.NameAway).FirstOrDefault(n => n != null);
            if (absent != null && Seen != null) texts.Children.Add(new TextBlock { Text = L.T("This controller has no {0}.", absent), Style = Ui.Res<Style>("Help"), Margin = new Thickness(0, 3, 0, 0) });
            var limit = AddsOnly && problem == null ? Labels.SimpleLimit(rule) : null;
            if (limit != null) texts.Children.Add(new TextBlock { Text = limit, Style = Ui.Res<Style>("Help"), Foreground = Ui.Brush("Amber"), Margin = new Thickness(0, 3, 0, 0) });

            var tools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            tools.Children.Add(Ui.IconButton("\uE70F", L.T("Edit"), () => Edit(rule)));
            Button copy = null;
            copy = Ui.IconButton("\uE8C8", L.T("Copy"), () => CopyMenu(rule, copy));
            tools.Children.Add(copy);
            tools.Children.Add(Ui.IconButton("\uE74D", L.T("Delete"), () => Delete(rule)));
            var enabled = new CheckBox { Style = Ui.Res<Style>("Switch"), IsChecked = rule.Enabled, IsEnabled = problem == null, Margin = new Thickness(12, 0, 0, 0), ToolTip = L.T("Turn this rule on or off") };
            System.Windows.Automation.AutomationProperties.SetName(enabled, L.T("Rule active: {0}", Labels.Source(rule)));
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
            toastIcon.Foreground = Ui.Brush(isProblem ? "Amber" : "Accent");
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
