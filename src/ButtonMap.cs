using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace MoreBetter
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

        static List<Note> JoyNotes() { return new List<Note>
        {
            Place(Btn.LT, true, 14, 74, 26), Place(Btn.LB, true, 46, 74, 56), Place(Btn.View, true, 72, 119, 89), Place(Btn.L3, true, 108, 85, 122), Place(Btn.Up, true, 152, 98, 159), Place(Btn.Left, true, 180, 78, 181),
            Place(Btn.Down, true, 208, 97, 205), Place(Btn.Right, true, 236, 118, 190, .36), Place(Btn.Capture, true, 264, 113, 233),
            Place(Btn.RT, false, 14, 246, 26), Place(Btn.RB, false, 46, 246, 56), Place(Btn.Menu, false, 72, 201, 89), Place(Btn.X, false, 94, 199, 123), Place(Btn.Y, false, 118, 225, 109), Place(Btn.B, false, 142, 242, 133),
            Place(Btn.A, false, 166, 223, 153), Place(Btn.R3, false, 196, 236, 188), Place(Btn.Guide, false, 250, 207, 234)
        }; }

        // Held sideways: these places are those of the buttons of an Xbox controller.
        static List<Note> LeftNotes() { return new List<Note>
        {
            Place(Btn.LB, true, 60, 72, 96), Place(Btn.Menu, true, 96, 52, 120), Place(Btn.RT, true, 130, 5, 138), Place(Btn.LT, true, 192, 22, 174), Place(Btn.L3, true, 218, 88, 168), Place(Btn.X, true, 246, 140, 158, .5),
            Place(Btn.Y, false, 60, 172, 122), Place(Btn.RB, false, 88, 248, 96), Place(Btn.View, false, 116, 228, 128), Place(Btn.B, false, 148, 194, 150), Place(Btn.A, false, 200, 172, 179)
        }; }

        static List<Note> RightNotes() { return new List<Note>
        {
            Place(Btn.Y, true, 60, 214, 122), Place(Btn.LB, true, 88, 72, 96), Place(Btn.Guide, true, 124, 90, 128), Place(Btn.L3, true, 200, 141, 168), Place(Btn.X, true, 232, 194, 159, .36),
            Place(Btn.RB, false, 88, 248, 96), Place(Btn.Menu, false, 112, 268, 120), Place(Btn.RT, false, 140, 315, 138), Place(Btn.LT, false, 192, 298, 174), Place(Btn.B, false, 224, 247, 158), Place(Btn.A, false, 252, 225, 179)
        }; }

        // For the keys of the keyboard: a label for each stick, none for the rear buttons.
        static List<Note> KeyNotes(PadShape kind)
        {
            if (kind == PadShape.PlayStation) return SonyNotes().Select(n => n.Button == Btn.L3 ? Place(Btn.L3, true, 268, 110, 221) : n.Button == Btn.R3 ? Place(Btn.R3, false, 240, 210, 221) : n.Button == Btn.Guide ? Place(Btn.Guide, false, 292, 163, 206, .3) : n)
                .Concat(new[] { Place("LS", true, 296, 110, 237), Place("RS", false, 266, 210, 237) }).ToList();
            return XboxNotes().Where(n => n.Rear == null).Select(n => n.Button == Btn.View ? Place(Btn.View, true, 90, 137, 165, .3) : n.Button == Btn.L3 ? Place(Btn.L3, true, 158, 76, 164) : n.Button == Btn.Guide ? Place(Btn.Guide, false, 90, 166, 141) : n.Button == Btn.Menu ? Place(Btn.Menu, false, 124, 183, 166) : n)
                .Concat(new[] { Place("LS", true, 126, 76, 146), Place("RS", false, 306, 207, 243) }).ToList();
        }

        static List<Note> NotesOf(PadShape kind)
        {
            return kind == PadShape.PlayStation ? SonyNotes() : kind == PadShape.JoyCons ? JoyNotes() : kind == PadShape.LeftJoyCon ? LeftNotes() : kind == PadShape.RightJoyCon ? RightNotes() : XboxNotes();
        }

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
        // Right click on a label.
        public event Action<string, UIElement> MenuAsked;
        // Shows the keys of the keyboard, for the controller seen by the game.
        internal bool ForKeys;
        string marked;

        // The one that waits for a key.
        internal void Mark(string name)
        {
            marked = name;
            foreach (var n in notes) Paint(n);
        }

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
            // Its size is not known while it is hidden, and Windows says nothing when it comes back the same.
            IsVisibleChanged += (s, e) => { if (IsVisible) Dispatcher.BeginInvoke(new Action(Arrange), DispatcherPriority.Loaded); };
        }

        internal GamepadView View { get { return view; } }
        internal double Zoom { get { return scale; } }

        // Also needed when only the names of the buttons change.
        internal void SetLook(PadShape kind, bool withRear = true)
        {
            foreach (var n in notes) Children.Remove(n.Control);
            hover = null;
            view.Kind = kind;
            if (ForKeys || !withRear) view.WithoutRear();
            notes = ForKeys ? KeyNotes(kind) : NotesOf(kind).Where(n => withRear || n.Rear == null).ToList();
            rows = kind == PadShape.Xbox || ForKeys ? 322 : 294;
            foreach (var n in notes) Build(n);
            Arrange();
        }

        static string NameOf(Note n) { return n.Rear ?? n.Button.ToString(); }
        internal bool Has(string name) { return notes.Any(n => NameOf(n) == name); }
        internal string ActionOf(string name) { return notes.First(n => NameOf(n) == name).Action; }
        internal Button LabelOf(string name) { return notes.First(n => NameOf(n) == name).Control; }

        void Build(Note n)
        {
            n.Color = !n.Button.HasValue ? Ui.Neutral : ForKeys ? Ui.SentTint(n.Button.Value) : Ui.Tint(n.Button.Value);
            n.Letter = new TextBlock { Text = n.Rear ?? (ForKeys ? Labels.Sent(n.Button.Value) : Labels.Short(n.Button.Value)), Foreground = n.Color, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            n.Badge = new Border { Background = Ui.Brush("Bg"), BorderThickness = new Thickness(1.5), Child = n.Letter };
            n.Text = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            n.Pill = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(11, 0, 11, 1), Margin = new Thickness(n.OnLeft ? 0 : 8, 0, n.OnLeft ? 8 : 0, 0), Child = n.Text };
            var row = new DockPanel { LastChildFill = false };
            foreach (var x in new UIElement[] { n.Badge, n.Pill }) { DockPanel.SetDock(x, n.OnLeft ? Dock.Right : Dock.Left); row.Children.Add(x); }
            n.Control = new Button { Style = Ui.Res<Style>("Bare label"), Content = row };
            n.Control.Click += (s, e) => { if (n.Rear != null) { if (RearPicked != null) RearPicked(n.Rear); } else if (Picked != null) Picked(n.Button.Value); };
            n.Control.MouseRightButtonUp += (s, e) => { if (MenuAsked != null) MenuAsked(NameOf(n), n.Control); };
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
            bool used = n.Action != null, over = hover == n, learning = ForKeys ? NameOf(n) == marked : n.Rear != null && n.Rear == view.Learning;
            n.Badge.Background = Ui.Brush(n.Light == 2 ? "Accent" : n.Light == 1 ? "Text" : "Bg");
            n.Badge.BorderBrush = Ui.Brush(learning ? "Amber" : over ? "Text" : used ? "Rule" : "LineStrong");
            n.Letter.Foreground = n.Light > 0 ? Ui.Brush("OnLight") : n.Color;
            n.Text.Text = learning ? L.T("Press it now") : n.Action ?? (n.Rear != null && !ForKeys && !view.KnowsRear(n.Rear) ? L.T("Detect") : L.T("Add"));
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
            if (ActualWidth < 1 || ActualHeight < 1) return;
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
