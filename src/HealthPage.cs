using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MoreBetter
{
    // Where a stick rests, day after day.
    class RestLine : FrameworkElement
    {
        const double Foot = 5, Head = 14, Side = 6, Lowest = 10;
        List<LifeDay> days = new List<LifeDay>();
        bool right;
        int over = -1;
        // The day under the mouse, or null.
        public event Action<LifeDay> Pointed;

        public RestLine() { Height = 74; Cursor = Cursors.Cross; }

        public void Show(List<LifeDay> days, bool right)
        {
            this.days = days;
            this.right = right;
            over = -1;
            InvalidateVisual();
        }

        double Top { get { return Math.Max(Lowest, Math.Ceiling(days.Max(d => d.Rest(right)) / 5) * 5); } }

        Point At(LifeDay d)
        {
            double span = (days[days.Count - 1].Day - days[0].Day).TotalDays, x = span <= 0 ? 1 : (d.Day - days[0].Day).TotalDays / span;
            return new Point(Side + x * (ActualWidth - 2 * Side), ActualHeight - Foot - d.Rest(right) / Top * (ActualHeight - Foot - Head));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (days.Count == 0) return;
            double x = e.GetPosition(this).X;
            Point(Enumerable.Range(0, days.Count).OrderBy(i => Math.Abs(At(days[i]).X - x)).First());
        }
        protected override void OnMouseLeave(MouseEventArgs e) { Point(-1); }

        internal void Point(int day)
        {
            if (day == over) return;
            over = day;
            InvalidateVisual();
            if (Pointed != null) Pointed(over < 0 ? null : days[over]);
        }

        static void Dot(DrawingContext dc, Point at)
        {
            dc.DrawEllipse(Ui.Brush("Surface"), null, at, 6, 6);
            dc.DrawEllipse(Ui.Brush("Accent"), null, at, 4, 4);
        }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); // the mouse is felt everywhere
            if (days.Count == 0 || ActualWidth < 40) return;
            foreach (double y in new[] { Head, ActualHeight - Foot }) dc.DrawLine(Ui.Pen("Line", 1), new Point(0, y), new Point(ActualWidth, y));
            dc.DrawText(Ui.Text(L.T("{0}%", Top), 10.5, Ui.Brush("Muted"), false), new Point(0, -1));
            var line = new StreamGeometry();
            using (var g = line.Open())
            {
                g.BeginFigure(At(days[0]), false, false);
                g.PolyLineTo(days.Skip(1).Select(At).ToList(), true, true);
            }
            line.Freeze();
            var pen = new Pen(Ui.Brush("Accent"), 2) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            dc.DrawGeometry(null, pen, line);
            var at = At(days[over < 0 ? days.Count - 1 : over]);
            if (over >= 0) dc.DrawLine(Ui.Pen("LineStrong", 1), new Point(at.X, Head), new Point(at.X, ActualHeight - Foot));
            Dot(dc, at);
        }
    }

    // What the hands did to the controller over the months, and what it changed.
    public partial class MainWindow
    {
        const double HealthSaveMs = 60000, HealthShowMs = 1000;
        const int FewButtons = 6, EnoughPresses = 300, FilterMs = 20, LongDays = 14;
        List<PadLife> lives;
        bool healthChanged, allButtons;
        double nextHealthSave, nextHealth;
        string shownHealth = "";
        readonly RestLine[] restLines = { new RestLine(), new RestLine() };
        readonly TextBlock[] restName = new TextBlock[2], restNow = new TextBlock[2], restTold = new TextBlock[2];
        readonly string[] restText = { "", "" };

        string HealthPath { get { return Path.Combine(services.Folder, "health.json"); } }
        internal List<PadLife> Lives { get { return lives; } }

        void BuildHealth()
        {
            try { lives = PadLife.Load(HealthPath); }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; lives = new List<PadLife>(); }
            Get<Button>("ResetHealth").Click += (o, e) => ResetHealth();
            Get<Button>("AllButtons").Click += (o, e) => { allButtons = !allButtons; ShowHealth(true); };
            var box = Get<StackPanel>("HealthRests");
            for (int i = 0; i < 2; i++)
            {
                int side = i;
                var head = new DockPanel { Margin = new Thickness(0, i == 0 ? 8 : 14, 0, 2) };
                restNow[i] = new TextBlock { FontWeight = FontWeights.SemiBold };
                DockPanel.SetDock(restNow[i], Dock.Right);
                head.Children.Add(restNow[i]);
                head.Children.Add(restName[i] = new TextBlock());
                restTold[i] = new TextBlock { Style = Ui.Res<Style>("Help"), Margin = new Thickness(0, 2, 0, 0) };
                box.Children.Add(head);
                box.Children.Add(restLines[i]);
                box.Children.Add(restTold[i]);
                restLines[i].Pointed += d => restTold[side].Text = d == null ? restText[side] : L.T("{0} on {1}", L.T("{0}%", Math.Round(d.Rest(side == 1))), DayText(d.Day));
            }
        }

        static string DayText(DateTime day) { return day.ToString("d", L.Culture); }

        PadLife LifeOf(Seat s) { return s == null || s.Pad.IsUnseen ? null : PadLife.For(lives, s.Pad, s.Units); }

        // Every 400 ms.
        void WatchHealth(double now)
        {
            foreach (var s in seats.Where(x => x.Host != null && !x.Pad.IsUnseen)) Collect(s);
            if (healthChanged && now >= nextHealthSave) { nextHealthSave = now + HealthSaveMs; SaveHealth(); }
            if (pages[4].IsVisible && now >= nextHealth) { nextHealth = now + HealthShowMs; ShowHealth(false); }
        }

        void Collect(Seat s)
        {
            var meter = s.Host.Meter;
            var known = Taught(s);
            if (Models.IsG7Pro(s.Pad.Pid)) known = Complete(known);
            if (known.Count != meter.Rear.Count || known.Any(k => !meter.Rear.ContainsKey(k.Value) || meter.Rear[k.Value] != k.Key)) meter.Rear = known.GroupBy(k => k.Value).ToDictionary(g => g.Key, g => g.First().Key);
            var t = meter.Take();
            if (t == null) return;
            LifeOf(s).Add(t, DateTime.Now);
            healthChanged = true;
        }

        void SaveHealth()
        {
            if (!healthChanged) return;
            healthChanged = false;
            try { PadLife.Save(HealthPath, lives); }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; healthChanged = true; }
        }

        void ResetHealth()
        {
            var life = LifeOf(chosen);
            if (life == null) return;
            int at = lives.IndexOf(life);
            lives.Remove(life);
            healthChanged = true;
            ShowHealth(true);
            Toast(L.T("Counting starts again from zero."), L.T("Cancel"), () =>
            {
                lives.RemoveAll(l => l.Model == life.Model && l.Unit == life.Unit);
                lives.Insert(Math.Min(at, lives.Count), life);
                healthChanged = true;
                ShowHealth(true);
            });
        }

        static string PlayText(double minutes) { return minutes < 60 ? L.T("{0} min", Math.Round(minutes)) : L.T("{0} h", Math.Round(minutes / 60).ToString("N0", L.Culture)); }
        static string ButtonText(string name) { Btn b; return Enum.TryParse(name, out b) && Enum.IsDefined(typeof(Btn), b) ? Labels.Short(b) : name; }

        void ShowHealth(bool again)
        {
            var life = LifeOf(chosen);
            bool any = life != null && life.Since != "";
            var key = L.Language + config.Theme + config.Accent + config.Background + (chosen == null ? "" : NameOf(chosen) + Labels.HeldShape + Labels.HeldDualSense) + Several + (life == null ? "" : life.Total() + "/" + Math.Round(life.Minutes) + "/" + life.Days.Sum(d => d.LeftSeen + d.RightSeen) + "/" + life.Since)
                + config.Profile.Debounce + (chosen == null ? "" : string.Join("", chosen.Wear.Select(w => w == null ? "-" : w.Off.ToString()))) + allButtons;
            if (key == shownHealth && !again) return;
            shownHealth = key;
            Get<TextBlock>("HealthTitle").Text = Several && chosen != null ? L.T("Health: {0}", NameOf(chosen)) : L.T("Health of the controller");
            Get<FrameworkElement>("HealthCard").Visibility = chosen != null && chosen.Pad.IsUnseen ? Visibility.Collapsed : Visibility.Visible;
            Get<FrameworkElement>("HealthBody").Visibility = Get<FrameworkElement>("ResetHealth").Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            Get<TextBlock>("HealthHelp").Text = any ? L.T("Counted while the tool runs, and kept on this PC only.") : L.T("Start the tool and play: it counts the presses of each button and watches where the sticks rest, to see the controller wear out over the months.");
            if (!any) return;
            Get<TextBlock>("HealthPresses").Text = life.Total().ToString("N0", L.Culture);
            Get<TextBlock>("HealthHours").Text = PlayText(life.Minutes);
            DateTime since;
            Get<TextBlock>("HealthSince").Text = DateTime.TryParseExact(life.Since, PadLife.DayForm, CultureInfo.InvariantCulture, DateTimeStyles.None, out since) ? DayText(since) : "";
            ShowNotes(life);
            ShowBars(life);
            for (int i = 0; i < 2; i++) ShowRest(life, i == 1);
        }

        void ShowNotes(PadLife life)
        {
            var box = Get<StackPanel>("HealthNotes");
            box.Children.Clear();
            foreach (var name in life.Worn().Take(3))
            {
                var text = L.T("{0} sometimes presses twice for one press ({1} times): its contact is worn.", ButtonText(name), life.Doubles[name].ToString("N0", L.Culture));
                if (config.Profile.Debounce > 0) box.Children.Add(Note(text + " " + L.T("The filter for worn buttons is on."), true, null, null));
                else box.Children.Add(Note(text, false, L.T("Filter it"), FilterWorn));
            }
            for (int i = 0; i < 2; i++)
            {
                var days = life.Rests(i == 1);
                if (days.Count == 0 || days.Last().Rest(i == 1) < PadLife.FarRest) continue;
                var wear = chosen.Wear[i];
                var far = L.T("{0}%", Math.Round(days.Last().Rest(i == 1)));
                var text = i == 0 ? L.T("The left stick rests {0} away from the middle.", far) : L.T("The right stick rests {0} away from the middle.", far);
                if (wear != null && !wear.Off) box.Children.Add(Note(text + " " + L.T("The tool corrects it."), true, null, null));
                else box.Children.Add(Note(text, false, L.T("Correct it"), () => { tabs[1].IsChecked = true; FindDrift(); }));
            }
            if (box.Children.Count == 0) box.Children.Add(Note(life.Total() < EnoughPresses ? L.T("Too early to say anything: play a little more.") : L.T("In good shape: no button presses twice, and the sticks rest in the middle."), true, null, null));
        }

        static FrameworkElement Note(string text, bool fine, string act, Action click)
        {
            var row = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
            var icon = Ui.Icon(fine ? "\uE73E" : "\uE7BA", fine ? "Muted" : "Amber");
            icon.Margin = new Thickness(0, 0, 10, 0);
            icon.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(icon);
            if (act != null)
            {
                var b = new Button { Style = Ui.Res<Style>("Button"), Content = act, Margin = new Thickness(16, -4, 0, -4), VerticalAlignment = VerticalAlignment.Center };
                b.Click += (o, e) => click();
                DockPanel.SetDock(b, Dock.Right);
                row.Children.Add(b);
            }
            row.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
            return row;
        }

        void FilterWorn()
        {
            config.Profile.Debounce = FilterMs;
            OpenProfile();
            Tuned();
            ShowHealth(true);
            Toast(L.T("Filter on for the profile “{0}”. Its strength is in the Triggers tab.", config.Profile.Name));
        }

        void ShowBars(PadLife life)
        {
            var box = Get<StackPanel>("HealthBars");
            box.Children.Clear();
            var all = life.Presses.OrderByDescending(p => p.Value).ToList();
            var worn = life.Worn();
            int most = all.Count == 0 ? 1 : all[0].Value, total = Math.Max(1, life.Total());
            foreach (var p in allButtons ? all : all.Take(FewButtons))
            {
                double part = p.Value / (double)most;
                var row = new DockPanel { Height = 24, Background = Brushes.Transparent };
                row.Children.Add(new TextBlock { Text = ButtonText(p.Key), Width = 74, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                var line = new Grid { Margin = new Thickness(0, 0, 76, 0) };
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(part, GridUnitType.Star), MinWidth = 2 });
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - part, GridUnitType.Star) });
                line.Children.Add(new Border { Height = 10, CornerRadius = new CornerRadius(0, 4, 4, 0), Background = Ui.Brush("Accent"), VerticalAlignment = VerticalAlignment.Center });
                var end = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(8, 0, -76, 0) };
                Grid.SetColumn(end, 1);
                end.Children.Add(new TextBlock { Text = p.Value.ToString("N0", L.Culture), FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center });
                if (worn.Contains(p.Key)) { var sign = Ui.Icon("\uE7BA", "Amber", 12); sign.Margin = new Thickness(7, 0, 0, 0); sign.VerticalAlignment = VerticalAlignment.Center; end.Children.Add(sign); }
                line.Children.Add(end);
                row.Children.Add(line);
                int twice;
                life.Doubles.TryGetValue(p.Key, out twice);
                Btn b;
                row.ToolTip = (Enum.TryParse(p.Key, out b) ? Labels.Long(b) : p.Key) + "\n" + L.T("{0} presses, {1} of all of them", p.Value.ToString("N0", L.Culture), L.T("{0}%", Math.Round(100.0 * p.Value / total))) + (twice > 0 ? "\n" + L.T("Pressed twice for one press: {0}", twice.ToString("N0", L.Culture)) : "");
                AutomationProperties.SetName(row, ButtonText(p.Key) + " " + p.Value);
                box.Children.Add(row);
            }
            var more = Get<Button>("AllButtons");
            more.Visibility = all.Count > FewButtons ? Visibility.Visible : Visibility.Collapsed;
            more.Content = allButtons ? L.T("Fewer buttons") : L.T("All the buttons");
        }

        void ShowRest(PadLife life, bool right)
        {
            int i = right ? 1 : 0;
            var days = life.Rests(right);
            bool line = days.Count > 1;
            restLines[i].Visibility = line ? Visibility.Visible : Visibility.Collapsed;
            restNow[i].Text = days.Count == 0 ? "-" : L.T("{0}%", Math.Round(days.Last().Rest(right)));
            if (days.Count == 0) restText[i] = L.T("Not seen at rest yet: push it, then let it go for a few seconds.");
            else if (!line) restText[i] = L.T("One point for each day of play: the line starts with the next one.");
            else restText[i] = (days.Last().Day - days[0].Day).TotalDays < LongDays ? L.T("Measured on {0} days.", days.Count) : L.T("It was {0} on {1}.", L.T("{0}%", Math.Round(days[0].Rest(right))), DayText(days[0].Day));
            restName[i].Text = right ? L.T("Right stick") : L.T("Left stick");
            restTold[i].Text = restText[i];
            if (line) restLines[i].Show(days, right);
            AutomationProperties.SetName(restLines[i], restName[i].Text + ": " + restNow[i].Text + ". " + restText[i]);
        }
    }
}
