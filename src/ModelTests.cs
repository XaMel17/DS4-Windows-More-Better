using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using Path = System.IO.Path;

namespace MoreBetter
{
    static partial class Tests
    {
        // Turned by these speeds for one second, with the gravity that goes with it.
        static void Turned(Attitude a, ref double now, double pitch, double yaw, double roll, bool gravity = true)
        {
            var s = new Senses();
            for (int i = 0; i < 100; i++, now += 10)
            {
                var up = gravity ? Below(a) : new Vector3D(0, 1, 0);
                var pad = new Pad();
                s.Read(now, ref pad, MotionBlock.Make(i, now, pitch * 16.384, yaw * 16.384, roll * 16.384, up.X * 8192, up.Y * 8192, up.Z * 8192), true);
                a.Feed(now, s);
            }
        }

        // Up in the axes of the controller.
        static Vector3D Below(Attitude a)
        {
            var m = Matrix3D.Identity;
            m.Rotate(a.Now);
            return new Vector3D(m.M12, m.M22, m.M32);
        }

        static bool Near(Vector3D v, double x, double y, double z) { return (v - new Vector3D(x, y, z)).Length < .06; }

        static void AttitudeLogic()
        {
            double now = 0;
            var a = new Attitude();
            Turned(a, ref now, 0, 0, 0);
            Check(Near(a.Seen(0, 0, -1), 0, 0, -1) && Math.Abs(a.Heading) < .01, "3D: lying flat, it points straight ahead");
            Turned(a, ref now, 0, 90, 0);
            Check(Near(a.Seen(0, 0, -1), -1, 0, 0), "3D: a quarter turn to the left");
            a.Face();
            Check(Near(a.Seen(0, 0, -1), 0, 0, -1), "3D: brought back to the middle");
            Turned(a, ref now, 80, 0, 0);
            Check(a.Seen(0, 0, -1).Y > .95, "3D: front up, " + a.Seen(0, 0, -1).Y.ToString("0.00"));
            Turned(a, ref now, -80, 0, 0);
            Turned(a, ref now, 0, 0, -80);
            Check(a.Seen(1, 0, 0).Y < -.95, "3D: right side down, " + a.Seen(1, 0, 0).Y.ToString("0.00"));
            for (int i = 0; i < 5; i++) Turned(a, ref now, 0, 0, 0, false);
            Check(Near(a.Seen(0, 1, 0), 0, 1, 0), "3D: gravity puts it upright again");
        }

        static byte[] Told(int battery, bool cable, int buttons, params int[] v)
        {
            var m = new byte[Telemetry.Length];
            m[0] = 0xE0;
            m[28] = (byte)(cable ? 1 : 0); m[29] = (byte)battery;
            for (int i = 0; i < v.Length; i++) BitConverter.GetBytes((short)v[i]).CopyTo(m, 13 + 2 * i);
            BitConverter.GetBytes((ushort)buttons).CopyTo(m, 53);
            return m;
        }

        // The controller and the service, without either.
        class FakeDirect : DirectGyro
        {
            public bool There;
            public int Answer, Changes, Wakes;
            System.IO.Pipes.AnonymousPipeServerStream pipe = new System.IO.Pipes.AnonymousPipeServerStream();
            bool used;
            public FakeDirect() { }
            public FakeDirect(Func<double> clock) : base(clock) { }
            public override bool Installed { get { return There; } }
            public override int Change(bool add) { System.Threading.Thread.Sleep(50); Changes++; if (Answer == 0) There = add; return Answer; }
            protected override Stream Connect()
            {
                lock (this)
                {
                    if (used) { pipe.Dispose(); pipe = new System.IO.Pipes.AnonymousPipeServerStream(); }
                    used = true;
                    return new System.IO.Pipes.AnonymousPipeClientStream(System.IO.Pipes.PipeDirection.In, pipe.ClientSafePipeHandle);
                }
            }
            protected override void Wake(int slot) { Wakes++; }
            public void Say(byte[] m) { lock (this) pipe.Write(m, 0, m.Length); }
        }

