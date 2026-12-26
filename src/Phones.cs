using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace MoreBetter
{
    public class PhoneSetup
    {
        const string Letters = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        const int Length = 10;

        public bool On;
        // Part of the address in the QR code: without it, nobody on the network can play.
        public string Key = "";

        public static string NewKey()
        {
            var bytes = new byte[Length];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
            return new string(bytes.Select(b => Letters[b % Letters.Length]).ToArray());
        }

        public void Repair() { if (Key == null || Key.Length != Length || Key.Any(c => !Letters.Contains(c))) Key = ""; }
    }

    // Phones that play as controllers. Their browser opens a page of this tool, which sends back what the fingers do.
    public sealed class Phones : IDisposable
    {
        public const int FirstSlot = 101, Most = 4, FirstPort = 41717, LastPort = 41726, Extras = 8;
        public const string Signal = "PHONE:";
        const int QuietMs = 1000, GoneMs = 4000, HelloMs = 5000, WrongMs = 1000, MostGuests = 16, MostHead = 8192, MostText = 512, BetweenMs = 25, ByeMs = 1000;
        const string Salt = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";
        const int WrongKey = 4001, Full = 4002, SentAway = 4003, Leaving = 1001;

        sealed class Held { public Pad Pad; public string[] Extra; public int At; }

        sealed class Phone
        {
            public int Slot;
            public string Id;
            public Socket Line;
            public Stream Stream;
            public bool? Shakes;
            public volatile Held Now = new Held { Extra = new string[0], At = Environment.TickCount };
            public readonly AutoResetEvent Wake = new AutoResetEvent(false);
            public volatile bool Closed;
            // Waiting to be written: only the last vibration and the last words count.
            public volatile int Shake = -1;
            public volatile string Words, Echo;
            readonly object gate = new object();

            public void Write(int kind, byte[] data)
            {
                var frame = new byte[data.Length + (data.Length < 126 ? 2 : 4)];
                frame[0] = (byte)(0x80 | kind);
                frame[1] = (byte)Math.Min(data.Length, 126);
                if (data.Length >= 126) { frame[2] = (byte)(data.Length >> 8); frame[3] = (byte)data.Length; }
                Array.Copy(data, 0, frame, frame.Length - data.Length, data.Length);
                lock (gate) Stream.Write(frame, 0, frame.Length);
            }
            public void Say(string text) { Write(1, Encoding.UTF8.GetBytes(text)); }
        }

        readonly object gate = new object();
        readonly List<Phone> phones = new List<Phone>();
        // The same phone finds its place again.
        readonly Dictionary<string, int> places = new Dictionary<string, int>();
        readonly HashSet<Socket> guests = new HashSet<Socket>();
        TcpListener listener;
        string key;

        public int Port { get; private set; }
        public bool Runs { get { lock (gate) return listener != null; } }
        // The page, in the language and the colours of the window.
        public volatile string Page = "";
        public volatile byte[] Icon = new byte[0];
        // The extra buttons held on a phone. Raised by its own thread.
        public event Action<int, ICollection<string>> Touched;

        // False when every port is used by something else.
        public bool Start(IPAddress at, string secret)
        {
            lock (gate)
            {
                key = secret;
                if (listener != null) return true;
                for (int port = FirstPort; port <= LastPort; port++)
                {
                    var next = new TcpListener(at, port) { ExclusiveAddressUse = true };
                    try { next.Start(); }
                    catch (SocketException) { continue; }
                    listener = next;
                    Port = port;
                    Work.Make("phones", () => Welcome(next)).Start();
                    return true;
                }
                return false;
            }
        }

        // Another key: those who had the old one are sent away.
        public void Change(string secret) { lock (gate) key = secret; foreach (var p in All()) Close(p, WrongKey); }

        public void Stop()
        {
            TcpListener old;
            Socket[] open;
            lock (gate) { old = listener; listener = null; open = guests.ToArray(); }
            if (old != null) old.Stop();
            var playing = All();
            foreach (var p in playing) Close(p, Leaving); // the page looks for the PC until it is back
            foreach (var s in open) if (playing.All(p => p.Line != s)) s.Close();
        }

        public void Dispose() { Stop(); }

        List<Phone> All() { lock (gate) return phones.ToList(); }
        Phone At(int slot) { lock (gate) return phones.FirstOrDefault(p => p.Slot == slot); }

        public List<PadInfo> List() { lock (gate) return phones.OrderBy(p => p.Slot).Select(p => new PadInfo { Slot = p.Slot, Wireless = true, Unit = Signal + p.Id, Made = false }).ToList(); }

        public bool TryRead(int slot, out Pad pad)
        {
            var p = At(slot);
            var now = p == null ? null : p.Now;
            // The Wi-Fi hangs for a moment: nothing stays held.
            pad = now == null || unchecked(Environment.TickCount - now.At) > QuietMs ? new Pad() : now.Pad;
            return p != null;
        }

        public void Rumble(int slot, byte large, byte small)
        {
            var p = At(slot);
            if (p == null) return;
            p.Shake = large << 8 | small;
            p.Wake.Set();
        }

        // Null until its page has said it. Safari and Firefox don't let a page vibrate.
        public bool? Shakes(int slot) { var p = At(slot); return p == null ? null : p.Shakes; }

        // What its buttons do, whether games receive it. Written only when it changes.
        public void Tell(int slot, string words)
        {
            var p = At(slot);
            if (p == null || p.Words == words) return;
            p.Words = words;
            p.Wake.Set();
        }

        public bool TurnOff(int slot)
        {
            var p = At(slot);
            if (p == null) return false;
            Close(p, SentAway);
            return true;
        }

        // Its place is free at once. The line stays until the page has read why: cut at the same time, Windows can throw these words away.
        void Close(Phone p, int why)
        {
            Remove(p);
            try { p.Write(8, new[] { (byte)(why >> 8), (byte)why }); p.Line.Shutdown(SocketShutdown.Send); }
            catch (Exception e) { if (!Lost(e)) throw; p.Line.Close(); }
        }

        void Remove(Phone p)
        {
            p.Closed = true;
            p.Wake.Set();
            bool was;
            lock (gate) was = phones.Remove(p);
            if (was && Touched != null) Touched(p.Slot, new string[0]);
        }

        // Waits for the other end to hang up, but not for long.
        static void HangUp(Socket line)
        {
            try
            {
                line.Shutdown(SocketShutdown.Send);
                line.ReceiveTimeout = ByeMs;
                var rest = new byte[1024];
                int from = Environment.TickCount;
                while (line.Receive(rest) > 0 && unchecked(Environment.TickCount - from) < ByeMs) { }
            }
            catch (Exception e) { if (!Lost(e)) throw; }
            line.Close();
        }

        static bool Lost(Exception e) { return e is IOException || e is SocketException || e is ObjectDisposedException; }

        void Welcome(TcpListener by)
        {
            while (true)
            {
                Socket guest;
                try { guest = by.AcceptSocket(); }
                catch (Exception e)
                {
                    if (!Lost(e) && !(e is InvalidOperationException)) throw;
                    lock (gate) if (listener != by) return;
                    Thread.Sleep(200);
                    continue;
                }
                lock (gate)
                {
                    if (listener != by || guests.Count >= MostGuests) { guest.Close(); continue; }
                    guests.Add(guest);
                }
                Work.Make("phone", () =>
                {
                    try { Serve(guest); }
                    catch (Exception e) { if (!Lost(e)) throw; }
                    finally { HangUp(guest); lock (gate) guests.Remove(guest); }
                }).Start();
            }
        }

        // Only the network of the house: nobody from the internet.
        internal static bool IsNear(IPAddress who)
        {
            if (IPAddress.IsLoopback(who)) return true;
            var b = who.GetAddressBytes();
            return b.Length == 4 && (b[0] == 10 || b[0] == 172 && b[1] >= 16 && b[1] < 32 || b[0] == 192 && b[1] == 168 || b[0] == 169 && b[1] == 254);
        }

        void Serve(Socket guest)
        {
            var from = guest.RemoteEndPoint as IPEndPoint;
            if (from == null || !IsNear(from.Address)) return;
            guest.NoDelay = true;
            guest.ReceiveTimeout = HelloMs;
            guest.SendTimeout = 2000;
            using (var stream = new NetworkStream(guest, false))
            {
                var head = ReadHead(stream);
                if (head == null) return;
                var lines = head.Split(new[] { "\r\n" }, StringSplitOptions.None);
                var asked = lines[0].Split(' ');
                var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var l in lines.Skip(1)) { int at = l.IndexOf(':'); if (at > 0) fields[l.Substring(0, at).Trim()] = l.Substring(at + 1).Trim(); }
                string host, origin, secret;
                fields.TryGetValue("Host", out host);
                fields.TryGetValue("Origin", out origin);
                // By its number only: a page of the internet that borrows a name for this PC gets nothing.
                if (asked.Length != 3 || asked[0] != "GET" || !IsOurs(host)) { Answer(stream, "400 Bad Request", "text/plain", new byte[0]); return; }
                var path = asked[1].Split('?')[0];
                if (path == "/") Answer(stream, "200 OK", "text/html; charset=utf-8", Encoding.UTF8.GetBytes(Page));
                else if (path == "/icon.png") Answer(stream, "200 OK", "image/png", Icon);
                else if (path != "/play" || !fields.TryGetValue("Sec-WebSocket-Key", out secret) || origin != "http://" + host) Answer(stream, "404 Not Found", "text/plain", new byte[0]);
                else
                {
                    string accept;
                    using (var sha = SHA1.Create()) accept = Convert.ToBase64String(sha.ComputeHash(Encoding.ASCII.GetBytes(secret + Salt)));
                    var reply = Encoding.ASCII.GetBytes("HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: " + accept + "\r\n\r\n");
                    stream.Write(reply, 0, reply.Length);
                    Talk(guest, stream);
                }
            }
        }

        bool IsOurs(string host)
        {
            var parts = (host ?? "").Split(':');
            IPAddress number;
            return parts.Length == 2 && parts[1] == Port.ToString(CultureInfo.InvariantCulture) && parts[0].Count(c => c == '.') == 3 && IPAddress.TryParse(parts[0], out number);
        }

        static string ReadHead(Stream stream)
        {
            var all = new MemoryStream();
            var part = new byte[1024];
            int started = Environment.TickCount;
            while (all.Length < MostHead && unchecked(Environment.TickCount - started) < HelloMs)
            {
                int n = stream.Read(part, 0, part.Length);
                if (n == 0) return null;
                all.Write(part, 0, n);
                var text = Encoding.ASCII.GetString(all.GetBuffer(), 0, (int)all.Length);
                int end = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                if (end >= 0) return text.Substring(0, end);
            }
            return null;
        }

        static void Answer(Stream to, string status, string kind, byte[] body)
        {
            var head = Encoding.ASCII.GetBytes("HTTP/1.1 " + status + "\r\nContent-Type: " + kind + "\r\nContent-Length: " + body.Length + "\r\nConnection: close\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\n"
                + "Content-Security-Policy: default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src 'self'; connect-src 'self' ws:\r\n\r\n");
            to.Write(head, 0, head.Length);
            to.Write(body, 0, body.Length);
        }

        static byte[] Take(Stream from, int count)
        {
            var all = new byte[count];
            for (int n = 0; n < count; ) { int got = from.Read(all, n, count - n); if (got == 0) throw new EndOfStreamException(); n += got; }
            return all;
        }

        // One message of the browser: its kind and its text. Null for anything this page never sends.
        static string ReadFrame(Stream from, out int kind)
        {
            var head = Take(from, 2);
            kind = head[0] & 15;
            int length = head[1] & 127;
            if ((head[0] & 0xF0) != 0x80 || (head[1] & 128) == 0 || length == 127) return null;
            if (length == 126) { var more = Take(from, 2); length = more[0] << 8 | more[1]; }
            if (length > MostText) return null;
            var mask = Take(from, 4);
            var data = Take(from, length);
            for (int i = 0; i < length; i++) data[i] ^= mask[i & 3];
            return Encoding.UTF8.GetString(data);
        }

        // Takes the same time whatever is wrong in it.
        static bool Same(string a, string b)
        {
            int wrong = a.Length ^ b.Length;
            for (int i = 0; i < a.Length && i < b.Length; i++) wrong |= a[i] ^ b[i];
            return wrong == 0;
        }

        void Talk(Socket guest, Stream stream)
        {
            int kind;
            var hello = (ReadFrame(stream, out kind) ?? "").Split(' ');
            var p = new Phone { Line = guest, Stream = stream };
            string secret;
            lock (gate) secret = key;
            if (kind != 1 || hello.Length != 3 || hello[0] != "hello" || hello[2].Length == 0 || hello[2].Length > 40 || secret.Length == 0 || !Same(hello[1], secret)) { Thread.Sleep(WrongMs); Close(p, WrongKey); return; }
            p.Id = hello[2];
            var same = All().FirstOrDefault(x => x.Id == p.Id);
            if (same != null) Close(same, SentAway); // its old line, or the same page opened twice
            bool sits;
            lock (gate)
            {
                int place;
                var free = Enumerable.Range(FirstSlot, Most).Where(s => phones.All(x => x.Slot != s)).ToList();
                if (!places.TryGetValue(p.Id, out place) || !free.Contains(place)) place = free.Where(s => !places.ContainsValue(s)).Concat(free).FirstOrDefault();
                sits = place != 0 && listener != null;
                if (sits)
                {
                    foreach (var other in places.Where(x => x.Value == place).Select(x => x.Key).ToList()) places.Remove(other);
                    places[p.Id] = p.Slot = place;
                    phones.Add(p);
                }
            }
            if (!sits) { Close(p, Full); return; }
            guest.ReceiveTimeout = GoneMs;
            Work.Make("phone writer", () => WriteTo(p)).Start();
            try
            {
                while (!p.Closed)
                {
                    var text = ReadFrame(stream, out kind);
                    if (text == null || kind == 8 || p.Closed) break;
                    if (kind == 1) Hear(p, text);
                }
            }
            finally { Remove(p); }
        }

        void Hear(Phone p, string text)
        {
            if (text.StartsWith("t")) { p.Echo = text; p.Wake.Set(); return; }
            if (text == "c,0" || text == "c,1") { p.Shakes = text == "c,1"; return; }
            var before = p.Now;
            var now = Read(text);
            if (now == null) return;
            p.Now = now;
            if (!now.Extra.SequenceEqual(before.Extra) && Touched != null) Touched(p.Slot, now.Extra);
        }

        // "s,buttons,LT,RT,LX,LY,RX,RY,extra buttons"
        static Held Read(string text)
        {
            var parts = text.Split(',');
            var n = new int[8];
            if (parts.Length != 9 || parts[0] != "s") return null;
            for (int i = 0; i < 8; i++) if (!int.TryParse(parts[i + 1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out n[i])) return null;
            var pad = new Pad { LT = Level(n[1]), RT = Level(n[2]), LX = Side(n[3]), LY = Side(n[4]), RX = Side(n[5]), RY = Side(n[6]) };
            for (var b = Btn.A; b <= Btn.Touchpad; b++) if (b != Btn.LT && b != Btn.RT && (n[0] >> (int)b & 1) != 0) pad.Set(b, true);
            return new Held { Pad = pad, At = Environment.TickCount, Extra = Enumerable.Range(0, Extras).Where(i => (n[7] >> i & 1) != 0).Select(i => Signal + (i + 1)).ToArray() };
        }
        static byte Level(int v) { return (byte)Math.Max(0, Math.Min(255, v)); }
        static short Side(int v) { return (short)Math.Max(-short.MaxValue, Math.Min(short.MaxValue, v)); }

        void WriteTo(Phone p)
        {
            string said = null;
            int shaken = 0;
            try
            {
                while (!p.Closed)
                {
                    p.Wake.WaitOne(1000);
                    if (p.Closed) return;
                    var echo = p.Echo;
                    if (echo != null) { p.Echo = null; p.Say(echo); }
                    var words = p.Words;
                    if (words != null && words != said) { said = words; p.Say(words); }
                    int shake = p.Shake;
                    if (shake < 0 || shake == shaken) continue;
                    shaken = shake;
                    p.Say("v," + (shake >> 8) + "," + (shake & 255));
                    Thread.Sleep(BetweenMs);
                    if (p.Shake != shaken) p.Wake.Set();
                }
            }
            catch (Exception e) { if (!Lost(e)) throw; Remove(p); }
        }

        // The numbers of this PC on its networks, the most likely one first.
        public static List<string> Addresses()
        {
            var found = new List<KeyValuePair<int, string>>();
            foreach (var n in NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.NetworkInterfaceType != NetworkInterfaceType.Tunnel))
            {
                var about = n.GetIPProperties();
                bool leads = about.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
                bool made = new[] { "virtual", "vethernet", "vmware", "vpn", "tap-" }.Any(w => (n.Description + " " + n.Name).ToLowerInvariant().Contains(w));
                int rank = (leads ? 0 : 2) + (made ? 1 : 0);
                foreach (var a in about.UnicastAddresses.Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && IsNear(a.Address) && a.Address.GetAddressBytes()[0] != 169))
                    found.Add(new KeyValuePair<int, string>(rank, a.Address.ToString()));
            }
            return found.OrderBy(f => f.Key).Select(f => f.Value).Distinct().ToList();
        }
    }

    // The firewall of Windows, which keeps phones out until the user says yes.
    static class Door
    {
        public const string Argument = "--let-phones-in", Rule = "DS4 Windows More Better (phone)";
        const string Kept = @"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\FirewallRules";

        public static bool IsOpen()
        {
            using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(Kept))
                return k != null && IsOpen(k.GetValueNames().Select(n => k.GetValue(n) as string), System.Windows.Forms.Application.ExecutablePath);
        }

        // "v2.33|Action=Allow|Active=TRUE|Dir=In|Protocol=6|App=C:\...|Name=...|". Windows gives way to a rule that blocks.
        internal static bool IsOpen(IEnumerable<string> rules, string exe)
        {
            bool open = false;
            foreach (var rule in rules.Where(r => r != null))
            {
                var parts = rule.Split('|');
                Func<string, string> of = name => parts.Where(p => p.StartsWith(name + "=", StringComparison.OrdinalIgnoreCase)).Select(p => p.Substring(name.Length + 1)).FirstOrDefault();
                var app = of("App");
                if (app == null || !string.Equals(Environment.ExpandEnvironmentVariables(app), exe, StringComparison.OrdinalIgnoreCase)) continue;
                if (of("Active") != "TRUE" || of("Dir") != "In" || (of("Protocol") ?? "6") != "6") continue;
                if (of("Action") == "Block") return false;
                // One made by the question of Windows may only count at home, or only in public.
                open |= of("Action") == "Allow" && of("Profile") == null;
            }
            return open;
        }

        // As an administrator. Only this program, only these ports, only the network of the house.
        public static int Open()
        {
            var exe = System.Windows.Forms.Application.ExecutablePath;
            Shell("advfirewall firewall delete rule name=all dir=in program=\"" + exe + "\"");
            return Shell("advfirewall firewall add rule name=\"" + Rule + "\" dir=in action=allow program=\"" + exe + "\" protocol=TCP localport=" + Phones.FirstPort + "-" + Phones.LastPort + " remoteip=localsubnet profile=any");
        }

        static int Shell(string what)
        {
            using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "netsh.exe"), what) { UseShellExecute = false, CreateNoWindow = true }))
            {
                p.WaitForExit();
                return p.ExitCode;
            }
        }
    }
}
