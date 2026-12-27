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

        Dictionary<string, string> rear = new Dictionary<string, string>();
        // For the controller and the profile shown.
        RearMap rearMap = RearMap.Empty;
        RearLinks links = new RearLinks(RearMap.Empty, new Rule[0]);

        // Read straight from the controller, a rear button counts as the key it would type, so that the rules stay the same.
        volatile Dictionary<string, string> directNames = new Dictionary<string, string>();

        internal string Learning { get { return toLearn.FirstOrDefault(); } }
        internal ButtonMap Map { get { return map; } }
        bool PadFound { get { return Slot >= 0; } }
        bool StandardMode { get { var pad = Seen; return pad != null && pad.InStandardMode && !(pads.Direct.Live && GyroSeat == chosen); } }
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
            Get<Button>("AddRear").Click += (s, e) =>
            {
                var free = GamepadView.MoreNames.FirstOrDefault(n => RearSignal(n) == null);
                if (free == null) Toast(L.T("Eight extra buttons at most."), isProblem: true); else Learn(new[] { free }, false);
            };
            foreach (var t in tabs) t.SizeChanged += (s, e) => SpaceTabs();
            ((FrameworkElement)tabBar.Parent).SizeChanged += (s, e) => SpaceTabs();
            ShowLook();
            ShowPage();
        }

        // The drawing and the names follow the controller plugged in.
        bool Hold(PadInfo pad)
        {
            if (pad == null || !Labels.Hold(pad, Kind)) return false;
            if (pad.IsReadHere) StopLearning();
            ShowLook();
            Localize();
            if (EditorOpen) editor.Rename();
            return true;
        }

        void ShowLook()
        {
            padView.Kind = Labels.HeldShape;
            if (Labels.HeldPhone) padView.WithoutRear();
            map.SetLook(Labels.HeldShape, !Labels.HeldPhone);
            shownLight = null;
            padView.LightBar = map.View.LightBar = null;
            LookOver();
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
            side.Visibility = shownMap || KeysOpen ? Visibility.Collapsed : Visibility.Visible;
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

        // Closer together when the window is small or the words are long.
        void SpaceTabs()
        {
            double room = ((FrameworkElement)tabBar.Parent).ActualWidth, used = tabs.Sum(t => t.ActualWidth);
            if (room <= 0 || used <= 0) return;
            double gap = Math.Max(8, Math.Min(26, Math.Floor((room - used) / (tabs.Length - 1))));
            for (int i = 0; i < tabs.Length; i++) tabs[i].Margin = new Thickness(0, 0, i < tabs.Length - 1 ? gap : 0, 0);
            tabBar.UpdateLayout();
            MoveTabLine();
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
            var rules = RulesOf(signal).Where(r => r.Enabled).OrderBy(r => Rule.Parts(r.Source).Length + (r.While.Length > 0 ? 1 : 0)).ToList();
            if (rules.Count == 0) return null;
            var text = Labels.Action(rules[0]);
            var others = Rule.Parts(rules[0].Source).Concat(Rule.Parts(rules[0].While)).Where(p => p != signal && links.Mine(p) != signal).Select(p => Labels.Source(p)).ToList();
            return (others.Count > 0 ? L.T("With {0}: {1}", string.Join(" + ", others), text) : char.ToUpper(text[0]) + text.Substring(1)) + (rules.Count > 1 ? "  +" + (rules.Count - 1) : "");
        }

        string RearSignal(string name) { string s; return rear.TryGetValue(name, out s) ? s : null; }

        // Those of the first versions belong to the G7 Pro, or to a controller without a name.
        Dictionary<string, string> Taught(Seat s)
        {
            if (s == null) return config.Rear;
            if (s.Pad.IsKeys) return new Dictionary<string, string>();
            var known = s.Setup.Rear.Count > 0 ? s.Setup.Rear : (s.Pad.IsGameSir ? Models.IsG7Pro(s.Pad.Pid) : !s.Pad.IsGeneric) ? config.Rear : new Dictionary<string, string>();
            var own = Models.OwnRear(s.Pad).Where(r => !known.ContainsKey(r.Key) && !known.ContainsValue(r.Value)).ToList();
            return own.Count == 0 ? known : known.Concat(own).ToDictionary(r => r.Key, r => r.Value);
        }

        // Every rear button, with the key it would type when nothing says otherwise.
        static Dictionary<string, string> Complete(Dictionary<string, string> known)
        {
            var all = new Dictionary<string, string>(known);
            foreach (var name in GamepadView.RearNames.Where(n => !all.ContainsKey(n))) all[name] = RearMap.UsualKeys.First(k => !all.ContainsValue(k));
            return all;
        }

        // The G7 Pro has its four buttons in any case. Any other controller is believed to type the usual keys until it is taught.
        RearMap RearOf(Seat s)
        {
            if (s == null || s.Pad.IsKeys) return RearMap.Empty;
            var own = Taught(s);
            if (own.Count == 0 || Models.IsG7Pro(s.Pad.Pid)) own = Complete(own);
            return new RearMap(own, config.Pads.Where(p => p != s.Setup).Select(p => p.Rear).Concat(new[] { config.Rear, Models.KnownRear }));
        }

        void FindRear()
        {
            rear = new Dictionary<string, string>(Taught(chosen));
            var seen = RearIn(config.Profiles).ToList();
            bool tells = chosen != null && Models.OwnRear(chosen.Pad).Count > 0; // the keys are those of another controller
            for (int i = 0; i < RearMap.UsualKeys.Length && !tells; i++)
                if (!rear.ContainsKey(GamepadView.RearNames[i]) && !rear.ContainsValue(RearMap.UsualKeys[i]) && seen.Contains(RearMap.UsualKeys[i])) rear[GamepadView.RearNames[i]] = RearMap.UsualKeys[i];
            var moving = GyroSeat;
            var all = Complete(moving == null || moving == chosen ? rear : Taught(moving));
            if (pads.Direct.Live && moving == chosen) rear = new Dictionary<string, string>(all);
            all[Telemetry.Share] = Telemetry.ShareSignal;
            directNames = all;
            rearMap = RearOf(chosen);
            links = new RearLinks(rearMap, config.Profile.Rules, config.Profile.Names.Keys);
            var names = rear.ToDictionary(r => r.Value, r => r.Key);
            foreach (var s in seen) { var name = rearMap.NameAway(s); if (name != null && !names.ContainsKey(s)) names[s] = name; }
            Labels.Rear = names;
        }

        void FillMap()
        {
            var known = rear.Keys.ToList();
            var marked = known.Where(n => ActionOn(rear[n]) != null).ToList();
            var drawn = known.Where(GamepadView.RearNames.Contains).ToList();
            padView.SetRear(drawn, marked.Where(drawn.Contains).ToList(), Learning);
            map.View.SetRear(drawn, new string[0], Learning);
            LookOver();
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
            StopLearning();
            learned.Clear();
            if (!again) learned.UnionWith(rear.Values);
            var next = finder = new PaddleFinder(clock.Elapsed.TotalMilliseconds, learned);
            finderSays = PaddleFinder.Step.Quiet;
            Listen(chosen);
            var opened = finderEars = services.NewEars(Seen, raw.UnitOf(Slot), null);
            opened.Heard += (side, report) => next.Hear(clock.Elapsed.TotalMilliseconds, side, report);
            closing = closing.ContinueWith(t => opened.Start());
            Ask(list);
        }

        PaddleFinder finder;
        PaddleFinder.Step finderSays;
        IEars finderEars;

        void EndFinder()
        {
            finder = null;
            Close(finderEars);
            finderEars = null;
        }

        string FinderText(string name)
        {
            return finderSays == PaddleFinder.Step.Quiet ? L.T("Let go of the controller for a second.")
                : finderSays == PaddleFinder.Step.Compare ? L.T("It also sends {0}. Now press the real {0} twice.", Labels.Short(finder.Copied))
                : finderSays == PaddleFinder.Step.Repeat ? L.T("Almost: press it twice again, to be sure.")
                : GamepadView.MoreNames.Contains(name) ? L.T("Press the extra button twice.") : L.T("Press {0} twice.", name);
        }

        void WatchFinder(double now)
        {
            if (finder == null || Learning == null) return;
            finder.See(now, ReadPad());
            var step = finder.Tick(now);
            if (step == finderSays) return;
            finderSays = step;
            var name = Learning;
            if (step == PaddleFinder.Step.Found) Learned(finder.Signal);
            else if (step == PaddleFinder.Step.Copy)
                Toast(L.T("This button sends {0}: the controller copies it by itself, and the PC can't tell them apart. Give it another function, or a keyboard key, with the app or the shortcut of the controller.", Labels.Short(finder.Copied)), isProblem: true);
            else if (step == PaddleFinder.Step.Nothing)
                Toast(Seen != null && Seen.Wireless ? L.T("Over Bluetooth, this controller sends nothing when you press it. Connect it with its cable, then click Detect again.")
                    : L.T("Nothing reaches the PC when you press it. Give it a function or a keyboard key with the app of the controller, then click Detect again."), isProblem: true);
            else toastText.Text = FinderText(name);
        }

        void Ask(List<string> names)
        {
            Toast(FinderText(names[0]), learned.Count > 0 ? L.T("Finish") : L.T("Cancel"), StopLearning);
            toastTimer.Stop();
            toLearn.AddRange(names);
            FillMap();
        }

        void StopLearning()
        {
            if (toLearn.Count == 0) return;
            toLearn.Clear();
            EndFinder();
            FillMap();
        }

        bool Learned(string signal)
        {
            if (Learning == null) return false;
            if (!learned.Add(signal)) return true; // the previous one, pressed again
            if (chosen == null) return true;
            var mine = chosen.Setup.Rear;
            if (mine.Count == 0) foreach (var r in Taught(chosen).ToList()) mine[r.Key] = r.Value;
            foreach (var name in mine.Where(r => r.Value == signal).Select(r => r.Key).ToList()) mine.Remove(name);
            var asked = Learning;
            mine[asked] = signal;
            var next = toLearn.Skip(1).ToList();
            toLearn.Clear();
            BuildRules();
            SaveConfig();
            foreach (var x in seats.Where(x => x.Host != null)) x.Host.SetProfile(ProfileOf(x), config.Profiles, RearOf(x));
            if (next.Count > 0)
            {
                finder.Again(clock.Elapsed.TotalMilliseconds);
                finderSays = finder.Now;
                Ask(next);
            }
            else
            {
                EndFinder();
                nextSlow = 0;
                Toast(GamepadView.MoreNames.Contains(asked) ? L.T("Button recognised: {0}", asked) : L.T("Rear buttons recognised"));
            }
            UpdateStatus();
            return true;
        }

        // Rear buttons that this controller has, as far as the tool knows.
        ICollection<string> RearOwned { get { return Seen != null && Seen.IsGameSir && !Seen.IsGeneric && Models.IsG7Pro(Seen.Pid) ? GamepadView.RearNames : rear.Keys.ToArray(); } }

        ICollection<string> RearDown(ICollection<string> signals) { return signals.Count == 0 ? None : rear.Where(r => signals.Contains(r.Value)).Select(r => r.Key).ToArray(); }
        static readonly string[] None = new string[0];
    }
}
