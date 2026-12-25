using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace MoreBetter
{
    static class Ui
    {
        public static Application Start()
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            app.Resources.MergedDictionaries.Add(Palette.Brushes());
            Palette.Apply(null, null);
            app.Resources.MergedDictionaries.Add((ResourceDictionary)Load("Theme.xaml"));
            ToolTipService.InitialShowDelayProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(500));
            ToolTipService.BetweenShowDelayProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(400));
            return app;
        }

        public static object Load(string name)
        {
            // The assembly name follows the file name given to build.cmd.
            var self = typeof(Ui).Assembly;
            object page;
            using (var s = new System.IO.StreamReader(self.GetManifestResourceStream(name)))
                page = XamlReader.Parse(s.ReadToEnd().Replace("assembly=MoreBetter", "assembly=" + self.GetName().Name));
            if (page is FrameworkElement) L.Learn((FrameworkElement)page);
            return page;
        }

        public static T Res<T>(string key) { return (T)Application.Current.Resources[key]; }
        public static Brush Brush(string key) { return Res<Brush>(key); }

        static readonly string[] Face = { "FaceA", "FaceB", "FaceX", "FaceY" }, PlayStationFace = { "FaceX", "FaceB", "Pink", "FaceA" };
        public static Brush Neutral { get { return Brush("Neutral"); } }

        public static string TintName(Btn b, bool playStation) { return b <= Btn.Y ? (playStation ? PlayStationFace : Face)[(int)b] : "Neutral"; }
        static Brush Tint(Btn b, bool playStation) { return Brush(TintName(b, playStation)); }
        public static Brush Tint(Btn b) { return Tint(b, Labels.HeldPlayStation); }
        // Colour on the controller seen by the game.
        public static Brush SentTint(Btn b) { return Tint(b, Labels.PlayStation); }

        public static TextBlock Icon(string glyph, string brush = "Muted", double size = 14)
        {
            return new TextBlock { Style = Res<Style>("Icon"), Text = glyph, FontSize = size, Foreground = Brush(brush) };
        }

        public static Button IconButton(string glyph, string help, Action click)
        {
            var b = new Button { Style = Res<Style>("IconButton"), Tag = glyph, ToolTip = help };
            AutomationProperties.SetName(b, help);
            b.Click += (s, e) => click();
            return b;
        }

        // For a button that opens a menu.
        public static FrameworkElement WithArrow(string text)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new TextBlock { Text = text, MaxWidth = 260, TextTrimming = TextTrimming.CharacterEllipsis });
            var arrow = Icon("\uE70D", "Muted", 10);
            arrow.Margin = new Thickness(9, 2, 0, 0);
            row.Children.Add(arrow);
            return row;
        }

        public static Border Chip(string text, Brush color)
        {
            return new Border
            {
                Background = Brush("Raised"), BorderBrush = Brush("LineStrong"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(7),
                MinWidth = 30, Height = 28, Padding = new Thickness(9, 0, 9, 0), Margin = new Thickness(0, 2, 6, 2),
                Child = new TextBlock { Text = text, Foreground = color, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center }
            };
        }

        public static void AddChips(Panel panel, IEnumerable<Btn> buttons)
        {
            foreach (var b in buttons) panel.Children.Add(Chip(Labels.Sent(b), SentTint(b)));
        }

        public static void AddChips(Panel panel, Step step)
        {
            AddChips(panel, step.Buttons);
            AddStick(panel, "LS", step.Left);
            AddStick(panel, "RS", step.Right);
        }

        static void AddStick(Panel panel, string name, StickAt at)
        {
            if (at.AtRest) return;
            var chip = Chip(name, Neutral);
            var words = (TextBlock)chip.Child;
            chip.Child = null;
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            row.Children.Add(words);
            row.Children.Add(new StickPad { Small = true, At = at, Width = 18, Height = 18, Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(new TextBlock { Text = L.T("{0}%", at.Tilt), Foreground = Brush("Muted"), Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            chip.Child = row;
            chip.ToolTip = Labels.Push(at);
            panel.Children.Add(chip);
        }

        static readonly Dictionary<Tuple<string, double, Brush, bool>, FormattedText> texts = new Dictionary<Tuple<string, double, Brush, bool>, FormattedText>();

        // Measuring text is slow, so each one is kept.
        public static FormattedText Text(string s, double size, Brush brush, bool bold = true)
        {
            var key = Tuple.Create(s, size, brush, bold);
            FormattedText t;
            if (texts.TryGetValue(key, out t)) return t;
            if (texts.Count > 400) texts.Clear();
            return texts[key] = Measure(s, size, brush, bold);
        }

        static readonly Dictionary<Tuple<string, double, bool>, Pen> pens = new Dictionary<Tuple<string, double, bool>, Pen>();
        public static Pen Pen(string brush, double width, bool dashed = false)
        {
            var key = Tuple.Create(brush, width, dashed);
            Pen p;
            if (pens.TryGetValue(key, out p)) return p;
            p = pens[key] = new Pen(Brush(brush), width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            if (dashed) p.DashStyle = new DashStyle(new double[] { 2, 3 }, 0);
            return p;
        }

        static FormattedText Measure(string s, double size, Brush brush, bool bold)
        {
            var face = new Typeface(Res<FontFamily>("Sans"), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal);
#pragma warning disable 618
            return new FormattedText(s, L.Culture, FlowDirection.LeftToRight, face, size, brush);
#pragma warning restore 618
        }

        public static void Centered(DrawingContext dc, FormattedText t, double x, double y)
        {
            dc.DrawText(t, new Point(x - t.Width / 2, y - t.Height / 2));
        }
    }

    public class ButtonGrid : WrapPanel, ILocalized
    {
        static readonly Btn[][] Groups =
        {
            new[] { Btn.A, Btn.B, Btn.X, Btn.Y },
            new[] { Btn.LB, Btn.RB, Btn.LT, Btn.RT },
            new[] { Btn.Up, Btn.Down, Btn.Left, Btn.Right },
            new[] { Btn.L3, Btn.R3 },
            new[] { Btn.View, Btn.Menu, Btn.Guide, Btn.Touchpad },
            new[] { Btn.LUp, Btn.LDown, Btn.LLeft, Btn.LRight },
            new[] { Btn.RUp, Btn.RDown, Btn.RLeft, Btn.RRight }
        };
        // Can only trigger a rule.
        static readonly Btn[][] Extras =
        {
            new[] { Btn.LTFull, Btn.RTFull, Btn.LRing, Btn.RRing },
            new[] { Btn.TouchLeft, Btn.TouchRight, Btn.TouchTop, Btn.TouchTwo },
            new[] { Btn.SwipeUp, Btn.SwipeDown, Btn.SwipeLeft, Btn.SwipeRight },
            new[] { Btn.TiltUp, Btn.TiltDown, Btn.TiltLeft, Btn.TiltRight },
            new[] { Btn.Mute, Btn.FnLeft, Btn.FnRight, Btn.BackLeft, Btn.BackRight }
        };
        readonly Dictionary<Btn, ToggleButton> keys = new Dictionary<Btn, ToggleButton>();

        public event Action Changed;
        // Shows the names of the controller seen by the game.
        public bool ForGame { get { return forGame; } set { forGame = value; Relabel(); } }
        bool forGame;
        // For a macro, which has a better way to choose a direction.
        public bool NoSticks { set { if (noSticks == value) return; noSticks = value; ShowTouchpad(); } }
        bool noSticks;

        public ButtonGrid()
        {
            foreach (var group in Groups.Concat(Extras))
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 12, 0) };
                foreach (var b in group)
                {
                    var key = new ToggleButton();
                    key.SetResourceReference(StyleProperty, "PadKey");
                    key.Click += (s, e) => { if (Changed != null) Changed(); };
                    keys[b] = key;
                    row.Children.Add(key);
                }
                Children.Add(row);
            }
            Relabel();
        }

        void ILocalized.Localize() { Relabel(); }

        void Relabel()
        {
            foreach (var k in keys)
            {
                k.Value.Content = ForGame ? Labels.Sent(k.Key) : Labels.Short(k.Key);
                k.Value.Foreground = ForGame ? Ui.SentTint(k.Key) : Ui.Tint(k.Key);
                var about = ForGame ? Labels.LongSent(k.Key) : Labels.Long(k.Key);
                k.Value.ToolTip = about;
                AutomationProperties.SetName(k.Value, about);
            }
            ShowTouchpad();
        }

        bool Exists(Btn b)
        {
            if (b == Btn.Touchpad) return ForGame ? Labels.PlayStation : Labels.HeldPlayStation;
            if (!Pad.IsExtra(b)) return !noSticks || !StickAt.IsDirection(b);
            if (ForGame) return false;
            return b <= Btn.RRing || (b <= Btn.BackRight ? Labels.HeldDualSense : b < Btn.TiltUp ? Labels.HeldPlayStation : b < Btn.Capture ? Labels.HeldMotion : b == Btn.Capture ? Labels.HeldNintendo : Labels.HeldShape == PadShape.JoyCons);
        }

        void ShowTouchpad()
        {
            foreach (var k in keys) k.Value.Visibility = Exists(k.Key) || k.Value.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            foreach (FrameworkElement row in Children) row.Margin = new Thickness(0, 0, ((Panel)row).Children.Cast<UIElement>().Any(c => c.Visibility == Visibility.Visible) ? 12 : 0, 0);
        }

        internal List<string> ToolTips { get { return keys.Values.Select(k => (string)k.ToolTip).ToList(); } }

        public List<Btn> Selected
        {
            get { return keys.Where(k => k.Value.IsChecked == true).Select(k => k.Key).OrderBy(b => b).ToList(); }
            set { foreach (var k in keys) k.Value.IsChecked = value.Contains(k.Key); ShowTouchpad(); }
        }
    }

    public class StickView : FrameworkElement
    {
        StickSettings settings = new StickSettings();
        Point raw, sent;

        public void Show(StickSettings s, short x, short y)
        {
            var r = new Point(x / 32767.0, y / 32767.0);
            s.Apply(ref x, ref y);
            var o = new Point(x / 32767.0, y / 32767.0);
            if ((r - raw).Length < .004 && (o - sent).Length < .004) return;
            raw = r;
            sent = o;
            InvalidateVisual();
        }
        public void Change(StickSettings s) { settings = s; InvalidateVisual(); }

        protected override void OnRender(DrawingContext dc)
        {
            double r = Math.Min(ActualWidth, ActualHeight) / 2 - 4;
            if (r <= 0) return;
            var c = new Point(ActualWidth / 2, ActualHeight / 2);
            dc.DrawEllipse(Ui.Brush("Bg"), Ui.Pen("LineStrong", 1.5), c, r, r);
            dc.DrawLine(Ui.Pen("Line", 1), new Point(c.X - r, c.Y), new Point(c.X + r, c.Y));
            dc.DrawLine(Ui.Pen("Line", 1), new Point(c.X, c.Y - r), new Point(c.X, c.Y + r));
            if (settings.Outer < 100) dc.DrawEllipse(null, Ui.Pen("Muted", 1, true), c, r * settings.Outer / 100, r * settings.Outer / 100);
            if (settings.DeadZone > 0) dc.DrawEllipse(Ui.Brush("Raised"), Ui.Pen("Muted", 1, true), c, r * settings.DeadZone / 100, r * settings.DeadZone / 100);
            Func<Point, Point> at = p => { double k = Math.Max(1, new Vector(p.X, p.Y).Length); return new Point(c.X + p.X / k * r, c.Y - p.Y / k * r); };
            if (sent.X != 0 || sent.Y != 0) dc.DrawLine(Ui.Pen("Accent", 1.5), c, at(sent));
            dc.DrawEllipse(Ui.Brush("Accent"), null, at(sent), 6, 6);
            dc.DrawEllipse(null, Ui.Pen("Text", 2), at(raw), 8, 8);
        }
    }

    public class CurveView : FrameworkElement
    {
        StickSettings settings = new StickSettings();
        double tilt;

        public void Show(double newTilt)
        {
            newTilt = Math.Min(1, newTilt);
            if (Math.Abs(newTilt - tilt) < .004) return;
            tilt = newTilt;
            InvalidateVisual();
        }
        public void Change(StickSettings s) { settings = s; InvalidateVisual(); }

        // Three points to drag: dead zone and first step, response, maximum.
        const double Reach = 14;
        int hover = -1, held = -1;
        public event Action Dragged;

        double Size { get { return Math.Max(1, Math.Min(ActualWidth, ActualHeight) - 12); } }
        Point At(double x, double y) { return new Point((ActualWidth - Size) / 2 + x * Size, (ActualHeight + Size) / 2 - y * Size); }

        Point[] Grips()
        {
            double low = settings.DeadZone / 100.0, high = settings.Outer / 100.0, middle = (low + high) / 2;
            if (settings.Bent)
                return new[] { At(low, settings.AntiDead / 100.0), Bend(settings.BendX1, settings.BendY1), At(high, settings.Max / 100.0), Bend(settings.BendX2, settings.BendY2) };
            return new[] { At(low, settings.AntiDead / 100.0), At(middle, settings.Respond(middle)), At(high, settings.Max / 100.0) };
        }

        // The two points of a drawn curve live between the dead zone and the maximum.
        Point Bend(int x, int y)
        {
            double low = settings.DeadZone / 100.0, first = settings.AntiDead / 100.0;
            return At(low + (settings.Outer / 100.0 - low) * x / 100, first + (settings.Max / 100.0 - first) * y / 100);
        }

        int GripAt(Point p)
        {
            var grips = Grips();
            int best = Enumerable.Range(0, grips.Length).OrderBy(i => (grips[i] - p).Length).First();
            return (grips[best] - p).Length <= Reach ? best : -1;
        }

        internal void Drag(int grip, double x, double y)
        {
            Func<double, int> percent = v => (int)Math.Round(v * 100);
            if (grip == 0)
            {
                settings.DeadZone = percent(x);
                settings.AntiDead = y < .04 ? 0 : percent(y);
            }
            else if (grip == 2) settings.Outer = percent(x);
            else if (settings.Bent)
            {
                double low = settings.DeadZone / 100.0, first = settings.AntiDead / 100.0;
                int a = percent((x - low) / (settings.Outer / 100.0 - low)), b = percent((y - first) / (settings.Max / 100.0 - first));
                if (grip == 1) { settings.BendX1 = a; settings.BendY1 = b; } else { settings.BendX2 = a; settings.BendY2 = b; }
            }
            else
            {
                double first = settings.AntiDead / 100.0, part = Math.Max(.01, Math.Min(.99, (y - first) / (settings.Max / 100.0 - first)));
                settings.Curve = 5 * (int)Math.Round(Math.Log(Math.Log(part) / Math.Log(.5), 2) / 1.5 * 20);
            }
            settings.Repair();
            if (Dragged != null) Dragged();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var p = e.GetPosition(this);
            if (held >= 0) { var zero = At(0, 0); Drag(held, (p.X - zero.X) / Size, (zero.Y - p.Y) / Size); return; }
            int over = GripAt(p);
            if (over == hover) return;
            hover = over;
            Cursor = over == 0 || over > 0 && over != 2 && settings.Bent ? Cursors.SizeAll : over == 1 ? Cursors.SizeNS : over == 2 ? Cursors.SizeWE : null;
            InvalidateVisual();
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            held = GripAt(e.GetPosition(this));
            if (held >= 0) CaptureMouse();
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { ReleaseMouseCapture(); }
        protected override void OnLostMouseCapture(MouseEventArgs e) { held = -1; InvalidateVisual(); }
        protected override void OnMouseLeave(MouseEventArgs e) { if (held >= 0) return; hover = -1; InvalidateVisual(); }

        protected override void OnRender(DrawingContext dc)
        {
            if (Math.Min(ActualWidth, ActualHeight) <= 12) return;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); // receives the mouse everywhere
            Func<double, double, Point> at = At;
            dc.DrawRoundedRectangle(Ui.Brush("Bg"), Ui.Pen("LineStrong", 1.5), new Rect(at(0, 1), at(1, 0)), 8, 8);
            dc.DrawLine(Ui.Pen("LineStrong", 1.5, true), at(0, 0), at(1, 1));
            var curve = new StreamGeometry();
            using (var g = curve.Open())
            {
                double first = settings.DeadZone / 100.0;
                g.BeginFigure(at(0, 0), false, false);
                g.LineTo(at(first, 0), true, true);
                for (int i = 0; i <= 60; i++) { double x = first + (1 - first) * i / 60; g.LineTo(at(x, i == 0 ? settings.AntiDead / 100.0 : settings.Respond(x)), true, true); }
            }
            curve.Freeze();
            dc.DrawGeometry(null, Ui.Pen("Text", 2), curve);
            if (tilt > 0) dc.DrawEllipse(Ui.Brush("Accent"), null, at(tilt, settings.Respond(tilt)), 5, 5);
            var grips = Grips();
            if (settings.Bent) { dc.DrawLine(Ui.Pen("Muted", 1), grips[0], grips[1]); dc.DrawLine(Ui.Pen("Muted", 1), grips[2], grips[3]); }
            for (int i = 0; i < grips.Length; i++) dc.DrawEllipse(Ui.Brush(i == hover ? "Text" : "Surface"), Ui.Pen("Text", 2), grips[i], i == hover ? 6 : 4.5, i == hover ? 6 : 4.5);
        }
    }

    public class TriggerView : FrameworkElement
    {
        TriggerSettings settings = new TriggerSettings();
        byte raw, sent;
        bool on;

        public void Show(TriggerSettings s, byte level)
        {
            byte o = s.Apply(level, ref on);
            if (level == raw && o == sent) return;
            raw = level;
            sent = o;
            InvalidateVisual();
        }
        public void Change(TriggerSettings s) { settings = s; InvalidateVisual(); }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = (ActualHeight - 6) / 2;
            if (w <= 0 || h <= 0) return;
            Bar(dc, 0, h, raw, "Text");
            Bar(dc, h + 6, h, sent, "Accent");
            Action<int> mark = p => dc.DrawLine(Ui.Pen("Muted", 1.5, true), new Point(w * p / 100, 0), new Point(w * p / 100, h));
            if (settings.Start > 0) mark(settings.Start);
            if (settings.End < 100 && !settings.Instant) mark(settings.End);
        }

        void Bar(DrawingContext dc, double y, double h, byte level, string color)
        {
            var box = new Rect(0, y, ActualWidth, h);
            dc.PushClip(new RectangleGeometry(box, 6, 6));
            dc.DrawRectangle(Ui.Brush("Bg"), null, box);
            dc.DrawRectangle(Ui.Brush(color), null, new Rect(0, y, ActualWidth * level / 255, h));
            dc.Pop();
            dc.DrawRoundedRectangle(null, Ui.Pen("LineStrong", 1.5), box, 6, 6);
        }
    }

    // A small drawing of the window in the colours of a theme.
    class ThemePreview : FrameworkElement
    {
        readonly Theme theme;
        public ThemePreview(Theme t) { theme = t; }

        protected override void OnRender(DrawingContext dc)
        {
            Func<string, Brush> brush = c => new SolidColorBrush(Palette.Parse(c));
            double w = ActualWidth, h = ActualHeight;
            dc.DrawRoundedRectangle(brush(theme.Bg), new Pen(brush(theme.LineStrong), 1), new Rect(.5, .5, w - 1, h - 1), 7, 7);
            dc.DrawRoundedRectangle(brush(theme.Surface), new Pen(brush(theme.Line), 1), new Rect(8.5, 9.5, 30, h - 19), 4, 4);
            dc.DrawEllipse(brush(theme.Accent), null, new Point(23.5, h / 2), 6, 6);
            dc.DrawRoundedRectangle(brush(theme.Text), null, new Rect(47, 12, 30, 4), 2, 2);
            dc.DrawRoundedRectangle(brush(theme.Muted), null, new Rect(47, 21, 22, 3), 1.5, 1.5);
            dc.DrawRoundedRectangle(brush(theme.Accent), null, new Rect(47, h - 21, 26, 10), 4, 4);
        }
    }

    public class HueStrip : FrameworkElement
    {
        static readonly Brush soft = Rainbow(false), vivid = Rainbow(true);
        double hue = -1;
        // Pure colours, for a light.
        public bool Vivid { get; set; }
        public string Mark { get; set; }
        Brush own;
        Func<double, Color> ownColors;
        // Something else than a rainbow, from left to right.
        internal void Show(Func<double, Color> colors)
        {
            own = new LinearGradientBrush(new GradientStopCollection(Enumerable.Range(0, 13).Select(i => new GradientStop(colors(i / 12.0), i / 12.0))), 0);
            own.Freeze();
            ownColors = colors;
            InvalidateVisual();
        }
        public event Action<double> Picked;

        // Below 0: no mark, the colour comes from somewhere else.
        public double Hue { get { return hue; } set { if (hue == value) return; hue = value; InvalidateVisual(); } }

        internal Color ColorOf(double h) { return ColorOf(h, Vivid); }
        static Color ColorOf(double h, bool pure) { return pure ? Palette.FromHue(h, 1, .5) : Palette.FromHue(h); }

        static Brush Rainbow(bool pure)
        {
            var stops = new GradientStopCollection(Enumerable.Range(0, 13).Select(i => new GradientStop(ColorOf(i * 30 % 360, pure), i / 12.0)));
            var b = new LinearGradientBrush(stops, 0);
            b.Freeze();
            return b;
        }

        internal void Pick(double wanted) { Hue = Math.Max(0, Math.Min(359, wanted)); if (Picked != null) Picked(Hue); }
        void Pick(MouseEventArgs e) { if (ActualWidth > 0) Pick(e.GetPosition(this).X / ActualWidth * 360); }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { CaptureMouse(); Focus(); Pick(e); e.Handled = true; }
        protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured) Pick(e); }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { ReleaseMouseCapture(); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Key != Key.Left && e.Key != Key.Right) return;
            Pick(Math.Max(0, hue) + (e.Key == Key.Right ? 5 : -5));
            e.Handled = true;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double middle = ActualHeight / 2;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            dc.DrawRoundedRectangle(own ?? (Vivid ? vivid : soft), own == null ? null : Ui.Pen("LineStrong", 1), new Rect(0, middle - 5, ActualWidth, 10), 5, 5);
            if (hue < 0) return;
            var c = new Point(Math.Max(9, Math.Min(ActualWidth - 9, hue / 360 * ActualWidth)), middle);
            dc.DrawEllipse(Vivid || Mark == "Own" ? new SolidColorBrush(ownColors != null ? ownColors(hue / 360) : ColorOf(hue)) : Ui.Brush(Mark ?? "Accent"), Ui.Pen("Text", 2.5), c, 8, 8);
        }
    }

    public class TurboWave : FrameworkElement
    {
        double rate = 12, duty = 50;
        public double Rate { set { if (rate != value) { rate = value; InvalidateVisual(); } } }
        public double Duty { set { if (duty != value) { duty = value; InvalidateVisual(); } } }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRoundedRectangle(Ui.Brush("Bg"), null, new Rect(RenderSize), 6, 6);
            double period = (ActualWidth - 8) / rate;
            for (int i = 0; i < (int)rate; i++) dc.DrawRoundedRectangle(Ui.Brush("Accent"), null, new Rect(4 + i * period, 5, Math.Max(1, period * duty / 100), Math.Max(0, ActualHeight - 10)), 2, 2);
        }
    }

    public class Timeline : FrameworkElement
    {
        const double MinWidthPx = 5, Mark = 16;
        List<Step> steps = new List<Step>();
        int selected = -1, hover = -1;
        double playhead = -1;

        // Pushes of the stick instead of buttons.
        public bool Recoil;
        public event Action<int> Picked;
        public double Playhead { set { if (playhead != value) { playhead = value; InvalidateVisual(); } } }

        public void Show(List<Step> newSteps, int newSelected)
        {
            steps = newSteps;
            selected = newSelected;
            InvalidateVisual();
        }

        List<Rect> Blocks()
        {
            double least = Math.Min(MinWidthPx, Math.Max(0, ActualWidth - 8) / Math.Max(1, steps.Count));
            double room = Math.Max(0, ActualWidth - 8 - steps.Count * least), total = Math.Max(1, steps.Sum(s => (double)s.Ms)), x = 4;
            var list = new List<Rect>();
            foreach (var s in steps)
            {
                double w = least + room * s.Ms / total;
                list.Add(new Rect(x, 4, w, Math.Max(0, ActualHeight - 8)));
                x += w;
            }
            return list;
        }

        int At(Point p) { return Blocks().FindIndex(r => p.X >= r.Left && p.X < r.Right); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = At(e.GetPosition(this));
            if (i == hover) return;
            hover = i;
            Cursor = i >= 0 ? Cursors.Hand : null;
            ToolTip = i >= 0 ? (Recoil ? Labels.Push(steps[i]) : Labels.Sent(steps[i])) + ", " + Labels.Duration(steps[i].Ms) : null;
            InvalidateVisual();
        }
        protected override void OnMouseLeave(MouseEventArgs e) { hover = -1; InvalidateVisual(); }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            int i = At(e.GetPosition(this));
            if (i >= 0 && Picked != null) Picked(i);
        }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRoundedRectangle(Ui.Brush("Bg"), new Pen(Ui.Brush("Line"), 1), new Rect(RenderSize), 8, 8);
            var blocks = Blocks();
            for (int i = 0; i < blocks.Count; i++)
            {
                var step = steps[i];
                bool pause = step.IsPause;
                var r = blocks[i];
                double gap = Math.Min(1, r.Width / 5);
                r = new Rect(r.X + gap, r.Y, r.Width - 2 * gap, r.Height);
                if (Recoil) { DrawPush(dc, step, r, i == selected, i == hover); continue; }
                var color = pause ? Ui.Brush("Raised") : step.Buttons.Count == 0 ? Ui.Neutral : Ui.SentTint(step.Buttons[0]);
                dc.PushOpacity(pause || i == selected || i == hover ? 1 : .8);
                dc.DrawRoundedRectangle(color, i == selected ? new Pen(Ui.Brush("Text"), 2) : null, r, 4, 4);
                dc.Pop();
                var t = Ui.Text(pause ? "-" : Labels.Sent(step), 12, pause ? Ui.Brush("Muted") : Ui.Brush("OnLight"));
                if (t.Width + 8 < r.Width) Ui.Centered(dc, t, r.X + r.Width / 2, r.Y + r.Height / 2);
                else if (step.Buttons.Count == 0 && !pause && r.Width >= Mark + 4) StickPad.Draw(dc, new Point(r.X + r.Width / 2, r.Y + r.Height / 2), Mark / 2, step.Left.AtRest ? step.Right : step.Left, "OnLight", "OnLight");
            }
            if (playhead < 0) return;
            double left = playhead;
            for (int i = 0; i < blocks.Count; left -= steps[i++].Ms)
            {
                if (left >= steps[i].Ms) continue;
                double x = blocks[i].X + blocks[i].Width * left / steps[i].Ms;
                dc.DrawRectangle(Ui.Brush("Text"), null, new Rect(x - 1, 0, 2, ActualHeight));
                break;
            }
        }

        // Filled from the top when the stick goes down, from the bottom when it goes up.
        static void DrawPush(DrawingContext dc, Step step, Rect r, bool isSelected, bool isHover)
        {
            double h = r.Height * Math.Abs(step.Down) / 100;
            dc.DrawRoundedRectangle(Ui.Brush(isHover ? "LineStrong" : "Raised"), isSelected ? new Pen(Ui.Brush("Text"), 2) : null, r, 4, 4);
            if (h > 0)
            {
                dc.PushClip(new RectangleGeometry(r, 4, 4));
                dc.PushOpacity(.4);
                dc.DrawRectangle(Ui.Brush("Accent"), null, new Rect(r.X, step.Down > 0 ? r.Y : r.Bottom - h, r.Width, h));
                dc.Pop();
                dc.Pop();
            }
            var words = new List<string>();
            if (step.Down != 0) words.Add((step.Down > 0 ? "\u2193 " : "\u2191 ") + Math.Abs(step.Down));
            if (step.Side != 0) words.Add((step.Side > 0 ? "\u2192 " : "\u2190 ") + Math.Abs(step.Side));
            var t = Ui.Text(words.Count == 0 ? "-" : string.Join("  ", words), 12, Ui.Brush("Text"));
            if (t.Width + 8 < r.Width) Ui.Centered(dc, t, r.X + r.Width / 2, r.Y + r.Height / 2);
        }
    }
}
