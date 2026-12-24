using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace MoreBetter
{
    // An outline of the drawings seen from above, on a grid. Distances are above zero inside.
    sealed class Plan
    {
        public readonly double Left, Back, Cell;
        public readonly int Columns, Rows;
        public readonly double[,] Depth;

        public Plan(Geometry outline, double cell, Point middle)
        {
            var sides = Sides(outline);
            var b = outline.Bounds;
            Cell = cell;
            Left = b.X - middle.X - cell * 1.5;
            Back = b.Y - middle.Y - cell * 1.5;
            Columns = (int)Math.Ceiling(b.Width / cell) + 4;
            Rows = (int)Math.Ceiling(b.Height / cell) + 4;
            Depth = new double[Columns, Rows];
            for (int i = 0; i < Columns; i++)
                for (int j = 0; j < Rows; j++) Depth[i, j] = Distance(sides, Left + i * cell + middle.X, Back + j * cell + middle.Y);
        }

        static List<Point[]> Sides(Geometry outline)
        {
            var sides = new List<Point[]>();
            foreach (var figure in outline.GetFlattenedPathGeometry(.05, ToleranceType.Absolute).Figures)
            {
                var points = new List<Point> { figure.StartPoint };
                foreach (var s in figure.Segments)
                {
                    var line = s as LineSegment;
                    if (line != null) points.Add(line.Point); else points.AddRange(((PolyLineSegment)s).Points);
                }
                for (int i = 0; i < points.Count; i++) if (points[i] != points[(i + 1) % points.Count]) sides.Add(new[] { points[i], points[(i + 1) % points.Count] });
            }
            return sides;
        }

        static double Distance(List<Point[]> sides, double x, double y)
        {
            double best = double.MaxValue;
            bool inside = false;
            foreach (var s in sides)
            {
                Point a = s[0], b = s[1];
                double dx = b.X - a.X, dy = b.Y - a.Y, t = Math.Max(0, Math.Min(1, ((x - a.X) * dx + (y - a.Y) * dy) / (dx * dx + dy * dy)));
                double ex = a.X + t * dx - x, ey = a.Y + t * dy - y;
                best = Math.Min(best, ex * ex + ey * ey);
                if (a.Y > y != b.Y > y && x < dx * (y - a.Y) / dy + a.X) inside = !inside;
            }
            return Math.Sqrt(best) * (inside ? 1 : -1);
        }

        public double X(double i) { return Left + i * Cell; }
        public double Z(double j) { return Back + j * Cell; }

        // Covers the inside with triangles, cut exactly along the outline. "node" and "rim" give the number of a point.
        public void Cover(Func<int, int, int> node, Func<double, double, int> rim, Action<int, int, int> triangle)
        {
            var nodes = new Dictionary<int, int>();
            var rims = new Dictionary<int, int>();
            int[] di = { 0, 1, 1, 0 }, dj = { 0, 0, 1, 1 };
            for (int i = 0; i + 1 < Columns; i++)
                for (int j = 0; j + 1 < Rows; j++)
                {
                    var shape = new List<int>();
                    for (int k = 0; k < 4; k++)
                    {
                        int ai = i + di[k], aj = j + dj[k], bi = i + di[(k + 1) % 4], bj = j + dj[(k + 1) % 4], n;
                        double a = Depth[ai, aj], b = Depth[bi, bj];
                        if (a > 0)
                        {
                            int key = ai * Rows + aj;
                            if (!nodes.TryGetValue(key, out n)) nodes[key] = n = node(ai, aj);
                            shape.Add(n);
                        }
                        if (a > 0 == b > 0) continue;
                        int side = (Math.Min(ai, bi) * Rows + Math.Min(aj, bj)) * 2 + (ai == bi ? 1 : 0);
                        double part = a / (a - b);
                        if (!rims.TryGetValue(side, out n)) rims[side] = n = rim(ai + (bi - ai) * part, aj + (bj - aj) * part);
                        shape.Add(n);
                    }
                    for (int k = 2; k < shape.Count; k++) triangle(shape[0], shape[k - 1], shape[k]);
                }
        }

        // Straight away from the shape.
        public Vector Outward(double i, double j)
        {
            var v = new Vector(At(Depth, i - .5, j) - At(Depth, i + .5, j), At(Depth, i, j - .5) - At(Depth, i, j + .5));
            v.Normalize();
            return v;
        }

        public double At(double[,] grid, double i, double j)
        {
            i = Math.Max(0, Math.Min(Columns - 1.001, i));
            j = Math.Max(0, Math.Min(Rows - 1.001, j));
            int a = (int)i, b = (int)j;
            double x = i - a, y = j - b;
            return (grid[a, b] * (1 - x) + grid[a + 1, b] * x) * (1 - y) + (grid[a, b + 1] * (1 - x) + grid[a + 1, b + 1] * x) * y;
        }
    }

    // An outline blown up like a cushion, flat in its wide parts.
    sealed class Cushion
    {
        const int Rounds = 220;
        const double Hurry = 1.8;

        readonly Plan plan;
        readonly double up, down;
        readonly double[,] full; // 0 at the edge, near 1 far from it
        readonly Func<double, double> sag;
        MeshGeometry3D mesh;

        public Cushion(Geometry outline, Point middle, double cell, double edge, double up, double down, Func<double, double> sag = null)
        {
            plan = new Plan(outline, cell, middle);
            this.up = up;
            this.down = down;
            this.sag = sag ?? (z => 0);
            full = new double[plan.Columns, plan.Rows];
            double pull = cell * cell / (edge * edge);
            for (int round = 0; round < Rounds; round++)
                for (int i = 1; i + 1 < plan.Columns; i++)
                    for (int j = 1; j + 1 < plan.Rows; j++)
                    {
                        if (plan.Depth[i, j] <= 0) continue;
                        double l, r, t, b, vl = Next(i, j, -1, 0, out l), vr = Next(i, j, 1, 0, out r), vt = Next(i, j, 0, -1, out t), vb = Next(i, j, 0, 1, out b);
                        double sum = 2 * (vl / (l * (l + r)) + vr / (r * (l + r)) + vt / (t * (t + b)) + vb / (b * (t + b))) + pull;
                        full[i, j] += Hurry * (sum / (2 / (l * r) + 2 / (t * b) + pull) - full[i, j]);
                    }
        }

        // The next value on that side and how far it is, the edge counting as zero.
        double Next(int i, int j, int di, int dj, out double far)
        {
            double here = plan.Depth[i, j], there = plan.Depth[i + di, j + dj];
            far = there > 0 ? 1 : Math.Max(.05, here / (here - there));
            return there > 0 ? full[i + di, j + dj] : 0;
        }

        public double Top(double x, double z) { return up * Math.Sqrt(Math.Max(0, plan.At(full, (x - plan.Left) / plan.Cell, (z - plan.Back) / plan.Cell))) + sag(z); }

        public MeshGeometry3D Mesh()
        {
            if (mesh != null) return mesh;
            var m = new MeshGeometry3D();
            foreach (var side in new[] { 1, -1 })
            {
                double high = side > 0 ? up : down;
                plan.Cover((i, j) =>
                {
                    double l, r, t, b, vl = Next(i, j, -1, 0, out l), vr = Next(i, j, 1, 0, out r), vt = Next(i, j, 0, -1, out t), vb = Next(i, j, 0, 1, out b);
                    double h = Math.Sqrt(full[i, j]), x = plan.X(i), z = plan.Z(j);
                    return Add(m, x, side * high * h, z, new Vector3D(-high * (vr - vl) / (l + r) / plan.Cell, side * 2 * h, -high * (vb - vt) / (t + b) / plan.Cell));
                },
                (i, j) => { var v = plan.Outward(i, j); return Add(m, plan.X(i), 0, plan.Z(j), new Vector3D(v.X, 0, v.Y)); },
                (a, b, c) => { m.TriangleIndices.Add(a); m.TriangleIndices.Add(side > 0 ? c : b); m.TriangleIndices.Add(side > 0 ? b : c); });
            }
            m.Freeze();
            return mesh = m;
        }

        int Add(MeshGeometry3D m, double x, double y, double z, Vector3D normal)
        {
            double slope = (sag(z + .5) - sag(z - .5));
            normal.Z -= slope * normal.Y;
            normal.Normalize();
            m.Positions.Add(new Point3D(x, y + sag(z), z));
            m.Normals.Add(normal);
            return m.Positions.Count - 1;
        }

        // A thin layer that follows the top of this shape.
        public MeshGeometry3D Layer(Geometry outline, Point middle, double cell, double lift)
        {
            var part = new Plan(outline, cell, middle);
            var m = new MeshGeometry3D();
            Func<double, double, int> add = (i, j) =>
            {
                double x = part.X(i), z = part.Z(j);
                m.Positions.Add(new Point3D(x, Top(x, z) + lift, z));
                m.Normals.Add(Slope(x, z));
                return m.Positions.Count - 1;
            };
            part.Cover((i, j) => add(i, j), add, (a, b, c) => { m.TriangleIndices.Add(a); m.TriangleIndices.Add(c); m.TriangleIndices.Add(b); });
            m.Freeze();
            return m;
        }

        public Vector3D Slope(double x, double z)
        {
            var v = new Vector3D(Top(x - 1, z) - Top(x + 1, z), 2, Top(x, z - 1) - Top(x, z + 1));
            v.Normalize();
            return v;
        }
    }

    static class Lathe
    {
        const int Around = 40;

        // Turned like a chess piece: distance from the middle and height, from the top to the bottom.
        public static MeshGeometry3D Mesh(params double[] profile)
        {
            var m = new MeshGeometry3D();
            var points = Enumerable.Range(0, profile.Length / 2).Select(i => new Point(profile[2 * i], profile[2 * i + 1])).ToArray();
            for (int k = 0; k + 1 < points.Length; k++)
            {
                Point a = points[k], b = points[k + 1];
                int first = m.Positions.Count;
                foreach (var p in new[] { a, b })
                {
                    // Soft where the profile only bends a little.
                    var here = Normal(a, b);
                    int other = p == a ? k - 1 : k + 1;
                    if (other >= 0 && other + 1 < points.Length) { var near = Normal(points[other], points[other + 1]); if (here * near > .5) { here += near; here.Normalize(); } }
                    for (int s = 0; s <= Around; s++)
                    {
                        double angle = 2 * Math.PI * s / Around, x = Math.Cos(angle), z = Math.Sin(angle);
                        m.Positions.Add(new Point3D(p.X * x, p.Y, p.X * z));
                        m.Normals.Add(new Vector3D(here.X * x, here.Y, here.X * z));
                    }
                }
                for (int s = 0; s < Around; s++)
                {
                    int a0 = first + s, a1 = a0 + 1, b0 = a0 + Around + 1, b1 = b0 + 1;
                    foreach (var n in new[] { a0, a1, b0, a1, b1, b0 }) m.TriangleIndices.Add(n);
                }
            }
            m.Freeze();
            return m;
        }

        static Vector Normal(Point a, Point b) { var v = new Vector(a.Y - b.Y, b.X - a.X); v.Normalize(); return v; }
    }
}
