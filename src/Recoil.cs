using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace G7ProTurbo
{
    // A list of pushes of the right stick, written "side/down:ms": "0/30:200, -5/20:400".
    public static class RecoilText
    {
        public const int MaxSteps = 40;

        public static List<Step> Parse(string text)
        {
            var steps = new List<Step>();
            foreach (var raw in (text ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var part = raw.Trim().Split('/', ':');
                int side = 0, down = 0, ms = 0;
                bool good = part.Length == 3 && raw.IndexOf('/') < raw.IndexOf(':') && Number(part[0], out side) && Number(part[1], out down) && Number(part[2], out ms)
                    && Math.Abs(side) <= 100 && Math.Abs(down) <= 100 && ms >= 1 && ms <= MacroText.MaxStepMs;
                if (!good) throw new FormatException(L.T("Invalid step: “{0}”. Expected side/down:length in ms, for example 0/25:300", raw.Trim()));
                steps.Add(new Step { Side = side, Down = down, Ms = ms });
            }
            if (steps.Count > MaxSteps) throw new FormatException(L.T("A recoil rule can have {0} steps at most.", MaxSteps));
            return steps;
        }

        static bool Number(string text, out int value) { return int.TryParse(text.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value); }

        public static string Format(IEnumerable<Step> steps) { return string.Join(", ", steps.Select(s => s.Side.ToString(CultureInfo.InvariantCulture) + "/" + s.Down.ToString(CultureInfo.InvariantCulture) + ":" + s.Ms)); }
    }

    // Turns what the right stick did while the button was held into steps.
    public class RecoilRecorder
    {
        public const int SliceMs = 100, MaxMs = 8000;
        const int Same = 5; // closer than this, in percent, two slices are one step

        readonly List<Step> steps = new List<Step>();
        double start = -1, last, sideSum, downSum, time;

        public bool Started { get { return start >= 0; } }
        public double Length { get { return Started ? last - start : 0; } }
        public bool Full { get { return Length >= MaxMs; } }

        public void Add(double now, Pad pad)
        {
            if (start < 0) { start = last = now; return; }
            double ms = now - last;
            last = now;
            sideSum += pad.RX / 32767.0 * 100 * ms;
            downSum -= pad.RY / 32767.0 * 100 * ms;
            time += ms;
            if (time >= SliceMs) Close();
        }

        void Close()
        {
            if (time <= 0) return;
            var slice = new Step { Side = Limit(sideSum / time), Down = Limit(downSum / time), Ms = (int)Math.Round(time) };
            var before = steps.LastOrDefault();
            if (before != null && Math.Abs(before.Side - slice.Side) <= Same && Math.Abs(before.Down - slice.Down) <= Same)
            {
                int total = before.Ms + slice.Ms;
                before.Side = Limit((before.Side * before.Ms + slice.Side * slice.Ms) / (double)total);
                before.Down = Limit((before.Down * before.Ms + slice.Down * slice.Ms) / (double)total);
                before.Ms = total;
            }
            else if (steps.Count < RecoilText.MaxSteps) steps.Add(slice);
            sideSum = downSum = time = 0;
        }

        static int Limit(double v) { return (int)Math.Round(Math.Max(-100, Math.Min(100, v))); }

        public List<Step> Snapshot() { return steps.Select(s => s.Copy()).ToList(); }

        // Empty when the stick did not move.
        public List<Step> Finish()
        {
            if (time >= SliceMs / 3.0 || steps.Count == 0) Close();
            while (steps.Count > 1 && steps[steps.Count - 1].Side == 0 && steps[steps.Count - 1].Down == 0) steps.RemoveAt(steps.Count - 1);
            return steps.All(s => Math.Abs(s.Side) < 3 && Math.Abs(s.Down) < 3) ? new List<Step>() : Snapshot();
        }
    }
}
