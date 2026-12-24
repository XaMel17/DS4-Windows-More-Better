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

namespace G7ProTurbo
{
    static class Ui
    {
        public static Application Start()
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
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
                page = XamlReader.Parse(s.ReadToEnd().Replace("assembly=G7ProTurbo", "assembly=" + self.GetName().Name));
            if (page is FrameworkElement) L.Learn((FrameworkElement)page);
            return page;
        }

        public static T Res<T>(string key) { return (T)Application.Current.Resources[key]; }
        public static Brush Brush(string key) { return Res<Brush>(key); }

        static Brush Solid(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }
        static readonly Brush[] Face = { Solid(0x6B, 0xD6, 0x7F), Solid(0xFF, 0x76, 0x76), Solid(0x6A, 0xB0, 0xFF), Solid(0xFF, 0xCF, 0x5C) };
        public static readonly Brush Neutral = Solid(0xC9, 0xCF, 0xD9);

        public static Brush Tint(Btn b) { return b <= Btn.Y ? Face[(int)b] : Neutral; }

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
            foreach (var b in buttons) panel.Children.Add(Chip(Labels.Short(b), Tint(b)));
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
            p.Freeze();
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
            new[] { Btn.View, Btn.Menu, Btn.Guide },
            new[] { Btn.LUp, Btn.LDown, Btn.LLeft, Btn.LRight },
            new[] { Btn.RUp, Btn.RDown, Btn.RLeft, Btn.RRight }
        };
        readonly Dictionary<Btn, ToggleButton> keys = new Dictionary<Btn, ToggleButton>();

        public event Action Changed;

        public ButtonGrid()
        {
            foreach (var group in Groups)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 12, 0) };
                foreach (var b in group)
                {
                    var key = new ToggleButton { Content = Labels.Short(b) };
                    key.SetResourceReference(StyleProperty, "PadKey");
                    key.Foreground = Ui.Tint(b);
                    key.Click += (s, e) => { if (Changed != null) Changed(); };
                    keys[b] = key;
                    row.Children.Add(key);
                }
                Children.Add(row);
            }
        }

        void ILocalized.Localize()
        {
            foreach (var k in keys) { k.Value.ToolTip = Labels.Long(k.Key); AutomationProperties.SetName(k.Value, Labels.Long(k.Key)); }
        }

        internal List<string> ToolTips { get { return keys.Values.Select(k => (string)k.ToolTip).ToList(); } }

        public List<Btn> Selected
        {
            get { return keys.Where(k => k.Value.IsChecked == true).Select(k => k.Key).OrderBy(b => b).ToList(); }
            set { foreach (var k in keys) k.Value.IsChecked = value.Contains(k.Key); }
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
            if (sent.X != 0 || sent.Y != 0) dc.DrawLine(Ui.Pen("Green", 1.5), c, at(sent));
            dc.DrawEllipse(Ui.Brush("Green"), null, at(sent), 6, 6);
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

        protected override void OnRender(DrawingContext dc)
        {
            double size = Math.Min(ActualWidth, ActualHeight) - 8;
            if (size <= 0) return;
            double left = (ActualWidth - size) / 2, bottom = (ActualHeight + size) / 2;
            Func<double, double, Point> at = (x, y) => new Point(left + x * size, bottom - y * size);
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
            if (tilt > 0) dc.DrawEllipse(Ui.Brush("Green"), null, at(tilt, settings.Respond(tilt)), 5, 5);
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
            Bar(dc, h + 6, h, sent, "Green");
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

    public class TurboWave : FrameworkElement
    {
        double rate = 12, duty = 50;
        public double Rate { set { if (rate != value) { rate = value; InvalidateVisual(); } } }
        public double Duty { set { if (duty != value) { duty = value; InvalidateVisual(); } } }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRoundedRectangle(Ui.Brush("Bg"), null, new Rect(RenderSize), 6, 6);
            double period = (ActualWidth - 8) / rate;
            for (int i = 0; i < (int)rate; i++) dc.DrawRoundedRectangle(Ui.Brush("Green"), null, new Rect(4 + i * period, 5, Math.Max(1, period * duty / 100), Math.Max(0, ActualHeight - 10)), 2, 2);
        }
    }

    public class Timeline : FrameworkElement
    {
        const double MinWidthPx = 5;
        List<Step> steps = new List<Step>();
        int selected = -1, hover = -1;
        double playhead = -1;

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
            double room = Math.Max(0, ActualWidth - 8 - steps.Count * MinWidthPx), total = Math.Max(1, steps.Sum(s => (double)s.Ms)), x = 4;
            var list = new List<Rect>();
            foreach (var s in steps)
            {
                double w = MinWidthPx + room * s.Ms / total;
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
            ToolTip = i >= 0 ? (steps[i].Buttons.Count == 0 ? L.T("Pause") : Labels.Short(steps[i].Buttons)) + ", " + Labels.Duration(steps[i].Ms) : null;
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
                bool pause = step.Buttons.Count == 0;
                var r = blocks[i];
                r = new Rect(r.X + 1, r.Y, Math.Max(1, r.Width - 2), r.Height);
                var color = pause ? Ui.Brush("Raised") : Ui.Tint(step.Buttons[0]);
                dc.PushOpacity(pause || i == selected || i == hover ? 1 : .8);
                dc.DrawRoundedRectangle(color, i == selected ? new Pen(Ui.Brush("Text"), 2) : null, r, 4, 4);
                dc.Pop();
                var t = Ui.Text(pause ? "-" : Labels.Short(step.Buttons), 12, pause ? Ui.Brush("Muted") : Ui.Brush("OnLight"));
                if (t.Width + 8 < r.Width) Ui.Centered(dc, t, r.X + r.Width / 2, r.Y + r.Height / 2);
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
    }
}
