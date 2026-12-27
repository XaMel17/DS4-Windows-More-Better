using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Path = System.IO.Path;

namespace MoreBetter
{
    static partial class Tests
    {
        class FakeHands : IHands
        {
            readonly List<string> log = new List<string>();
            public int X, Y, Turned;
            public void Press(Btn key, bool down) { lock (log) log.Add((down ? "+" : "-") + Pc.Text(key)); }
            public void Write(char c) { lock (log) log.Add("'" + c); }
            public void Move(int x, int y) { lock (log) { X += x; Y += y; } }
            public void Wheel(int amount) { lock (log) Turned += amount; }
            public string At = "";
            public void Place(double x, double y) { lock (log) At = Math.Round(x, 2).ToString(System.Globalization.CultureInfo.InvariantCulture) + " " + Math.Round(y, 2).ToString(System.Globalization.CultureInfo.InvariantCulture); }
            public string Take() { lock (log) { var s = string.Join(" ", log); log.Clear(); return s; } }
        }

        // Types nothing, starts nothing, and leaves the start-up of Windows alone.
        class SafeServices : Services
        {
            public readonly FakeHands Hands = new FakeHands();
            public readonly List<string> Launched = new List<string>();
            public bool Opens;
            public string Program = "", Copied = "", Shown = "";
            public volatile int Guarded, HomeFilters;

            public readonly List<FakeEars> Ears = new List<FakeEars>();
            public readonly List<FakeMotors> Motors = new List<FakeMotors>();
            public volatile int Refusal;

            public SafeServices(string folder) : base(folder)
            {
                NewEars = (pad, unit, sides) => { var e = new FakeEars { Pad = pad, Sides = sides }; Ears.Add(e); return e; };
                NewHands = () => Hands;
                NewKeyEars = (keys, raw) => new SilentKeys();
                NewHomeKeys = () => { HomeFilters++; return new SilentKeys(); };
                NewSound = () => new FakeSound();
                Rivals = () => new List<string>();
                Browse = address => Shown = address;
                PhonesMayEnter = () => false;
                LetPhonesIn = () => MoreBetter.MouseSide.Cancelled;
                PhoneDoor = System.Net.IPAddress.Loopback;
                PhoneAddresses = () => new List<string>();
                NewMotors = () => { var m = new FakeMotors { Problem = Refusal }; lock (Motors) Motors.Add(m); return m; };
                Board.TryGet = () => Copied;
                Board.TrySet = text => { Copied = text; return true; };
                Board.Holder = () => "";
                Covered = x => false;
                Viiper = new FakeViiper();
                GameScreen = () => new System.Drawing.Rectangle(-20000, 0, 1920, 1080);
                Alone = true;
                AskProgram = w => Program;
                Launch = (path, once) => Launched.Add(path + (once ? " once" : ""));
                WithWindows = () => Opens;
                SetWithWindows = on => Opens = on;
                NewServer = () => new MotionServer(0);
                Guard = f => Guarded++;
                MouseSide = Side;
                Replug = units => MoreBetter.MouseSide.Cancelled;
                CableInterval = unit => 0;
                Speed = Quick;
                Updater = Page;
                Librarian = Shelf;
                Nearby = Air;
            }

            public readonly FakeUpdater Page = new FakeUpdater();
            public readonly FakeLibrarian Shelf = new FakeLibrarian();
            public readonly FakeNearby Air = new FakeNearby();
            public readonly FakeSpeed Quick = new FakeSpeed();

            public readonly FakeSide Side = new FakeSide();
        }

        // The keyboard of the person who is there is not listened to.
        class SilentKeys : IDisposable { public void Dispose() { } }

        // And no driver for the USB ports.
        class FakeSpeed : UsbSpeed
        {
            public volatile string On, Blocked;
            public volatile int Answer, Turns;
            public Exception Breaks;
            public bool Works = true;
            public List<string> Guards = new List<string>();
            public override bool Possible { get { return Works; } }
            public override bool IsOn(string device) { return On == device; }
            public override List<string> Stuck() { var b = Blocked; return b == null ? new List<string>() : new List<string> { b }; }
            public override List<string> AntiCheats() { return Guards; }
            public override int Turn(string device, bool on)
            {
                Turns++;
                Thread.Sleep(300);
                if (Breaks != null) throw Breaks;
                if (Answer == 0) { On = on ? device : null; if (!on && Blocked == device) Blocked = null; }
                return Answer;
            }
        }

        // And no Bluetooth.
        class FakeNearby : Nearby
        {
            public bool On = true;
            public int Starts, Stops;
            public string Quiet;
            public override string Absent { get { return Quiet; } }
            public override bool Available { get { return On; } }
            public override void Start() { Starts++; }
            public override void Stop() { Stops++; }
            public void Tell(string name, LinkStep step) { Say(name, step); }
        }

        // Nothing is asked to GitHub during the tests.
        class FakeUpdater : Updater
        {
            public Release Answer;
            public bool Fails;
            public int Asked, Installed, Restarted, Undone;
            public bool Blocked;
            public override Release Ask() { Asked++; if (Fails) throw new System.Net.WebException("no network"); return Answer; }
            public override void Install(Release r, string exe, Action<double> progress) { progress(.5); if (Fails) throw new IOException("disk"); Installed++; }
            public bool Resumed;
            public override void Restart(string exe, bool running) { Resumed = running; if (Blocked) throw new System.ComponentModel.Win32Exception(5); Restarted++; }
            public override void Undo(string exe) { Undone++; }
        }

        class FakeSide : MouseSide
        {
            public volatile bool Mine;
            public int Answer;
            bool there;
            public override bool Found { get { return there; } }
            public override bool Kept { get { return there && Mine; } }
            public override void Watch(PadInfo pad) { there = pad != null && pad.IsGameSir; }
            public override int Change(bool keep) { Thread.Sleep(50); if (Answer == 0) Mine = keep; return Answer; }
            public void Turn(int x, int y) { Say(x, y); }
            public void Click(params string[] buttons) { Say(buttons); }
            public override void Dispose() { }
        }

        // With the mouse of the real G7 Pro, which only says how it writes its messages.
        static void Gyroscope(RawInput raw)
        {
            var pad = new PadInfo { Vid = Models.GameSir, Pid = 0x6700 };
            var path = new MouseSide().Find(pad);
            var id = path == null ? "" : Hid.DeviceOf(path);
            Check(id.StartsWith(@"HID\VID_3537&PID_6700&MI_01&COL03", StringComparison.OrdinalIgnoreCase), "mouse of the controller found");
            bool windows = MouseSide.OwnedByWindows(id);
            Check(MouseSide.Offer(id, true) != null && MouseSide.Offer(id, false) != null, "Windows has both drivers for it: " + MouseSide.Offer(id, true) + " / " + MouseSide.Offer(id, false) + (windows ? ", used by Windows" : ", kept for the tool"));
            using (var h = Hid.Open(path, 0))
            using (var report = new MouseReport(h))
            {
                int x, y;
                HashSet<string> buttons;
                report.Read(new byte[] { 9, 0x0A, 0xFE, 0xFF, 0x2C, 0x01, 0, 0 }, out x, out y, out buttons);
                Check(report.Length == 8 && x == -2 && y == 300 && buttons.SetEquals(new[] { "MOUSE:2", "MOUSE:4" }), "its messages are understood: " + x + ", " + y + ", " + string.Join(" ", buttons));
            }
            if (!windows) return;
            int turned = 0, lifted = 0;
            raw.Moved += (x, y, slot) => { turned += x; lifted += y; };
            raw.Process(Message(0, FindRaw("VID_3537&PID_6700&MI_01&COL03", 0, true), MouseMove(-12, 7)));
            raw.Process(Message(0, FindRaw("VID_3537", 0, false), MouseMove(500, 500)));
            Check(turned == -12 && lifted == 7, "its movements are told apart from those of the other mice");
        }

        static byte[] MouseMove(int x, int y)
        {
            var b = new byte[24];
            BitConverter.GetBytes(x).CopyTo(b, 12);
            BitConverter.GetBytes(y).CopyTo(b, 16);
            return b;
        }

