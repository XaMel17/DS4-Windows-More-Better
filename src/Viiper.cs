using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Media;

namespace MoreBetter
{
    // Makes PS5 controllers: a separate program, started when needed and asked over a local connection.
    // Its driver, usbip-win2, plugs them into Windows.
    public class Viiper
    {
        const int AnswerMs = 3000, KnockMs = 300, StartMs = 8000;
        static readonly string Exe = Path.Combine(Services.DefaultFolder, "viiper", "viiper.exe");
        static readonly Guid DriverInterface = new Guid("B4030C06-DC5F-4FCC-87EB-E5515A0935C0");

        public static readonly Driver Server = new Driver
        {
            Name = "VIIPER", File = "viiper-windows-amd64.exe", Bytes = 14575432, Kept = Exe,
            Address = "https://github.com/Alia5/VIIPER/releases/download/v0.10.1/viiper-windows-amd64.exe",
            Sha256 = "813509C17016934E0ED9349C4FF03AB1AD8BA23503AA8C3A9C1B4120F4ABDD7F",
            Page = "https://github.com/Alia5/VIIPER/releases/latest"
        };

        public static readonly Driver Plug = new Driver
        {
            Name = "usbip-win2", File = "USBip-0.9.8.1-x64.exe", Bytes = 26083632, Arguments = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /RESTARTEXITCODE=3010 /TYPE=compact /NOICONS",
            Address = "https://github.com/vadimgrn/usbip-win2/releases/download/v.0.9.8.1/USBip-0.9.8.1-x64.exe",
            Sha256 = "38CAD6D4432B52D5BB9409D9AD03B72FDFFC4ADA4CD3A48FBECA1A2752A8518A",
            Page = "https://github.com/vadimgrn/usbip-win2/releases/latest"
        };

        // Its controllers have the same ID as a real one.
        public static bool There { get { return File.Exists(Exe); } }
        public virtual bool HasServer { get { var f = new FileInfo(Exe); return f.Exists && f.Length == Server.Bytes; } }
        public virtual bool HasDriver { get { return VirtualPad.FindInterface(DriverInterface) != null; } }
        // PS5 controllers made by a program that Windows shows now.
        public virtual int Shown { get { return DeviceTree.Known(@"USB\VID_054C&PID_0CE6", true).Count(DeviceTree.IsVirtual); } }

        protected int Port = 3242;
        readonly object gate = new object();
        Process mine;
        int users;

        public void Enter()
        {
            lock (gate)
            {
                if (!Answers()) Start();
                users++;
            }
        }

        // The one started here ends with its last controller. One that was already there stays.
        public void Leave()
        {
            lock (gate) if (--users == 0) End();
        }

        void Start()
        {
            End();
            mine = Launch();
            var waited = Stopwatch.StartNew();
            while (!Answers())
            {
                bool gone = mine != null && mine.HasExited;
                if (!gone && waited.ElapsedMilliseconds < StartMs) { Thread.Sleep(50); continue; }
                End();
                throw new InvalidOperationException(L.T("VIIPER doesn't start. Choose PS4 in the Controllers tab."));
            }
        }

        void End()
        {
            if (mine == null) return;
            try { if (!mine.HasExited) mine.Kill(); }
            catch (Exception e) { if (!(e is InvalidOperationException || e is System.ComponentModel.Win32Exception)) throw; }
            mine.Dispose();
            mine = null;
        }

        protected virtual Process Launch()
        {
            // Kept open so that nothing can replace the file between the check and the start.
            using (var held = new FileStream(Exe, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (Installer.Hash(held) != Server.Sha256) throw new InvalidDataException(L.T("the downloaded file is not the official one"));
                // Only for this PC: other machines of the network have no access.
                return Process.Start(new ProcessStartInfo(Exe, "server --no-tray --update-notify=none --api.addr=127.0.0.1:" + Port + " --usb.addr=127.0.0.1:" + (Port - 1)) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(Exe) });
            }
        }

