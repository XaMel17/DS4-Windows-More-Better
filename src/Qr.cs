using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace MoreBetter
{
    // Draws a QR code, ISO/IEC 18004: text up to 106 characters, medium correction.
    static class Qr
    {
        static readonly int[] Checks = { 10, 16, 26, 18, 24, 16 }, Blocks = { 1, 1, 1, 2, 2, 4 }, Bytes = { 26, 44, 70, 100, 134, 172 };
        const int Format = 0x5412, FormatPoly = 0x537, FieldPoly = 0x11D;

        static int DataOf(int version) { return Bytes[version - 1] - Checks[version - 1] * Blocks[version - 1]; }

        public static bool[,] Make(string text)
        {
            var data = Encoding.UTF8.GetBytes(text);
            int version = Enumerable.Range(1, Bytes.Length).FirstOrDefault(v => DataOf(v) >= data.Length + 2);
            if (version == 0) throw new ArgumentException("Too long for a QR code: " + data.Length);
            var bits = new List<bool>();
            Put(bits, 4, 4);
            Put(bits, data.Length, 8);
            foreach (var b in data) Put(bits, b, 8);
            Put(bits, 0, Math.Min(4, DataOf(version) * 8 - bits.Count));
            while (bits.Count % 8 != 0) bits.Add(false);
            for (int pad = 0; bits.Count < DataOf(version) * 8; pad++) Put(bits, pad % 2 == 0 ? 0xEC : 0x11, 8);
            var stream = Enumerable.Range(0, bits.Count / 8).Select(i => (byte)Enumerable.Range(0, 8).Sum(j => bits[i * 8 + j] ? 128 >> j : 0)).ToArray();

            int size = 17 + 4 * version;
            var dark = new bool[size, size];
            var kept = new bool[size, size];
            Frame(dark, kept, version, size);
            Fill(dark, kept, Mix(stream, version), size);
            bool[,] best = null;
            int least = int.MaxValue;
            for (int mask = 0; mask < 8; mask++)
            {
                var next = (bool[,])dark.Clone();
                for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) if (!kept[x, y] && Flips(mask, x, y)) next[x, y] = !next[x, y];
                WriteFormat(next, mask, size);
                int cost = Cost(next, size);
                if (cost < least) { least = cost; best = next; }
            }
            return best;
        }

        static void Put(List<bool> bits, int value, int count) { for (int i = count - 1; i >= 0; i--) bits.Add((value >> i & 1) != 0); }

        static int Times(int a, int b)
        {
            int z = 0;
            for (int i = 7; i >= 0; i--) { z = z << 1 ^ (z >> 7) * FieldPoly; z ^= (b >> i & 1) * a; }
            return z;
        }

        // Rest of the division that lets a reader repair what it can't see.
        static byte[] CheckOf(byte[] data, int count)
        {
            var divider = new int[count];
            divider[count - 1] = 1;
            for (int i = 0, root = 1; i < count; i++, root = Times(root, 2))
                for (int j = 0; j < count; j++) divider[j] = Times(divider[j], root) ^ (j + 1 < count ? divider[j + 1] : 0);
            var rest = new int[count];
            foreach (var b in data)
            {
                int k = b ^ rest[0];
                Array.Copy(rest, 1, rest, 0, count - 1);
                rest[count - 1] = 0;
                for (int j = 0; j < count; j++) rest[j] ^= Times(divider[j], k);
            }
            return rest.Select(r => (byte)r).ToArray();
        }

        static byte[] Mix(byte[] data, int version)
        {
            int blocks = Blocks[version - 1], length = data.Length / blocks, longer = data.Length % blocks;
            var parts = new List<byte[]>();
            for (int i = 0, at = 0; i < blocks; i++)
            {
                int n = length + (i >= blocks - longer ? 1 : 0);
                parts.Add(data.Skip(at).Take(n).ToArray());
                at += n;
            }
            var ends = parts.Select(p => CheckOf(p, Checks[version - 1])).ToList();
            var all = new List<byte>();
            for (int i = 0; i <= length; i++) foreach (var p in parts) if (i < p.Length) all.Add(p[i]);
            for (int i = 0; i < Checks[version - 1]; i++) foreach (var e in ends) all.Add(e[i]);
            return all.ToArray();
        }

        // The three squares of the corners, the small one, and the dotted lines.
        static void Frame(bool[,] dark, bool[,] kept, int version, int size)
        {
            Action<int, int, bool> set = (x, y, on) => { if (x < 0 || y < 0 || x >= size || y >= size) return; dark[x, y] = on; kept[x, y] = true; };
            for (int i = 0; i < size; i++) { set(6, i, i % 2 == 0); set(i, 6, i % 2 == 0); }
            foreach (var c in new[] { new[] { 3, 3 }, new[] { size - 4, 3 }, new[] { 3, size - 4 } })
                for (int dy = -4; dy <= 4; dy++) for (int dx = -4; dx <= 4; dx++) { int far = Math.Max(Math.Abs(dx), Math.Abs(dy)); set(c[0] + dx, c[1] + dy, far != 2 && far != 4); }
            if (version > 1) for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++) set(size - 7 + dx, size - 7 + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
            for (int i = 0; i < 9; i++) { kept[i, 8] = kept[8, i] = true; if (i < 8) kept[size - 1 - i, 8] = kept[8, size - 1 - i] = true; }
        }

        static void Fill(bool[,] dark, bool[,] kept, byte[] data, int size)
        {
            int i = 0;
            for (int right = size - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5;
                bool up = (right + 1 & 2) == 0;
                for (int row = 0; row < size; row++)
                    for (int x = right; x > right - 2; x--)
                    {
                        int y = up ? size - 1 - row : row;
                        if (kept[x, y] || i >= data.Length * 8) continue;
                        dark[x, y] = (data[i >> 3] >> 7 - (i & 7) & 1) != 0;
                        i++;
                    }
            }
        }

        static bool Flips(int mask, int x, int y)
        {
            switch (mask)
            {
                case 0: return (x + y) % 2 == 0;
                case 1: return y % 2 == 0;
                case 2: return x % 3 == 0;
                case 3: return (x + y) % 3 == 0;
                case 4: return (x / 3 + y / 2) % 2 == 0;
                case 5: return x * y % 2 + x * y % 3 == 0;
                case 6: return (x * y % 2 + x * y % 3) % 2 == 0;
                default: return ((x + y) % 2 + x * y % 3) % 2 == 0;
            }
        }

        static void WriteFormat(bool[,] dark, int mask, int size)
        {
            int rest = mask;
            for (int i = 0; i < 10; i++) rest = rest << 1 ^ (rest >> 9) * FormatPoly;
            int bits = (mask << 10 | rest) ^ Format;
            Func<int, bool> on = i => (bits >> i & 1) != 0;
            for (int i = 0; i < 6; i++) dark[8, i] = on(i);
            dark[8, 7] = on(6); dark[8, 8] = on(7); dark[7, 8] = on(8);
            for (int i = 9; i < 15; i++) dark[14 - i, 8] = on(i);
            for (int i = 0; i < 8; i++) dark[size - 1 - i, 8] = on(i);
            for (int i = 8; i < 15; i++) dark[8, size - 15 + i] = on(i);
            dark[8, size - 8] = true;
        }

        // The mask that leaves the fewest long lines, blocks and false corners is the easiest to read.
        static int Cost(bool[,] dark, int size)
        {
            int cost = 0, count = 0;
            foreach (bool turned in new[] { false, true })
                for (int a = 0; a < size; a++)
                {
                    var line = new StringBuilder("0000");
                    int run = 0;
                    for (int b = 0; b < size; b++)
                    {
                        bool now = turned ? dark[a, b] : dark[b, a];
                        run = b > 0 && now == (line[line.Length - 1] == '1') ? run + 1 : 1;
                        if (run == 5) cost += 3; else if (run > 5) cost++;
                        line.Append(now ? '1' : '0');
                    }
                    var text = line.Append("0000").ToString();
                    foreach (var corner in new[] { "00001011101", "10111010000" }) for (int at = text.IndexOf(corner, StringComparison.Ordinal); at >= 0; at = text.IndexOf(corner, at + 1, StringComparison.Ordinal)) cost += 40;
                }
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    if (dark[x, y]) count++;
                    if (x + 1 < size && y + 1 < size && dark[x, y] == dark[x + 1, y] && dark[x, y] == dark[x, y + 1] && dark[x, y] == dark[x + 1, y + 1]) cost += 3;
                }
            return cost + Math.Abs(count * 20 - size * size * 10) / (size * size) * 10;
        }
    }

    // Always dark on white, whatever the theme: that is what cameras look for.
    public class QrView : FrameworkElement
    {
        const int Edge = 4;
        bool[,] code;
        string text;

        internal string Text { get { return text; } set { if (text == value) return; text = value; code = string.IsNullOrEmpty(value) ? null : Qr.Make(value); InvalidateVisual(); } }

        protected override void OnRender(DrawingContext dc)
        {
            if (code == null) return;
            int n = code.GetLength(0);
            double one = Math.Floor(Math.Min(ActualWidth, ActualHeight) / (n + 2 * Edge)), all = one * (n + 2 * Edge);
            double left = Math.Floor((ActualWidth - all) / 2), top = Math.Floor((ActualHeight - all) / 2);
            dc.DrawRoundedRectangle(Brushes.White, null, new Rect(left, top, all, all), 8, 8);
            var shape = new StreamGeometry();
            using (var g = shape.Open())
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        if (!code[x, y]) continue;
                        int from = x;
                        while (x + 1 < n && code[x + 1, y]) x++;
                        double a = left + (from + Edge) * one, b = left + (x + 1 + Edge) * one, c = top + (y + Edge) * one;
                        g.BeginFigure(new Point(a, c), true, true);
                        g.PolyLineTo(new[] { new Point(b, c), new Point(b, c + one), new Point(a, c + one) }, false, false);
                    }
            shape.Freeze();
            dc.DrawGeometry(Brushes.Black, null, shape);
        }
    }
}