        static void MouseGyroLogic()
        {
            double now = 0;
            var from = new MouseGyro(() => now);
            Check(from.Block() == null && !from.Received, "gyroscope sent as a mouse: nothing before the first movement");
            var senses = new Senses(); var aim = new Aim();
            var mouse = new Profile { Gyro = new GyroSettings { Use = GyroUse.Mouse, Still = 0 } };
            double x = 0, y = 0, speed = 0;
            Action<int, int, int> turn = (ms, dx, dy) =>
            {
                for (int end = (int)now + ms; now < end; now++)
                {
                    if (now % 4 == 0 && (dx | dy) != 0) from.Add(dx, dy, false);
                    var pad = new Pad(); var o = new Pad();
                    senses.Read(now, ref pad, from.Block(), true);
                    aim.Tick(now, senses, pad, mouse, ref o);
                    x += aim.X; y += aim.Y;
                    speed = -senses.Yaw;
                }
            };
            turn(1000, 8, -4);
            Check(Math.Abs(speed - 100) < 2 && senses.HasMotion && senses.LeanRight == 0, "turning right at 100 degrees per second: " + Math.Round(speed));
            turn(200, 0, 0);
            Check(Math.Abs(x - 2500) < 50 && Math.Abs(y + 1250) < 30 && speed == 0, "nothing lost on the way: " + Math.Round(x) + ", " + Math.Round(y));
            var last = from.Block(); now += 500;
            Check(from.Block() == last && BitConverter.ToInt16(last, 14) == 0 && (last[34] & 0x80) != 0, "still controller: nothing new to send");
            x = 0; mouse.Gyro.Still = 1;
            for (int i = 0; i < 100; i++) turn(40, 4, 0);
            Check(x > 1500, "a slow and steady turn isn't taken for a mistake of the gyroscope: " + Math.Round(x));
            aim.MouseMoves = true; x = 0; turn(400, 8, 0);
            Check(x == 0, "the controller already moves the mouse: not moved twice");
            from.StartMeasure(); from.Add(20, 0, true);
            Check(!from.Measure() && from.Scale == MouseGyro.UsualScale, "too small a movement isn't a quarter turn");
            from.StartMeasure(); for (int i = 0; i < 90; i++) from.Add(-31, 2, true);
            Check(from.Measure() && from.Scale == 31 && from.MovesPointer, "quarter turn measured, to either side");
            from.Forget();
            Check(from.Block() == null, "forgotten with the controller");
            Check(Config.Parse("{\"GyroScale\":31}").GyroScale == 31 && Config.Parse("{\"GyroScale\":-5}").GyroScale == 0, "speed of the controller remembered");
            Check(MouseSide.Set(@"HID\VID_046D&PID_C08B&MI_00\7&1&0&0000", true) == MouseSide.NotOurs && MouseSide.Set(@"HID\VID_3537&PID_0001\none", true) == MouseSide.NotOurs, "the driver of another mouse is never touched");

            var raw = new RawInput(); var pressed = new List<string>();
            raw.Pressed += (s, slot) => pressed.Add(s);
            raw.Hold(RawInput.KeptMouse, new[] { "MOUSE:4" }); raw.Hold(RawInput.KeptMouse, new[] { "MOUSE:4", "MOUSE:1" });
            Check(raw.Down.Count == 2 && pressed.SequenceEqual(new[] { "MOUSE:4", "MOUSE:1" }), "buttons of the kept mouse seen like the others");
            raw.Hold(RawInput.KeptMouse, new string[0]);
            Check(raw.Down.Count == 0, "and released");
        }

        static int Percent(double v) { return (int)Math.Round(v * 327.67); }

        static void SimpleRecoil()
        {
            var fire = new Pad { RT = 255 };
            var rule = new Rule { Source = "PAD:RT", Mode = RuleMode.Recoil, Recoil = "0/20:300", GameDead = 15 };
            var e = new Engine(new[] { rule });
            e.Tick(0, new Pad(), None);
            Check(e.Tick(1, fire, None).RY == -Percent(15 + .85 * 20), "recoil: the dead zone of the game is made up for");
            var o = e.Tick(2, new Pad { RT = 255, RY = 32767 }, None);
            Check(Math.Abs(o.RY - Percent(15 + .85 * 80)) <= 1, "aiming up all the way: exactly 20% is taken away");
            o = e.Tick(3, new Pad { RT = 255, RX = 3000 }, None);
            Check(o.RX == 0 && o.RY == -Percent(32), "a trembling the game ignores stays ignored");
            rule.GameDead = 0; rule.Recoil = "0/20:100, 10/40:100"; rule.Power = 150;
            e = new Engine(new[] { rule });
            e.Tick(0, new Pad(), None); e.Tick(1, fire, None);
            o = e.Tick(150, fire, None);
            Check(o.RY == -Percent(60) && o.RX == Percent(15), "strength: every step follows");
            Check(Config.Parse("{\"Profiles\":[{\"Rules\":[{\"Source\":\"PAD:RT\",\"Mode\":4,\"Recoil\":\"0/20:300\"}]}]}").Profile.Rules[0].GameDead == 0, "older recoil rules act as before");

            rule = new Rule { Source = "PAD:RT", Mode = RuleMode.Recoil, Recoil = "0/20:300", Live = true };
            var up = new Pad { RT = 255 }; up.Set(Btn.Up, true);
            e = new Engine(new[] { rule });
            Check(e.Tick(0, With(Btn.Up), None).IsDown(Btn.Up) && e.Notches.Count == 0, "D-pad left alone while not shooting");
            e.Tick(1, new Pad(), None); e.Tick(2, fire, None);
            o = e.Tick(3, up, None);
            Check(o.RY == -Percent(22) && !o.IsDown(Btn.Up) && e.Notches.Count == 1 && e.Notches[0].Value == 1, "D-pad up while shooting: stronger at once, the game doesn't get the D-pad");
            e.Tick(4, up, None);
            Check(e.Notches.Count == 0 && !e.Tick(5, With(Btn.Up), None).IsDown(Btn.Up) && !e.Tick(6, new Pad(), None).IsDown(Btn.Up) && e.Tick(7, With(Btn.Up), None).IsDown(Btn.Up), "one step per press, and the D-pad comes back once released");
            rule.Adjust(1);
            Check(rule.Recoil == "0/22:300" && rule.Power == 100, "the rule keeps the new strength");
            rule.Recoil = "0/20:100, 0/40:100"; rule.Adjust(-3);
            Check(rule.Power == 85 && rule.Recoil == "0/20:100, 0/40:100", "several steps keep their proportions");
        }

        static void SpecialActions()
        {
            Func<string, string, string, Rule> act = (from, what, with) => new Rule { Source = from, Mode = RuleMode.Action, Action = what, Argument = with };
            Check(act("PAD:A", "", "").Validate() != null && act("PAD:A", "format", "").Validate() != null && act("PAD:A", Act.Hold, "").Validate() != null && act("PAD:A", Act.Run, "").Validate() != null && act("PAD:A", Act.Next, "").Validate() == null, "incomplete special actions refused");
            var rule = act("PAD:View", Act.Next, "");
            var e = new Engine(new[] { rule });
            Check(!e.Tick(0, With(Btn.View), None).IsDown(Btn.View) && e.Started.Single() == rule, "special action asked once, the game doesn't get the button");
            e.Tick(1, With(Btn.View), None);
            bool quiet = e.Started.Count == 0 && e.Ended.Count == 0;
            e.Tick(2, new Pad(), None);
            Check(quiet && e.Ended.Single() == rule, "and its end is noticed");
            e.Tick(3, With(Btn.View), None);
            var next = new Engine(new[] { act("PAD:View", Act.Next, "") }, e);
            next.Tick(4, With(Btn.View), None);
            quiet = next.Started.Count == 0;
            next.Tick(5, new Pad(), None); next.Tick(6, With(Btn.View), None);
            Check(quiet && next.Started.Count == 1, "same button in the next profile: waits for a new press");

            var aim = new Profile { Name = "Aim", Rules = { new Rule { Source = "PAD:A", Target = "Y", Mode = RuleMode.Remap } }, RightStick = new StickSettings { Max = 50 } };
            var main = new Profile { Rules = { act("PAD:LB", Act.Hold, "Aim"), new Rule { Source = "PAD:A", Target = "X", Mode = RuleMode.Remap }, act("PAD:R3", Act.Gyro, "") } };
            var pads = new FakePads();
            FakeOut made = null;
            var hands = new FakeHands();
            var asked = new List<string>();
            using (var host = new Host(main, pads, () => None, () => made = new FakeOut(), false, hands, new[] { main, aim }))
            {
                host.Asked += r => { lock (asked) asked.Add(r.Action); };
                pads.Now = With(Btn.A); Thread.Sleep(60);
                Check(made.Last.IsDown(Btn.X), "profile while held: the usual one first");
                pads.Now = new Pad { RX = 32767 }; pads.Now.Set(Btn.LB, true); pads.Now.Set(Btn.A, true); Thread.Sleep(80);
                Check(made.Last.IsDown(Btn.Y) && !made.Last.IsDown(Btn.X) && Math.Abs(made.Last.RX - 16384) < 200 && host.Layer == aim, "held: rules and settings of the other profile");
                pads.Now = With(Btn.A); Thread.Sleep(60);
                Check(made.Last.IsDown(Btn.X) && host.Layer == null, "released: back at once");
                pads.Now = With(Btn.R3); Thread.Sleep(40); pads.Now = new Pad(); Thread.Sleep(40);
                lock (asked) Check(host.GyroOff && asked.SequenceEqual(new[] { "hold", "gyro" }), "gyroscope turned off by a button: " + string.Join(" ", asked));

                main.MaxOut(made, pads);
                main.EndVibration = false;
                host.SetProfile(new Profile { Rules = { new Rule { Source = "PAD:A", Target = "K162+K67", Mode = RuleMode.Remap } } });
                hands.Take();
                pads.Now = With(Btn.A); Thread.Sleep(60);
                Check(hands.Take() == "+K162 +K67" && !made.Last.IsDown(Btn.A), "a button types Ctrl + C");
                host.Muted = true; Thread.Sleep(40);
                Check(hands.Take() == "-K67 -K162", "keys released while a rule is edited");
                pads.Now = new Pad(); host.Muted = false; Thread.Sleep(40);
                pads.Now = With(Btn.A); Thread.Sleep(40);
                hands.Take();
            }
            Check(hands.Take() == "-K67 -K162", "and when the tool stops");

            var text = "{\"Name\":\"X\",\"Program\":\"C:\\\\bad.exe\",\"Rules\":[{\"Source\":\"PAD:A\",\"Mode\":5,\"Action\":\"run\",\"Argument\":\"C:\\\\bad.exe\"},{\"Source\":\"PAD:B\",\"Mode\":5,\"Action\":\"next\"}]}";
            var shared = Config.Import(text).Single();
            Check(shared.Program == "" && !shared.Rules[0].Enabled && shared.Rules[1].Enabled, "a profile received from someone can't start a program by itself");
        }

