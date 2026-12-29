using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace MoreBetter
{
    // Something of the tool that can be looked for.
    sealed class Place
    {
        public string Title = "", Where = "", Words = "", Help = "";
        public Action Go;
        string[] title, words, help, where;

        // 0 when one of the words asked is nowhere.
        public double Score(string[] asked)
        {
            if (title == null) { title = Lookup.Cut(Title); words = Lookup.Cut(Words); help = Lookup.Cut(Help); where = Lookup.Cut(Where); }
            double all = 0;
            foreach (var a in asked)
            {
                double best = Math.Max(Math.Max(Best(a, title, 100, 80, 50, 35), Best(a, words, 60, 48, 0, 22)), Math.Max(Best(a, where, 20, 15, 0, 0), Best(a, help, 14, 12, 0, 0)));
                if (best <= 0) return 0;
                all += best;
            }
            return Math.Max(.1, all / Math.Max(1, asked.Length) - Math.Min(9, title.Length));
        }

        static double Best(string asked, string[] of, double whole, double start, double inside, double near)
        {
            double best = 0;
            foreach (var w in of)
            {
                if (w == asked) return whole;
                if (w.StartsWith(asked, StringComparison.Ordinal)) best = Math.Max(best, start);
                else if (inside > 0 && asked.Length >= 4 && w.Contains(asked)) best = Math.Max(best, inside);
                else if (near > 0 && asked.Length >= 4 && Lookup.Near(asked, w)) best = Math.Max(best, near);
            }
            return best;
        }
    }

    static class Lookup
    {
        // Small letters without accents, word by word.
        public static string[] Cut(string text)
        {
            var b = new StringBuilder();
            foreach (var c in (text ?? "").Normalize(NormalizationForm.FormD))
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) b.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
            return b.ToString().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Distinct().ToArray();
        }

        // One letter wrong, missing, added or swapped. Two in a long word.
        public static bool Near(string a, string b)
        {
            int most = a.Length >= 8 ? 2 : 1;
            if (Math.Abs(a.Length - b.Length) > most) return false;
            var rows = new int[a.Length + 1, b.Length + 1];
            for (int i = 0; i <= a.Length; i++) rows[i, 0] = i;
            for (int j = 0; j <= b.Length; j++) rows[0, j] = j;
            for (int i = 1; i <= a.Length; i++)
                for (int j = 1; j <= b.Length; j++)
                {
                    rows[i, j] = Math.Min(Math.Min(rows[i - 1, j], rows[i, j - 1]) + 1, rows[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
                    if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) rows[i, j] = Math.Min(rows[i, j], rows[i - 2, j - 2] + 1);
                }
            return rows[a.Length, b.Length] <= most;
        }

        public static List<Place> Find(IEnumerable<Place> all, string text, int most)
        {
            var asked = Cut(text);
            if (asked.Length == 0) return new List<Place>();
            return all.Select((p, i) => new { p, i, Score = p.Score(asked) }).Where(x => x.Score > 0).OrderByDescending(x => x.Score).ThenBy(x => x.i).Select(x => x.p).Take(most).ToList();
        }

        // Other words for the same thing. They are translated like any other text.
        internal static readonly string[] Same =
        {
            "Dead zone", "drift, stick that moves by itself, drifting, deadzone",
            "Stick drift", "drifting, moves by itself, calibration, worn stick",
            "Response", "sensitivity, curve, aim",
            "Vibration", "rumble, shake, motors, force",
            "Gyroscope", "gyro, aim by moving, tilt, motion",
            "Response time", "latency, delay, lag, input lag, ms, polling rate, hidusbf, faster",
            "Phone as a controller", "mobile, smartphone, Android, iPhone, QR code, Wi-Fi, mouse, keyboard",
            "The phone as a mouse and a keyboard", "touchpad, type, pointer, remote, mobile, smartphone",
            "Language", "French, English, Spanish, German, Italian, Portuguese, translation",
            "Colours", "theme, dark, light, appearance, look",
            "Start with Windows", "boot, startup, launch",
            "Over the game", "overlay, stream, OBS, on screen display",
            "Your settings", "backup, restore, save, export, copy",
            "Light of the controller", "LED, lightbar, colour, logo",
            "Rear buttons", "paddles, back buttons, L4, R4, remappable",
            "Drivers", "ViGEmBus, HidHide, install, missing",
            "Controller seen by games", "PS4, PS5, DualShock, DualSense, Xbox 360, emulation",
            "Two controllers, one player", "together, help someone play, copilot",
            "Test the controller", "check the buttons, circle of the sticks, broken button",
            "Completely hidden", "double, twice, doubled inputs, hide",
            "Buttons, keyboard and mouse", "keys, clicks, pointer",
            "Turbo", "rapid fire, repeat, spam, autofire",
            "Macro", "combo, sequence, record",
            "Recoil", "weapon, shoot, spray, pull down",
            "Other button", "remap, swap, change a button, keyboard key, mouse",
            "Radial menu", "wheel, weapons, choices",
            "Long press", "hold",
            "Double press", "twice, double click",
            "Another profile while I hold it", "layer, shift",
            "Why isn't it working?", "problem, bug, broken, help, nothing happens, ticket, repair",
            "Library of profiles", "download, community, share, ready-made, game, preset, Minecraft, Sims"
        };

        public static string WordsFor(string title)
        {
            for (int i = 0; i < Same.Length; i += 2) if (title == L.T(Same[i])) return L.T(Same[i + 1]);
            return "";
        }
    }

    // A frame around what was looked for, that goes away by itself.
    sealed class GlowFrame : Adorner
    {
        const double Out = 6, Round = 10;
        public GlowFrame(UIElement on) : base(on) { IsHitTestVisible = false; }

        protected override void OnRender(DrawingContext dc)
        {
            var r = new Rect(AdornedElement.RenderSize);
            r.Inflate(Out, Out);
            dc.DrawRoundedRectangle(null, Ui.Pen("Accent", 2), r, Round, Round);
        }

        public static void Around(FrameworkElement x)
        {
            var layer = AdornerLayer.GetAdornerLayer(x);
            if (layer == null) return;
            var frame = new GlowFrame(x);
            layer.Add(frame);
            var fade = new DoubleAnimationUsingKeyFrames();
            fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, TimeSpan.Zero));
            fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, TimeSpan.FromMilliseconds(1500)));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, TimeSpan.FromMilliseconds(2100)));
            fade.Completed += (s, e) => layer.Remove(frame);
            frame.BeginAnimation(UIElement.OpacityProperty, fade);
        }
    }

    public partial class MainWindow
    {
        const int MostFound = 7;
        FrameworkElement searchPanel;
        TextBox searchBox;
        StackPanel foundList;
        List<Place> places = new List<Place>(), hits = new List<Place>();
        int foundAt;

        internal bool SearchOpen { get { return searchPanel != null && searchPanel.Visibility == Visibility.Visible; } }
        internal List<Place> Places { get { return places; } }
        internal List<Place> Hits { get { return hits; } }

        void BuildSearch()
        {
            searchPanel = Get<FrameworkElement>("SearchPanel");
            searchBox = Get<TextBox>("SearchBox");
            foundList = Get<StackPanel>("FoundList");
            Get<Button>("SearchHere").Click += (s, e) => OpenSearch();
            searchBox.TextChanged += (s, e) => ShowFound();
            searchPanel.MouseLeftButtonDown += (s, e) => { if (e.OriginalSource == searchPanel) CloseSearch(); };
        }

        internal void OpenSearch()
        {
            if (EditorOpen || CodeOpen) return;
            HideToast();
            places = GatherPlaces();
            searchPanel.Visibility = Visibility.Visible;
            searchBox.Text = "";
            ShowFound();
            searchBox.Focus();
            Motion.Enter(Get<FrameworkElement>("SearchCard"), 0, -10, 180);
        }

        void CloseSearch()
        {
            if (!SearchOpen) return;
            searchPanel.Visibility = Visibility.Collapsed;
            Keyboard.ClearFocus();
        }

        // Up, down and Enter, while the box keeps the keyboard.
        bool SearchKey(KeyEventArgs e)
        {
            if (!SearchOpen) return false;
            if (e.Key == Key.Escape) CloseSearch();
            else if (e.Key == Key.Down || e.Key == Key.Up) { if (hits.Count > 0) { foundAt = (foundAt + (e.Key == Key.Down ? 1 : hits.Count - 1)) % hits.Count; MarkFound(); } }
            else if (e.Key == Key.Enter) { if (hits.Count > 0) GoTo(hits[foundAt]); }
            else return false;
            return true;
        }

        internal void GoTo(Place p)
        {
            CloseSearch();
            p.Go();
        }

        static readonly string[] Usual = { "Why isn't it working?", "Turbo", "Dead zone", "Vibration", "Phone as a controller", "Response time", "Over the game" };

        void ShowFound()
        {
            var text = searchBox.Text;
            hits = Lookup.Cut(text).Length == 0 ? Usual.Select(u => places.FirstOrDefault(p => p.Title == L.T(u))).Where(p => p != null).ToList() : Lookup.Find(places, text, MostFound);
            foundAt = 0;
            foundList.Children.Clear();
            foreach (var place in hits)
            {
                var p = place;
                var row = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 8, 12, 8), Cursor = Cursors.Hand, Background = Brushes.Transparent };
                var line = new DockPanel();
                var where = new TextBlock { Text = p.Where, Style = Ui.Res<Style>("Help"), TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 240, Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(where, Dock.Right);
                line.Children.Add(where);
                line.Children.Add(new TextBlock { Text = p.Title, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
                row.Child = line;
                AutomationProperties.SetName(row, p.Title + ", " + p.Where);
                row.MouseEnter += (s, e) => { foundAt = foundList.Children.IndexOf(row); MarkFound(); };
                row.MouseLeftButtonUp += (s, e) => GoTo(p);
                foundList.Children.Add(row);
            }
            var none = Get<TextBlock>("NothingFound");
            none.Visibility = hits.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            MarkFound();
        }

        void MarkFound()
        {
            for (int i = 0; i < foundList.Children.Count; i++) ((Border)foundList.Children[i]).Background = i == foundAt ? Ui.Brush("Line") : Brushes.Transparent;
        }

        // Everything that is written in the pages, as it is written now.
        List<Place> GatherPlaces()
        {
            var all = new List<Place>();
            for (int i = 0; i < pages.Length; i++) { int page = i; Walk(pages[i], (string)tabs[i].Content, x => ShowPlace(page, x), all); }
            Walk(side, "", x => ShowPlace(-1, x), all);
            Action<string, Action> add = (title, go) => all.Add(new Place { Title = L.T(title), Where = L.T("New rule"), Go = go });
            foreach (var kind in new[] { new[] { "Turbo", "ModeTurbo" }, new[] { "Macro", "ModeMacro" }, new[] { "Recoil", "ModeRecoil" }, new[] { "Other button", "ModeRemap" }, new[] { "Radial menu", "ModeWheel" }, new[] { "Long press", "GestureLong" }, new[] { "Double press", "GestureDouble" }, new[] { "Another profile while I hold it", "ModeAction" }, new[] { "Take a picture of the game", "ModeAction" }, new[] { "Start a program", "ModeAction" } })
            {
                var name = kind[1];
                add(kind[0], () => { NewRule(); Point((FrameworkElement)editor.Root.FindName(name)); });
            }
            all.Add(new Place { Title = L.T("Why isn't it working?"), Go = OpenDoctor });
            if (chosen != null && chosen.Pad.IsGeneric) all.Add(new Place { Title = L.T("Show its buttons"), Where = NameOf(chosen), Go = () => OpenTeach(chosen) });
            all.Add(new Place { Title = L.T("Library of profiles"), Where = L.T("Profiles"), Go = () => { var opened = OpenLibrary(); } });
            foreach (var rule in Rules) { var r = rule; all.Add(new Place { Title = Labels.Source(r) + " \u2192 " + Labels.Action(r, true), Where = L.T("Rules"), Go = () => { Home(); Edit(r); } }); }
            foreach (var profile in config.Profiles) { var p = profile; all.Add(new Place { Title = p.Name, Where = L.T("Profiles"), Go = () => { if (config.Profile != p) SwitchProfile(p, null); } }); }
            foreach (var p in all) p.Words += " " + Lookup.WordsFor(p.Title);
            return all.GroupBy(p => p.Title + "|" + p.Where).Select(g => g.First()).ToList();
        }

        // Back to the tabs, whatever page is open above them.
        void Home() { LeaveGuides(); LeaveKeys(); LeaveTest(); LeaveTeach(); LeaveDoctor(); LeaveLibrary(); }

        void ShowPlace(int page, FrameworkElement x)
        {
            Home();
            if (page >= 0) tabs[page].IsChecked = true;
            else if (side.Visibility != Visibility.Visible) tabs[1].IsChecked = true;
            Point(x);
        }

        // Unfolds what hides it, scrolls to it and shows it for a moment.
        void Point(FrameworkElement x)
        {
            for (var up = x; up != null; up = LogicalTreeHelper.GetParent(up) as FrameworkElement)
                if (up.Name == "MoreRow" && up.Visibility != Visibility.Visible)
                {
                    var more = up.FindName("More") as Button;
                    if (more != null) more.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!x.IsVisible) return;
                ScrollViewer view = null;
                for (DependencyObject up = x; up != null && view == null; up = VisualTreeHelper.GetParent(up)) view = up as ScrollViewer;
                if (view != null)
                {
                    double at = x.TransformToAncestor(view).Transform(new Point()).Y;
                    if (at < 20 || at + Math.Min(x.ActualHeight, view.ViewportHeight * .5) > view.ViewportHeight - 40) view.ScrollToVerticalOffset(Math.Max(0, view.VerticalOffset + at - view.ViewportHeight * .25));
                }
                GlowFrame.Around(x);
            }), DispatcherPriority.Loaded);
        }

        static string AllText(FrameworkElement x)
        {
            return string.Join(" ", LogicalTreeHelper.GetChildren(x).OfType<FrameworkElement>().Select(c => c is TextBlock ? ((TextBlock)c).Text : AllText(c)).Where(t => t.Length > 0));
        }

        static IEnumerable<TextBlock> Texts(FrameworkElement x)
        {
            foreach (var c in LogicalTreeHelper.GetChildren(x).OfType<FrameworkElement>())
                if (c is TextBlock) yield return (TextBlock)c; else foreach (var t in Texts(c)) yield return t;
        }

        // Cards first, then the settings inside them.
        void Walk(FrameworkElement x, string tab, Action<FrameworkElement> go, List<Place> all, string card = "")
        {
            Style isCard = Ui.Res<Style>("Card"), isTitle = Ui.Res<Style>("H2"), isHelp = Ui.Res<Style>("Help");
            foreach (var c in LogicalTreeHelper.GetChildren(x).OfType<FrameworkElement>())
            {
                if (c.Visibility != Visibility.Visible && c.Name != "MoreRow" || c == ruleList || c == profileList || c == map || c.Name == "PadRows" || c.Name == "FindOut" || c.Name == "More") continue;
                var target = c;
                var inside = card;
                var where = string.Join(", ", new[] { tab, card }.Where(w => w.Length > 0).Distinct());
                var help = c.ToolTip as string ?? "";
                Action<string, string> note = (title, more) => { if (title.Count(char.IsLetter) > 2 && title != card) all.Add(new Place { Title = title, Where = where, Help = more, Go = () => go(target) }); };
                if (c is TextBlock)
                {
                    var t = (TextBlock)c;
                    // What has a name changes with what it shows: numbers, states.
                    if (t.Style == isTitle || t.Style != isHelp && t.Style != Ui.Res<Style>("Icon") && t.Name.Length == 0) { target = t.Parent as Panel ?? c; note(t.Text, help); }
                    continue;
                }
                if (c is Border && c.Style == isCard)
                {
                    var title = Texts(c).FirstOrDefault(t => t.Style == isTitle && t.Text.Length > 0 && t.Visibility == Visibility.Visible);
                    if (title != null) { note(title.Text, AllText(c)); inside = title.Text; }
                }
                else if (c is ContentControl && (c is CheckBox || c is RadioButton || c is Button))
                {
                    var content = ((ContentControl)c).Content;
                    var first = content as FrameworkElement;
                    if (content is string) note((string)content, help);
                    else if (first != null && !(c is Button)) note(Texts(first).Select(t => t.Text).FirstOrDefault() ?? "", AllText(first) + " " + help);
                    continue;
                }
                else if (AutomationProperties.GetName(c).Length > 0) { note(AutomationProperties.GetName(c), help); continue; }
                Walk(c, tab, go, all, inside);
            }
        }
    }
}
