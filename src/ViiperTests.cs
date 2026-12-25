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
using System.Windows.Media;

namespace MoreBetter
{
    static partial class Tests
    {
        // Answers like VIIPER 0.10, on another port, without any driver.
        class FakeViiper : Viiper
        {
            public volatile bool Server1, Driver1, Appears = true;
            public override bool HasServer { get { return Server1; } }
            public override bool HasDriver { get { return Driver1; } }
            public override int Shown { get { return Appears ? shown : 0; } }
            public readonly List<string> Asked = new List<string>();
            public string Refusal;
            public int Launches;
            public Process Program;
            TcpListener listener;
            readonly List<TcpClient> streams = new List<TcpClient>();
            volatile int shown;
            int buses;
            volatile byte[] last = new byte[0];
            public byte[] Last { get { return last; } }
            public string Log { get { lock (Asked) return string.Join(" | ", Asked); } }

            protected override Process Launch()
            {
                Launches++;
                listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start();
                Port = ((IPEndPoint)listener.LocalEndpoint).Port;
                var mine = listener;
                new Thread(() => { try { while (true) { var c = mine.AcceptTcpClient(); new Thread(() => Serve(c)) { IsBackground = true }.Start(); } } catch (SocketException) { } }) { IsBackground = true }.Start();
                return Program = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "ping.exe"), "-n 40 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true });
            }

            void Serve(TcpClient c)
            {
                try
                {
                    var s = c.GetStream();
                    var text = new StringBuilder();
                    for (int b; (b = s.ReadByte()) > 0; ) text.Append((char)b);
                    var q = text.ToString();
                    if (q != "ping") lock (Asked) Asked.Add(q);
                    if (System.Text.RegularExpressions.Regex.IsMatch(q, @"^bus/\d+/\d+$"))
                    {
                        lock (streams) streams.Add(c);
                        shown++;
                        var state = new byte[33];
                        for (int got = 0, n; (n = s.Read(state, got, 33 - got)) > 0; ) if ((got += n) == 33) { last = (byte[])state.Clone(); got = 0; }
                        shown--;
                        return;
                    }
                    var answer = q == "ping" ? "{\"server\":\"VIIPER\",\"version\":\"0.10.1\"}" : q == "bus/create" ? "{\"busId\":" + ++buses + "}"
                        : q.Contains("/add ") ? Refusal ?? "{\"busId\":1,\"devId\":\"1\",\"vid\":\"0x054c\",\"pid\":\"0x0ce6\",\"type\":\"dualsense\"}" : "{\"busId\":1}";
                    var bytes = Encoding.UTF8.GetBytes(answer + "\n");
                    s.Write(bytes, 0, bytes.Length);
                    c.Close();
                }
                catch (IOException) { }
                catch (ObjectDisposedException) { }
            }

            public void Tell(params byte[] start)
            {
                var a = new byte[31];
                start.CopyTo(a, 0);
                lock (streams) streams.Last().GetStream().Write(a, 0, a.Length);
            }

            public void Crash()
            {
                listener.Stop();
                lock (streams) { foreach (var c in streams) c.Close(); streams.Clear(); }
            }
        }

        static void Ps5Report()
        {
            var p = With(Btn.A, Btn.LB, Btn.View, Btn.Guide, Btn.Touchpad, Btn.Up, Btn.Left);
            p.LX = 32767; p.LY = 32767; p.RX = -32768; p.LT = 200;
            var r = ViiperReport.Write(p, null);
            Check(r.Length == 33 && (sbyte)r[0] == 127 && (sbyte)r[1] <= -127 && (sbyte)r[2] == -128 && r[3] == 0, "PS5 message: sticks, up is negative");
            Check(BitConverter.ToInt32(r, 4) == (0x20 | 0x100 | 0x400 | 0x1000 | 0x10000 | 0x20000) && r[8] == 5 && r[9] == 200 && r[10] == 0, "buttons, D-pad and triggers");
            Check(r[15] == 0 && r[20] == 0 && BitConverter.ToInt16(r, 21) == 0 && BitConverter.ToInt16(r, 29) == 8192, "no gyroscope: flat and still, no finger");
            var m = new byte[SonyReport.MotionLength];
            BitConverter.GetBytes((short)-300).CopyTo(m, 14);
            BitConverter.GetBytes((short)8000).CopyTo(m, 20);
            m[34] = 5; m[35] = 0x7F; m[36] = 0xE7; m[37] = 0x3A; m[38] = 0x80; // 1919, 942
            r = ViiperReport.Write(new Pad(), m);
            Check(BitConverter.ToInt16(r, 23) == -300 && BitConverter.ToInt16(r, 29) == 8000 && BitConverter.ToUInt16(r, 11) == 1919 && BitConverter.ToUInt16(r, 13) == 1080 && r[15] == 1 && r[20] == 0, "gyroscope and one finger in the corner of the touchpad");
        }

