using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MoreBetter
{
    class Editor
    {
        enum Capture { None, Source, Buttons, Record, Key }

        static readonly int[] Pushes = { 15, 25, 40 }, Powers = { 70, 100, 140 };
        const int UsualGameDead = 15;

        public readonly FrameworkElement Root = (FrameworkElement)Ui.Load("Editor.xaml");
        public event Action<Rule> Saved;
        public event Action Closed;

        readonly Func<Pad> readPad, readSent;
        readonly Func<IEnumerable<string>> rearSignals;
        readonly Func<ICollection<string>> rearDown;
        readonly Func<Rule, bool> usedElsewhere;
        readonly Func<bool> simple;
        readonly Say toast;

        // Given by the window: names of the profiles, and the program chosen by the user or null.
        public Func<IEnumerable<string>> Profiles = () => new string[0];
        public Func<string> AskProgram = () => null;
        public bool RecordSticks { get { return recordSticks.IsChecked == true; } set { recordSticks.IsChecked = value; } }
        public event Action SticksChosen;

        readonly Button typeKey, actionChoice, argumentChoice, fineTuning;
        readonly WrapPanel pcRow;
        readonly RadioButton[] levels;
        readonly Slider strength, gameDeadBar;
        readonly CheckBox aimOnly, liveAdjust, recordSticks;
        readonly StickPad leftAt, rightAt;
        readonly List<Btn> typed = new List<Btn>();
        int power = 100, gameDead;
        bool fine;
        string action = "", argument = "", hold = "";

        readonly Button detectSource, detectButtons, record, save, preview, pickSource, addStep;
        readonly TextBlock sourceName, sourceHelp, buttonsTitle, buttonsHelp, macroHelp, summary, rateText, dutyText, downTitle, downText, sideText;
        readonly TextBox nameBox;
        readonly Border sourceBox;
        readonly RadioButton[] triggers, modes, gestures;
        readonly FrameworkElement rateRow, macroRow, nameRow, sourceList, triggerRow, pushRow;
        readonly StackPanel stepList;
        readonly WrapPanel rearChoices;
        readonly Slider rate, duty, down, side;
        readonly TurboWave wave;
        readonly Timeline line;
        readonly ButtonGrid sourceGrid, targetGrid;

        bool enabled = true, filling;
        string source, opened;
        List<Btn> target = new List<Btn>();
        List<Step> macro = new List<Step>(), pushes = new List<Step>();
        List<Slice> slices = new List<Slice>();
        int slice;
        readonly WheelView wheel;
        readonly TextBox sliceName;
        readonly RadioButton wheelLeft, wheelRight;
        WheelHand hand = new WheelHand();
        List<Step> steps { get { return Recoiling ? pushes : macro; } set { if (Recoiling) pushes = value; else macro = value; } }
        int selected = -1;

        Capture capture;
        DateTime captureStart, captureEnd;
        Pad previous;
        readonly HashSet<Btn> seen = new HashSet<Btn>();
        // While the buttons of a macro step are detected: how far each stick went.
        StickAt leftSeen, rightSeen;
        bool leftReady, rightReady;
        readonly List<string> heard = new List<string>();
        Recorder recorder;
        RecoilRecorder pulling;
        const int ShortestPull = 250;

        Engine previewEngine;
        double previewStart, previewLength;

        // Stays true a little longer, so the key sent by a rear button does not land in the page.
        public bool Capturing { get { return capture != Capture.None || (DateTime.UtcNow - captureEnd).TotalMilliseconds < 400; } }
        // Recoil is recorded while playing: the game goes on.
        public bool Muting { get { return pulling == null && Capturing; } }
        public string SummaryText { get { return summary.Text; } }
        public string HelpText { get { return sourceHelp.Text + " | " + buttonsHelp.Text + " | " + macroHelp.Text; } }

        T Get<T>(string name) where T : class
        {
            var x = Root.FindName(name) as T;
            if (x == null) throw new InvalidOperationException("Missing from Editor.xaml: " + name);
            return x;
        }

        // readSent: the sticks as the game gets them, with the settings of the profile.
        public Editor(Func<Pad> readPad, Func<Pad> readSent, Func<IEnumerable<string>> rearSignals, Func<ICollection<string>> rearDown, Func<Rule, bool> usedElsewhere, Func<bool> simple, Say toast)
        {
            this.readPad = readPad;
            this.readSent = readSent;
            this.rearSignals = rearSignals;
            this.rearDown = rearDown;
            this.usedElsewhere = usedElsewhere;
            this.simple = simple;
            this.toast = toast;
            detectSource = Get<Button>("DetectSource"); detectButtons = Get<Button>("DetectButtons"); record = Get<Button>("Record");
            save = Get<Button>("Save"); preview = Get<Button>("Preview"); pickSource = Get<Button>("PickSource");
            sourceName = Get<TextBlock>("SourceName"); sourceHelp = Get<TextBlock>("SourceHelp");
            buttonsTitle = Get<TextBlock>("ButtonsTitle"); buttonsHelp = Get<TextBlock>("ButtonsHelp");
            macroHelp = Get<TextBlock>("MacroHelp"); summary = Get<TextBlock>("Summary"); rateText = Get<TextBlock>("RateText");
            nameBox = Get<TextBox>("NameBox"); sourceBox = Get<Border>("SourceBox");
            triggers = new[] { Get<RadioButton>("TriggerHold"), Get<RadioButton>("TriggerToggle"), Get<RadioButton>("TriggerOnce") };
            modes = new[] { Get<RadioButton>("ModeTurbo"), Get<RadioButton>("ModeMacro"), Get<RadioButton>("ModeRemap"), Get<RadioButton>("ModeBlock"), Get<RadioButton>("ModeRecoil"), Get<RadioButton>("ModeAction"), Get<RadioButton>("ModeWheel") };
            gestures = new[] { Get<RadioButton>("GesturePress"), Get<RadioButton>("GestureLong"), Get<RadioButton>("GestureDouble") };
            triggerRow = Get<FrameworkElement>("TriggerRow"); duty = Get<Slider>("Duty"); dutyText = Get<TextBlock>("DutyText");
            pushRow = Get<FrameworkElement>("PushRow"); down = Get<Slider>("Down"); side = Get<Slider>("Side");
            downTitle = Get<TextBlock>("DownTitle"); downText = Get<TextBlock>("DownText"); sideText = Get<TextBlock>("SideText"); addStep = Get<Button>("AddPress");
            rateRow = Get<FrameworkElement>("RateRow"); macroRow = Get<FrameworkElement>("MacroRow");
            nameRow = Get<FrameworkElement>("NameRow"); sourceList = Get<FrameworkElement>("SourceList");
            stepList = Get<StackPanel>("StepList"); rearChoices = Get<WrapPanel>("RearChoices");
            rate = Get<Slider>("Rate"); wave = Get<TurboWave>("Wave"); line = Get<Timeline>("Line");
            sourceGrid = Get<ButtonGrid>("SourceGrid"); targetGrid = Get<ButtonGrid>("TargetGrid");

            Root.Focusable = true;
            Root.FocusVisualStyle = null;
            typeKey = Get<Button>("TypeKey"); actionChoice = Get<Button>("ActionChoice"); argumentChoice = Get<Button>("ArgumentChoice"); fineTuning = Get<Button>("FineTuning");
            pcRow = Get<WrapPanel>("PcRow"); strength = Get<Slider>("Strength"); gameDeadBar = Get<Slider>("GameDead");
            aimOnly = Get<CheckBox>("AimOnly"); liveAdjust = Get<CheckBox>("LiveAdjust");
            levels = new[] { Get<RadioButton>("PushLight"), Get<RadioButton>("PushMedium"), Get<RadioButton>("PushStrong") };

            recordSticks = Get<CheckBox>("RecordSticks"); leftAt = Get<StickPad>("LeftAt"); rightAt = Get<StickPad>("RightAt");
            recordSticks.Click += (s, e) => { Stop(); if (SticksChosen != null) SticksChosen(); Refresh(); };
            leftAt.Moved += at => MoveStick(s => s.Left = at);
            rightAt.Moved += at => MoveStick(s => s.Right = at);

            wheel = Get<WheelView>("Wheel"); sliceName = Get<TextBox>("SliceName"); wheelLeft = Get<RadioButton>("WheelLeft"); wheelRight = Get<RadioButton>("WheelRight");
            wheel.Picked += i => { Stop(); PickSlice(i); };
            sliceName.TextChanged += (s, e) => { if (filling) return; slices[slice].Name = sliceName.Text.Trim(); Refresh(); };
            Get<Button>("SliceAdd").Click += (s, e) => { Stop(); slices.Insert(slice + 1, new Slice()); PickSlice(slice + 1); };
            Get<Button>("SliceBack").Click += (s, e) => MoveSlice(-1);
            Get<Button>("SliceOn").Click += (s, e) => MoveSlice(1);
            Get<Button>("SliceDelete").Click += (s, e) => { Stop(); slices.RemoveAt(slice); PickSlice(Math.Min(slice, slices.Count - 1)); };
            wheelLeft.Click += (s, e) => Refresh();
            wheelRight.Click += (s, e) => Refresh();

            Get<Button>("Back").Click += (s, e) => Leave();
            Get<Button>("Cancel").Click += (s, e) => Leave();
            save.Click += (s, e) => Save();
            detectSource.Click += (s, e) => Toggle(Capture.Source);
            detectButtons.Click += (s, e) => Toggle(Capture.Buttons);
            record.Click += (s, e) => Toggle(Capture.Record);
            pickSource.Click += (s, e) => { Stop(); ShowSourceList(sourceList.Visibility != Visibility.Visible); };
            preview.Click += (s, e) => { if (previewEngine != null) StopPreview(); else StartPreview(); };
            sourceGrid.Changed += ComposeSource;
            targetGrid.Changed += () => { Stop(); SetButtons(targetGrid.Selected.Concat(Current.Where(Pc.Is))); };
            typeKey.Click += (s, e) => Toggle(Capture.Key);
            Get<Button>("MouseKeys").Click += (s, e) => KeyMenu((Button)s, Enumerable.Range(1, 11).Select(n => Pc.LeftClick + n - 1));
            Get<Button>("OtherKeys").Click += (s, e) => KeyMenu((Button)s, new[] { 0xB3, 0xB0, 0xB1, 0xAF, 0xAE, 0xAD, 0x5B, 0x2C, 0x1B }.Select(Pc.Key));
            Get<Button>("HoldChoice").Click += (s, e) => HoldMenu();
            actionChoice.Click += (s, e) => ActionMenu();
            argumentChoice.Click += (s, e) => { if (action == Act.Run) ChooseProgram(); else ProfileMenu(); };
            fineTuning.Click += (s, e) => { Stop(); fine = !fine; Refresh(); if (fine) Root.Dispatcher.BeginInvoke(new Action(() => stepList.BringIntoView()), System.Windows.Threading.DispatcherPriority.Loaded); };
            for (int i = 0; i < levels.Length; i++) { int n = i; levels[i].Click += (s, e) => SetStrength(Single ? Pushes[n] : Powers[n]); }
            strength.ValueChanged += (s, e) => { if (!filling) SetStrength((int)Math.Round(strength.Value)); };
            gameDeadBar.ValueChanged += (s, e) => { if (filling) return; gameDead = (int)Math.Round(gameDeadBar.Value); Refresh(); };
            liveAdjust.Click += (s, e) => Refresh();
            aimOnly.Click += (s, e) => AimOnly(aimOnly.IsChecked == true);
            nameBox.TextChanged += (s, e) => { if (!filling) Refresh(); };
            foreach (var t in triggers.Concat(gestures)) t.Checked += (s, e) => { if (!filling) Refresh(); };
            foreach (var m in modes) m.Checked += (s, e) =>
            {
                if (filling) return;
                Drop();
                if (Mode == RuleMode.Macro && steps.Count == 0 && target.Count > 0) steps.Add(new Step { Buttons = target.ToList(), Ms = 50 }.Tidy());
                if (Recoiling && steps.Count == 0) { steps.Add(new Step { Down = Pushes[1], Ms = 300 }); gameDead = UsualGameDead; power = 100; }
                if (Wheeling) StartWheel();
                selected = steps.Count > 0 ? 0 : -1;
                if (Recoiling && source == null) SetSource("PAD:RT");
                if (Mode != RuleMode.Macro && triggers[(int)TriggerMode.Once].IsChecked == true) triggers[(int)TriggerMode.Hold].IsChecked = true;
                Rebuild();
            };
            rate.ValueChanged += (s, e) => { if (!filling) Refresh(); };
            duty.ValueChanged += (s, e) => { if (!filling) Refresh(); };
            down.ValueChanged += (s, e) => Push(x => x.Down = (int)Math.Round(down.Value));
            side.ValueChanged += (s, e) => Push(x => x.Side = (int)Math.Round(side.Value));
            line.Picked += i => { Stop(); Select(i); };
            addStep.Click += (s, e) =>
            {
                Stop();
                if (Recoiling) { var like = selected >= 0 ? steps[selected] : new Step { Down = 20 }; Insert(new Step { Down = like.Down, Side = like.Side, Ms = 300 }); }
                else if (Insert(new Step { Ms = 50 })) Begin(Capture.Buttons);
            };
            Get<Button>("AddPause").Click += (s, e) => { Stop(); Insert(new Step { Ms = 50 }); };
            Get<Button>("CopyMacro").Click += (s, e) => Copy();
            Get<Button>("PasteMacro").Click += (s, e) => Paste();
            Get<Button>("ClearMacro").Click += (s, e) =>
            {
                Stop();
                if (steps.Count == 0) return;
                var old = steps;
                Replace(new List<Step>());
                Undo(Recoiling ? L.T("Steps cleared") : L.T("Macro cleared"), old);
            };
        }

        bool Single { get { return pushes.Count <= 1; } }

        bool Wheeling { get { return Mode == RuleMode.Wheel; } }

        // Four empty choices, with the button that was already there.
        void StartWheel()
        {
            hand = new WheelHand();
            if (slices.Count == 0) { slices = Enumerable.Range(0, 4).Select(i => new Slice()).ToList(); slices[0].Buttons = target.ToList(); }
            slice = Math.Max(0, Math.Min(slice, slices.Count - 1));
            ShowSlice();
        }

        void PickSlice(int i)
        {
            slice = i;
            ShowSlice();
            Refresh();
        }

        void ShowSlice()
        {
            bool before = filling;
            filling = true;
            sliceName.Text = slices[slice].Name;
            filling = before;
        }

        // Around the wheel, the last one comes before the first.
        void MoveSlice(int by)
        {
            Stop();
            var s = slices[slice];
            int to = (slice + by + slices.Count) % slices.Count;
            slices.RemoveAt(slice);
            slices.Insert(to, s);
            PickSlice(to);
        }

        void ShowWheel()
        {
            wheel.Show(slices, hand.At, slice);
            Get<TextBlock>("SliceTitle").Text = L.T("Choice {0} of {1}", slice + 1, slices.Count);
            Get<Button>("SliceAdd").IsEnabled = slices.Count < WheelText.MaxSlices;
            var delete = Get<Button>("SliceDelete");
            delete.IsEnabled = slices.Count > WheelText.MinSlices;
            delete.ToolTip = delete.IsEnabled ? null : L.T("The wheel needs at least two choices.");
        }

        void SetStrength(int v)
        {
            if (!Recoiling) return;
            Stop();
            if (pushes.Count == 0) pushes.Add(new Step { Ms = 300 });
            if (Single) pushes[0].Down = v; else power = v;
            if (selected < 0) selected = 0;
            Rebuild();
        }

        void AimOnly(bool on)
        {
            Stop();
            var parts = Rule.Parts(source).ToList();
            const string aim = "PAD:LT";
            if (on && parts.Count >= Rule.MaxParts) { toast(L.T("A combination can have {0} buttons at most.", Rule.MaxParts), isProblem: true); Refresh(); return; }
            parts.Remove(aim);
            if (on) parts.Insert(0, aim);
            SetSource(string.Join("+", parts));
        }

        void KeyMenu(Button near, IEnumerable<Btn> keys)
        {
            Stop();
            var menu = MainWindow.Menu(near);
            foreach (var key in keys)
            {
                var k = key;
                bool on = Current.Contains(k);
                MainWindow.Add(menu, on ? "\uE73E" : "", Pc.Name(k), () => SetButtons(on ? Current.Where(b => b != k) : Current.Concat(new[] { k })));
            }
            menu.IsOpen = true;
        }

        static readonly Btn[] Holds = { Btn.LB, Btn.RB, Btn.LT, Btn.RT, Btn.L3, Btn.R3, Btn.A, Btn.B, Btn.X, Btn.Y, Btn.Up, Btn.Down, Btn.Left, Btn.Right, Btn.View, Btn.Menu, Btn.Guide };

        void HoldMenu()
        {
            Stop();
            var button = Get<Button>("HoldChoice");
            var menu = MainWindow.Menu(button);
            var parts = Rule.Parts(source);
            MainWindow.Add(menu, hold.Length == 0 ? "\uE73E" : "", L.T("No button"), () => ChooseHold(""));
            foreach (var signal in rearSignals().Concat(Holds.Select(b => "PAD:" + b)).Where(s => !parts.Contains(s))) { var x = signal; MainWindow.Add(menu, hold == x ? "\uE73E" : "", Labels.Source(x), () => ChooseHold(x)); }
            menu.IsOpen = true;
        }

        internal void ChooseHold(string signal) { hold = signal; Refresh(); }

        void ActionMenu()
        {
            Stop();
            var menu = MainWindow.Menu(actionChoice);
            foreach (var act in Act.All) { var a = act; MainWindow.Add(menu, action == a ? "\uE73E" : "", Labels.Special(a), () => ChooseAction(a)); }
            menu.IsOpen = true;
        }

        internal void ChooseAction(string act)
        {
            if (action != act && !(Act.NeedsProfile(action) && Act.NeedsProfile(act))) argument = "";
            action = act;
            Refresh();
        }

        void ProfileMenu()
        {
            Stop();
            var menu = MainWindow.Menu(argumentChoice);
            foreach (var name in Profiles()) { var n = name; MainWindow.Add(menu, argument == n ? "\uE73E" : "", n, () => ChooseArgument(n)); }
            menu.IsOpen = true;
        }

        internal void ChooseArgument(string value) { argument = value; Refresh(); }
        void ChooseProgram() { Stop(); var file = AskProgram(); if (!string.IsNullOrEmpty(file)) ChooseArgument(file); }

        void ShowAction()
        {
            actionChoice.Content = Ui.WithArrow(Labels.Special(action));
            bool run = action == Act.Run;
            argumentChoice.Visibility = run || Act.NeedsProfile(action) ? Visibility.Visible : Visibility.Collapsed;
            argumentChoice.Content = Ui.WithArrow(argument.Length > 0 ? Labels.Argument(Build()) : run ? L.T("Choose the program") : L.T("Choose the profile"));
            argumentChoice.ToolTip = run && argument.Length > 0 ? argument : null;
            Get<TextBlock>("ActionHelp").Text = action == Act.Hold ? L.T("The other profile stays on until you let go. Good for aiming slower, for example.")
                : action == Act.Battery ? L.T("Shows a message with the level, for controllers that give it.")
                : action == Act.Overlay ? L.T("The drawing shows what you press. Its place and its colours are in the App tab.")
                : action == Act.Gyro ? L.T("Turns the use of the gyroscope chosen in Motion on or off.")
                : action == Act.Centre ? L.T("The way you hold the controller becomes straight ahead for the steering wheel, and its mistakes at rest are measured again: keep it still for a second.")
                : action == Act.Picture || action == Act.Film ? L.T("Done by Windows, in the Videos folder, Captures. The Xbox Game Bar must be on.")
                : action == Act.Off ? L.T("PS4 and PS5 controllers connected over Bluetooth only.")
                : action.Length == 0 ? L.T("Changes the profile, starts a program, shows the battery and more.") : "";
            Get<TextBlock>("ActionHelp").Visibility = Get<TextBlock>("ActionHelp").Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        void ShowStrength(IList<string> parts)
        {
            filling = true;
            bool one = Single;
            int v = one ? (pushes.Count == 0 ? 0 : pushes[0].Down) : power;
            strength.Minimum = one ? 0 : Rule.MinPower;
            strength.Maximum = one ? 100 : Rule.MaxPower;
            strength.Value = v;
            for (int i = 0; i < levels.Length; i++) levels[i].IsChecked = v == (one ? Pushes : Powers)[i];
            gameDeadBar.Value = gameDead;
            aimOnly.IsChecked = parts.Count > 1 && parts.Contains("PAD:LT");
            aimOnly.IsEnabled = parts.Count > 0 && !(parts.Count == 1 && parts[0] == "PAD:LT");
            filling = false;
            Get<TextBlock>("StrengthText").Text = one && v < 0 ? Labels.Push(pushes[0]) : L.T("{0}%", v);
            Get<TextBlock>("StrengthHelp").Text = one ? L.T("Shoot at a wall: if the weapon still climbs, increase it. If it goes down, decrease it.") : L.T("Changes your {0} together.", Labels.Steps(pushes.Count));
            Get<TextBlock>("AimHelp").Text = L.T("Hold {0} at the same time, otherwise nothing happens.", Labels.Short(Btn.LT));
            Get<TextBlock>("GameDeadText").Text = gameDead == 0 ? L.T("none") : L.T("{0}%", gameDead);
            fineTuning.Content = fine ? L.T("Hide fine tuning") : L.T("Fine tuning");
            fineTuning.Tag = fine ? "\uE70E" : "\uE70D";
        }

        // Keys and mouse buttons chosen so far, each removed by a click.
        void ShowKeys(List<Btn> current)
        {
            foreach (var old in pcRow.Children.OfType<Border>().ToList()) pcRow.Children.Remove(old);
            int at = 0;
            foreach (var key in current.Where(Pc.Is))
            {
                var k = key;
                var chip = Ui.Chip(Pc.Name(k), Ui.Neutral);
                chip.Cursor = Cursors.Hand;
                chip.ToolTip = L.T("Click to remove");
                chip.MouseLeftButtonUp += (s, e) => { Stop(); SetButtons(Current.Where(b => b != k)); };
                pcRow.Children.Insert(at++, chip);
            }
            typeKey.Content = capture == Capture.Key ? L.T("Press a key…") : L.T("Keyboard key");
            typeKey.Foreground = Ui.Brush(capture == Capture.Key ? "Amber" : "Text");
        }

        public bool Typing { get { return capture == Capture.Key; } }

        // Several keys held together are taken together, when the first one comes up.
        public void OnKey(int vk, bool down)
        {
            if (!Typing || vk <= 0) return;
            var key = Pc.Key(vk);
            if (down) { if (!typed.Contains(key)) typed.Add(key); return; }
            if (!typed.Contains(key)) return;
            var all = Current.Concat(typed).ToList();
            Stop();
            SetButtons(all);
        }

        bool Recoiling { get { return Mode == RuleMode.Recoil; } }
        RuleMode Mode { get { return (RuleMode)Array.FindIndex(modes, m => m.IsChecked == true); } }
        Gesture Gesture { get { return (Gesture)Array.FindIndex(gestures, g => g.IsChecked == true); } }
        TriggerMode Trigger { get { return (TriggerMode)Array.FindIndex(triggers, t => t.IsChecked == true); } }

        public void Open(Rule rule, string title)
        {
            Stop();
            StopPreview();
            filling = true;
            Get<TextBlock>("Title").Text = title;
            enabled = rule.Enabled;
            source = string.IsNullOrEmpty(rule.Source) ? null : rule.Source;
            try { target = string.IsNullOrEmpty(rule.Target) ? new List<Btn>() : MacroText.ParseButtons(rule.Target); } catch (FormatException) { target = new List<Btn>(); }
            try { macro = MacroText.Parse(rule.Macro).Select(s => s.Tidy()).ToList(); } catch (FormatException) { macro = new List<Step>(); }
            try { pushes = RecoilText.Parse(rule.Recoil); } catch (FormatException) { pushes = new List<Step>(); }
            try { slices = WheelText.Parse(rule.Wheel); } catch (FormatException) { slices = new List<Slice>(); }
            slice = 0;
            (rule.WheelLeft ? wheelLeft : wheelRight).IsChecked = true;
            power = rule.Power; gameDead = rule.GameDead; action = rule.Action; argument = rule.Argument; hold = rule.While;
            liveAdjust.IsChecked = rule.Live;
            fine = pushes.Count > 1;
            modes[(int)rule.Mode].IsChecked = true;
            if (Wheeling) StartWheel();
            selected = steps.Count > 0 ? 0 : -1;
            triggers[(int)rule.Trigger].IsChecked = true;
            gestures[(int)rule.Gesture].IsChecked = true;
            duty.Value = Math.Max(Rule.MinDuty, Math.Min(Rule.MaxDuty, rule.Duty));
            rate.Value = double.IsNaN(rule.RateHz) ? 12 : Math.Max(Rule.MinRate, Math.Min(Rule.MaxRate, Math.Round(rule.RateHz)));
            nameBox.Text = Labels.NameOf(source) ?? "";
            ShowSourceList(false);
            filling = false;
            Rebuild();
            Get<ScrollViewer>("Scroll").ScrollToTop();
            opened = Content();
            if (source == null) Begin(Capture.Source);
        }

        string Content() { var r = Build(); return r.Source + r.Mode + r.Trigger + r.Gesture + r.Target + r.RateHz + "/" + r.Duty + r.Macro + r.Recoil + "/" + r.Power + "/" + r.GameDead + r.Live + r.Action + r.Argument + r.While + r.Wheel + r.WheelLeft + nameBox.Text.Trim(); }

        Rule Build()
        {
            return new Rule
            {
                Enabled = enabled, Source = source ?? "", Mode = Mode, RateHz = rate.Value, Duty = (int)duty.Value,
                Trigger = Mode == RuleMode.Block || Mode == RuleMode.Action || Wheeling ? TriggerMode.Hold : Trigger, Gesture = Mode == RuleMode.Block ? Gesture.Press : Gesture,
                Target = MacroText.Join(target), Macro = MacroText.Format(macro), Recoil = RecoilText.Format(pushes),
                Power = Single ? 100 : power, GameDead = gameDead, Live = liveAdjust.IsChecked == true, Action = action, Argument = argument, While = hold,
                Wheel = WheelText.Format(slices), WheelLeft = wheelLeft.IsChecked == true
            };
        }

        public void Leave()
        {
            Stop();
            StopPreview();
            var name = nameBox.Text;
            var draft = Build();
            var title = Get<TextBlock>("Title").Text;
            bool lost = Content() != opened;
            Closed();
            if (!lost) return;
            toast(L.T("Unsaved changes"), L.T("Resume"), () =>
            {
                if (Resumed != null) Resumed(draft, title);
                nameBox.Text = name;
                opened = "";
            });
        }
        public event Action<Rule, string> Resumed;

        public void Save()
        {
            Stop();
            StopPreview();
            if (!save.IsEnabled) return;
            var name = nameBox.Text.Trim();
            if (IsRear) { var button = Labels.Kept(source); if (name.Length > 0) Labels.Names[button] = name; else Labels.Names.Remove(button); }
            Saved(Build());
        }

        void Rebuild()
        {
            stepList.Children.Clear();
            Grow(60);
            Refresh();
        }

        // The rows of a long recording come little by little, so that the window keeps answering.
        bool growing;
        void Grow(int rows)
        {
            if (Mode != RuleMode.Macro && !Recoiling) return;
            for (int left = rows; left > 0 && stepList.Children.Count < steps.Count; left--) stepList.Children.Add(StepRow(stepList.Children.Count));
            if (growing || stepList.Children.Count >= steps.Count) return;
            growing = true;
            Root.Dispatcher.BeginInvoke(new Action(() => { growing = false; Grow(6); }), System.Windows.Threading.DispatcherPriority.Background);
        }

        // After a step was added, moved or deleted.
        void Renumber()
        {
            for (int n = 0; n < stepList.Children.Count; n++) ((Row)stepList.Children[n]).Number(n, steps.Count);
            Select(selected);
        }

        void Refresh()
        {
            bool recoil = Recoiling, listed = Mode == RuleMode.Macro || recoil, special = Mode == RuleMode.Action, block = Mode == RuleMode.Block, rear = IsRear, round = Wheeling;
            var parts = Rule.Parts(source);
            bool stick = parts.Length == 1 && Labels.IsPad(source) && Pad.IsDirection(MacroText.ParseButtons(source.Substring(4))[0]);
            var name = nameBox.Text.Trim();
            sourceName.Text = capture == Capture.Source ? L.T("Listening to the controller…") : source == null ? L.T("No button chosen") : SourceLabel(name);
            nameRow.Visibility = rear ? Visibility.Visible : Visibility.Collapsed;
            bool shared = source != null && usedElsewhere(Build());
            if (Rule.Parts(source).Contains(hold)) hold = "";
            Get<FrameworkElement>("HoldRow").Visibility = block && hold.Length == 0 || recoil ? Visibility.Collapsed : Visibility.Visible;
            Get<Button>("HoldChoice").Content = Ui.WithArrow(hold.Length == 0 ? L.T("No button") : Labels.Source(hold));
            Get<TextBlock>("HoldHelp").Text = hold.Length == 0 ? L.T("To give this button a second action.") : L.T("The game keeps receiving {0}. On its own, the button does what it did before.", Labels.Source(hold));
            var limit = source != null && simple() ? Labels.SimpleLimit(Build()) : null;
            if (capture != Capture.Source)
                sourceHelp.Text = source == null ? L.T("Click Detect, then press the button.")
                    : shared ? L.T("Another rule already uses this button: both will trigger together.")
                    : limit != null ? limit
                    : recoil ? L.T("The game still receives this button.")
                    : parts.Length > 1 ? L.T("Combination to hold together. The game doesn't receive these buttons meanwhile.")
                    : rear ? (SourceLabel(name) != Labels.Signal(source) ? L.T("Rear button ({0})", Labels.Signal(source)) : L.T("Rear button"))
                    : stick ? L.T("The stick keeps working normally.")
                    : block ? L.T("Controller button.")
                    : Gesture != Gesture.Press ? L.T("A short press still sends {0}, unless another rule uses it.", Labels.Signal(source))
                    : L.T("Controller button. The game will no longer receive it directly.");
            sourceHelp.Foreground = Ui.Brush(shared || limit != null || capture == Capture.Source ? "Amber" : "Muted");
            sourceBox.BorderBrush = Ui.Brush(capture == Capture.Source ? "Amber" : "Line");
            sourceGrid.Selected = parts.Where(Labels.IsPad).SelectMany(p => MacroText.ParseButtons(p.Substring(4))).ToList();
            foreach (System.Windows.Controls.Primitives.ToggleButton b in rearChoices.Children) b.IsChecked = parts.Contains((string)b.Tag);
            Action<Button, bool> detect = (b, on) => { b.Content = on ? L.T("Cancel") : L.T("Detect"); b.Tag = on ? "\uE711" : "\uE7FC"; };
            detect(detectSource, capture == Capture.Source);
            detect(detectButtons, capture == Capture.Buttons);

            triggerRow.Visibility = block ? Visibility.Collapsed : Visibility.Visible;
            preview.Visibility = block || special || round ? Visibility.Collapsed : Visibility.Visible;
            Get<FrameworkElement>("GestureBox").Visibility = recoil && Gesture == Gesture.Press ? Visibility.Collapsed : Visibility.Visible;
            Get<FrameworkElement>("TriggerBox").Visibility = special || round ? Visibility.Collapsed : Visibility.Visible;
            Get<FrameworkElement>("ActionRow").Visibility = special ? Visibility.Visible : Visibility.Collapsed;
            Get<FrameworkElement>("RecoilRow").Visibility = recoil ? Visibility.Visible : Visibility.Collapsed;
            Get<FrameworkElement>("FineRow").Visibility = recoil && fine ? Visibility.Visible : Visibility.Collapsed;
            Get<FrameworkElement>("WheelRow").Visibility = round ? Visibility.Visible : Visibility.Collapsed;
            if (special) ShowAction();
            if (round) ShowWheel();
            if (recoil) ShowStrength(parts);
            triggers[(int)TriggerMode.Once].Visibility = Mode == RuleMode.Macro ? Visibility.Visible : Visibility.Collapsed;
            rateRow.Visibility = Mode == RuleMode.Turbo ? Visibility.Visible : Visibility.Collapsed;
            rateText.Text = L.T("{0} presses per second", rate.Value);
            wave.Rate = rate.Value;
            wave.Duty = duty.Value;
            dutyText.Text = Math.Round(10 * duty.Value / rate.Value) + " ms";

            macroRow.Visibility = stepList.Visibility = listed && (!recoil || fine) ? Visibility.Visible : Visibility.Collapsed;
            Get<FrameworkElement>("AddPause").Visibility = recordSticks.Visibility = recoil ? Visibility.Collapsed : Visibility.Visible;
            addStep.Content = recoil ? L.T("Step") : L.T("Press");
            line.Recoil = recoil;
            record.Content = capture == Capture.Record ? L.T("Finish") : steps.Count > 0 ? L.T("Record again") : L.T("Record with the controller");
            record.Tag = capture == Capture.Record ? "\uE71A" : "\uE7C8";
            record.Foreground = Ui.Brush(capture == Capture.Record ? "Red" : "Text");
            line.Show(steps, selected);
            line.Visibility = steps.Count > 0 || capture == Capture.Record ? Visibility.Visible : Visibility.Collapsed;
            if (capture != Capture.Record)
                macroHelp.Text = recoil ? (steps.Count > 1 ? L.T("{0}. The last one stays until you let go. Click a step to edit it.", Labels.Steps(steps.Count))
                        : L.T("The same push for as long as you hold the button. Add steps to change it over time, or record your own movement."))
                    : steps.Count == 0 ? L.T("Play your sequence on the controller, or add the steps one by one.")
                    : L.T("{0}, {1} in total. Click a step to edit it.", Labels.Steps(steps.Count), Labels.Duration(steps.Sum(s => s.Ms)));

            bool chosen = listed && selected >= 0 && capture != Capture.Record, step = chosen && !recoil;
            pushRow.Visibility = chosen && recoil && fine ? Visibility.Visible : Visibility.Collapsed;
            Get<FrameworkElement>("DownRow").Visibility = Single ? Visibility.Collapsed : Visibility.Visible;
            if (chosen && recoil) ShowPush(steps[selected]);
            ((UIElement)targetGrid.Parent).Visibility = !listed && !block && !special || step ? Visibility.Visible : Visibility.Collapsed;
            var current = listed && !step ? new List<Btn>() : Current;
            Get<FrameworkElement>("StickRow").Visibility = step ? Visibility.Visible : Visibility.Collapsed;
            if (step && capture != Capture.Buttons) ShowSticks(steps[selected].Left, steps[selected].Right);
            targetGrid.NoSticks = Mode == RuleMode.Macro;
            targetGrid.Selected = current;
            ShowKeys(current);
            buttonsTitle.Text = round ? L.T("“{0}” sends", slices[slice].Name.Length > 0 ? slices[slice].Name : L.T("Choice {0}", slice + 1)) : !listed ? L.T("Buttons to send") : !step || steps[selected].IsPause ? L.T("Step {0}: pause", selected + 1) : L.T("Step {0}: {1}", selected + 1, Labels.Sent(steps[selected]));
            buttonsHelp.Text = capture == Capture.Buttons ? (listed ? L.T("Press buttons or push a stick, then let go…") : L.T("Press the button or buttons, then release…"))
                : listed ? L.T("Nothing chosen means a pause") : L.T("Just one, or several at the same time");
            buttonsHelp.Foreground = Ui.Brush(capture == Capture.Buttons ? "Amber" : "Muted");

            var rule = Build();
            var missing = source == null ? L.T("Choose the trigger button first.")
                : !listed && !block && !special && !round && target.Count == 0 ? L.T("Choose at least one button to send.")
                : Mode == RuleMode.Macro && steps.Count == 0 ? L.T("Record a macro or add a step.")
                : Mode == RuleMode.Macro && steps.All(s => s.IsPause) ? L.T("The macro only contains pauses.")
                : rule.Validate();
            save.IsEnabled = missing == null && capture == Capture.None;
            preview.IsEnabled = missing == null || (source == null && (recoil ? pushes.Any(s => s.Down != 0 || s.Side != 0) : listed ? steps.Any(s => !s.IsPause) : target.Count > 0));
            preview.Content = previewEngine != null ? L.T("Stop") : L.T("Preview");
            preview.Tag = previewEngine != null ? "\uE71A" : "\uE768";
            summary.Text = missing ?? Labels.Summary(rule, Labels.With(SourceLabel(name), hold));
            summary.Foreground = Ui.Brush(missing == null ? "Text" : "Muted");
        }

        void ShowSticks(StickAt left, StickAt right)
        {
            leftAt.At = left;
            rightAt.At = right;
            Get<TextBlock>("LeftAtText").Text = left.AtRest ? L.T("free") : Labels.Way(left);
            Get<TextBlock>("RightAtText").Text = right.AtRest ? L.T("free") : Labels.Way(right);
        }

        void MoveStick(Action<Step> move)
        {
            Stop();
            if (Mode != RuleMode.Macro || selected < 0) return;
            move(steps[selected]);
            Redraw();
        }

        // Only the chosen step changed.
        void Redraw()
        {
            if (selected < stepList.Children.Count)
            {
                stepList.Children.RemoveAt(selected);
                stepList.Children.Insert(selected, StepRow(selected));
            }
            Refresh();
        }

        void ShowPush(Step s)
        {
            filling = true;
            down.Value = s.Down;
            side.Value = s.Side;
            filling = false;
            downTitle.Text = steps.Count > 1 ? L.T("Step {0}: up or down", selected + 1) : L.T("Up or down");
            downText.Text = s.Down == 0 ? L.T("no push") : Labels.Push(new Step { Down = s.Down });
            sideText.Text = s.Side == 0 ? L.T("no push") : Labels.Push(new Step { Side = s.Side });
        }

        void Push(Action<Step> change)
        {
            if (filling || !Recoiling || selected < 0) return;
            change(steps[selected]);
            Rebuild();
        }

        void ShowSourceList(bool show)
        {
            sourceList.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            pickSource.Content = show ? L.T("Hide the list") : L.T("Choose from the list");
            rearChoices.Children.Clear();
            foreach (var r in rearSignals())
            {
                var id = r;
                var b = new System.Windows.Controls.Primitives.ToggleButton { Style = Ui.Res<Style>("PadKey"), Content = Labels.Source(r), Tag = id, IsChecked = Rule.Parts(source).Contains(id) };
                b.Click += (s, e) => ComposeSource();
                rearChoices.Children.Add(b);
            }
        }

        class Row : Border
        {
            public TextBlock Place;
            public TextBox Length;
            public Button Up, Down;

            public void Number(int i, int count)
            {
                Place.Text = (i + 1).ToString();
                Up.IsEnabled = i > 0;
                Down.IsEnabled = i < count - 1;
                AutomationProperties.SetName(Length, L.T("Length of step {0}", i + 1));
            }
        }

        void Delete(int i)
        {
            Stop();
            steps.RemoveAt(i);
            selected = Math.Min(selected > i ? selected - 1 : selected, steps.Count - 1);
            if (Recoiling || steps.Count == 0) { Rebuild(); return; }
            stepList.Children.RemoveAt(i);
            Renumber();
        }

        Row StepRow(int at)
        {
            var step = steps[at];
            Func<int> i = () => steps.IndexOf(step);
            var row = new DockPanel { LastChildFill = true };
            var tools = new StackPanel { Orientation = Orientation.Horizontal };
            var up = Ui.IconButton("\uE70E", L.T("Move up"), () => Move(i(), -1));
            var down = Ui.IconButton("\uE70D", L.T("Move down"), () => Move(i(), 1));
            tools.Children.Add(up);
            tools.Children.Add(down);
            tools.Children.Add(Ui.IconButton("\uE8C8", L.T("Duplicate"), () => { Stop(); selected = i(); Insert(step.Copy()); }));
            tools.Children.Add(Ui.IconButton("\uE74D", L.T("Delete"), () => Delete(i())));
            DockPanel.SetDock(tools, Dock.Right);

            var ms = new TextBox { Style = Ui.Res<Style>("Input"), Width = 64, Text = step.Ms.ToString(), TextAlignment = TextAlignment.Right, MaxLength = 5, ToolTip = L.T("Length in milliseconds. Up and down arrows: 10 ms more or less.") };
            Action commit = () =>
            {
                int v;
                if (int.TryParse(ms.Text, out v) && v != step.Ms) SetDuration(step, v);
                ms.Text = step.Ms.ToString();
            };
            ms.PreviewTextInput += (s, e) => e.Handled = !e.Text.All(char.IsDigit);
            ms.GotKeyboardFocus += (s, e) => { if (selected != i()) Select(i()); ms.SelectAll(); };
            ms.LostKeyboardFocus += (s, e) => commit();
            ms.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) commit();
                else if (e.Key == Key.Up || e.Key == Key.Down) { commit(); SetDuration(step, step.Ms + (e.Key == Key.Up ? 10 : -10)); ms.Text = step.Ms.ToString(); }
                else return;
                ms.SelectAll();
                e.Handled = true;
            };
            bool lasting = Recoiling && at == steps.Count - 1;
            var length = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 10, 0) };
            if (!lasting) length.Children.Add(ms);
            length.Children.Add(new TextBlock { Text = lasting ? L.T("until you let go") : "ms", Foreground = Ui.Brush("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) });
            DockPanel.SetDock(length, Dock.Right);

            var number = new TextBlock { Width = 28, Foreground = Ui.Brush("Muted"), VerticalAlignment = VerticalAlignment.Center };
            var chips = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            if (Recoiling) chips.Children.Add(new TextBlock { Text = Labels.Push(step), Margin = new Thickness(0, 7, 0, 7) });
            else if (step.IsPause) chips.Children.Add(new TextBlock { Text = L.T("Pause"), Foreground = Ui.Brush("Muted"), Margin = new Thickness(0, 7, 0, 7) });
            else Ui.AddChips(chips, step);
            row.Children.Add(tools);
            row.Children.Add(length);
            row.Children.Add(number);
            row.Children.Add(chips);

            var box = new Row { Place = number, Length = ms, Up = up, Down = down, Child = row, Padding = new Thickness(12, 4, 4, 4), Margin = new Thickness(0, 0, 0, 4), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Cursor = Cursors.Hand };
            box.Number(at, steps.Count);
            Paint(box, at == selected);
            box.MouseLeftButtonDown += (s, e) => { Stop(); if (i() >= 0) Select(i()); };
            return box;
        }

        static void Paint(Border row, bool on)
        {
            row.Background = Ui.Brush(on ? "Raised" : "Bg");
            row.BorderBrush = Ui.Brush(on ? "LineStrong" : "Bg");
        }

        void Select(int i)
        {
            selected = i;
            for (int n = 0; n < stepList.Children.Count; n++) Paint((Border)stepList.Children[n], n == i);
            Refresh();
        }

        void SetDuration(Step step, int ms)
        {
            step.Ms = Math.Max(1, Math.Min(MacroText.MaxStepMs, ms));
            Refresh();
        }

        bool IsRear { get { return !string.IsNullOrEmpty(source) && Rule.Parts(source).Length == 1 && !Labels.IsPad(source); } }
        string SourceLabel(string typedName) { string found; return !IsRear ? Labels.Source(source) : typedName.Length > 0 ? typedName : Labels.Rear.TryGetValue(source, out found) ? found : Labels.Signal(source); }

        void ComposeSource()
        {
            var parts = rearChoices.Children.Cast<System.Windows.Controls.Primitives.ToggleButton>().Where(b => b.IsChecked == true).Select(b => (string)b.Tag)
                .Concat(sourceGrid.Selected.Select(b => "PAD:" + b)).ToList();
            if (parts.Count > Rule.MaxParts) toast(L.T("A combination can have {0} buttons at most.", Rule.MaxParts), isProblem: true);
            else SetSource(parts.Count == 0 ? null : string.Join("+", parts));
            Refresh();
        }

        public void Pick(Btn b)
        {
            if (source == null || capture == Capture.Source) { SetSource("PAD:" + b); return; }
            Stop();
            if (Mode == RuleMode.Block || Mode == RuleMode.Action || Recoiling || Mode == RuleMode.Macro && selected < 0) return;
            var list = Current.ToList();
            if (!list.Remove(b)) list.Add(b);
            SetButtons(list);
        }

        public void PickRear(string signal)
        {
            if (source == null || capture == Capture.Source) SetSource(signal);
            else buttonsHelp.Text = L.T("This is a rear button: it can only trigger. Press a front button.");
        }

        void SetSource(string s)
        {
            Stop();
            source = s;
            filling = true;
            nameBox.Text = Labels.NameOf(s) ?? "";
            filling = false;
            Refresh();
        }

        // What the chosen step, or the whole rule, sends.
        List<Btn> Current { get { return Wheeling ? slices[slice].Buttons : Mode != RuleMode.Macro ? target : selected >= 0 ? steps[selected].Buttons : new List<Btn>(); } }

        void SetButtons(IEnumerable<Btn> chosen)
        {
            var buttons = Pc.Sort(chosen);
            if (Wheeling) { slices[slice].Buttons = buttons; Refresh(); return; }
            if (Mode != RuleMode.Macro) { target = buttons; Refresh(); return; }
            if (selected < 0) return;
            steps[selected].Buttons = buttons;
            steps[selected].Tidy();
            Redraw();
        }

        bool Insert(Step step)
        {
            int most = Recoiling ? RecoilText.MaxSteps : MacroText.MaxSteps;
            if (steps.Count >= most) { toast(Recoiling ? L.T("A recoil rule can have {0} steps at most.", most) : L.T("A macro can have {0} steps at most.", most), isProblem: true); return false; }
            selected = selected < 0 ? steps.Count : selected + 1;
            steps.Insert(selected, step);
            if (Recoiling || selected > stepList.Children.Count) { Rebuild(); return true; }
            stepList.Children.Insert(selected, StepRow(selected));
            Renumber();
            return true;
        }

        void Move(int i, int by)
        {
            Stop();
            var s = steps[i];
            steps.RemoveAt(i);
            steps.Insert(i + by, s);
            selected = i + by;
            if (Recoiling || Math.Max(i, selected) >= stepList.Children.Count) { Rebuild(); return; }
            stepList.Children.RemoveAt(i);
            stepList.Children.Insert(selected, StepRow(selected));
            Renumber();
        }

        void Replace(List<Step> list)
        {
            steps = list;
            selected = list.Count > 0 ? 0 : -1;
            Rebuild();
        }

        // The kind of rule may have changed in between.
        void Undo(string message, List<Step> old)
        {
            bool recoil = Recoiling;
            toast(message, L.T("Cancel"), () => { if (Recoiling == recoil) Replace(old); else if (recoil) pushes = old; else macro = old; });
        }

        void Copy()
        {
            Stop();
            if (steps.Count == 0) { toast(L.T("Nothing to copy."), isProblem: true); return; }
            try { Clipboard.SetText(Recoiling ? RecoilText.Format(steps) : MacroText.Format(steps)); toast(Recoiling ? L.T("Steps copied") : L.T("Macro copied")); }
            catch (System.Runtime.InteropServices.ExternalException) { toast(L.T("The clipboard is busy. Try again."), isProblem: true); }
        }

        void Paste()
        {
            string text;
            try { text = Clipboard.GetText(); }
            catch (System.Runtime.InteropServices.ExternalException) { toast(L.T("The clipboard is busy. Try again."), isProblem: true); return; }
            PasteText(text);
        }

        internal void PasteText(string text)
        {
            Stop();
            try
            {
                var list = Recoiling ? RecoilText.Parse(text) : MacroText.Parse(text).Select(s => s.Tidy()).ToList();
                if (list.Count == 0) { toast(L.T("The clipboard doesn't contain a macro."), isProblem: true); return; }
                Use(list);
            }
            catch (FormatException) { toast(Recoiling ? L.T("The clipboard doesn't contain recoil steps. Example: 0/25:300, -5/20:400") : L.T("The clipboard doesn't contain a macro. Example: A:50, -:30, B+X:80"), isProblem: true); }
        }

        void Use(List<Step> list)
        {
            var old = steps;
            Replace(list);
            if (old.Count > 0) Undo(Recoiling ? L.T("Steps replaced") : L.T("Macro replaced"), old);
        }

        void Toggle(Capture c) { if (capture == c) Stop(); else Begin(c); }

        void Begin(Capture c)
        {
            Stop();
            StopPreview();
            Keyboard.ClearFocus();
            Keyboard.Focus(Root); // the window keeps receiving the keyboard
            if (c == Capture.Record && Recoiling && source == null) { toast(L.T("Choose the trigger button first."), isProblem: true); return; }
            capture = c;
            captureStart = DateTime.UtcNow;
            previous = readPad();
            seen.Clear();
            heard.Clear();
            typed.Clear();
            leftSeen = rightSeen = new StickAt();
            leftReady = rightReady = false;
            if (c == Capture.Source) sourceHelp.Text = L.T("Press a button, front or rear. Or several at once for a combination.");
            if (c == Capture.Record && Recoiling)
            {
                pulling = new RecoilRecorder();
                macroHelp.Text = L.T("Ready: in your game, hold {0} and pull the right stick to keep your aim still, then let go. Come back here to see the result.", SourceLabel(nameBox.Text.Trim()));
            }
            else if (c == Capture.Record)
            {
                recorder = new Recorder(readSent, RecordSticks);
                macroHelp.Text = RecordSticks ? L.T("Ready: recording starts when you press a button or push a stick.") : L.T("Ready: recording starts with your first press.");
            }
            Refresh();
            if (c == Capture.Record) line.Show(new List<Step>(), -1);
        }

        void Stop()
        {
            if (capture == Capture.None) return;
            bool wasRecording = capture == Capture.Record;
            capture = Capture.None;
            captureEnd = DateTime.UtcNow;
            if (wasRecording)
            {
                bool started = pulling != null && pulling.Started;
                var list = pulling != null ? pulling.Finish() : recorder.Finish();
                recorder = null;
                pulling = null;
                if (list.Count > 0) { if (Recoiling) { list = Past(list, gameDead); power = 100; fine = true; } Use(list); return; }
                if (started) toast(L.T("The right stick did not move: nothing was recorded."), isProblem: true);
            }
            Refresh();
        }

        // The kind of rule has just changed: nothing can be shown before what it needs is ready.
        // A recording is only kept where there was none.
        void Drop()
        {
            if (capture == Capture.None) return;
            capture = Capture.None;
            captureEnd = DateTime.UtcNow;
            var pressed = recorder != null ? recorder.Finish() : new List<Step>();
            var pulled = pulling != null ? pulling.Finish() : new List<Step>();
            if (macro.Count == 0) macro = pressed;
            if (pushes.Count == 0 && pulled.Count > 0) { pushes = Past(pulled, gameDead); power = 100; fine = true; }
            recorder = null;
            pulling = null;
        }

        // The recorded stick includes the part that the game ignores, which is added again when playing.
        static List<Step> Past(List<Step> list, int dead)
        {
            foreach (var s in list)
            {
                double tilt = Math.Sqrt(s.Side * s.Side + s.Down * s.Down), k = tilt <= dead ? 0 : (tilt - dead) / (100.0 - dead) * 100 / tilt;
                if (dead == 0) k = 1;
                s.Side = (int)Math.Round(s.Side * k);
                s.Down = (int)Math.Round(s.Down * k);
            }
            return list;
        }

        public void Unfocused() { if (pulling == null) Stop(); }

        // The names of the buttons have changed.
        public void Rename() { if (capture == Capture.None) Rebuild(); }

        public void Escape() { if (capture != Capture.None) Stop(); else Leave(); }

        public void OnSignal(string signal)
        {
            if (capture == Capture.Source) { if (!heard.Contains(signal)) heard.Add(signal); }
            else if (capture == Capture.Buttons) buttonsHelp.Text = L.T("This is a rear button: it can only trigger. Press a front button.");
            else if (capture == Capture.Record && recorder != null && recorder.Snapshot().Count > 0) Stop();
        }

        public Pad? Tick(Pad now, double timeMs)
        {
            var held = now.HeldWithSticks();
            if (capture == Capture.Source)
            {
                foreach (var b in held.Except(previous.HeldWithSticks())) if (!heard.Contains("PAD:" + b)) heard.Add("PAD:" + b);
                var rear = rearDown();
                if (heard.Count > 0)
                {
                    var source = string.Join("+", heard.Take(Rule.MaxParts));
                    sourceName.Text = Labels.Source(source);
                    sourceHelp.Text = L.T("Release to confirm, or press another button as well.");
                    if (!heard.Any(h => Labels.IsPad(h) ? now.IsDown(MacroText.ParseButtons(h.Substring(4))[0]) : rear.Contains(h))) SetSource(source);
                }
                else if (DateTime.UtcNow - captureStart > TimeSpan.FromSeconds(6)) sourceHelp.Text = L.T("Nothing received. This button is probably not assigned to anything in GameSir Nexus: give it a keyboard key you don't use there (a different one for each button), then press it again.");
            }
            else if (capture == Capture.Buttons)
            {
                // Buttons already down only count once released and pressed again.
                bool macros = Mode == RuleMode.Macro, pushing = false;
                foreach (var b in held.Except(previous.HeldWithSticks())) if (!macros || !StickAt.IsDirection(b)) seen.Add(b);
                if (macros)
                {
                    var sent = readSent();
                    pushing = Follow(StickAt.Read(sent.LX, sent.LY), ref leftSeen, ref leftReady) | Follow(StickAt.Read(sent.RX, sent.RY), ref rightSeen, ref rightReady);
                    ShowSticks(leftSeen.Neat(), rightSeen.Neat());
                }
                if (macros && (seen.Count > 0 || !leftSeen.AtRest || !rightSeen.AtRest))
                {
                    var found = new Step { Buttons = seen.OrderBy(b => b).ToList(), Left = leftSeen.Neat(), Right = rightSeen.Neat() };
                    buttonsHelp.Text = L.T("{0}: release to confirm", Labels.Short(found));
                    if (pushing || held.Any(seen.Contains)) { }
                    else
                    {
                        Stop();
                        if (selected >= 0) { steps[selected].Left = found.Left; steps[selected].Right = found.Right; }
                        SetButtons(found.Buttons.Concat(Current.Where(Pc.Is)));
                    }
                }
                else if (seen.Count > 0)
                {
                    buttonsHelp.Text = L.T("{0}: release to confirm", Labels.Short(seen.OrderBy(b => b)));
                    if (!held.Any(seen.Contains)) { var result = seen.OrderBy(b => b).ToList(); Stop(); SetButtons(result.Concat(Current.Where(Pc.Is))); }
                }
            }
            else if (capture == Capture.Record && pulling != null) Pull(now, timeMs);
            else if (capture == Capture.Record)
            {
                var live = MacroText.Clean(recorder.Snapshot());
                if (live.Count > 0)
                {
                    line.Show(live, -1);
                    macroHelp.Text = L.T("Recording: {0}, {1}. Click Finish, or press a rear button.", Labels.Steps(live.Count), Labels.Duration(live.Sum(s => s.Ms)));
                }
                if (recorder.Full) { Stop(); toast(L.T("Recording stopped: {0} steps at most.", MacroText.MaxSteps), isProblem: true); }
            }
            if (Wheeling && capture == Capture.None)
            {
                int before = hand.At;
                if (wheelLeft.IsChecked == true) hand.Move(timeMs, now.LX, now.LY, slices.Count); else hand.Move(timeMs, now.RX, now.RY, slices.Count);
                if (hand.At != before) ShowWheel();
            }
            previous = now;
            return PreviewTick(timeMs);
        }

        // Keeps the farthest position, or the last one along the edge. True while the stick is pushed.
        static bool Follow(StickAt at, ref StickAt far, ref bool ready)
        {
            const int pushed = 30, close = 5;
            if (at.Tilt < pushed) { ready = true; return false; }
            if (ready && at.Tilt >= far.Tilt - close) far = at;
            return ready;
        }

        void Pull(Pad now, double timeMs)
        {
            var rear = rearDown();
            bool held = Rule.Parts(source).All(p => Labels.IsPad(p) ? now.IsDown(MacroText.ParseButtons(p.Substring(4))[0]) : rear.Contains(p));
            if (held && !pulling.Full)
            {
                pulling.Add(timeMs, now);
                var live = pulling.Snapshot();
                if (live.Count == 0) return;
                line.Show(live, -1);
                macroHelp.Text = L.T("Recording: {0}. Let go to finish.", Labels.Duration(live.Sum(s => s.Ms)));
            }
            else if (pulling.Started && pulling.Length < ShortestPull) pulling = new RecoilRecorder(); // a single shot
            else if (pulling.Started) Stop();
        }

        void StartPreview()
        {
            Stop();
            var r = Build();
            r.Enabled = true;
            r.Source = "KEY:0";
            r.Gesture = Gesture.Press;
            r.Trigger = r.Mode == RuleMode.Macro ? TriggerMode.Once : TriggerMode.Hold;
            if (r.Validate() != null) return;
            previewLength = r.Mode == RuleMode.Macro ? steps.Sum(s => s.Ms) : r.Mode == RuleMode.Recoil ? Math.Max(1200, steps.Sum(s => s.Ms)) : 2000;
            previewStart = -1;
            previewEngine = new Engine(new[] { r });
            Refresh();
        }

        void StopPreview()
        {
            if (previewEngine == null) return;
            previewEngine = null;
            line.Playhead = -1;
            Refresh();
        }

        static readonly string[] PreviewKey = { "KEY:0" };

        Pad? PreviewTick(double timeMs)
        {
            if (previewEngine == null) return null;
            if (previewStart < 0) previewStart = timeMs;
            double t = timeMs - previewStart;
            if (t >= previewLength) { StopPreview(); return null; }
            if (Mode == RuleMode.Macro || Recoiling) line.Playhead = t;
            return previewEngine.Tick(t, new Pad(), PreviewKey);
        }
    }
}
