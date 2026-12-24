using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MoreBetter
{
    public partial class MainWindow
    {
        ButtonMap map;
        Border tabLine;
        Panel tabBar;
        FrameworkElement side, pagesBox;
        int shownPage = -1;
        bool shownMap;

        // Rear buttons still to be recognised, first one asked now.
        readonly List<string> toLearn = new List<string>();
        readonly HashSet<string> learned = new HashSet<string>();

        // Numpad 1 to 4 is the order given in the README. Anything else is learned with Detect.
        static readonly string[] UsualKeys = { "KEY:97", "KEY:98", "KEY:99", "KEY:100" };
        Dictionary<string, string> rear = new Dictionary<string, string>();

        // Read straight from the controller, a rear button counts as the key it would type, so that the rules stay the same.
        volatile Dictionary<string, string> directNames = new Dictionary<string, string>();

        internal string Learning { get { return toLearn.FirstOrDefault(); } }
        internal ButtonMap Map { get { return map; } }
        bool PadFound { get { return Slot >= 0; } }
        bool StandardMode { get { var pad = Seen; return pad != null && pad.InStandardMode && !pads.Direct.Live; } }
        bool MapShown { get { return config.ShowMap && !EditorOpen && tabs[0].IsChecked == true; } }

        void BuildMap()
        {
            map = Get<ButtonMap>("Map");
            tabLine = Get<Border>("TabLine"); tabBar = Get<Panel>("TabBar");
            side = Get<FrameworkElement>("Side"); pagesBox = Get<FrameworkElement>("Pages");
            map.Picked += PickOnDrawing;
            map.RearPicked += PickRear;
            padView.RearPicked += PickRear;
            padView.DescribeRear = DescribeRear;
            Get<RadioButton>(config.ShowMap ? "ViewMap" : "ViewList").IsChecked = true;
            Get<RadioButton>("ViewList").Click += (s, e) => SetMap(false);
            Get<RadioButton>("ViewMap").Click += (s, e) => SetMap(true);
            Get<Button>("MapProfile").Click += (s, e) => ChooseProfile((Button)s);
            Get<Button>("DetectRear").Click += (s, e) => Learn(GamepadView.RearNames, true);
            foreach (var t in tabs) t.SizeChanged += (s, e) => MoveTabLine();
            ShowLook();
            ShowPage();
        }

        // The drawing and the names follow the controller plugged in.
        void Hold(PadInfo pad)
        {
            if (pad == null || pad.IsPlayStation == Labels.HeldPlayStation && pad.IsDualSense == Labels.HeldDualSense) return;
            Labels.HeldPlayStation = pad.IsPlayStation;
            Labels.HeldDualSense = pad.IsDualSense;
            if (pad.IsPlayStation) StopLearning();
            ShowLook();
            Localize();
            if (EditorOpen) editor.Rename();
        }

        void ShowLook()
        {
            padView.PlayStation = Labels.HeldPlayStation;
            map.SetLook(Labels.HeldPlayStation);
            shownLight = null;
            padView.LightBar = map.View.LightBar = null;
            Get<FrameworkElement>("RearBox").Visibility = Labels.HeldPlayStation ? Visibility.Collapsed : Visibility.Visible;
        }

        void SetMap(bool shown)
        {
            if (config.ShowMap == shown) return;
            config.ShowMap = shown;
            SaveConfig();
            ShowPage();
        }

        void ShowPage(bool animate = true)
        {
            int page = Array.FindIndex(tabs, t => t.IsChecked == true), before = shownPage;
            if (page < 0) return;
            bool wasMap = shownMap;
            shownPage = page;
            shownMap = MapShown;
            for (int i = 0; i < pages.Length; i++) pages[i].Visibility = i == page ? Visibility.Visible : Visibility.Collapsed;
            map.Visibility = Get<FrameworkElement>("MapProfile").Visibility = shownMap ? Visibility.Visible : Visibility.Collapsed;
            Get<FrameworkElement>("RuleScroll").Visibility = shownMap ? Visibility.Collapsed : Visibility.Visible;
            emptyState.Visibility = !shownMap && Rules.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            side.Visibility = shownMap ? Visibility.Collapsed : Visibility.Visible;
            Grid.SetColumn(pagesBox, shownMap ? 0 : 1);
            Grid.SetColumnSpan(pagesBox, shownMap ? 2 : 1);
            pagesBox.Margin = new Thickness(shownMap ? 24 : 12, 8, 0, 0);
            MoveTabLine();
            if (before < 0) return;
            if (wasMap && !shownMap) Motion.Enter(side, -24, 0);
            if (!animate) return;
            if (page != before) Motion.Enter(pages[page], page > before ? 28 : -28, 0);
            else if (wasMap != shownMap) Motion.Enter(shownMap ? map : Get<FrameworkElement>("RuleScroll"), 0, 14);
        }

        void MoveTabLine()
        {
            var tab = tabs[Math.Max(0, shownPage)];
            if (tab.ActualWidth <= 0) return;
            double x = tab.TranslatePoint(new Point(), tabBar).X;
            var move = (TranslateTransform)tabLine.RenderTransform;
            if (tabLine.Width == 0) { tabLine.Width = tab.ActualWidth; move.X = x; return; }
            Motion.Glide(tabLine, FrameworkElement.WidthProperty, tab.ActualWidth);
            Motion.Glide(move, TranslateTransform.XProperty, x);
        }

        void ChooseProfile(Button near)
        {
            var menu = Menu(near);
            foreach (var profile in config.Profiles) { var p = profile; Add(menu, p == config.Profile ? "\uE73E" : "", p.Name, () => { if (config.Profile != p) SwitchProfile(p, null); }); }
            menu.IsOpen = true;
        }

        string ActionOn(string signal)
        {
            var rules = RulesOf(signal).Where(r => r.Enabled).OrderBy(r => Rule.Parts(r.Source).Length).ToList();
            if (rules.Count == 0) return null;
            var text = Labels.Action(rules[0]);
            var others = Rule.Parts(rules[0].Source).Where(p => p != signal).Select(Labels.Source).ToList();
            return (others.Count > 0 ? L.T("With {0}: {1}", string.Join(" + ", others), text) : char.ToUpper(text[0]) + text.Substring(1)) + (rules.Count > 1 ? "  +" + (rules.Count - 1) : "");
        }

        string RearSignal(string name) { string s; return rear.TryGetValue(name, out s) ? s : null; }

        void FindRear()
        {
            rear = new Dictionary<string, string>(config.Rear);
            var seen = KnownRear().ToList();
            for (int i = 0; i < UsualKeys.Length; i++)
                if (!rear.ContainsKey(GamepadView.RearNames[i]) && !rear.ContainsValue(UsualKeys[i]) && seen.Contains(UsualKeys[i])) rear[GamepadView.RearNames[i]] = UsualKeys[i];
            var all = new Dictionary<string, string>(rear);
            foreach (var name in GamepadView.RearNames.Where(n => !all.ContainsKey(n))) all[name] = UsualKeys.First(k => !all.ContainsValue(k));
            if (pads.Direct.Live) rear = new Dictionary<string, string>(all);
            all[Telemetry.Share] = Telemetry.ShareSignal;
            directNames = all;
            Labels.Rear = rear.ToDictionary(r => r.Value, r => r.Key);
        }

        void FillMap()
        {
            var known = rear.Keys.ToList();
            var marked = known.Where(n => ActionOn(rear[n]) != null).ToList();
            padView.SetRear(known, marked, Learning);
            map.View.SetRear(known, new string[0], Learning);
            map.Fill(b => ActionOn("PAD:" + b), n => known.Contains(n) ? ActionOn(rear[n]) : null, Describe, DescribeRear);
        }

        void NameMap()
        {
            var name = new StackPanel { Orientation = Orientation.Horizontal };
            name.Children.Add(new TextBlock { Text = config.Profile.Name, MaxWidth = 220, TextTrimming = TextTrimming.CharacterEllipsis });
            var arrow = Ui.Icon("\uE70D", "Muted", 10);
            arrow.Margin = new Thickness(9, 2, 0, 0);
            name.Children.Add(arrow);
            Get<Button>("MapProfile").Content = name;
            System.Windows.Automation.AutomationProperties.SetName(Get<Button>("MapProfile"), L.T("Profile {0}", config.Profile.Name));
        }

        string DescribeRear(string name)
        {
            var signal = RearSignal(name);
            if (signal == null) return name + "\n" + L.T("Click, then press it on the controller.");
            var action = ActionOn(signal);
            return name + " (" + Labels.Signal(signal) + ")\n" + (action != null ? action + "\n" + L.T("Click to edit.") : L.T("Click to give it an action."));
        }

        internal void PickRear(string name)
        {
            var signal = RearSignal(name);
            if (EditorOpen) { if (signal != null) editor.PickRear(signal); return; }
            if (signal != null) OpenFor(signal); else Learn(new[] { name }.Concat(GamepadView.RearNames.Where(n => n != name && RearSignal(n) == null)), false);
        }

        // "again" forgets nothing until the new button is pressed.
        void Learn(IEnumerable<string> names, bool again)
        {
            if (StandardMode || !PadFound) { Toast(StandardMode ? rearHelp.Text : L.T("Plug in the controller first."), isProblem: true); return; }
            var list = names.ToList();
            learned.Clear();
            if (!again) learned.UnionWith(rear.Values);
            Ask(list);
        }

        void Ask(List<string> names)
        {
            Toast(L.T("Press {0} on the controller. If nothing happens, give it a key in GameSir Nexus, then close Nexus.", names[0]), L.T("Cancel"), StopLearning);
            toastTimer.Stop();
            toLearn.AddRange(names);
            FillMap();
        }

        void StopLearning()
        {
            if (toLearn.Count == 0) return;
            toLearn.Clear();
            FillMap();
        }

        bool Learned(string signal)
        {
            if (Learning == null) return false;
            if (!learned.Add(signal)) return true; // the previous one, pressed again
            foreach (var name in config.Rear.Where(r => r.Value == signal).Select(r => r.Key).ToList()) config.Rear.Remove(name);
            config.Rear[Learning] = signal;
            var next = toLearn.Skip(1).ToList();
            toLearn.Clear();
            BuildRules();
            SaveConfig();
            if (next.Count > 0) Ask(next); else Toast(L.T("Rear buttons recognised"));
            UpdateStatus();
            return true;
        }

        ICollection<string> RearDown(ICollection<string> signals) { return signals.Count == 0 ? None : rear.Where(r => signals.Contains(r.Value)).Select(r => r.Key).ToArray(); }
        static readonly string[] None = new string[0];
    }
}