        static void Ps5Pad()
        {
            var v = new FakeViiper();
            string error = "";
            Func<ViiperPad> make = () => { try { error = ""; return new ViiperPad(v); } catch (InvalidOperationException e) { error = e.Message; return null; } };
            Check(make() == null && error.Contains("usbip-win2") && v.Launches == 0, "nothing installed: said, nothing is started");
            v.Server1 = v.Driver1 = true;
            var pad = make();
            Check(pad != null && !pad.UsesSlot && v.Launches == 1 && v.Log == "bus/create | bus/1/add {\"type\":\"dualsense\"} | bus/1/1", "controller made: " + v.Log + error);
            int large = -1, small = -1, times = 0;
            byte[] left = null, right = null;
            pad.Rumble += (l, s) => { large = l; small = s; };
            pad.Resist += (l, r) => { left = l; right = r; times++; };
            pad.Submit(With(Btn.B));
            Check(WaitFor(() => v.Last.Length == 33 && v.Last[4] == 0x40), "a button reaches VIIPER");
            v.Tell(1, 4, 4, 30, 60, 10, 20, 30);
            Check(WaitFor(() => large == 60) && small == 30 && pad.Light == Color.FromRgb(10, 20, 30) && times == 0, "vibration and light come back");
            v.Tell(1, 0, 0, 30, 200);
            Check(WaitFor(() => large == 255) && small == 60 && pad.Light.HasValue, "older games: same strength as on a real one, and the light stays");
            v.Tell(4, 0, 0, 0, 0, 0, 0, 0, 0, 0x21, 7, 8);
            Check(WaitFor(() => times == 1) && large == 0 && left == null && right.Length == 11 && right[0] == 0x21 && right[2] == 8, "effect of one trigger, the other one is left alone");
            v.Tell(4, 0, 0, 0, 0, 0, 0, 0, 0, 0x21, 7, 8);
            v.Tell(1, 0, 4, 9, 9);
            WaitFor(() => large == 9);
            Check(times == 1, "the same effect again changes nothing");

            var second = make();
            Check(second != null && v.Launches == 1 && v.Shown == 2 && v.Log.EndsWith("bus/2/1"), "two controllers, one VIIPER");
            pad.Dispose();
            Check(v.Log.EndsWith("bus/remove 1") && !v.Program.HasExited, "one leaves, VIIPER stays for the other");
            second.Dispose();
            Check(v.Program == null || Gone(v.Program), "the last one leaves: VIIPER is stopped");

            v = new FakeViiper { Server1 = true, Driver1 = true, Refusal = "{\"status\":409,\"title\":\"Conflict\",\"detail\":\"no usbip here\"}" };
            Check(make() == null && error.Contains("no usbip here") && v.Log.EndsWith("bus/remove 1") && Gone(v.Program), "refused by VIIPER: its reason is shown and nothing is left behind");
            v = new FakeViiper { Server1 = true, Driver1 = true, Appears = false };
            int wait = ViiperPad.ArriveMs;
            ViiperPad.ArriveMs = 200;
            Check(make() == null && error.Contains("Restart Windows") && Gone(v.Program), "never shown by Windows: said, instead of a game that sees nothing");
            ViiperPad.ArriveMs = wait;

            v = new FakeViiper { Server1 = true, Driver1 = true };
            pad = make();
            v.Crash();
            Check(WaitFor(() => { try { pad.Submit(new Pad()); return false; } catch (IOException e) { error = e.Message; return true; } }) && error.Contains("VIIPER stopped"), "VIIPER stops in the middle of a game: noticed");
            pad.Dispose();
        }

        static bool Gone(Process p) { try { return p.WaitForExit(2000); } catch (InvalidOperationException) { return true; } }

