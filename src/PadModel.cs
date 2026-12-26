using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace MoreBetter
{
    public enum PadShape { Xbox, PlayStation, JoyCons, LeftJoyCon, RightJoyCon, Phone }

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
    // The shapes are in ui\xbox.pad and ui\ps5.pad, their authors are in the README. The phone is made in PhoneModel.cs.
    public partial class PadModel : Border
    {
        const double FieldOfView = 26, BackMs = 70, StickLean = 18, TriggerTurn = 16, KnobMove = 10;

        class Piece
        {
            public Btn? Button;
            public string Rear;
            public SolidColorBrush Skin, Glow;
            public Color Plain;
            public TranslateTransform3D Push;
            public Vector3D Down;
            public AxisAngleRotation3D Lean;
            public bool Lit, Slides;
        }

        sealed class Look
        {
            public readonly Model3DGroup Group = new Model3DGroup();
            public readonly List<Piece> Pieces = new List<Piece>(), Lights = new List<Piece>();
            public readonly Dictionary<string, GeometryModel3D> Rears = new Dictionary<string, GeometryModel3D>();
            // The letters on the screen of a phone, those of the controller it plays as.
            public ImageBrush Labels;
            public bool? Sony;
        }

        readonly Viewport3D view = new Viewport3D { ClipToBounds = true, IsHitTestVisible = false };
        readonly ModelVisual3D holder = new ModelVisual3D();
        readonly QuaternionRotation3D turn = new QuaternionRotation3D();
        readonly PerspectiveCamera camera = new PerspectiveCamera { Position = new Point3D(0, 470, 520), LookDirection = new Vector3D(0, -472, -524), UpDirection = new Vector3D(0, 1, 0), NearPlaneDistance = 200, FarPlaneDistance = 1400 };
        readonly Attitude attitude = new Attitude();
        readonly Dictionary<PadShape, Look> looks = new Dictionary<PadShape, Look>();
        Look look;
        double last = -1, back;

        internal Quaternion Shown { get { return turn.Quaternion; } }
        internal PadShape Kind { get; private set; }
        internal int Lit { get { return look == null ? 0 : look.Pieces.Where(p => p.Lit).Select(p => p.Rear ?? p.Button.ToString()).Distinct().Count(); } }

        public PadModel()
        {
            var lights = new Model3DGroup();
            lights.Children.Add(new AmbientLight(Color.FromRgb(66, 68, 74)));
            lights.Children.Add(new DirectionalLight(Color.FromRgb(186, 186, 188), new Vector3D(.45, -1, -.35)));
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

        // Another controller: start again from how it is held.
        public void Forget() { attitude.Forget(); }

        // "rear": the rear buttons held. "has": those that this controller has.
        internal void Show(double now, Senses senses, Pad input, ICollection<string> rear, ICollection<string> has, PadShape kind, Color? lightBar)
        {
            attitude.Feed(now, senses);
            if (!Use(kind)) return;
            back *= last < 0 ? 0 : Math.Exp(-(now - last) / BackMs);
            last = now;
            turn.Quaternion = Math.Abs(back) < .002 ? attitude.Now : new Quaternion(new Vector3D(0, 1, 0), back * 180 / Math.PI) * attitude.Now;
            foreach (var r in look.Rears)
                if (look.Group.Children.Contains(r.Value) != has.Contains(r.Key))
                    if (has.Contains(r.Key)) look.Group.Children.Add(r.Value); else look.Group.Children.Remove(r.Value);
            if (look.Labels != null && look.Sony != Labels.PlayStation) { look.Sony = Labels.PlayStation; look.Labels.ImageSource = PhoneMaker.Labels(Labels.PlayStation); }
            foreach (var l in look.Lights) Paint(l, lightBar ?? Color.FromRgb(0x4C, 0x8D, 0xFF), .75);
            var accent = ((SolidColorBrush)Ui.Brush("Accent")).Color;
            foreach (var p in look.Pieces)
            {
                bool on = p.Rear != null ? rear.Contains(p.Rear) : p.Button.HasValue && input.IsDown(p.Button.Value);
                if (p.Slides) Slide(p, p.Button == Btn.L3 ? input.LX : input.RX, p.Button == Btn.L3 ? input.LY : input.RY);
                else if (p.Button == Btn.L3) Lean(p, input.LX, input.LY);
                else if (p.Button == Btn.R3) Lean(p, input.RX, input.RY);
                else if (p.Button == Btn.LT && p.Lean != null) Pull(p, input.LT);
                else if (p.Button == Btn.RT && p.Lean != null) Pull(p, input.RT);
                if (on == p.Lit && (!on || p.Skin.Color == accent)) continue;
                p.Lit = on;
                Paint(p, on ? accent : p.Plain, on ? .33 : 0);
                if (p.Push != null && !p.Slides) { var d = on ? p.Down : new Vector3D(); p.Push.OffsetX = d.X; p.Push.OffsetY = d.Y; p.Push.OffsetZ = d.Z; }
            }
        }

        static void Paint(Piece p, Color c, double glow)
        {
            if (p.Skin.Color == c) return;
            p.Skin.Color = c;
            p.Glow.Color = Color.FromRgb((byte)(c.R * glow), (byte)(c.G * glow), (byte)(c.B * glow));
        }

        static void Lean(Piece p, short x, short y)
        {
            double tilt = StickSettings.Tilt(x, y);
            if (tilt > .02) p.Lean.Axis = new Vector3D(-y, 0, -x);
            p.Lean.Angle = tilt > .02 ? Math.Min(1, tilt) * StickLean : 0;
        }

        // Drawn on a screen, a stick doesn't lean.
        static void Slide(Piece p, short x, short y) { p.Push.OffsetX = x / 32767.0 * KnobMove; p.Push.OffsetZ = -y / 32767.0 * KnobMove; }

        static void Pull(Piece p, byte level) { p.Lean.Angle = -TriggerTurn * level / 255.0; }

        class Shape { public string Name, Color, Role; public MeshGeometry3D Mesh; }

        // Unpacking takes a moment, so another thread does it.
        static readonly Dictionary<PadShape, Task<List<Shape>>> Shapes = new Dictionary<PadShape, Task<List<Shape>>>();
        static readonly string[] Files = { "xbox.pad", "ps5.pad", "joycons.pad", "joyleft.pad", "joyright.pad" };

        static Task<List<Shape>> ShapesOf(PadShape kind)
        {
            Task<List<Shape>> shapes;
            if (!Shapes.TryGetValue(kind, out shapes)) Shapes[kind] = shapes = Task.Run(() => kind == PadShape.Phone ? PhoneMaker.Make() : Load(Files[(int)kind]));
            return shapes;
        }

        internal static void Prepare(PadShape kind) { ShapesOf(kind).Wait(); }

        static List<Shape> Load(string file)
        {
            var list = new List<Shape>();
            using (var packed = typeof(PadModel).Assembly.GetManifestResourceStream(file))
            using (var r = new BinaryReader(new DeflateStream(packed, CompressionMode.Decompress)))
                for (int left = r.ReadUInt16(); left > 0; left--)
                {
                    var s = new Shape { Name = r.ReadString(), Color = r.ReadString(), Role = r.ReadString() };
                    s.Mesh = ReadMesh(r);
                    list.Add(s);
                }
            return list;
        }

        // Each value is kept as the difference with the one before, low bytes first, which packs much better.
        static MeshGeometry3D ReadMesh(BinaryReader r)
        {
            int points = r.ReadUInt16(), corners = r.ReadInt32() * 3;
            var at = new[] { Column(r, points), Column(r, points), Column(r, points) };
            byte[] across = r.ReadBytes(points), along = r.ReadBytes(points);
            var places = new Point3DCollection(points);
            var normals = new Vector3DCollection(points);
            short x = 0, y = 0, z = 0;
            sbyte a = 0, b = 0;
            for (int i = 0; i < points; i++)
            {
                x += (short)at[0][i]; y += (short)at[1][i]; z += (short)at[2][i];
                a += (sbyte)across[i]; b += (sbyte)along[i];
                places.Add(new Point3D(x / 128.0, y / 128.0, z / 128.0));
                double nx = a / 127.0, nz = b / 127.0, ny = 1 - Math.Abs(nx) - Math.Abs(nz);
                if (ny < 0) { double t = nx; nx = (1 - Math.Abs(nz)) * (nx < 0 ? -1 : 1); nz = (1 - Math.Abs(t)) * (nz < 0 ? -1 : 1); }
                var n = new Vector3D(nx, ny, nz);
                n.Normalize();
                normals.Add(n);
            }
            var steps = Column(r, corners);
            var order = new Int32Collection(corners);
            int next = 0;
            foreach (var step in steps) { order.Add(next - step); if (step == 0) next++; }
            var mesh = new MeshGeometry3D { Positions = places, Normals = normals, TriangleIndices = order };
            mesh.Freeze();
            return mesh;
        }

        static ushort[] Column(BinaryReader r, int count)
        {
            byte[] low = r.ReadBytes(count), high = r.ReadBytes(count);
            var all = new ushort[count];
            for (int i = 0; i < count; i++) all[i] = (ushort)(low[i] | high[i] << 8);
            return all;
        }

        bool Use(PadShape kind)
        {
            Look wanted;
            if (!looks.TryGetValue(kind, out wanted))
            {
                var shapes = ShapesOf(kind);
                if (!shapes.IsCompleted) return look != null;
                looks[kind] = wanted = new Maker(kind, shapes.Result).Look;
            }
            if (wanted == look) return true;
            if (look == null) Motion.Enter(view, 0, 0);
            look = wanted;
            Kind = kind;
            holder.Content = wanted.Group;
            return true;
        }

        sealed class Maker
        {
            static readonly Dictionary<string, Color> Xbox = new Dictionary<string, Color>
            {
                { "shell", Rgb(0x4A4F59) }, { "back", Rgb(0x34383F) }, { "rim", Rgb(0x1E2025) }, { "cross", Rgb(0x1E2025) }, { "stick", Rgb(0x23262C) }, { "grip", Rgb(0x2E323A) },
                { "bumper", Rgb(0x33373F) }, { "trigger", Rgb(0x3D424B) }, { "key", Rgb(0x23262C) }, { "symbol", Rgb(0xC8CDD4) }, { "home", Rgb(0xD7DCE4) }, { "rear", Rgb(0xAEB3BD) }
            };
            static readonly Dictionary<string, Color> Sony = new Dictionary<string, Color>
            {
                { "shell", Rgb(0xD5D8DE) }, { "back", Rgb(0xC6C9D0) }, { "pad", Rgb(0xD5D8DE) }, { "front", Rgb(0x1E2025) }, { "light", Rgb(0) }, { "stick", Rgb(0x2A2D34) }, { "grip", Rgb(0x33373F) },
                { "bumper", Rgb(0xBFC3CB) }, { "trigger", Rgb(0xBFC3CB) }, { "key", Rgb(0xC6C9D0) }, { "symbol", Rgb(0x7A808C) }, { "rear", Rgb(0x6A707C) }
            };

            static readonly Dictionary<string, Color> Nintendo = new Dictionary<string, Color>
            {
                { "left", Rgb(0x12A9CF) }, { "right", Rgb(0xE8463A) }, { "rail", Rgb(0x4A4F5A) }, { "stick", Rgb(0x3A3F49) }, { "grip", Rgb(0x2B2E35) },
                { "bumper", Rgb(0x3D424C) }, { "key", Rgb(0x30343C) }, { "symbol", Rgb(0xD7DCE4) }, { "led", Rgb(0x6EE16E) }
            };

            static readonly Dictionary<string, Color> Phone = new Dictionary<string, Color>
            {
                { "frame", Rgb(0xA9AFBA) }, { "side", Rgb(0xB9BFCA) }, { "line", Rgb(0x6E7480) }, { "back", Rgb(0x4C5870) }, { "glass", Rgb(0x050608) }, { "screen", Rgb(0) }, { "labels", Rgb(0) }, { "port", Rgb(0x14161A) },
                { "island", Rgb(0x5A6780) }, { "ring", Rgb(0xC3C9D4) }, { "lens", Rgb(0x08090C) }, { "iris", Rgb(0x1E2B57) }, { "spark", Rgb(0x9DB4FF) }, { "flash", Rgb(0xF3EBD6) },
                { "key", Rgb(0x343C4A) }, { "knob", Rgb(0x6B7587) }, { "letterTop", Rgb(0x545D6D) }
            };
            // How much it shines, and how sharply.
            static readonly Dictionary<string, double[]> Polish = new Dictionary<string, double[]>
            {
                { "frame", new[] { .85, 34 } }, { "side", new[] { .85, 34 } }, { "back", new[] { .5, 26 } }, { "glass", new[] { .9, 80.0 } }, { "screen", new[] { .13, 40 } }, { "island", new[] { .6, 30.0 } },
                { "ring", new[] { .9, 30 } }, { "lens", new[] { .95, 60 } }, { "iris", new[] { .8, 40.0 } }, { "key", new[] { .16, 30 } }, { "knob", new[] { .4, 24 } }, { "letterTop", new[] { .1, 30.0 } }
            };

            public readonly Look Look = new Look();
            readonly PadShape kind;
            readonly Dictionary<Btn, Transform3D> places = new Dictionary<Btn, Transform3D>();
            readonly Dictionary<Btn, Piece> sticks = new Dictionary<Btn, Piece>();

            static Color Rgb(int c) { return Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c); }

            public Maker(PadShape kind, List<Shape> shapes)
            {
                this.kind = kind;
                foreach (var s in shapes) Make(s, shapes);
            }

            Piece Add(Shape s, Color color, Transform3D place)
            {
                bool shell = s.Role.Length == 0, dull = s.Color == "back" || s.Color == "front" || s.Color == "symbol";
                double gloss = s.Color == "cross" ? .5 : dull ? .06 : shell ? .14 : .28, shine = shell ? 24 : 45;
                var p = new Piece { Plain = color, Skin = new SolidColorBrush(color), Glow = new SolidColorBrush(Colors.Black) };
                var m = new MaterialGroup();
                m.Children.Add(new DiffuseMaterial(p.Skin));
                m.Children.Add(new EmissiveMaterial(p.Glow));
                double[] polish;
                if (kind == PadShape.Phone && Polish.TryGetValue(s.Color, out polish)) { gloss = polish[0]; shine = polish[1]; }
                m.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromScRgb(1, (float)gloss, (float)gloss, (float)gloss)), shine));
                if (s.Color == "screen") m.Children.Insert(1, new EmissiveMaterial(new ImageBrush(PhoneMaker.Wallpaper())));
                if (s.Color == "labels")
                {
                    Look.Labels = new ImageBrush();
                    m = new MaterialGroup();
                    m.Children.Add(new EmissiveMaterial(Look.Labels));
                }
                var model = new GeometryModel3D(s.Mesh, m) { Transform = place ?? Transform3D.Identity };
                if (s.Color == "rear") Look.Rears[s.Role] = model; else Look.Group.Children.Add(model);
                return p;
            }

            static Vector3D Outward(MeshGeometry3D mesh)
            {
                var sum = new Vector3D();
                foreach (var n in mesh.Normals) sum += n;
                sum.Normalize();
                return sum;
            }

            void Make(Shape s, List<Shape> all)
            {
                Btn b;
                bool button = Enum.TryParse(s.Role, out b) && s.Role.Length > 0;
                Color color;
                bool known = (kind == PadShape.Xbox ? Xbox : kind == PadShape.PlayStation ? Sony : kind == PadShape.Phone ? Phone : Nintendo).TryGetValue(s.Color, out color);
                if (!known || kind == PadShape.PlayStation && button && s.Color == "symbol" && b <= Btn.Y) color = ((SolidColorBrush)Ui.Brush(Ui.TintName(b, kind == PadShape.PlayStation))).Color;
                if (s.Color == "light") { Look.Lights.Add(Add(s, color, null)); return; }
                if (s.Color == "symbol" || s.Color.StartsWith("letter"))
                {
                    Transform3D under = null;
                    if (button) places.TryGetValue(b, out under);
                    var top = Add(s, color, under);
                    // The top of a stick drawn on a screen goes and lights up with it.
                    if (s.Color == "letterTop") { top.Button = b; top.Slides = true; top.Push = sticks[b].Push; Look.Pieces.Add(top); }
                    return;
                }
                if (s.Role.Length == 0) { Add(s, color, null); return; }
                var box = s.Mesh.Bounds;
                var push = new TranslateTransform3D();
                var place = new Transform3DGroup();
                place.Children.Add(push);
                AxisAngleRotation3D lean = null;
                if (s.Color == "grip")
                {
                    // It moves with its stick.
                    Join(s, color, b);
                    return;
                }
                if (s.Color == "stick" || s.Color == "trigger")
                {
                    lean = new AxisAngleRotation3D(new Vector3D(1, 0, 0), 0);
                    var hinge = s.Color == "stick" ? new Point3D(box.X + box.SizeX / 2, box.Y, box.Z + box.SizeZ / 2) : new Point3D(0, box.Y + box.SizeY * .85, box.Z + box.SizeZ);
                    place.Children.Add(new RotateTransform3D(lean, hinge));
                }
                var p = Add(s, color, place);
                if (button) p.Button = b; else p.Rear = s.Role;
                if (s.Color != "trigger") p.Push = push;
                p.Slides = s.Color == "knob";
                p.Lean = lean;
                p.Down = s.Color == "stick" ? new Vector3D(0, -2.5, 0) : Outward(s.Mesh) * -(s.Color == "home" || s.Color == "pad" || kind == PadShape.Phone ? .8 : s.Color == "rear" ? 1.8 : s.Color == "cross" ? 1.6 : 2.2);
                if (button) places[b] = place;
                if (s.Color == "stick" || p.Slides) sticks[b] = p;
                Look.Pieces.Add(p);
            }

            void Join(Shape s, Color color, Btn b)
            {
                var stick = sticks[b];
                var p = Add(s, color, places[b]);
                p.Button = b;
                p.Push = stick.Push;
                p.Down = stick.Down;
                p.Lean = stick.Lean;
                Look.Pieces.Add(p);
            }
        }
    }
}
