using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace MoreBetter
{
    public class Theme
    {
        public string Id, Name;
        public bool Light;
        public string Bg, Surface, Raised, Line, LineStrong, Text, Muted, Accent;
    }

    // Accent = sent to the game, Text = pressed by the user, Amber = something to do.
    // Changing a colour here repaints the whole window by itself.
    static class Palette
    {
        class Entry : INotifyPropertyChanged
        {
            Color color;
            public event PropertyChangedEventHandler PropertyChanged;
            public Color Color
            {
                get { return color; }
                set { if (color == value) return; color = value; if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs("Color")); }
            }
        }

        public static readonly Theme[] Themes =
        {
            new Theme { Id = "original", Name = "Original", Bg = "#0E1013", Surface = "#16191E", Raised = "#1F2329", Line = "#2A2F37", LineStrong = "#3B424D", Text = "#ECEEF2", Muted = "#9BA3B0", Accent = "#3DD68C" },
            new Theme { Id = "night", Name = "Night blue", Bg = "#0A1020", Surface = "#111A2E", Raised = "#1A2540", Line = "#253352", LineStrong = "#384A72", Text = "#E8EEFC", Muted = "#96A5C6", Accent = "#4CC9F0" },
            new Theme { Id = "black", Name = "Black", Bg = "#000000", Surface = "#0B0C0E", Raised = "#17191C", Line = "#24272B", LineStrong = "#3B3F46", Text = "#F2F3F5", Muted = "#9A9FA8", Accent = "#FF7AB6" },
            new Theme { Id = "plum", Name = "Plum", Bg = "#130E1A", Surface = "#1B1525", Raised = "#271E35", Line = "#342946", LineStrong = "#4D3E65", Text = "#F1ECF8", Muted = "#AA9EBF", Accent = "#C79BFF" },
            new Theme { Id = "light", Name = "Light", Light = true, Bg = "#EEF1F5", Surface = "#FBFCFD", Raised = "#E6EAF0", Line = "#D8DEE6", LineStrong = "#BFC8D3", Text = "#171B21", Muted = "#59636F", Accent = "#12804F" }
        };

        public static readonly string[] Backgrounds = { "#1E1E1E", "#0F1B2D", "#0E211B", "#26101A", "#2A1A10", "#3A3F47", "#F3EADB" };
        public static readonly string[] Accents = { "#3DD68C", "#4CC9F0", "#7AA2FF", "#C79BFF", "#FF7AB6", "#FF7A6B", "#FFB03A", "#E3E654" };

        static readonly string[] Keys = { "Bg", "Surface", "Raised", "Line", "LineStrong", "Text", "Muted", "Accent", "AccentSoft", "Rule", "Amber", "Red", "OnLight", "SwitchKnob", "Neutral", "FaceA", "FaceB", "FaceX", "FaceY", "Pink" };
        static readonly Dictionary<string, Entry> entries = Keys.ToDictionary(k => k, k => new Entry());

        public static Color Get(string key) { return entries[key].Color; }
        public static bool IsLight { get; private set; }
        public static Theme Find(string id) { return Themes.FirstOrDefault(t => t.Id == id) ?? Themes[0]; }

        public static ResourceDictionary Brushes()
        {
            var all = new ResourceDictionary();
            foreach (var e in entries)
            {
                var brush = new SolidColorBrush();
                // A bound brush can't be frozen by the styles that use it.
                BindingOperations.SetBinding(brush, SolidColorBrush.ColorProperty, new Binding("Color") { Source = e.Value });
                all.Add(e.Key, brush);
            }
            return all;
        }

        // Any background: the text turns black or white, and the cards move away from it until it can be read.
        static Theme Around(Color back, string accent)
        {
            bool light = Contrast(Colors.Black, back) > Contrast(Colors.White, back);
            Color ink = light ? Colors.Black : Colors.White, paper = light ? Colors.White : Colors.Black, card = back;
            while (Contrast(ink, card) < 9) card = Mix(card, paper, .06);
            var surface = Mix(card, Colors.White, light ? .75 : .035);
            var tone = Mix(ink, back, light ? .35 : .15);
            Func<double, double, string> above = (onLight, onDark) => Text(Mix(surface, tone, light ? onLight : onDark));
            var raised = Mix(surface, tone, light ? .11 : .05);
            return new Theme
            {
                Light = light, Accent = accent, Bg = Text(back), Surface = Text(surface), Raised = Text(raised), Line = above(.2, .1), LineStrong = above(.34, .19),
                Text = Text(Fit(Mix(ink, back, .08), light, 9, back, surface, raised)), Muted = Text(Fit(Mix(ink, back, .4), light, 4.6, back, surface, raised))
            };
        }

        public static void Apply(string theme, string accent, string background = null)
        {
            bool light;
            foreach (var c in Make(theme, accent, background, out light)) entries[c.Key].Color = c.Value;
            IsLight = light;
        }

        // For what is drawn over the game: the colours of the tool, except those chosen for it.
        public static Dictionary<string, Brush> Paint(string theme, string accent, string background, string ownAccent, string ownBack)
        {
            bool light;
            Color back;
            var colours = Make(theme, ownAccent.Length > 0 ? ownAccent : accent, ownBack.Length > 0 ? ownBack : background, out light);
            if (TryParse(ownBack, out back))
            {
                colours["Surface"] = colours["Raised"] = back;
                colours["Bg"] = Mix(back, light ? Colors.White : Colors.Black, .4);
                foreach (var key in new[] { "Accent", "Neutral", "Amber" }) colours[key] = Fit(colours[key], light, 3, back);
            }
            return colours.ToDictionary(c => c.Key, c => { var brush = new SolidColorBrush(c.Value); brush.Freeze(); return (Brush)brush; });
        }

        static Dictionary<string, Color> Make(string theme, string accent, string background, out bool light)
        {
            var t = Find(theme);
            Color own, back;
            bool custom = TryParse(background, out back);
            if (custom) t = Around(back, t.Accent);
            light = t.Light;
            var surface = Parse(t.Surface);
            var chosen = Fit(TryParse(accent, out own) ? own : Parse(t.Accent), t.Light, 4.5, surface);
            if (custom) chosen = Fit(chosen, t.Light, 3, back);
            double hue = Hue(chosen);
            var texts = new Dictionary<string, string>
            {
                { "Bg", t.Bg }, { "Surface", t.Surface }, { "Raised", t.Raised }, { "Line", t.Line }, { "LineStrong", t.LineStrong }, { "Text", t.Text }, { "Muted", t.Muted },
                { "Amber", t.Light ? "#A85B00" : "#FFB347" }, { "Red", t.Light ? "#C93636" : "#FF6B6B" }, { "OnLight", t.Light ? "#FFFFFF" : "#0C1210" }, { "SwitchKnob", t.Light ? "#FFFFFF" : t.Text }, { "Neutral", t.Light ? "#39424E" : "#C9CFD9" },
                { "FaceA", t.Light ? "#1D7F37" : "#6BD67F" }, { "FaceB", t.Light ? "#C93636" : "#FF7676" }, { "FaceX", t.Light ? "#1F62C4" : "#6AB0FF" }, { "FaceY", t.Light ? "#8A6200" : "#FFCF5C" }, { "Pink", t.Light ? "#B03A86" : "#F29AD2" },
                // The mark of a rule must not look like the accent.
                { "Rule", Apart(hue, 217) > 40 ? (t.Light ? "#2A63D0" : "#8AB4FF") : t.Light ? "#A2560A" : "#FFC27A" }
            };
            var colors = texts.ToDictionary(c => c.Key, c => Parse(c.Value));
            if (custom) foreach (var key in new[] { "Amber", "Red", "Neutral", "FaceA", "FaceB", "FaceX", "FaceY", "Pink", "Rule" }) colors[key] = Fit(colors[key], t.Light, 4.5, back, surface, Parse(t.Raised));
            colors["Accent"] = chosen;
            colors["AccentSoft"] = Mix(surface, chosen, .2);
            return colors;
        }

        public static Color Parse(string text) { Color c; if (!TryParse(text, out c)) throw new FormatException(text); return c; }

        public static bool TryParse(string text, out Color color)
        {
            color = new Color();
            int n;
            text = (text ?? "").Trim().TrimStart('#');
            if (text.Length != 6 || !int.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out n)) return false;
            color = Color.FromRgb((byte)(n >> 16), (byte)(n >> 8), (byte)n);
            return true;
        }

        public static string Text(Color c) { return string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B); }

        static Color Mix(Color a, Color b, double part)
        {
            Func<byte, byte, byte> mix = (x, y) => (byte)Math.Round(x + (y - x) * part);
            return Color.FromRgb(mix(a.R, b.R), mix(a.G, b.G), mix(a.B, b.B));
        }

        static double Light(byte v) { double c = v / 255.0; return c <= .03928 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4); }
        static double Luminance(Color c) { return .2126 * Light(c.R) + .7152 * Light(c.G) + .0722 * Light(c.B); }
        public static double Contrast(Color a, Color b) { double x = Luminance(a), y = Luminance(b); return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05); }

        // A colour too close to what is behind it is made lighter or darker until it can be read.
        static Color Fit(Color c, bool light, double least, params Color[] behind)
        {
            var ink = light ? Colors.Black : Colors.White;
            for (int i = 0; i < 40 && behind.Any(b => Contrast(c, b) < least); i++) c = i < 39 ? Mix(c, ink, .06) : ink;
            return c;
        }

        // Hue, strength and light of a colour, as FromHue takes them.
        public static double[] Split(Color c)
        {
            double max = Math.Max(c.R, Math.Max(c.G, c.B)) / 255.0, min = Math.Min(c.R, Math.Min(c.G, c.B)) / 255.0, light = (max + min) / 2;
            return new[] { Hue(c), max == min ? 0 : (max - min) / (1 - Math.Abs(2 * light - 1)), light };
        }

        public static double Hue(Color c)
        {
            double max = Math.Max(c.R, Math.Max(c.G, c.B)), min = Math.Min(c.R, Math.Min(c.G, c.B)), d = max - min;
            if (d == 0) return 0;
            double h = max == c.R ? (c.G - c.B) / d : max == c.G ? 2 + (c.B - c.R) / d : 4 + (c.R - c.G) / d;
            return (h * 60 + 360) % 360;
        }

        static double Apart(double a, double b) { double d = Math.Abs(a - b) % 360; return Math.Min(d, 360 - d); }

        public static Color FromHue(double hue, double strength = .75, double light = .66)
        {
            double c = (1 - Math.Abs(2 * light - 1)) * strength, x = c * (1 - Math.Abs(hue / 60 % 2 - 1)), m = light - c / 2;
            var rgb = hue < 60 ? new[] { c, x, 0 } : hue < 120 ? new[] { x, c, 0 } : hue < 180 ? new[] { 0, c, x } : hue < 240 ? new[] { 0, x, c } : hue < 300 ? new[] { x, 0, c } : new[] { c, 0, x };
            return Color.FromRgb((byte)Math.Round((rgb[0] + m) * 255), (byte)Math.Round((rgb[1] + m) * 255), (byte)Math.Round((rgb[2] + m) * 255));
        }
    }
}