        bool Answers()
        {
            try { return Ask("ping", KnockMs).ContainsKey("server"); }
            catch (Exception e) { if (e is IOException || e is SocketException || e is InvalidOperationException) return false; throw; }
        }

        internal TcpClient Open(string request, int ms = AnswerMs)
        {
            var link = new TcpClient { NoDelay = true, SendTimeout = AnswerMs };
            try
            {
                var asked = link.BeginConnect("127.0.0.1", Port, null, null);
                if (!asked.AsyncWaitHandle.WaitOne(ms)) throw new IOException(L.T("VIIPER is not answering."));
                link.EndConnect(asked);
                var bytes = Encoding.UTF8.GetBytes(request + "\0");
                link.GetStream().Write(bytes, 0, bytes.Length);
                return link;
            }
            catch { link.Close(); throw; }
        }

        internal Dictionary<string, object> Ask(string request, int ms = AnswerMs)
        {
            using (var link = Open(request, ms))
            {
                link.ReceiveTimeout = Math.Max(ms, 1000);
                string text;
                using (var reader = new StreamReader(link.GetStream(), Encoding.UTF8)) text = reader.ReadToEnd().Trim('\0', '\r', '\n', ' ');
                Dictionary<string, object> answer;
                try { answer = text.Length == 0 ? new Dictionary<string, object>() : new JavaScriptSerializer().DeserializeObject(text) as Dictionary<string, object>; }
                catch (ArgumentException) { answer = null; }
                if (answer == null) throw new InvalidOperationException(L.T("VIIPER is not answering."));
                object status, why;
                if (answer.TryGetValue("status", out status) && status is int && (int)status >= 400) throw new InvalidOperationException("VIIPER: " + (answer.TryGetValue("detail", out why) ? why : status));
                return answer;
            }
        }
    }

    // What travels between the tool and VIIPER for one PS5 controller.
    static class ViiperReport
    {
        public const int Length = 33, AnswerLength = 31, EffectLength = 11;
        const int Wide = 1920, High = 1080, DualShockHigh = 942;
        const short Gravity = 8192;

        // "motion" as a PS4 controller sends it. Without it, the controller lies flat and still.
        public static byte[] Write(Pad p, byte[] motion)
        {
            var r = new byte[Length];
            var sticks = DualShock.Report(p);
            for (int i = 0; i < 4; i++) r[i] = (byte)(sticks[i] - 128);
            int buttons = (p.LT > 0 ? 1 << 10 : 0) | (p.RT > 0 ? 1 << 11 : 0);
            foreach (var b in DualShock.Bits) if (p.IsDown(b.Key)) buttons |= 1 << b.Value;
            BitConverter.GetBytes(buttons).CopyTo(r, 4);
            r[8] = (byte)(p.Buttons & 15);
            r[9] = p.LT;
            r[10] = p.RT;
            if (motion == null) { BitConverter.GetBytes(Gravity).CopyTo(r, 29); return r; }
            for (int finger = 0; finger < 2; finger++)
            {
                int from = 34 + finger * 4, to = 11 + finger * 5;
                if ((motion[from] & 0x80) != 0) continue;
                int x = motion[from + 1] | (motion[from + 2] & 15) << 8, y = (motion[from + 2] >> 4 | motion[from + 3] << 4) * High / DualShockHigh;
                BitConverter.GetBytes((ushort)Math.Min(Wide, x)).CopyTo(r, to);
                BitConverter.GetBytes((ushort)Math.Min(High, y)).CopyTo(r, to + 2);
                r[to + 4] = 1;
            }
            Array.Copy(motion, 12, r, 21, 12);
            return r;
        }

