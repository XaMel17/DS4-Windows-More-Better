using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace MoreBetter
{
    // Which way the controller is held. The gyroscope gives the quick part, gravity keeps it upright.
    public sealed class Attitude
    {
        const double UprightMs = 700, MostGapMs = 250;
        double w = 1, x, y, z, last = -1;

        // Turns like the controller: X to the right, Y through its face, Z towards the player.
        public Quaternion Now { get { return new Quaternion(x, y, z, w); } }

        public void Forget() { last = -1; }

        // The three angles are in radians, around the axes of the room or around those of the controller.
        void Turn(double ax, double ay, double az, bool room)
        {
            double angle = Math.Sqrt(ax * ax + ay * ay + az * az);
            if (angle < 1e-9) return;
            double k = Math.Sin(angle / 2) / angle, c = Math.Cos(angle / 2);
            if (room) Times(c, ax * k, ay * k, az * k, w, x, y, z); else Times(w, x, y, z, c, ax * k, ay * k, az * k);
        }

        void Times(double aw, double ax, double ay, double az, double bw, double bx, double by, double bz)
        {
            Set(aw * bw - ax * bx - ay * by - az * bz, aw * bx + ax * bw + ay * bz - az * by, aw * by - ax * bz + ay * bw + az * bx, aw * bz + ax * by - ay * bx + az * bw);
        }

        void Set(double nw, double nx, double ny, double nz)
        {
            double size = Math.Sqrt(nw * nw + nx * nx + ny * ny + nz * nz);
            w = nw / size; x = nx / size; y = ny / size; z = nz / size;
        }

        // A direction of the controller, seen from the room.
        public Vector3D Seen(double a, double b, double c)
        {
            double tx = 2 * (y * c - z * b), ty = 2 * (z * a - x * c), tz = 2 * (x * b - y * a);
            return new Vector3D(a + w * tx + y * tz - z * ty, b + w * ty + z * tx - x * tz, c + w * tz + x * ty - y * tx);
        }

        public void Feed(double now, Senses s)
        {
            if (!s.HasMotion) { last = -1; return; }
            double ms = now - last;
            bool first = last < 0 || ms > MostGapMs;
            last = now;
            if (first) Set(1, 0, 0, 0);
            else { double k = ms / 1000 * Math.PI / 180; Turn(s.Pitch * k, s.Yaw * k, s.Roll * k, false); }
            double size = Math.Sqrt(s.G[0] * s.G[0] + s.G[1] * s.G[1] + s.G[2] * s.G[2]);
            if (size < .8 || size > 1.2) return; // shaken: gravity can't be told apart
            var up = Seen(s.G[0] / size, s.G[1] / size, s.G[2] / size);
            double far = Math.Acos(Math.Max(-1, Math.Min(1, up.Y))), flat = Math.Sqrt(up.X * up.X + up.Z * up.Z);
            if (flat < 1e-6) { if (up.Y < 0) Turn(Math.PI, 0, 0, true); return; }
            double part = far * (first ? 1 : 1 - Math.Exp(-ms / UprightMs)) / flat;
            Turn(-up.Z * part, 0, up.X * part, true);
        }

        // In radians, to the left.
        public double Heading
        {
            get
            {
                var right = Seen(1, 0, 0);
                if (right.X * right.X + right.Z * right.Z > .1) return Math.Atan2(-right.Z, right.X);
                var front = Seen(0, 0, -1);
                return Math.Atan2(-front.X, -front.Z);
            }
        }

        public void Face() { Turn(0, -Heading, 0, true); }
    }

    // The controller in three dimensions: it turns, leans and presses its buttons like the one in your hands.
    public class PadModel : Border
    {
        const double FieldOfView = 23, BackMs = 70, StickLean = 20, TriggerTurn = 20;

        class Piece
        {
            public Btn? Button;
            public string Rear;
            public SolidColorBrush Skin, Glow;
            public Color Plain;
            public TranslateTransform3D Push;
            public Vector3D Down;
            public AxisAngleRotation3D Lean;
            public bool Lit;
        }

        sealed class Look
        {
            public readonly Model3DGroup Group = new Model3DGroup();
            public readonly List<Piece> Pieces = new List<Piece>();
        }

        readonly Viewport3D view = new Viewport3D { ClipToBounds = true, IsHitTestVisible = false };
        readonly ModelVisual3D holder = new ModelVisual3D();
        readonly QuaternionRotation3D turn = new QuaternionRotation3D();
        readonly PerspectiveCamera camera = new PerspectiveCamera { Position = new Point3D(0, 470, 520), LookDirection = new Vector3D(0, -478, -518), UpDirection = new Vector3D(0, 1, 0), NearPlaneDistance = 200, FarPlaneDistance = 1400 };
        readonly Attitude attitude = new Attitude();
        readonly Dictionary<bool, Look> looks = new Dictionary<bool, Look>();
        Look look;
        double last = -1, back;

        internal Quaternion Shown { get { return turn.Quaternion; } }
        internal bool PlayStation { get; private set; }
        internal int Lit { get { return look == null ? 0 : look.Pieces.Count(p => p.Lit); } }

        public PadModel()
        {
            var lights = new Model3DGroup();
            lights.Children.Add(new AmbientLight(Color.FromRgb(70, 72, 78)));
            lights.Children.Add(new DirectionalLight(Color.FromRgb(190, 190, 190), new Vector3D(.45, -1, -.35)));
            lights.Children.Add(new DirectionalLight(Color.FromRgb(70, 76, 90), new Vector3D(-1, -.25, -.4)));
            lights.Children.Add(new DirectionalLight(Color.FromRgb(90, 90, 96), new Vector3D(.2, .1, 1)));
            view.Children.Add(new ModelVisual3D { Content = lights });
            view.Children.Add(holder);
            holder.Transform = new RotateTransform3D(turn);
            view.Camera = camera;
            Child = view;
            Focusable = false;
            // WPF only knows the width of the view, the height is what matters here.
            SizeChanged += (s, e) => { if (ActualHeight > 0) camera.FieldOfView = 2 * Math.Atan(Math.Tan(FieldOfView * Math.PI / 360) * ActualWidth / ActualHeight) * 180 / Math.PI; };
        }

        public void Recenter()
        {
            if (Motion.Allowed) back = attitude.Heading;
            attitude.Face();
        }

        internal void Show(double now, Senses senses, Pad input, ICollection<string> rear, bool playStation, Color? lightBar)
        {
            attitude.Feed(now, senses);
            if (!Use(playStation)) return;
            back *= last < 0 ? 0 : Math.Exp(-(now - last) / BackMs);
            last = now;
            turn.Quaternion = Math.Abs(back) < .002 ? attitude.Now : new Quaternion(new Vector3D(0, 1, 0), back * 180 / Math.PI) * attitude.Now;
            var accent = ((SolidColorBrush)Ui.Brush("Accent")).Color;
            foreach (var p in look.Pieces)
            {
                bool on = p.Rear != null ? rear.Contains(p.Rear) : p.Button.HasValue && input.IsDown(p.Button.Value);
                if (p.Button == Btn.L3) Lean(p, input.LX, input.LY);
                else if (p.Button == Btn.R3) Lean(p, input.RX, input.RY);
                else if (p.Button == Btn.LT) Pull(p, input.LT);
                else if (p.Button == Btn.RT) Pull(p, input.RT);
                if (on == p.Lit && (!on || p.Skin.Color == accent)) continue;
                p.Lit = on;
                p.Skin.Color = on ? accent : p.Plain;
                p.Glow.Color = on ? Color.FromRgb((byte)(accent.R / 3), (byte)(accent.G / 3), (byte)(accent.B / 3)) : Colors.Black;
                if (p.Push != null) { var d = on ? p.Down : new Vector3D(); p.Push.OffsetX = d.X; p.Push.OffsetY = d.Y; p.Push.OffsetZ = d.Z; }
            }
        }

        static void Lean(Piece p, short x, short y)
        {
            double tilt = StickSettings.Tilt(x, y);
            if (tilt > .02) p.Lean.Axis = new Vector3D(-y, 0, -x);
            p.Lean.Angle = tilt > .02 ? Math.Min(1, tilt) * StickLean : 0;
        }

        static void Pull(Piece p, byte level) { p.Lean.Angle = -TriggerTurn * level / 255.0; }

        // The body takes a moment to compute, so another thread does it.
        static readonly Dictionary<bool, Task<Cushion>> Bodies = new Dictionary<bool, Task<Cushion>>();

        static Task<Cushion> BodyOf(bool playStation)
        {
            Task<Cushion> body;
            if (!Bodies.TryGetValue(playStation, out body)) Bodies[playStation] = body = Task.Run(() => { var b = Maker.Body(playStation); b.Mesh(); return b; });
            return body;
        }

        internal static void Prepare(bool playStation) { BodyOf(playStation).Wait(); }

        bool Use(bool playStation)
        {
            Look wanted;
            if (!looks.TryGetValue(playStation, out wanted))
            {
                var body = BodyOf(playStation);
                if (!body.IsCompleted) return look != null;
                looks[playStation] = wanted = new Maker(playStation, body.Result).Look;
            }
            if (wanted == look) return true;
            if (look == null) Motion.Enter(view, 0, 0);
            look = wanted;
            PlayStation = playStation;
            holder.Content = wanted.Group;
            return true;
        }

        sealed class Maker
        {
            static readonly Color Graphite = Color.FromRgb(0x4A, 0x4F, 0x59), Coal = Color.FromRgb(0x1E, 0x20, 0x25), Slate = Color.FromRgb(0x33, 0x37, 0x3F), White = Color.FromRgb(0xCB, 0xCE, 0xD5), Silver = Color.FromRgb(0xAE, 0xB3, 0xBD), Iron = Color.FromRgb(0x3D, 0x42, 0x4B);
            public readonly Look Look = new Look();
            readonly bool playStation;
            readonly Point middle;
            readonly Cushion body;

            static double Sag(double z) { return -(z > 5 ? .0042 * (z - 5) * (z - 5) : 0) - (z < -35 ? .006 * (z + 35) * (z + 35) : 0); }

            static Point Middle(bool playStation) { var b = GamepadView.BodyOf(playStation).Bounds; return new Point(160, b.Y + b.Height * .47); }

            public static Cushion Body(bool playStation) { return new Cushion(GamepadView.BodyOf(playStation), Middle(playStation), 2, 24, 23, 36, Sag); }

            public Maker(bool playStation, Cushion body)
            {
                this.playStation = playStation;
                this.body = body;
                middle = Middle(playStation);
                Add(body.Mesh(), playStation ? White : Graphite, 40, playStation ? .12 : .25);
                if (playStation)
                {
                    Add(body.Layer(GamepadView.PanelOf, middle, 3, .4), Coal, 30, .2);
                    foreach (var l in GamepadView.LightsOf) { var m = Add(body.Layer(l, middle, 1.2, .9), Color.FromRgb(0x4C, 0x8D, 0xFF), 1, 0); m.Glow.Color = Color.FromRgb(0x20, 0x50, 0xB0); }
                }
                if (!playStation)
                {
                    var cross = GamepadView.CrossOf.Bounds;
                    var c = new Point(cross.X + cross.Width / 2, cross.Y + cross.Height / 2);
                    var at = On(c);
                    Add(new Cushion(GamepadView.CrossOf, c, 1.2, 2, 3.6, 3).Mesh(), Coal, 40, .3, new TranslateTransform3D(at.X, at.Y, at.Z));
                }
                foreach (var part in GamepadView.PartsOf(playStation)) Make(part.Key, part.Value);
                if (!playStation) Paddles();
            }

            Piece Add(MeshGeometry3D mesh, Color color, double shine, double gloss, Transform3D place = null)
            {
                var p = new Piece { Plain = color, Skin = new SolidColorBrush(color), Glow = new SolidColorBrush(Colors.Black) };
                var m = new MaterialGroup();
                m.Children.Add(new DiffuseMaterial(p.Skin));
                m.Children.Add(new EmissiveMaterial(p.Glow));
                if (gloss > 0) m.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromScRgb(1, (float)gloss, (float)gloss, (float)gloss)), shine));
                Look.Group.Children.Add(new GeometryModel3D(mesh, m) { Transform = place ?? Transform3D.Identity });
                return p;
            }

            // Moves with its button. "at" is where it stands on the body.
            Piece Key(MeshGeometry3D mesh, Color color, Btn button, Point3D at, double depth, bool onSlope = true)
            {
                var up = onSlope ? body.Slope(at.X, at.Z) : new Vector3D(0, 1, 0);
                var place = new Transform3DGroup();
                var axis = Vector3D.CrossProduct(new Vector3D(0, 1, 0), up);
                if (axis.Length > 1e-6) place.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(axis, Math.Asin(Math.Min(1, axis.Length)) * 180 / Math.PI)));
                place.Children.Add(new TranslateTransform3D(at.X, at.Y, at.Z));
                var push = new TranslateTransform3D();
                place.Children.Add(push);
                var p = Add(mesh, color, 50, .35, place);
                p.Button = button;
                p.Push = push;
                p.Down = up * -depth;
                Look.Pieces.Add(p);
                return p;
            }

            Point3D On(Point drawn) { double x = drawn.X - middle.X, z = drawn.Y - middle.Y; return new Point3D(x, body.Top(x, z), z); }

            void Make(Btn b, Geometry shape)
            {
                var r = shape.Bounds;
                var c = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
                var at = On(c);
                double size = r.Width / 2;
                if (b == Btn.L3 || b == Btn.R3) { Stick(b, c, at, size); return; }
                if (b == Btn.LT || b == Btn.RT) { Trigger(b); return; }
                if (b == Btn.LB || b == Btn.RB)
                {
                    var bumper = new Cushion(shape, middle, 1.8, 7, 9, 12, z => Sag(z) + 2);
                    var p = Add(bumper.Mesh(), playStation ? Silver : Slate, 40, .3, new TranslateTransform3D());
                    p.Button = b;
                    p.Push = (TranslateTransform3D)((GeometryModel3D)Look.Group.Children[Look.Group.Children.Count - 1]).Transform;
                    p.Down = new Vector3D(0, -2.5, 1);
                    Look.Pieces.Add(p);
                    return;
                }
                if (b == Btn.Touchpad) { at.Y += .3; Key(new Cushion(shape, c, 2.4, 3, 2.2, 2).Mesh(), White, b, at, 1); return; }
                if (b <= Btn.Y)
                {
                    Key(Lathe.Mesh(0, 5.6, size * .55, 5.4, size * .85, 4.6, size, 3, size, -3), playStation ? Silver : Slate, b, at, 2.4);
                    Letter(b, at, size);
                    return;
                }
                if (b >= Btn.Up && b <= Btn.Right) { Key(new Cushion(shape, c, playStation ? 1.2 : 1, playStation ? 2.4 : 1.6, playStation ? 4 : 5, 3).Mesh(), playStation ? Silver : Slate, b, at, 1.8); return; }
                if (shape is EllipseGeometry) Key(Lathe.Mesh(0, 2.4, size * .8, 2.1, size, 1, size, -2), playStation ? Coal : b == Btn.Guide ? Silver : Slate, b, at, 1);
                else Key(new Cushion(shape, c, .8, 1.6, 2, 2).Mesh(), Silver, b, at, 1);
            }

            void Letter(Btn b, Point3D at, double size)
            {
                var drawing = new DrawingVisual();
                using (var dc = drawing.RenderOpen()) GamepadView.DrawFace(dc, b, playStation);
                var picture = new RenderTargetBitmap(120, 120, 96, 96, PixelFormats.Pbgra32);
                picture.Render(drawing);
                picture.Freeze();
                double s = size * .72;
                var quad = new MeshGeometry3D
                {
                    Positions = new Point3DCollection { new Point3D(-s, 5.9, -s), new Point3D(s, 5.9, -s), new Point3D(s, 5.9, s), new Point3D(-s, 5.9, s) },
                    TextureCoordinates = new PointCollection { new Point(0, 0), new Point(1, 0), new Point(1, 1), new Point(0, 1) },
                    TriangleIndices = new Int32Collection { 0, 3, 2, 0, 2, 1 }
                };
                var model = (GeometryModel3D)Look.Group.Children[Look.Group.Children.Count - 1];
                var ink = new MaterialGroup();
                ink.Children.Add(new DiffuseMaterial(new ImageBrush(picture)));
                Look.Group.Children.Add(new GeometryModel3D(quad, ink) { Transform = model.Transform });
            }

            void Stick(Btn b, Point drawn, Point3D at, double size)
            {
                Add(body.Layer(new EllipseGeometry(drawn, size + 2.2, size + 2.2), middle, 1.6, .6), playStation ? Slate : Silver, 40, .3);
                Add(body.Layer(new EllipseGeometry(drawn, size, size), middle, 1.6, 1), Color.FromRgb(0x12, 0x13, 0x16), 1, 0);
                double r = size * .74;
                var lean = new AxisAngleRotation3D(new Vector3D(1, 0, 0), 0);
                var push = new TranslateTransform3D();
                var place = new Transform3DGroup();
                place.Children.Add(push);
                place.Children.Add(new RotateTransform3D(lean, new Point3D(0, -6, 0)));
                place.Children.Add(new TranslateTransform3D(at.X, at.Y, at.Z));
                var p = Add(Lathe.Mesh(0, 14, r * .62, 14, r * .8, 16, r * .93, 16.4, r, 15.2, r, 12.6, r * .62, 10.5, r * .5, -4), playStation ? Slate : Color.FromRgb(0x2A, 0x2D, 0x34), 30, .25, place);
                p.Button = b;
                p.Push = push;
                p.Down = new Vector3D(0, -2.5, 0);
                p.Lean = lean;
                Look.Pieces.Add(p);
            }

            void Trigger(Btn b)
            {
                double side = b == Btn.LT ? -1 : 1, front = -middle.Y + GamepadView.BodyOf(playStation).Bounds.Y;
                var outline = new RectangleGeometry(new Rect(-22, -20, 44, 40), 15, 15);
                var lean = new AxisAngleRotation3D(new Vector3D(1, 0, 0), 0);
                var place = new Transform3DGroup();
                place.Children.Add(new RotateTransform3D(lean, new Point3D(0, 6, 16)));
                place.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0, 1, 0), side * -9)));
                place.Children.Add(new TranslateTransform3D(side * 74, -19, front + 9));
                var p = Add(new Cushion(outline, new Point(0, 0), 2, 9, 11, 17, z => z < 0 ? -.016 * z * z : 0).Mesh(), playStation ? Slate : Iron, 40, .35, place);
                p.Button = b;
                p.Lean = lean;
                Look.Pieces.Add(p);
            }

            // L4 and R4 are underneath, L5 and R5 between the bumpers.
            void Paddles()
            {
                foreach (var name in GamepadView.RearNames)
                {
                    double side = name[0] == 'L' ? -1 : 1;
                    bool under = name[1] == '4';
                    var outline = under ? new RectangleGeometry(new Rect(-8, -20, 16, 40), 7, 7) : new RectangleGeometry(new Rect(-8, -5, 16, 10), 4, 4);
                    var place = new Transform3DGroup();
                    if (under) place.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0, 1, 0), side * 24)));
                    double z = under ? 22 : GamepadView.BodyOf(false).Bounds.Y - middle.Y + 1;
                    place.Children.Add(new TranslateTransform3D(side * (under ? 52 : 13), under ? -37 : -10, z));
                    var p = Add(new Cushion(outline, new Point(0, 0), under ? 1.6 : 1.2, 4, 4, under ? 5 : 4).Mesh(), Silver, 40, .3, place);
                    p.Rear = name;
                    Look.Pieces.Add(p);
                }
            }
        }
    }
}
