using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace MoreBetter
{
    // Gives the gyroscope to emulators (Cemuhook protocol). Only answers programs of this PC.
    public sealed class MotionServer : IDisposable
    {
        public const int DefaultPort = 26760;
        const ushort Version = 1001;
        const uint AskVersion = 0x100000, AskPorts = 0x100001, AskData = 0x100002;
        public const int Ports = 4;
        const int HeaderLength = 16, DataLength = 100, ForgetMs = 5000, SilentMs = 8, SioConnectionReset = -1744830452;

        readonly Socket socket;
        readonly uint id = (uint)new Random().Next();
        // For each program, when it last asked for each controller.
        readonly Dictionary<EndPoint, int?[]> clients = new Dictionary<EndPoint, int?[]>();
        volatile bool stop;
        readonly byte[][] about = Enumerable.Range(0, Ports).Select(i => Port(i, false, false, 0)).ToArray(), seen = new byte[Ports][];
        readonly double[] nextQuiet = new double[Ports];
        readonly uint[] number = new uint[Ports];

        internal int LocalPort { get { return ((IPEndPoint)socket.LocalEndPoint).Port; } }
        public int Listeners { get { lock (clients) return clients.Count; } }

        public MotionServer(int port = DefaultPort)
        {
            socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            try
            {
                // Without this, a program that closes makes the next reading fail.
                socket.IOControl(SioConnectionReset, new byte[4], null);
                socket.Bind(new IPEndPoint(IPAddress.Loopback, port));
            }
            catch { socket.Dispose(); throw; }
            new Thread(Listen) { IsBackground = true, Name = "motion server" }.Start();
        }

        static byte[] Port(int port, bool connected, bool wireless, byte battery)
        {
            return new byte[] { (byte)port, (byte)(connected ? 2 : 0), (byte)(connected ? 2 : 0), (byte)(connected ? wireless ? 2 : 1 : 0), 0, 0, 0, 0, 0, (byte)(port + 1), battery };
        }

        static byte Level(int battery, bool charging)
        {
            return (byte)(battery < 0 ? 0 : charging ? 0xEE : battery < 10 ? 1 : battery < 30 ? 2 : battery < 60 ? 3 : battery < 90 ? 4 : 5);
        }

        byte[] Packet(uint type, params byte[][] parts)
        {
            var body = BitConverter.GetBytes(type).Concat(parts.SelectMany(p => p)).ToArray();
            var all = Encoding.ASCII.GetBytes("DSUS").Concat(BitConverter.GetBytes(Version)).Concat(BitConverter.GetBytes((ushort)body.Length)).Concat(new byte[4]).Concat(BitConverter.GetBytes(id)).Concat(body).ToArray();
            BitConverter.GetBytes(Checksum(all)).CopyTo(all, 8);
            return all;
        }

        internal static uint Checksum(byte[] packet)
        {
            var clean = (byte[])packet.Clone();
            Array.Clear(clean, 8, 4);
            return SonyReport.Checksum(clean[0], clean.Skip(1).ToArray(), clean.Length - 1);
        }

        void Listen()
        {
            var buffer = new byte[1024];
            while (!stop)
            {
                EndPoint from = new IPEndPoint(IPAddress.Any, 0);
                int length;
                try { length = socket.ReceiveFrom(buffer, ref from); }
                catch (ObjectDisposedException) { return; }
                catch (SocketException) { if (stop) return; Thread.Sleep(20); continue; }
                var ask = buffer.Take(length).ToArray();
                if (length < HeaderLength + 4 || Encoding.ASCII.GetString(ask, 0, 4) != "DSUC" || BitConverter.ToUInt32(ask, 8) != Checksum(ask)) continue;
                Answer(ask, from);
            }
        }

        void Answer(byte[] ask, EndPoint from)
        {
            uint type = BitConverter.ToUInt32(ask, HeaderLength);
            int at = HeaderLength + 4;
            if (type == AskVersion) Send(Packet(type, BitConverter.GetBytes(Version), new byte[2]), from);
            else if (type == AskPorts && ask.Length >= at + 4)
            {
                int count = Math.Max(0, Math.Min(4, BitConverter.ToInt32(ask, at)));
                for (int i = 0; i < count && at + 4 + i < ask.Length; i++)
                {
                    byte slot = ask[at + 4 + i];
                    if (slot < Ports) Send(Packet(type, about[slot], new byte[1]), from);
                }
            }
            else if (type == AskData && ask.Length >= at + 2) Register(from, ask[at], ask[at + 1], ask.Length >= at + 8 ? ask[at + 7] - 1 : 0);
        }

        // How it asks: 0 for every controller, 1 by port, 2 by address.
        void Register(EndPoint from, byte how, byte slot, int address)
        {
            lock (clients)
            {
                int?[] when;
                if (!clients.TryGetValue(from, out when)) clients[from] = when = new int?[Ports];
                for (int i = 0; i < Ports; i++) if (how == 0 || (how & 1) != 0 && i == slot || (how & 2) != 0 && i == address) when[i] = Environment.TickCount;
            }
        }

        void Send(byte[] packet, EndPoint to)
        {
            try { socket.SendTo(packet, to); }
            catch (SocketException) { }
            catch (ObjectDisposedException) { }
        }

        static byte Bit(Pad p, params Btn[] fromHigh) { int v = 0; foreach (var b in fromHigh) v = v << 1 | (p.IsDown(b) ? 1 : 0); return (byte)v; }
        static byte Axis(short v) { return (byte)((v + 32768) >> 8); }

        public void Publish(double now, bool connected, PadInfo pad, Pad p, Senses s, byte[] motion, int port = 0)
        {
            if (port >= Ports) return;
            bool fresh = motion != null && motion != seen[port];
            if (!fresh && now < nextQuiet[port]) return;
            seen[port] = motion;
            nextQuiet[port] = now + SilentMs;
            var head = about[port] = Port(port, connected, pad != null && pad.Wireless, pad == null ? (byte)0 : Level(pad.Battery, pad.Charging));
            List<EndPoint> to;
            lock (clients)
            {
                int tick = Environment.TickCount;
                foreach (var old in clients.Where(c => c.Value.All(t => !t.HasValue || unchecked(tick - t.Value) > ForgetMs)).Select(c => c.Key).ToList()) clients.Remove(old);
                to = clients.Where(c => c.Value[port].HasValue && unchecked(tick - c.Value[port].Value) <= ForgetMs).Select(c => c.Key).ToList();
            }
            if (to.Count == 0) return;
            var packet = Data(head, connected, number[port]++, now, p, s);
            foreach (var c in to) Send(packet, c);
        }

        // Its controller is not used any more.
        public void Leave(int port) { if (port < Ports) { about[port] = Port(port, false, false, 0); seen[port] = null; } }

        internal byte[] Data(byte[] port, bool connected, uint count, double now, Pad p, Senses s)
        {
            var pressed = new[] { Btn.Left, Btn.Down, Btn.Right, Btn.Up, Btn.X, Btn.A, Btn.B, Btn.Y, Btn.RB, Btn.LB }.Select(b => (byte)(p.IsDown(b) ? 255 : 0)).Concat(new[] { p.RT, p.LT });
            var touches = s.Fingers.SelectMany(f => new[] { (byte)(f.Down ? 1 : 0), (byte)f.Id }.Concat(BitConverter.GetBytes((ushort)f.X)).Concat(BitConverter.GetBytes((ushort)f.Y)));
            var values = new[] { -s.G[0], -s.G[1], -s.G[2], s.Pitch, -s.Yaw, -s.Roll }.SelectMany(v => BitConverter.GetBytes((float)v));
            return Packet(AskData, port, new[] { (byte)(connected ? 1 : 0) }, BitConverter.GetBytes(count),
                new[]
                {
                    Bit(p, Btn.Left, Btn.Down, Btn.Right, Btn.Up, Btn.Menu, Btn.R3, Btn.L3, Btn.View),
                    Bit(p, Btn.X, Btn.A, Btn.B, Btn.Y, Btn.RB, Btn.LB, Btn.RT, Btn.LT),
                    Bit(p, Btn.Guide), Bit(p, Btn.Touchpad), Axis(p.LX), Axis(p.LY), Axis(p.RX), Axis(p.RY)
                },
                pressed.ToArray(), touches.ToArray(), BitConverter.GetBytes((ulong)(now * 1000)), values.ToArray());
        }

        public void Dispose() { stop = true; socket.Dispose(); }
    }
}
