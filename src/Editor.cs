using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace G7ProTurbo
{
    class Editor
    {
        enum Capture { None, Source, Buttons, Record }

        public readonly FrameworkElement Root = (FrameworkElement)Ui.Load("Editor.xaml");
        public event Action<Rule> Saved;
        public event Action Closed;

        readonly Func<Pad> readPad;
        readonly Func<IEnumerable<string>> rearSignals;
        readonly Func<ICollection<string>> rearDown;
        readonly Func<string, Gesture, bool> usedElsewhere;
        readonly Func<bool> simple;
        readonly Say toast;

        readonly Button detectSource, detectButtons, record, save, preview, pickSource;
        readonly TextBlock sourceName, sourceHelp, buttonsTitle, buttonsHelp, macroHelp, summary, rateText, dutyText;
        readonly TextBox nameBox;
        readonly Border sourceBox;
        readonly RadioButton[] triggers, modes, gestures;
        readonly FrameworkElement rateRow, macroRow, nameRow, sourceList, triggerRow;
        readonly StackPanel stepList;
        readonly WrapPanel rearChoices;
        readonly Slider rate, duty;
        readonly TurboWave wave;
        readonly Timeline line;
        readonly ButtonGrid sourceGrid, targetGrid;

        bool enabled = true, filling;
        string source, opened;
        List<Btn> target = new List<Btn>();
        List<Step> steps = new List<Step>();
        int selected = -1;

        Capture capture;
        DateTime captureStart, captureEnd;
        Pad previous;
        readonly HashSet<Btn> seen = new HashSet<Btn>();
        readonly List<string> heard = new List<string>();
        Recorder recorder;

        Engine previewEngine;
        double previewStart, previewLength;

        // Stays true a little longer, so the key sent by a rear button does not land in the page.
        public bool Capturing { get { return capture != Capture.None || (DateTime.UtcNow - captureEnd).TotalMilliseconds < 400; } }
        public string SummaryText { get { return summary.Text; } }
        public string HelpText { get { return sourceHelp.Text + " | " + buttonsHelp.Text + " | " + macroHelp.Text; } }

        T Get<T>(string name) where T : class
        {
            var x = Root.FindName(name) as T;
            if (x == null) throw new InvalidOperationException("Missing from Editor.xaml: " + name);
            return x;
        }

        public Editor(Func<Pad> readPad, Func<IEnumerable<string>> rearSignals, Func<ICollection<string>> rearDown, Func<string, Gesture, bool> usedElsewhere, Func<bool> simple, Say toast)
        {
            this.readPad = readPad;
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
            modes = new[] { Get<RadioButton>("ModeTurbo"), Get<RadioButton>("ModeMacro"), Get<RadioButton>("ModeRemap"), Get<RadioButton>("ModeBlock") };
            gestures = new[] { Get<RadioButton>("GesturePress"), Get<RadioButton>("GestureLong"), Get<RadioButton>("GestureDouble") };
            triggerRow = Get<FrameworkElement>("TriggerRow"); duty = Get<Slider>("Duty"); dutyText = Get<TextBlock>("DutyText");
            rateRow = Get<FrameworkElement>("RateRow"); macroRow = Get<FrameworkElement>("MacroRow");
            nameRow = Get<FrameworkElement>("NameRow"); sourceList = Get<FrameworkElement>("SourceList");
            stepList = Get<StackPanel>("StepList"); rearChoices = Get<WrapPanel>("RearChoices");
            rate = Get<Slider>("Rate"); wave = Get<TurboWave>("Wave"); line = Get<Timeline>("Line");
            sourceGrid = Get<ButtonGrid>("SourceGrid"); targetGrid = Get<ButtonGrid>("TargetGrid");

            Get<Button>("Back").Click += (s, e) => Leave();
            Get<Button>("Cancel").Click += (s, e) => Leave();
            save.Click += (s, e) => Save();
            detectSource.Click += (s, e) => Toggle(Capture.Source);
            detectButtons.Click += (s, e) => Toggle(Capture.Buttons);
            record.Click += (s, e) => Toggle(Capture.Record);
            pickSource.Click += (s, e) => { Stop(); ShowSourceList(sourceList.Visibility != Visibility.Visible); };
            preview.Click += (s, e) => { if (previewEngine != null) StopPreview(); else StartPreview(); };
            sourceGrid.Changed += ComposeSource;
            targetGrid.Changed += () => { Stop(); SetButtons(targetGrid.Selected); };
            nameBox.TextChanged += (s, e) => { if (!filling) Refresh(); };
            foreach (var t in triggers.Concat(gestures)) t.Checked += (s, e) => { if (!filling) Refresh(); };
            foreach (var m in modes) m.Checked += (s, e) =>
            {
                if (filling) return;
                Stop();
                if (Mode == RuleMode.Macro && steps.Count == 0 && target.Count > 0) { steps.Add(new Step { Buttons = target.ToList(), Ms = 50 }); selected = 0; }
                if (Mode != RuleMode.Macro && triggers[(int)TriggerMode.Once].IsChecked == true) triggers[(int)TriggerMode.Hold].IsChecked = true;
                Rebuild();
            };
            rate.ValueChanged += (s, e) => { if (!filling) Refresh(); };
            duty.ValueChanged += (s, e) => { if (!filling) Refresh(); };
            line.Picked += i => { Stop(); Select(i); };
            Get<Button>("AddPress").Click += (s, e) => { Stop(); if (Insert(new Step { Ms = 50 })) Begin(Capture.Buttons); };
            Get<Button>("AddPause").Click += (s, e) => { Stop(); Insert(new Step { Ms = 50 }); };
            Get<Button>("CopyMacro").Click += (s, e) => Copy();
            Get<Button>("PasteMacro").Click += (s, e) => Paste();
            Get<Button>("ClearMacro").Click += (s, e) =>
            {
                Stop();
                if (steps.Count == 0) return;
                var old = steps;
                Replace(new List<Step>());
                toast(L.T("Macro cleared"), L.T("Cancel"), () => Replace(old));
            };
        }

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
            try { steps = MacroText.Parse(rule.Macro); } catch (FormatException) { steps = new List<Step>(); }
            selected = steps.Count > 0 ? 0 : -1;
            modes[(int)rule.Mode].IsChecked = true;
            triggers[(int)rule.Trigger].IsChecked = true;
            gestures[(int)rule.Gesture].IsChecked = true;
            duty.Value = Math.Max(Rule.MinDuty, Math.Min(Rule.MaxDuty, rule.Duty));
            rate.Value = double.IsNaN(rule.RateHz) ? 12 : Math.Max(Rule.MinRate, Math.Min(Rule.MaxRate, Math.Round(rule.RateHz)));
            string name;
            nameBox.Text = source != null && Labels.Names.TryGetValue(source, out name) ? name : "";
            ShowSourceList(false);
            filling = false;
            Rebuild();
            Get<ScrollViewer>("Scroll").ScrollToTop();
            opened = Content();
            if (source == null) Begin(Capture.Source);
        }

        string Content() { var r = Build(); return r.Source + r.Mode + r.Trigger + r.Gesture + r.Target + r.RateHz + "/" + r.Duty + r.Macro + nameBox.Text.Trim(); }

        Rule Build()
        {
            return new Rule
            {
                Enabled = enabled, Source = source ?? "", Mode = Mode, RateHz = rate.Value, Duty = (int)duty.Value,
                Trigger = Mode == RuleMode.Block ? TriggerMode.Hold : Trigger, Gesture = Mode == RuleMode.Block ? Gesture.Press : Gesture,
                Target = string.Join("+", target), Macro = MacroText.Format(steps)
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
            if (IsRear) { if (name.Length > 0) Labels.Names[source] = name; else Labels.Names.Remove(source); }
            Saved(Build());
        }

        void Rebuild()
        {
            stepList.Children.Clear();
            if (Mode == RuleMode.Macro) for (int i = 0; i < steps.Count; i++) stepList.Children.Add(StepRow(i));
            Refresh();
        }

        void Refresh()
        {
            bool macro = Mode == RuleMode.Macro, block = Mode == RuleMode.Block, rear = IsRear;
            var parts = Rule.Parts(source);
            bool stick = parts.Length == 1 && Labels.IsPad(source) && Pad.IsDirection(MacroText.ParseButtons(source.Substring(4))[0]);
            var name = nameBox.Text.Trim();
            sourceName.Text = capture == Capture.Source ? L.T("Listening to the controller…") : source == null ? L.T("No button chosen") : SourceLabel(name);
            nameRow.Visibility = rear ? Visibility.Visible : Visibility.Collapsed;
            bool shared = source != null && usedElsewhere(source, Gesture);
            var limit = source != null && simple() ? Labels.SimpleLimit(Build()) : null;
            if (capture != Capture.Source)
                sourceHelp.Text = source == null ? L.T("Click Detect, then press the button.")
                    : shared ? L.T("Another rule already uses this button: both will trigger together.")
                    : limit != null ? limit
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
            preview.Visibility = block ? Visibility.Collapsed : Visibility.Visible;
            triggers[(int)TriggerMode.Once].Visibility = macro ? Visibility.Visible : Visibility.Collapsed;
            rateRow.Visibility = Mode == RuleMode.Turbo ? Visibility.Visible : Visibility.Collapsed;
            rateText.Text = L.T("{0} presses per second", rate.Value);
            wave.Rate = rate.Value;
            wave.Duty = duty.Value;
            dutyText.Text = Math.Round(10 * duty.Value / rate.Value) + " ms";

            macroRow.Visibility = stepList.Visibility = macro ? Visibility.Visible : Visibility.Collapsed;
            record.Content = capture == Capture.Record ? L.T("Finish") : steps.Count > 0 ? L.T("Record again") : L.T("Record with the controller");
            record.Tag = capture == Capture.Record ? "\uE71A" : "\uE7C8";
            record.Foreground = Ui.Brush(capture == Capture.Record ? "Red" : "Text");
            line.Show(steps, selected);
            line.Visibility = steps.Count > 0 || capture == Capture.Record ? Visibility.Visible : Visibility.Collapsed;
            if (capture != Capture.Record)
                macroHelp.Text = steps.Count == 0 ? L.T("Play your sequence on the controller, or add the steps one by one. The sticks are not recorded.")
                    : L.T("{0}, {1} in total. Click a step to edit it.", Labels.Steps(steps.Count), Labels.Duration(steps.Sum(s => s.Ms)));

            bool step = macro && selected >= 0 && capture != Capture.Record;
            ((UIElement)targetGrid.Parent).Visibility = !macro && !block || step ? Visibility.Visible : Visibility.Collapsed;
            var current = macro ? (step ? steps[selected].Buttons : new List<Btn>()) : target;
            targetGrid.Selected = current;
            buttonsTitle.Text = !macro ? L.T("Buttons to send") : current.Count == 0 ? L.T("Step {0}: pause", selected + 1) : L.T("Step {0}: {1}", selected + 1, Labels.Short(current));
            buttonsHelp.Text = capture == Capture.Buttons ? L.T("Press the button or buttons, then release…")
                : macro ? L.T("No button chosen means a pause") : L.T("Just one, or several at the same time");
            buttonsHelp.Foreground = Ui.Brush(capture == Capture.Buttons ? "Amber" : "Muted");

            var rule = Build();
            var missing = source == null ? L.T("Choose the trigger button first.")
                : !macro && !block && target.Count == 0 ? L.T("Choose at least one button to send.")
                : macro && steps.Count == 0 ? L.T("Record a macro or add a step.")
                : macro && steps.All(s => s.Buttons.Count == 0) ? L.T("The macro only contains pauses.")
                : rule.Validate();
            save.IsEnabled = missing == null && capture == Capture.None;
            preview.IsEnabled = missing == null || (source == null && (macro ? steps.Any(s => s.Buttons.Count > 0) : target.Count > 0));
            preview.Content = previewEngine != null ? L.T("Stop") : L.T("Preview");
            preview.Tag = previewEngine != null ? "\uE71A" : "\uE768";
            summary.Text = missing ?? Labels.Summary(rule, SourceLabel(name));
            summary.Foreground = Ui.Brush(missing == null ? "Text" : "Muted");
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

        FrameworkElement StepRow(int i)
        {
            var step = steps[i];
            var row = new DockPanel { LastChildFill = true };
            var tools = new StackPanel { Orientation = Orientation.Horizontal };
            var up = Ui.IconButton("\uE70E", L.T("Move up"), () => Move(i, -1));
            var down = Ui.IconButton("\uE70D", L.T("Move down"), () => Move(i, 1));
            up.IsEnabled = i > 0;
            down.IsEnabled = i < steps.Count - 1;
            tools.Children.Add(up);
            tools.Children.Add(down);
            tools.Children.Add(Ui.IconButton("\uE8C8", L.T("Duplicate"), () => { Stop(); selected = i; Insert(new Step { Buttons = step.Buttons.ToList(), Ms = step.Ms }); }));
            tools.Children.Add(Ui.IconButton("\uE74D", L.T("Delete"), () => { Stop(); steps.RemoveAt(i); selected = Math.Min(selected > i ? selected - 1 : selected, steps.Count - 1); Rebuild(); }));
            DockPanel.SetDock(tools, Dock.Right);

            var ms = new TextBox { Style = Ui.Res<Style>("Input"), Width = 64, Text = step.Ms.ToString(), TextAlignment = TextAlignment.Right, MaxLength = 5, ToolTip = L.T("Length in milliseconds. Up and down arrows: 10 ms more or less.") };
            AutomationProperties.SetName(ms, L.T("Length of step {0}", i + 1));
            Action commit = () =>
            {
                int v;
                if (int.TryParse(ms.Text, out v) && v != step.Ms) SetDuration(step, v);
                ms.Text = step.Ms.ToString();
            };
            ms.PreviewTextInput += (s, e) => e.Handled = !e.Text.All(char.IsDigit);
            ms.GotKeyboardFocus += (s, e) => { if (selected != i) Select(i); ms.SelectAll(); };
            ms.LostKeyboardFocus += (s, e) => commit();
            ms.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) commit();
                else if (e.Key == Key.Up || e.Key == Key.Down) { commit(); SetDuration(step, step.Ms + (e.Key == Key.Up ? 10 : -10)); ms.Text = step.Ms.ToString(); }
                else return;
                ms.SelectAll();
                e.Handled = true;
            };
            var length = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 10, 0) };
            length.Children.Add(ms);
            length.Children.Add(new TextBlock { Text = "ms", Foreground = Ui.Brush("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) });
            DockPanel.SetDock(length, Dock.Right);

            var number = new TextBlock { Text = (i + 1).ToString(), Width = 28, Foreground = Ui.Brush("Muted"), VerticalAlignment = VerticalAlignment.Center };
            var chips = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            if (step.Buttons.Count == 0) chips.Children.Add(new TextBlock { Text = L.T("Pause"), Foreground = Ui.Brush("Muted"), Margin = new Thickness(0, 7, 0, 7) });
            else Ui.AddChips(chips, step.Buttons);
            row.Children.Add(tools);
            row.Children.Add(length);
            row.Children.Add(number);
            row.Children.Add(chips);

            var box = new Border { Child = row, Padding = new Thickness(12, 4, 4, 4), Margin = new Thickness(0, 0, 0, 4), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Cursor = Cursors.Hand };
            Paint(box, i == selected);
            box.MouseLeftButtonDown += (s, e) => { Stop(); Select(i); };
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
            if (Mode == RuleMode.Block || Mode == RuleMode.Macro && selected < 0) return;
            var list = targetGrid.Selected;
            if (!list.Remove(b)) list.Add(b);
            SetButtons(list.OrderBy(x => x).ToList());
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
            string name;
            filling = true;
            nameBox.Text = s != null && Labels.Names.TryGetValue(s, out name) ? name : "";
            filling = false;
            Refresh();
        }

        void SetButtons(List<Btn> buttons)
        {
            if (Mode != RuleMode.Macro) { target = buttons; Refresh(); return; }
            if (selected < 0) return;
            steps[selected].Buttons = buttons;
            Rebuild();
        }

        bool Insert(Step step)
        {
            if (steps.Count >= MacroText.MaxSteps) { toast(L.T("A macro can have {0} steps at most.", MacroText.MaxSteps), isProblem: true); return false; }
            selected = selected < 0 ? steps.Count : selected + 1;
            steps.Insert(selected, step);
            Rebuild();
            return true;
        }

        void Move(int i, int by)
        {
            Stop();
            var s = steps[i];
            steps.RemoveAt(i);
            steps.Insert(i + by, s);
            selected = i + by;
            Rebuild();
        }

        void Replace(List<Step> list)
        {
            steps = list;
            selected = list.Count > 0 ? 0 : -1;
            Rebuild();
        }

        void Copy()
        {
            Stop();
            if (steps.Count == 0) { toast(L.T("Nothing to copy."), isProblem: true); return; }
            try { Clipboard.SetText(MacroText.Format(steps)); toast(L.T("Macro copied")); }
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
                var list = MacroText.Parse(text);
                if (list.Count == 0) { toast(L.T("The clipboard doesn't contain a macro."), isProblem: true); return; }
                var old = steps;
                Replace(list);
                if (old.Count > 0) toast(L.T("Macro replaced"), L.T("Cancel"), () => Replace(old));
            }
            catch (FormatException) { toast(L.T("The clipboard doesn't contain a macro. Example: A:50, -:30, B+X:80"), isProblem: true); }
        }

        void Toggle(Capture c) { if (capture == c) Stop(); else Begin(c); }

        void Begin(Capture c)
        {
            Stop();
            StopPreview();
            Keyboard.ClearFocus();
            capture = c;
            captureStart = DateTime.UtcNow;
            previous = readPad();
            seen.Clear();
            heard.Clear();
            if (c == Capture.Source) sourceHelp.Text = L.T("Press a button, front or rear. Or several at once for a combination.");
            if (c == Capture.Record) { recorder = new Recorder(readPad); macroHelp.Text = L.T("Ready: recording starts with your first press."); }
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
                var list = recorder.Finish();
                recorder = null;
                if (list.Count > 0)
                {
                    var old = steps;
                    Replace(list);
                    if (old.Count > 0) toast(L.T("Macro replaced"), L.T("Cancel"), () => Replace(old));
                    return;
                }
            }
            Refresh();
        }

        public void Unfocused() { Stop(); }

        public void Escape() { if (capture != Capture.None) Stop(); else Leave(); }

        public void OnSignal(string signal)
        {
            if (capture == Capture.Source) { if (!heard.Contains(signal)) heard.Add(signal); }
            else if (capture == Capture.Buttons) buttonsHelp.Text = L.T("This is a rear button: it can only trigger. Press a front button.");
            else if (capture == Capture.Record && recorder.Snapshot().Count > 0) Stop();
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
                foreach (var b in held.Except(previous.HeldWithSticks())) seen.Add(b);
                if (seen.Count > 0)
                {
                    buttonsHelp.Text = L.T("{0}: release to confirm", Labels.Short(seen.OrderBy(b => b)));
                    if (!held.Any(seen.Contains)) { var result = seen.OrderBy(b => b).ToList(); Stop(); SetButtons(result); }
                }
            }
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
            previous = now;
            return PreviewTick(timeMs);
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
            previewLength = r.Mode == RuleMode.Macro ? steps.Sum(s => s.Ms) : 2000;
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
            if (Mode == RuleMode.Macro) line.Playhead = t;
            return previewEngine.Tick(t, new Pad(), PreviewKey);
        }
    }
}
