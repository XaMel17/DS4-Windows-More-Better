using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace MoreBetter
{
    public class GamepadView : FrameworkElement
    {
        const double W = 320, H = 290, FrontY = 88, FadeMs = 140, StickTravel = 9, KnobPart = .62;

        class Part { public Btn Button; public Geometry Shape; public Point Middle, Dot; public double TextSize; }

        static readonly Geometry TopBody = Shape("M 44,72 C 38,58 46,46 62,43 L 258,43 C 274,46 282,58 276,72 C 272,83 260,83 248,80 C 214,73 106,73 72,80 C 60,83 48,83 44,72 Z");
        static readonly Geometry Body = Shape("M 92,42 C 110,34 128,38 140,40 L 180,40 C 192,38 210,34 228,42 C 260,54 276,96 288,142 C 297,178 287,198 268,198 C 249,198 238,180 222,162 C 214,154 206,152 196,152 L 124,152 C 114,152 106,154 98,162 C 82,180 71,198 52,198 C 33,198 23,178 32,142 C 44,96 60,54 92,42 Z", FrontY);
        static readonly Geometry Cross = Shape("M 122,103 L 132,103 Q 134,103 134,105 L 134,117 L 146,117 Q 148,117 148,119 L 148,129 Q 148,131 146,131 L 134,131 L 134,143 Q 134,145 132,145 L 122,145 Q 120,145 120,143 L 120,131 L 108,131 Q 106,131 106,129 L 106,119 Q 106,117 108,117 L 120,117 L 120,105 Q 120,103 122,103 Z", FrontY);
        static readonly Geometry Port = Rounded(new Rect(153, 54, 14, 8), 4);

        const string Trigger = "M 66,38 C 63,20 73,5 96,3 C 116,1.5 127,8 128,20 L 129,38 C 129,40 128,41 126,41 C 107,38 88,38 69,41 C 67,41.3 66.3,40 66,38 Z";
        const string TopBumper = "M 60,62 C 59,53 66,48 78,47 L 127,46 C 131,46 133,48 133,51 L 133,63 C 133,66 131,67.5 128,67.5 L 67,70 C 62,70 60.5,67 60,62 Z";
        const string FrontBumper = "M 71,49.5 C 77,43.5 84,40 91.5,37 C 106,31 122,33 135,35.5 C 137.5,36 139,35 139,32.5 L 139,23 C 139,19.5 137,18 133.5,17.3 C 112,14 96,17 84,24.5 C 74,31 67.5,39 66.5,46.5 C 66,50.5 68.5,51.8 71,49.5 Z";

        static readonly Point Left = new Point(95, 85 + FrontY), Right = new Point(193, 124 + FrontY);

        static readonly Part[] Parts =
        {
            new Part { Button = Btn.LT, Shape = Shape(Trigger), Middle = new Point(98, 23), Dot = new Point(125, 8), TextSize = 11 },
            new Part { Button = Btn.RT, Shape = Shape(Trigger, 0, true), Middle = new Point(222, 23), Dot = new Point(249, 13), TextSize = 11 },
            new Part { Button = Btn.LB, Shape = Shape(TopBumper), Middle = new Point(97, 58), Dot = new Point(131, 48), TextSize = 10 },
            new Part { Button = Btn.RB, Shape = Shape(TopBumper, 0, true), Middle = new Point(223, 58), Dot = new Point(257, 52), TextSize = 10 },
            new Part { Button = Btn.LB, Shape = Shape(FrontBumper, FrontY), Middle = new Point(108, 25.5 + FrontY), Dot = new Point(137, 20 + FrontY), TextSize = 9.5 },
            new Part { Button = Btn.RB, Shape = Shape(FrontBumper, FrontY, true), Middle = new Point(212, 25.5 + FrontY), Dot = new Point(240, 27 + FrontY), TextSize = 9.5 },
            Round(Btn.L3, 95, 85, 21), Round(Btn.R3, 193, 124, 21),
            Arm(Btn.Up, 120, 103), Arm(Btn.Down, 120, 131), Arm(Btn.Left, 106, 117), Arm(Btn.Right, 134, 117),
            Round(Btn.Y, 226, 66, 10.5), Round(Btn.X, 207, 85, 10.5), Round(Btn.B, 245, 85, 10.5), Round(Btn.A, 226, 104, 10.5),
            Round(Btn.View, 141, 82, 6), Round(Btn.Menu, 179, 82, 6), Round(Btn.Guide, 160, 60, 8.5)
        };

        // PS4 and PS5 controllers, drawn like a PS5 one.
        const string SonyBumper = "M 63,46 C 68,35 82,28 101,25.5 C 106,24.8 109,27 109,31 C 109,33.5 107.5,35 105,35.2 C 92,36.2 79,40 69,48 C 65,51 61.5,49.5 63,46 Z";
        static readonly Geometry SonyBody = Shape("M 86,36 C 100,31.5 112,31 124,31 L 196,31 C 208,31 220,31.5 234,36 C 262,45 274,72 285,114 C 294,148 298,174 288,187 C 277,201 259,198 249,184 C 241,172 236,159 224,152.5 C 216,148.5 208,148 198,148 L 122,148 C 112,148 104,148.5 96,152.5 C 84,159 79,172 71,184 C 61,198 43,201 32,187 C 22,174 26,148 35,114 C 46,72 58,45 86,36 Z", FrontY);
        static readonly Geometry SonyPanel = Shape("M 114,88 C 113,95 108,99 103,102 C 95,107 93,115 95,125 C 97,137 104,144 114,148 L 206,148 C 216,144 223,137 225,125 C 227,115 225,107 217,102 C 212,99 207,95 206,88 Z", FrontY);
        static readonly Geometry[] SonyLights =
        {
            Shape("M 106.5,40 C 106,52 108.5,72 111.5,88 L 113.5,88 C 111,72 108.7,52 109,40 Z", FrontY),
            Shape("M 106.5,40 C 106,52 108.5,72 111.5,88 L 113.5,88 C 111,72 108.7,52 109,40 Z", FrontY, true)
        };

        static readonly Part[] SonyParts =
        {
            Parts[0], Parts[1], Parts[2], Parts[3],
            new Part { Button = Btn.LB, Shape = Shape(SonyBumper, FrontY), Middle = new Point(79.5, 36.8 + FrontY), Dot = new Point(107, 27 + FrontY), TextSize = 8.5 },
            new Part { Button = Btn.RB, Shape = Shape(SonyBumper, FrontY, true), Middle = new Point(240.5, 36.8 + FrontY), Dot = new Point(256, 45 + FrontY), TextSize = 8.5 },
            new Part { Button = Btn.Touchpad, Shape = Shape("M 118,37 L 202,37 C 207,37 209.3,40 209,44.5 L 205.2,81 C 204.6,86 202,88.5 197,88.5 L 123,88.5 C 118,88.5 115.4,86 114.8,81 L 111,44.5 C 110.7,40 113,37 118,37 Z", FrontY), Middle = new Point(160, 63 + FrontY), Dot = new Point(203, 43 + FrontY) },
            Round(Btn.L3, 122, 122, 19), Round(Btn.R3, 198, 122, 19),
            Key(Btn.Up, 73, 58, 14, 16), Key(Btn.Down, 73, 86, 14, 16), Key(Btn.Left, 58, 73, 16, 14), Key(Btn.Right, 86, 73, 16, 14),
            Round(Btn.Y, 240, 60, 10), Round(Btn.X, 220, 80, 10), Round(Btn.B, 260, 80, 10), Round(Btn.A, 240, 100, 10),
            Key(Btn.View, 96, 45, 7, 12), Key(Btn.Menu, 217, 45, 7, 12), Round(Btn.Guide, 160, 112, 7.5)
        };

        // The front of the controller, for the model in three dimensions. The first two parts are the triggers.
        internal static Geometry BodyOf(bool playStation) { return playStation ? SonyBody : Body; }
        internal static Geometry PanelOf { get { return SonyPanel; } }
        internal static Geometry CrossOf { get { return Cross; } }
        internal static Geometry[] LightsOf { get { return SonyLights; } }
        internal static IEnumerable<KeyValuePair<Btn, Geometry>> PartsOf(bool playStation)
        {
            var all = playStation ? SonyParts : Parts;
            return all.Take(2).Concat(all.Skip(4)).Select(p => new KeyValuePair<Btn, Geometry>(p.Button, p.Shape));
        }

        // The sign of a face button in its colour, in a square of 120.
        internal static void DrawFace(DrawingContext dc, Btn b, bool playStation)
        {
            var color = Ui.Brush(Ui.TintName(b, playStation));
            if (!playStation) { Ui.Centered(dc, Ui.Text(b.ToString(), 92, color), 60, 60); return; }
            dc.PushTransform(new MatrixTransform(8.4, 0, 0, 8.4, 60, 60));
            DrawSymbol(dc, b, new Point(0, 0), new Pen(color, 1.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
            dc.Pop();
        }

        static Part Key(Btn b, double x, double y, double width, double height)
        {
            return new Part { Button = b, Shape = Rounded(new Rect(x, y + FrontY, width, height), 3.5), Middle = new Point(x + width / 2, y + height / 2 + FrontY), Dot = new Point(x + width - 1, y + 1 + FrontY) };
        }

        class RearPart { public string Name; public Geometry Shape; public Point Middle; public double TextSize; }

        // L4 and R4 are under the controller, so they are drawn below it.
        const string Paddle = "M 134,257 L 149,259 C 152,259.5 154,261 154,264 L 154,280 C 154,284 151,286 147,286 L 132,286 C 127,286 125,283 126,279 L 129,261 C 129.6,258 131,256.6 134,257 Z";

        internal static readonly string[] RearNames = { "L4", "R4", "L5", "R5" };
        static readonly RearPart[] RearParts =
        {
            new RearPart { Name = "L4", Shape = Shape(Paddle), Middle = new Point(141, 272), TextSize = 10 },
            new RearPart { Name = "R4", Shape = Shape(Paddle, 0, true), Middle = new Point(179, 272), TextSize = 10 },
            new RearPart { Name = "L5", Shape = Rounded(new Rect(136.5, 49, 13.5, 16), 4), Middle = new Point(143.2, 57), TextSize = 7.5 },
            new RearPart { Name = "R5", Shape = Rounded(new Rect(170, 49, 13.5, 16), 4), Middle = new Point(176.8, 57), TextSize = 7.5 }
        };

        static Geometry Shape(string path, double down = 0, bool mirrored = false)
        {
            var g = Geometry.Parse(path).Clone();
            g.Transform = new MatrixTransform(mirrored ? -1 : 1, 0, 0, 1, mirrored ? W : 0, down);
            g.Freeze();
            return g;
        }

        static Geometry Rounded(Rect r, double radius) { var g = new RectangleGeometry(r, radius, radius); g.Freeze(); return g; }

        static Part Round(Btn b, double x, double y, double r)
        {
            var c = new Point(x, y + FrontY);
            var g = new EllipseGeometry(c, r, r);
            g.Freeze();
            return new Part { Button = b, Shape = g, Middle = c, Dot = new Point(c.X + r * .71, c.Y - r * .71), TextSize = 11 };
        }

        static Part Arm(Btn b, double x, double y)
        {
            return new Part { Button = b, Shape = Rounded(new Rect(x, y + FrontY, 14, 14), 2), Middle = new Point(x + 7, y + 7 + FrontY), Dot = new Point(x + 13, y + 1 + FrontY) };
        }

        static readonly Pen Reach = Tolerance();
        static Pen Tolerance() { var p = new Pen(Brushes.Black, 4); p.Freeze(); return p; }

        Pad input, output;
        bool connected, sending;
        readonly double[] glow = new double[Pad.ButtonCount]; // 1 = just sent, fades out so a turbo stays readable
        double leftSent, rightSent;
        double lastTime;
        Btn? hover;
        string rearHover;
        ICollection<string> rearKnown = new string[0], rearMarked = new string[0], rearDown = new string[0];
        HashSet<Btn> marked = new HashSet<Btn>();
        Pen line, strong, thick, sentRing;
        bool playStation;
        Brush lightBar;
        Part[] parts = Parts;
        RearPart[] rearParts = RearParts;

        internal bool PlayStation
        {
            get { return playStation; }
            set
            {
                playStation = value;
                parts = value ? SonyParts : Parts;
                rearParts = value ? new RearPart[0] : RearParts;
                InvalidateVisual();
            }
        }

        internal Color? LightBar { set { lightBar = value.HasValue && value.Value != Colors.Black ? new SolidColorBrush(value.Value) : null; InvalidateVisual(); } }

        public event Action<Btn> Picked;
        public event Action<string> RearPicked, Hovered;
        public Func<Btn, string> Describe;
        public Func<string, string> DescribeRear;
        internal string Learning { get; private set; }
        internal bool KnowsRear(string name) { return rearKnown.Contains(name); }
        internal int LightOf(Btn b) { return glow[(int)b] > .5 ? 2 : input.IsDown(b) ? 1 : 0; }

        internal void SetRear(ICollection<string> known, ICollection<string> withRule, string learning)
        {
            rearKnown = known;
            rearMarked = withRule;
            Learning = learning;
            InvalidateVisual();
        }

        internal void ShowRear(ICollection<string> down)
        {
            if (down.Count == rearDown.Count && down.All(rearDown.Contains)) return;
            rearDown = down;
            InvalidateVisual();
        }

        public IEnumerable<Btn> Marked { set { marked = new HashSet<Btn>(value); InvalidateVisual(); } }

        // A stick is never perfectly still, so only redraw when something visible changed.
        public void Show(bool isConnected, Pad now, ICollection<Btn> sent, Pad? sentPad, double timeMs)
        {
            double fade = Math.Max(0, timeMs - lastTime) / FadeMs;
            lastTime = timeMs;
            var game = sentPad ?? new Pad();
            bool changed = isConnected != connected || sentPad.HasValue != sending || !Same(now, input) || !Same(game, output);
            for (int i = 0; i < glow.Length; i++)
            {
                double g = sent.Contains((Btn)i) ? 1 : Math.Max(0, glow[i] - fade);
                if (g != glow[i]) { glow[i] = g; changed = true; }
            }
            changed |= Settle(ref leftSent, game.LT, fade) | Settle(ref rightSent, game.RT, fade);
            if (!changed) return;
            connected = isConnected;
            sending = sentPad.HasValue;
            input = now;
            output = game;
            InvalidateVisual();
        }

        static bool Settle(ref double shown, byte level, double fade)
        {
            double v = Math.Max(level / 255.0, shown - fade);
            if (v == shown || v > 0 && Math.Abs(v - shown) < .02) return false;
            shown = v;
            return true;
        }

        static bool Same(Pad a, Pad b)
        {
            const int stick = 1600, trigger = 6;
            return a.Buttons == b.Buttons && Near(a.LX, b.LX, stick) && Near(a.LY, b.LY, stick) && Near(a.RX, b.RX, stick) && Near(a.RY, b.RY, stick)
                && Near(a.LT, b.LT, trigger) && Near(a.RT, b.RT, trigger) && a.IsDown(Btn.LT) == b.IsDown(Btn.LT) && a.IsDown(Btn.RT) == b.IsDown(Btn.RT);
        }
        static bool Near(int a, int b, int step) { return Math.Abs(a - b) < step; }

        double Scale() { return Math.Min(ActualWidth / W, ActualHeight / H); }

        Point OnDrawing(Point p)
        {
            double k = Math.Max(.01, Scale());
            return new Point((p.X - (ActualWidth - W * k) / 2) / k, (p.Y - (ActualHeight - H * k) / 2) / k);
        }

        internal string RearAt(Point p)
        {
            var q = OnDrawing(p);
            var part = rearParts.FirstOrDefault(x => x.Shape.FillContains(q));
            return part == null ? null : part.Name;
        }

        internal Btn? At(Point p)
        {
            var q = OnDrawing(p);
            var part = parts.FirstOrDefault(x => x.Shape.FillContains(q)) ?? parts.FirstOrDefault(x => x.Shape.StrokeContains(Reach, q));
            return part == null ? (Btn?)null : part.Button;
        }

        protected override void OnMouseMove(MouseEventArgs e) { var p = e.GetPosition(this); var rear = RearAt(p); Hover(rear == null ? At(p) : null, rear); }
        protected override void OnMouseLeave(MouseEventArgs e) { Hover(null, null); }

        void Hover(Btn? b, string rear)
        {
            if (b == hover && rear == rearHover) return;
            hover = b;
            rearHover = rear;
            Cursor = b.HasValue || rear != null ? Cursors.Hand : null;
            ToolTip = rear != null ? (DescribeRear != null ? DescribeRear(rear) : null) : b.HasValue && Describe != null ? Describe(b.Value) : null;
            if (Hovered != null) Hovered(rear ?? (b.HasValue ? b.Value.ToString() : null));
            InvalidateVisual();
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            var rear = RearAt(e.GetPosition(this));
            if (rear != null) { if (RearPicked != null) RearPicked(rear); return; }
            var b = At(e.GetPosition(this));
            if (b.HasValue && Picked != null) Picked(b.Value);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double k = Scale();
            if (k <= 0) return;
            if (line == null) { line = Ui.Pen("LineStrong", 1.5); strong = Ui.Pen("Muted", 1.5); thick = Ui.Pen("Text", 2); sentRing = Ui.Pen("Accent", 2); }
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); // receives the mouse everywhere
            dc.PushTransform(new TranslateTransform((ActualWidth - W * k) / 2, (ActualHeight - H * k) / 2));
            dc.PushTransform(new ScaleTransform(k, k));
            if (!connected) dc.PushOpacity(.4);

            dc.DrawGeometry(Ui.Brush("Raised"), line, TopBody);
            dc.DrawGeometry(Ui.Brush("Bg"), line, Port);
            dc.DrawGeometry(Ui.Brush("Raised"), line, playStation ? SonyBody : Body);
            if (playStation)
            {
                dc.DrawGeometry(Ui.Brush("Surface"), Ui.Pen("LineStrong", 1), SonyPanel);
                foreach (var l in SonyLights) dc.DrawGeometry(lightBar ?? Ui.Brush("LineStrong"), null, l);
            }
            else dc.DrawGeometry(Ui.Brush("Bg"), line, Cross);
            foreach (var p in parts)
            {
                if (p.Button == Btn.LT) DrawTrigger(dc, p, input.LT, leftSent);
                else if (p.Button == Btn.RT) DrawTrigger(dc, p, input.RT, rightSent);
                else if (p.Button == Btn.L3) DrawStick(dc, p, input.LX, input.LY, output.LX, output.LY);
                else if (p.Button == Btn.R3) DrawStick(dc, p, input.RX, input.RY, output.RX, output.RY);
                else DrawButton(dc, p);
            }
            foreach (var p in rearParts) DrawRear(dc, p);
            foreach (var p in parts) if (marked.Contains(p.Button)) dc.DrawEllipse(Ui.Brush("Rule"), Ui.Pen("Bg", 1.5), p.Dot, 3.4, 3.4);

            if (!connected) dc.Pop();
            dc.Pop();
            dc.Pop();
        }

        Pen Edge(Btn b) { return hover == b ? strong : line; }
        bool Lit(Btn b) { return input.IsDown(b) || glow[(int)b] > .5; }

        void Light(DrawingContext dc, Btn b, Geometry shape)
        {
            bool down = input.IsDown(b);
            double g = glow[(int)b];
            if (down && g <= 0) dc.DrawGeometry(Ui.Brush("Text"), null, shape);
            if (g > 0) { dc.PushOpacity(g); dc.DrawGeometry(Ui.Brush("Accent"), null, shape); dc.Pop(); }
            if (down) dc.DrawGeometry(null, thick, shape);
        }

        void DrawButton(DrawingContext dc, Part p)
        {
            bool arm = !playStation && p.Button >= Btn.Up && p.Button <= Btn.Right;
            if (!arm) dc.DrawGeometry(Ui.Brush("Bg"), Edge(p.Button), p.Shape);
            else if (hover == p.Button) dc.DrawGeometry(Ui.Brush("LineStrong"), null, p.Shape);
            Light(dc, p.Button, p.Shape);
            if (p.Button > Btn.RB) return;
            var color = Lit(p.Button) ? "OnLight" : p.Button <= Btn.Y ? Ui.TintName(p.Button, playStation) : "Neutral";
            if (playStation && p.Button <= Btn.Y) DrawSymbol(dc, p.Button, p.Middle, Ui.Pen(color, 1.7));
            else Ui.Centered(dc, Ui.Text(TextOf(p.Button), p.TextSize, Ui.Brush(color)), p.Middle.X, p.Middle.Y);
        }

        static readonly string[] SonyShoulders = { "L1", "R1", "L2", "R2" };
        string TextOf(Btn b) { return playStation && b >= Btn.LB && b <= Btn.RT ? SonyShoulders[b - Btn.LB] : b.ToString(); }

        static void DrawSymbol(DrawingContext dc, Btn b, Point c, Pen pen)
        {
            const double r = 4.3;
            if (b == Btn.B) { dc.DrawEllipse(null, pen, c, r, r); return; }
            if (b == Btn.X) { dc.DrawRectangle(null, pen, new Rect(c.X - r + .4, c.Y - r + .4, 2 * r - .8, 2 * r - .8)); return; }
            if (b == Btn.A)
            {
                dc.DrawLine(pen, new Point(c.X - r + .6, c.Y - r + .6), new Point(c.X + r - .6, c.Y + r - .6));
                dc.DrawLine(pen, new Point(c.X + r - .6, c.Y - r + .6), new Point(c.X - r + .6, c.Y + r - .6));
                return;
            }
            Point top = new Point(c.X, c.Y - r - .4), left = new Point(c.X - r - .2, c.Y + r - 1.4), right = new Point(c.X + r + .2, c.Y + r - 1.4);
            dc.DrawLine(pen, top, left);
            dc.DrawLine(pen, left, right);
            dc.DrawLine(pen, right, top);
        }

        void DrawRear(DrawingContext dc, RearPart p)
        {
            bool known = rearKnown.Contains(p.Name), down = rearDown.Contains(p.Name), learning = p.Name == Learning;
            dc.DrawGeometry(Ui.Brush(down ? "Text" : "Bg"), learning ? Ui.Pen("Amber", 2) : rearHover == p.Name ? strong : known ? line : Ui.Pen("LineStrong", 1.2, true), p.Shape);
            if (!known && !learning) dc.PushOpacity(.5);
            Ui.Centered(dc, Ui.Text(p.Name, p.TextSize, down ? Ui.Brush("OnLight") : learning ? Ui.Brush("Amber") : Ui.Neutral), p.Middle.X, p.Middle.Y);
            if (!known && !learning) dc.Pop();
            if (rearMarked.Contains(p.Name)) dc.DrawEllipse(Ui.Brush("Rule"), Ui.Pen("Bg", 1.5), new Point(p.Shape.Bounds.Right - 2, p.Shape.Bounds.Top + 2), 3.4, 3.4);
        }

        void DrawTrigger(DrawingContext dc, Part p, byte level, double sentLevel)
        {
            var r = p.Shape.Bounds;
            double mine = level / 255.0, shown = sentLevel > 0 ? sentLevel : sending ? 0 : mine;
            dc.DrawGeometry(Ui.Brush("Bg"), Edge(p.Button), p.Shape);
            Ui.Centered(dc, Ui.Text(TextOf(p.Button), p.TextSize, Ui.Neutral), p.Middle.X, p.Middle.Y);
            if (shown > 0)
            {
                dc.PushClip(p.Shape);
                dc.PushClip(new RectangleGeometry(new Rect(r.X, r.Bottom - r.Height * shown, r.Width, r.Height * shown)));
                dc.DrawRectangle(Ui.Brush(sentLevel > 0 ? "Accent" : "Text"), null, r);
                Ui.Centered(dc, Ui.Text(TextOf(p.Button), p.TextSize, Ui.Brush("OnLight")), p.Middle.X, p.Middle.Y);
                dc.Pop();
                dc.Pop();
            }
            if (sending && mine > 0 && Math.Abs(mine - shown) > .04)
            {
                dc.PushClip(p.Shape);
                dc.DrawRectangle(Ui.Brush("Text"), null, new Rect(r.X, r.Bottom - r.Height * mine, r.Width, 2));
                dc.Pop();
            }
            if (input.IsDown(p.Button)) dc.DrawGeometry(null, thick, p.Shape);
        }

        void DrawStick(DrawingContext dc, Part p, short x, short y, short sentX, short sentY)
        {
            var c = p.Middle;
            dc.DrawGeometry(Ui.Brush("Bg"), Edge(p.Button), p.Shape);
            double r = p.Shape.Bounds.Width / 2 * KnobPart;
            var knob = new EllipseGeometry(new Point(c.X + x / 32768.0 * StickTravel, c.Y - y / 32768.0 * StickTravel), r, r);
            dc.DrawGeometry(Ui.Brush("LineStrong"), null, knob);
            Light(dc, p.Button, knob);
            if (sending && (sentX != 0 || sentY != 0)) dc.DrawEllipse(null, sentRing, new Point(c.X + sentX / 32768.0 * StickTravel, c.Y - sentY / 32768.0 * StickTravel), r, r);
        }
    }
}
