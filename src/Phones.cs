using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace MoreBetter
{
    public class PhoneSetup
    {
        const string Letters = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        const int Length = 10;

        public bool On;
        // Phones may also move the mouse and type on this PC.
        public bool Desk;
        // Part of the address in the QR code: without it, nobody on the network can play.
        public string Key = "";
        // Where each phone wants its buttons. The last one used comes first.
        public List<PhoneLook> Looks = new List<PhoneLook>();
        const int MostLooks = 16;

        // Another address of this PC gives a phone another name: one of the same make then lends its buttons.
        public string LookOf(string id, string about)
        {
            lock (Looks)
            {
                var own = Looks.FirstOrDefault(l => l.Id == id) ?? Looks.FirstOrDefault(l => l.About == about && about.Length > 0);
                return own == null ? null : own.Places;
            }
        }

        public void Keep(string id, string about, string places)
        {
            lock (Looks)
            {
                Looks.RemoveAll(l => l.Id == id);
                Looks.Insert(0, new PhoneLook { Id = id, About = about, Places = places });
                if (Looks.Count > MostLooks) Looks.RemoveRange(MostLooks, Looks.Count - MostLooks);
            }
        }

        public static string NewKey()
        {
            var bytes = new byte[Length];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
            return new string(bytes.Select(b => Letters[b % Letters.Length]).ToArray());
        }

        public void Repair()
        {
            if (Key == null || Key.Length != Length || Key.Any(c => !Letters.Contains(c))) Key = "";
            Looks = (Looks ?? new List<PhoneLook>()).Where(l => l != null && l.Id != null && l.About != null && (l.Places = PhoneLook.Clean(l.Places)) != null).Take(MostLooks).ToList();
        }
    }

    public class PhoneLook
    {
        public string Id, About, Places;

        static readonly string[] Groups = { "pad", "wide", "tall" };
        const int MostItems = 16;

        // {"pad":{"LT":[x,y,size]}}, x and y as parts of the screen. Rebuilt from what is understood, null when nothing is.
        public static string Clean(string text)
        {
            Dictionary<string, object> read;
            try { read = new JavaScriptSerializer().DeserializeObject(text ?? "") as Dictionary<string, object>; }
            catch (Exception e) { if (!(e is ArgumentException || e is InvalidOperationException)) throw; return null; }
            if (read == null) return null;
            var groups = new List<string>();
            foreach (var name in Groups)
            {
                object found;
                var items = read.TryGetValue(name, out found) ? found as Dictionary<string, object> : null;
                if (items == null) continue;
                var kept = items.Where(i => i.Key.Length > 0 && i.Key.Length <= 8 && i.Key.All(c => c >= '0' && c <= '9' || c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z')).Select(i => new { i.Key, At = Numbers(i.Value as object[]) }).Where(i => i.At != null).Take(MostItems);
                groups.Add("\"" + name + "\":{" + string.Join(",", kept.Select(i => "\"" + i.Key + "\":[" + string.Join(",", i.At.Select(v => v.ToString("0.####", CultureInfo.InvariantCulture))) + "]")) + "}");
            }
            return "{" + string.Join(",", groups) + "}";
        }

        static double[] Numbers(object[] v)
        {
            if (v == null || v.Length != 3 || v.Any(x => !(x is int || x is decimal || x is double))) return null;
            var n = v.Select(x => Convert.ToDouble(x, CultureInfo.InvariantCulture)).ToArray();
            return new[] { Math.Max(0, Math.Min(1, n[0])), Math.Max(0, Math.Min(1, n[1])), Math.Max(.4, Math.Min(3, n[2])) };
        }
    }

    // Phones that play as controllers. Their browser opens a page of this tool, which sends back what the fingers do.
    public sealed class Phones : IDisposable
    {
        public const int FirstSlot = 101, Most = 4, FirstPort = 41717, LastPort = 41726, Extras = 8;
        public const string Signal = "PHONE:";
        const int QuietMs = 1000, GoneMs = 4000, HelloMs = 5000, WrongMs = 1000, MostGuests = 16, MostHead = 8192, MostText = 2048, BetweenMs = 25, ByeMs = 1000, TapMs = 25;
        const string Salt = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";
        const int WrongKey = 4001, Full = 4002, SentAway = 4003, Leaving = 1001;
        // The site of the tool also opens this page: phones find a certificate there that they trust, and their browser asks before it lets it reach this PC.
        public const string Site = "https://xamel17.github.io", SitePage = Site + "/DS4-Windows-More-Better/play/";
        // Why the gyroscope of a phone gives nothing although it is on. The numbers are those of its page.
        public const int Blocked = 1, Nothing = 2, NoGyro = 3;

        sealed class Held
        {
            public Pad Pad;
            public string[] Extra;
            public int At;
            // One bit for each thing held, sticks left out.
            public long Bits { get { return Pad.Buttons | (Pad.LT > 0 ? 1L << 40 : 0) | (Pad.RT > 0 ? 1L << 41 : 0) | Extra.Aggregate(0L, (all, x) => all | 1L << 41 + int.Parse(x.Substring(Signal.Length))); } }
        }

        sealed class Phone
        {
            public int Slot;
            public string Id;
            public Socket Line;
            public Stream Stream;
            // It gets its messages as the endless answer of one request, and sends its own as others. See Listen.
            public bool Asks;
            public string Pass;
            public volatile int HeardAt = Environment.TickCount;
            public bool? Shakes;
            public string About = "";
            public readonly Beat Beat = new Beat();
            public volatile int Late = -1; // tenths of a millisecond on the way to this PC, as its page measures it
            public volatile int Mute;
            public volatile byte[] Moves;
            public volatile int MovedAt;
            public int Turns;
            public readonly Stopwatch Since = Stopwatch.StartNew(); // its last press: the ticks of Windows are 16 ms apart, too coarse here
            public long Pressed;
            public volatile Held Now = new Held { Extra = new string[0], At = Environment.TickCount };
            public readonly AutoResetEvent Wake = new AutoResetEvent(false);
            public volatile bool Closed, Leaves;
            // Desk: it shows its mouse and keyboard. Plays: it is a controller too, from its first button on.
            public volatile bool Desk, Plays = true;
            public readonly ManualResetEvent Told = new ManualResetEvent(false);
            // Waiting to be written: only the last vibration and the last words count.
            public volatile int Shake = -1;
            public volatile string Words, Echo, Look;
            readonly object gate = new object();

            public void Write(int kind, byte[] data)
            {
                if (Asks)
                {
                    var line = kind == 8 ? "x," + (data[0] << 8 | data[1]) : Encoding.UTF8.GetString(data);
                    var body = Encoding.UTF8.GetBytes(line + "\n");
                    var part = Encoding.ASCII.GetBytes(body.Length.ToString("x") + "\r\n").Concat(body).Concat(Encoding.ASCII.GetBytes(kind == 8 ? "\r\n0\r\n\r\n" : "\r\n")).ToArray();
                    lock (gate) Stream.Write(part, 0, part.Length);
                    return;
                }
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
        // Where a phone puts its buttons, and the places it asks for: its name, its make, then the places.
        public event Action<string, string, string> Arranged;
        public Func<string, string, string> LookOf = (id, about) => null;
        // What the mouse and the keyboard of a phone do, null once they let go. Then those that want them without being allowed to.
        public event Action<int, string> Typed;
        public event Action<int> DeskAsked;
        volatile bool mayType;
        public bool MayType { get { return mayType; } set { mayType = value; if (!value) foreach (var p in All()) LetGo(p); } }
        void LetGo(Phone p) { if (Typed != null) Typed(p.Slot, null); }
        // Browsers keep their gyroscope for protected pages. Made when the first phone asks for one.
        public Func<X509Certificate2> Papers = () => PhonePapers.Make(new string[0]);
        X509Certificate2 papers;
        readonly object papersGate = new object();
        X509Certificate2 Shown() { lock (papersGate) return papers ?? (papers = Papers()); }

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

        // Those that only show their mouse and keyboard: no controller is made for them.
        public List<int> Desks() { lock (gate) return phones.Where(p => !p.Plays).Select(p => p.Slot).ToList(); }
        // Silent for a moment: nothing stays held.
        public void Rest() { foreach (var p in All()) if (p.Desk && unchecked(Environment.TickCount - p.HeardAt) > QuietMs + QuietMs / 2) LetGo(p); }

        public List<PadInfo> List() { lock (gate) return phones.Where(p => p.Plays).OrderBy(p => p.Slot).Select(p => new PadInfo { Slot = p.Slot, Wireless = true, Unit = Signal + p.Id, Made = false }).ToList(); }

        public bool TryRead(int slot, out Pad pad)
        {
            var p = At(slot);
            var now = p == null ? null : p.Now;
            // The Wi-Fi hangs for a moment: nothing stays held.
            pad = now == null || unchecked(Environment.TickCount - now.At) > QuietMs ? new Pad() : now.Pad;
            return p != null;
        }

        // As a PS4 controller sends them. Null when its gyroscope is off, or silent for a moment.
        public byte[] Motion(int slot)
        {
            var p = At(slot);
            return p == null || p.Moves == null || unchecked(Environment.TickCount - p.MovedAt) > QuietMs ? null : p.Moves;
        }
        public Beat BeatOf(int slot) { var p = At(slot); return p == null ? null : p.Beat; }
        // 0 when all is well.
        public int MuteOf(int slot) { var p = At(slot); return p == null ? 0 : p.Mute; }
        // In milliseconds, below 0 when its page has not measured it yet.
        public double DelayOf(int slot) { var p = At(slot); return p == null || p.Late < 0 ? -1 : p.Late / 10.0; }
        // "Chrome Android", or "".
        public string BrowserOf(int slot) { var p = At(slot); return p == null ? "" : p.About.Split('|')[0]; }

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
            p.Leaves = true;
            Remove(p);
            try { p.Write(8, new[] { (byte)(why >> 8), (byte)why }); p.Line.Shutdown(SocketShutdown.Send); }
            catch (Exception e) { if (!Lost(e)) throw; p.Line.Close(); }
            finally { p.Told.Set(); }
        }

        // The thread that reads it hangs up on its way out: not before these words have left.
        void Left(Phone p) { Remove(p); if (p.Leaves) p.Told.WaitOne(ByeMs); }

        void Remove(Phone p)
        {
            p.Closed = true;
            p.Wake.Set();
            bool was;
            lock (gate) was = phones.Remove(p);
            if (was) LetGo(p);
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

        static bool Lost(Exception e) { return e is IOException || e is SocketException || e is ObjectDisposedException || e is AuthenticationException; }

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
                }, ThreadPriority.Highest).Start();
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
            // The first byte tells a protected page from a plain one: both have the same address.
            var first = new byte[1];
            if (guest.Receive(first, 0, 1, SocketFlags.Peek) == 0) return;
            bool safe = first[0] == TlsHello;
            using (var plain = new NetworkStream(guest, false))
            using (var stream = safe ? Protect(plain) : plain)
            using (var reader = new BufferedStream(stream, 4096))
                while (Answer(guest, stream, reader, safe)) guest.ReceiveTimeout = GoneMs;
        }

        const byte TlsHello = 0x16;

        Stream Protect(Stream plain)
        {
            var made = new SslStream(plain, true);
            made.AuthenticateAsServer(Shown(), false, SslProtocols.Tls12, false);
            return made;
        }

        // True when the same line can ask for something else.
        bool Answer(Socket guest, Stream stream, Stream reader, bool safe)
        {
            var head = ReadHead(reader);
            if (head == null) return false;
            var lines = head.Split(new[] { "\r\n" }, StringSplitOptions.None);
            var asked = lines[0].Split(' ');
            var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var l in lines.Skip(1)) { int at = l.IndexOf(':'); if (at > 0) fields[l.Substring(0, at).Trim()] = l.Substring(at + 1).Trim(); }
            string host, origin, secret;
            fields.TryGetValue("Host", out host);
            fields.TryGetValue("Origin", out origin);
            bool fromSite = origin == Site, own = fromSite || origin == (safe ? "https://" : "http://") + host;
            // By its number only: a page of the internet that borrows a name for this PC gets nothing.
            if (asked.Length != 3 || !IsOurs(host) || asked[0] != "GET" && (asked[0] != "POST" || !own)) { Answer(stream, "400 Bad Request", "text/plain", new byte[0]); return false; }
            var path = asked[1].Split('?')[0];
            if (asked[0] == "POST")
            {
                string length;
                int size;
                if (!fields.TryGetValue("Content-Length", out length) || !int.TryParse(length, NumberStyles.None, CultureInfo.InvariantCulture, out size) || size > MostText) { Answer(stream, "400 Bad Request", "text/plain", new byte[0]); return false; }
                var body = Encoding.UTF8.GetString(Take(reader, size));
                if (path == "/listen") { Listen(guest, stream, body, fromSite); return false; }
                var said = path.StartsWith("/say/") ? path.Substring(5) : "";
                var p = All().FirstOrDefault(x => x.Asks && Same(x.Pass, said));
                if (p != null) foreach (var line in body.Split('\n')) Hear(p, line);
                var done = Encoding.ASCII.GetBytes("HTTP/1.1 " + (p != null ? "204 No Content" : "410 Gone") + "\r\nCache-Control: no-store\r\n" + (fromSite ? ForSite : "") + (p != null ? "" : "Content-Length: 0\r\n") + "\r\n");
                stream.Write(done, 0, done.Length);
                return true;
            }
            if (path == "/") { var page = Encoding.UTF8.GetBytes(Page); Answer(stream, "200 OK", "text/html; charset=utf-8", page, fromSite ? ForSite + "Access-Control-Expose-Headers: Proof\r\nProof: " + ProofOf(page) + "\r\n" : ""); }
            else if (path == "/icon.png") Answer(stream, "200 OK", "image/png", Icon);
            else if (path == "/ok") Answer(stream, "200 OK", "text/plain", new byte[0]); // the plain page learns here that the protected one opens
            else if (path != "/play" || !fields.TryGetValue("Sec-WebSocket-Key", out secret) || !own) Answer(stream, "404 Not Found", "text/plain", new byte[0]);
            else
            {
                string accept;
                using (var sha = SHA1.Create()) accept = Convert.ToBase64String(sha.ComputeHash(Encoding.ASCII.GetBytes(secret + Salt)));
                var reply = Encoding.ASCII.GetBytes("HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: " + accept + "\r\n\r\n");
                stream.Write(reply, 0, reply.Length);
                Talk(guest, stream, reader);
            }
            return false;
        }

        bool IsOurs(string host)
        {
            var parts = (host ?? "").Split(':');
            IPAddress number;
            return parts.Length == 2 && parts[1] == Port.ToString(CultureInfo.InvariantCulture) && parts[0].Count(c => c == '.') == 3 && IPAddress.TryParse(parts[0], out number);
        }

        static string ReadHead(Stream stream)
        {
            var all = new StringBuilder();
            int started = Environment.TickCount, ending = 0;
            while (all.Length < MostHead && unchecked(Environment.TickCount - started) < HelloMs)
            {
                int c = stream.ReadByte();
                if (c < 0) return null;
                all.Append((char)c);
                ending = c == (ending % 2 == 0 ? '\r' : '\n') ? ending + 1 : c == '\r' ? 1 : 0;
                if (ending == 4) return all.ToString(0, all.Length - 4);
            }
            return null;
        }

        const string ForSite = "Access-Control-Allow-Origin: " + Site + "\r\n";

        // The site only opens the page of a PC that knows the code, not that of any device with the same number on another network.
        string ProofOf(byte[] page)
        {
            string secret;
            lock (gate) secret = key;
            using (var mac = new HMACSHA256(Encoding.ASCII.GetBytes(secret))) return string.Concat(mac.ComputeHash(page).Select(b => b.ToString("x2")));
        }

        static void Answer(Stream to, string status, string kind, byte[] body, string more = "")
        {
            var head = Encoding.ASCII.GetBytes("HTTP/1.1 " + status + "\r\nContent-Type: " + kind + "\r\nContent-Length: " + body.Length + "\r\nConnection: close\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\n"
                + "Content-Security-Policy: default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src 'self'; connect-src 'self' ws: wss: https:\r\n" + more + "\r\n");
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

        void Talk(Socket guest, Stream stream, Stream reader)
        {
            int kind;
            var hello = ReadFrame(reader, out kind);
            var p = new Phone { Line = guest, Stream = stream };
            if (!Sit(p, kind == 1 ? hello : null)) return;
            guest.ReceiveTimeout = GoneMs;
            try
            {
                while (!p.Closed)
                {
                    var text = ReadFrame(reader, out kind);
                    if (text == null || kind == 8 || p.Closed) break;
                    if (kind == 1) foreach (var line in text.Split('\n')) Hear(p, line);
                }
            }
            finally { Left(p); }
        }

        // For the browsers that refuse a WebSocket to a certificate they don't know, even once their owner accepted the page.
        void Listen(Socket guest, Stream stream, string hello, bool fromSite)
        {
            var secret = new byte[16];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(secret);
            var p = new Phone { Line = guest, Stream = stream, Asks = true, Pass = string.Concat(secret.Select(b => b.ToString("x2"))) };
            var head = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/octet-stream\r\nTransfer-Encoding: chunked\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nConnection: close\r\n" + (fromSite ? ForSite : "") + "\r\n");
            stream.Write(head, 0, head.Length);
            // Some browsers keep the first bytes for themselves until there are enough of them.
            p.Say(new string(' ', 1024));
            if (!Sit(p, hello)) return;
            try
            {
                p.Say("k," + p.Pass);
                while (!p.Closed && unchecked(Environment.TickCount - p.HeardAt) < GoneMs) Thread.Sleep(100);
            }
            finally { Left(p); }
        }

        // "hello", the code, the name that this phone gave itself, then "desk" when it opens on its mouse and keyboard.
        bool Sit(Phone p, string text)
        {
            var hello = (text ?? "").Split(' ');
            string secret;
            lock (gate) secret = key;
            bool desk = hello.Length == 4 && hello[3] == "desk";
            if (hello.Length != 3 && !desk || hello[0] != "hello" || hello[2].Length == 0 || hello[2].Length > 40 || secret.Length == 0 || !Same(hello[1], secret)) { Thread.Sleep(WrongMs); Close(p, WrongKey); return false; }
            p.Id = hello[2];
            p.Desk = desk;
            p.Plays = !desk;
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
            if (!sits) { Close(p, Full); return false; }
            Work.Make("phone writer", () => WriteTo(p), ThreadPriority.AboveNormal).Start();
            if (desk) Show(p, true);
            return true;
        }

        void Show(Phone p, bool desk)
        {
            p.Desk = desk;
            LetGo(p);
            if (desk && !mayType && DeskAsked != null) DeskAsked(p.Slot);
        }

        void Hear(Phone p, string text)
        {
            p.HeardAt = Environment.TickCount;
            if (text.Length > 2 && text[1] == ',' && "pwbkx".IndexOf(text[0]) >= 0) { if (p.Desk && mayType && Typed != null) Typed(p.Slot, text); return; }
            if (text == "q,0" || text == "q,1") { Show(p, text == "q,1"); return; }
            if (text.StartsWith("t")) { p.Echo = text; p.Wake.Set(); return; }
            if (text.StartsWith("g,")) { Move(p, text); return; }
            if (text == "g") { p.Moves = null; return; }
            if (text.StartsWith("s")) { p.Plays = true; Press(p, text); return; }
            if (text == "c,0" || text == "c,1") { p.Shakes = text == "c,1"; return; }
            if (text.Length == 3 && text.StartsWith("m,") && text[2] >= '0' && text[2] <= '0' + NoGyro) { p.Mute = text[2] - '0'; return; }
            if (text.StartsWith("d,")) { int late; if (int.TryParse(text.Substring(2), NumberStyles.None, CultureInfo.InvariantCulture, out late)) p.Late = Math.Min(late, 99999); return; }
            if (text.StartsWith("u,"))
            {
                p.About = new string(text.Substring(2).Where(c => c < 128 && (char.IsLetterOrDigit(c) || " ,|.".IndexOf(c) >= 0)).Take(60).ToArray());
                p.Look = LookOf(p.Id, p.About);
                p.Wake.Set();
                return;
            }
            if (text.StartsWith("l,") && Arranged != null) { var look = PhoneLook.Clean(text.Substring(2)); if (look != null) Arranged(p.Id, p.About, look); }
        }

        void Press(Phone p, string text)
        {
            var before = p.Now;
            var now = Read(text);
            if (now == null) return;
            long was = before.Bits, next = now.Bits;
            // A press and its release that the Wi-Fi delivers together: the game would never see them.
            int held = (int)p.Since.ElapsedMilliseconds;
            if ((p.Pressed & ~next) != 0 && held < TapMs) Thread.Sleep(TapMs - held);
            now.At = Environment.TickCount;
            if ((next & ~was) != 0) { p.Pressed = next & ~was; p.Since.Restart(); } else p.Pressed &= next;
            p.Now = now;
            p.Beat.Note();
            if (!now.Extra.SequenceEqual(before.Extra) && Touched != null) Touched(p.Slot, now.Extra);
        }

        // "g," then three turning speeds and gravity, along the axes and in the units of a PS4 controller.
        static void Move(Phone p, string text)
        {
            var parts = text.Split(',');
            var v = new double[6];
            if (parts.Length != 7) return;
            for (int i = 0; i < 6; i++) { int n; if (!int.TryParse(parts[i + 1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out n)) return; v[i] = n; }
            p.MovedAt = Environment.TickCount;
            p.Moves = MotionBlock.Make(++p.Turns, Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency, v);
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
            string said = null, placed = null;
            int shaken = 0, shakenAt = Environment.TickCount - BetweenMs, wait = 1000;
            try
            {
                while (!p.Closed)
                {
                    p.Wake.WaitOne(wait);
                    wait = 1000;
                    if (p.Closed) return;
                    var echo = p.Echo;
                    if (echo != null) { p.Echo = null; p.Say(echo); }
                    var words = p.Words;
                    if (words != null && words != said) { said = words; p.Say(words); }
                    var look = p.Look;
                    if (look != null && look != placed) { placed = look; p.Say("l," + look); }
                    int shake = p.Shake;
                    if (shake < 0 || shake == shaken) continue;
                    // Not too many of them, and without making the rest wait.
                    int since = unchecked(Environment.TickCount - shakenAt);
                    if (since >= 0 && since < BetweenMs) { wait = BetweenMs - since; continue; }
                    shaken = shake;
                    shakenAt = Environment.TickCount;
                    p.Say("v," + (shake >> 8) + "," + (shake & 255));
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