        static void DirectLogic()
        {
            // Recorded on the real controller, flat on a table.
            var real = Told(100, false, 0, 4, -2, 1, -239, 8320, -557);
            var v = Telemetry.Movement(real);
            Check(Telemetry.Is(real) && !Telemetry.Is(new byte[60]) && !Telemetry.Is(new byte[32]) && Telemetry.Battery(real) == 100 && !Telemetry.Charging(real) && Telemetry.Pressed(real).Count == 0 && Math.Abs(v[4] - 8320) < 1, "message of the G7 Pro read");
            Check(Telemetry.Pressed(Told(5, true, 1 << 3 | 1 << 9 | 1 << 1)).SetEquals(new[] { "L4", "R5", "Share" }) && Telemetry.Charging(Told(5, true, 0)), "its rear buttons and its charging too");

            double now = 1000;
            var held = new List<string>();
            var d = new FakeDirect(() => now);
            d.Held += names => held.Add(string.Join("+", names));
            Check(d.Block() == null && !d.Live, "gyroscope read directly: nothing before the first message");
            var senses = new Senses();
            double turned = 0;
            byte[] block = null;
            int blocks = 0;
            Action<int, int> run = (ms, yaw) =>
            {
                for (int end = (int)now + ms; now < end; now++)
                {
                    if (now % 16 == 0) d.Take(Told(80, false, yaw > 0 ? 1 << 4 : 0, 0, (int)(yaw / .07 * .99), (int)(yaw / .07 * .141), 0, 8192, 0));
                    var pad = new Pad();
                    var m = d.Block();
                    if (m != block) { blocks++; block = m; }
                    senses.Read(now, ref pad, m, true);
                    turned += senses.Yaw / 1000;
                }
            };
            run(96, 0); run(992, 90); run(96, 0);
            Check(Math.Abs(turned - 90) < 2 && blocks > 200, "a quarter turn stays a quarter turn: " + turned.ToString("0.0") + " degrees in " + blocks + " steps");
            Check(string.Join(",", held) == "R4,", "rear button pressed and released");
            now += 500;
            Check(d.Block() == null && !d.Live, "no message any more: no movement either");

            // Which controllers, and when they are woken.
            var g7 = new PadInfo { Vid = Models.GameSir, Pid = 0x6700 };
            Check(DirectGyro.Fits(g7) && DirectGyro.Fits(new PadInfo { Vid = Models.GameSir, Pid = 0x090B }) && !DirectGyro.Fits(new PadInfo { Vid = Models.GameSir, Pid = 0x1010 }) && !DirectGyro.Fits(new PadInfo { Vid = Models.Microsoft, Pid = 0x6700 }) && !DirectGyro.Fits(null), "only the G7 Pro is concerned");
            d.Watch(g7, true);
            Check(d.Now == DirectGyro.Step.Off, "without the service: nothing starts");
            d.There = true;
            d.Watch(g7, false);
            Check(d.Now == DirectGyro.Step.Off && d.Wakes == 0, "not asked for: the controller is left alone");
            d.Watch(g7, true);
            Check(d.Now == DirectGyro.Step.Starting && d.Settling && d.Wakes == 0, "asked for: waits for the service first");
            d.Say(new byte[60]);
            Check(Until(() => d.Now == DirectGyro.Step.Waiting), "service there");
            d.Watch(g7, true); d.Watch(g7, true);
            Check(d.Wakes == 1, "controller woken once");
            d.Watch(null, true);
            Check(d.Now == DirectGyro.Step.Waiting, "it disconnects to change mode: still waiting");
            for (int i = 0; i < 5; i++) { now += 11000; d.Watch(g7, true); }
            Check(d.Wakes == 3 && d.Now == DirectGyro.Step.Silent && !d.Settling, "no answer after three attempts: it says so");
            now += 600000; d.Watch(g7, true);
            Check(d.Wakes == 3, "and leaves it alone");
            for (int i = 0; i < 15; i++) { now += 400; d.Watch(null, true); }
            d.Watch(g7, true);
            Check(d.Wakes == 4, "unplugged, then plugged back in: tries again");
            for (int i = 0; i < 5; i++) { now += 11000; d.Watch(new PadInfo { Vid = Models.GameSir, Pid = 0x090B }, true); }
            Check(d.Wakes == 4 && !d.Settling, "right mode but nothing comes: not waited for without end");
            var part = Told(64, false, 1 << 8, 0, 0, 0, 0, 8192, 0);
            d.Say(part.Take(25).ToArray()); d.Say(part.Skip(25).ToArray());
            Check(Until(() => d.Live && held.Last() == "L5") && d.Now == DirectGyro.Step.Live && d.Battery == 64, "message received in two pieces");
            now += 700; d.Watch(new PadInfo { Vid = Models.GameSir, Pid = 0x090B }, true);
            Check(d.Wakes == 4, "already in the right mode: not woken again");
            d.Watch(new PadInfo { Vid = Models.Sony, Pid = 0x0CE6 }, true);
            Check(d.Now == DirectGyro.Step.Off && held.Last() == "", "another controller is used: everything is let go");

            Check(Changes(true, 600) == 1, "Windows doesn't say at once which controller came back: woken once, and kept");
            Check(Changes(false, 600) == 3, "it never stays in the right mode: left alone after three attempts");
        }