        public static bool Shakes(byte[] a) { return (a[0] & 3) != 0; }
        // Without this flag, games send half of the strength they want.
        public static byte Strength(byte[] a, int at) { return !Shakes(a) ? (byte)0 : (a[2] & 4) != 0 ? a[at] : (byte)Math.Min(255, a[at] * 2); }
        public static byte Small(byte[] a) { return Strength(a, 3); }
        public static byte Large(byte[] a) { return Strength(a, 4); }
        public static Color? Light(byte[] a) { return (a[1] & 4) != 0 ? Color.FromRgb(a[5], a[6], a[7]) : (Color?)null; }
        // The effect of a trigger, or null when this message leaves it alone.
        public static byte[] Right(byte[] a) { return (a[0] & 4) != 0 ? a.Skip(9).Take(EffectLength).ToArray() : null; }
        public static byte[] Left(byte[] a) { return (a[0] & 8) != 0 ? a.Skip(20).Take(EffectLength).ToArray() : null; }
    }

    public sealed class ViiperPad : IVirtualPad
    {
        internal static int ArriveMs = 6000;

        readonly Viiper server;
        readonly int bus;
        readonly TcpClient link;
        readonly NetworkStream stream;
        readonly Thread reader;
        volatile bool disposed;
        volatile byte[] lightAsked;

        public event Action<byte, byte> Rumble;
        public event Action<byte[], byte[]> Resist;
        public bool UsesSlot { get { return false; } }
        public Color? Light { get { var c = lightAsked; return c == null || c[0] + c[1] + c[2] == 0 ? (Color?)null : Color.FromRgb(c[0], c[1], c[2]); } }

        public ViiperPad(Viiper server)
        {
            this.server = server;
            if (!server.HasServer || !server.HasDriver) throw new InvalidOperationException(L.T("The PS5 controller needs VIIPER and usbip-win2. Install them in the Controllers tab, or choose PS4 there."));
            server.Enter();
            try
            {
                int before = server.Shown;
                bus = Convert.ToInt32(server.Ask("bus/create")["busId"]);
                var device = server.Ask("bus/" + bus + "/add {\"type\":\"dualsense\"}")["devId"];
                link = server.Open("bus/" + bus + "/" + device);
                stream = link.GetStream();
                Submit(new Pad());
                var waited = Stopwatch.StartNew();
                while (server.Shown <= before)
                {
                    if (waited.ElapsedMilliseconds > ArriveMs) throw new InvalidOperationException(L.T("Windows doesn't show the PS5 controller. Restart Windows, or choose PS4 in the Controllers tab."));
                    Thread.Sleep(50);
                }
            }
            catch { Unplug(); throw; }
            reader = Work.Make("viiper", Listen);
            reader.Start();
        }

        public bool Submit(Pad p, byte[] motion = null)
        {
            var r = ViiperReport.Write(p, motion);
            try { stream.Write(r, 0, r.Length); return true; }
            catch (IOException) { throw new IOException(L.T("VIIPER stopped: the PS5 controller is gone.")); }
        }

        void Listen()
        {
            var a = new byte[ViiperReport.AnswerLength];
            byte[] left = null, right = null;
            while (Fill(a))
            {
                var light = ViiperReport.Light(a);
                if (light.HasValue) lightAsked = new[] { light.Value.R, light.Value.G, light.Value.B };
                var shake = Rumble;
                if (shake != null) shake(ViiperReport.Large(a), ViiperReport.Small(a));
                byte[] l = ViiperReport.Left(a) ?? left, r = ViiperReport.Right(a) ?? right;
                if (Same(l, left) && Same(r, right)) continue;
                left = l;
                right = r;
                var resist = Resist;
                if (resist != null) resist(left, right);
            }
        }

        static bool Same(byte[] a, byte[] b) { return a == b || a != null && b != null && a.SequenceEqual(b); }

        bool Fill(byte[] a)
        {
            try
            {
                for (int got = 0, n; got < a.Length; got += n) if ((n = stream.Read(a, got, a.Length - got)) <= 0) return false;
                return !disposed;
            }
            catch (IOException) { return false; }
            catch (ObjectDisposedException) { return false; }
        }

        void Unplug()
        {
            if (link != null) link.Close();
            if (bus > 0)
                try { server.Ask("bus/remove " + bus); }
                catch (Exception e) { if (!(e is IOException || e is SocketException || e is InvalidOperationException)) throw; }
            server.Leave();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Unplug();
            reader.Join(1000);
        }
    }
}