        static void Ps5(string folder)
        {
            Ps5Report();
            Ps5Pad();
            var work = Path.Combine(folder, "app");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            var path = Path.Combine(work, "config.json");
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Motion.Force = false;
            var pads = new FakePads();
            var outs = new List<FakeOut>();
            var v = new FakeViiper();
            var installer = new FakeInstaller { Restart = true };
            installer.Done = d => { if (d == Viiper.Server) v.Server1 = true; };
            var services = new SafeServices(work) { Pads = pads, HidHide = new FakeHidHide(), Installer = installer, Viiper = v, CanHide = () => true, HasBus = () => true, FrontProcess = () => 1, ProcessName = id => "other", NewPad = kind => { var o = new FakeOut { Kind = kind }; outs.Add(o); return o; } };
            var w = OpenWindow(services);
            var root = (FrameworkElement)w.Content;
            var box = Find<FrameworkElement>(root, "Ps5Box");
            var ps5 = Find<RadioButton>(root, "KindDualSense");
            Click(Find<RadioButton>(root, "TabControllers"));
            Pump(50);
            Check(!box.IsVisible && All<Button>(Find<StackPanel>(root, "DriverList")).Count() == 0, "nothing about PS5 until it is asked");
            Click(ps5);
            Pump(50);
            Check(box.IsVisible && ps5.IsChecked == true && Find<TextBlock>(root, "Ps5Text").Text.EndsWith("VIIPER + usbip-win2") && Find<TextBlock>(root, "Ps5Help").Text.Contains("39 MB") && installer.Asked.Count == 0 && !Config.Load(path).DualSense, "PS5 clicked: what it needs is explained first");
            foreach (var language in L.All.Select(l => l.Key))
            {
                w.SetLanguage(language);
                Pump(40);
                Shoot(w, Path.Combine(folder, "1-" + language + ".png"));
                Check(L.Missing.Count == 0, language + ": no missing translation " + string.Join(" / ", L.Missing));
            }
            w.SetLanguage(L.English);
            Click(Find<Button>(root, "SkipPs5"));
            Pump(50);
            Check(!box.IsVisible && Find<RadioButton>(root, "KindXbox").IsChecked == true, "not now: back to Xbox");
            Click(ps5);
            Click(Find<Button>(root, "InstallPs5"));
            Check(WaitFor(() => !w.Installing) && installer.Asked.SequenceEqual(new[] { "VIIPER", "usbip-win2" }), "both installed: " + string.Join(", ", installer.Asked));
            Pump(50);
            Check(box.IsVisible && Find<TextBlock>(root, "Ps5Text").Text.StartsWith("Restart Windows") && !Find<Button>(root, "InstallPs5").IsVisible && !Config.Load(path).PlayStation, "Windows must restart first, the controller chosen before stays usable");
            Shoot(w, Path.Combine(folder, "2-restart.png"));
            w.Close();
            Pump(50);

            v.Driver1 = true;
            pads.Vid = Models.Sony; pads.Product = Models.DualSense;
            pads.Gyro = Moves(0, -90, 0, 0, 1, 0, new[] { 500, 500 });
            w = OpenWindow(services);
            root = (FrameworkElement)w.Content;
            Click(Find<RadioButton>(root, "TabControllers"));
            Click(Find<Button>(root, "StartButton"));
            Check(WaitFor(() => !w.Busy && outs.Count == 1) && outs[0].Kind == PadKind.Xbox, "after the restart, still Xbox");
            Click(Find<RadioButton>(root, "KindDualSense"));
            Check(WaitFor(() => !w.Busy && outs.Last().Kind == PadKind.DualSense) && outs[0].Disposed && WaitFor(() => outs.Last().Motion != null), "PS5 chosen while running: the game gets it, with the gyroscope");
            var saved = Config.Load(path);
            Check(saved.PlayStation && saved.DualSense && saved.Pads.Single(p => p.Id == "054C:0CE6").Kind() == PadKind.DualSense, "saved, and an older version of the tool takes it as PS4");
            Check(Labels.Sent(Btn.View) == "Create" && Labels.Sent(Btn.A) == "\u2715" && w.Report().Contains("games see: PS5"), "names of a PS5 controller");
            outs.Last().Harden(new byte[11], null);
            Check(pads.Hardened == "11 -", "the effect of a trigger reaches the PS5 controller in your hands");
            Pump(50);
            Shoot(w, Path.Combine(folder, "3-ps5.png"));
            Click(Find<RadioButton>(root, "KindPlayStation"));
            Check(WaitFor(() => !w.Busy && outs.Last().Kind == PadKind.PlayStation) && pads.Hardened == "- -" && !Config.Load(path).DualSense, "back to PS4: the triggers are free again");
            w.Close();
            Pump(50);
            Labels.Seen = PadKind.Xbox;
        }
    }
}