        static void MaxOut(this Profile p, FakeOut game, FakePads pads)
        {
            p.Vibration = 200; p.SwapMotors = true;
            game.Shake(100);
            bool louder = pads.ShakeNow == 200 + 256 * 200;
            p.Vibration = 100; p.SwapMotors = false; p.EndVibration = true;
            game.Shake(90);
            Thread.Sleep(300);
            bool kept = pads.ShakeNow == 90 + 256 * 90;
            Thread.Sleep(3000);
            Check(louder && kept && pads.ShakeNow == 0, "vibration doubled, and one that never ends is cut");
        }

        static void Keyboard()
        {
            Btn b;
            Check(Pc.TryParse("K65", out b) && b == Pc.Key(65) && Pc.TryParse("M1", out b) && b == Pc.LeftClick && !Pc.TryParse("K0", out b) && !Pc.TryParse("K999", out b) && !Pc.TryParse("M40", out b) && !Pc.TryParse("K", out b), "keys and mouse buttons read from the settings");
            Check(MacroText.Format(MacroText.Parse("K162+K67:50, -:30, A+M1:80")) == "K162+K67:50, -:30, A+M1:80", "macro mixing keys and buttons");
            Check(MacroText.Join(Pc.Sort(new[] { Pc.Key(67), Pc.Key(162), Btn.A })) == "A+K162+K67", "Ctrl before C");
            L.Use(L.English);
            Check(Pc.Name(Pc.Key(0x70)) == "F1" && Pc.Name(Pc.Key(0x20)) == "Space" && Pc.Name(Pc.Key(0x61)) == "Numpad 1" && Pc.Name(Pc.LeftClick) == "Left click" && Enumerable.Range(1, 254).All(v => Pc.Name(Pc.Key(v)).Length > 0), "every key has a name");
            Check(new Rule { Source = "PAD:A", Target = "TouchLeft" }.Validate() != null && new Rule { Source = "PAD:TouchLeft", Target = "A" }.Validate() == null && new Rule { Source = "PAD:A", Mode = RuleMode.Macro, Macro = "Mute:50" }.Validate() != null, "buttons a game doesn't know can only trigger");

            var log = new FakeHands();
            var hands = new Hands(log);
            hands.Show(0, new[] { Pc.WheelUp }, 0, 0, 0);
            for (int t = 1; t <= 600; t++) hands.Show(t, new[] { Pc.WheelUp }, 0, 0, 0);
            Check(log.Turned == 120 * 4 && log.Take() == "", "wheel held: one notch, a wait, then more: " + log.Turned / 120);
            hands.Show(601, new Btn[0], .4, 0, 0); hands.Show(602, new Btn[0], .4, 0, 0);
            bool none = log.X == 0;
            hands.Show(603, new Btn[0], .4, -2.5, 0);
            Check(none && log.X == 1 && log.Y == -2, "slow mouse movements add up");
            for (int t = 604; t < 704; t++) hands.Show(t, new[] { Pc.MoveRight }, 0, 0, 0);
            Check(log.X > 80 && log.X < 100, "a button moving the mouse: " + log.X + " pixels in 0.1 s");
            new Hands(null).Show(0, new[] { Pc.LeftClick }, 5, 5, 5);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint kind);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);

        // Windows must find the same key again from its place on the keyboard.
        static void KeyPlaces()
        {
            var wrong = new List<string>();
            int count = 0, signs = 0;
            for (int vk = 8; vk <= 0xE2; vk++)
            {
                bool extended;
                int scan = WindowsHands.PlaceOf(vk, out extended);
                if (scan == 0) continue;
                count++;
                if (vk >= 0xBA) signs++;
                int back = (int)MapVirtualKey((uint)(scan | (extended ? 0xE000 : 0)), 3);
                bool same = back == vk || vk >= 0x10 && vk <= 0x12 && back == 0xA0 + 2 * (vk - 0x10) || vk >= 0x60 && vk <= 0x6E || vk == 0x0C || vk == 0x03;
                if (!same) wrong.Add(vk.ToString("X2") + ">" + back.ToString("X2"));
            }
            Check(count > 100 && signs > 9 && wrong.Count == 0, count + " keys found again from their place " + string.Join(" ", wrong));
        }

        static void RealHands()
        {
            var hands = new WindowsHands();
            var key = Pc.Key(0x87);
            hands.Press(key, true); Thread.Sleep(30);
            bool down = GetAsyncKeyState(0x87) < 0;
            hands.Press(key, false); Thread.Sleep(30);
            Check(down && GetAsyncKeyState(0x87) >= 0, "F24 pressed then released");
            var before = System.Windows.Forms.Cursor.Position;
            hands.Move(6, 4); Thread.Sleep(30);
            var after = System.Windows.Forms.Cursor.Position;
            hands.Move(-6, -4); Thread.Sleep(30);
            Check(after != before, "mouse moved from " + before + " to " + after + ", and back to " + System.Windows.Forms.Cursor.Position);
        }

        // Degrees per second, then G, then fingers as { x, y } or null.
        static byte[] Moves(double pitch, double yaw, double roll, double gx, double gy, double gz, int[] first = null, int[] second = null)
        {
            var m = new byte[63];
            var values = new[] { pitch * 16.384, yaw * 16.384, roll * 16.384, gx * 8192, gy * 8192, gz * 8192 };
            for (int i = 0; i < 6; i++) BitConverter.GetBytes((short)Math.Round(values[i])).CopyTo(m, 12 + 2 * i);
            for (int i = 0; i < 2; i++)
            {
                var f = i == 0 ? first : second;
                int at = 34 + 4 * i;
                m[at] = (byte)(f == null ? 0x80 : i + 1);
                if (f == null) continue;
                m[at + 1] = (byte)f[0]; m[at + 2] = (byte)(f[0] >> 8 | (f[1] & 15) << 4); m[at + 3] = (byte)(f[1] >> 4);
            }
            return m;
        }

