using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;

namespace MoreBetter
{
    public sealed class Recorder : IDisposable
    {
        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);

        // In percent: a stick below Rest is not touched, and Go is a movement made on purpose.
        const double Rest = 10, Go = 25, Wobble = 3;

        // Same buttons, sticks around the same place. The step is their average, so the whole movement stays as long as the real one.
        sealed class Piece
        {
            const double Near = 8, Loss = 8000;
            public readonly List<Btn> Buttons;
            public readonly bool LeftOn, RightOn;
            public double Ms;
            Vector left, right;
            double loss;

            public Piece(List<Btn> buttons, bool leftOn, bool rightOn) { Buttons = buttons; LeftOn = leftOn; RightOn = rightOn; }

            public Vector Left { get { return left / Ms; } }
            public Vector Right { get { return right / Ms; } }

            // False when the sticks went too far from where they were.
            public bool Take(Vector l, Vector r, double ms)
            {
                if (Ms > 0)
                {
                    double far = (l - Left).LengthSquared + (r - Right).LengthSquared, lost = loss + far * Ms * ms / (Ms + ms);
                    if (far > Near * Near && lost > Loss) return false;
                    loss = lost;
                }
                left += l * ms;
                right += r * ms;
                Ms += ms;
                return true;
            }
        }

        readonly bool sticks;
        readonly Thread thread;
        readonly object gate = new object();
        readonly List<Piece> pieces = new List<Piece>();
        List<Btn> held;
        Vector left, right, homeLeft, homeRight;
        double restLeft, restRight, at;
        bool leftOn, rightOn, leftFree, rightFree; // Free: the stick has been at rest since the start
        bool trying, started;
        volatile bool stop;

        public bool Full { get { lock (gate) return pieces.Count >= MacroText.MaxSteps; } }

        public Recorder(bool sticks) { this.sticks = sticks; }

        public Recorder(Func<Pad> read, bool sticks) : this(sticks)
        {
            See(read(), 0);
            thread = Work.Make("macro recorder", () => Loop(read), ThreadPriority.AboveNormal);
            thread.Start();
        }

        void Loop(Func<Pad> read)
        {
            timeBeginPeriod(1);
            var clock = Stopwatch.StartNew();
            try { while (!stop) { See(read(), clock.Elapsed.TotalMilliseconds); Thread.Sleep(1); } }
            finally { timeEndPeriod(1); }
        }

        static Vector At(short x, short y) { return new Vector(x / 327.67, -y / 327.67); }

        // A worn stick that doesn't come back to the middle is at rest where it stays.
        static double RestOf(Vector home) { return home.Length < Go ? Math.Max(Rest, home.Length + 5) : Rest; }

        public void See(Pad pad, double now)
        {
            var buttons = pad.Held();
            var l = sticks ? At(pad.LX, pad.LY) : new Vector();
            var r = sticks ? At(pad.RX, pad.RY) : new Vector();
            lock (gate)
            {
                if (held == null) { held = buttons; homeLeft = l; homeRight = r; restLeft = RestOf(l); restRight = RestOf(r); return; }
                if (trying) Keep(now - at);
                leftOn = l.Length >= restLeft - (leftOn ? Wobble : 0);
                rightOn = r.Length >= restRight - (rightOn ? Wobble : 0);
                if (!leftOn) { homeLeft = l; leftFree = true; }
                if (!rightOn) { homeRight = r; rightFree = true; }
                if (!started)
                {
                    // What was already held doesn't start the macro. A slow push is kept from its beginning, once it is clear that it is one.
                    bool leftGoes = leftOn && (l - homeLeft).Length >= Go, rightGoes = rightOn && (r - homeRight).Length >= Go;
                    started = leftGoes || rightGoes || buttons.Except(held).Any();
                    trying = started || leftOn && leftFree || rightOn && rightFree;
                    if (!trying) pieces.Clear();
                }
                held = buttons;
                left = leftOn ? l : new Vector();
                right = rightOn ? r : new Vector();
                at = now;
            }
        }

        void Keep(double ms)
        {
            if (ms <= 0) return;
            var piece = pieces.LastOrDefault();
            bool same = piece != null && piece.LeftOn == leftOn && piece.RightOn == rightOn && piece.Buttons.SequenceEqual(held);
            if (same && piece.Take(left, right, ms) || pieces.Count >= MacroText.MaxSteps) return;
            pieces.Add(piece = new Piece(held, leftOn, rightOn));
            piece.Take(left, right, ms);
        }

        // Almost against the edge is against the edge.
        static StickAt Settle(Vector v)
        {
            if (v.Length > 95 && v.Length < 100) v *= 100 / v.Length;
            return new StickAt(v.X, v.Y);
        }

        // Without the pause at the end.
        public List<Step> Snapshot()
        {
            lock (gate)
            {
                var list = new List<Step>();
                if (!started) return list;
                double end = 0;
                int done = 0;
                foreach (var p in pieces)
                {
                    end += p.Ms;
                    int ms = (int)Math.Round(end) - done;
                    done += ms;
                    list.Add(new Step { Buttons = p.Buttons, Left = Settle(p.Left), Right = Settle(p.Right), Ms = Math.Max(1, Math.Min(MacroText.MaxStepMs, ms)) });
                }
                while (list.Count > 0 && list[list.Count - 1].IsPause) list.RemoveAt(list.Count - 1);
                return list;
            }
        }

        public List<Step> Finish()
        {
            Dispose();
            return MacroText.Clean(Snapshot());
        }

        public void Dispose()
        {
            stop = true;
            if (thread != null && thread != Thread.CurrentThread) thread.Join(500);
        }
    }
}
