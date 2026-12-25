using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;

namespace MoreBetter
{
    // Where a macro pushes a stick, in percent. Written "side/down" like a recoil step: "LS 0/-100" is forward.
    public struct StickAt
    {
        public readonly int Side, Down;

        public StickAt(double side, double down) { Side = Limit(side); Down = Limit(down); }
        static int Limit(double v) { return (int)Math.Round(Math.Max(-100, Math.Min(100, v))); }

        // At rest, the macro leaves the stick to the player.
        public bool AtRest { get { return Side == 0 && Down == 0; } }
        public int Tilt { get { return (int)Math.Round(Math.Min(100, Math.Sqrt(Side * Side + Down * Down))); } }
        public bool Is(StickAt o) { return Side == o.Side && Down == o.Down; }

        public static StickAt Read(short x, short y) { return new StickAt(x / 327.67, -y / 327.67); }

        public void Put(ref short x, ref short y)
        {
            if (AtRest) return;
            x = (short)Math.Round(Side * 327.67);
            y = (short)Math.Round(-Down * 327.67);
        }

        // One of the eight directions when it is close to it, and all the way when it almost is.
        public StickAt Neat()
        {
            double tilt = Math.Sqrt(Side * Side + Down * Down), angle = Math.Atan2(Down, Side), eighth = Math.PI / 4;
            if (tilt < 12) return new StickAt();
            double near = Math.Round(angle / eighth) * eighth;
            if (Math.Abs(angle - near) < Math.PI / 24) angle = near;
            if (tilt > 92) tilt = 100;
            return new StickAt(Math.Cos(angle) * tilt, Math.Sin(angle) * tilt);
        }

        static readonly Regex Written = new Regex(@"^\s*(LS|RS)\s*(-?\d{1,3})\s*/\s*(-?\d{1,3})\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // False when this is not about a stick.
        public static bool TryParse(string text, out bool left, out StickAt at)
        {
            at = new StickAt();
            var m = Written.Match(text);
            left = m.Success && (text.Trim()[0] == 'L' || text.Trim()[0] == 'l');
            if (!m.Success) return false;
            int side = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), down = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
            if (Math.Abs(side) > 100 || Math.Abs(down) > 100) return false;
            at = new StickAt(side, down);
            return true;
        }

        public override string ToString() { return Side.ToString(CultureInfo.InvariantCulture) + "/" + Down.ToString(CultureInfo.InvariantCulture); }

        // The four directions of the button list, as one position.
        public static StickAt From(ICollection<Btn> buttons, Btn up)
        {
            Func<int, int> on = n => buttons.Contains(up + n) ? 100 : 0;
            return new StickAt(on(3) - on(2), on(1) - on(0));
        }

        public static bool IsDirection(Btn b) { return b >= Btn.LUp && b <= Btn.RRight; }
    }

    // A stick seen from above: small in a list, or large to be dragged.
    public class StickPad : FrameworkElement
    {
        StickAt at;
        bool dragged;

        public bool Small { get; set; }
        public event Action<StickAt> Moved;

        public StickAt At
        {
            get { return at; }
            set
            {
                if (at.Is(value)) return;
                at = value;
                AutomationProperties.SetHelpText(this, Labels.Push(at));
                InvalidateVisual();
            }
        }

        double Radius { get { return Math.Min(ActualWidth, ActualHeight) / 2 - (Small ? 1 : 7); } }

        void Move(StickAt to)
        {
            if (at.Is(to)) return;
            At = to;
            if (Moved != null) Moved(at);
        }

        internal void Follow(Point p)
        {
            double r = Radius;
            if (r <= 0) return;
            var v = new Vector((p.X - ActualWidth / 2) / r * 100, (p.Y - ActualHeight / 2) / r * 100);
            if (v.Length > 100) v *= 100 / v.Length;
            Move(new StickAt(v.X, v.Y).Neat());
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (Small) return;
            Focus();
            dragged = CaptureMouse();
            Follow(e.GetPosition(this));
            e.Handled = true;
        }
        protected override void OnMouseMove(MouseEventArgs e) { if (dragged) Follow(e.GetPosition(this)); }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (dragged) ReleaseMouseCapture(); }
        protected override void OnLostMouseCapture(MouseEventArgs e) { dragged = false; }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            const int by = 5;
            if (e.Key == Key.Left) Move(new StickAt(at.Side - by, at.Down));
            else if (e.Key == Key.Right) Move(new StickAt(at.Side + by, at.Down));
            else if (e.Key == Key.Up) Move(new StickAt(at.Side, at.Down - by));
            else if (e.Key == Key.Down) Move(new StickAt(at.Side, at.Down + by));
            else if (e.Key == Key.Delete || e.Key == Key.Back) Move(new StickAt());
            else return;
            e.Handled = true;
        }
        protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) { InvalidateVisual(); }
        protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { InvalidateVisual(); }

        protected override void OnRender(DrawingContext dc)
        {
            double r = Radius;
            if (r <= 0) return;
            var c = new Point(ActualWidth / 2, ActualHeight / 2);
            if (Small) { Draw(dc, c, r, at, "Neutral", "LineStrong"); return; }
            dc.DrawEllipse(Ui.Brush("Bg"), Ui.Pen(IsKeyboardFocused ? "Accent" : "LineStrong", 1.5), c, r, r);
            dc.DrawLine(Ui.Pen("Line", 1), new Point(c.X - r, c.Y), new Point(c.X + r, c.Y));
            dc.DrawLine(Ui.Pen("Line", 1), new Point(c.X, c.Y - r), new Point(c.X, c.Y + r));
            var to = End(c, r, at);
            if (!at.AtRest) dc.DrawLine(Ui.Pen("Accent", 2.5), c, to);
            dc.DrawEllipse(Ui.Brush(at.AtRest ? "Raised" : "Accent"), Ui.Pen(at.AtRest ? "Muted" : "Text", 1.5), to, 7, 7);
        }

        static Point End(Point c, double r, StickAt at)
        {
            var v = new Vector(at.Side, at.Down);
            if (v.Length > 100) v *= 100 / v.Length;
            return c + v * r / 100;
        }

        // Also drawn inside the timeline.
        public static void Draw(DrawingContext dc, Point c, double r, StickAt at, string mark, string edge)
        {
            dc.DrawEllipse(null, Ui.Pen(edge, 1.2), c, r, r);
            var to = End(c, r - 2, at);
            dc.DrawLine(Ui.Pen(mark, 1.6), c, to);
            dc.DrawEllipse(Ui.Brush(mark), null, to, 2.4, 2.4);
        }
    }
}