        static void MotionLogic()
        {
            var s = new Senses();
            var pad = new Pad { LT = 255, LX = 32000 };
            s.Read(0, ref pad, null);
            Check(pad.IsDown(Btn.LTFull) && !pad.IsDown(Btn.RTFull) && pad.IsDown(Btn.LRing) && !pad.IsDown(Btn.RRing) && !s.HasMotion, "trigger fully pressed and stick at the edge, on any controller");

            Func<double, byte[], Pad> read = (t, m) => { var p = new Pad(); s.Read(t, ref p, m); return p; };
            for (int t = 0; t <= 1100; t += 4) read(t, Moves(.7, -1.2, .3, 0, 1, 0));
            read(1104, Moves(10.7, -1.2, .3, 0, 1, 0));
            Check(s.HasMotion && Math.Abs(s.Pitch - 10) < .1 && Math.Abs(s.Yaw) < .1 && Math.Abs(s.LeanRight) < .1, "gyroscope: its error at rest is learnt by itself");
            double half = Math.Sin(Math.PI / 6), rest = Math.Cos(Math.PI / 6);
            Check(read(1200, Moves(0, 0, 0, -half, rest, 0)).IsDown(Btn.TiltRight) && Math.Abs(s.LeanRight - 30) < .5 && read(1204, Moves(0, 0, 0, -.38, .925, 0)).IsDown(Btn.TiltRight) && !read(1208, Moves(0, 0, 0, 0, 1, 0)).IsDown(Btn.TiltRight) && read(1212, Moves(0, 0, 0, 0, rest, -half)).IsDown(Btn.TiltUp), "tilting to the right and up, without flicker");

            double from = 2000;
            Func<int, int, int, int, Btn> swipe = (x, y, toX, toY) =>
            {
                from += 1000;
                read(from, Moves(0, 0, 0, 0, 1, 0)); read(from + 100, Moves(0, 0, 0, 0, 1, 0, new[] { x, y })); read(from + 200, Moves(0, 0, 0, 0, 1, 0, new[] { toX, toY }));
                var p = read(from + 210, Moves(0, 0, 0, 0, 1, 0));
                var found = new[] { Btn.SwipeUp, Btn.SwipeDown, Btn.SwipeLeft, Btn.SwipeRight }.Where(p.IsDown).ToList();
                bool ends = !read(from + 400, Moves(0, 0, 0, 0, 1, 0)).IsDown(Btn.SwipeRight);
                return found.Count == 1 && ends ? found[0] : Btn.A;
            };
            Check(swipe(300, 400, 1200, 450) == Btn.SwipeRight && swipe(1200, 400, 300, 450) == Btn.SwipeLeft && swipe(900, 100, 950, 700) == Btn.SwipeDown && swipe(900, 800, 950, 200) == Btn.SwipeUp && swipe(900, 400, 1000, 420) == Btn.A, "swipes in four directions");
            Func<int[], int[], Btn> zone = (a, b) => { var p = With(Btn.Touchpad); s.Read(9000, ref p, Moves(0, 0, 0, 0, 1, 0, a, b)); return new[] { Btn.TouchLeft, Btn.TouchRight, Btn.TouchTop, Btn.TouchTwo }.Single(p.IsDown); };
            Check(zone(new[] { 300, 600 }, null) == Btn.TouchLeft && zone(new[] { 1500, 600 }, null) == Btn.TouchRight && zone(new[] { 900, 100 }, null) == Btn.TouchTop && zone(new[] { 300, 600 }, new[] { 1500, 600 }) == Btn.TouchTwo, "touchpad: left, right, top, two fingers");
            var e = new Engine(new[] { new Rule { Source = "PAD:TouchLeft", Target = "View", Mode = RuleMode.Remap } });
            var o = e.Tick(0, With(Btn.Touchpad, Btn.TouchLeft), None);
            Check(o.IsDown(Btn.View) && !o.IsDown(Btn.Touchpad), "part of the touchpad used by a rule: the click itself isn't sent");

            // Turning right at 90 degrees per second for a second.
            Func<Profile, Pad, double, double, KeyValuePair<Aim, Pad>> turn = (p, held, yaw, pitch) =>
            {
                var senses = new Senses(); var a = new Aim(); var result = new Pad(); double x = 0, y = 0;
                for (int t = 0; t <= 1000; t += 4) { var q = held; senses.Read(t, ref q, Moves(pitch, yaw, 0, 0, 1, 0)); result = held; a.Tick(t, senses, held, p, ref result); x += a.X; y += a.Y; }
                a.X = x; a.Y = y;
                return new KeyValuePair<Aim, Pad>(a, result);
            };
            var mouse = new Profile { Gyro = new GyroSettings { Use = GyroUse.Mouse, Still = 0 } };
            var got = turn(mouse, new Pad(), -90, 45).Key;
            Check(Math.Abs(got.X - 2250) < 30 && Math.Abs(got.Y + 1125) < 20, "gyroscope to mouse: " + Math.Round(got.X) + ", " + Math.Round(got.Y));
            mouse.Gyro.When = GyroWhen.Held;
            Check(turn(mouse, new Pad(), -90, 0).Key.X == 0 && turn(mouse, new Pad { LT = 255 }, -90, 0).Key.X > 2000, "only while the chosen button is held");
            var stick = turn(new Profile { Gyro = new GyroSettings { Use = GyroUse.Stick, Still = 0, First = 10 } }, new Pad { RX = 1000 }, -90, 0).Value;
            Check(Math.Abs(stick.RX - 1000 - Percent(55)) < 40 && stick.RY == 0, "gyroscope to the right stick, on top of the thumb");
            var wheel = new Senses(); var none = new Pad();
            wheel.Read(0, ref none, Moves(0, 0, 0, -half, rest, 0));
            var car = new Pad(); new Aim().Tick(0, wheel, none, new Profile { Gyro = new GyroSettings { Use = GyroUse.Wheel, Angle = 60 } }, ref car);
            Check(Math.Abs(car.LX - 16384) < 100, "controller held like a steering wheel");

            var touchpad = new Profile { Touch = new TouchSettings { Use = TouchUse.Mouse } };
            var hand = new Senses(); var finger = new Aim();
            Func<double, int[], int[], bool, Aim> slide = (t, a, b, click) => { var p = click ? With(Btn.Touchpad) : new Pad(); hand.Read(t, ref p, Moves(0, 0, 0, 0, 1, 0, a, b)); finger.Tick(t, hand, p, touchpad, ref p); return finger; };
            slide(0, null, null, false); slide(10, new[] { 500, 500 }, null, false);
            Check(slide(20, new[] { 540, 490 }, null, false).X == 40 && finger.Y == -10, "touchpad to mouse");
            slide(300, null, null, false);
            Check(finger.Clicks.Count == 0 && slide(310, new[] { 500, 500 }, null, false).X == 0 && slide(380, null, null, false).Clicks.Contains(Pc.LeftClick) && slide(500, null, null, false).Clicks.Count == 0, "tap: a short left click, and no jump");
            slide(600, new[] { 500, 500 }, new[] { 900, 500 }, false);
            Check(slide(610, new[] { 500, 425 }, new[] { 900, 425 }, false).Wheel == 1 && finger.X == 0 && slide(620, new[] { 500, 425 }, new[] { 900, 425 }, true).Clicks.Contains(Pc.RightClick), "two fingers: scrolling, and right click");
            var raw = Moves(5, 6, 7, 0, 1, 0, new[] { 500, 500 });
            var clean = finger.ForGame(raw, new Profile { Gyro = mouse.Gyro, Touch = touchpad.Touch });
            Check(clean != raw && clean.Skip(12).Take(6).All(v => v == 0) && (clean[34] & 0x80) != 0 && (raw[34] & 0x80) == 0 && finger.ForGame(raw, new Profile()) == raw, "what is used here doesn't reach the game a second time");
        }

        static void MoreSettings()
        {
            Func<StickSettings, double, double, Point> at = (set, a, b) => { short x = (short)Percent(a), y = (short)Percent(b); set.Apply(ref x, ref y); return new Point(Math.Round(x / 327.67), Math.Round(y / 327.67)); };
            Check(at(new StickSettings { Max = 50 }, 100, 0) == new Point(50, 0) && at(new StickSettings { Turn = 30 }, 0, 100) == new Point(50, 87) && at(new StickSettings { Square = true }, 71, 71) == new Point(100, 100) && at(new StickSettings { Square = true }, 60, 0) == new Point(60, 0), "highest value, rotation and corners");
            Check(at(new StickSettings { Cross = true, DeadZone = 10 }, 100, 8) == new Point(100, 0) && at(new StickSettings { CentreX = 10 }, 10, 0) == new Point(0, 0) && at(new StickSettings { CentreX = 10 }, 100, 0) == new Point(100, 0) && at(new StickSettings { CentreX = 10 }, -100, 0) == new Point(-100, 0), "straight lines and corrected centre");

            var shaper = new Shaper();
            var p = new Profile { LeftStick = new StickSettings { Steady = 5 }, RightStick = new StickSettings { Snap = true } };
            shaper.Shape(new Pad { LX = 10000 }, p, 0);
            Check(shaper.Shape(new Pad { LX = 10900 }, p, 1).LX == 10000 && shaper.Shape(new Pad { LX = 13000 }, p, 2).LX == 13000 && shaper.Shape(new Pad(), p, 3).LX == 0, "trembling ignored, real movements kept");
            shaper.Shape(new Pad { RX = 32000 }, p, 100);
            Check(shaper.Shape(new Pad { RX = -5000 }, p, 120).RX == 0 && shaper.Shape(new Pad { RX = -5000 }, p, 300).RX == -5000, "rebound removed, but not a wanted movement");

            p = new Profile { RightStick = new StickSettings { Use = StickUse.Mouse }, LeftStick = new StickSettings { Use = StickUse.Keys } };
            shaper = new Shaper();
            shaper.Shape(new Pad(), p, 0);
            var o = shaper.Shape(new Pad { RX = 32767, LY = 32767, LX = -20000 }, p, 10);
            Check(o.SameAs(new Pad()) && Math.Abs(shaper.RightMotion.X - 14) < .1 && shaper.LeftMotion.Keys.Count == 2, "right stick as a mouse, left stick as keys");
            p.LeftStick.Use = StickUse.Arrows; shaper.Shape(new Pad { LY = 32767 }, p, 20);
            Check(shaper.LeftMotion.Keys.Single() == Pc.Key(0x26), "or as arrows");
            p.RightStick = new StickSettings { Use = StickUse.Flick, FlickTurn = 4000 };
            double turned = 0;
            for (int t = 30; t < 600; t++) { shaper.Shape(new Pad { RX = 32767 }, p, t); turned += shaper.RightMotion.X; }
            double quarter = turned;
            for (int t = 600; t < 1200; t++) { shaper.Shape(new Pad { RY = -32767 }, p, t); turned += shaper.RightMotion.X; }
            Check(Math.Abs(quarter - 1000) < 2 && Math.Abs(turned - 2000) < 2, "flick stick: a quarter turn, then half a turn");

            bool on = false;
            var trigger = new TriggerSettings { First = 20, Max = 60 };
            Check(trigger.Apply(0, ref on) == 0 && trigger.Apply(1, ref on) == 51 && trigger.Apply(255, ref on) == 153 && new TriggerSettings { Curve = 100 }.Apply(128, ref on) < 50, "triggers: first step, highest value and response");
            Check(new TriggerSettings { Feel = TriggerFeel.Click }.IsDefault() == false && SonyReport.Effect(TriggerFeel.None, 50).Length == 11 && new[] { TriggerFeel.Stiff, TriggerFeel.Click, TriggerFeel.Shake }.All(f => SonyReport.Effect(f, 100)[0] != 5), "resistance of the PS5 triggers");
            var bytes = SonyReport.Write(true, false, 63, 0, 1, 2, null, SonyReport.Effect(TriggerFeel.Stiff, 100), SonyReport.Effect(TriggerFeel.Click, 100));
            Check((bytes[1] & 12) == 12 && bytes[11] == 2 && bytes[22] == 1 && bytes[24] == 255, "written where a PS5 controller expects it");
            foreach (var item in new object[] { new StickSettings(), new TriggerSettings(), new GyroSettings(), new TouchSettings() })
                foreach (var f in item.GetType().GetFields().Where(f => f.FieldType == typeof(int) && !f.IsStatic)) foreach (var v in new[] { int.MinValue / 2, int.MaxValue / 2 })
                {
                    f.SetValue(item, v);
                    item.GetType().GetMethod("Repair").Invoke(item, null);
                    if (Math.Abs((double)(int)f.GetValue(item)) > 30000) Check(false, "limit missing: " + item.GetType().Name + "." + f.Name);
                }
            var copy = new StickSettings();
            Fields.Copy(new StickSettings { Snap = true, Use = StickUse.Mouse, Turn = 4 }, copy);
            Check(copy.Snap && copy.Use == StickUse.Mouse && copy.Turn == 4, "every setting of a stick is copied");
        }

