using System;
using System.Diagnostics;

namespace MoreBetter
{
    static class MotionBlock
    {
        public const int Gravity = 8192;

        // Movements laid out like the report of a PS4 controller: three turning speeds, then gravity, along X, Y and Z.
        public static byte[] Make(int number, double ms, params double[] v)
        {
            var m = new byte[SonyReport.MotionLength];
            m[6] = (byte)(number << 2);
            BitConverter.GetBytes((ushort)(long)(ms * 187.5)).CopyTo(m, 9);
            for (int i = 0; i < v.Length; i++) BitConverter.GetBytes((short)Math.Max(short.MinValue, Math.Min(short.MaxValue, Math.Round(v[i])))).CopyTo(m, 12 + 2 * i);
            m[29] = 0x1B;
            m[32] = 1;
            m[34] = m[38] = 0x80;
            return m;
        }
    }

    // GameSir controllers can send their gyroscope as mouse movements, a setting of GameSir Nexus.
    // Here they become turning speeds again, laid out like the report of a PS4 controller.
    public sealed class MouseGyro
    {
        public const double UsualScale = 20, LeastScale = 1, MostScale = 500;
        const double AverageMs = 12, StepMs = 4, UnitsPerDegree = 32768 / 2000.0;

        readonly object gate = new object();
        readonly Func<double> clock;
        double scale = UsualScale, x, y, madeAt, turned; // x, y: counts not passed on yet
        byte[] block;
        int number;
        bool still, pointer;

        public MouseGyro() { var watch = Stopwatch.StartNew(); clock = () => watch.Elapsed.TotalMilliseconds; }
        internal MouseGyro(Func<double> clock) { this.clock = clock; }

        // Mouse counts for one degree. It depends on the speed chosen in Nexus.
        public double Scale { get { lock (gate) return scale; } set { lock (gate) scale = Math.Max(LeastScale, Math.Min(MostScale, value)); } }
        public bool Received { get { lock (gate) return block != null; } }
        // Windows gets the same movements, and moves the pointer.
        public bool MovesPointer { get { lock (gate) return pointer; } }

        public void Forget()
        {
            lock (gate) { block = null; x = y = turned = 0; pointer = false; }
        }

        public void Add(int dx, int dy, bool alsoPointer)
        {
            lock (gate)
            {
                if (still || block == null) madeAt = clock();
                x += dx;
                y += dy;
                turned += dx;
                pointer = alsoPointer;
                if (block == null) Make(0, 0);
                still = false;
            }
        }

        // The same array as before when nothing changed.
        public byte[] Block()
        {
            lock (gate)
            {
                double now = clock(), ms = now - madeAt;
                if (block == null || still || ms < StepMs) return block;
                madeAt = now;
                double part = 1 - Math.Exp(-ms / AverageMs);
                double pitch = Units(-y * part / ms), yaw = Units(-x * part / ms);
                x -= x * part;
                y -= y * part;
                still = pitch == 0 && yaw == 0;
                Make(pitch, yaw);
                return block;
            }
        }

        double Units(double perMs) { return Math.Round(perMs * 1000 / scale * UnitsPerDegree); }

        void Make(double pitch, double yaw) { block = MotionBlock.Make(++number, madeAt, pitch, yaw, 0, 0, MotionBlock.Gravity, 0); }

        // The controller is turned by a quarter between these two calls.
        public void StartMeasure() { lock (gate) turned = 0; }

        public bool Measure()
        {
            lock (gate)
            {
                double found = Math.Abs(turned) / 90;
                if (found < LeastScale || found > MostScale) return false;
                scale = found;
                return true;
            }
        }
    }
}
