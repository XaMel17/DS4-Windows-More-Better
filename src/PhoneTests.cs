using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace MoreBetter
{
    // Phones that play. Everything stays inside this PC: nothing listens to the network, and the firewall is not touched.
    static partial class Tests
    {
        // A browser that opens the page and plays.
        sealed class FakePhone : IDisposable
        {
            readonly TcpClient line = new TcpClient();
            readonly Stream stream;
            readonly object gate = new object();
            readonly List<string> said = new List<string>();
            public volatile int Closed; // the code of the server, -1 when the line was cut
            public string Head = "";

            public FakePhone(int port, string key, string id, string origin = null, bool hello = true, bool safe = false)
            {
                line.Connect(IPAddress.Loopback, port);
                stream = safe ? Trusting(line.GetStream()) : line.GetStream();
                var host = "127.0.0.1:" + port;
                Write(Encoding.ASCII.GetBytes("GET /play HTTP/1.1\r\nHost: " + host + "\r\nOrigin: " + (origin ?? (safe ? "https://" : "http://") + host) + "\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Version: 13\r\nSec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\n\r\n"));
                var head = new List<byte>();
                for (int b; !Encoding.ASCII.GetString(head.ToArray()).EndsWith("\r\n\r\n") && (b = stream.ReadByte()) >= 0; ) head.Add((byte)b);
                Head = Encoding.ASCII.GetString(head.ToArray());
                if (!Head.StartsWith("HTTP/1.1 101")) return;
                new Thread(Listen) { IsBackground = true }.Start();
                if (hello) Say("hello " + key + " " + id);
            }

            void Write(byte[] data) { stream.Write(data, 0, data.Length); }

            void Listen()
            {
                try
                {
                    while (true)
                    {
                        int kind = stream.ReadByte(), length = stream.ReadByte();
                        if (kind < 0 || length < 0) break;
                        if (length == 126) length = stream.ReadByte() << 8 | stream.ReadByte();
                        var data = new byte[length];
                        for (int n = 0; n < length; ) n += stream.Read(data, n, length - n);
                        if ((kind & 15) == 8) { Closed = data[0] << 8 | data[1]; return; }
                        lock (gate) said.Add(Encoding.UTF8.GetString(data));
                    }
                }
                catch (IOException) { }
                catch (ObjectDisposedException) { }
                if (Closed == 0) Closed = -1;
            }

            public void Say(string text)
            {
                var data = Encoding.UTF8.GetBytes(text);
                var mask = new byte[] { 7, 99, 200, 31 };
                Write((data.Length < 126 ? new byte[] { 0x81, (byte)(0x80 | data.Length) } : new byte[] { 0x81, 0xFE, (byte)(data.Length >> 8), (byte)data.Length }).Concat(mask).Concat(data.Select((b, i) => (byte)(b ^ mask[i & 3]))).ToArray());
            }
            public void Raw(params byte[] data) { Write(data); }
            public void Hold(int buttons, int lt = 0, int rt = 0, int lx = 0, int ly = 0, int rx = 0, int ry = 0, int extra = 0) { Say(string.Join(",", "s", buttons, lt, rt, lx, ly, rx, ry, extra)); }
            public void Hold(Btn b) { Hold(1 << (int)b); }
            public bool Heard(Func<string, bool> what) { lock (gate) return said.Any(what); }
            public string Last(string start) { lock (gate) return said.LastOrDefault(s => s.StartsWith(start)) ?? ""; }
            public void Dispose() { line.Close(); }
        }

        // As a browser does once its owner accepted the certificate.
        static Stream Trusting(Stream plain)
        {
            var s = new System.Net.Security.SslStream(plain, false, (who, papers, chain, wrong) => true);
            s.AuthenticateAsClient("127.0.0.1", null, System.Security.Authentication.SslProtocols.Tls12, false);
            return s;
        }

        static string Fetch(int port, string request, bool safe = false)
        {
            using (var c = new TcpClient())
            {
                c.Connect(IPAddress.Loopback, port);
                c.ReceiveTimeout = 8000;
                var s = safe ? Trusting(c.GetStream()) : c.GetStream();
                var data = Encoding.ASCII.GetBytes(request);
                s.Write(data, 0, data.Length);
                try { return new StreamReader(s, Encoding.UTF8).ReadToEnd(); }
                catch (IOException) { return "cut"; }
            }
        }

        static bool Await(Func<bool> done, int ms = 3000) { var c = Stopwatch.StartNew(); while (!done()) { if (c.ElapsedMilliseconds > ms) return false; Thread.Sleep(5); } return true; }

        static void PhoneServer(string folder)
        {
            foreach (var text in new[] { "HTTP", "http://192.168.1.24:41717/#ABCDEFGH23", "http://192.168.100.224:41726/#ZZZZZZZZZZ", new string('x', 60), new string('y', 80), new string('z', 106) })
            {
                var code = Qr.Make(text);
                int n = code.GetLength(0);
                var lines = Enumerable.Range(0, n).Select(y => new string(Enumerable.Range(0, n).Select(x => code[x, y] ? '1' : '0').ToArray()));
                File.WriteAllText(Path.Combine(folder, "qr" + text.Length + ".txt"), text + "\n" + string.Join("\n", lines));
            }
            bool refused = false;
            try { Qr.Make(new string('a', 107)); } catch (ArgumentException) { refused = true; }
            Check(refused && Qr.Make("HTTP").GetLength(0) == 21 && Qr.Make(new string('z', 106)).GetLength(0) == 41, "codes from 21 to 41 squares, and no longer than what they hold");

            Func<string, bool> near = a => Phones.IsNear(IPAddress.Parse(a));
            Check(near("192.168.1.4") && near("10.1.2.3") && near("172.16.0.1") && near("172.31.9.9") && near("127.0.0.1") && !near("172.32.0.1") && !near("8.8.8.8") && !near("192.169.0.1") && !near("2001:db8::1"), "only the network of the house");
            string exe = @"C:\Tools\more.exe", mine = @"v2.33|Action=Allow|Active=TRUE|Dir=In|Protocol=6|LPort2_10=41717-41726|App=" + exe + "|Name=x|RA4=LocalSubnet|";
            Func<string[], bool> open = rules => Door.IsOpen(rules, exe);
            Check(open(new[] { null, "junk", mine }) && open(new[] { mine.Replace("more", "MORE") }) && !open(new string[0]) && !open(new[] { mine.Replace("more.exe", "other.exe") }) && !open(new[] { mine.Replace("TRUE", "FALSE") }) && !open(new[] { mine.Replace("Dir=In", "Dir=Out") })
                && !open(new[] { mine.Replace("Protocol=6", "Protocol=17") }) && !open(new[] { mine, mine.Replace("Allow", "Block") }) && !open(new[] { mine + "Profile=Private|" }), "what Windows says about the firewall");
            Check(PhoneSetup.NewKey() != PhoneSetup.NewKey() && PhoneSetup.NewKey().Length == 10, "a new code each time");

            using (var phones = new Phones { Page = "<p>page</p>", Icon = new byte[] { 1, 2, 3 } })
            {
                var held = new Dictionary<int, string>();
                phones.Touched += (slot, b) => { lock (held) held[slot] = string.Join(" ", b); };
                const string key = "HGFEDCBA23";
                Check(phones.Start(IPAddress.Loopback, key) && phones.Port >= Phones.FirstPort && phones.Port <= Phones.LastPort, "waits on port " + phones.Port);
                using (var second = new Phones()) Check(second.Start(IPAddress.Loopback, key) && second.Port == phones.Port + 1, "a port already used: the next one");
                string host = "127.0.0.1:" + phones.Port;
                Func<string, string, string> get = (path, from) => Fetch(phones.Port, "GET " + path + " HTTP/1.1\r\nHost: " + from + "\r\n\r\n");
                var page = get("/", host);
                Check(page.StartsWith("HTTP/1.1 200") && page.EndsWith("<p>page</p>") && page.Contains("Content-Security-Policy: default-src 'none'") && page.Contains("no-store") && !page.Contains(key), "gives the page, without the code in it");
                Check(get("/icon.png", host).StartsWith("HTTP/1.1 200") && get("/config.json", host).StartsWith("HTTP/1.1 404") && get("/../config.json", host).StartsWith("HTTP/1.1 404") && get("/play", host).StartsWith("HTTP/1.1 404"), "and nothing else");
                Check(get("/", "evil.example:" + phones.Port).StartsWith("HTTP/1.1 400") && get("/", "").StartsWith("HTTP/1.1 400") && Fetch(phones.Port, "POST / HTTP/1.1\r\nHost: " + host + "\r\n\r\n").StartsWith("HTTP/1.1 400"), "not under a borrowed name");
                var endless = Fetch(phones.Port, "GET / HTTP/1.1\r\nX: " + new string('a', 9000));
                Check(endless == "" || endless == "cut", "a request without an end is dropped");
                using (var p = new FakePhone(phones.Port, key, "a", "http://evil.example")) Check(p.Head.StartsWith("HTTP/1.1 404"), "another page can't play");
                using (var p = new FakePhone(phones.Port, "HGFEDCBA24", "a")) Check(Await(() => p.Closed == 4001) && phones.List().Count == 0, "a wrong code is refused");
                using (var p = new FakePhone(phones.Port, "", "a")) Check(Await(() => p.Closed == 4001) && phones.List().Count == 0, "no code neither");
                using (var p = new FakePhone(phones.Port, key, "a", null, false)) { p.Hold(Btn.A); Check(Await(() => p.Closed == 4001) && phones.List().Count == 0, "nor buttons before the code"); }

                var one = new FakePhone(phones.Port, key, "one");
                Check(one.Head.Contains("s3pPLMBiTxaQ9kYGzzhZRbK+xOo="), "answers as browsers want it");
                Check(Await(() => phones.List().Count == 1) && phones.List()[0].Slot == Phones.FirstSlot && phones.List()[0].IsPhone && phones.List()[0].CanLeave && !phones.List()[0].UsesSlot, "the right one plays");
                Pad pad;
                one.Hold(1 << (int)Btn.A | 1 << (int)Btn.Left | 1 << (int)Btn.LT, 255, 40, 32767, -32767, -99999, 5, 5);
                Check(Await(() => phones.TryRead(101, out pad) && pad.IsDown(Btn.A)) && phones.TryRead(101, out pad) && pad.IsDown(Btn.Left) && !pad.IsDown(Btn.B) && pad.LT == 255 && pad.RT == 40 && pad.LX == 32767 && pad.LY == -32767 && pad.RX == -32767 && pad.RY == 5, "buttons, triggers and sticks");
                Check(Await(() => { lock (held) return held.ContainsKey(101) && held[101] == "PHONE:1 PHONE:3"; }), "extra buttons");
                foreach (var bad in new[] { "s,1,2", "s,a,0,0,0,0,0,0,0", "", "x", "s,1,2,3,4,5,6,7,8,9", "{\"Rules\":[]}" }) one.Say(bad);
                Check(phones.TryRead(101, out pad) && pad.IsDown(Btn.A), "what it doesn't understand changes nothing");
                Thread.Sleep(1150);
                Check(phones.TryRead(101, out pad) && !pad.IsDown(Btn.A) && pad.LX == 0, "silent for a second: nothing stays held");
                Check(phones.Shakes(101) == null && phones.Shakes(102) == null, "nobody knows yet whether it vibrates");
                one.Say("c,2"); one.Say("c,1");
                Check(Await(() => phones.Shakes(101) == true), "its page says so");
                one.Say("c,0");
                Check(Await(() => phones.Shakes(101) == false), "or that it can't");
                phones.Rumble(101, 200, 30);
                Check(Await(() => one.Last("v") == "v,200,30"), "vibration sent");
                for (int i = 0; i < 200; i++) phones.Rumble(101, (byte)i, 0);
                phones.Rumble(101, 0, 0);
                Check(Await(() => one.Last("v") == "v,0,0"), "many in a row: the last one always arrives");
                phones.Tell(101, "{\"a\":1}"); phones.Tell(101, "{\"a\":1}");
                Check(Await(() => one.Heard(s => s == "{\"a\":1}")), "words sent");
                one.Say("t123.4");
                Check(Await(() => one.Last("t") == "t123.4"), "its clock comes back, to measure the delay");

                var others = Enumerable.Range(2, 3).Select(i => new FakePhone(phones.Port, key, "p" + i)).ToList();
                Check(Await(() => phones.List().Count == 4) && phones.List().Select(p => p.Slot).SequenceEqual(new[] { 101, 102, 103, 104 }), "four at once");
                using (var fifth = new FakePhone(phones.Port, key, "p5")) Check(Await(() => fifth.Closed == 4002) && phones.List().Count == 4, "a fifth one is told that there is no room");
                var again = new FakePhone(phones.Port, key, "one");
                Check(Await(() => one.Closed == 4003) && Await(() => phones.List().Count == 4) && phones.List().Any(p => p.Slot == 101 && p.Unit == "PHONE:one"), "the same phone twice: the new line counts, at the same place");
                int gone = phones.List().First(p => p.Unit == "PHONE:p3").Slot;
                others[1].Dispose();
                Check(Await(() => phones.List().Count == 3), "gone at once when the page is closed");
                others[1] = new FakePhone(phones.Port, key, "p3");
                Check(Await(() => phones.List().Count == 4) && phones.List().First(p => p.Unit == "PHONE:p3").Slot == gone, "and back at its place");
                Check(phones.TurnOff(101) && phones.List().Count == 3 && Await(() => again.Closed == 4003) && !phones.TurnOff(101), "sent away: " + again.Closed);
                int told = 0;
                for (int i = 0; i < 60; i++) using (var p = new FakePhone(phones.Port, key, "one")) { p.Hold(Btn.A); if (Await(() => phones.TurnOff(101)) && Await(() => p.Closed != 0) && p.Closed == 4003) told++; foreach (var o in others) o.Hold(0); }
                Check(told == 60, "each time, the page learns why: " + told + " of 60");
                var quiet = Stopwatch.StartNew();
                bool cut = Await(() => others.All(o => o.Closed != 0), 6000);
                Check(cut && phones.List().Count == 0, "silent for four seconds: gone, " + quiet.ElapsedMilliseconds + " ms, " + string.Join(" ", others.Select(o => o.Closed)) + ", left " + string.Join(" ", phones.List().Select(p => p.Unit)));
                var last = new FakePhone(phones.Port, key, "one");
                Await(() => phones.List().Count == 1);
                last.Raw(0x81, 0xFF, 0, 0, 0, 0, 1, 0, 0, 0);
                Check(Await(() => last.Closed != 0) && phones.List().Count == 0, "a message far too long: cut");
                last = new FakePhone(phones.Port, key, "one");
                Await(() => phones.List().Count == 1);
                phones.Change("ZZZZZZZZZZ");
                Check(Await(() => last.Closed == 4001), "code changed: those who had the old one leave");
                using (var p = new FakePhone(phones.Port, key, "one")) Check(Await(() => p.Closed == 4001), "and can't come back");
                last = new FakePhone(phones.Port, "ZZZZZZZZZZ", "one");
                Check(Await(() => phones.List().Count == 1), "the new code works");
                int port = phones.Port;
                phones.Stop();
                bool shut = false;
                try { Fetch(port, "GET / HTTP/1.1\r\n\r\n"); } catch (SocketException) { shut = true; }
                Check(Await(() => last.Closed != 0) && shut && phones.List().Count == 0, "stopped: nothing answers any more");
                Check(phones.Start(IPAddress.Loopback, key), "and starts again");

                PhoneExtras(phones, key, host = "127.0.0.1:" + phones.Port);

                // How long a press takes to arrive.
                using (var p = new FakePhone(phones.Port, key, "one"))
                {
                    Await(() => phones.List().Count == 1);
                    var clock = new Stopwatch();
                    double worst = 0;
                    for (int i = 0; i < 200; i++)
                    {
                        bool down = i % 2 == 0;
                        clock.Restart();
                        p.Hold(down ? 1 : 0);
                        while (phones.TryRead(101, out pad) && pad.IsDown(Btn.A) != down && clock.ElapsedMilliseconds < 500) Thread.SpinWait(50);
                        worst = Math.Max(worst, clock.Elapsed.TotalMilliseconds);
                    }
                    Check(worst < 60, "200 presses read, the slowest in " + worst.ToString("0.0") + " ms");
                }
            }
        }

        static void PhoneExtras(Phones phones, string key, string host)
        {
            int port = phones.Port;
            Pad pad;
            using (var p = new FakePhone(port, key, "one"))
            {
                Check(Await(() => phones.List().Count == 1) && phones.Motion(101) == null, "its gyroscope is off");
                p.Say("g,100,-200,300,0,8192,-5");
                Check(Await(() => phones.Motion(101) != null), "its movements arrive");
                var s = new Senses();
                pad = new Pad();
                s.Read(0, ref pad, phones.Motion(101), true);
                Check(s.HasMotion && Math.Abs(s.Pitch - 6.1) < .1 && Math.Abs(s.Yaw + 12.2) < .1 && Math.Abs(s.Roll - 18.3) < .1 && s.G[1] == 1 && s.Count == 0, "in the right units, and without any finger on a touchpad");
                var same = phones.Motion(101);
                Check(same == phones.Motion(101), "nothing new: the same ones");
                foreach (var bad in new[] { "g,1", "g,a,0,0,0,0,0", "g,1,2,3,4,5,6,7" }) p.Say(bad);
                p.Say("g,99999,0,0,0,8192,0");
                Check(Await(() => phones.Motion(101) != same) && BitConverter.ToInt16(phones.Motion(101), 12) == 32767, "nonsense is left out, too fast is held back");
                p.Say("g");
                Check(Await(() => phones.Motion(101) == null), "turned off on the phone");
                p.Say("g,1,2,3,0,8192,0");
                Await(() => phones.Motion(101) != null);
                Thread.Sleep(1100);
                Check(phones.Motion(101) == null, "silent for a second: no movement stays");

                Check(phones.DelayOf(101) < 0 && phones.BrowserOf(101) == "", "nothing known yet about its delay and its browser");
                p.Say("d,123"); p.Say("u,Chrome <b>Android|412x915");
                Check(Await(() => phones.DelayOf(101) == 12.3 && phones.BrowserOf(101) == "Chrome bAndroid"), "then told by its page");

                long at = phones.BeatOf(101).At;
                p.Say("s,1,0,0,0,0,0,0,0\ns,0,0,0,0,0,0,0,0");
                Check(Await(() => phones.TryRead(101, out pad) && pad.IsDown(Btn.A), 200), "a press and its release that arrive together: seen all the same");
                Check(Await(() => phones.TryRead(101, out pad) && !pad.IsDown(Btn.A), 200) && phones.BeatOf(101).At != at, "and let go at once after that");

                // Where its buttons are.
                string kept = null;
                phones.Arranged += (id, about, places) => kept = id + " " + places;
                p.Say("l,{\"pad\":{\"LT\":[0.25,1.5,9],\"<b>\":[0,0,1],\"A\":[1,2],\"B\":\"x\",\"face\":[0.123456,0,1]},\"other\":{\"A\":[0,0,1]}}");
                Check(Await(() => kept != null) && kept == "one {\"pad\":{\"LT\":[0.25,1,3],\"face\":[0.1235,0,1]}}", "the places of its buttons, cleaned: " + kept);
                kept = null;
                p.Say("l,nonsense"); p.Say("l,[1]"); p.Say("l,");
                p.Say("t1");
                Check(Await(() => p.Last("t") == "t1") && kept == null, "nonsense is not kept");
                phones.LookOf = (id, about) => id == "one" ? "{\"pad\":{}}" : null;
                p.Say("u,Edge");
                Check(Await(() => p.Last("l") == "l,{\"pad\":{}}"), "given back to a phone that says who it is");
            }
            var setup = new PhoneSetup();
            setup.Keep("a", "Chrome", "1"); setup.Keep("b", "Safari", "2"); setup.Keep("a", "Chrome", "3");
            Check(setup.Looks.Count == 2 && setup.LookOf("a", "") == "3" && setup.LookOf("new", "Safari") == "2" && setup.LookOf("new", "Edge") == null && setup.LookOf("new", "") == null, "kept for each phone, and lent to one of the same make");
            for (int i = 0; i < 40; i++) setup.Keep("n" + i, "", "{}");
            Check(setup.Looks.Count == 16, "not for ever");
            setup.Looks[3].Places = "junk"; setup.Looks[4] = null;
            setup.Repair();
            Check(setup.Looks.Count == 14, "a damaged file is repaired");
            Await(() => phones.List().Count == 0);

            // The protected page, at the same address.
            var page = Fetch(port, "GET / HTTP/1.1\r\nHost: " + host + "\r\n\r\n", true);
            Check(page.StartsWith("HTTP/1.1 200") && page.EndsWith("<p>page</p>"), "the protected page, on the same port");
            Check(Fetch(port, "GET /ok HTTP/1.1\r\nHost: " + host + "\r\n\r\n", true).StartsWith("HTTP/1.1 200"), "the plain one can check that it opens");
            using (var p = new FakePhone(port, key, "two", null, true, true))
            {
                Check(Await(() => phones.List().Count == 1), "a phone plays through it");
                p.Hold(Btn.B);
                int slot = phones.List()[0].Slot;
                Check(Await(() => phones.TryRead(slot, out pad) && pad.IsDown(Btn.B)), "its buttons too");
                phones.Rumble(slot, 9, 8);
                Check(Await(() => p.Last("v") == "v,9,8"), "and it vibrates");
            }
            Await(() => phones.List().Count == 0);
            using (var p = new FakePhone(port, key, "two", "http://" + host, true, true)) Check(p.Head.StartsWith("HTTP/1.1 404"), "not from the plain page");
            // The site of the tool finds the PC, checks that it knows the code, then plays without another certificate.
            Func<string, string> asked = from => Fetch(port, "GET / HTTP/1.1\r\nHost: " + host + "\r\n" + (from.Length > 0 ? "Origin: " + from + "\r\n" : "") + "\r\n");
            var shown = asked(Phones.Site);
            var body0 = shown.Substring(shown.IndexOf("\r\n\r\n") + 4);
            string proof;
            using (var mac = new System.Security.Cryptography.HMACSHA256(Encoding.ASCII.GetBytes(key))) proof = string.Concat(mac.ComputeHash(Encoding.UTF8.GetBytes(body0)).Select(b => b.ToString("x2")));
            Check(shown.Contains("Access-Control-Allow-Origin: " + Phones.Site + "\r\n") && shown.Contains("\r\nProof: " + proof + "\r\n"), "the site of the tool may read the page, which proves that this PC knows the code");
            Check(!asked("https://evil.example").Contains("Access-Control") && !asked("").Contains("Proof"), "no other site may");
            using (var p = new FakePhone(port, key, "seven", Phones.Site))
            {
                Check(Await(() => phones.List().Count == 1), "a phone comes through the site, on the plain line");
                int slot = phones.List()[0].Slot;
                foreach (var word in new[] { "m,9", "m,", "m,1x" }) p.Say(word);
                p.Say("m,1");
                Check(Await(() => phones.MuteOf(slot) == Phones.Blocked), "it says that its browser blocks the gyroscope");
                p.Say("m,0");
                Check(Await(() => phones.MuteOf(slot) == 0), "then that all is well");
            }
            Await(() => phones.List().Count == 0);
            using (var broken = new TcpClient()) { broken.Connect(IPAddress.Loopback, port); broken.GetStream().Write(new byte[] { 0x16, 3, 1, 0, 2, 9, 9 }, 0, 7); }
            var papers = Path.Combine(Path.GetTempPath(), "more-better-papers-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(papers);
            var first = PhonePapers.Of(papers, () => new List<string> { "192.168.1.24" });
            var again = PhonePapers.Of(papers, () => { throw new InvalidOperationException(); });
            Check(first.Thumbprint == again.Thumbprint && again.HasPrivateKey && (first.NotAfter - first.NotBefore).TotalDays < 825, "the same certificate the next time");
            File.WriteAllBytes(Path.Combine(papers, "phone.pfx"), new byte[50]);
            Check(PhonePapers.Of(papers, () => new List<string>()).Thumbprint != first.Thumbprint, "another one when its file is damaged");
            Directory.Delete(papers, true);

            // Without a WebSocket: an endless answer, and requests.
            Func<string, string, string, string> post = (path, body, from) => Fetch(port, "POST " + path + " HTTP/1.1\r\nHost: " + host + "\r\nOrigin: " + from + "\r\nContent-Length: " + body.Length + "\r\nConnection: close\r\n\r\n" + body, true);
            Check(post("/listen", "hello " + key + " x", "https://evil.example").StartsWith("HTTP/1.1 400"), "requests of another page are refused");
            Check(post("/listen", "hello WRONG x", "https://" + host).Contains("x,4001"), "and those without the right code");
            using (var c = new TcpClient())
            {
                c.Connect(IPAddress.Loopback, port);
                var s = Trusting(c.GetStream());
                var ask = Encoding.ASCII.GetBytes("POST /listen HTTP/1.1\r\nHost: " + host + "\r\nOrigin: https://" + host + "\r\nContent-Length: 18\r\n\r\nhello " + key + " ");
                s.Write(ask.Concat(new[] { (byte)'z' }).ToArray(), 0, ask.Length + 1);
                var heard = new StringBuilder();
                new Thread(() => { try { for (int b; (b = s.ReadByte()) >= 0; ) lock (heard) heard.Append((char)b); } catch (IOException) { } catch (ObjectDisposedException) { } }) { IsBackground = true }.Start();
                Func<string> all = () => { lock (heard) return heard.ToString(); };
                Check(Await(() => all().Contains("k,")) && Await(() => phones.List().Count == 1), "a phone that only asks and answers");
                var pass = System.Text.RegularExpressions.Regex.Match(all(), "k,([0-9a-f]{32})").Groups[1].Value;
                int slot = phones.List()[0].Slot;
                using (var line = new TcpClient())
                {
                    line.Connect(IPAddress.Loopback, port);
                    var t = Trusting(line.GetStream());
                    var reader = new StreamReader(t, Encoding.ASCII);
                    Func<string, string> say = body =>
                    {
                        var data = Encoding.ASCII.GetBytes("POST /say/" + pass + " HTTP/1.1\r\nHost: " + host + "\r\nOrigin: https://" + host + "\r\nContent-Length: " + body.Length + "\r\n\r\n" + body);
                        t.Write(data, 0, data.Length);
                        var answer = reader.ReadLine();
                        while (reader.ReadLine() != "") { }
                        return answer;
                    };
                    Check(say("s,1,0,0,0,0,0,0,0\ng,5,0,0,0,8192,0") == "HTTP/1.1 204 No Content" && phones.TryRead(slot, out pad) && pad.IsDown(Btn.A) && phones.Motion(slot) != null, "presses and movements in one request");
                    var clock = Stopwatch.StartNew();
                    for (int i = 0; i < 50; i++) say("s,0,0,0," + i + ",0,0,0,0");
                    Check(phones.TryRead(slot, out pad) && pad.LX == 49 && clock.ElapsedMilliseconds < 1500, "50 more on the same line in " + clock.ElapsedMilliseconds + " ms");
                    phones.Rumble(slot, 7, 6);
                    phones.Tell(slot, "{\"b\":2}");
                    Check(Await(() => all().Contains("v,7,6") && all().Contains("{\"b\":2}")), "vibration and words come back");
                    phones.TurnOff(slot);
                    Check(Await(() => all().Contains("x,4003")) && phones.List().Count == 0, "sent away: told too");
                    Check(say("s,1,0,0,0,0,0,0,0") == "HTTP/1.1 410 Gone", "and its pass is worth nothing any more");
                }
            }
            Check(phones.List().Count == 0, "nobody left");
        }

        static void PhoneWindow(string folder)
        {
            var work = Path.Combine(folder, "phone");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Directory.CreateDirectory(work);
            var path = Path.Combine(work, "config.json");
            var first = new Config { HideRealController = true };
            first.Profile.Rules.Add(new Rule { Source = "PAD:B", Target = "Y", Mode = RuleMode.Turbo, RateHz = 10 });
            first.Profile.Rules.Add(new Rule { Source = "PHONE:2", Target = "X", Mode = RuleMode.Remap });
            first.Profile.Rules.Add(new Rule { Source = "PHONE:3", Target = "LB", Mode = RuleMode.Remap });
            first.Profile.Names["PHONE:3"] = "Reload";
            first.Save(path);
            Motion.Force = false;
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var pads = new FakePads { Present = false };
            var hid = new FakeHidHide();
            var outs = new List<FakeOut>();
            bool open = false;
            int asked = 0, answer = MouseSide.Cancelled;
            string home = "127.0.0.1";
            Func<Services> services = () => new SafeServices(work)
            {
                Pads = pads, HidHide = hid, CanHide = () => true, HasBus = () => true, NewPad = kind => { var o = new FakeOut { Kind = kind }; lock (outs) outs.Add(o); return o; },
                PhonesMayEnter = () => open, LetPhonesIn = () => { asked++; if (answer == 0) open = true; return answer; }, PhoneAddresses = () => new List<string> { home, "10.0.0.7" }
            };
            var w = OpenWindow(services());
            var root = (FrameworkElement)w.Content;
            Func<string, string> text = name => Find<TextBlock>(root, name).Text;
            Func<string, bool> seen = name => Find<FrameworkElement>(root, name).IsVisible;
            Func<string> toast = () => w.ToastMessage;
            Click(Find<RadioButton>(root, "TabControllers"));
            Pump(300);
            Check(seen("UsePhone") && !seen("PhoneBox") && !pads.Phones.Runs, "off: nothing listens");
            Click(Find<CheckBox>(root, "UsePhone"));
            Pump(300);
            Check(seen("PhoneBox") && seen("AllowPhone") && !seen("PhoneCode") && text("PhoneTold").StartsWith("Windows keeps phones out") && !pads.Phones.Runs && asked == 0, "on: Windows is asked first, and only by a click");
            Shoot(w, Path.Combine(folder, "1-allow.png"));
            Click(Find<Button>(root, "AllowPhone"));
            Check(WaitFor(() => asked == 1 && Find<Button>(root, "AllowPhone").IsEnabled) && toast() == "" && !pads.Phones.Runs, "refused: stays as it was");
            answer = 5;
            Click(Find<Button>(root, "AllowPhone"));
            Check(WaitFor(() => toast().StartsWith("Windows still keeps phones out")), "not possible: said");
            answer = 0;
            Click(Find<Button>(root, "AllowPhone"));
            Check(WaitFor(() => pads.Phones.Runs && seen("PhoneCode"), 8000) && !seen("AllowPhone") && !seen("PhoneTold"), "allowed: the code is there");
            var key = w.Config.Phone.Key;
            Check(text("PhoneAddress") == "http://127.0.0.1:" + pads.Phones.Port + "/#" + key && key.Length == 10 && Find<QrView>(root, "PhoneQr").Text == text("PhoneAddress"), "with the address and its key: " + text("PhoneAddress"));
            Check(File.ReadAllText(path).Contains(key), "kept for the next time");
            Click(Find<Button>(root, "OtherAddress"));
            Check(text("PhoneAddress").StartsWith("http://10.0.0.7:"), "another network");
            Click(Find<Button>(root, "OtherAddress"));
            Pump(300);
            Shoot(w, Path.Combine(folder, "2-code.png"));

            int port = pads.Phones.Port;
            var one = new FakePhone(port, key, "one");
            var rows = Find<StackPanel>(root, "PadRows");
            Func<string> row = () => rows.Children.Count == 0 ? "" : string.Join(" / ", All<TextBlock>((CheckBox)((DockPanel)rows.Children[0]).Children[1]).Select(t => t.Text));
            Check(WaitFor(() => row().StartsWith("Phone")) && row().Contains("Wi-Fi") && text("PhoneHere") == "1 phone connected", "one line like any controller: " + row());
            Check(WaitFor(() => one.Heard(s => s.Contains("\"playing\":false"))) && Find<Button>(root, "StartButton").IsEnabled, "the phone is told to wait for Start");
            var ignored = w.StartAsync();
            Check(WaitFor(() => !w.Busy && w.StatusSummary.StartsWith("Active"), 8000) && hid.Hides == 0, "started without anything to hide: " + w.StatusSummary);
            Check(WaitFor(() => one.Last("{").Contains("\"playing\":true")), "and told that it plays");
            var words = one.Last("{");
            Check(words.Contains("\"sony\":false") && words.Contains("\"B\":\"Turbo Y\"") && words.Contains("\"B2\":\"Sends X\"") && words.Contains("\"B3\":\"Reload\"") && !words.Contains("PHONE"), "with what its buttons do: " + words);
            FakeOut game;
            lock (outs) game = outs.Last();
            one.Hold(1 << (int)Btn.A, 255, 0, 20000, 0, 0, -20000);
            Check(WaitFor(() => game.Last.IsDown(Btn.A)) && game.Last.LT == 255 && game.Last.LX > 15000 && game.Last.RY < -15000, "the game gets its buttons and sticks");
            game.Clear();
            var until = Stopwatch.StartNew();
            while (until.ElapsedMilliseconds < 1200) { one.Hold(Btn.B); Pump(100); }
            Check(game.Presses(Btn.Y) >= 8 && game.Presses(Btn.B) == 0, "its rules are those of the profile: turbo, " + game.Presses(Btn.Y) + " presses");
            one.Hold(0, extra: 2);
            Check(WaitFor(() => game.Last.IsDown(Btn.X)), "an extra button plays its rule");
            one.Hold(0);
            Check(WaitFor(() => !game.Last.IsDown(Btn.X)), "and lets it go");
            game.Shake(255);
            Check(WaitFor(() => one.Last("v") == "v,255,255"), "the vibration of the game reaches the phone");
            game.Shake(0);
            Check(WaitFor(() => one.Last("v") == "v,0,0"), "and stops");

            // A phone takes the shape of the controller that games see.
            Check(Labels.HeldShape == PadShape.Xbox && Labels.Short(Btn.A) == "A", "games see an Xbox controller: so do you");
            Check(!Find<ButtonMap>(root, "Map").Has("R4") && Find<FrameworkElement>(root, "PhoneTitle").IsVisible && !Find<FrameworkElement>(root, "RearTitle").IsVisible, "without the paddles that a phone doesn't have");
            foreach (var kind in new[] { PadKind.PlayStation, PadKind.Xbox, PadKind.PlayStation })
            {
                ignored = w.SetKind(kind);
                bool sony = kind == PadKind.PlayStation;
                Check(Labels.HeldShape == (sony ? PadShape.PlayStation : PadShape.Xbox) && Labels.Short(Btn.A) == (sony ? "✕" : "A") && !Labels.HeldPlayStation, "drawn at once as " + Labels.NameOf(kind) + ": " + Labels.Short(Btn.A));
                Check(WaitFor(() => { one.Hold(0); return !w.Busy; }, 8000) && WaitFor(() => one.Last("{").Contains("\"sony\":" + (sony ? "true" : "false"))), "the page of the phone too");
            }
            lock (outs) game = outs.Last();
            one.Hold(1 << (int)Btn.Touchpad);
            Check(game.Kind == PadKind.PlayStation && WaitFor(() => game.Last.IsDown(Btn.Touchpad)), "with a touchpad to press");
            one.Hold(0);
            Pump(500);
            Shoot(w, Path.Combine(folder, "3-sony.png"));
            Click(Find<RadioButton>(root, "TabRules"));
            Click(Find<RadioButton>(root, "ViewMap"));
            for (int i = 0; i < 6; i++) { one.Hold(1 << (int)Btn.A | 1 << (int)Btn.Touchpad); Pump(100); }
            Shoot(w, Path.Combine(folder, "3-sonymap.png"));
            one.Hold(0);

            Click(Find<RadioButton>(root, "TabTriggers"));
            Pump(300);
            Check(!seen("PhoneShake"), "nothing said about its vibration before its page has");
            one.Say("c,1");
            Check(WaitFor(() => { one.Hold(0); return seen("PhoneShake") && text("PhoneShake").StartsWith("This phone vibrates"); }), "a phone that vibrates");
            one.Say("c,0");
            Check(WaitFor(() => { one.Hold(0); return text("PhoneShake").StartsWith("The browser of this phone can't"); }), "one that can't: said, with what happens instead");
            Find<TextBlock>(root, "PhoneShake").BringIntoView();
            Click(Find<Button>(root, "TestVibration"));
            Check(WaitFor(() => { one.Hold(0); return one.Last("v") == "v,255,255" && toast().StartsWith("This phone can't vibrate"); }), "Test: sent all the same, for its light");
            Shoot(w, Path.Combine(folder, "3-shake.png"));
            Check(WaitFor(() => { one.Hold(0); return one.Last("v") == "v,0,0"; }), "and it stops");
            one.Say("c,1");
            ignored = w.SetKind(PadKind.Xbox);
            Check(WaitFor(() => { one.Hold(0); return !w.Busy; }, 8000), "back to Xbox");
            lock (outs) game = outs.Last();
            Click(Find<RadioButton>(root, "TabRules"));
            Pump(400);
            Check(All<TextBlock>(Find<WrapPanel>(root, "RearList")).Any() && !seen("DetectRear"), "its extra buttons are known without any search");
            Shoot(w, Path.Combine(folder, "3-rules.png"));
            Click(Find<RadioButton>(root, "TabControllers"));
            Pump(300);
            Check(!seen("HealthCard"), "no stick to look after");

            // Its gyroscope, its response time, the places of its buttons.
            Click(Find<RadioButton>(root, "TabMotion"));
            Pump(300);
            Func<string, FrameworkElement> part = name => All<FrameworkElement>(root).FirstOrDefault(x => x.Name == name);
            Func<string, bool> there = name => part(name) != null && part(name).IsVisible;
            Check(WaitFor(() => { one.Hold(0); return there("NoMotion") && ((TextBlock)part("NoMotionText")).Text.StartsWith("On the phone"); }) && there("GyroCard") && !there("ModelCard") && !there("TouchCard"), "its gyroscope is off: the page says where to turn it on");
            int turns = 0;
            one.Say("u,Brave Android|360x800"); one.Say("m,1");
            Check(WaitFor(() => { one.Hold(0); return ((TextBlock)part("NoMotionText")).Text.StartsWith("The gyroscope of the phone is on, but Brave blocks"); }) && there("NoMotion"), "on, but its browser keeps the sensors: said here too");
            one.Say("u,Samsung Internet Android|360x800"); one.Say("m,2");
            Check(WaitFor(() => { one.Hold(0); return ((TextBlock)part("NoMotionText")).Text.Contains("no movement arrives"); }), "on, and nothing comes");
            one.Say("m,0");
            Check(WaitFor(() => { one.Say("g," + (++turns % 7) + ",0,0,0,5793,-5793"); return there("ModelCard") && !there("NoMotion"); }) && Labels.HeldMotion, "on: the phone in three dimensions");
            var shown = All<PadModel>(root).Single();
            WaitFor(() => { one.Say("g," + (++turns % 7) + ",0,0,0,5793,-5793"); one.Hold(1 << (int)Btn.A | 1 << (int)Btn.LB, 255, 0, 32767, 0); return shown.Lit >= 3; });
            Check(shown.Kind == PadShape.Phone && shown.Lit == 3, "its buttons light up: " + shown.Kind + " " + shown.Lit);
            Shoot(w, Path.Combine(folder, "7-motion.png"));
            one.Hold(0);
            Click(All<RadioButton>(root).Single(b => b.Name == "GyroStick"));
            Check(WaitFor(() => { one.Say("g,0,-3000," + (++turns % 7) + ",0,5793,-5793"); one.Hold(0); return Math.Abs((int)game.Last.RX) > 3000; }), "turning the phone turns the stick: " + game.Last.RX);
            Click(All<RadioButton>(root).Single(b => b.Name == "GyroGame"));
            one.Say("g");
            Click(Find<RadioButton>(root, "TabControllers"));
            one.Say("d,64");
            Check(WaitFor(() => { one.Hold(0); return text("PaceTotal").StartsWith("6") && text("PaceHelp").StartsWith("Measured live, from the phone"); }), "its response time: " + text("PaceTotal"));
            Check(!seen("PaceRow"), "nothing to say about a quick network");
            one.Say("d,300");
            Check(WaitFor(() => { one.Hold(0); return seen("PaceRow") && text("PaceTip").StartsWith("Most of it is the Wi-Fi"); }), "but advice for a slow one");
            one.Say("u,Chrome Android|400x800"); one.Say("l,{\"pad\":{\"LT\":[0.2,0.3,1.5]}}");
            Check(WaitFor(() => { one.Hold(0); return w.Config.Phone.Looks.Count == 1; }) && File.ReadAllText(path).Contains("Chrome Android"), "the places of its buttons are kept with the settings");
            Check(PadIcon.KindOf(pads.Phones.List()[0]) == "Phone" && Find<PadIcon>(root, "PadIcon").Kind == "Phone", "a small phone next to its name");

            int made;
            lock (outs) made = outs.Count;
            var second = new FakePhone(port, key, "two");
            Check(WaitFor(() => { one.Hold(0); lock (outs) return outs.Count == made + 1; }, 6000) && WaitFor(() => rows.Children.Count == 2 && text("PhoneHere") == "2 phones connected"), "a second phone: a second player");
            FakeOut friend;
            lock (outs) friend = outs.Last();
            second.Hold(Btn.X);
            Check(WaitFor(() => friend.Last.IsDown(Btn.X)) && !game.Last.IsDown(Btn.X), "each one its own");
            second.Hold(0);
            Pump(1200);
            Shoot(w, Path.Combine(folder, "4-two.png"));
            second.Dispose();
            Pump(400);

            // The page is reloaded, or the Wi-Fi hangs: the game keeps the same virtual controller.
            one.Dispose();
            one = new FakePhone(port, key, "one");
            Check(WaitFor(() => { one.Hold(Btn.A); return game.Last.IsDown(Btn.A); }, 5000) && !game.Disposed, "back after a cut: the same controller for the game");
            Check(WaitFor(() => { one.Hold(0); return All<Button>((DependencyObject)rows.Children[0]).Single().IsEnabled; }), "its line is back too");
            Click(All<Button>((DependencyObject)rows.Children[0]).Single());
            Check(WaitFor(() => one.Closed == 4003 && toast().StartsWith("Phone 1 is disconnected. Touch") || toast().StartsWith("Phone is disconnected. Touch")), "Disconnect sends it away: " + toast());

            Click(Find<Button>(root, "NewPhoneKey"));
            var changed = w.Config.Phone.Key;
            Check(changed != key && toast().StartsWith("New code") && text("PhoneAddress").EndsWith(changed), "another code");
            using (var old = new FakePhone(port, key, "one")) Check(WaitFor(() => old.Closed == 4001), "the old one no longer opens");
            Click(Find<Button>(root, "ToastAction"));
            Check(w.Config.Phone.Key == key, "Cancel brings it back");
            var page = Fetch(port, "GET / HTTP/1.1\r\nHost: 127.0.0.1:" + port + "\r\n\r\n");
            Check(!page.Contains("{{") && page.Contains("lang=\"en\"") && page.Contains("Turn the phone sideways to play."), "the page is complete");
            File.WriteAllText(Path.Combine(folder, "page.html"), page.Substring(page.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4), new UTF8Encoding(false));
            w.SetLanguage(L.French);
            Check(WaitFor(() => Fetch(port, "GET / HTTP/1.1\r\nHost: 127.0.0.1:" + port + "\r\n\r\n").Contains("lang=\"fr\"")), "and follows the language");
            w.SetLanguage(L.English);

            // With a real controller, as eight more buttons.
            pads.Present = true;
            one = new FakePhone(port, key, "one");
            Check(WaitFor(() => rows.Children.Count == 2, 6000), "next to a real controller");
            Func<string> tabs = () => string.Join(", ", Find<Panel>(root, "PadTabs").Children.OfType<RadioButton>().Select(System.Windows.Automation.AutomationProperties.GetName));
            Func<string, RadioButton> tab = name => Find<Panel>(root, "PadTabs").Children.OfType<RadioButton>().First(t => System.Windows.Automation.AutomationProperties.GetName(t).StartsWith(name));
            Check(WaitFor(() => { one.Hold(0); return tabs().Contains("GameSir") && tabs().Contains("Phone"); }), "one tab each: " + tabs());
            Click(tab("GameSir"));
            ignored = w.SetKind(PadKind.PlayStation);
            Check(WaitFor(() => { one.Hold(0); return !w.Busy; }, 8000) && Labels.HeldShape == PadShape.Xbox && Labels.Short(Btn.A) == "A", "a real controller keeps its own drawing, whatever games see");
            Check(Find<ButtonMap>(root, "Map").Has("R4") && Find<FrameworkElement>(root, "RearTitle").IsVisible, "and its paddles");
            Click(tab("Phone"));
            Check(WaitFor(() => { one.Hold(0); return Labels.HeldShape == PadShape.Xbox && !Labels.PlayStation; }), "the phone still plays as an Xbox one");
            Click(tab("GameSir"));
            ignored = w.SetKind(PadKind.Xbox);
            Check(WaitFor(() => { one.Hold(0); return !w.Busy; }, 8000), "and back");
            ignored = w.PlayTogether(true);
            Check(WaitFor(() => { one.Hold(0, extra: 2); FakeOut lead; lock (outs) lead = outs.Last(o => !o.Disposed); return lead.Last.IsDown(Btn.X); }, 10000), "two as one: the buttons of the phone go to the same game controller");
            pads.Now.Set(Btn.A, true);
            FakeOut both;
            lock (outs) both = outs.Last(o => !o.Disposed);
            Check(WaitFor(() => { one.Hold(0, extra: 2); return both.Last.IsDown(Btn.X) && both.Last.IsDown(Btn.A); }), "with those of the real one");
            pads.Now = new Pad();
            Check(hid.All.All(p => !p.IsPhone), "and only the real one was hidden");

            string cut = "";
            w.Width = w.MinWidth; w.Height = w.MinHeight;
            foreach (var l in L.All) { w.SetLanguage(l.Key); Pump(500); var c = Cut(root); if (c.Length > 0) cut += l.Key + ": " + c + " "; Find<FrameworkElement>(root, "PhoneBox").BringIntoView(); Shoot(w, Path.Combine(folder, "5-" + l.Key + ".png")); }
            Check(cut == "", "nothing cut in the smallest window " + cut);
            Check(L.Missing.Count == 0, "every text translated " + string.Join(" / ", L.Missing));
            w.SetLanguage(L.English);
            w.Width = 1180; w.Height = 880;
            home = "192.168.1.24";
            one.Dispose();
            one = new FakePhone(port, key, "one"); // silent all this time, it was gone
            ignored = w.StopAsync();
            Check(WaitFor(() => { one.Hold(0); return !w.Busy && text("PhoneAddress").StartsWith("http://192.168.1.24:"); }, 12000), "another address of this PC: " + text("PhoneAddress"));
            Find<FrameworkElement>(root, "PhoneBox").BringIntoView();
            Pump(300);
            Shoot(w, Path.Combine(folder, "6-page.png"));
            Click(Find<CheckBox>(root, "UsePhone"));
            Check(WaitFor(() => !pads.Phones.Runs && one.Closed != 0) && !seen("PhoneBox"), "off: the phones leave");
            w.Close();
            Pump(300);
            Check(!pads.Phones.Runs, "closed");
        }

        // The page in a real browser of this PC, with a simulated game, for as many seconds.
        static void PhoneLive(string folder, int seconds)
        {
            var work = Path.Combine(folder, "live");
            Directory.CreateDirectory(work);
            var c = new Config { HideRealController = false, Phone = new PhoneSetup { On = true, Key = "ABCDEFGH23" } };
            c.Profile.Rules.Add(new Rule { Source = "PAD:B", Target = "Y", Mode = RuleMode.Turbo, RateHz = 10 });
            c.Profile.Rules.Add(new Rule { Source = "PHONE:1", Target = "X", Mode = RuleMode.Remap });
            c.Profile.Rules.Add(new Rule { Source = "PHONE:2", Target = "LB", Mode = RuleMode.Remap });
            c.Profile.Names["PHONE:2"] = "Reload";
            c.Save(Path.Combine(work, "config.json"));
            Motion.Force = false;
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var pads = new FakePads { Present = false };
            FakeOut game = null;
            var services = new SafeServices(work) { Pads = pads, HidHide = new FakeHidHide(), CanHide = () => false, HasBus = () => true, NewPad = kind => game = new FakeOut { Kind = kind }, PhonesMayEnter = () => true, PhoneAddresses = () => new List<string> { "127.0.0.1" } };
            var w = OpenWindow(services);
            string hands = "";
            var log = Path.Combine(folder, "log.txt");
            File.WriteAllText(log, "port " + pads.Phones.Port + "\r\n");
            var clock = Stopwatch.StartNew();
            string last = "";
            bool started = false;
            while (clock.Elapsed.TotalSeconds < seconds && !File.Exists(Path.Combine(folder, "stop.txt")))
            {
                Pump(15);
                if (!started && File.Exists(Path.Combine(folder, "start.txt"))) { started = true; var ignored = w.StartAsync(); }
                if (!c.Phone.Desk && File.Exists(Path.Combine(folder, "desk.txt"))) { w.UseDesk(true); c.Phone.Desk = true; }
                var typed = string.Concat(services.Hands.Take().Select(ch => ch < 32 || ch > 126 ? "\\u" + ((int)ch).ToString("x4") : ch.ToString()));
                var moved = " at " + services.Hands.X + "," + services.Hands.Y + " wheel " + services.Hands.Turned + " toast " + w.ToastMessage + " seats " + pads.List().Count;
                if (typed.Length > 0 || moved != hands) { hands = moved; File.AppendAllText(Path.Combine(folder, "hands.txt"), typed + moved + "\r\n"); }
                var shake = Path.Combine(folder, "shake.txt");
                try { if (File.Exists(shake) && game != null) { game.Shake(byte.Parse(File.ReadAllText(shake))); File.Delete(shake); } }
                catch (IOException) { }
                catch (FormatException) { }
                Pad p;
                var now = pads.Phones.TryRead(101, out p) ? string.Join(" ", p.Held()) + " LT" + p.LT + " RT" + p.RT + " L" + p.LX + "," + p.LY + " R" + p.RX + "," + p.RY + " | game: " + (game == null ? "-" : string.Join(" ", game.Last.Held())) : "nobody";
                var m = pads.Phones.Motion(101);
                if (m != null) now += " | turns " + string.Join(",", Enumerable.Range(0, 6).Select(i => BitConverter.ToInt16(m, 12 + 2 * i)));
                now += " | " + pads.Phones.BrowserOf(101) + " | places " + (c.Phone.LookOf("x", "") ?? File.ReadAllText(Path.Combine(work, "config.json")).Contains("Places").ToString());
                var show = Path.Combine(folder, "show.txt");
                if (File.Exists(show)) { File.Delete(show); Click(Find<RadioButton>((FrameworkElement)w.Content, "TabMotion")); Pump(700); Picture((FrameworkElement)w.Content, Path.Combine(folder, "motion.png")); }
                if (now != last) { last = now; File.AppendAllText(log, clock.ElapsedMilliseconds + " " + now + "\r\n"); }
            }
            w.Close();
        }
    }
}