        static void LightAndBattery()
        {
            Func<string, int, bool, double, Color?> light = (l, battery, cable, now) => LightShow.At(l, now, battery, cable, Color.FromRgb(9, 8, 7), true);
            Check(light("", 50, false, 500) == null && light("#112233", 50, false, 500) == Color.FromRgb(0x11, 0x22, 0x33) && light("game", 50, false, 500) == Color.FromRgb(9, 8, 7), "light: left alone, chosen, or given by the game");
            Check(light("battery", 100, false, 500).Value.G == 255 && light("battery", 100, false, 500).Value.R == 0 && light("battery", 20, false, 500).Value.R == 255 && light("rainbow", 50, false, 0) != light("rainbow", 50, false, 3000), "light: battery level and all colours in turn");
            Check(light("#0000FF", 10, false, 10) == Color.FromRgb(255, 0, 0) && light("#0000FF", 10, false, 900) == Color.FromRgb(0, 0, 255) && light("#0000FF", 10, true, 10) == Color.FromRgb(0, 0, 255), "low battery: red flashes, except on the cable");
            Check(LightShow.Knows("battery") && !LightShow.Knows("disco") && !LightShow.Knows(null) && Config.Parse("{\"Light\":\"rainbow\"}").Light == "rainbow", "only known settings are kept");

            bool charging = false;
            Func<int, bool, bool, int> level = (value, five, air) =>
            {
                var r = new byte[78];
                r[0] = (byte)(air ? five ? 0x31 : 0x11 : 1);
                r[(air ? five ? 2 : 3 : 1) + (five ? 52 : 29)] = (byte)value;
                return SonyReport.Battery(r, five, air, out charging);
            };
            Check(level(8, false, true) == 85 && !charging && level(0x15, false, false) == 55 && charging && level(0x1B, false, false) == 100 && !charging, "battery of a PS4 controller");
            Check(level(3, true, true) == 35 && !charging && level(0x14, true, false) == 45 && charging && level(0x2A, true, false) == 100 && !charging && level(0xB0, true, false) == -1, "battery of a PS5 controller");
            var brief = new byte[78]; brief[0] = 1;
            Check(SonyReport.Battery(brief, false, true, out charging) == -1, "short Bluetooth reports don't give it");
        }

