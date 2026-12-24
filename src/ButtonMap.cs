using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace G7ProTurbo
{
    // The controller with a label for each button, telling what it does.
    public class ButtonMap : Canvas
    {
        const double W = 320, H = 290, Gap = 22, LabelWidth = 250, MaxScale = 2;

        class Note
        {
            public Btn? Button;
            public string Rear, Action;
            public bool OnLeft;
            public double Row, Slope;
            public Point Spot;
            public Button Control;
            public Border Badge, Pill;
            public TextBlock Letter, Text;
            public Brush Color;
            public int Light;
        }

        // Row and spot use the coordinates of the drawing. The rows are ordered so that no two lines cross.
        static List<Note> XboxNotes() { return new List<Note>
        {
            Place(Btn.LT, true, 14, 69, 28), Place(Btn.LB, true, 46, 62, 58), Place("L5", true, 76, 141, 64), Place(Btn.View, true, 101, 137, 165, .3), Place(Btn.L3, true, 150, 76, 164),
            Place(Btn.Up, true, 198, 123, 198), Place(Btn.Left, true, 226, 108, 212), Place(Btn.Down, true, 252, 122, 228), Place(Btn.Right, true, 280, 140, 219, .36), Place("L4", true, 308, 129, 282, .3),
            Place(Btn.RT, false, 14, 251, 28), Place(Btn.RB, false, 46, 258, 58), Place("R5", false, 76, 179, 64), Place(Btn.Guide, false, 101, 166, 141), Place(Btn.Menu, false, 130, 183, 166), Place(Btn.Y, false, 156, 236, 154),
            Place(Btn.B, false, 182, 255, 174), Place(Btn.A, false, 208, 235, 197), Place(Btn.X, false, 242, 211, 183, .3), Place(Btn.R3, false, 276, 207, 227), Place("R4", false, 308, 191, 282, .3)
        }; }

        static List<Note> SonyNotes() { return new List<Note>
        {
            Place(Btn.LT, true, 14, 69, 28), Place(Btn.LB, true, 46, 62, 58), Place(Btn.Touchpad, true, 88, 126, 133), Place(Btn.View, true, 113, 98, 137), Place(Btn.Up, true, 156, 78, 151),
            Place(Btn.Left, true, 184, 62, 170), Place(Btn.Down, true, 212, 78, 186), Place(Btn.Right, true, 240, 97, 172, .36), Place(Btn.L3, true, 270, 110, 221),
            Place(Btn.RT, false, 14, 251, 28), Place(Btn.RB, false, 46, 258, 58), Place(Btn.Menu, false, 98, 222, 137), Place(Btn.Y, false, 128, 246, 142), Place(Btn.B, false, 156, 268, 163),
            Place(Btn.A, false, 184, 249, 192), Place(Btn.X, false, 214, 221, 177), Place(Btn.R3, false, 244, 210, 221), Place(Btn.Guide, false, 274, 163, 206, .3)
        }; }

        List<Note> notes = XboxNotes();

        static Note Place(Btn b, bool onLeft, double row, double x, double y, double slope = .6) { return new Note { Button = b, OnLeft = onLeft, Row = row, Spot = new Point(x, y), Slope = slope }; }
        static Note Place(string rear, bool onLeft, double row, double x, double y, double slope = .6) { return new Note { Rear = rear, OnLeft = onLeft, Row = row, Spot = new Point(x, y), Slope = slope }; }

        class Wires : FrameworkElement
        {
            public Action<DrawingContext> Draw;
            protected override void OnRender(DrawingContext dc) { Draw(dc); }
        }

        readonly GamepadView view = new GamepadView();
        readonly Wires wires = new Wires { IsHitTestVisible = false };
        Note hover;
        double scale, left, top, rows = 322;

        public event Action<Btn> Picked;
        public event Action<string> RearPicked;

        public ButtonMap()
        {
            wires.Draw = DrawWires;
            Children.Add(view);
            Children.Add(wires);
            view.Picked += b => { if (Picked != null) Picked(b); };
            view.RearPicked += r => { if (RearPicked != null) RearPicked(r); };
            view.Hovered += name => Hover(notes.FirstOrDefault(n => NameOf(n) == name));
            foreach (var n in notes) Build(n);
            SizeChanged += (s, e) => Arrange();
        }

        internal GamepadView View { get { return view; } }

        // Also needed when only the names of the buttons change.
        internal void SetLook(bool playStation)
        {
            foreach (var n in notes) Children.Remove(n.Control);
            hover = null;
            view.PlayStation = playStation;
            notes = playStation ? SonyNotes() : XboxNotes();
            rows = playStation ? 294 : 322;
            foreach (var n in notes) Build(n);
            Arrange();
        }

        static string NameOf(Note n) { return n.Rear ?? n.Button.ToString(); }
        internal string ActionOf(string name) { return notes.First(n => NameOf(n) == name).Action; }
        internal Button LabelOf(string name) { return notes.First(n => NameOf(n) == name).Control; }

        void Build(Note n)
        {
            n.Color = n.Button.HasValue ? Ui.Tint(n.Button.Value) : Ui.Neutral;
            n.Letter = new TextBlock { Text = n.Rear ?? Labels.Short(n.Button.Value), Foreground = n.Color, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            n.Badge = new Border { Background = Ui.Brush("Bg"), BorderThickness = new Thickness(1.5), Child = n.Letter };
            n.Text = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            n.Pill = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(11, 0, 11, 1), Margin = new Thickness(n.OnLeft ? 0 : 8, 0, n.OnLeft ? 8 : 0, 0), Child = n.Text };
            var row = new DockPanel { LastChildFill = false };
            foreach (var x in new UIElement[] { n.Badge, n.Pill }) { DockPanel.SetDock(x, n.OnLeft ? Dock.Right : Dock.Left); row.Children.Add(x); }
            n.Control = new Button { Style = Ui.Res<Style>("Bare label"), Content = row };
            n.Control.Click += (s, e) => { if (n.Rear != null) { if (RearPicked != null) RearPicked(n.Rear); } else if (Picked != null) Picked(n.Button.Value); };
            n.Control.MouseEnter += (s, e) => Hover(n);
            n.Control.MouseLeave += (s, e) => Hover(null);
            Children.Add(n.Control);
            Paint(n);
        }

        void Hover(Note n)
        {
            var old = hover;
            hover = n;
            if (old != null) Paint(old);
            if (n != null) Paint(n);
            wires.InvalidateVisual();
        }

        void Paint(Note n)
        {
            bool used = n.Action != null, over = hover == n, learning = n.Rear != null && n.Rear == view.Learning;
            n.Badge.Background = Ui.Brush(n.Light == 2 ? "Accent" : n.Light == 1 ? "Text" : "Bg");
            n.Badge.BorderBrush = Ui.Brush(learning ? "Amber" : over ? "Text" : used ? "Rule" : "LineStrong");
            n.Letter.Foreground = n.Light > 0 ? Ui.Brush("OnLight") : n.Color;
            n.Text.Text = learning ? L.T("Press it now") : n.Action ?? (n.Rear != null && !view.KnowsRear(n.Rear) ? L.T("Detect") : L.T("Add"));
            n.Text.Foreground = Ui.Brush(learning ? "Amber" : used || over ? "Text" : "Muted");
            n.Pill.Background = Ui.Brush("Raised");
            n.Pill.Opacity = used || over || learning ? 1 : 0;
        }

        internal void Fill(Func<Btn, string> action, Func<string, string> rearAction, Func<Btn, string> describe, Func<string, string> describeRear)
        {
            view.Describe = describe;
            view.DescribeRear = describeRear;
            foreach (var n in notes)
            {
                n.Action = n.Rear != null ? rearAction(n.Rear) : action(n.Button.Value);
                var about = n.Rear != null ? describeRear(n.Rear) : describe(n.Button.Value);
                n.Control.ToolTip = about;
                AutomationProperties.SetName(n.Control, about.Replace("\n", ". "));
                Paint(n);
            }
            wires.InvalidateVisual();
        }

        internal void Show(bool connected, Pad input, ICollection<Btn> sent, Pad? output, double now, ICollection<string> rearDown)
        {
            view.Show(connected, input, sent, output, now);
            view.ShowRear(rearDown);
            foreach (var n in notes)
            {
                int light = n.Rear != null ? (rearDown.Contains(n.Rear) ? 1 : 0) : view.LightOf(n.Button.Value);
                if (light == n.Light) continue;
                n.Light = light;
                Paint(n);
            }
        }

        void Arrange()
        {
            double room = Math.Min(LabelWidth, Math.Max(120, ActualWidth * .22));
            scale = Math.Max(.1, Math.Min(MaxScale, Math.Min((ActualWidth - 2 * (room + Gap)) / W, ActualHeight / rows)));
            left = (ActualWidth - W * scale) / 2;
            top = Math.Max(0, Math.Min(20, (ActualHeight - rows * scale) / 2));
            view.Width = W * scale;
            view.Height = H * scale;
            SetLeft(view, left);
            SetTop(view, top);
            wires.Width = ActualWidth;
            wires.Height = ActualHeight;
            double h = Math.Max(20, Math.Min(34, 24 * scale - 2));
            foreach (var n in notes)
            {
                n.Control.Width = room;
                n.Control.Height = n.Badge.Height = n.Badge.MinWidth = h;
                n.Badge.CornerRadius = new CornerRadius(h / 2);
                n.Badge.Padding = new Thickness(n.Letter.Text.Length > 2 ? h / 3.2 : 0, 0, n.Letter.Text.Length > 2 ? h / 3.2 : 0, 0);
                n.Letter.FontSize = Math.Min(13, h * .42);
                n.Text.FontSize = Math.Min(13, h * .5);
                SetLeft(n.Control, n.OnLeft ? left - Gap - room : left + W * scale + Gap);
                SetTop(n.Control, top + n.Row * scale - h / 2);
            }
            wires.InvalidateVisual();
        }

        void DrawWires(DrawingContext dc)
        {
            if (scale <= 0) return;
            foreach (var n in notes.OrderBy(n => n == hover ? 2 : n.Action != null ? 1 : 0))
            {
                double side = n.OnLeft ? -1 : 1, y = top + n.Row * scale;
                var spot = new Point(left + n.Spot.X * scale, top + n.Spot.Y * scale);
                var knee = new Point(spot.X + side * Math.Abs(n.Row - n.Spot.Y) * n.Slope * scale, y);
                var line = new StreamGeometry();
                using (var g = line.Open())
                {
                    g.BeginFigure(new Point(n.OnLeft ? left - Gap : left + W * scale + Gap, y), false, false);
                    g.LineTo(knee, true, true);
                    g.LineTo(spot, true, true);
                }
                line.Freeze();
                var color = n == hover ? "Text" : n.Action != null ? "Rule" : "Muted";
                if (n != hover) dc.PushOpacity(n.Action != null ? .8 : .45);
                dc.DrawGeometry(null, Ui.Pen(color, 1.2), line);
                if (n != hover) dc.Pop();
                dc.DrawEllipse(Ui.Brush(color), Ui.Pen("Bg", 1.5), spot, 4, 4);
            }
        }
    }

    // The part of a slider pair between its two handles.
    public class RangeTrack : FrameworkElement
    {
        const double Thumb = 18;
        int low, high = 100;

        public event Action<int> Picked;
        internal void Pick(int v) { if (Picked != null) Picked(v); }
        public void Show(int newLow, int newHigh) { low = newLow; high = newHigh; InvalidateVisual(); }

        double At(int v) { return Thumb / 2 + (ActualWidth - Thumb) * v / 100; }

        protected override void OnMouseLeftButtonDown(System.Windows.Input.MouseButtonEventArgs e)
        {
            double v = (e.GetPosition(this).X - Thumb / 2) / Math.Max(1, ActualWidth - Thumb) * 100;
            Pick((int)Math.Round(Math.Max(0, Math.Min(100, v))));
        }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            double y = ActualHeight / 2;
            dc.DrawRoundedRectangle(Ui.Brush("LineStrong"), null, new Rect(0, y - 2, ActualWidth, 4), 2, 2);
            dc.DrawRectangle(Ui.Brush("Accent"), null, new Rect(At(low), y - 2, Math.Max(0, At(high) - At(low)), 4));
        }
    }
}