        // The G7 Pro over so many seconds: gone for a moment at each change of mode, then named late by Windows.
        // It goes back to its usual mode soon after the tool stops listening. Returns how often it was woken.
        static int Changes(bool stays, int seconds)
        {
            double now = 0, changed = -1e9, heard = 0;
            bool xbox = false;
            int woken = 0;
            var d = new FakeDirect(() => now) { There = true };
            Func<bool> linked = () =>
            {
                try { d.Say(new byte[Telemetry.Length]); }
                catch (IOException) { } // the service has not opened again yet
                return d.Now != DirectGyro.Step.Starting;
            };
            for (; now < seconds * 1000; now += 400)
            {
                double since = now - changed;
                var pad = since < 3400 ? null : !xbox ? new PadInfo { Vid = Models.GameSir, Pid = 0x6700 }
                    : since < 6000 ? new PadInfo { Vid = Models.Microsoft, Pid = Models.AnyXboxOne } : new PadInfo { Vid = Models.GameSir, Pid = 0x090B };
                d.Watch(pad, true);
                if (d.Now == DirectGyro.Step.Starting) Until(linked);
                if (d.Now != DirectGyro.Step.Off) heard = now;
                if (xbox && stays && since > 2000 && d.Now != DirectGyro.Step.Off) d.Take(Told(80, false, 0, 0, 0, 0, 0, 8192, 0));
                if (d.Wakes > woken) { woken = d.Wakes; xbox = true; changed = now; }
                else if (xbox && since > 3400 && (!stays || now - heard > 1200)) { xbox = false; changed = now; }
            }
            d.Dispose();
            return woken;
        }

        static void MotionTests(string folder)
        {
            var work = Path.Combine(folder, "app");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            var path = Path.Combine(work, "config.json");
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Motion.Force = false;
            var pads = new FakePads();
            var outs = new List<FakeOut>();
            var services = new SafeServices(work) { Pads = pads, HidHide = new FakeHidHide(), CanHide = () => true, HasBus = () => true, FrontProcess = () => 1, ProcessName = id => "other", NewPad = kind => { var x = new FakeOut { Kind = kind }; outs.Add(x); return x; } };
            var w = OpenWindow(services);
            var root = (FrameworkElement)w.Content;
            WaitFor(() => w.StatusSummary.StartsWith("Stopped"));
            Click(Find<RadioButton>(root, "TabMotion"));
            Click(Find<Button>(root, "StartButton"));
            Check(WaitFor(() => outs.Count == 1 && !w.Busy), "started");
            pads.Present = false; WaitFor(() => w.StatusSummary.Contains("not found")); pads.Present = true;
            WaitFor(() => w.StatusSummary.StartsWith("Active"));
            GameSirMotion(w, root, w.MotionTab.Root, path, folder, pads, services, outs);
            pads.Present = false;
            WaitFor(() => w.StatusSummary.Contains("not found"));
            pads.Vid = Models.Sony; pads.Product = 0x0CE6; pads.Gyro = Moves(0, 0, 0, -.4, .9, 0); pads.Present = true;
            Check(WaitFor(() => w.MotionTab.Model.Kind == PadShape.PlayStation && w.MotionTab.Model.Shown.Z < -.1), "PS5 controller: PS5 model, leaning too");
            pads.Now = With(Btn.B, Btn.Down, Btn.LB);
            Shoot(w, Path.Combine(folder, "8-model-ps5.png"));
            w.Close();
        }