        static void Server()
        {
            using (var server = new MotionServer(0))
            using (var client = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
            {
                client.Client.ReceiveTimeout = 2000;
                var to = new IPEndPoint(IPAddress.Loopback, server.LocalPort);
                Func<uint, byte[], bool, byte[]> ask = (type, body, wrong) =>
                {
                    var all = Encoding.ASCII.GetBytes("DSUC").Concat(BitConverter.GetBytes((ushort)1001)).Concat(BitConverter.GetBytes((ushort)(4 + body.Length))).Concat(new byte[8]).Concat(BitConverter.GetBytes(type)).Concat(body).ToArray();
                    BitConverter.GetBytes(MotionServer.Checksum(all) + (wrong ? 1u : 0)).CopyTo(all, 8);
                    client.Send(all, all.Length, to);
                    return all;
                };
                Func<byte[]> answer = () => { IPEndPoint from = null; var a = client.Receive(ref from); return Encoding.ASCII.GetString(a, 0, 4) == "DSUS" && BitConverter.ToUInt32(a, 8) == MotionServer.Checksum(a) && BitConverter.ToUInt16(a, 6) == a.Length - 16 ? a : new byte[100]; };
                ask(0x100000, new byte[0], true);
                ask(0x100000, new byte[0], false);
                var v = answer();
                Check(BitConverter.ToUInt32(v, 16) == 0x100000 && BitConverter.ToUInt16(v, 20) == 1001 && client.Available == 0, "motion server: answers, except to damaged questions");
                var senses = new Senses(); var pad = With(Btn.A, Btn.Up); pad.LX = 32767;
                var held = pad;
                var motion = Moves(10, 20, 30, 0, 1, 0, new[] { 500, 300 });
                senses.Read(0, ref held, motion);
                var info = new PadInfo { Vid = Models.Sony, Pid = 0x09CC, Battery = 80, Wireless = true };
                server.Publish(0, true, info, pad, senses, motion);
                ask(0x100001, new byte[] { 2, 0, 0, 0, 0, 1 }, false);
                byte[] a0 = answer(), a1 = answer();
                Check(a0.Length == 32 && a0[20] == 0 && a0[21] == 2 && a0[23] == 2 && a0[30] == 4 && a1[20] == 1 && a1[21] == 0, "says which controller is there");
                ask(0x100002, new byte[8], false);
                bool known = false;
                for (int i = 0; i < 100 && !known; i++) { Thread.Sleep(10); known = server.Listeners == 1; }
                server.Publish(20, true, info, pad, senses, (byte[])motion.Clone());
                var d = answer();
                Check(known && d.Length == 100 && d[31] == 1 && d[36] == 0x10 && d[37] == 0x40 && d[40] == 255 && d[56] == 1 && BitConverter.ToUInt16(d, 58) == 500 && BitConverter.ToUInt16(d, 60) == 300, "sends buttons, stick and touchpad");
                Check(BitConverter.ToSingle(d, 80) == -1 && Math.Abs(BitConverter.ToSingle(d, 88) - 10) < .1 && Math.Abs(BitConverter.ToSingle(d, 92) + 20) < .1 && Math.Abs(BitConverter.ToSingle(d, 96) + 30) < .1, "and the movements");
            }
        }

        // Texts that don't fit in their place.
        static string Cut(FrameworkElement root)
        {
            var found = new List<string>();
            foreach (var t in All<TextBlock>(root).Where(t => t.IsVisible && t.Text.Length > 1 && t.TextTrimming == TextTrimming.None))
                for (FrameworkElement x = t; x != null && !(x is ScrollContentPresenter) && x != root; x = VisualTreeHelper.GetParent(x) as FrameworkElement)
                {
                    var clip = System.Windows.Controls.Primitives.LayoutInformation.GetLayoutClip(x);
                    if (clip == null) continue;
                    var box = t.TransformToAncestor(x).TransformBounds(new Rect(t.RenderSize));
                    if (box.Left < clip.Bounds.Left - 1 || box.Right > clip.Bounds.Right + 1) { found.Add(t.Text + " (" + x.GetType().Name + " " + Math.Round(x.ActualWidth) + "/" + Math.Round(x.DesiredSize.Width) + ")"); break; }
                }
            return string.Join(", ", found.Distinct());
        }

        static void More(string folder)
        {
            string cut = "";
            var work = Path.Combine(folder, "app");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            var path = Path.Combine(work, "config.json");
            var first = new Config { StartOnOpen = true };
            first.Profile.Rules.Add(new Rule { Source = "PAD:A", Target = "A", RateHz = 12 });
            first.Profiles.Add(new Profile { Name = "Racing", Light = "#FF0000", Program = @"C:\Games\race.exe", Vibration = 150 });
            first.Save(path);
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Motion.Force = false;
            var pads = new FakePads { Power = 60 };
            var hid = new FakeHidHide();
            var outs = new List<FakeOut>();
            var services = new SafeServices(work) { Pads = pads, HidHide = hid, CanHide = () => true, HasBus = () => true, FrontProcess = () => 1, ProcessName = id => "other", NewPad = kind => { var x = new FakeOut { Kind = kind }; outs.Add(x); return x; } };

            // Opened by Windows: nothing on screen, running all the same.
            var w = new MainWindow(services) { ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = 0 };
            w.StartInTray();
            w.Show();
            Check(WaitFor(() => outs.Count == 1 && !w.IsVisible && w.StatusSummary.Contains("nplug"), 9000), "opened with Windows: hidden next to the clock, and started");
            w.ShowInTaskbar = false;
            w.ShowAgain();
            Pump(300);
            var root = (FrameworkElement)w.Content;
            var ed = w.Editor.Root;
            Check(w.IsVisible && w.WindowState == WindowState.Normal, "then shown like any other time");
            Action replug = () => { pads.Present = false; WaitFor(() => w.StatusSummary.Contains("not found")); pads.Present = true; };
            replug();
            Check(WaitFor(() => w.StatusSummary.StartsWith("Active")) && WaitFor(() => Find<TextBlock>(root, "PadText").Text == "GameSir G7 Pro, 60%"), "battery level next to the name: " + Find<TextBlock>(root, "PadText").Text);
            var game = outs.Last();

            Recoil(w, ed, path, folder, pads, game);
            Special(w, root, ed, path, folder, pads, services);
            OptionsAndMotion(w, root, path, folder, pads, services, outs);

            {
                w.SetLanguage(L.French);
                Pump(100);
                w.Width = 1020; w.Height = 640;
                foreach (var tab in new[] { "Sticks", "Triggers", "Motion", "Controllers", "App" }) { Click(Find<RadioButton>(root, "Tab" + tab)); Shoot(w, Path.Combine(folder, "fr-" + tab + ".png")); cut += Cut(root); }
                pads.Present = false; Pump(500);
                pads.Vid = Models.GameSir; pads.Product = 0x6700; pads.Present = true;
                Click(Find<RadioButton>(root, "TabMotion"));
                Check(WaitFor(() => Find<FrameworkElement>(w.MotionTab.Root, "Direct").IsVisible), "back to the G7 Pro");
                Click(Find<Button>(w.MotionTab.Root, "UseNexus"));
                Shoot(w, Path.Combine(folder, "fr-Motion-g7.png")); cut += Cut(root);
                pads.FromMouse.Add(9, 0, true); Pump(50);
                Click(Find<RadioButton>(w.MotionTab.Root, "GyroStick"));
                Shoot(w, Path.Combine(folder, "fr-Motion-g7-received.png")); cut += Cut(root);
                pads.Present = false; Pump(500);
                pads.Vid = Models.Sony; pads.Product = 0x0CE6; pads.Present = true;
                WaitFor(() => Labels.HeldDualSense);
                Click(Find<RadioButton>(root, "TabRules"));
                foreach (var r in w.Rules.ToList()) { w.Edit(r); Shoot(w, Path.Combine(folder, "fr-rule-" + r.Mode + ".png")); cut += Cut(root); w.Editor.Escape(); }
                Check(cut.Length == 0, "smallest window, in French: no text is cut " + cut);
            }
            Check(L.Missing.Count == 0, "every text exists in French " + string.Join(" / ", L.Missing));
            w.Config.OffOnStop = true;
            int offs = pads.Offs;
            w.Close();
            Pump(100);
            Check(pads.Offs == offs + 1, "turned off when the tool is closed");
        }

        static void Recoil(MainWindow w, FrameworkElement ed, string path, string folder, FakePads pads, FakeOut game)
        {
            Func<string, bool> seen = name => Find<FrameworkElement>(ed, name).IsVisible;
            w.NewRule();
            w.Editor.Escape();
            w.NewRule();
            w.Editor.Unfocused();
            Click(Find<RadioButton>(ed, "ModeRecoil"));
            Pump(50);
            Check(Find<TextBlock>(ed, "SourceName").Text == "RT" && Find<Button>(ed, "Save").IsEnabled && Find<RadioButton>(ed, "PushMedium").IsChecked == true && Find<Slider>(ed, "Strength").Value == 25, "recoil: ready to save in one click");
            Check(seen("Strength") && seen("AimOnly") && seen("LiveAdjust") && !seen("GestureBox") && !seen("FineRow") && !seen("StepList") && !seen("Record") && !seen("PushRow"), "only what matters is shown");
            Shoot(w, Path.Combine(folder, "1-recoil.png"));
            Click(Find<RadioButton>(ed, "PushLight"));
            bool weak = Find<Slider>(ed, "Strength").Value == 15;
            Click(Find<RadioButton>(ed, "PushStrong"));
            bool strong = weak && Find<Slider>(ed, "Strength").Value == 40 && Find<TextBlock>(ed, "StrengthText").Text == "40%";
            Find<Slider>(ed, "Strength").Value = 21;
            Check(strong && Find<RadioButton>(ed, "PushStrong").IsChecked == false, "three levels, or a precise value");
            Click(Find<CheckBox>(ed, "AimOnly"));
            Check(Find<TextBlock>(ed, "SourceName").Text == "LT + RT" && Find<CheckBox>(ed, "AimOnly").IsChecked == true, "only while aiming");
            Click(Find<CheckBox>(ed, "AimOnly"));
            Check(Find<TextBlock>(ed, "SourceName").Text == "RT", "and back");
            Click(Find<CheckBox>(ed, "LiveAdjust"));
            Click(Find<Button>(ed, "FineTuning"));
            Pump(30);
            Check(seen("GameDead") && seen("Side") && !seen("DownRow") && seen("Record") && Find<Slider>(ed, "GameDead").Value == 15, "fine tuning opened");
            Shoot(w, Path.Combine(folder, "2-fine.png"));
            Click(Find<Button>(ed, "Save"));
            Pump(50);
            var rule = Config.Load(path).Profile.Rules.Last();
            Check(rule.Source == "PAD:RT" && rule.Recoil == "0/21:300" && rule.GameDead == 15 && rule.Live && rule.Power == 100, "saved: " + rule.Recoil);
            Check(All<TextBlock>(Find<StackPanel>((FrameworkElement)w.Content, "RuleList")).Any(t => t.Text == "Right stick: down 21%, adjusted with the D-pad, while held"), "said in the list");
            Shoot(w, Path.Combine(folder, "3-list.png"));

            pads.Now = new Pad { RT = 255 }; Pump(80);
            Check(Math.Abs(game.Last.RY + Percent(15 + .85 * 21)) <= 1, "the game gets the push, dead zone included");
            int pulses = pads.Pulses;
            var more = pads.Now; more.Set(Btn.Up, true);
            pads.Now = more; Pump(120);
            Check(Math.Abs(game.Last.RY + Percent(15 + .85 * 23)) <= 1 && !game.Last.IsDown(Btn.Up) && w.Rules.Last().Recoil == "0/23:300" && w.ToastMessage == "Recoil: strength 23%" && pads.Pulses == pulses + 1, "D-pad up while shooting: stronger, with a short vibration, " + w.ToastMessage);
            pads.Now = new Pad { RT = 255 }; Pump(40);
            Check(Math.Abs(game.Last.RY + Percent(15 + .85 * 23)) <= 1, "and it stays, without a jump");
            pads.Now = new Pad();
            Check(WaitFor(() => Config.Load(path).Profile.Rules.Last().Recoil == "0/23:300"), "saved by itself");

            w.Edit(w.Rules.Last());
            Pump(30);
            Click(Find<Button>(ed, "FineTuning"));
            Click(Find<Button>(ed, "AddPress"));
            Pump(30);
            Check(Find<StackPanel>(ed, "StepList").Children.Count == 2 && seen("DownRow") && Find<Slider>(ed, "Strength").Value == 100 && Find<Slider>(ed, "Strength").Maximum == 200, "with several steps the strength moves them together");
            w.Editor.Escape();
        }

        static void Special(MainWindow w, FrameworkElement root, FrameworkElement ed, string path, string folder, FakePads pads, SafeServices services)
        {
            w.OpenFor("PAD:View");
            Click(Find<RadioButton>(ed, "ModeAction"));
            Pump(30);
            Check(!Find<Button>(ed, "Save").IsEnabled && Find<FrameworkElement>(ed, "ActionRow").IsVisible && !Find<FrameworkElement>(ed, "ArgumentChoice").IsVisible && !Find<ButtonGrid>(ed, "TargetGrid").IsVisible, "special: an action to choose");
            w.Editor.ChooseAction(Act.Profile);
            Pump(30);
            Check(!Find<Button>(ed, "Save").IsEnabled && Find<FrameworkElement>(ed, "ArgumentChoice").IsVisible, "then a profile");
            w.Editor.ChooseArgument("Racing");
            Check(w.Editor.SummaryText == "A press of View: switch to “Racing”." || w.Editor.SummaryText.Contains("Racing"), "summary: " + w.Editor.SummaryText);
            Shoot(w, Path.Combine(folder, "4-special.png"));
            Click(Find<Button>(ed, "Save"));
            Pump(50);
            Shoot(w, Path.Combine(folder, "5-list.png"));
            var main = w.Config.Profile;
            pads.Now = With(Btn.View);
            Check(WaitFor(() => w.Config.Profile.Name == "Racing") && w.ToastMessage.Contains("Racing") && services.Launched.SequenceEqual(new[] { @"C:\Games\race.exe once" }), "a button changes the profile, which starts its program: " + w.ToastMessage);
            pads.Now = new Pad();
            w.Rules.Add(new Rule { Source = "PAD:View", Mode = RuleMode.Action, Action = Act.Next });
            w.Rules.Add(new Rule { Source = "PAD:Menu", Mode = RuleMode.Action, Action = Act.Battery });
            w.Rules.Add(new Rule { Source = "PAD:L3", Mode = RuleMode.Action, Action = Act.Run, Argument = @"C:\Tools\notes.exe" });
            w.Rules.Add(new Rule { Source = "PAD:R3", Mode = RuleMode.Action, Action = Act.Off });
            var racing = w.Config.Profile;
            w.SwitchProfile(main, null); w.SwitchProfile(racing, null);
            services.Launched.Clear();
            Pump(50);
            pads.Now = With(Btn.Menu);
            Check(WaitFor(() => w.ToastMessage == "Battery: 60%"), "battery shown by a button");
            pads.Now = With(Btn.L3);
            Check(WaitFor(() => services.Launched.SequenceEqual(new[] { @"C:\Tools\notes.exe" })), "program started by a button");
            pads.Now = With(Btn.R3);
            Check(WaitFor(() => w.ToastMessage.StartsWith("Only a controller")) && pads.Offs == 0, "turning off: said when it's impossible");
            pads.Now = new Pad(); Pump(50);
            pads.Now = With(Btn.View); Pump(600);
            Check(w.Config.Profile == main, "next profile: one press, one change, even with the button held");
            pads.Now = new Pad();
            w.RenameTo(racing, "Cars");
            Check(main.Rules.Last().Argument == "Cars", "renamed profile: the rules that call it follow");

            w.OpenFor("PAD:Y");
            Click(Find<RadioButton>(ed, "ModeAction"));
            w.Editor.ChooseAction(Act.Run);
            services.Program = @"C:\Tools\notes.exe";
            Click(Find<Button>(ed, "ArgumentChoice"));
            Pump(30);
            Check(Find<Button>(ed, "Save").IsEnabled && w.Editor.SummaryText == "A press of Y: start notes.", "program chosen on the disk: " + w.Editor.SummaryText);
            w.Editor.Escape();
            w.OpenFor("PAD:Menu");
            Click(Find<RadioButton>(ed, "ModeRemap"));
            Click(Find<Button>(ed, "TypeKey"));
            Pump(50);
            Check(w.Editor.Typing && (string)Find<Button>(ed, "TypeKey").Content == "Press a key…", "waits for a key");
            Action<System.Windows.Input.Key, bool> type = (key, down) =>
            {
                var name = down ? System.Windows.Input.Keyboard.PreviewKeyDownEvent : System.Windows.Input.Keyboard.PreviewKeyUpEvent;
                root.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(root), 0, key) { RoutedEvent = name });
            };
            type(System.Windows.Input.Key.LeftCtrl, true); type(System.Windows.Input.Key.Escape, true); type(System.Windows.Input.Key.Escape, false);
            Pump(50);
            var chips = Find<WrapPanel>(ed, "PcRow").Children.OfType<Border>().Select(c => ((TextBlock)c.Child).Text).ToList();
            Check(!w.Editor.Typing && ed.IsVisible && chips.SequenceEqual(new[] { "Ctrl", "Esc" }), "two keys pressed together are taken, Esc included: " + string.Join(" ", chips));
            w.Editor.Pick(Btn.X);
            Shoot(w, Path.Combine(folder, "6-keys.png"));
            Check(w.Editor.SummaryText.Contains("X + Ctrl + Esc"), "summary: " + w.Editor.SummaryText);
            Click(Find<Button>(ed, "Save"));
            Pump(50);
            Check(Config.Load(path).Profiles[0].Rules.Last().Target == "X+K162+K27", "saved");
            services.Hands.Take();
            pads.Now = With(Btn.Menu); Pump(60); pads.Now = new Pad(); Pump(60);
            var typed = services.Hands.Take();
            Check(typed == "+K162 +K27 -K27 -K162", "and typed: " + typed);
        }

        static void GameSirMotion(MainWindow w, FrameworkElement root, FrameworkElement page, string path, string folder, FakePads pads, SafeServices services, List<FakeOut> outs)
        {
            Func<string, bool> seen = name => Find<FrameworkElement>(page, name).IsVisible;
            GameSirDirect(w, root, page, path, folder, pads, services, outs);
            Check(!seen("Nexus") && !seen("KeepRow"), "Nexus is only offered as another way");
            Click(Find<Button>(page, "UseNexus"));
            Check(WaitFor(() => seen("NexusSteps")) && !seen("NoMotion") && !seen("KeepRow") && !seen("MeasureRow") && !seen("TouchCard"), "G7 Pro: the page tells what to set in Nexus");
            Shoot(w, Path.Combine(folder, "7-motion-g7.png"));
            var side = services.Side;
            int most = 0; // the window can stop for a moment, and the stick then comes back
            Action<int, int, bool> turn = (ms, x, pointer) => { var watch = System.Diagnostics.Stopwatch.StartNew(); while (watch.ElapsedMilliseconds < ms) { if (pointer) pads.FromMouse.Add(x, 0, true); else side.Turn(x, 0); Pump(5); if (outs.Count > 0) most = Math.Max(most, outs.Last().Last.RX); } };
            turn(300, 8, true);
            Check(seen("KeepRow") && seen("MeasureRow") && !seen("NexusSteps") && Find<TextBlock>(page, "GyroLive").Text.StartsWith("Turning "), "first movement: received, " + Find<TextBlock>(page, "GyroLive").Text);
            Click(Find<RadioButton>(page, "GyroMouse"));
            services.Hands.X = 0; turn(200, 8, true);
            Check(!seen("GyroRow") && services.Hands.X == 0, "mouse: the controller moves it by itself, not twice");
            Shoot(w, Path.Combine(folder, "7-motion-g7-received.png"));

            side.Answer = MouseSide.Cancelled; Click(Find<Button>(page, "Keep"));
            Check(!Find<Button>(page, "Keep").IsEnabled && WaitFor(() => Find<Button>(page, "Keep").IsEnabled) && !side.Mine, "permission refused in Windows: nothing changes");
            side.Answer = MouseSide.NotReadable; Click(Find<Button>(page, "Keep"));
            Check(WaitFor(() => w.ToastMessage.StartsWith("Windows doesn't let")), "problem told: " + w.ToastMessage);
            side.Answer = 0; Click(Find<Button>(page, "Keep"));
            Check(WaitFor(() => side.Mine && seen("GyroRow")), "movements kept for the tool: its settings appear");
            services.Hands.X = 0; turn(300, 8, false);
            Check(services.Hands.X > 40, "mouse moved by the tool, " + services.Hands.X + " pixels");

            Click(Find<RadioButton>(page, "GyroStick"));
            Click(Find<RadioButton>(page, "WhenHeld"));
            turn(150, 20, false);
            Check(outs.Last().Last.RX == 0, "right stick: nothing without the button");
            Check(most == 0, "not even for a moment");
            pads.Now = new Pad { LT = 255 }; turn(200, 20, false);
            Check(most > 5000, "button held: it follows the controller, " + most);
            Pump(200);
            Check(outs.Last().Last.RX == 0, "and comes back when the controller stops");
            Click(Find<Button>(root, "ToastClose"));
            WaitFor(() => w.ToastMessage == "");
            Pump(300);
            Shoot(w, Path.Combine(folder, "7-motion-g7-kept.png"));
            pads.Now = new Pad();

            Click(Find<Button>(page, "Measure"));
            Click(Find<Button>(page, "Measure"));
            Check(WaitFor(() => w.ToastMessage.StartsWith("Not enough")) && w.Config.GyroScale == 0, "measure: an empty one is refused");
            for (int i = 0; i < 30; i++) side.Turn(-90, 0);
            Click(Find<Button>(page, "Measure"));
            Check(w.Config.GyroScale == 30 && Config.Load(path).GyroScale == 30, "speed of the controller measured and saved");
            side.Click("MOUSE:4");
            Check(w.Raw.Down.Contains("MOUSE:4"), "a rear button set as a mouse button in Nexus still works");
            side.Click();
            Click(Find<RadioButton>(page, "GyroWheel"));
            Check(!seen("GyroRow") && Find<TextBlock>(page, "GyroHelp").Text.Contains("Tilt"), "steering wheel: done by the controller itself");

            Click(Find<RadioButton>(page, "GyroGame"));
            var ignored = w.SetKind(PadKind.PlayStation);
            Check(WaitFor(() => !w.Busy && outs.Last().Kind == PadKind.PlayStation), "games see a PS4 controller");
            turn(200, 40, false);
            var sent = outs.Last().Motion;
            Check(sent != null && outs.Last().Yaw < -500 && BitConverter.ToInt16(sent, 20) == 8192, "the G7 Pro turns: the game gets the gyroscope of a PS4 controller, " + outs.Last().Yaw);
            Pump(200);
            Check(BitConverter.ToInt16(outs.Last().Motion, 14) == 0, "and still when it stops");
            ignored = w.SetKind(PadKind.Xbox);
            WaitFor(() => !w.Busy && outs.Last().Kind == PadKind.Xbox);
            Click(Find<Button>(page, "Keep"));
            Check(WaitFor(() => !side.Mine && Find<TextBlock>(page, "KeepTitle").Text.StartsWith("The movements also")), "given back to Windows");
        }

        static void OptionsAndMotion(MainWindow w, FrameworkElement root, string path, string folder, FakePads pads, SafeServices services, List<FakeOut> outs)
        {
            var page = w.MotionTab.Root;
            Click(Find<RadioButton>(root, "TabMotion"));
            Pump(100);
            pads.Present = false; WaitFor(() => w.StatusSummary.Contains("not found"));
            pads.Vid = Models.Microsoft; pads.Product = 0x0B12; pads.Present = true;
            Check(WaitFor(() => Find<FrameworkElement>(page, "NoMotion").IsVisible) && !Find<FrameworkElement>(page, "GyroCard").IsVisible && Find<TextBlock>(page, "NoMotionText").Text.Contains("Microsoft"), "Xbox controller made by Microsoft: says that it has no gyroscope");
            Shoot(w, Path.Combine(folder, "7-motion-xbox.png"));

            pads.Present = false; WaitFor(() => w.StatusSummary.Contains("not found"));
            pads.Vid = Models.Sony; pads.Product = 0x0CE6; pads.Wireless = true; pads.Gyro = Moves(0, -90, 0, 0, 1, 0, new[] { 500, 500 }); pads.Present = true;
            Check(WaitFor(() => Labels.HeldDualSense && !Find<FrameworkElement>(page, "NoMotion").IsVisible) && WaitFor(() => Find<TextBlock>(page, "GyroLive").Text.StartsWith("Turning 90")), "PS5 controller: movements read live, " + Find<TextBlock>(page, "GyroLive").Text);
            Click(Find<RadioButton>(page, "GyroMouse"));
            Click(Find<RadioButton>(page, "WhenHeld"));
            Click(Find<Button>(page, "More"));
            Click(Find<RadioButton>(page, "TouchMouse"));
            Pump(50);
            Check(Find<FrameworkElement>(page, "GyroButton").IsVisible && Find<FrameworkElement>(page, "Vertical").IsVisible && !Find<FrameworkElement>(page, "First").IsVisible && Find<FrameworkElement>(page, "Tap").IsVisible && Find<RadioButton>(root, "TabMotion").Tag as string == "changed", "gyroscope as a mouse: its settings appear");
            WaitFor(() => w.ToastMessage == "", 8000);
            Shoot(w, Path.Combine(folder, "8-motion.png"));
            services.Hands.X = 0; Pump(60);
            int before = services.Hands.X;
            Check(before == 0, "nothing moves before the button");
            pads.Now = new Pad { LT = 255 }; Pump(400);
            Check(services.Hands.X > 300, "button held: the mouse moves, " + services.Hands.X + " pixels");
            pads.Now = new Pad(); Pump(60);
            Click(Find<CheckBox>(page, "Server"));
            Check(Config.Load(path).MotionServer || WaitFor(() => Config.Load(path).MotionServer), "motion server chosen");
            Click(Find<Button>(page, "ResetGyro"));
            Check(w.Config.Profile.Gyro.IsDefault() && !w.Config.Profile.Touch.IsDefault() && !Find<FrameworkElement>(page, "GyroRow").IsVisible, "gyroscope back to original");
            Click(Find<Button>(root, "ToastAction"));
            Check(w.Config.Profile.Gyro.Use == GyroUse.Mouse && w.Config.Profile.Gyro.When == GyroWhen.Held, "undone");
            Click(Find<Button>(page, "ResetGyro"));

            Click(Find<RadioButton>(root, "TabSticks"));
            var stick = (FrameworkElement)Find<ContentControl>(root, "RightStick").Content;
            Click(Find<Button>(stick, "More"));
            Pump(50);
            Find<Slider>(stick, "Max").Value = 50;
            Click(Find<CheckBox>(stick, "Snap"));
            pads.Now = new Pad { RX = 32767 }; Pump(60);
            Check(Math.Abs(outs.Last().Last.RX - 16384) < 200 && w.Config.Profile.RightStick.Snap, "stick: highest value lowered");
            Shoot(w, Path.Combine(folder, "9-stick.png"));
            pads.Now = new Pad { LX = 5000, LY = 200 };
            var left = (FrameworkElement)Find<ContentControl>(root, "LeftStick").Content;
            Click(Find<Button>(left, "Measure"));
            Check(WaitFor(() => w.ToastMessage.StartsWith("This stick doesn't rest"), 4000) && w.Config.Profile.LeftStick.CentreX == 15 && Find<FrameworkElement>(left, "Centre").IsVisible && outs.Last().Last.LX == 0, "worn stick: centre corrected, " + w.ToastMessage);
            Click(Find<CheckBox>(left, "Centre"));
            Check(w.Config.Profile.LeftStick.CentreX == 0, "and can be put back");
            pads.Now = new Pad();

            Click(Find<RadioButton>(root, "TabTriggers"));
            var trigger = (FrameworkElement)Find<ContentControl>(root, "RightTrigger").Content;
            Pump(50);
            Check(Find<FrameworkElement>(trigger, "FeelRow").IsVisible && !Find<FrameworkElement>(trigger, "ForceRow").IsVisible, "PS5 controller: resistance offered");
            Click(Find<RadioButton>(trigger, "FeelClick"));
            Click(Find<CheckBox>(root, "SwapMotors"));
            Pump(50);
            Check(pads.Resistance == "None Click" && Find<FrameworkElement>(trigger, "ForceRow").IsVisible, "sent to the controller");
            Shoot(w, Path.Combine(folder, "10-triggers.png"));

            Click(Find<RadioButton>(root, "TabControllers"));
            Pump(50);
            var tiles = All<RadioButton>(Find<Panel>(root, "LightList")).ToList();
            Click(tiles.First(t => ((string)t.ToolTip).StartsWith("Battery level")));
            Pump(200);
            Check(pads.Light.HasValue && pads.Light.Value.G == 255 && pads.Light.Value.R > 200, "light showing the battery: " + pads.Light);
            Click(tiles.First(t => ((string)t.ToolTip).StartsWith("All colours")));
            Pump(100); var one = pads.Light; Pump(600);
            Check(one != pads.Light, "light changing by itself");
            Click(tiles.First(t => (string)t.ToolTip == "Colour #0040FF"));
            Click(Find<CheckBox>(root, "LightPerProfile"));
            w.SwitchProfile(w.Config.Profiles[1], null);
            Check(WaitFor(() => pads.Light == Color.FromRgb(255, 0, 0)), "one colour per profile");
            w.SwitchProfile(w.Config.Profiles[0], null);
            Check(WaitFor(() => pads.Light == Color.FromRgb(0, 0x40, 255)), "and back to the first one");
            pads.Power = 9;
            Check(WaitFor(() => w.ToastMessage == "The battery of the controller is low: 9%", 7000) && WaitFor(() => pads.Light == Color.FromRgb(255, 0, 0)), "low battery: said once, red flashes");
            pads.Cable = true;
            Check(WaitFor(() => Find<TextBlock>(root, "PadText").Text == "DualSense (PS5), 9% (charging)", 7000) && WaitFor(() => pads.Light == Color.FromRgb(0, 0x40, 255)), "on the cable: quiet again");
            Click(Find<CheckBox>(root, "WithWindows"));
            Check(services.Opens, "opening with Windows asked");
            var idle = Find<Panel>(root, "IdleChoice").Children.Cast<RadioButton>().ToList();
            Click(idle[1]);
            Pump(50);
            Shoot(w, Path.Combine(folder, "11-options.png"));
            Find<ScrollViewer>(root, "ControllersPage").ScrollToEnd();
            Shoot(w, Path.Combine(folder, "12-options-end.png"));
            Find<ScrollViewer>(root, "ControllersPage").ScrollToTop();
            int offs = pads.Offs;
            pads.Resting = 6 * 60000;
            Check(WaitFor(() => pads.Offs == offs + 1) && Config.Load(path).IdleMinutes == 5, "unused for 5 minutes: turned off");
            pads.Resting = 0;
            Click(idle[0]);
        }
    }
}
