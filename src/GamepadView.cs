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
        internal const double Ratio = W / H;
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

        // Joy-Con: both of them, then each one held sideways, its rail at the top.
        static readonly Geometry[] JoyBodies =
        {
            Shape("M 131,76 L 104,76 A 34,34 0 0 0 70,110 L 70,246 A 34,34 0 0 0 104,280 L 131,280 A 3,3 0 0 0 134,277 L 134,79 A 3,3 0 0 0 131,76 Z"),
            Shape("M 131,76 L 104,76 A 34,34 0 0 0 70,110 L 70,246 A 34,34 0 0 0 104,280 L 131,280 A 3,3 0 0 0 134,277 L 134,79 A 3,3 0 0 0 131,76 Z", 0, true)
        };
        static readonly Geometry[] JoyRails = { Rounded(new Rect(134, 92, 5, 180), 1.5), Rounded(new Rect(181, 92, 5, 180), 1.5) };
        static readonly Geometry[] HalfBody = { Shape("M 35,110 L 285,110 A 3,3 0 0 1 288,113 L 288,148 A 42,42 0 0 1 246,190 L 74,190 A 42,42 0 0 1 32,148 L 32,113 A 3,3 0 0 1 35,110 Z") };
        static readonly Geometry[] HalfRail = { Rounded(new Rect(46, 102, 228, 8), 2) };

        const string JoyTrigger = "M 73,40 C 71,20 80,7 99,5 L 125,4 C 129,4 131,6 131,10 L 131,37 C 131,40 129,41.5 126,41.5 L 76,42.5 C 74,42.5 73.2,42 73,40 Z";
        const string JoyBumper = "M 71,66 C 71,54 79,48 93,47.5 L 128,47 C 131,47 133,49 133,52 L 133,64 C 133,67 131,68.5 128,68.5 L 75,69.5 C 72,69.5 71,68.5 71,66 Z";

        static readonly Part[] JoyParts =
        {
            new Part { Button = Btn.LT, Shape = Shape(JoyTrigger), Middle = new Point(103, 24), Dot = new Point(128, 8), TextSize = 11 },
            new Part { Button = Btn.RT, Shape = Shape(JoyTrigger, 0, true), Middle = new Point(217, 24), Dot = new Point(241, 12), TextSize = 11 },
            new Part { Button = Btn.LB, Shape = Shape(JoyBumper), Middle = new Point(103, 58), Dot = new Point(130, 50), TextSize = 10 },
            new Part { Button = Btn.RB, Shape = Shape(JoyBumper, 0, true), Middle = new Point(217, 58), Dot = new Point(243, 53), TextSize = 10 },
            Round(Btn.L3, 102, 42, 20), Round(Btn.R3, 218, 94, 20),
            Round(Btn.Up, 102, 77.5, 9), Round(Btn.Down, 102, 110.5, 9), Round(Btn.Left, 85.5, 94, 9), Round(Btn.Right, 118.5, 94, 9),
            Round(Btn.Y, 218, 25.5, 9), Round(Btn.A, 218, 58.5, 9), Round(Btn.X, 201.5, 42, 9), Round(Btn.B, 234.5, 42, 9),
            Key(Btn.View, 116, 1.5, 11, 5), Round(Btn.Menu, 198, 4, 5.5), Key(Btn.Capture, 111, 133, 14, 14), Round(Btn.Guide, 202, 140, 8),
            Key(Btn.LeftSL, 139, 28, 5, 24), Key(Btn.LeftSR, 139, 134, 5, 24), Key(Btn.RightSR, 176, 28, 5, 24), Key(Btn.RightSL, 176, 134, 5, 24)
        };

        static Part[] Half(bool left)
        {
            double stick = left ? 100 : 155, face = left ? 165 : 220, end = left ? 16 : 291, far = left ? 1 : 306;
            var all = new List<Part>
            {
                Key(Btn.LB, 61, 4, 52, 13), Key(Btn.RB, 207, 4, 52, 13), Key(Btn.LT, end, 30, 13, 60), Key(Btn.RT, far, 34, 13, 52), Round(Btn.L3, stick, 62, 24),
                Round(Btn.Y, face, 42, 11), Round(Btn.X, face - 20, 62, 11), Round(Btn.B, face + 20, 62, 11), Round(Btn.A, face, 82, 11), Round(Btn.Menu, left ? 56 : 264, 36, 6),
                left ? Key(Btn.View, 214, 35, 16, 16) : Round(Btn.Guide, 98, 43, 10)
            };
            foreach (var p in all.Take(4)) p.TextSize = 8.5;
            return all.ToArray();
        }

        // Those a hand can try one by one. The one of Windows opens something else.
        internal static List<Btn> ButtonsOf(PadShape kind) { return PartsOf(kind).Select(p => p.Button).Where(b => b != Btn.Guide).Distinct().ToList(); }

        static Part[] PartsOf(PadShape kind)
        {
            return kind == PadShape.Xbox ? Parts : kind == PadShape.PlayStation ? SonyParts : kind == PadShape.JoyCons ? JoyParts : Half(kind == PadShape.LeftJoyCon);
        }

        static Part Key(Btn b, double x, double y, double width, double height)
        {
            return new Part { Button = b, Shape = Rounded(new Rect(x, y + FrontY, width, height), 3.5), Middle = new Point(x + width / 2, y + height / 2 + FrontY), Dot = new Point(x + width - 1, y + 1 + FrontY) };
        }

        class RearPart { public string Name; public Geometry Shape; public Point Middle; public double TextSize; }

        // L4 and R4 are under the controller, so they are drawn below it.
        const string Paddle = "M 134,257 L 149,259 C 152,259.5 154,261 154,264 L 154,280 C 154,284 151,286 147,286 L 132,286 C 127,286 125,283 126,279 L 129,261 C 129.6,258 131,256.6 134,257 Z";

        internal static readonly string[] RearNames = RearMap.Names;
        // Any other button that is not usual, in the order they were found.
        internal static readonly string[] MoreNames = { "B1", "B2", "B3", "B4", "B5", "B6", "B7", "B8" };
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
        ICollection<Btn> proven = new Btn[0];
        ICollection<string> provenRear = new string[0];

        // Painted green for good once they answered.
        internal void Prove(ICollection<Btn> buttons, ICollection<string> rear) { proven = buttons; provenRear = rear; InvalidateVisual(); }

        void Proof(DrawingContext dc, Geometry shape)
        {
            dc.PushOpacity(.32);
            dc.DrawGeometry(Paint("Accent"), null, shape);
            dc.Pop();
            dc.DrawGeometry(null, sentRing, shape);
        }
        PadShape kind;
        Brush lightBar;
        Part[] parts = Parts;
        RearPart[] rearParts = RearParts;

        internal PadShape Kind
        {
            get { return kind; }
            set
            {
                kind = value;
                parts = PartsOf(value);
                rearParts = value == PadShape.Xbox ? RearParts : new RearPart[0];
                InvalidateVisual();
            }
        }
        // Over a game, a rear button that was never found has no place.
        internal bool OnlyKnown;
        // Only what is held or moved: the rest is another drawing under this one, made once.
        internal bool OnlyMoves;

        // Its own colours over a game, those of the window otherwise.
        Dictionary<string, Brush> own;
        readonly Dictionary<string, Pen> ownPens = new Dictionary<string, Pen>();
        internal Dictionary<string, Brush> Own { set { own = value; ownPens.Clear(); line = null; InvalidateVisual(); } }
        Brush Paint(string key) { return own != null ? own[key] : Ui.Brush(key); }
        Pen Stroke(string key, double width, bool dashed = false)
        {
            if (own == null) return Ui.Pen(key, width, dashed);
            Pen pen;
            if (ownPens.TryGetValue(key + width + dashed, out pen)) return pen;
            pen = Ui.Pen(key, width, dashed).Clone();
            pen.Brush = own[key];
            pen.Freeze();
            return ownPens[key + width + dashed] = pen;
        }

        bool AtRest(Btn b)
        {
            if (Lit(b) || Glow(b) > 0) return false;
            if (b == Btn.LT) return input.LT == 0 && leftSent == 0;
            if (b == Btn.RT) return input.RT == 0 && rightSent == 0;
            return b == Btn.L3 ? Centred(input.LX, input.LY) && Centred(output.LX, output.LY) : b != Btn.R3 || Centred(input.RX, input.RY) && Centred(output.RX, output.RY);
        }
        static bool Centred(short x, short y) { return Near(x, 0, 1600) && Near(y, 0, 1600); }

        internal bool PlayStation { get { return kind == PadShape.PlayStation; } }

        internal Color? LightBar { set { lightBar = value.HasValue && value.Value != Colors.Black ? new SolidColorBrush(value.Value) : null; InvalidateVisual(); } }

        public event Action<Btn> Picked;
        public event Action<string> RearPicked, Hovered;
        public Func<Btn, string> Describe;
        public Func<string, string> DescribeRear;
        internal string Learning { get; private set; }
        internal void WithoutRear() { rearParts = new RearPart[0]; InvalidateVisual(); }
        internal bool KnowsRear(string name) { return rearKnown.Contains(name); }
        // The extra buttons are never sent.
        double Glow(Btn b) { return (int)b < glow.Length ? glow[(int)b] : 0; }
        internal int LightOf(Btn b) { return Glow(b) > .5 ? 2 : input.IsDown(b) ? 1 : 0; }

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
            if (line == null) { line = Stroke("LineStrong", 1.5); strong = Stroke("Muted", 1.5); thick = Stroke("Text", 2); sentRing = Stroke("Accent", 2); }
            if (!OnlyMoves) dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); // receives the mouse everywhere
            dc.PushTransform(new TranslateTransform((ActualWidth - W * k) / 2, (ActualHeight - H * k) / 2));
            dc.PushTransform(new ScaleTransform(k, k));
            if (!connected) dc.PushOpacity(.4);

            if (!OnlyMoves) DrawBody(dc);
            foreach (var p in parts)
            {
                if (OnlyMoves && AtRest(p.Button)) continue;
                if (p.Button == Btn.LT) DrawTrigger(dc, p, input.LT, leftSent);
                else if (p.Button == Btn.RT) DrawTrigger(dc, p, input.RT, rightSent);
                else if (p.Button == Btn.L3) DrawStick(dc, p, input.LX, input.LY, output.LX, output.LY);
                else if (p.Button == Btn.R3) DrawStick(dc, p, input.RX, input.RY, output.RX, output.RY);
                else DrawButton(dc, p);
                if (proven.Contains(p.Button)) Proof(dc, p.Shape);
            }
            foreach (var p in rearParts) if (!OnlyMoves || rearDown.Contains(p.Name)) { DrawRear(dc, p); if (provenRear.Contains(p.Name)) Proof(dc, p.Shape); }
            foreach (var p in parts) if (marked.Contains(p.Button)) dc.DrawEllipse(Paint("Rule"), Stroke("Bg", 1.5), p.Dot, 3.4, 3.4);

            if (!connected) dc.Pop();
            dc.Pop();
            dc.Pop();
        }

        void DrawBody(DrawingContext dc)
        {
            if (kind > PadShape.PlayStation)
            {
                foreach (var r in kind == PadShape.JoyCons ? JoyRails : HalfRail) dc.DrawGeometry(Paint("LineStrong"), null, r);
                foreach (var b in kind == PadShape.JoyCons ? JoyBodies : HalfBody) dc.DrawGeometry(Paint("Raised"), line, b);
            }
            else
            {
                dc.DrawGeometry(Paint("Raised"), line, TopBody);
                dc.DrawGeometry(Paint("Bg"), line, Port);
                dc.DrawGeometry(Paint("Raised"), line, PlayStation ? SonyBody : Body);
            }
            if (PlayStation)
            {
                dc.DrawGeometry(Paint("Surface"), Stroke("LineStrong", 1), SonyPanel);
                foreach (var l in SonyLights) dc.DrawGeometry(lightBar ?? Paint("LineStrong"), null, l);
            }
            else if (kind == PadShape.Xbox) dc.DrawGeometry(Paint("Bg"), line, Cross);
        }

        Pen Edge(Btn b) { return hover == b ? strong : line; }
        bool Lit(Btn b) { return input.IsDown(b) || Glow(b) > .5; }

        void Light(DrawingContext dc, Btn b, Geometry shape)
        {
            bool down = input.IsDown(b);
            double g = Glow(b);
            if (down && g <= 0) dc.DrawGeometry(Paint("Text"), null, shape);
            if (g > 0) { dc.PushOpacity(g); dc.DrawGeometry(Paint("Accent"), null, shape); dc.Pop(); }
            if (down) dc.DrawGeometry(null, thick, shape);
        }

        void DrawButton(DrawingContext dc, Part p)
        {
            bool arm = kind == PadShape.Xbox && p.Button >= Btn.Up && p.Button <= Btn.Right;
            if (!arm) dc.DrawGeometry(Paint("Bg"), Edge(p.Button), p.Shape);
            else if (hover == p.Button) dc.DrawGeometry(Paint("LineStrong"), null, p.Shape);
            Light(dc, p.Button, p.Shape);
            if (kind == PadShape.JoyCons && p.Button >= Btn.Up && p.Button <= Btn.Right) dc.DrawGeometry(Paint(Lit(p.Button) ? "OnLight" : "Neutral"), null, Arrow(p));
            if (p.Button > Btn.RB) return;
            var color = Lit(p.Button) ? "OnLight" : p.Button <= Btn.Y ? Ui.TintName(p.Button, PlayStation) : "Neutral";
            if (PlayStation && p.Button <= Btn.Y) DrawSymbol(dc, p.Button, p.Middle, Stroke(color, 1.7));
            else Ui.Centered(dc, Ui.Text(TextOf(p.Button), p.TextSize, Paint(color)), p.Middle.X, p.Middle.Y);
        }

        static Geometry Arrow(Part p)
        {
            var g = Geometry.Parse("M -3.6,1.9 L 0,-3.1 L 3.6,1.9 Z").Clone();
            var t = Matrix.Identity;
            t.Rotate(p.Button == Btn.Right ? 90 : p.Button == Btn.Down ? 180 : p.Button == Btn.Left ? -90 : 0);
            t.Translate(p.Middle.X, p.Middle.Y);
            g.Transform = new MatrixTransform(t);
            return g;
        }

        static readonly string[] SonyShoulders = { "L1", "R1", "L2", "R2" };
        string TextOf(Btn b) { return PlayStation && b >= Btn.LB && b <= Btn.RT ? SonyShoulders[b - Btn.LB] : Labels.HeldNintendo ? Labels.Short(b) : b.ToString(); }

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
            if (OnlyKnown && !rearKnown.Contains(p.Name)) return;
            bool known = rearKnown.Contains(p.Name), down = rearDown.Contains(p.Name), learning = p.Name == Learning;
            dc.DrawGeometry(Paint(down ? "Text" : "Bg"), learning ? Stroke("Amber", 2) : rearHover == p.Name ? strong : known ? line : Stroke("LineStrong", 1.2, true), p.Shape);
            if (!known && !learning) dc.PushOpacity(.5);
            Ui.Centered(dc, Ui.Text(p.Name, p.TextSize, down ? Paint("OnLight") : learning ? Paint("Amber") : Paint("Neutral")), p.Middle.X, p.Middle.Y);
            if (!known && !learning) dc.Pop();
            if (rearMarked.Contains(p.Name)) dc.DrawEllipse(Paint("Rule"), Stroke("Bg", 1.5), new Point(p.Shape.Bounds.Right - 2, p.Shape.Bounds.Top + 2), 3.4, 3.4);
        }

        void DrawTrigger(DrawingContext dc, Part p, byte level, double sentLevel)
        {
            var r = p.Shape.Bounds;
            double mine = level / 255.0, shown = sentLevel > 0 ? sentLevel : sending ? 0 : mine;
            dc.DrawGeometry(Paint("Bg"), Edge(p.Button), p.Shape);
            Ui.Centered(dc, Ui.Text(TextOf(p.Button), p.TextSize, Paint("Neutral")), p.Middle.X, p.Middle.Y);
            if (shown > 0)
            {
                dc.PushClip(p.Shape);
                dc.PushClip(new RectangleGeometry(new Rect(r.X, r.Bottom - r.Height * shown, r.Width, r.Height * shown)));
                dc.DrawRectangle(Paint(sentLevel > 0 ? "Accent" : "Text"), null, r);
                Ui.Centered(dc, Ui.Text(TextOf(p.Button), p.TextSize, Paint("OnLight")), p.Middle.X, p.Middle.Y);
                dc.Pop();
                dc.Pop();
            }
            if (sending && mine > 0 && Math.Abs(mine - shown) > .04)
            {
                dc.PushClip(p.Shape);
                dc.DrawRectangle(Paint("Text"), null, new Rect(r.X, r.Bottom - r.Height * mine, r.Width, 2));
                dc.Pop();
            }
            if (input.IsDown(p.Button)) dc.DrawGeometry(null, thick, p.Shape);
        }

        void DrawStick(DrawingContext dc, Part p, short x, short y, short sentX, short sentY)
        {
            var c = p.Middle;
            dc.DrawGeometry(Paint("Bg"), Edge(p.Button), p.Shape);
            double r = p.Shape.Bounds.Width / 2 * KnobPart;
            var knob = new EllipseGeometry(new Point(c.X + x / 32768.0 * StickTravel, c.Y - y / 32768.0 * StickTravel), r, r);
            dc.DrawGeometry(Paint("LineStrong"), null, knob);
            Light(dc, p.Button, knob);
            if (sending && (sentX != 0 || sentY != 0)) dc.DrawEllipse(null, sentRing, new Point(c.X + sentX / 32768.0 * StickTravel, c.Y - sentY / 32768.0 * StickTravel), r, r);
        }
    }
}
