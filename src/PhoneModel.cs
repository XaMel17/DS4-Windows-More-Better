using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace MoreBetter
{
    // A phone held sideways, its screen lit with the page it shows. Made of rounded slabs, in millimetres, then as wide as the controllers.
    public partial class PadModel
    {
        static class PhoneMaker
        {
            const double Wide = 154, Deep = 76, Thick = 9, Face = Thick / 2, Border = 3.4, Bend = 14;
            const double Unit = (Deep - 2 * Border) / 100, Right = (Wide - 2 * Border) / Unit / 2; // the units of the page: a hundredth of the height of the screen
            const double Scale = 1.7;
            const int Corner = 12, Curve = 6, Rings = 9;
            const double Dense = 3.2; // points of the picture for one of these units
            static readonly double SideX = 2 * Right - 32;

            public static List<Shape> Make()
            {
                var all = new List<Shape>
                {
                    New("frame", "", Slab(0, 0, Wide, Deep, Bend, -Face, Face, 3.4, true)),
                    New("back", "", Slab(0, 0, Wide - 3, Deep - 3, Bend - 1.5, -Face - .5, 0, .5, true)),
                    New("glass", "", Slab(0, 0, Wide - 3, Deep - 3, Bend - 1.5, 0, Face + .5, .5, false)),
                    New("screen", "", Sheet(Face + .55)),
                    New("island", "", Slab(-57, -17.5, 32, 33, 9, -Face - 2.6, -Face, 1.4, true)),
                    New("port", "", OnEnd(Slab(0, 0, 3, 9, 1.5, Wide / 2 - 1, Wide / 2 + .06, .05, false), 1)),
                    New("side", "", Slab(-30, -Deep / 2, 12, 1.8, .8, -1.5, 1.5, .7, true)),
                    New("side", "", Slab(-8, -Deep / 2, 24, 1.8, .8, -1.5, 1.5, .7, true))
                };
                foreach (var at in new[] { new Point(-64.5, -25), new Point(-64.5, -10), new Point(-50.5, -17.5) })
                {
                    Lens(all, "ring", at.X, at.Y, 6.4, 3.8); Lens(all, "lens", at.X, at.Y, 5.4, 4); Lens(all, "iris", at.X, at.Y, 2.9, 4.1); Lens(all, "spark", at.X - 1, at.Y - 1, .8, 4.2);
                }
                Lens(all, "flash", -48, -29, 1.7, 2.9);
                for (int i = 0; i < 5; i++)
                    foreach (int side in new[] { -1, 1 })
                        all.Add(New("port", "", OnEnd(Slab(0, side * (11 + i * 2.6), 1.4, 1.4, .7, Wide / 2 - 1, Wide / 2 + .06, .05, false), 1)));
                foreach (int x in new[] { -1, 1 })
                    foreach (int z in new[] { -1, 1 })
                        all.Add(New("line", "", Slab(x * 58, z * (Deep / 2 - .95), 1.5, 2, .05, -1.2, 1.2, .02, true)));

                Key(all, "LT", 8, 3, 28, 17, 5); Key(all, "LB", 38, 3, 22, 17, 5);
                Key(all, "RT", 2 * Right - 36, 3, 28, 17, 5); Key(all, "RB", 2 * Right - 60, 3, 22, 17, 5);
                Key(all, "View", Right - 35, 3, 22, 12, 6); Key(all, "Guide", Right - 11, 3, 22, 12, 6); Key(all, "Menu", Right + 13, 3, 22, 12, 6);
                Key(all, "Up", 71.2, 59.5, 11.6, 13, 2.4); Key(all, "Down", 71.2, 84.5, 11.6, 13, 2.4); Key(all, "Left", 58, 72.7, 13, 11.6, 2.4); Key(all, "Right", 83, 72.7, 13, 11.6, 2.4);
                Key(all, "Y", SideX - 8.6, 47.4, 17.2, 17.2, 8.6); Key(all, "A", SideX - 8.6, 77.4, 17.2, 17.2, 8.6); Key(all, "X", SideX - 23.6, 62.4, 17.2, 17.2, 8.6); Key(all, "B", SideX + 6.4, 62.4, 17.2, 17.2, 8.6);
                Knob(all, "L3", 32, 71, 11); Knob(all, "R3", 2 * Right - 77, 79, 8.3);
                all.Add(New("labels", "", Sheet(Face + 2.1)));
                return all;
            }

            static Shape New(string color, string role, MeshGeometry3D mesh) { return new Shape { Name = color, Color = color, Role = role, Mesh = mesh }; }

            // Placed as in the page: from the left and the top of the screen.
            static MeshGeometry3D On(double left, double top, double wide, double high, double radius, double from, double to, double edge)
            {
                return Slab((left + wide / 2 - Right) * Unit, (top + high / 2 - 50) * Unit, wide * Unit, high * Unit, radius * Unit, Face + from, Face + to, edge, false);
            }

            static void Key(List<Shape> all, string button, double left, double top, double wide, double high, double radius) { all.Add(New("key", button, On(left, top, wide, high, radius, .3, 2, .8))); }

            static void Knob(List<Shape> all, string button, double x, double y, double radius)
            {
                all.Add(New("knob", button, On(x - radius, y - radius, 2 * radius, 2 * radius, radius, .3, 3.6, 1.5)));
                all.Add(New("letterTop", button, On(x - radius * .66, y - radius * .66, radius * 1.32, radius * 1.32, radius * .66, 3, 3.9, .25)));
            }

            static void Lens(List<Shape> all, string color, double x, double z, double radius, double far) { all.Add(New(color, "", Slab(x, z, 2 * radius, 2 * radius, radius, -Face - far, -Face - 1, .3, true))); }

            // Its outline is turned around, its edges are rounded.
            static MeshGeometry3D Slab(double x, double z, double wide, double deep, double radius, double low, double high, double edge, bool below)
            {
                radius = Math.Min(radius, Math.Min(wide, deep) / 2);
                edge = Math.Min(edge, Math.Min(radius, (high - low) / (below ? 2 : 1)));
                var mesh = new MeshGeometry3D();
                int around = 4 * (Corner + 1), rows = 0;
                var steps = new List<double[]>(); // out, up, height, moved in
                for (int i = 0; i <= Curve; i++) { double a = Math.PI / 2 * (1 - (double)i / Curve); steps.Add(new[] { Math.Cos(a), Math.Sin(a), high - edge + edge * Math.Sin(a), edge - edge * Math.Cos(a) }); }
                if (!below) steps.Add(new[] { 1, 0, low, 0.0 });
                else for (int i = 0; i <= Curve; i++) { double a = -Math.PI / 2 * i / Curve; steps.Add(new[] { Math.Cos(a), Math.Sin(a), low + edge + edge * Math.Sin(a), edge - edge * Math.Cos(a) }); }
                foreach (var s in steps)
                {
                    foreach (var o in Outline(wide, deep, radius, s[3]))
                    {
                        mesh.Positions.Add(new Point3D((x + o[0]) * Scale, s[2] * Scale, (z + o[1]) * Scale));
                        mesh.Normals.Add(new Vector3D(o[2] * s[0], s[1], o[3] * s[0]));
                    }
                    rows++;
                }
                for (int r = 0; r + 1 < rows; r++) Belt(mesh, r * around, around);
                Cap(mesh, x, z, high, 0, around, 1);
                if (below) Cap(mesh, x, z, low, (rows - 1) * around, around, -1);
                mesh.Freeze();
                return mesh;
            }

            // Where each point is, and which way it looks.
            static IEnumerable<double[]> Outline(double wide, double deep, double radius, double inside)
            {
                for (int corner = 0; corner < 4; corner++)
                    for (int i = 0; i <= Corner; i++)
                    {
                        double a = Math.PI / 2 * (corner + (double)i / Corner), nx = Math.Cos(a), nz = -Math.Sin(a);
                        double cx = (corner == 0 || corner == 3 ? 1 : -1) * (wide / 2 - radius), cz = (corner < 2 ? -1 : 1) * (deep / 2 - radius);
                        yield return new[] { cx + nx * (radius - inside), cz + nz * (radius - inside), nx, nz };
                    }
            }

            static void Belt(MeshGeometry3D mesh, int first, int around)
            {
                for (int i = 0; i < around; i++)
                {
                    int a = first + i, b = first + (i + 1) % around, c = a + around, d = b + around;
                    foreach (var n in new[] { a, c, d, a, d, b }) mesh.TriangleIndices.Add(n);
                }
            }

            static void Cap(MeshGeometry3D mesh, double x, double z, double y, int first, int around, int side)
            {
                int middle = mesh.Positions.Count;
                mesh.Positions.Add(new Point3D(x * Scale, y * Scale, z * Scale));
                mesh.Normals.Add(new Vector3D(0, side, 0));
                for (int i = 0; i < around; i++)
                {
                    int a = first + i, b = first + (i + 1) % around;
                    mesh.TriangleIndices.Add(middle); mesh.TriangleIndices.Add(side > 0 ? a : b); mesh.TriangleIndices.Add(side > 0 ? b : a);
                }
            }

            // As large as the screen, for a picture. In many rings: light is only worked out at their points, and it has to glide.
            static MeshGeometry3D Sheet(double y)
            {
                double wide = Wide - 2 * Border, deep = Deep - 2 * Border;
                var mesh = new MeshGeometry3D();
                int around = 4 * (Corner + 1);
                for (int r = Rings; r >= 0; r--)
                    foreach (var o in Outline(wide, deep, Bend - Border, 0))
                    {
                        double x = o[0] * r / Rings, z = o[1] * r / Rings;
                        mesh.Positions.Add(new Point3D(x * Scale, y * Scale, z * Scale));
                        mesh.Normals.Add(new Vector3D(0, 1, 0));
                        mesh.TextureCoordinates.Add(new Point(x / wide + .5, z / deep + .5));
                    }
                for (int r = 0; r < Rings; r++)
                    for (int i = 0; i < around; i++)
                    {
                        int a = r * around + i, b = r * around + (i + 1) % around, c = a + around, d = b + around;
                        foreach (var n in new[] { a, d, c, a, b, d }) mesh.TriangleIndices.Add(n);
                    }
                mesh.Freeze();
                return mesh;
            }

            // Turned to look out of one end of the phone.
            static MeshGeometry3D OnEnd(MeshGeometry3D flat, int side)
            {
                var mesh = flat.Clone();
                for (int i = 0; i < mesh.Positions.Count; i++)
                {
                    var p = mesh.Positions[i]; var n = mesh.Normals[i];
                    mesh.Positions[i] = new Point3D(side * p.Y, -side * p.X, p.Z);
                    mesh.Normals[i] = new Vector3D(side * n.Y, -side * n.X, n.Z);
                }
                mesh.Freeze();
                return mesh;
            }

            // ---- What the screen shows, by the thread of the window

            static ImageSource Picture(Action<DrawingContext> draw)
            {
                var drawn = new DrawingVisual();
                using (var dc = drawn.RenderOpen()) draw(dc);
                var made = new RenderTargetBitmap((int)(2 * Right * Dense), (int)(100 * Dense), 96, 96, PixelFormats.Pbgra32);
                drawn.Transform = new ScaleTransform(Dense, Dense);
                made.Render(drawn);
                made.Freeze();
                return made;
            }

            static Color Rgb(int c, byte alpha = 255) { return Color.FromArgb(alpha, (byte)(c >> 16), (byte)(c >> 8), (byte)c); }

            public static ImageSource Wallpaper()
            {
                return Picture(dc =>
                {
                    var all = new Rect(0, 0, 2 * Right, 100);
                    dc.DrawRectangle(new LinearGradientBrush(Rgb(0x263450), Rgb(0x12161E), 60), null, all);
                    Glow(dc, 32, 71, 62, Rgb(0x3F6FD8, 120)); Glow(dc, SideX, 71, 66, Rgb(0x2FB98A, 105)); Glow(dc, Right, -10, 70, Rgb(0x7A5BE0, 90));
                    Dish(dc, 32, 71, 24); Dish(dc, 2 * Right - 77, 79, 18);
                    // The camera of the front, and the line at the bottom of every phone.
                    dc.DrawEllipse(Brushes.Black, null, new Point(4.4, 50), 2, 2);
                    dc.DrawEllipse(new SolidColorBrush(Rgb(0x1B2745)), null, new Point(4.4, 50), .8, .8);
                    dc.DrawRoundedRectangle(new SolidColorBrush(Rgb(0xFFFFFF, 130)), null, new Rect(Right - 18, 97, 36, 1.2), .6, .6);
                });
            }

            static void Glow(DrawingContext dc, double x, double y, double radius, Color c) { dc.DrawEllipse(new RadialGradientBrush(c, Color.FromArgb(0, c.R, c.G, c.B)), null, new Point(x, y), radius, radius); }

            static void Dish(DrawingContext dc, double x, double y, double radius)
            {
                var deep = new RadialGradientBrush(Rgb(0x0A0C10, 235), Rgb(0x1A1F28, 215));
                dc.DrawEllipse(deep, new Pen(new SolidColorBrush(Rgb(0x8C9AB4, 150)), .8), new Point(x, y), radius, radius);
                dc.DrawEllipse(null, new Pen(new SolidColorBrush(Rgb(0x8C9AB4, 50)), .5), new Point(x, y), radius * .72, radius * .72);
            }

            public static ImageSource Labels(bool sony)
            {
                return Picture(dc =>
                {
                    var white = new SolidColorBrush(Rgb(0xE6EBF2));
                    var soft = new SolidColorBrush(Rgb(0xA9B3C2));
                    Write(dc, sony ? "L2" : "LT", 22, 11.5, 8.5, white); Write(dc, sony ? "L1" : "LB", 49, 11.5, 8.5, white);
                    Write(dc, sony ? "R2" : "RT", 2 * Right - 22, 11.5, 8.5, white); Write(dc, sony ? "R1" : "RB", 2 * Right - 49, 11.5, 8.5, white);
                    Write(dc, sony ? "Share" : "View", Right - 24, 9, 6, soft); Write(dc, sony ? "PS" : "Guide", Right, 9, 6, soft); Write(dc, sony ? "Options" : "Menu", Right + 24, 9, sony ? 5.4 : 6, soft);
                    Arrow(dc, soft, 77, 66, 0); Arrow(dc, soft, 77, 91, 180); Arrow(dc, soft, 64.5, 78.5, -90); Arrow(dc, soft, 89.5, 78.5, 90);
                    Sign(dc, Btn.Y, sony, "Y", "\u25B3", SideX, 56); Sign(dc, Btn.A, sony, "A", "\u2715", SideX, 86);
                    Sign(dc, Btn.X, sony, "X", "\u25A1", SideX - 15, 71); Sign(dc, Btn.B, sony, "B", "\u25CB", SideX + 15, 71);
                });
            }

            static void Sign(DrawingContext dc, Btn b, bool sony, string letter, string sign, double x, double y) { Write(dc, sony ? sign : letter, x, y, 9.5, Ui.Brush(Ui.TintName(b, sony))); }

            static void Write(DrawingContext dc, string text, double x, double y, double size, Brush color)
            {
                var t = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI, Segoe UI Symbol"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), size, color, 1);
                dc.DrawText(t, new Point(x - t.Width / 2, y - t.Height / 2));
            }

            static void Arrow(DrawingContext dc, Brush color, double x, double y, double turn)
            {
                dc.PushTransform(new TranslateTransform(x, y)); dc.PushTransform(new RotateTransform(turn));
                dc.DrawGeometry(color, null, Geometry.Parse("M0,-2.6 L3,2 L-3,2 Z"));
                dc.Pop(); dc.Pop();
            }
        }
    }
}
