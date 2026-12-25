using System;
using System.Windows.Media;

namespace MoreBetter
{
    // Colour of the light bar at a given moment. A setting is empty (left alone), a colour, or one of these words.
    static class LightShow
    {
        public const string Battery = "battery", Rainbow = "rainbow", Game = "game";
        public const int LowBattery = 15;
        const double TurnMs = 9000, BreathMs = 3000, AlertMs = 1600, FlashMs = 350;

        public static bool Knows(string light)
        {
            Color ignored;
            return light != null && (light.Length == 0 || light == Battery || light == Rainbow || light == Game || Palette.TryParse(light, out ignored));
        }

        public static bool Moves(string light) { return light == Battery || light == Rainbow || light == Game; }

        public static Color? At(string light, double now, int battery, bool charging, Color? game, bool alert, int alertAt = LowBattery)
        {
            if (light.Length == 0) return null;
            if (alert && battery >= 0 && battery <= alertAt && !charging && now % AlertMs < FlashMs) return Color.FromRgb(255, 0, 0);
            if (light == Rainbow) return Palette.FromHue(Math.Floor(now / TurnMs * 120) * 3 % 360, 1, .5);
            if (light == Game) return game ?? Color.FromRgb(0, 0, 64);
            if (light != Battery) return Palette.Parse(light);
            if (battery < 0) return Color.FromRgb(0, 0, 64);
            var c = Palette.FromHue(Math.Round(battery * 1.2), 1, .5);
            if (!charging) return c;
            double breath = .35 + .65 * (.5 + .5 * Math.Round(Math.Cos(now / BreathMs * 2 * Math.PI) * 12) / 12);
            return Color.FromRgb((byte)(c.R * breath), (byte)(c.G * breath), (byte)(c.B * breath));
        }
    }
}
