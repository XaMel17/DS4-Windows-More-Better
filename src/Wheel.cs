using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace MoreBetter
{
    // One choice of a radial menu.
    public class Slice
    {
        public string Name = "";
        public List<Btn> Buttons = new List<Btn>();
        public string Title { get { return Name.Length > 0 ? Name : Labels.Sent(Buttons); } }
    }

    // Medkit=K52, =A+LB
    public static class WheelText
    {
        public const int MinSlices = 2, MaxSlices = 8, MaxName = 24;

        public static List<Slice> Parse(string text)
        {
            var list = new List<Slice>();
            foreach (var part in (text ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int equal = part.IndexOf('=');
                if (equal < 0) throw new FormatException(L.T("Invalid choice: “{0}”", part.Trim()));
                var name = Uri.UnescapeDataString(part.Substring(0, equal).Trim()).Trim();
                var buttons = part.Substring(equal + 1).Trim();
                list.Add(new Slice { Name = name.Length > MaxName ? name.Substring(0, MaxName) : name, Buttons = buttons.Length == 0 ? new List<Btn>() : MacroText.ParseButtons(buttons) });
            }
            return list;
        }

        public static string Format(IEnumerable<Slice> slices) { return string.Join(", ", slices.Select(s => Uri.EscapeDataString(s.Name) + "=" + MacroText.Join(s.Buttons))); }

        // The first mistake, or null.
        public static string Check(List<Slice> slices)
        {
            if (slices.Count < MinSlices) return L.T("Add at least two choices.");
            if (slices.Count > MaxSlices) return L.T("A radial menu can have {0} choices at most.", MaxSlices);
            int empty = slices.FindIndex(s => s.Buttons.Count == 0);
            if (empty >= 0) return L.T("Choice {0} sends nothing yet: choose its button.", empty + 1);
            return slices.Any(s => s.Buttons.Any(Pad.IsExtra)) ? L.T("This button can only trigger a rule.") : null;
        }
    }

    // Which choice the stick aims at. The first one is at the top, the next ones turn to the right.
    public class WheelHand
    {
        const double Far = .5, Near = .35, Margin = .08;
        // The stick often comes back to the middle just before the button is let go.
        public const int LingerMs = 400;

        public int At = -1;
        double middle = -1;

        public static double Tilt(short x, short y) { return Math.Sqrt((double)x * x + (double)y * y) / 32767; }

        public void Move(double now, short x, short y, int count)
        {
            double tilt = Tilt(x, y);
            if (tilt >= Near) middle = -1;
            if (tilt >= Far)
            {
                double turn = Math.Atan2(x, y) / (2 * Math.PI) * count;
                if (At < 0 || Math.Abs(Math.IEEERemainder(turn - At, count)) > .5 + Margin) At = ((int)Math.Round(turn) % count + count) % count;
            }
            else if (tilt < Near && At >= 0)
            {
                if (middle < 0) middle = now;
                else if (now - middle >= LingerMs) { At = -1; middle = -1; }
            }
        }
    }

    public class WheelView : FrameworkElement
    {
        IList<Slice> slices = new Slice[0];
        int aimed = -1, selected = -1, hover = -1;

        public event Action<int> Picked;
        public int Aimed { get { return aimed; } }
        public int Selected { get { return selected; } }

        public void Show(IList<Slice> list, int aim, int chosen = -1)
        {
            slices = list;
            aimed = aim;
            selected = chosen;
            InvalidateVisual();
        }

        double Radius { get { return Math.Max(0, Math.Min(ActualWidth, ActualHeight) / 2 - 2); } }
        const double Hole = .38;

        internal int At(Point p)
        {
            double x = p.X - ActualWidth / 2, y = ActualHeight / 2 - p.Y, far = Math.Sqrt(x * x + y * y);
            if (slices.Count == 0 || far > Radius || far < Radius * Hole) return -1;
            return ((int)Math.Round(Math.Atan2(x, y) / (2 * Math.PI) * slices.Count) % slices.Count + slices.Count) % slices.Count;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = At(e.GetPosition(this));
            if (i == hover) return;
            hover = i;
            Cursor = i >= 0 ? Cursors.Hand : null;
            InvalidateVisual();
        }
        protected override void OnMouseLeave(MouseEventArgs e) { hover = -1; InvalidateVisual(); }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { int i = At(e.GetPosition(this)); if (i >= 0) Pick(i); }
        internal void Pick(int i) { if (Picked != null) Picked(i); }

        static Point On(Point c, double r, double angle) { return new Point(c.X + r * Math.Sin(angle), c.Y - r * Math.Cos(angle)); }

        // The gap keeps the same width from the inside to the outside.
        static Geometry Part(Point c, double inner, double outer, double from, double to, double gap)
        {
            double a = gap / 2 / outer, b = gap / 2 / inner;
            bool large = to - from > Math.PI;
            var shape = new StreamGeometry();
            using (var g = shape.Open())
            {
                g.BeginFigure(On(c, outer, from + a), true, true);
                g.ArcTo(On(c, outer, to - a), new Size(outer, outer), 0, large, SweepDirection.Clockwise, true, true);
                g.LineTo(On(c, inner, to - b), true, true);
                g.ArcTo(On(c, inner, from + b), new Size(inner, inner), 0, large, SweepDirection.Counterclockwise, true, true);
            }
            shape.Freeze();
            return shape;
        }

        static FormattedText Fit(string s, double size, Brush brush, double width, bool bold)
        {
            var t = Ui.Text(s, size, brush, bold);
            if (t.Width > width) t = Ui.Text(s, size = Math.Max(10, size * .82), brush, bold);
            while (t.Width > width && s.Length > 2) { s = s.Substring(0, s.Length - 2).TrimEnd() + "\u2026"; t = Ui.Text(s, size, brush, bold); }
            return t;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double outer = Radius, inner = outer * Hole;
            if (slices.Count == 0 || outer < 20) return;
            var c = new Point(ActualWidth / 2, ActualHeight / 2);
            double part = 2 * Math.PI / slices.Count, middle = (outer + inner) / 2, size = Math.Max(12, outer * .075);
            double width = Math.Min(outer - inner - 14, slices.Count < 3 ? double.MaxValue : 2 * middle * Math.Sin(part / 2) - 14);
            for (int i = 0; i < slices.Count; i++)
            {
                bool on = i == aimed;
                var line = i == selected ? Ui.Pen("Text", 2) : Ui.Pen("Line", 1);
                dc.DrawGeometry(Ui.Brush(on ? "Accent" : i == hover || i == selected ? "Raised" : "Surface"), line, Part(c, inner, outer, (i - .5) * part, (i + .5) * part, 6));
                var s = slices[i];
                var at = On(c, middle, i * part);
                var strong = Ui.Brush(on ? "OnLight" : "Text");
                var sent = Labels.Sent(s.Buttons);
                var name = Fit(s.Title.Length > 0 ? s.Title : "\u2026", size, strong, width, true);
                if (s.Name.Length == 0 || sent.Length == 0) { Ui.Centered(dc, name, at.X, at.Y); continue; }
                var small = Fit(sent, Math.Max(10, size * .78), Ui.Brush(on ? "OnLight" : "Muted"), width, false);
                Ui.Centered(dc, name, at.X, at.Y - small.Height / 2);
                Ui.Centered(dc, small, at.X, at.Y + name.Height / 2);
            }
            dc.DrawEllipse(Ui.Brush("Bg"), Ui.Pen("Line", 1), c, inner - 6, inner - 6);
            int told = aimed >= 0 ? aimed : selected;
            var text = told >= 0 && told < slices.Count ? slices[told].Title : L.T("Cancel");
            Ui.Centered(dc, Fit(text.Length > 0 ? text : "\u2026", size * 1.1, Ui.Brush(told >= 0 ? "Text" : "Muted"), 2 * inner - 34, true), c.X, c.Y);
        }
    }

    // Drawn over the game like any other window, which the mouse and the keyboard go through.
    public class WheelWindow : Window
    {
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr window, int index, int value);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags);
        const int ExtendedStyle = -20, ClickThrough = 0x20, NoActivate = 0x08000000, ToolWindow = 0x80;
        const uint KeepFocus = 0x10;
        static readonly IntPtr OnTop = new IntPtr(-1);

        internal readonly WheelView View = new WheelView();

        public WheelWindow()
        {
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = ShowActivated = Focusable = IsHitTestVisible = false;
            Topmost = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = Top = -30000;
            Width = Height = 200;
            Content = View;
            new WindowInteropHelper(this).EnsureHandle();
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            var me = new WindowInteropHelper(this).Handle;
            SetWindowLong(me, ExtendedStyle, GetWindowLong(me, ExtendedStyle) | ClickThrough | NoActivate | ToolWindow);
        }

        public void Turn(IList<Slice> slices, int aimed, System.Drawing.Rectangle screen)
        {
            View.Show(slices, aimed);
            if (IsVisible && !leaving) return;
            leaving = false;
            BeginAnimation(OpacityProperty, null);
            Place(screen);
            Show();
            Place(screen); // the size follows the scale of that screen
        }

        void Place(System.Drawing.Rectangle screen)
        {
            int size = (int)(screen.Height * .44);
            SetWindowPos(new WindowInteropHelper(this).Handle, OnTop, screen.X + (screen.Width - size) / 2, screen.Y + (screen.Height - size) / 2, size, size, KeepFocus);
        }

        bool leaving;

        // What was chosen stays for a moment.
        public void Leave(bool chosen)
        {
            if (!IsVisible || leaving) return;
            if (!chosen || !Motion.Allowed) { Hide(); return; }
            leaving = true;
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(120)) { BeginTime = TimeSpan.FromMilliseconds(80) };
            fade.Completed += (s, e) => { if (!leaving) return; leaving = false; Hide(); };
            BeginAnimation(OpacityProperty, fade);
        }
    }

    public partial class MainWindow
    {
        WheelWindow wheel;
        Host wheelOf;

        internal WheelWindow WheelShown { get { return wheel; } }

        internal static System.Drawing.Rectangle ReadGameScreen() { return System.Windows.Forms.Screen.FromHandle(GetForegroundWindow()).Bounds; }

        // Making the window takes a moment, so it is ready before the first press.
        void PrepareWheel()
        {
            if (wheel == null && state == RunState.Running && config.Profiles.Any(p => p.Rules.Any(r => r.Enabled && r.Mode == RuleMode.Wheel))) wheel = new WheelWindow();
        }

        void TurnWheel(Host from, Rule rule, int aimed)
        {
            if (rule == null || state != RunState.Running) { if (wheel != null && wheelOf == from) wheel.Leave(wheel.View.Aimed >= 0 && rule == null); return; }
            if (wheel != null && wheel.IsVisible && wheelOf != from && Hosts.Contains(wheelOf)) return; // the one of another player
            if (wheel == null) wheel = new WheelWindow();
            wheelOf = from;
            wheel.Turn(WheelText.Parse(rule.Wheel), aimed, services.GameScreen());
        }

        void HideWheel() { if (wheel != null) wheel.Leave(false); }
    }
}