        static void GameSirDirect(MainWindow w, FrameworkElement root, FrameworkElement page, string path, string folder, FakePads pads, SafeServices services, List<FakeOut> outs)
        {
            Func<string, bool> seen = name => Find<FrameworkElement>(page, name).IsVisible;
            Func<string, string> text = name => Find<TextBlock>(page, name).Text;
            var direct = (FakeDirect)pads.Direct;
            var button = Find<Button>(page, "DirectOn");
            Check(WaitFor(() => seen("Direct")) && !seen("NoMotion") && !seen("TouchCard") && !seen("ModelCard") && !seen("RemoveService") && text("DirectText").Contains("permission"), "G7 Pro: the gyroscope can be turned on from the tool");
            Shoot(w, Path.Combine(folder, "7-direct-off.png"));
            direct.Answer = MouseSide.Cancelled; Click(button);
            Check(!button.IsEnabled && WaitFor(() => button.IsEnabled) && !w.Config.DirectGyro && w.ToastMessage == "", "permission refused in Windows: nothing changes");
            direct.Answer = 5; Click(button);
            Check(WaitFor(() => w.ToastMessage.Contains("error 5")) && !w.Config.DirectGyro, "problem told: " + w.ToastMessage);
            direct.Answer = 0; Click(button);
            Check(WaitFor(() => direct.Now != DirectGyro.Step.Off) && Config.Load(path).DirectGyro && WaitFor(() => text("DirectTitle").StartsWith("The controller is changing")), "turned on and saved");
            direct.Say(new byte[60]);
            Check(WaitFor(() => direct.Wakes == 1), "controller woken");
            pads.Product = 0x090B;
            double yaw = 0; int lean = 0, buttons = 0;
            var stop = false;
            var talk = new System.Threading.Thread(() =>
            {
                while (!stop) { direct.Say(Told(70, false, buttons, 0, (int)(yaw / .07 * .99), (int)(yaw / .07 * .141), (int)(-8192 * Math.Sin(lean * Math.PI / 180)), (int)(8192 * Math.Cos(lean * Math.PI / 180)), 0)); System.Threading.Thread.Sleep(15); }
            }) { IsBackground = true };
            talk.Start();
            Check(WaitFor(() => text("DirectTitle") == "Gyroscope received") && WaitFor(() => seen("ModelCard")) && !seen("Nexus") && Find<Button>(page, "DirectOn").Content as string == "Turn off", "movements received: the controller appears in three dimensions");
            Check(WaitFor(() => w.MotionTab.Model.Lit == 0 && w.MotionTab.Model.Kind == PadShape.Xbox && !w.MotionTab.Model.Shown.IsIdentity || w.MotionTab.Model.Shown.IsIdentity), "Xbox model");
            lean = 30;
            Check(WaitFor(() => text("GyroLive").Contains("leaning 30") && w.MotionTab.Model.Shown.Z < -.2), "it leans with the real one: " + text("GyroLive"));
            yaw = 90; Pump(300);
            Check(w.MotionTab.Model.Shown.Y > .05, "and turns with it");
            yaw = 0; lean = 0;
            buttons = 1 << 3 | 1 << 1;
            Check(WaitFor(() => w.Raw.Down.Contains("KEY:97") && w.Raw.Down.Contains("HID:SHARE")) && WaitFor(() => w.MotionTab.Model.Lit == 1), "L4 held: counts as its usual key, so the rules stay the same");
            buttons = 0;
            Check(WaitFor(() => w.Raw.Down.Count == 0) && WaitFor(() => Find<TextBlock>(root, "PadText").Text.EndsWith("70%"), 6000), "let go. Battery: " + Find<TextBlock>(root, "PadText").Text);
            Click(Find<Button>(page, "Recenter"));
            Check(WaitFor(() => Math.Abs(w.MotionTab.Model.Shown.Y) < .02), "brought back to the middle");
            Click(Find<RadioButton>(page, "GyroMouse"));
            services.Hands.X = 0; yaw = -90; Pump(400); yaw = 0;
            Check(seen("GyroRow") && seen("More") && services.Hands.X > 300, "as a mouse, with all its settings: " + services.Hands.X + " pixels");
            pads.Now = With(Btn.A, Btn.RB); pads.Now.LX = 25000; yaw = 60; Pump(250); yaw = 0;
            if (w.ToastMessage != "") Click(Find<Button>(root, "ToastClose"));
            WaitFor(() => w.ToastMessage == ""); Pump(300);
            Shoot(w, Path.Combine(folder, "7-direct-on.png"));
            pads.Now = new Pad();
            Click(Find<RadioButton>(page, "GyroGame"));
            stop = true; talk.Join();
            Click(Find<Button>(page, "DirectOn"));
            Check(WaitFor(() => direct.Now == DirectGyro.Step.Off && seen("RemoveService") && !seen("ModelCard")) && !Config.Load(path).DirectGyro, "turned off");
            pads.Product = 0x6700;
            Click(Find<Button>(page, "RemoveService"));
            Check(WaitFor(() => !direct.There && !seen("RemoveService")) && WaitFor(() => w.ToastMessage == "The service was removed"), "service removed");
            Click(Find<Button>(root, "ToastClose"));
            WaitFor(() => w.ToastMessage == "");
        }

