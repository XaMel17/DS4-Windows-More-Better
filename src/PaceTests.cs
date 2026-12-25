using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace MoreBetter
{
    static partial class Tests
    {
        static void Quick(string folder)
        {
            Beats();
            Waits();
            SpeedParts();
            PaceCard(folder);
        }

        static void Beats()
        {
            Func<double, long> at = ms => (long)(ms * Stopwatch.Frequency / 1000);
            var beat = new Beat();
            double t = 1000;
            for (int i = 0; i < 100; i++) beat.Note(at(t += 4));
            Check(beat.Rate == 0, "messages: nothing said from too few of them");
            for (int i = 0; i < 200; i++) beat.Note(at(t += 4));
            Check(Math.Abs(beat.Rate - 250) < 1, "messages: one every 4 ms is 250 per second: " + beat.Rate.ToString("0.0"));
            for (int i = 0; i < 300; i++) beat.Note(at(t += i % 2 == 0 ? .5 : 1.5));
            double quick = beat.Rate;
            for (int i = 0; i < 400; i++) beat.Note(at(t += i % 100 == 0 ? 3000 : 10));
            Check(Math.Abs(quick - 1000) < 2 && Math.Abs(beat.Best - 1000) < 2 && beat.Rate < 1001, "messages: the pauses of a controller at rest don't count");
            beat.Forget();
            Check(beat.Best == 0 && beat.Rate == 0, "messages: forgotten with the controller");

            var late = new Lateness();
            for (int i = 0; i <= 600; i++) late.Turn(i * 2, i * 2 + .1, 0);
            Check(Math.Abs(late.Average - 1.1) < .02, "a look every 2 ms finds the messages 1 ms late, plus its own work: " + late.Average.ToString("0.00"));
        }

        static double Middle(IEnumerable<double> all) { var s = all.OrderBy(v => v).ToList(); return s[s.Count / 2]; }

        // From the hand to the game, through the real loop with simulated devices.
        static double Reaction(bool fast, bool speaks)
        {
            Pace.Fast = fast;
            var pads = new FakePads { Heart = speaks ? new Beat() : null };
            var o = new FakeOut();
            var times = new List<double>();
            using (var host = new Host(new Profile(), pads, () => None, () => o))
            {
                WaitFor(() => host.Slot == 0);
                Thread.Sleep(50);
                var random = new Random(5);
                for (int i = 0; i < 150; i++)
                {
                    Thread.SpinWait(random.Next(20000, 120000));
                    var next = i % 2 == 0 ? With(Btn.A) : new Pad();
                    var clock = Stopwatch.StartNew();
                    pads.Now = next;
                    if (speaks) pads.Heart.Note();
                    while (!o.Last.SameAs(next) && clock.ElapsedMilliseconds < 100) Thread.SpinWait(20);
                    times.Add(clock.Elapsed.TotalMilliseconds);
                }
            }
            Pace.Fast = true;
            return times.Average();
        }

        static void Waits()
        {
            using (var pace = new Pace())
            {
                Func<bool, double> turn = fast =>
                {
                    Pace.Fast = fast;
                    var clock = Stopwatch.StartNew();
                    var all = new List<double>();
                    for (int i = 0; i < 400; i++) { double from = clock.Elapsed.TotalMilliseconds; pace.Wait(null); all.Add(clock.Elapsed.TotalMilliseconds - from); }
                    return Middle(all);
                };
                double quick = turn(true), calm = turn(false);
                Pace.Fast = true;
                Check(quick > .1 && quick < 1.2 && calm > quick, "waits between two turns: " + quick.ToString("0.00") + " ms, " + calm.ToString("0.00") + " ms when calm");
            }
            var me = Process.GetCurrentProcess();
            using (var host = new Host(new Profile(), new FakePads(), () => None, () => new FakeOut()))
            {
                Thread.Sleep(200);
                me.Refresh();
                var spent = me.TotalProcessorTime;
                var clock = Stopwatch.StartNew();
                Thread.Sleep(1500);
                me.Refresh();
                double share = (me.TotalProcessorTime - spent).TotalMilliseconds / clock.ElapsedMilliseconds * 100;
                Check(share < 15, "cost of the fast loop: " + share.ToString("0.0") + " % of one core");
            }
            double before = Reaction(false, false), now = Reaction(true, false), told = Reaction(true, true);
            Check(now < before && told < .5, "average time from the controller to the game: " + before.ToString("0.00") + " ms before, " + now.ToString("0.00") + " ms now, " + told.ToString("0.00") + " ms when the controller tells the tool");
        }

        static void SpeedParts()
        {
            Check(Math.Abs(MainWindow.Reaction(1000, 0, .3) - .8) < 1e-9 && MainWindow.Reaction(0, 4, .1) == 2.1 && MainWindow.Reaction(0, 0, .3) < 0 && MainWindow.Reaction(500, 0, -1) < 0, "whole time: half the wait between two messages, plus the tool");
            var names = SpeedSetup.With(new[] { "vhf", "other" }, true);
            Check(string.Join(",", names) == "vhf,other,hidusbf" && string.Join(",", SpeedSetup.With(names, true)) == "vhf,other,hidusbf" && string.Join(",", SpeedSetup.With(names, false)) == "vhf,other", "hidusbf: added once, removed alone, the others stay in place");
            Check(SpeedSetup.Split(SpeedSetup.Join(names)).SequenceEqual(names) && SpeedSetup.Join(new string[0]) == null && SpeedSetup.Split(new byte[0]).Count == 0, "list written the way Windows does");
            Check(SpeedSetup.Asked(false) == 1 && SpeedSetup.Asked(true) == 4, "one millisecond, for both kinds of USB device");
            Check(UsbSpeed.Suits(@"USB\VID_054C&PID_09CC\5&1&0&2") && UsbSpeed.Suits(@"USB\VID_054C&PID_0CE6\5&1&0&2") && !UsbSpeed.Suits(@"USB\VID_054C&PID_0DF2\1") && !UsbSpeed.Suits(@"USB\VID_3537&PID_6700\1") && !UsbSpeed.Suits(@"USB\VID_046D&PID_C539\1") && !UsbSpeed.Suits(@"HID\VID_054C&PID_09CC\1") && !UsbSpeed.Suits((string)null), "only PS4 and PS5 controllers on a cable");
            // Read only, on the USB devices of this PC.
            int with = 0, wrong = 0;
            foreach (var device in SpeedSetup.AllUsb())
                using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + device))
                {
                    var there = k.GetValue("LowerFilters") as string[] ?? new string[0];
                    if (there.Length > 0) with++;
                    if (!there.Where(n => n.Length > 0).SequenceEqual(SpeedSetup.Filters(device))) wrong++;
                }
            Check(wrong == 0, "drivers of the USB devices read right, " + with + " of them have some");
            if (!GyroSetup.IsAdministrator) Check(SpeedSetup.Run(new[] { SpeedSetup.On, @"USB\VID_054C&PID_09CC\1", "x" }) == 740, "refused without an administrator");

            Func<byte[], byte[]> zipped = inside =>
            {
                using (var m = new MemoryStream())
                {
                    using (var z = new System.IO.Compression.ZipArchive(m, System.IO.Compression.ZipArchiveMode.Create, true))
                    using (var s = z.CreateEntry(UsbSpeed.Inside).Open()) s.Write(inside, 0, inside.Length);
                    return m.ToArray();
                }
            };
            Func<byte[], string> hash = b => { using (var m = new MemoryStream(b)) return Installer.Hash(m); };
            var good = new byte[] { 1, 2, 3 };
            byte[] file = zipped(good), other = zipped(new byte[] { 1, 2, 4 });
            Check(UsbSpeed.Open(new MemoryStream(file), hash(file), hash(good)).SequenceEqual(good), "downloaded file opened");
            Check(Throws<InvalidDataException>(() => UsbSpeed.Open(new MemoryStream(other), hash(file), hash(good))) && Throws<InvalidDataException>(() => UsbSpeed.Open(new MemoryStream(other), hash(other), hash(good))), "a changed file, or a changed driver inside, is refused");
        }

        static bool Throws<T>(Action what) where T : Exception { try { what(); return false; } catch (T) { return true; } }

        static void SpeedButton(MainWindow w, FrameworkElement root, SafeServices services, FakePads pads, Button act, Func<string, string> text, string folder)
        {
            var speed = services.Quick;
            var skip = Find<Button>(root, "PaceSkip");
            var toast = Find<TextBlock>(root, "ToastText");
            Check(WaitFor(() => act.IsVisible && (string)act.Content == "Go to 1000") && !skip.IsVisible && text("PaceTip").Contains("about 800 over Bluetooth"), "a PS5 controller on its cable: a button, and the way without a driver");
            speed.Guards.Add("Vanguard");
            Click(act);
            Check((string)act.Content == "Install" && skip.IsVisible && speed.Turns == 0 && text("PaceTip").Contains("anti-cheat") && text("PaceTip").Contains("Found on this PC: Vanguard"), "explained first, with the anti-cheat of this PC");
            Click(skip);
            Check((string)act.Content == "Go to 1000" && !skip.IsVisible && speed.Turns == 0, "Not now: nothing done");

            Action<int, string, string> answers = (code, says, about) =>
            {
                speed.Answer = code;
                Click(act);
                Click(act);
                bool waits = !act.IsVisible && text("PaceTip").StartsWith("One moment");
                Check(waits && WaitFor(() => toast.Text.StartsWith(says) && act.IsVisible && (string)act.Content == "Go to 1000"), about + ": " + toast.Text);
            };
            answers(MouseSide.Cancelled, "Windows needs your permission", "permission refused");
            answers(UsbSpeed.NoGain, "This controller is not quicker", "no gain");
            answers(UsbSpeed.NotBack, "The controller did not start", "not coming back");
            answers(577, "Windows refused this driver (error 577)", "driver refused");
            speed.Breaks = new IOException("no network");
            answers(0, "hidusbf was not installed: no network", "nothing downloaded");
            speed.Breaks = null;

            speed.Answer = 0;
            Click(act);
            Click(act);
            Check(WaitFor(() => (string)act.Content == "Back to normal" && act.IsVisible) && toast.Text.StartsWith("Done") && text("PaceTip").Contains("in use"), "installed: " + toast.Text);
            Find<ScrollViewer>(root, "ControllersPage").ScrollToVerticalOffset(260);
            Shoot(w, Path.Combine(folder, "4-on.png"));
            Click(act);
            Check(WaitFor(() => (string)act.Content == "Go to 1000" && act.IsVisible) && speed.On == null, "and back to normal in one click");

            MainWindow.StartingMs = 200;
            speed.Blocked = @"USB\VID_054C&PID_0CE6\2";
            Check(WaitFor(() => toast.Text.StartsWith("hidusbf is blocked"), 9000), "driver blocked later: said by itself");
            Shoot(w, Path.Combine(folder, "5-blocked.png"));
            Click(Find<Button>(root, "ToastAction"));
            Check(WaitFor(() => speed.Blocked == null && toast.Text.StartsWith("Done")), "and put right from the message");

            speed.Works = false;
            Check(WaitFor(() => text("PaceTip").StartsWith("This controller is quicker without its cable")) && !act.IsVisible, "where the driver can't exist: Bluetooth only");
            speed.Works = true;
            pads.Wireless = true;
            Check(WaitFor(() => !Find<TextBlock>(root, "PaceTip").IsVisible), "over Bluetooth: nothing more to say");
            pads.Wireless = false;
            WaitFor(() => act.IsVisible);
        }

        static void PaceCard(string folder)
        {
            var work = Path.Combine(folder, "app");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Motion.Force = false;
            var pads = new FakePads { Unit = @"USB\VID_3537&PID_6700\1", Product = 0x090B };
            var outs = new List<FakeOut>();
            var services = new SafeServices(work) { Pads = pads, HidHide = new FakeHidHide(), CanHide = () => true, HasBus = () => true, FrontProcess = () => 1, ProcessName = id => "other", CableInterval = unit => unit.EndsWith("2") ? 4 : 2, NewPad = kind => { var o = new FakeOut { Kind = kind }; outs.Add(o); return o; } };
            Directory.CreateDirectory(work);
            new Config { DirectGyro = true }.Save(Path.Combine(work, "config.json"));
            var w = OpenWindow(services);
            var root = (FrameworkElement)w.Content;
            Click(Find<RadioButton>(root, "TabControllers"));
            Func<string, string> text = name => Find<TextBlock>(root, name).Text;
            var act = Find<Button>(root, "PaceAct");
            Check(WaitFor(() => act.IsVisible) && text("PaceTotal") == "-" && text("PaceHelp") == "Start the tool to measure it.", "stopped: nothing to measure yet");
            Check(text("PaceTip").Contains("none of your profiles uses it") && act.IsVisible && (string)act.Content == "Turn the gyroscope off", "gyroscope on for nothing: said, with a button");
            Click(act);
            Check(WaitFor(() => !w.Config.DirectGyro && !act.IsVisible) && text("PaceTip").Contains("Xbox and Share"), "turned off, then how to leave the Xbox mode: " + text("PaceTip"));
            w.Config.DirectGyro = true;
            w.Config.Profile.Gyro.Use = GyroUse.Mouse;
            Check(WaitFor(() => text("PaceTip").Contains("your movement settings do nothing")), "gyroscope used: the choice is explained");
            w.Config.Profile.Gyro.Use = GyroUse.Game;
            w.Config.DirectGyro = false;

            pads.Product = 0x6700;
            var ignored = w.StartAsync();
            WaitFor(() => !w.Busy && outs.Count == 1);
            Func<double> total = () => { double v; var s = text("PaceTotal"); return s.EndsWith(" ms") && double.TryParse(s.Substring(0, s.Length - 3), out v) ? v : -1; };
            Check(WaitFor(() => total() > 1 && total() < 2, 4000) && text("PaceHelp").StartsWith("Measured live"), "started: one number at once, from what the controller announces: " + text("PaceTotal"));
            bool turning = true;
            var hand = new Thread(() => { short v = 0; using (var pace = new Pace()) while (turning) { pads.Now = new Pad { LX = v++ }; pace.Wait(null); pace.Wait(null); } }) { IsBackground = true };
            hand.Start();
            Check(WaitFor(() => total() > 0 && total() < 1.3, 4000), "a stick turned in circles: its real speed is counted: " + text("PaceTotal"));
            double quick = total();
            Pace.Fast = false;
            bool grew = WaitFor(() => total() > quick + .1, 3000);
            var slower = text("PaceTotal");
            Pace.Fast = true;
            Check(grew && WaitFor(() => total() < quick + .1, 3000), "the number follows at once: " + slower + ", then " + text("PaceTotal"));
            Find<ScrollViewer>(root, "ControllersPage").ScrollToVerticalOffset(260);
            Shoot(w, Path.Combine(folder, "1-pace.png"));
            turning = false;
            hand.Join();

            var fast = Find<CheckBox>(root, "FastResponse");
            Check(fast.IsChecked == true && Pace.Fast, "fast from the first opening");
            Click(fast);
            Check(!Pace.Fast && !Config.Load(Path.Combine(work, "config.json")).FastResponse, "turned off, and remembered");
            Click(fast);
            Check(Pace.Fast && Config.Load(Path.Combine(work, "config.json")).FastResponse, "and on again");
            w.StopAsync().Wait(1);
            WaitFor(() => !w.Busy && outs.All(o => o.Disposed));

            Action<int, int, string> becomes = (vid, pid, unit) => { pads.Present = false; WaitFor(() => w.SeatCount == 0); pads.Vid = vid; pads.Product = pid; pads.Unit = unit; pads.Present = true; WaitFor(() => w.SeatCount == 1); Pump(450); };
            becomes(0x045E, 0x0B12, @"USB\VID_045E&PID_0B12\2");
            Check(WaitFor(() => text("PaceTip").StartsWith("Xbox controllers are made this way")) && !act.IsVisible, "an Xbox controller: nothing to gain, said plainly");
            becomes(0x057E, 0x2009, "");
            Check(text("PaceTip").StartsWith("Switch controllers") && !act.IsVisible, "a Switch controller: said too");
            becomes(0x054C, 0x0CE6, @"USB\VID_054C&PID_0CE6\2");
            SpeedButton(w, root, services, pads, act, text, folder);
            foreach (var language in L.All.Skip(1).Select(l => l.Key))
            {
                w.SetLanguage(language);
                Pump(450);
                Find<ScrollViewer>(root, "ControllersPage").ScrollToVerticalOffset(260);
                Shoot(w, Path.Combine(folder, "2-" + language + ".png"));
                Click(act);
                Pump(300);
                Shoot(w, Path.Combine(folder, "3-" + language + ".png"));
                Click(Find<Button>(root, "PaceSkip"));
            }
            Check(L.Missing.Count == 0, "no missing translation " + string.Join(" / ", L.Missing));
            w.SetLanguage(L.English);
            w.Close();
            Pump(50);
            Labels.PlayStation = Labels.HeldPlayStation = Labels.HeldDualSense = false;
        }
    }
}