        static void ServiceAlone()
        {
            if (GyroSetup.Installed) { report.Add("skip  the real service is installed"); return; }
            var clock = Stopwatch.StartNew();
            using (var service = new GyroService())
            {
                service.Begin();
                var frame = new byte[Telemetry.Length];
                using (var pipe = DirectGyro.Reach())
                {
                    int n = 0;
                    while (n < frame.Length) n += pipe.Read(frame, n, frame.Length - n);
                    Check(!Telemetry.Is(frame), "service: says that it is there when the controller is silent, after " + clock.ElapsedMilliseconds + " ms");
                }
                bool refused = false;
                System.Threading.Thread.Sleep(700);
                try { using (var pipe = new System.IO.Pipes.NamedPipeClientStream(".", GyroService.PipeName, System.IO.Pipes.PipeDirection.InOut)) pipe.Connect(1000); }
                catch (UnauthorizedAccessException) { refused = true; }
                Check(refused, "nobody can write to it");
                using (var pipe = DirectGyro.Reach()) Check(pipe.Read(frame, 0, frame.Length) > 0, "the tool opened again: connected again");
                clock.Restart();
                bool gone = false;
                while (!gone && clock.ElapsedMilliseconds < 14000)
                {
                    System.Threading.Thread.Sleep(500);
                    gone = !Directory.GetFiles(@"\\.\pipe\").Any(f => f.EndsWith(GyroService.PipeName));
                }
                Check(gone && clock.ElapsedMilliseconds > 9000, "the tool closed: stops by itself after " + clock.ElapsedMilliseconds / 1000 + " s");
            }
        }

        // The whole way with the real controller and the service, once visible and once hidden. The tool must be closed.
        static void RealGyro()
        {
            System.Threading.Mutex other;
            if (System.Threading.Mutex.TryOpenExisting("G7ProTurbo-single-instance", out other)) { other.Dispose(); throw new InvalidOperationException("Close the tool first."); }
            if (!GyroSetup.Installed) throw new InvalidOperationException("The service is not there: turn on the gyroscope in the tool once.");
            var exe = System.Reflection.Assembly.GetExecutingAssembly().Location;
            var journal = Path.Combine(Path.GetDirectoryName(exe), "hidhide-undo.txt");
            if (File.Exists(journal)) throw new InvalidOperationException("An old hidhide-undo.txt exists: open the tool first to show the controller again.");
            Func<string> state = () => HidHide.Run("--cloak-state").Trim() + " # " + HidHide.Run("--app-list").Trim() + " # " + HidHide.Run("--dev-list").Trim();
            var before = state();
            var clock = Stopwatch.StartNew();
            var hide = new HidHide(journal);
            using (var pads = new Pads())
                try
                {
                    Kept(pads, pads.Find, clock, "visible");
                    pads.Direct.Watch(null, false);
                    Check(WaitFor(clock, 12000, () => { var p = pads.Find(); return p != null && p.Pid == 0x6700; }), "turned off: back to its usual mode by itself");
                    var real = pads.Find();
                    hide.Hide(exe, real);
                    using (var host = new Host(new Profile(), pads, () => None, () => new VirtualPad()))
                    {
                        int reconnections = 0;
                        Kept(pads, () =>
                        {
                            if (host.Slot >= 0 && host.Current.IsVague) host.Recognise(pads.List());
                            if (host.Slot >= 0 && host.Reconnections != reconnections)
                            {
                                reconnections = host.Reconnections;
                                if (hide.CoversConnected(host.Current) == false) { report.Add("      hidden in this mode for the first time"); hide.Hide(exe, host.Current); }
                            }
                            return host.Slot >= 0 ? host.Current : null;
                        }, clock, "hidden");
                        var game = SeenByGame();
                        report.Add("      game: " + game);
                        Check(game.Contains("045E/028E") && !game.Contains("3537/") && !game.Contains("02FF"), "the game only sees the virtual controller");
                    }
                }
                finally { pads.Direct.Watch(null, false); hide.Restore(); }
            Check(state() == before, "HidHide settings back as before");
        }

        static bool WaitFor(Stopwatch clock, int ms, Func<bool> done)
        {
            for (long end = clock.ElapsedMilliseconds + ms; clock.ElapsedMilliseconds < end; System.Threading.Thread.Sleep(200)) if (done()) return true;
            return false;
        }

        static void Kept(Pads pads, Func<PadInfo> seen, Stopwatch clock, string how)
        {
            const int KeptMs = 12000;
            string last = null;
            bool live = false;
            int lost = 0;
            long start = clock.ElapsedMilliseconds, since = 0;
            var senses = new Senses();
            for (; clock.ElapsedMilliseconds - start < 35000 && !(live && clock.ElapsedMilliseconds - since > KeptMs); System.Threading.Thread.Sleep(100))
            {
                var pad = seen();
                pads.Direct.Watch(pad, true);
                var now = (pad == null ? "gone" : pad.Id) + ", " + pads.Direct.Now;
                if (now != last) report.Add("      " + clock.ElapsedMilliseconds + " ms: " + now);
                last = now;
                if (live && (pad == null || !pads.Direct.Live)) lost++;
                if (!live && pad != null && pads.Direct.Live) { live = true; since = clock.ElapsedMilliseconds; }
                var copy = new Pad();
                senses.Read(clock.Elapsed.TotalMilliseconds, ref copy, pads.Direct.Block(), true);
            }
            report.Add("      battery " + pads.Direct.Battery + "%, turning " + senses.Yaw.ToString("0.0") + ", leaning " + senses.LeanRight.ToString("0") + ", front " + senses.LeanUp.ToString("0"));
            Check(live && senses.HasMotion, how + ": movements received from the real controller");
            Check(live && lost == 0, how + ": it stays connected for " + KeptMs / 1000 + " seconds");
        }

        static bool Until(Func<bool> done)
        {
            var clock = Stopwatch.StartNew();
            while (!done()) { if (clock.ElapsedMilliseconds > 3000) return false; System.Threading.Thread.Sleep(5); }
            return true;
        }

        static void Models3D(string folder)
        {
            Ui.Start();
            var ways = new[] { new[] { 0, 0, 0 }, new[] { 50, 0, 0 }, new[] { -45, 0, 0 }, new[] { 0, 60, 0 }, new[] { 0, 0, 50 }, new[] { 120, 0, 0 } };
            foreach (PadShape kind in Enum.GetValues(typeof(PadShape)))
            {
                var clock = Stopwatch.StartNew();
                PadModel.Prepare(kind);
                report.Add("      body made in " + clock.ElapsedMilliseconds + " ms");
                clock.Restart();
                var all = new DrawingVisual();
                using (var dc = all.RenderOpen())
                    for (int i = 0; i < ways.Length; i++)
                    {
                        var model = new PadModel();
                        var box = new Border { Background = Ui.Brush("Surface"), Child = model };
                        box.Measure(new Size(620, 270)); box.Arrange(new Rect(0, 0, 620, 270));
                        var a = new Senses();
                        double now = 0;
                        var hold = new Attitude();
                        var pad = i == 1 ? With(Btn.A, Btn.LB, Btn.Up, Btn.R3) : new Pad();
                        if (i == 1) { pad.LX = 32767; pad.RT = 255; }
                        for (int k = 0; k <= 50; k++, now += 20)
                        {
                            double part = k == 0 ? 0 : 16.384;
                            var up = Below(hold);
                            var none = new Pad();
                            a.Read(now, ref none, MotionBlock.Make(k, now, ways[i][0] * part, ways[i][1] * part, ways[i][2] * part, up.X * 8192, up.Y * 8192, up.Z * 8192), true);
                            hold.Feed(now, a);
                            model.Show(now, a, pad, i == 1 ? new[] { "R4", "L5" } : None, kind == PadShape.PlayStation ? new[] { "L4", "R4" } : GamepadView.RearNames, kind, null);
                        }
                        box.UpdateLayout();
                        var picture = new RenderTargetBitmap(1240, 540, 192, 192, PixelFormats.Pbgra32);
                        picture.Render(box);
                        dc.DrawImage(picture, new Rect(i % 2 * 620, i / 2 * 270, 620, 270));
                        if (i == 0) report.Add("      made in " + clock.ElapsedMilliseconds + " ms");
                        if (i == 1) Check(model.Lit >= (kind >= PadShape.LeftJoyCon ? 3 : 5) && model.Kind == kind, "3D " + kind + ": pressed buttons light up, " + model.Lit);
                    }
                var sheet = new RenderTargetBitmap(1240, 810, 96, 96, PixelFormats.Pbgra32);
                sheet.Render(all);
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(sheet));
                using (var f = File.Create(Path.Combine(folder, "3d-" + kind + ".png"))) png.Save(f);
            }
        }
    }
}
