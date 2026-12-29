using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.IO.Path;

namespace MoreBetter
{
    // --logic report.txt      rules only, no device
    // --ui report.txt         whole window with simulated devices, off screen, with pictures
    // --look report.txt       controller view, rear button detection, sliders, animations (same as above for popups)
    // --fine report.txt       fine settings, Nintendo and PS3 controllers, updates, with simulated ones
    // --joycon report.txt     Joy-Con: search, one or both, drawings, with simulated ones
    // --generic report.txt    controllers of any brand: the list, the guesses, the guided setup
    // --teach report.txt      the same in the window, with a simulated one
    // --genericlive report.txt [seconds]  what the controllers of this PC say, for those read with a layout
    // --nearby report.txt     listens to Bluetooth for a few seconds, connects nothing
    // --new report.txt        every page used with a simulated PS5 controller, in all the languages
    // --menus report.txt      profile menus (popups go on the visible screen)
    // --options report.txt    drivers, PS4 mode, controller choice, colours, backup, with simulated devices
    // --ps4 report.txt        real ViGEmBus: a virtual PS4 controller for a few seconds
    // --playstation report.txt  PS4 and PS5 look, light, recoil rules, with simulated devices
    // --more report.txt       simple recoil, special actions, keyboard, motion page, options, with simulated devices
    // --motion report.txt     gyroscope of the G7 Pro, with a simulated one
    // --service report.txt    what the gyroscope service does, without installing it
    // --several report.txt    several simulated controllers at the same time
    // --paddles report.txt    buttons of unknown controllers, with simulated messages
    // --ps5 report.txt        PS5 controller seen by games, with a simulated VIIPER
    // --wheel report.txt      radial menu, with simulated devices
    // --pace report.txt       response time, measured with simulated devices
    // --model report.txt      the controller in three dimensions, as pictures
    // --listen report.txt     writes what a real GameSir controller on a cable says
    // --keys report.txt       the keyboard and the mouse as a controller, without touching the real ones
    // --pair report.txt       two controllers that play as one
    // --ready report.txt      ready-made settings of the sticks and triggers
    // --probe report.txt      the page that tests a controller, with a simulated one
    // --phone report.txt      phones that play, and the code they photograph, inside this PC only
    // --phonewindow report.txt  the same in the window, with simulated phones
    // --phonelive report.txt  waits ten minutes for the browser of this PC, for a look at the page
    // --motors report.txt     vibration in the triggers
    // --trial report.txt      and how the way to them is found
    // --sound report.txt      the sound of a game turned into vibration
    // --share report.txt      a profile sent as a code
    // --library report.txt    the library of profiles
    // --smooth report.txt     how a message over the game comes, changes and leaves
    // --edges report.txt      sticks pushed all the way to each side
    // --hint report.txt       explanations that show when the mouse is over a title
    // --away report.txt       the two pages of options, and closing to the background
    // --sticks report.txt     macros that move the sticks, recorded, edited and played
    // --drift report.txt      worn sticks measured and corrected, with simulated ones
    // --driftwords report.txt every step of the measurement in every language
    // --hands report.txt      types F24 and moves the mouse by a few pixels, for real
    // --sony report.txt       real ViGEmBus: a virtual PS4 controller read as a real one
    // --start report.txt      real start-up, second launch, tray, idle cost
    // --signals report.txt    recorded rear button messages, needs the G7 Pro
    // --loopback report.txt   real drivers, with a virtual pad playing the real one
    // --hide report.txt       hides the real G7 Pro for a moment
    // --replug report.txt     a game opened before hiding loses the pad once replugged
    // --full report.txt       rear button to game, through the real window and drivers
    // --slots report.txt      XInput pads this process can see
    // --open folder           normal start with its settings in that folder
    static partial class Tests
    {
        static readonly List<string> report = new List<string>();
        static int failures;
        static readonly string[] None = new string[0];

        public static int Run(string[] args)
        {
            try
            {
                switch (args[0])
                {
                    case "--logic": Logic(); break;
                    case "--loopback": Loopback(); break;
                    case "--signals": Signals(); break;
                    case "--full": Full(Path.GetDirectoryName(args[1])); break;
                    case "--hide": Hide(); break;
                    case "--start": StartUp(); break;
                    case "--start-again": return Program.Run("MoreBetter-test", () => { throw new InvalidOperationException("only one window expected"); });
                    case "--hint": Hints(Path.GetDirectoryName(args[1])); break;
                    case "--away": Away(Path.GetDirectoryName(args[1])); break;
                    case "--copy": Copies(Path.GetDirectoryName(args[1])); break;
                    case "--over": Over(Path.GetDirectoryName(args[1])); break;
                    case "--keys": Keyboard(Path.GetDirectoryName(args[1])); break;
                    case "--pair": Pair(Path.GetDirectoryName(args[1])); break;
                    case "--sound": SoundFelt(Path.GetDirectoryName(args[1])); break;
                    case "--share": Share(Path.GetDirectoryName(args[1])); break;
                    case "--leave": Leave(Path.GetDirectoryName(args[1])); break;
                    case "--turn": Turn(Path.GetDirectoryName(args[1])); break;
                    case "--ready": Ready(Path.GetDirectoryName(args[1])); break;
                    case "--probe": Probes(Path.GetDirectoryName(args[1])); break;
                    case "--desk": Desks(Path.GetDirectoryName(args[1])); break;
                    case "--doctor": Diagnosis(Path.GetDirectoryName(args[1])); break;
                    case "--library": Library(Path.GetDirectoryName(args[1])); break;
                    case "--search": SearchWords(Path.GetDirectoryName(args[1])); break;
                    case "--phone": PhoneServer(Path.GetDirectoryName(args[1])); break;
                    case "--phonewindow": PhoneWindow(Path.GetDirectoryName(args[1])); break;
                    case "--phonelive": PhoneLive(Path.GetDirectoryName(args[1]), 600); break;
                    case "--motors": MotorTests(); break;
                    case "--trial": MotorWindow(Path.GetDirectoryName(args[1])); break;
                    case "--health": Health(Path.GetDirectoryName(args[1])); break;
                    case "--smooth": Smooth(Path.GetDirectoryName(args[1])); break;
                    case "--safe": Safe(Path.GetDirectoryName(args[1])); break;
                    case "--sticks": StickPage(Path.GetDirectoryName(args[1])); break;
                    case "--ui": Interface(Path.GetDirectoryName(args[1])); break;
                    case "--open": return Program.Open("MoreBetter-open", args[1]);
                    case "--look": Look(Path.GetDirectoryName(args[1])); break;
                    case "--motion": MotionTests(Path.GetDirectoryName(args[1])); break;
                    case "--service": ServiceAlone(); break;
                    case "--several": SeveralPads(Path.GetDirectoryName(args[1])); break;
                    case "--paddles": Paddles(Path.GetDirectoryName(args[1])); break;
                    case "--ps5": Ps5(Path.GetDirectoryName(args[1])); break;
                    case "--wheel": Wheels(Path.GetDirectoryName(args[1])); break;
                    case "--pace": Quick(Path.GetDirectoryName(args[1])); break;
                    case "--model": Models3D(Path.GetDirectoryName(args[1])); break;
                    case "--hands": RealHands(); break;
                    case "--gyro": RealGyro(); break;
                    case "--more": More(Path.GetDirectoryName(args[1])); break;
                    case "--fine": FineSettings(); break;
                    case "--joycon": JoyCons(Path.GetDirectoryName(args[1])); break;
                    case "--new": NewPages(Path.GetDirectoryName(args[1])); break;
                    case "--listen": ListenLive(Path.GetDirectoryName(args[1])); break;
                    case "--edges": Edges(Path.GetDirectoryName(args[1])); break;
                    case "--drift": Drift(Path.GetDirectoryName(args[1])); break;
                    case "--calibrate": Calibrate(Path.GetDirectoryName(args[1]), false); break;
                    case "--calibrateagain": Calibrate(Path.GetDirectoryName(args[1]), true); break;
                    case "--calibratemath": CalibrationMath(); break;
                    case "--calibratewords": CalibrationWords(); break;
                    case "--driftwords": DriftWords(Path.GetDirectoryName(args[1])); break;
                    case "--nearby": RealNearby(); break;
                    case "--generic": Generics(Path.GetDirectoryName(args[1])); break;
                    case "--teach": TeachWindow(Path.GetDirectoryName(args[1])); break;
                    case "--genericlive": GenericLive(args.Length > 2 ? int.Parse(args[2]) : 3); break;
                    case "--menus": Menus(Path.GetDirectoryName(args[1])); break;
                    case "--options": Options(Path.GetDirectoryName(args[1])); break;
                    case "--ps4": RealPlayStation(); break;
                    case "--playstation": PlayStationLook(Path.GetDirectoryName(args[1])); break;
                    case "--sony": SonyLoopback(); break;
                    case "--swap": Swaps(); break;
                    case "--replug": Replug(); break;
                    case "--slots": report.Add(Slots()); break;
                    default: report.Add("Unknown option: " + args[0]); failures++; break;
                }
            }
            catch (Exception e) { failures++; report.Add("EXCEPTION " + e); }
            report.Add(failures == 0 ? "OK" : failures + " FAILED");
            if (args.Length > 1) File.WriteAllLines(args[1], report);
            return failures;
        }

        static void Check(bool ok, string what)
        {
            report.Add((ok ? "ok    " : "FAIL  ") + what);
            if (!ok) failures++;
        }

        static Pad With(params Btn[] buttons)
        {
            var p = new Pad();
            foreach (var b in buttons) p.Set(b, true);
            return p;
        }

        static List<double> Presses(Rule rule, Func<int, bool> held, int ms, Btn watch, out int downMs, bool extra = false)
        {
            var e = new Engine(new[] { rule });
            var times = new List<double>();
            bool was = false;
            downMs = 0;
            for (int t = 0; t < ms; t++)
            {
                bool h = held(t);
                var o = e.Tick(1000 + t, h && !extra ? With((Btn)Enum.Parse(typeof(Btn), rule.Source.Substring(4))) : new Pad(), h && extra ? new[] { rule.Source } : None);
                bool d = o.IsDown(watch);
                if (d && !was) times.Add(t);
                if (d) downMs++;
                was = d;
            }
            return times;
        }

        static void SonyFormats()
        {
            // The virtual PS4 controller writes the same report as a real one: reading it back must change nothing.
            Func<Pad, bool> back = p =>
            {
                var usb = new byte[64];
                usb[0] = 1;
                DualShock.Report(p).CopyTo(usb, 1);
                var air = new byte[547];
                air[0] = 0x11; air[1] = 0xC0;
                Array.Copy(usb, 1, air, 3, 63);
                var brief = new byte[547];
                Array.Copy(usb, brief, 10);
                Pad a, b, c;
                byte[] motion, none;
                return SonyReport.Read(usb, false, false, out a, out motion) && motion.Length == 63 && SonyReport.Read(air, false, true, out b, out motion) && motion.Length == 63 && SonyReport.Read(brief, false, true, out c, out none) && none == null
                    && a.SameAs(b) && a.SameAs(c) && a.Buttons == p.Buttons && a.LT == p.LT && a.RT == p.RT && DualShock.Report(a).SequenceEqual(DualShock.Report(p));
            };
            var each = Enumerable.Range(0, Pad.ButtonCount).Select(i => With((Btn)i)).Concat(new[] { With(Btn.Up, Btn.Right), With(Btn.Down, Btn.Right), With(Btn.Down, Btn.Left), With(Btn.Up, Btn.Left, Btn.A) }).ToList();
            Check(each.All(back), "PS4 reports: every button read back, by cable and Bluetooth");
            Check(Enumerable.Range(0, 256).Select(v => (v - 128) * 256).All(v => back(new Pad { LX = (short)v, LY = (short)Math.Min(32767, -v), RX = (short)-Math.Min(32767, Math.Abs(v)), RY = (short)v, LT = (byte)(v >> 8), RT = 200 })), "every stick position too");

            // DualSense, bytes numbered as in the Linux driver.
            var five = new byte[64];
            five[0] = 1; five[1] = 255; five[2] = 0; five[3] = 128; five[4] = 128; five[5] = 10; five[6] = 250;
            five[8] = 0x22; five[9] = 0x51; five[10] = 0x03; // right + cross, L1 + create + L3, PS + touchpad
            five[16] = 0x34; five[17] = 0x12; five[27] = 0x77;
            five[33] = 5; five[34] = 0x7F; five[35] = 0x77; five[36] = 0x43; // finger at 1919, 1079
            five[37] = 0x80;
            Pad pad;
            byte[] all;
            var wanted = With(Btn.Right, Btn.A, Btn.LB, Btn.View, Btn.L3, Btn.Guide, Btn.Touchpad);
            wanted.LX = 32767; wanted.LY = 32767; wanted.LT = 10; wanted.RT = 250;
            Check(SonyReport.Read(five, true, false, out pad, out all) && pad.SameAs(wanted), "PS5 report by cable");
            Check(all.Length == 63 && all[12] == 0x34 && all[13] == 0x12 && all[23] == 0x77 && all[34] == 5 && (all[35] | (all[36] & 15) << 8) == 1919 && (all[36] >> 4 | all[37] << 4) == 942 && all[38] == 0x80, "its gyroscope and touchpad are put where a PS4 controller has them");
            var wireless = new byte[78];
            wireless[0] = 0x31;
            Array.Copy(five, 1, wireless, 2, 63);
            Pad same;
            Check(SonyReport.Read(wireless, true, true, out same, out all) && same.SameAs(wanted), "PS5 report over Bluetooth");
            var simple = new byte[78];
            simple[0] = 1;
            DualShock.Report(wanted).CopyTo(simple, 1);
            Check(SonyReport.Read(simple, true, true, out same, out all) && same.Buttons == wanted.Buttons && same.RT == 250 && all == null, "PS5 controller that has just connected: short report");
            Check(!SonyReport.Read(new byte[64], false, false, out same, out all) && !SonyReport.Read(new byte[] { 1, 0, 0 }, false, false, out same, out all) && !SonyReport.Read(new byte[] { 0x11, 0, 0, 0 }, false, true, out same, out all), "unknown or cut reports are ignored");

            Check(SonyReport.Checksum((byte)'1', System.Text.Encoding.ASCII.GetBytes("23456789"), 8) == 0xCBF43926, "checksum");
            var color = Color.FromRgb(1, 2, 3);
            var o = SonyReport.Write(false, false, 32, 0, 220, 60, color);
            Check(o.Length == 32 && o[0] == 5 && o[1] == 3 && o[4] == 60 && o[5] == 220 && o[6] == 1 && o[7] == 2 && o[8] == 3, "PS4 vibration and light by cable");
            Check(SonyReport.Write(false, false, 32, 0, 1, 1, null)[1] == 1, "no colour chosen: the light is not touched");
            o = SonyReport.Write(false, true, 547, 0, 220, 60, color);
            Check(o.Length == 547 && o[0] == 0x11 && o[1] == 0xC0 && o[3] == 3 && o[6] == 60 && o[7] == 220 && o[8] == 1 && o[10] == 3 && BitConverter.ToUInt32(o, 74) == SonyReport.Checksum(0xA2, o, 74), "PS4 over Bluetooth, signed");
            o = SonyReport.Write(true, false, 48, 0, 220, 60, color);
            Check(o.Length == 48 && o[0] == 2 && o[1] == 3 && o[2] == 4 && o[3] == 60 && o[4] == 220 && o[45] == 1 && o[47] == 3, "PS5 by cable");
            o = SonyReport.Write(true, true, 78, 5, 220, 60, color);
            Check(o.Length == 78 && o[0] == 0x31 && o[1] == 0x50 && o[2] == 0x10 && o[3] == 3 && o[5] == 60 && o[6] == 220 && o[47] == 1 && o[49] == 3 && BitConverter.ToUInt32(o, 74) == SonyReport.Checksum(0xA2, o, 74), "PS5 over Bluetooth, signed");
            Check(Hid.DeviceOf(@"\\?\HID#VID_054C&PID_05C4#7&12&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}") == @"HID\VID_054C&PID_05C4\7&12&0&0000", "device behind an address");
            int vendor, product;
            Check(DeviceTree.TryId(Hid.DeviceOf(@"\\?\HID#{00001124-0000-1000-8000-00805f9b34fb}_VID&0002054c_PID&05c4#8&12&8&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}"), out vendor, out product) && vendor == Models.Sony && product == 0x05C4, "PS4 controller recognised over Bluetooth");
            var known = new[] { 0x05C4, 0x09CC, 0x0CE6 }.Select(id => new PadInfo { Vid = Models.Sony, Pid = id }).ToList();
            Check(known.All(k => k.IsPlayStation && !k.InStandardMode) && known[2].IsDualSense && !known[0].IsDualSense && known[2].Name == "DualSense (PS5)" && known[0].SharesId && !known[1].SharesId, "models recognised");
        }

        static void RecoilLogic()
        {
            var rule = new Rule { Source = "PAD:RT", Mode = RuleMode.Recoil, Recoil = "0/20:100, -10/50:200, 5/30:50" };
            Check(rule.Validate() == null && RecoilText.Format(RecoilText.Parse(" 0/20:100,-10/50:200 , 5/30:50")) == rule.Recoil, "recoil text is parsed");
            foreach (var bad in new[] { "20:100", "0/20", "0/120:50", "0/20:0", "a/b:c", "0:20/5", "1/2/3:4" })
            {
                bool refused = false;
                try { RecoilText.Parse(bad); } catch (FormatException) { refused = true; }
                Check(refused, "recoil refused: \"" + bad + "\"");
            }
            Check(new Rule { Mode = RuleMode.Recoil }.Validate() != null && new Rule { Mode = RuleMode.Recoil, Recoil = "0/0:50" }.Validate() != null && new Rule { Mode = RuleMode.Recoil, Recoil = "0/9:50", Trigger = TriggerMode.Once }.Validate() != null, "recoil without a push refused");

            var fire = new Pad { RT = 255 };
            var e = new Engine(new[] { rule });
            Func<double, Pad, Pad> at = (t, p) => e.Tick(t, p, None);
            Func<double, int> y = v => (int)Math.Round(v * 327.67);
            Check(at(0, new Pad()).SameAs(new Pad()), "recoil: nothing before the button");
            var o = at(10, fire);
            Check(o.RT == 255 && o.RY == -y(20) && o.RX == 0, "the shot still reaches the game and the stick goes down");
            Check(at(109, fire).RY == -y(20) && at(111, fire).RY == -y(50) && at(111, fire).RX == -y(10), "then the second step");
            Check(at(311, fire).RY == -y(30) && at(9000, fire).RY == -y(30) && at(9000, fire).RX == y(5), "the last step stays");
            Check(at(9001, new Pad()).SameAs(new Pad()), "released: the stick comes back at once");
            Check(at(9100, fire).RY == -y(20), "pressed again: starts over");
            var aim = new Pad { RT = 255, RX = 9000, RY = 5000, LX = 77 };
            o = at(9101, aim);
            Check(o.RX == 9000 && o.RY == 5000 - y(20) && o.LX == 77, "added to the aim of the player");
            o = at(9102, new Pad { RT = 255, RY = -32000 });
            Check(o.RY == -32767, "never beyond the end of the stick");
            o = e.Tick(9103, aim, None, true);
            Check(o.RT == 0 && o.RX == 9000 && o.RY == 5000 - y(20), "simple mode: only the right stick is sent, aim included");

            e = new Engine(new[] { rule, new Rule { Source = "PAD:LT+PAD:RT", Mode = RuleMode.Recoil, Recoil = "0/10:100" }, new Rule { Source = "PAD:RT", Target = "RT", RateHz = 10 } });
            at(0, new Pad());
            Check(at(1, fire).RY == -y(20) && at(1, fire).RT == 255 && at(60, fire).RT == 0, "rapid fire and recoil on the same button");
            o = at(62, new Pad { LT = 255, RT = 255 });
            Check(o.RY == -y(10) && o.LT == 255, "aiming too: the recoil of the combination takes over, both triggers reach the game");
            Check(at(64, fire).RY == -y(20), "aim released: back to the other one");
            e = new Engine(new[] { new Rule { Source = "KEY:97", Mode = RuleMode.Recoil, Trigger = TriggerMode.Toggle, Recoil = "0/40:100" } });
            e.Tick(0, new Pad(), new[] { "KEY:97" });
            Check(e.Tick(50, new Pad(), None).RY == -y(40), "on / off with a rear button");

            var recorder = new RecoilRecorder();
            for (int t = 0; t <= 600; t += 16) recorder.Add(t, new Pad { RY = (short)(t < 300 ? -10000 : -20000), RX = 1000 });
            var steps = recorder.Finish();
            Check(steps.Count >= 2 && steps.Count <= 4 && steps[0].Down == 31 && steps[0].Side == 3 && steps.Last().Down == 61 && Math.Abs(steps.Sum(s => s.Ms) - 600) < 60, "movement recorded: " + RecoilText.Format(steps));
            recorder = new RecoilRecorder();
            for (int t = 0; t <= 600; t += 16) recorder.Add(t, new Pad { RX = 200 });
            Check(recorder.Finish().Count == 0, "a stick at rest records nothing");
            Check(Config.Parse("{\"Light\":\"#0040FF\"}").Light == "#0040FF" && Config.Parse("{\"Light\":\"blue\"}").Light == "", "light colour kept, or dropped when wrong");
        }

        static void Logic()
        {
            SonyFormats();
            StickMacros();
            RecoilLogic();
            SimpleRecoil();
            SpecialActions();
            Keyboard();
            KeyPlaces();
            MotionLogic();
            MouseGyroLogic();
            AttitudeLogic();
            DirectLogic();
            MoreSettings();
            LightAndBattery();
            Server();
            int down;
            var turbo = new Rule { Source = "PAD:A", Target = "A", RateHz = 10 };
            var p = Presses(turbo, t => t < 1000, 1500, Btn.A, out down);
            Check(p.Count == 10 && down == 500, "turbo 10/s held for 1 s: " + p.Count + " presses, " + down + " ms down");

            turbo.Trigger = TriggerMode.Toggle;
            p = Presses(turbo, t => t < 50 || (t >= 1000 && t < 1050), 2000, Btn.A, out down);
            Check(p.Count == 10, "on/off turbo, stopped by a second press: " + p.Count + " presses");

            var rear = new Rule { Source = "KEY:124", Target = "RT", RateHz = 20 };
            p = Presses(rear, t => t < 1000, 1200, Btn.RT, out down, true);
            Check(p.Count == 20, "trigger turbo from a rear button: " + p.Count + " presses");

            var macro = new Rule { Source = "PAD:Y", Mode = RuleMode.Macro, Trigger = TriggerMode.Once, Macro = "A:50, -:30, B+X:80" };
            p = Presses(macro, t => t < 10, 1000, Btn.B, out down);
            Check(p.Count == 1 && p[0] == 80 && down == 80, "macro once: B at " + p.FirstOrDefault() + " ms for " + down + " ms");
            p = Presses(macro, t => t < 900, 1000, Btn.A, out down);
            Check(p.Count == 1 && down == 50, "macro once, button kept down: no repeat");
            macro.Trigger = TriggerMode.Hold;
            p = Presses(macro, t => t < 480, 1000, Btn.A, out down);
            Check(p.Count == 3, "macro loops while held: " + p.Count + " rounds");
            p = Presses(macro, t => t < 480, 1000, Btn.Y, out down);
            Check(down == 0, "the trigger button is not passed to the game");

            var remap = new Rule { Source = "HID:12", Mode = RuleMode.Remap, Target = "LB+RB" };
            p = Presses(remap, t => t < 300, 500, Btn.RB, out down, true);
            Check(p.Count == 1 && down == 300, "one rear button remapped to two buttons");

            var input = With(Btn.B, Btn.Left); input.LX = -1234; input.RY = 32000; input.LT = 90;
            var o = new Engine(new[] { new Rule() }).Tick(0, input, None);
            Check(o.SameAs(input), "sticks, triggers and other buttons go through unchanged");
            Check(new Engine(new[] { new Rule { Enabled = false } }).Tick(0, With(Btn.A), None).IsDown(Btn.A), "disabled rule: no effect");

            Check(MacroText.Format(MacroText.Parse("a:50; -:30\r\nB+X : 80,")) == "A:50, -:30, B+X:80", "macro text is parsed");
            foreach (var bad in new[] { "A", "A:0", "A:-5", "Z:10", "A:x", ":50", "5:50", "A:99999999999", "A+:50" })
            {
                bool refused = false;
                try { MacroText.Parse(bad); } catch (FormatException) { refused = true; }
                Check(refused, "macro refused: \"" + bad + "\"");
            }
            Check(MacroText.Format(MacroText.Clean(MacroText.Parse("B:4, B+X:80, X:6, -:40, A:50"))) == "B+X:84, -:46, A:50", "cleaned recording: two fingers a few ms apart = one press");
            Check(MacroText.Format(MacroText.Clean(MacroText.Parse("A:50, B:3"))) == "A:53" && MacroText.Clean(new List<Step>()).Count == 0, "cleaning: end too short, and empty list");
            var one = new Rule { Source = "KEY:1", Trigger = TriggerMode.Toggle };
            var two = new Rule { Source = "KEY:2" };
            var both = new Engine(new[] { one, two });
            both.Tick(0, new Pad(), new[] { "KEY:1" }); both.Tick(1, new Pad(), None);
            Check(both.IsActive(one) && !both.IsActive(two) && !both.IsActive(new Rule()), "light: only the running rule is active");
            MoreRules();
            Simple();
            Settings();
            Files();
            Texts();
            Detection();
            PlayStation();
            Colours();
            Installing();
            Check(new Rule { RateHz = 0 }.Validate() != null && new Rule { RateHz = double.NaN }.Validate() != null, "invalid turbo speed refused");
            Check(new Rule { Mode = RuleMode.Macro }.Validate() != null, "empty macro refused");

            var path = Path.GetTempFileName();
            var c = new Config { HideRealController = false };
            c.Profile.Rules.Add(macro); c.Profile.Rules.Add(rear);
            c.Save(path);
            var back = Config.Load(path);
            File.Delete(path);
            File.WriteAllText(path, "{\"HideRealController\":true,\"Rules\":[{\"Enabled\":true,\"Source\":\"KEY:97\",\"Mode\":0,\"Trigger\":0,\"Target\":\"A\",\"RateHz\":12,\"Macro\":\"\"}]}");
            var old = Config.Load(path);
            File.Delete(path);
            Check(old.Profiles.Count == 1 && old.Profile.Rules.Count == 1 && old.Profile.Rules[0].Target == "A" && old.Profile.Rules[0].Duty == 50 && old.Profile.IsPlain() && old.Profile.Names.Count == 0 && old.Window.Length == 0 && !old.StartOnOpen, "settings of the previous version are read");
            Check(!back.HideRealController && back.Profile.Rules.Count == 2 && back.Profile.Rules[0].Macro == macro.Macro && back.Profile.Rules[0].Mode == RuleMode.Macro && back.Profile.Rules[1].RateHz == 20, "settings saved then read back");
        }

        static List<Pad> Play(Engine e, params object[] script)
        {
            var result = new List<Pad>();
            double t = 1000;
            for (int i = 0; i < script.Length; i += 2)
            {
                var signals = ((string)script[i + 1]).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                var pad = With(signals.Where(x => !x.Contains(':')).Select(x => (Btn)Enum.Parse(typeof(Btn), x)).ToArray());
                var extras = signals.Where(x => x.Contains(':')).ToArray();
                for (int ms = 0; ms < (int)script[i]; ms++) result.Add(e.Tick(t++, pad, extras));
            }
            return result;
        }
        static int Down(IEnumerable<Pad> pads, Btn b) { return pads.Count(p => p.IsDown(b)); }

        static void MoreRules()
        {
            Func<string, string, Gesture, Rule> remap = (from, to, g) => new Rule { Source = from, Target = to, Gesture = g, Mode = RuleMode.Remap };

            var o = Play(new Engine(new[] { remap("PAD:LB+PAD:A", "Y", Gesture.Press) }), 100, "LB", 100, "LB A", 50, "A", 50, "", 50, "A");
            Check(Down(o.Take(100), Btn.LB) == 100 && Down(o.Skip(100).Take(100), Btn.Y) == 100, "combination LB + A: sends Y, and LB alone stays LB");
            Check(Down(o.Skip(100).Take(150), Btn.A) == 0 && Down(o.Skip(100).Take(150), Btn.LB) == 0 && Down(o.Skip(300), Btn.A) == 50, "combination: the game gets neither LB nor A until they are released");
            o = Play(new Engine(new[] { remap("KEY:97", "X", Gesture.Press), remap("PAD:LB+KEY:97", "Y", Gesture.Press) }), 50, "KEY:97", 50, "", 20, "LB", 50, "LB KEY:97", 50, "KEY:97", 20, "", 50, "KEY:97");
            Check(Down(o.Take(50), Btn.X) == 50 && Down(o.Skip(120).Take(100), Btn.X) == 0 && Down(o.Skip(120).Take(50), Btn.Y) == 50 && Down(o.Skip(240), Btn.X) == 50, "rear button alone or with LB: two actions, never both at once");
            Check(new Rule { Source = "PAD:A+PAD:B+PAD:X+PAD:Y" }.Validate() != null && new Rule { Source = "PAD:A+PAD:A" }.Validate() != null && new Rule { Source = "PAD:7" }.Validate() != null, "impossible combinations refused");

            o = Play(new Engine(new[] { remap("KEY:97", "A", Gesture.Press), remap("KEY:97", "B", Gesture.Long) }), 100, "KEY:97", 200, "", 600, "KEY:97", 100, "");
            Check(Down(o.Take(300), Btn.A) == Engine.TapMs && Down(o.Take(300), Btn.B) == 0, "short press: only A, " + Down(o.Take(300), Btn.A) + " ms");
            Check(Down(o.Skip(300), Btn.A) == 0 && Down(o.Skip(300), Btn.B) == 600 - Engine.LongMs, "long press: only B");
            o = Play(new Engine(new[] { remap("KEY:97", "A", Gesture.Press), remap("KEY:97", "B", Gesture.Double) }), 60, "KEY:97", 60, "", 200, "KEY:97", 500, "", 60, "KEY:97", 500, "", 800, "KEY:97", 100, "");
            Check(Down(o.Take(820), Btn.A) == 0 && Down(o.Take(820), Btn.B) == 200, "double press: only B");
            Check(Down(o.Skip(820).Take(560), Btn.A) == Engine.TapMs, "single press: A after the short wait for a second one");
            Check(Down(o.Skip(1380), Btn.A) == 800 - Engine.DoubleMs && Down(o.Skip(820), Btn.B) == 0, "button kept down: A stays down");
            o = Play(new Engine(new[] { remap("PAD:A", "Y", Gesture.Long) }), 100, "A", 100, "", 500, "A", 50, "");
            Check(Down(o.Take(200), Btn.A) == Engine.TapMs && Down(o.Skip(200), Btn.A) == 0 && Down(o.Skip(200), Btn.Y) == 150, "long press on A: a short press is still A");

            o = Play(new Engine(new[] { remap("KEY:97", "LUp+LRight", Gesture.Press), remap("PAD:LUp", "L3", Gesture.Press) }), 10, "KEY:97", 10, "LUp", 10, "");
            Check(o[5].LY == 32767 && o[5].LX == 32767 && o[25].LY == 0, "rear button pushing the stick");
            Check(o[15].IsDown(Btn.L3) && o[15].LY == 32767, "pushed stick presses L3 and keeps moving");
            o = Play(new Engine(new[] { new Rule { Source = "PAD:Guide", Mode = RuleMode.Block } }), 50, "Guide A");
            Check(Down(o, Btn.Guide) == 0 && Down(o, Btn.A) == 50, "disabled button");
            Check(new Rule { Source = "KEY:97", Mode = RuleMode.Block }.Validate() != null, "disabling a rear button makes no sense: refused");
            int down;
            Presses(new Rule { Source = "PAD:A", Target = "A", RateHz = 10, Duty = 80 }, t => t < 1000, 1000, Btn.A, out down);
            Check(down == 800, "turbo with longer presses: " + down + " ms down out of 1 s");

            var latch = new Rule { Source = "KEY:97", Target = "A", Trigger = TriggerMode.Toggle, Mode = RuleMode.Remap };
            var first = new Engine(new[] { latch });
            Play(first, 20, "KEY:97", 20, "");
            var second = new Engine(new[] { latch, new Rule { Source = "KEY:98", Target = "B" } }, first);
            Check(Down(Play(second, 20, ""), Btn.A) == 20, "editing a rule does not stop the others");
            Check(Down(Play(new Engine(new[] { latch.Clone() }, second), 20, ""), Btn.A) == 0, "an edited rule starts over");
        }

        static void Simple()
        {
            var rules = new[]
            {
                new Rule { Source = "KEY:97", Target = "X", RateHz = 10 },
                new Rule { Source = "PAD:A", Target = "Y", Gesture = Gesture.Long, Mode = RuleMode.Remap },
                new Rule { Source = "PAD:Guide", Mode = RuleMode.Block }
            };
            var e = new Engine(rules);
            var sent = new List<Pad>();
            for (int t = 0; t < 1500; t++)
            {
                var pad = t < 100 ? With(Btn.A, Btn.Guide, Btn.LT) : t < 1000 ? With(Btn.B) : new Pad();
                pad.LX = 20000;
                sent.Add(e.Tick(1000 + t, pad, t < 1000 ? new[] { "KEY:97" } : None, true));
            }
            Check(sent.All(p => p.LX == 0 && p.LT == 0 && (p.Buttons & ~With(Btn.X).Buttons) == 0), "simple mode: nothing of the real controller is sent a second time");
            Check(sent.Count(p => p.IsDown(Btn.X)) == 500, "simple mode: the turbo of a rear button is added");

            var pads = new FakePads { Now = new Pad { LX = 9000, LT = 80 } };
            FakeOut made = null;
            var profile = new Profile { Rules = rules.ToList(), LeftStick = new StickSettings { DeadZone = 50 }, SwapTriggers = true };
            using (var host = new Host(profile, pads, () => new[] { "KEY:97" }, () => made = new FakeOut(), true))
            {
                Thread.Sleep(400);
                made.Shake(200);
                Check(pads.Shake == 0, "simple mode: vibration is left to the game");
                Check(made.Presses(Btn.X) >= 3 && made.Last.LX == 0 && made.Last.LT == 0 && made.Last.RT == 0, "simple mode: only the added buttons reach the virtual controller");
                Check(host.Output.LX == 9000 && host.Output.LT == 80, "simple mode: the drawing shows what the game gets from both controllers");
            }

            L.Use(L.English);
            Check(Labels.SimpleLimit(rules[0]) == null && Labels.SimpleLimit(rules[1]).StartsWith("Simple mode") && Labels.SimpleLimit(rules[2]).StartsWith("No effect")
                && Labels.SimpleLimit(new Rule()).StartsWith("No effect") && Labels.SimpleLimit(new Rule { Source = "PAD:LUp" }) == null, "simple mode: rules that can't fully work say so");
        }

        static void Texts()
        {
            var bad = new List<string>();
            int count = 0;
            using (var r = new StreamReader(typeof(L).Assembly.GetManifestResourceStream("fr.txt")))
                for (string line; (line = r.ReadLine()) != null; count++)
                {
                    var sides = line.Split(new[] { " => " }, StringSplitOptions.None);
                    if (sides.Length != 2 || Values(sides[0]) != Values(sides[1])) bad.Add(line);
                }
            Check(count > 300 && bad.Count == 0, count + " translations, each with the same values as the English text " + string.Join(" / ", bad));
            L.Use(L.French);
            Check(L.T("Stop") == "Arrêter" && Labels.Duration(1500) == "1,5 s" && Labels.Source("PAD:LB+KEY:97") == "LB + Pavé num. 1", "French");
            L.Use("something else");
            Check(L.Language == L.English && Labels.Duration(1500) == "1.5 s" && Labels.Long(Btn.Up) == "D-pad up", "English for anything unknown");
        }

        static string Values(string text)
        {
            return string.Join("", System.Text.RegularExpressions.Regex.Matches(text, @"\{\d\}").Cast<System.Text.RegularExpressions.Match>().Select(m => m.Value).Distinct().OrderBy(v => v));
        }

        static void Drawing()
        {
            var view = new GamepadView();
            view.Measure(new Size(320, 290));
            view.Arrange(new Rect(0, 0, 320, 290));
            Func<double, double, Btn?> at = (x, y) => view.At(new Point(x, y));
            Check(at(98, 23) == Btn.LT && at(222, 23) == Btn.RT && at(97, 58) == Btn.LB && at(223, 58) == Btn.RB, "seen from above: LT and RT behind LB and RB");
            Check(at(108, 113) == Btn.LB && at(212, 113) == Btn.RB && at(75, 124) == Btn.LB && at(245, 124) == Btn.RB, "seen from the front: LB and RB can be clicked over their whole length");
            Check(at(95, 173) == Btn.L3 && at(193, 212) == Btn.R3 && at(127, 196) == Btn.Up && at(127, 224) == Btn.Down && at(113, 212) == Btn.Left && at(141, 212) == Btn.Right && at(226, 192) == Btn.A && at(226, 154) == Btn.Y && at(141, 170) == Btn.View && at(179, 170) == Btn.Menu && at(160, 148) == Btn.Guide, "every other button is where it is drawn");
            Check(view.RearAt(new Point(141, 272)) == "L4" && view.RearAt(new Point(179, 272)) == "R4" && view.RearAt(new Point(143, 57)) == "L5" && view.RearAt(new Point(177, 57)) == "R5" && view.RearAt(new Point(97, 58)) == null, "rear buttons on the drawing");
            Check(at(60, 250) == null && at(160, 58) == null && at(5, 5) == null, "the body itself is not a button");
        }

        static void Settings()
        {
            var plain = new Profile();
            var odd = new Pad { LX = -32768, LY = 3, RX = 32767, RY = -32768, LT = 1, RT = 254, Buttons = 0x1003 };
            Check(new Shaper().Shape(odd, plain).SameAs(odd) && plain.IsPlain(), "original settings: nothing is touched, even at the limits");

            var s = new StickSettings { DeadZone = 10 };
            short x = 3000, y = 0; s.Apply(ref x, ref y);
            short x2 = 32767, y2 = 0; s.Apply(ref x2, ref y2);
            short x3 = 32767, y3 = 32767; s.Apply(ref x3, ref y3);
            Check(x == 0 && x2 == 32767 && x3 == 32767 && y3 == 32767, "dead zone: trembling ignored, maximum and corners still reached");
            s = new StickSettings { DeadZone = 10, Curve = 60, AntiDead = 15, Outer = 90 };
            short a = 12000, b = -9000; s.Apply(ref a, ref b);
            Check(Math.Abs((double)a / b - 12000.0 / -9000) < .01, "the direction of the stick never changes");
            bool rising = true;
            for (int i = 1; i <= 100; i++) if (s.Respond(i / 100.0) < s.Respond((i - 1) / 100.0)) rising = false;
            Check(rising && s.Respond(.1) == 0 && s.Respond(.101) >= .15 && s.Respond(.9) == 1, "response always rises, first step and maximum in the right place");
            Check(new StickSettings { Curve = 50 }.Respond(.5) < .5 && new StickSettings { Curve = -50 }.Respond(.5) > .5, "precise or fast response");
            short m = -32768, n = -32768; new StickSettings { InvertX = true, InvertY = true }.Apply(ref m, ref n);
            Check(m == 32767 && n == 32767, "inversion, even at full tilt");

            bool on = false;
            var t = new TriggerSettings { Start = 20, End = 60 };
            Check(t.Apply(40, ref on) == 0 && t.Apply(160, ref on) == 255 && t.Apply(102, ref on) == 128, "trigger: start and end of travel");
            t = new TriggerSettings { Start = 10, Instant = true };
            on = false;
            var levels = new byte[] { 10, 30, 24, 15, 24, 0 }.Select(v => t.Apply(v, ref on)).ToArray();
            Check(levels.SequenceEqual(new byte[] { 0, 255, 255, 0, 0, 0 }), "instant trigger, no double shot when the finger trembles: " + string.Join(" ", levels));

            var p = new Profile { SwapSticks = true, SwapTriggers = true };
            var q = new Shaper().Shape(new Pad { LX = 1, LY = 2, RX = 3, RY = 4, LT = 5, RT = 6 }, p);
            Check(q.SameAs(new Pad { LX = 3, LY = 4, RX = 1, RY = 2, LT = 6, RT = 5 }), "sticks and triggers swapped");

            var bad = new Profile { Name = " ", Rules = null, Game = null, Vibration = 900, LeftStick = null, RightStick = new StickSettings { DeadZone = -5, Outer = 0, Curve = 999 }, LeftTrigger = new TriggerSettings { Start = 99, End = 1 } };
            bad.Repair();
            Check(bad.Name == "Profile" && bad.Vibration == 200 && bad.RightStick.Outer == 60 && bad.RightStick.DeadZone == 0 && bad.LeftTrigger.End - bad.LeftTrigger.Start >= 10, "damaged file: values brought back within limits");
        }

        static void Files()
        {
            var dir = Path.Combine(Path.GetTempPath(), "g7-" + Guid.NewGuid().ToString("N"));
            string old = Path.Combine(dir, "old"), fresh = Path.Combine(dir, "new", "sub");
            Directory.CreateDirectory(old);
            try
            {
                const string v2 = "{\"HideRealController\":true,\"Rules\":[{\"Enabled\":true,\"Source\":\"KEY:97\",\"Mode\":0,\"Trigger\":0,\"Target\":\"A\",\"RateHz\":12,\"Macro\":\"\"},{\"Enabled\":true,\"Source\":\"KEY:100\",\"Mode\":0,\"Trigger\":0,\"Target\":\"R3\",\"RateHz\":6,\"Macro\":\"\"}],\"Names\":{},\"Window\":[]}";
                File.WriteAllText(Path.Combine(old, "config.json"), v2);
                File.WriteAllText(Path.Combine(old, "hidhide-undo.txt"), "--cloak-off");
                bool taken = Services.Adopt(fresh, old), again = Services.Adopt(fresh, old);
                var c = Config.Load(Path.Combine(fresh, "config.json"));
                Check(taken && !again && c.Profile.Rules.Count == 2 && c.Profile.Rules[1].Target == "R3" && File.ReadAllText(Path.Combine(old, "config.json")) == v2, "version 2 settings taken over once, the old file is untouched");
                Check(File.Exists(Path.Combine(fresh, "hidhide-undo.txt")) && !File.Exists(Path.Combine(old, "hidhide-undo.txt")), "a controller left hidden by the old version will be shown again");
                c.Profile.LeftStick.DeadZone = 7;
                c.Profiles.Add(new Profile { Name = "Racing", Vibration = 40 });
                c.Current = 1;
                c.Save(Path.Combine(fresh, "config.json"));
                c = Config.Load(Path.Combine(fresh, "config.json"));
                Check(c.Profiles.Count == 2 && c.Profile.Name == "Racing" && c.Profile.Vibration == 40 && c.Profiles[0].LeftStick.DeadZone == 7 && c.Profiles[0].Rules.Count == 2, "profiles saved then read back");
                Directory.CreateDirectory(Path.Combine(dir, "other"));
                File.WriteAllText(Path.Combine(dir, "other", "config.json"), "{\"theme\":\"dark\"}");
                Check(!Services.Adopt(Path.Combine(dir, "third"), Path.Combine(dir, "other")), "the config.json of another program is left alone");
                Services.Adopt(Path.Combine(dir, "renamed"), null, fresh, old);
                Check(Config.Load(Path.Combine(dir, "renamed", "config.json")).Profiles.Count == 2 && File.Exists(Path.Combine(dir, "renamed", "hidhide-undo.txt")) && File.Exists(Path.Combine(fresh, "config.json")), "new name of the tool: the latest settings are taken over, the first ones stay");
                Check(Services.OldFolder.EndsWith(@"\G7 Pro Turbo\" + Environment.UserName) && Services.DefaultFolder.EndsWith(@"\DS4 Windows More Better\" + Environment.UserName), "folders of both names");
                Check(Config.Import(v2).Single().Rules.Count == 2 && Config.Import("{\"Name\":\"X\",\"Rules\":[]}").Single().Name == "X", "import of a profile or of old settings");
                foreach (var text in new[] { "", "[1]", "{\"theme\":1}", "not json" })
                {
                    bool refused = false;
                    try { Config.Import(text); } catch (Exception) { refused = true; }
                    Check(refused, "import refused: \"" + text + "\"");
                }
            }
            finally { Directory.Delete(dir, true); }
        }

        class FakePads : Pads
        {
            public Pad Now;
            public volatile bool Present = true;
            public int Product = 0x6700, Place;
            public bool Real360;
            protected override bool HasRealXbox360() { return Real360; }
            public int Vid = Models.GameSir;
            public List<PadInfo> Others = new List<PadInfo>();
            public override List<PadInfo> List() { return (Present ? new[] { new PadInfo { Slot = Place, Vid = Vid, Pid = Product, Unit = Unit, Wireless = Wireless, Battery = Power, Charging = Cable } } : new PadInfo[0]).Concat(OthersNow()).Concat(Phones.List()).ToList(); }
            List<PadInfo> OthersNow() { lock (Others) return Others.ToList(); }
            public readonly Dictionary<int, Pad> Held = new Dictionary<int, Pad>(); // what the others press
            public override bool TryRead(int slot, out Pad pad)
            {
                if (slot >= Phones.FirstSlot) return Phones.TryRead(slot, out pad);
                if (slot != Place) { lock (Held) if (!Held.TryGetValue(slot, out pad)) pad = new Pad(); lock (Others) return Others.Any(o => o.Slot == slot); }
                pad = Present ? Now : new Pad();
                return Present;
            }
            public readonly Dictionary<int, GenericFake> Generic = new Dictionary<int, GenericFake>();
            GenericFake GenericAt(int slot) { GenericFake g; lock (Generic) return Generic.TryGetValue(slot, out g) ? g : null; }
            public override RawState RawOf(int slot) { var g = GenericAt(slot); return g == null ? null : g.Raw; }
            public override PadParts PartsOf(int slot) { var g = GenericAt(slot); return g == null ? null : g.Parts; }
            public override string LayoutOf(int slot) { var g = GenericAt(slot); return g == null ? "" : g.Layout; }
            public volatile int Lessons;
            public override void Learn(Dictionary<string, string> layouts) { base.Learn(layouts); Lessons++; }
            public bool Wireless;
            public string Unit = "";
            public Beat Heart;
            public override Beat BeatOf(int slot) { return slot >= Phones.FirstSlot ? Phones.BeatOf(slot) : Heart; }
            public byte[] Gyro;
            public FakePads() { Direct = new FakeDirect(); }
            public readonly Dictionary<int, string> Units = new Dictionary<int, string>(); // the number of each controller
            public override string[] UnitsOf(PadInfo pad, string told) { string u; lock (Units) if (!Units.TryGetValue(pad.Slot, out u)) u = ""; return new[] { u, u }; }
            public override byte[] Motion(int slot) { return Gyro ?? base.Motion(slot); }
            public int Shake;
            readonly Dictionary<int, int> shaken = new Dictionary<int, int>();
            public int ShakeOf(int slot) { int v; lock (shaken) return shaken.TryGetValue(slot, out v) ? v : 0; }
            public volatile int RumbleMs, Rumbles;
            public override void Rumble(int slot, byte large, byte small) { if (slot >= Phones.FirstSlot) { Phones.Rumble(slot, large, small); return; } if (RumbleMs > 0) Thread.Sleep(RumbleMs); Rumbles++; lock (shaken) shaken[slot] = large; Shake = Math.Max(Shake, large); ShakeNow = large + 256 * small; if (small == 150 && large == 0) Pulses++; }
            public volatile int ShakeNow, Pulses, Power = -1, Resting, Offs;
            public volatile bool Cable;
            public string Resistance = "";
            public override void Feel(int slot, TriggerSettings left, TriggerSettings right) { Resistance = left.Feel + " " + right.Feel; }
            public volatile string Hardened = "";
            public override void Resist(int slot, byte[] left, byte[] right) { Hardened = (left == null ? "-" : left.Length + "") + " " + (right == null ? "-" : right.Length + ""); }
            public Color? Light;
            public override void SetLight(int slot, Color? color) { Light = color; }
            public override int RestingMs(int slot) { return Resting; }
            public volatile bool Sends = true;
            public override bool TurnOff(int slot) { if (slot >= Phones.FirstSlot) return Phones.TurnOff(slot); Offs++; return Sends; }
        }

        class FakeOut : IVirtualPad
        {
            readonly object gate = new object();
            readonly List<Pad> sent = new List<Pad>();
            public volatile bool Broken;
            public bool Disposed;
            public event Action<byte, byte> Rumble;
            public event Action<byte[], byte[]> Resist;
            public void Harden(byte[] left, byte[] right) { if (Resist != null) Resist(left, right); }
            public PadKind Kind;
            public Color? Light { get; set; }
            public bool UsesSlot { get { return Kind == PadKind.Xbox; } }
            public void Shake(byte power) { if (Rumble != null) Rumble(power, power); }
            public Pad Last { get { lock (gate) return sent.Count > 0 ? sent[sent.Count - 1] : new Pad(); } }
            public byte[] Motion;
            public volatile int Yaw; // the fastest turn to the right
            public volatile int Busy; // states it will refuse
            public bool Submit(Pad pad, byte[] motion) { if (Busy > 0) { Busy--; return false; } Motion = motion; if (motion != null) Yaw = Math.Min(Yaw, BitConverter.ToInt16(motion, 14)); if (Broken) throw new IOException("driver stopped (simulated)"); lock (gate) sent.Add(pad); return true; }
            public void Dispose() { Disposed = true; }
            public void Clear() { lock (gate) sent.Clear(); }
            public int Presses(Btn b)
            {
                lock (gate) { int n = 0; bool was = false; foreach (var p in sent) { bool d = p.IsDown(b); if (d && !was) n++; was = d; } return n; }
            }
        }

        class FakeHidHide : HidHide
        {
            public int Hides, Restores;
            public volatile bool Covered = true, Hidden;
            public FakeHidHide() : base("unused") { }
            public override bool HasPendingUndo { get { return Hidden; } }
            public PadInfo Last;
            public volatile int Blind; // the product it doesn't see, for now
            public override List<PadInfo> Hide(string exePath, params PadInfo[] pads)
            {
                Thread.Sleep(50);
                var seen = pads.Where(p => p.Pid != Blind).ToList();
                if (seen.Count == 0) return pads.ToList();
                Hides++; Last = seen.Last(); Hidden = true;
                lock (All) All.AddRange(seen);
                return pads.Except(seen).ToList();
            }
            public readonly List<PadInfo> All = new List<PadInfo>(); // hidden now
            public override bool? CoversConnected(PadInfo pad) { lock (All) return pad.Pid == Blind ? (bool?)null : Covered && All.Any(p => p.SameModel(pad)); }
            public override void Show(PadInfo pad, params PadInfo[] others) { lock (All) All.RemoveAll(p => p.SameModel(pad)); }
            public override void Restore() { Restores++; Hidden = false; lock (All) All.Clear(); }
        }

        static void Pump(int ms)
        {
            var frame = new DispatcherFrame();
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            t.Tick += (s, e) => { t.Stop(); frame.Continue = false; };
            t.Start();
            Dispatcher.PushFrame(frame);
        }

        static bool WaitFor(Func<bool> done, int ms = 3000)
        {
            var clock = Stopwatch.StartNew();
            while (!done()) { if (clock.ElapsedMilliseconds > ms) return false; Pump(20); }
            return true;
        }

        static T Find<T>(FrameworkElement root, string name) where T : class { return (T)root.FindName(name); }

        static void Click(ButtonBase b)
        {
            if (!b.IsEnabled) throw new InvalidOperationException("Disabled button: " + (b.Name ?? "") + " " + b.Content + b.ToolTip);
            if (b is ToggleButton) ((ToggleButton)b).IsChecked = !(((ToggleButton)b).IsChecked == true) || b is RadioButton;
            b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        }

        static IEnumerable<T> All<T>(DependencyObject root) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var c = VisualTreeHelper.GetChild(root, i);
                if (c is T) yield return (T)c;
                foreach (var x in All<T>(c)) yield return x;
            }
        }

        static void Shoot(Window w, string file)
        {
            Pump(350);
            var root = (FrameworkElement)w.Content;
            var image = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            image.Render(root);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(image));
            using (var s = File.Create(file)) png.Save(s);
        }

        static MainWindow OpenWindow(Services services)
        {
            var w = new MainWindow(services) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = 0 };
            w.Show();
            Pump(500);
            return w;
        }

        static void Interface(string folder)
        {
            var keys = RearKeys();
            var work = Path.Combine(folder, "app");
            Directory.CreateDirectory(work);
            var path = Path.Combine(work, "config.json");
            if (File.Exists(path)) File.Delete(path);
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Motion.Force = false;
            Drawing();
            var pads = new FakePads();
            var outs = new List<FakeOut>();
            var hid = new FakeHidHide();
            int front = 1;
            Func<Services> services = () => new SafeServices(work) { Pads = pads, HidHide = hid, CanHide = () => true, HasBus = () => true, FrontProcess = () => front, ProcessName = id => id == 7 ? "MyGame" : "other", NewPad = kind => { var o = new FakeOut { Kind = kind }; outs.Add(o); return o; } };

            var w = OpenWindow(services());
            var root = (FrameworkElement)w.Content;
            var ed = w.Editor.Root;
            Action<ushort, bool> rear = (vk, down) => w.Raw.Process(Message(1, keys, Key(vk, !down)));
            var start = Find<Button>(root, "StartButton");
            Func<List<Step>> steps = () => MacroText.Parse(w.Rules.Last().Macro);

            Check((string)start.Content == "Start" && (string)Find<RadioButton>(root, "TabRules").Content == "Buttons" && w.StatusSummary.StartsWith("Stopped"), "opens in English");
            Check(!File.Exists(path) && start.IsEnabled && Find<Border>(root, "EmptyState").IsVisible, "first opening: invites to create a rule, nothing saved");
            Shoot(w, Path.Combine(folder, "1-empty.png"));

            Click(Find<Button>(root, "AddButton"));
            Pump(100);
            Check(w.Editor.Capturing, "new rule: listens for the trigger button right away");
            Shoot(w, Path.Combine(folder, "2-detection.png"));
            rear(97, true); rear(97, false);
            Pump(50);
            Check(Find<TextBlock>(ed, "SourceName").Text == "L4", "rear button detected even with a very short tap");
            Find<TextBox>(ed, "NameBox").Text = "Left paddle";
            Check(!Find<Button>(ed, "Save").IsEnabled, "can't save without a button to send");

            Click(Find<Button>(ed, "DetectButtons"));
            Pump(60);
            rear(98, true); rear(98, false);
            Check(w.Editor.HelpText.Contains("can only trigger"), "rear button refused as a button to send, with an explanation");
            pads.Now = With(Btn.LB); Pump(60);
            pads.Now = With(Btn.LB, Btn.RT); Pump(60);
            pads.Now = With(Btn.RT); Pump(60);
            pads.Now = new Pad(); Pump(60);
            Check(Find<ButtonGrid>(ed, "TargetGrid").Selected.SequenceEqual(new[] { Btn.LB, Btn.RT }), "buttons to send detected by pressing them: LB + RT");
            Find<Slider>(ed, "Rate").Value = 15;
            Pump(450);
            Check(w.Editor.SummaryText == "While you hold Left paddle, LB + RT is pressed 15 times per second.", "summary: " + w.Editor.SummaryText);
            Shoot(w, Path.Combine(folder, "3-turbo.png"));
            Click(Find<Button>(ed, "Save"));
            Pump(50);
            var saved = Config.Load(path);
            Check(saved.Profile.Rules.Count == 1 && saved.Profile.Rules[0].Source == "KEY:97" && saved.Profile.Rules[0].Target == "LB+RT" && saved.Profile.Rules[0].RateHz == 15 && saved.Profile.Names["KEY:97"] == "Left paddle", "rule and button name saved");

            Click(start);
            Check(WaitFor(() => !w.Busy) && hid.Hides == 1 && w.StatusSummary.Contains("Unplug the controller, then plug"), "start: real controller hidden, then asks to replug it");
            Shoot(w, Path.Combine(folder, "4-replug.png"));
            pads.Present = false;
            Check(WaitFor(() => w.StatusSummary.Contains("not found")), "unplugging is shown");
            pads.Present = true;
            Check(WaitFor(() => w.StatusSummary.StartsWith("Active")), "replugged: becomes active");
            outs[0].Clear();
            var held = System.Diagnostics.Stopwatch.StartNew();
            rear(97, true); Pump(1000);
            Check(All<Ellipse>(Find<StackPanel>(root, "RuleList")).Any(x => x.Fill == Ui.Brush("Accent")), "the light of the rule turns on");
            pads.Now = new Pad { LX = 20000, LY = 12000, LT = 120 }; pads.Now.Set(Btn.B, true);
            Shoot(w, Path.Combine(folder, "5-active.png"));
            pads.Now = new Pad();
            rear(97, false);
            double due = held.Elapsed.TotalSeconds * 15;
            Pump(80);
            int n = outs[0].Presses(Btn.RT);
            Check(Math.Abs(n - due) <= 1.5, "turbo 15/s: " + n + " presses sent, " + due.ToString("0.0") + " expected");

            Click(Find<Button>(root, "AddButton"));
            Pump(60);
            outs[0].Clear();
            pads.Now = With(Btn.R3); Pump(80); pads.Now = new Pad(); Pump(60);
            Check(Find<TextBlock>(ed, "SourceName").Text.StartsWith("R3"), "front button detected as a trigger");
            Click(Find<RadioButton>(ed, "ModeMacro"));
            Click(Find<RadioButton>(ed, "TriggerOnce"));
            Click(Find<Button>(ed, "Record"));
            Pump(150);
            var press = Stopwatch.StartNew();
            pads.Now = With(Btn.A); Pump(120);
            pads.Now = new Pad();
            double pressed = press.ElapsedMilliseconds; // longer than asked on a busy computer
            Pump(90);
            pads.Now = With(Btn.B); Thread.Sleep(5); pads.Now = With(Btn.B, Btn.X); Pump(150);
            Shoot(w, Path.Combine(folder, "6-recording.png"));
            pads.Now = new Pad(); Pump(60);
            rear(98, true); rear(98, false); Pump(80);
            Check(!Find<TextBlock>(ed, "MacroHelp").Text.StartsWith("Recording") && outs[0].Presses(Btn.A) + outs[0].Presses(Btn.B) + outs[0].Presses(Btn.R3) == 0, "a rear button ends the recording, and the game received nothing");
            Shoot(w, Path.Combine(folder, "7-macro.png"));

            Find<ScrollViewer>(ed, "Scroll").ScrollToEnd();
            Shoot(w, Path.Combine(folder, "7b-steps.png"));
            Click(Find<Button>(ed, "PickSource"));
            Find<ScrollViewer>(ed, "Scroll").ScrollToTop();
            Shoot(w, Path.Combine(folder, "7c-list.png"));
            Click(Find<Button>(ed, "PickSource"));

            var stepList = Find<StackPanel>(ed, "StepList");
            Check(stepList.Children.Count == 3, "macro recorded: " + stepList.Children.Count + " steps (expected 3)");
            Click(Find<Button>(ed, "AddPause"));
            Pump(30);
            Click(Find<Button>(ed, "AddPress"));
            Pump(60);
            pads.Now = With(Btn.Y); Pump(60); pads.Now = new Pad(); Pump(60);
            Check(stepList.Children.Count == 5 && Find<TextBlock>(ed, "ButtonsTitle").Text == "Step 3: Y", "step added then set by pressing Y");
            var row = stepList.Children[2];
            Click(All<Button>(row).First(b => (string)b.ToolTip == "Move down"));
            Pump(30);
            Check(Find<TextBlock>(ed, "ButtonsTitle").Text == "Step 4: Y", "step moved down");
            Click(All<Button>(stepList.Children[1]).First(b => (string)b.ToolTip == "Delete"));
            Pump(30);
            Check(stepList.Children.Count == 4 && Find<TextBlock>(ed, "ButtonsTitle").Text == "Step 3: Y", "step deleted, selection kept");
            Click(Find<Button>(ed, "ClearMacro"));
            Pump(30);
            Check(stepList.Children.Count == 0 && w.ToastMessage == "Macro cleared", "macro cleared");
            Click(Find<Button>(root, "ToastAction"));
            Pump(30);
            Check(stepList.Children.Count == 4, "clearing undone");
            Click(Find<Button>(ed, "Preview"));
            Pump(80);
            Check((string)Find<Button>(ed, "Preview").Content == "Stop", "preview running");
            Check(WaitFor(() => (string)Find<Button>(ed, "Preview").Content == "Preview"), "preview ends by itself");
            Pump(450);
            Check(outs[0].Presses(Btn.A) == 0, "the preview sends nothing to the game");
            Click(Find<Button>(ed, "Save"));
            Pump(60);
            var rec = steps();
            Check(w.Rules.Count == 2 && rec[0].Buttons.SequenceEqual(new[] { Btn.A }) && Math.Abs(rec[0].Ms - pressed) < 40 && rec[3].Buttons.SequenceEqual(new[] { Btn.B, Btn.X }), "macro recorded: " + MacroText.Format(rec) + ", A held " + pressed + " ms");
            pads.Now = With(Btn.R3); Pump(900); pads.Now = new Pad(); Pump(60);
            Check(outs[0].Presses(Btn.A) == 1 && outs[0].Presses(Btn.X) == 1 && outs[0].Presses(Btn.R3) == 0, "the macro plays once in the game");
            Shoot(w, Path.Combine(folder, "8-rules.png"));

            w.Edit(w.Rules[1]);
            w.Editor.PasteText("A:10, nonsense");
            Check(stepList.Children.Count == 4 && w.ToastMessage.Contains("doesn't contain"), "invalid paste refused, nothing lost");
            w.Editor.PasteText("Y:70, -:20, Y:70");
            w.Editor.Escape();
            Pump(50);
            Check(steps().Count == 4 && w.ToastMessage.StartsWith("Unsaved"), "Esc: the rule is not changed");
            Click(Find<Button>(root, "ToastAction"));
            Pump(50);
            Check(stepList.Children.Count == 3, "Resume brings the changes back");
            Click(Find<Button>(ed, "Save"));
            Pump(50);
            Check(w.Rules.Count == 2 && steps().Count == 3, "changes resumed then saved");
            var first = w.Rules[0];
            w.Delete(first);
            Check(Config.Load(path).Profile.Rules.Count == 1, "rule deleted");
            Click(Find<Button>(root, "ToastAction"));
            Check(w.Rules[0] == first && Config.Load(path).Profile.Rules.Count == 2, "deletion undone, rule back in its place");
            var toggle = All<CheckBox>(Find<StackPanel>(root, "RuleList")).First();
            Click(toggle);
            Check(!Config.Load(path).Profile.Rules[0].Enabled, "switch: rule turned off");
            Click(toggle);

            hid.Covered = false;
            pads.Present = false; WaitFor(() => w.StatusSummary.Contains("not found"));
            pads.Present = true;
            Check(WaitFor(() => hid.Hides == 2 && w.StatusSummary.Contains("Unplug the controller, then plug")), "other USB port: controller hidden there too, asks to replug again");
            hid.Covered = true;
            outs[0].Broken = true;
            pads.Now = With(Btn.A);
            Check(WaitFor(() => w.StatusSummary.StartsWith("Stopped")) && !hid.Hidden && outs[0].Disposed && w.ToastMessage.Contains("driver stopped"), "driver failure: clean stop, real controller shown again, clear message");
            pads.Now = new Pad();
            Shoot(w, Path.Combine(folder, "9-stopped.png"));
            pads.Product = 0x100A;
            Check(WaitFor(() => Find<TextBlock>(root, "RearHelp").Text.Contains("View + X")), "standard mode: explains how to get the rear buttons back");
            pads.Product = 0x6700;

            Extras(w, root, folder, path, pads, hid, outs, rear, id => front = id);

            w.Width = 1020; w.Height = 600;
            foreach (var tab in new[] { "Sticks", "Triggers", "Controllers", "App", "Rules" })
            {
                Click(Find<RadioButton>(root, "Tab" + tab));
                Shoot(w, Path.Combine(folder, "24-small-" + tab + ".png"));
            }
            w.SetLanguage(L.French);
            Click(Find<CheckBox>(root, "AutoStart"));
            w.Close();
            Pump(100);
            Check(Config.Load(path).StartOnOpen && Config.Load(path).Window.Length == 4, "settings and window position kept");
            w = OpenWindow(services());
            Check(WaitFor(() => w.StatusSummary.Contains("Débranche puis")), "starts by itself when opened, in the chosen language");
            w.Width = 1020; w.Height = 600;
            w.Edit(w.Rules[1]);
            Shoot(w, Path.Combine(folder, "10-small.png"));
            w.Editor.Escape();
            Pump(50);
            var small = (FrameworkElement)w.Content;
            foreach (var tab in new[] { "Rules", "Sticks", "Triggers", "Controllers", "App" })
            {
                Click(Find<RadioButton>(small, "Tab" + tab));
                Shoot(w, Path.Combine(folder, "17-small-" + tab + ".png"));
            }
            w.Close();
            Pump(100);
            Check(!hid.Hidden && outs.All(o => o.Disposed), "closed while in use: everything is put back");
        }

        static void Extras(MainWindow w, FrameworkElement root, string folder, string path, FakePads pads, FakeHidHide hid, List<FakeOut> outs, Action<ushort, bool> rear, Action<int> bringToFront)
        {
            var ed = w.Editor.Root;
            var start = Find<Button>(root, "StartButton");

            w.NewRule();
            Pump(60);
            rear(98, true); Pump(40);
            pads.Now = With(Btn.LB); Pump(60);
            Shoot(w, Path.Combine(folder, "11-combination.png"));
            rear(98, false); Pump(40);
            Check(w.Editor.Capturing && w.Editor.HelpText.Contains("Release"), "combination: waits until everything is released");
            pads.Now = new Pad(); Pump(60);
            Check(Find<TextBlock>(ed, "SourceName").Text == "R4 + LB", "combination detected: " + Find<TextBlock>(ed, "SourceName").Text);
            w.Editor.Pick(Btn.Y); w.Editor.Pick(Btn.X); w.Editor.Pick(Btn.X);
            Check(Find<ButtonGrid>(ed, "TargetGrid").Selected.SequenceEqual(new[] { Btn.Y }), "buttons to send chosen by clicking the drawing");
            Click(Find<RadioButton>(ed, "GestureLong"));
            Click(Find<RadioButton>(ed, "ModeRemap"));
            Check(w.Editor.SummaryText == "When you keep R4 + LB held for a moment, Y stays pressed.", "summary: " + w.Editor.SummaryText);
            Click(Find<Button>(ed, "Save"));
            Pump(50);
            Check(w.Rules.Last().Gesture == Gesture.Long && w.Rules.Last().Source == "KEY:98+PAD:LB", "combination saved");
            Check(All<TextBlock>(root).Any(x => x.Text == "Long press, other button, while held"), "rule clearly described in the list");

            Pump(450);
            w.OpenFor("PAD:Guide");
            Pump(30);
            Check(!w.Editor.Capturing && Find<TextBlock>(ed, "SourceName").Text.StartsWith("Guide"), "click on the drawing: new rule for that button");
            Click(Find<RadioButton>(ed, "ModeBlock"));
            Pump(30);
            Check(Find<Button>(ed, "Save").IsEnabled && w.Editor.SummaryText.EndsWith("is no longer sent to the game."), "disabled button: nothing else to choose");
            Shoot(w, Path.Combine(folder, "12-disabled.png"));
            Click(Find<Button>(ed, "Save"));
            Pump(30);

            w.NewRule();
            Pump(30);
            w.Editor.Unfocused();
            Pump(500);
            Check(!w.Editor.Capturing, "switching windows stops the detection: the game gets its controller back");
            w.Editor.Escape();

            var typed = new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(root), 0, System.Windows.Input.Key.F5) { RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent };
            rear(116, true);
            root.RaiseEvent(typed);
            rear(116, false);
            Pump(50);
            Check(typed.Handled && w.StatusSummary.StartsWith("Stopped"), "the key typed by a rear button does nothing in the window");
            Pump(150);

            Click(start);
            WaitFor(() => !w.Busy);
            pads.Present = false; WaitFor(() => w.StatusSummary.Contains("not found")); pads.Present = true;
            WaitFor(() => w.StatusSummary.StartsWith("Active"));
            var game = outs.Last();
            Click(Find<RadioButton>(root, "TabSticks"));
            Pump(100);
            var left = (FrameworkElement)Find<ContentControl>(root, "LeftStick").Content;
            var right = (FrameworkElement)Find<ContentControl>(root, "RightStick").Content;
            pads.Now = new Pad { LX = 1500, LY = -900 };
            Click(Find<Button>(left, "Measure"));
            Check(WaitFor(() => w.ToastMessage.StartsWith("Dead zone set"), 4000) && Find<Slider>(left, "DeadZone").Value == 8, "dead zone measured automatically: " + w.ToastMessage);
            Pump(60);
            Check(game.Last.LX == 0 && game.Last.LY == 0, "trembling no longer reaches the game, without a restart");
            Click(Find<Button>(right, "Measure"));
            pads.Now = new Pad { RX = 30000 };
            Check(WaitFor(() => w.ToastMessage.StartsWith("Measurement failed"), 4000) && w.Config.Profile.RightStick.IsDefault(), "measurement refused when the stick moves");
            Find<Slider>(right, "Response").Value = 60;
            Find<Slider>(right, "Outer").Value = 90;
            pads.Now = new Pad { LX = 24000, LY = 14000, RX = 13000, RY = -12000 };
            Pump(60);
            Check(game.Last.RX > 8800 && game.Last.RX < 9800 && game.Last.LX > 20000, "more precise response: the game gets " + game.Last.RX + " instead of 13000");
            Shoot(w, Path.Combine(folder, "13-sticks.png"));
            Click(Find<Button>(left, "Copy"));
            Check(w.Config.Profile.RightStick.DeadZone == 8 && w.Config.Profile.RightStick.Curve == 0, "settings copied from one stick to the other");
            Click(Find<Button>(root, "ToastAction"));
            Check(w.Config.Profile.RightStick.DeadZone == 0 && w.Config.Profile.RightStick.Curve == 60 && Find<Slider>(right, "Response").Value == 60, "copy undone");

            Click(Find<RadioButton>(root, "TabTriggers"));
            var rt = (FrameworkElement)Find<ContentControl>(root, "RightTrigger").Content;
            Click(Find<CheckBox>(rt, "Instant"));
            pads.Now = new Pad { RT = 60, LT = 90 };
            Pump(60);
            Check(game.Last.RT == 255 && game.Last.LT == 90, "instant trigger: a light press is enough");
            Find<Slider>(root, "Vibration").Value = 40;
            pads.Shake = 0;
            game.Shake(200);
            Check(pads.Shake == 80, "game vibration lowered to 40 %: " + pads.Shake + " instead of 200");
            Shoot(w, Path.Combine(folder, "14-triggers.png"));
            pads.Now = new Pad();
            Pump(500);
            var kept = Config.Load(path).Profile;
            Check(kept.LeftStick.DeadZone == 8 && kept.RightStick.Curve == 60 && kept.RightTrigger.Instant && kept.Vibration == 40, "settings saved automatically");
            Click(Find<RadioButton>(root, "TabControllers"));
            Shoot(w, Path.Combine(folder, "15-options.png"));
            Click(Find<RadioButton>(root, "TabRules"));

            var home = w.Config.Profile;
            w.NewProfile();
            Pump(80);
            Check(w.Config.Profiles.Count == 2 && w.Rules.Count == 0 && w.Config.Profile.IsPlain(), "new, empty profile");
            pads.Now = new Pad { RT = 60 }; Pump(60);
            Check(game.Last.RT == 60, "the game follows the chosen profile, without a restart");
            pads.Now = new Pad();
            Shoot(w, Path.Combine(folder, "16-profiles.png"));
            home.Game = "mygame"; home.GameTitle = "My Game";
            bringToFront(7);
            Check(WaitFor(() => w.Config.Profile == home) && w.ToastMessage.Contains("My Game"), "the game comes to the front: its profile switches on");
            w.SwitchProfile(w.Config.Profiles[1], null);
            Pump(900);
            Check(w.Config.Profile != home, "a manual choice made after that is respected");
            w.SwitchProfile(home, null);
            w.Edit(home.Rules[0]);
            Find<Slider>(ed, "Rate").Value = 22;
            w.SwitchProfile(w.Config.Profiles[1], null);
            Check(w.ToastMessage.StartsWith("Unsaved"), "switching profile while editing: nothing is lost");
            Click(Find<Button>(root, "ToastAction"));
            Pump(30);
            Click(Find<Button>(ed, "Save"));
            Check(w.Config.Profile == home && home.Rules[0].RateHz == 22 && w.Config.Profiles[1].Rules.Count == 0, "Resume goes back to the right profile");
            var file = Path.Combine(folder, "profile.json");
            File.WriteAllText(file, new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(home));
            w.ImportFile(file);
            Check(w.Config.Profiles.Count == 3 && w.Config.Profile != home && w.Rules.Count == home.Rules.Count && w.Config.Profile.LeftStick.DeadZone == 8, "profile imported: " + w.Config.Profile.Name);
            File.WriteAllText(file, "nonsense");
            w.ImportFile(file);
            Check(w.Config.Profiles.Count == 3 && w.ToastMessage.StartsWith("Import failed"), "wrong file refused");
            w.SwitchProfile(home, null);
            home.Game = "";

            SimpleMode(w, root, folder, path, pads, hid, outs, rear);
            French(w, root, folder, path, outs);

            var noise = new Random(1);
            var clock = Stopwatch.StartNew();
            var me = Process.GetCurrentProcess();
            var before = me.TotalProcessorTime;
            while (clock.ElapsedMilliseconds < 3000) { pads.Now = new Pad { LX = (short)noise.Next(-500, 500), LY = (short)noise.Next(-500, 500), RX = (short)noise.Next(-500, 500) }; Pump(8); }
            me.Refresh();
            report.Add("processor, visible window and trembling stick: " + ((me.TotalProcessorTime - before).TotalMilliseconds / clock.ElapsedMilliseconds * 100).ToString("0.0") + " % of one core");
            pads.Now = new Pad();
            Click(start);
            WaitFor(() => w.StatusSummary.StartsWith("Stopped"));
        }

        static void SimpleMode(MainWindow w, FrameworkElement root, string folder, string path, FakePads pads, FakeHidHide hid, List<FakeOut> outs, Action<ushort, bool> rear)
        {
            int count = outs.Count, hides = hid.Hides;
            Click(Find<RadioButton>(root, "TabControllers"));
            Click(Find<RadioButton>(root, "ModeSimple"));
            Check(WaitFor(() => outs.Count == count + 1 && w.StatusSummary.StartsWith("Active, simple mode")), "simple mode chosen while running: active again without replugging");
            Check(!hid.Hidden && hid.Hides == hides && outs[count - 1].Disposed && !Config.Load(path).HideRealController, "simple mode: the real controller is visible, and the choice is saved");
            Shoot(w, Path.Combine(folder, "18-simple-options.png"));
            var game = outs.Last();
            pads.Now = new Pad { LX = 20000, RT = 90 }; pads.Now.Set(Btn.A, true); pads.Shake = 0;
            Pump(100);
            game.Shake(200);
            Check(game.Last.SameAs(new Pad()) && pads.Shake == 0, "simple mode: the game gets nothing twice");
            rear(97, true); Pump(500); rear(97, false); Pump(60);
            Check(game.Presses(Btn.RT) >= 10 && game.Presses(Btn.A) == 0 && game.Last.SameAs(new Pad()), "simple mode: a rear button still does its turbo");
            pads.Now = new Pad();
            Check(!Find<Border>(root, "SimpleNote").IsVisible, "no warning on pages where simple mode changes nothing");
            Click(Find<RadioButton>(root, "TabRules"));
            Pump(50);
            var texts = All<TextBlock>(Find<StackPanel>(root, "RuleList")).Select(x => x.Text).ToList();
            Check(texts.Count(x => x.StartsWith("Simple mode")) == 2 && texts.Count(x => x.StartsWith("No effect")) == 1, "simple mode: rules on front buttons say what changes");
            Shoot(w, Path.Combine(folder, "19-simple-rules.png"));
            w.OpenFor("PAD:B");
            Pump(50);
            Check(w.Editor.HelpText.StartsWith("Simple mode"), "simple mode: also said while editing");
            w.Editor.Escape();
            Click(Find<RadioButton>(root, "TabSticks"));
            Pump(50);
            Check(Find<Border>(root, "SimpleNote").IsVisible, "simple mode: the sticks page says its settings do nothing");
            Shoot(w, Path.Combine(folder, "20-simple-sticks.png"));

            Click(Find<Button>(root, "LeaveSimple"));
            Check(WaitFor(() => hid.Hidden && w.StatusSummary.StartsWith("Unplug the controller, then plug")) && !Find<Border>(root, "SimpleNote").IsVisible, "back to completely hidden: asks to replug");
            pads.Present = false; WaitFor(() => w.StatusSummary.Contains("not found")); pads.Present = true;
            Check(WaitFor(() => w.StatusSummary.StartsWith("Active") && !w.StatusSummary.Contains("simple")), "completely hidden again");
            Click(Find<RadioButton>(root, "TabRules"));
        }

        static void French(MainWindow w, FrameworkElement root, string folder, string path, List<FakeOut> outs)
        {
            var ed = w.Editor.Root;
            Shoot(w, Path.Combine(folder, "21-english.png"));
            Click(Find<RadioButton>(root, "TabApp"));
            w.SetLanguage(L.French);
            Pump(50);
            Check(!outs.Last().Disposed && w.StatusSummary.StartsWith("Actif"), "language changed while running, nothing is interrupted");
            Check(Config.Load(path).Language == "fr" && (string)Find<RadioButton>(root, "TabRules").Content == "Boutons" && (string)Find<Button>(root, "StartButton").Content == "Arrêter", "the window is in French, and the choice is saved");
            foreach (var tab in new[] { "Rules", "Sticks", "Triggers", "Controllers", "App" })
            {
                Click(Find<RadioButton>(root, "Tab" + tab));
                Shoot(w, Path.Combine(folder, "22-fr-" + tab + ".png"));
            }
            Click(Find<RadioButton>(root, "TabRules"));
            w.Edit(w.Rules[1]);
            Shoot(w, Path.Combine(folder, "23-fr-macro.png"));
            w.Editor.Escape();
            w.Edit(w.Rules[0]);
            Click(Find<Button>(ed, "PickSource"));
            Pump(50);
            Check(w.Editor.SummaryText.StartsWith("Tant que tu maintiens") && Find<ButtonGrid>(ed, "TargetGrid").ToolTips.Contains("Croix haut"), "the rule page is in French too: " + w.Editor.SummaryText);
            Click(Find<Button>(ed, "PickSource"));
            w.Editor.Escape();
            Check(L.Missing.Count == 0, "no missing translation " + string.Join(" / ", L.Missing));
            w.SetLanguage(L.English);
            Pump(30);
            Check((string)Find<RadioButton>(root, "TabRules").Content == "Buttons" && w.StatusSummary.StartsWith("Active") && Find<ButtonGrid>(ed, "TargetGrid").ToolTips.Contains("D-pad up"), "and back to English");
        }

        static void Look(string folder)
        {
            var keys = RearKeys();
            var work = Path.Combine(folder, "app");
            Directory.CreateDirectory(work);
            var path = Path.Combine(work, "config.json");
            var first = new Config();
            first.Profile.Rules.Add(new Rule { Source = "KEY:97", Target = "RT", RateHz = 15 });
            first.Profile.Rules.Add(new Rule { Source = "PAD:R3", Mode = RuleMode.Macro, Macro = "A:50, -:50, B:50" });
            first.Profile.Rules.Add(new Rule { Source = "PAD:LB+PAD:A", Target = "Y", Mode = RuleMode.Remap });
            first.Profile.Rules.Add(new Rule { Source = "PAD:Guide", Mode = RuleMode.Block });
            first.Profiles.Add(new Profile { Name = "Racing" });
            first.Save(path);
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Motion.Force = false;
            var pads = new FakePads();
            var w = OpenWindow(new SafeServices(work) { Pads = pads, HidHide = new FakeHidHide(), CanHide = () => true, HasBus = () => true, FrontProcess = () => 1, ProcessName = id => "other", NewPad = kind => new FakeOut() });
            var root = (FrameworkElement)w.Content;
            var ed = w.Editor.Root;
            Action<ushort> tap = vk => { w.Raw.Process(Message(1, keys, Key(vk, false))); w.Raw.Process(Message(1, keys, Key(vk, true))); Pump(30); };

            Shoot(w, Path.Combine(folder, "1-list.png"));
            Click(Find<RadioButton>(root, "ViewMap"));
            Pump(50);
            Check(w.Map.IsVisible && !Find<ScrollViewer>(root, "RuleScroll").IsVisible && !Find<ScrollViewer>(root, "Side").IsVisible && Config.Load(path).ShowMap, "controller view shown, and the choice is saved");
            Check(w.Map.ActionOf("L4").Contains("RT") && w.Map.ActionOf("R3") != null && w.Map.ActionOf("A") == "With LB: sends Y" && w.Map.ActionOf("X") == null && w.Map.ActionOf("R4") == null, "each label says what its button does: " + w.Map.ActionOf("L4"));
            pads.Now = With(Btn.B, Btn.Left);
            Shoot(w, Path.Combine(folder, "2-map.png"));
            pads.Now = new Pad();
            w.Map.LabelOf("X").RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0) { RoutedEvent = System.Windows.Input.Mouse.MouseEnterEvent });
            Shoot(w, Path.Combine(folder, "2b-hover.png"));
            w.Map.LabelOf("X").RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0) { RoutedEvent = System.Windows.Input.Mouse.MouseLeaveEvent });
            Click(w.Map.LabelOf("L4"));
            Pump(50);
            Check(Find<TextBlock>(ed, "SourceName").Text == "L4" && !w.Map.IsVisible && Find<ScrollViewer>(root, "Side").IsVisible, "a label opens the rule of its button");
            w.Editor.Escape();
            Pump(50);
            Check(w.Map.IsVisible, "leaving the rule goes back to the controller view");
            Click(w.Map.LabelOf("X"));
            Pump(50);
            Check(Find<TextBlock>(ed, "SourceName").Text == "X", "a free button starts a new rule");
            w.Editor.Escape();

            Click(w.Map.LabelOf("R4"));
            Pump(50);
            Check(w.Learning == "R4" && w.ToastMessage.StartsWith("Let go"), "unknown rear button: the tool asks to press it");
            Shoot(w, Path.Combine(folder, "3-learning.png"));
            tap(97);
            Check(w.Learning == "R4", "a button that is already known is ignored");
            tap(105);
            Check(w.Learning == "L5" && Config.Load(path).Pads[0].Rear["R4"] == "KEY:105", "R4 recognised, then L5 is asked");
            Click(Find<Button>(root, "ToastAction"));
            Check(w.Learning == null, "cancelled: the others can wait");
            Click(w.Map.LabelOf("R4"));
            Pump(50);
            Check(Find<TextBlock>(ed, "SourceName").Text == "R4", "R4 can now have a rule");
            w.Editor.Escape();
            Click(Find<RadioButton>(root, "ViewList"));
            Click(Find<Button>(root, "DetectRear"));
            tap(98); tap(98); tap(97); tap(100); tap(99);
            var rear = Config.Load(path).Pads[0].Rear;
            Check(w.Learning == null && w.ToastMessage == "Rear buttons recognised" && rear["L4"] == "KEY:98" && rear["R4"] == "KEY:97" && rear["L5"] == "KEY:100" && rear["R5"] == "KEY:99", "all four learned again, in any order");
            Check(All<TextBlock>(Find<StackPanel>(root, "RuleList")).Any(x => x.Text == "R4"), "the list uses the same names");
            pads.Present = false; WaitFor(() => w.StatusSummary.Contains("not found"));
            Click(Find<Button>(root, "DetectRear"));
            Check(w.Learning == null && w.ToastMessage.StartsWith("Plug in"), "nothing is asked without a controller");
            pads.Present = true; WaitFor(() => !w.StatusSummary.Contains("not found"));

            Click(Find<RadioButton>(root, "TabSticks"));
            Pump(50);
            var stick = (FrameworkElement)Find<ContentControl>(root, "LeftStick").Content;
            var s = w.Config.Profile.LeftStick;
            Click(Find<RadioButton>(stick, "CurvePrecise"));
            Check(s.Curve == 50 && Find<Slider>(stick, "Response").Value == 50, "ready-made response: precise");
            Find<Slider>(stick, "Response").Value = 35;
            Check(s.Curve == 35 && Find<RadioButton>(stick, "CurvePrecise").IsChecked == false && Find<RadioButton>(stick, "CurveLinear").IsChecked == false, "a response of your own is none of the ready-made ones");
            Find<Slider>(stick, "DeadZone").Value = 70;
            Find<Slider>(stick, "Outer").Value = 20;
            Check(s.DeadZone == StickSettings.MaxDeadZone && Find<Slider>(stick, "DeadZone").Value == s.DeadZone && s.Outer == StickSettings.MinOuter && Find<Slider>(stick, "Outer").Value == s.Outer, "the two handles can't cross");
            var range = Find<RangeTrack>(stick, "Range");
            range.Pick(12); range.Pick(93);
            Check(s.DeadZone == 12 && s.Outer == 93, "a click on the track moves the nearest handle");
            pads.Now = new Pad { LX = 15000, LY = 9000 };
            Shoot(w, Path.Combine(folder, "4-sticks.png"));
            Click(Find<RadioButton>(root, "TabTriggers"));
            var trigger = (FrameworkElement)Find<ContentControl>(root, "LeftTrigger").Content;
            Find<RangeTrack>(trigger, "Range").Pick(15); Find<RangeTrack>(trigger, "Range").Pick(80);
            Check(w.Config.Profile.LeftTrigger.Start == 15 && w.Config.Profile.LeftTrigger.End == 80, "same slider for the triggers");
            Click(Find<CheckBox>((FrameworkElement)Find<ContentControl>(root, "RightTrigger").Content, "Instant"));
            Shoot(w, Path.Combine(folder, "5-triggers.png"));
            pads.Now = new Pad();

            Motion.Force = true;
            var pages = new[] { "RulesPage", "SticksPage", "TriggersPage", "ControllersPage", "AppPage" }.Select(n => Find<FrameworkElement>(root, n)).ToArray();
            var line = Find<Border>(root, "TabLine");
            Func<double> at = () => ((TranslateTransform)line.RenderTransform).X;
            double from = at();
            Click(Find<RadioButton>(root, "TabRules"));
            Check(WaitFor(() => pages[0].Opacity < 1 && at() > 1 && at() < from, 200), "changing tab: the page appears while the line slides to its tab");
            Click(Find<RadioButton>(root, "TabApp"));
            Pump(700);
            var tab = Find<RadioButton>(root, "TabApp");
            Check(Math.Abs(at() - tab.TranslatePoint(new Point(), Find<StackPanel>(root, "TabBar")).X) < .5 && Math.Abs(line.ActualWidth - tab.ActualWidth) < .5, "interrupted half way: the line ends under the last tab");
            Check(pages.All(p => p.Opacity == 1 && (p.RenderTransform as TranslateTransform ?? new TranslateTransform()).X == 0), "nothing stays faded or shifted");
            Click(Find<RadioButton>(root, "TabRules"));
            w.SwitchProfile(w.Config.Profiles[1], null);
            w.SwitchProfile(w.Config.Profiles[0], null);
            Pump(700);
            Check(Find<StackPanel>(root, "RuleList").Children.Cast<FrameworkElement>().All(c => c.Opacity == 1), "rules all visible after changing profile twice");
            Click(Find<RadioButton>(root, "ViewMap"));
            w.Edit(w.Rules[0]);
            w.Editor.Escape();
            Pump(700);
            Check(w.Map.Opacity == 1 && w.Map.IsVisible && Find<FrameworkElement>(root, "Pages").Opacity == 1, "rule opened and closed at once: the page is there");
            Motion.Force = false;

            w.SetLanguage(L.French);
            Shoot(w, Path.Combine(folder, "6-map-fr.png"));
            w.Width = 1020; w.Height = 600;
            Shoot(w, Path.Combine(folder, "7-map-small.png"));
            w.Width = 1800; w.Height = 1000;
            Shoot(w, Path.Combine(folder, "8-map-large.png"));
            Click(w.Map.LabelOf("Guide"));
            Click(Find<Button>(ed, "Cancel"));
            Click(Find<Button>(root, "MapProfile"));
            Pump(300);
            var menu = Shown();
            Check(menu != null && menu.Items.Count == 2, "profiles can be changed from the controller view");
            menu.IsOpen = false;
            Click(Find<RadioButton>(root, "TabSticks"));
            Shoot(w, Path.Combine(folder, "9-sticks-fr.png"));
            Check(L.Missing.Count == 0, "no missing translation " + string.Join(" / ", L.Missing));
            w.Close();
        }

        static void Menus(string folder)
        {
            var work = Path.Combine(folder, "app");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var w = OpenWindow(new SafeServices(work) { Pads = new FakePads(), HidHide = new FakeHidHide(), CanHide = () => false, HasBus = () => false, Programs = () => new Dictionary<string, string> { { "Racer", "Racer 2" }, { "Rocket", "Rocket League" } } });
            var root = (FrameworkElement)w.Content;
            var list = Find<StackPanel>(root, "ProfileList");
            Func<int, ContextMenu> open = i =>
            {
                Click(All<Button>(list.Children[i]).First());
                Pump(300);
                return Shown();
            };
            Action<string, FrameworkElement> shoot = (name, menu) =>
            {
                var image = new RenderTargetBitmap((int)menu.ActualWidth + 1, (int)menu.ActualHeight + 1, 96, 96, PixelFormats.Pbgra32);
                image.Render(menu);
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(image));
                using (var s = File.Create(Path.Combine(folder, name))) png.Save(s);
            };
            Action<ContextMenu, string> choose = (menu, text) =>
            {
                var item = menu.Items.Cast<MenuItem>().First(m => ((TextBlock)m.Header).Text.StartsWith(text));
                if (!item.IsEnabled) throw new InvalidOperationException("Disabled: " + text);
                menu.IsOpen = false;
                item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Pump(200);
            };
            Check(Find<TextBlock>(root, "ModeHelp").Text.StartsWith("HidHide must be installed") && !Find<FrameworkElement>(root, "ModeChoice").IsEnabled && Find<RadioButton>(root, "ModeSimple").IsChecked == true, "without HidHide: only simple mode, with the reason");
            var one = open(0);
            Check(one != null && one.Items.Count == 9 && !((MenuItem)one.Items[8]).IsEnabled, "profile menu: the last profile can't be deleted");
            shoot("menu.png", one);
            choose(one, "Duplicate");
            Check(w.Config.Profiles.Count == 2 && w.Config.Profile.Name == "Main (2)", "profile duplicated: " + w.Config.Profile.Name);
            choose(open(1), "Switch on");
            var games = Shown();
            shoot("games.png", games);
            choose(games, "Racer 2");
            Check(w.Config.Profile.Game == "Racer" && w.Config.Profile.GameTitle == "Racer 2", "profile linked to a running game");
            choose(open(1), "Unlink");
            Check(w.Config.Profile.Game == "", "link removed");
            choose(open(1), "Rename");
            var box = All<TextBox>(list).Single();
            box.Text = "Racing";
            box.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(root), 0, System.Windows.Input.Key.Enter) { RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent });
            Pump(50);
            Check(w.Config.Profile.Name == "Racing" && !All<TextBox>(list).Any(), "profile renamed");
            choose(open(1), "Delete");
            Check(w.Config.Profiles.Count == 1, "profile deleted");
            Click(Find<Button>(root, "ToastAction"));
            Check(w.Config.Profiles.Count == 2 && w.Config.Profile.Name == "Racing", "deletion undone");
            Click(Find<Button>(root, "StartButton"));
            Pump(50);
            Check(w.ToastMessage.Contains("ViGEmBus"), "missing driver: clear message");
            Click(Find<RadioButton>(root, "TabControllers"));
            Shoot(w, Path.Combine(folder, "drivers.png"));
            Check(All<Button>(Find<StackPanel>(root, "DriverList")).Count() == 4, "both drivers can be installed, or taken from their official page");
            w.Close();
        }

        class FakeInstaller : Installer
        {
            public readonly List<string> Asked = new List<string>();
            public readonly ManualResetEvent Go = new ManualResetEvent(true);
            public Exception Fail;
            public bool Restart;
            public Action<Driver> Done;

            public override bool Install(Driver d, Action<InstallStep, double> say)
            {
                Asked.Add(d.Name);
                say(InstallStep.Download, .456);
                Go.WaitOne(8000);
                if (Fail != null) throw Fail;
                say(InstallStep.Install, 1);
                Done(d);
                return Restart;
            }
        }

        static void PlayStationLook(string folder)
        {
            var work = Path.Combine(folder, "app");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            var path = Path.Combine(work, "config.json");
            var first = new Config();
            first.Profile.Rules.Add(new Rule { Source = "PAD:A", Target = "A", RateHz = 12 });
            first.Profile.Rules.Add(new Rule { Source = "PAD:Touchpad", Target = "Y", Mode = RuleMode.Remap });
            first.Profile.Rules.Add(new Rule { Source = "PAD:RT", Mode = RuleMode.Recoil, Recoil = "0/20:200, -8/35:400, 5/28:300" });
            first.Save(path);
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Motion.Force = false;
            var pads = new FakePads();
            var hid = new FakeHidHide();
            var outs = new List<FakeOut>();
            var w = OpenWindow(new SafeServices(work) { Pads = pads, HidHide = hid, CanHide = () => true, HasBus = () => true, FrontProcess = () => 1, ProcessName = id => "other", NewPad = kind => { var o = new FakeOut { Kind = kind }; outs.Add(o); return o; } });
            var root = (FrameworkElement)w.Content;
            var ed = w.Editor.Root;
            var view = Find<GamepadView>(root, "PadView");
            Func<ButtonGrid, bool> touch = g => All<ToggleButton>(g).First(k => (string)k.Content == "Touchpad").IsVisible;

            Check(!view.PlayStation && !w.Map.View.PlayStation && w.Map.LabelOf("L4") != null && Find<FrameworkElement>(root, "RearBox").IsVisible, "G7 Pro: Xbox drawing with its rear buttons");
            Click(Find<RadioButton>(root, "TabControllers"));
            Pump(50);
            Check(!Find<FrameworkElement>(root, "LightChoice").IsVisible && Find<TextBlock>(root, "LightHelp").Text.StartsWith("No known command"), "G7 Pro: says that its light can't be changed");
            pads.Vid = Models.Microsoft; pads.Product = 0x0B00;
            Pump(500);
            w.SetLanguage(L.French); w.SetLanguage(L.English);
            Check(Find<TextBlock>(root, "LightHelp").Text.Contains("Xbox Accessories"), "Elite 2: points to the app of Microsoft");

            pads.Vid = Models.Sony; pads.Product = 0x0CE6;
            Check(WaitFor(() => view.PlayStation) && w.Map.View.PlayStation && Find<TextBlock>(root, "PadText").Text == "DualSense (PS5)", "a PS5 controller is plugged in: the drawing follows");
            Check(!Find<FrameworkElement>(root, "RearBox").IsVisible && Find<FrameworkElement>(root, "LightChoice").IsVisible, "no rear buttons, but a light to choose");
            var tiles = All<RadioButton>(Find<Panel>(root, "LightList")).ToList();
            Click(tiles.First(t => (string)t.ToolTip == "Colour #FF4000"));
            Check(pads.Light == Color.FromRgb(255, 0x40, 0), "colour sent at once");
            Shoot(w, Path.Combine(folder, "1-options.png"));
            Find<HueStrip>(root, "LightHue").Pick(120);
            Pump(900);
            Check(pads.Light == Color.FromRgb(0, 255, 0) && Config.Load(path).Light == "#00FF00" && tiles.All(t => t.IsChecked != true), "own colour, saved");
            Click(tiles[0]);
            Check(pads.Light == null, "left alone again");
            Click(tiles.First(t => (string)t.ToolTip == "Colour #0040FF"));

            Click(Find<RadioButton>(root, "TabRules"));
            Pump(50);
            var words = All<TextBlock>(Find<StackPanel>(root, "RuleList")).Select(x => x.Text).ToList();
            Check(words.Contains("Cross") && words.Contains("Touchpad click") && words.Contains("R2") && words.Contains("Recoil"), "rules named like the buttons in hand");
            pads.Now = With(Btn.A, Btn.Left, Btn.LB);
            Shoot(w, Path.Combine(folder, "2-list.png"));
            Click(Find<RadioButton>(root, "ViewMap"));
            pads.Now = With(Btn.B, Btn.Touchpad);
            Pump(50);
            Check(w.Map.ActionOf("Touchpad") != null && w.Map.ActionOf("RT") == "Recoil" && w.Map.LabelOf("Touchpad").IsVisible, "map with the touchpad");
            Shoot(w, Path.Combine(folder, "3-map.png"));
            pads.Now = new Pad();
            var spots = new Dictionary<Btn, Point> { { Btn.Y, new Point(240, 148) }, { Btn.A, new Point(240, 188) }, { Btn.X, new Point(220, 168) }, { Btn.B, new Point(260, 168) }, { Btn.L3, new Point(122, 210) }, { Btn.R3, new Point(198, 210) }, { Btn.Touchpad, new Point(160, 151) }, { Btn.Guide, new Point(160, 200) }, { Btn.View, new Point(99, 139) }, { Btn.Menu, new Point(220, 139) }, { Btn.Up, new Point(80, 154) }, { Btn.Down, new Point(80, 182) }, { Btn.Left, new Point(66, 168) }, { Btn.Right, new Point(94, 168) }, { Btn.LT, new Point(98, 23) }, { Btn.RB, new Point(223, 58) } };
            double size = w.Map.View.ActualHeight / 290;
            Check(spots.All(s => w.Map.View.At(new Point(s.Value.X * size, s.Value.Y * size)) == s.Key) && w.Map.View.RearAt(new Point(141 * size, 272 * size)) == null, "each button of the drawing can be clicked");
            Click(w.Map.LabelOf("Touchpad"));
            Pump(50);
            Check(Find<TextBlock>(ed, "SourceName").Text == "Touchpad click", "a label opens its rule");
            w.Editor.Escape();
            Click(Find<RadioButton>(root, "ViewList"));

            w.Edit(w.Rules[2]);
            Pump(50);
            Check(Find<RadioButton>(ed, "ModeRecoil").IsChecked == true && Find<StackPanel>(ed, "PushRow").IsVisible && !Find<Button>(ed, "AddPause").IsVisible && !Find<ButtonGrid>(ed, "TargetGrid").IsVisible, "recoil rule opened");
            Check(Find<TextBlock>(ed, "SourceHelp").Text == "The game still receives this button." && w.Editor.SummaryText.Contains("3 steps"), "says that the shot is kept: " + w.Editor.SummaryText);
            Shoot(w, Path.Combine(folder, "4-recoil.png"));
            var steps = Find<StackPanel>(ed, "StepList");
            Find<Slider>(ed, "Down").Value = 60;
            Find<Slider>(ed, "Side").Value = -12;
            Pump(30);
            Check(All<TextBlock>(steps).Any(t => t.Text == "down 60%, left 12%") && Find<TextBlock>(ed, "DownText").Text == "down 60%", "sliders change the chosen step");
            Click(Find<Button>(ed, "AddPress"));
            Pump(30);
            Check(steps.Children.Count == 4 && All<TextBlock>(steps).Count(t => t.Text == "until you let go") == 1, "a step added, only the last one lasts");
            Click(Find<Button>(ed, "Preview"));
            Pump(150);
            Shoot(w, Path.Combine(folder, "5-preview.png"));
            Click(Find<RadioButton>(ed, "ModeMacro"));
            Pump(30);
            Check(steps.Children.Count <= 1 && Find<Button>(ed, "AddPause").IsVisible && !Find<StackPanel>(ed, "PushRow").IsVisible, "macro and recoil keep their own steps");
            Click(Find<RadioButton>(ed, "ModeRecoil"));
            Pump(30);
            Check(steps.Children.Count == 4, "nothing lost when going back");

            Click(Find<Button>(ed, "Record"));
            Check(!w.Editor.Muting && w.Editor.HelpText.Contains("hold R2"), "recording leaves the game running: " + w.Editor.HelpText.Split('|')[2]);
            w.Editor.Unfocused();
            Check(w.Editor.Capturing, "and goes on behind the game");
            pads.Now = new Pad { RT = 255, RY = -3000 }; Pump(120);
            pads.Now = new Pad(); Pump(100);
            Check(w.Editor.Capturing, "a single shot is not enough");
            pads.Now = new Pad { RT = 255, RY = -9830 }; Pump(500);
            pads.Now = new Pad { RT = 255, RY = -19660, RX = 3277 }; Pump(500);
            Shoot(w, Path.Combine(folder, "6-recording.png"));
            pads.Now = new Pad();
            Check(WaitFor(() => steps.Children.Count > 0 && w.ToastMessage == "Steps replaced"), "released: the movement becomes steps, " + steps.Children.Count);
            w.Editor.Save();
            Pump(50);
            var saved = RecoilText.Parse(w.Rules[2].Recoil);
            Check(saved.First().Down == 30 && Math.Abs(saved.Last().Down - 60) <= 2 && Math.Abs(saved.Last().Side - 10) <= 2 && RecoilText.Parse(Config.Load(path).Profile.Rules[2].Recoil).Count == saved.Count, "saved as " + w.Rules[2].Recoil);
            w.Edit(w.Rules[2]);
            w.Editor.PasteText("nonsense");
            Check(w.ToastMessage.Contains("recoil steps"), "wrong text refused");
            w.Editor.PasteText("0/20:200, 0/40:100");
            Check(steps.Children.Count == 2, "steps pasted");
            w.Editor.Save();

            pads.Wireless = true;
            Click(Find<Button>(root, "StartButton"));
            Check(WaitFor(() => !w.Busy && w.StatusSummary.StartsWith("Turn the controller off")), "wireless: asks to turn it off, not to unplug it");
            pads.Present = false; WaitFor(() => w.StatusSummary.Contains("not found")); pads.Present = true;
            Check(WaitFor(() => w.StatusSummary.StartsWith("Active")) && outs.Last().Kind == PadKind.Xbox && hid.Last.Pid == 0x0CE6, "PS5 controller seen as an Xbox one");
            pads.Now = new Pad { RT = 255 };
            Check(WaitFor(() => outs.Last().Last.RY < -6000 && outs.Last().Last.RT == 255), "recoil sent to the game");
            pads.Now = new Pad();
            Click(Find<RadioButton>(root, "TabControllers"));
            pads.Gyro = new byte[63]; pads.Gyro[12] = 9;
            Click(Find<RadioButton>(root, "KindPlayStation"));
            Check(WaitFor(() => !w.Busy && outs.Last().Kind == PadKind.PlayStation && outs.Last().Motion != null && outs.Last().Motion[12] == 9), "and as a PS4 one, gyroscope included");
            Check(Find<TextBlock>(root, "KindHelp").Text.Contains("gyroscope"), "said in Options");
            Click(Find<RadioButton>(root, "ModeSimple"));
            WaitFor(() => !w.Busy);
            Click(Find<RadioButton>(root, "TabRules"));
            Pump(50);
            Check(All<TextBlock>(Find<StackPanel>(root, "RuleList")).Any(t => t.Text.StartsWith("In simple mode the game sees two right sticks")), "simple mode: limit of the recoil said on the rule");

            w.SetLanguage(L.French);
            Pump(50);
            Shoot(w, Path.Combine(folder, "7-french.png"));
            w.Edit(w.Rules[2]);
            Click(Find<RadioButton>(root, "TabRules"));
            w.Width = 1020; w.Height = 640;
            Shoot(w, Path.Combine(folder, "8-french-recoil-small.png"));
            Click(Find<RadioButton>(ed, "ModeTurbo"));
            pads.Present = false;
            WaitFor(() => w.StatusSummary.Contains("non détectée"));
            Check(view.PlayStation, "unplugged: the last drawing stays");
            pads.Vid = Models.GameSir; pads.Product = 0x6700; pads.Wireless = false; pads.Present = true;
            Check(WaitFor(() => !view.PlayStation) && ed.IsVisible && w.Map.LabelOf("L4") != null && Find<ButtonGrid>(ed, "SourceGrid").ToolTips.Contains("A"), "back to the G7 Pro while a rule is open: Xbox drawing and names again");
            w.Editor.Escape();
            foreach (var theme in new[] { "light", "plum" })
            {
                Palette.Apply(theme, null);
                pads.Present = false;
                WaitFor(() => w.StatusSummary.Contains("non détectée"));
                pads.Vid = Models.Sony; pads.Product = theme == "light" ? 0x05C4 : 0x0CE6; pads.Present = true;
                WaitFor(() => view.PlayStation && Find<TextBlock>(root, "PadText").Text == Models.Name(Models.Sony, pads.Product));
                Click(Find<RadioButton>(root, "ViewMap"));
                Shoot(w, Path.Combine(folder, "9-" + theme + ".png"));
            }
            Check(L.Missing.Count == 0, "every text exists in French " + string.Join(" / ", L.Missing));
            w.Close();
        }

        // A game that changes controller while buttons are held, with the real driver. Windows is not ready at once.
        static void Swaps()
        {
            HidPads.AllowVirtual = true;
            var hands = new FakePads();
            using (var pads = new Pads())
            using (var host = new Host(new Profile(), hands, () => None, () => new VirtualPad()))
            {
                Func<Pad, bool> seen = p => pads.List().Any(x => { Pad now; return x.IsPlayStation && pads.TryRead(x.Slot, out now) && DualShock.Report(now).SequenceEqual(DualShock.Report(p)); });
                var held = new Pad { LX = 12000, RT = 90 };
                held.Set(Btn.L3, true);
                hands.Now = held;
                Thread.Sleep(300);
                for (int i = 0; i < 6; i++)
                {
                    bool playStation = i % 2 == 0;
                    host.Replace(() => new VirtualPad(playStation ? PadKind.PlayStation : PadKind.Xbox));
                    if (playStation) Check(Await(() => host.Failure != null || seen(held), 6000) && host.Failure == null, "to PS4 with a button held: " + (host.Failure == null ? "the game reads it" : host.Failure.Message));
                    else { Thread.Sleep(700); Check(host.Failure == null, "back to Xbox: " + (host.Failure == null ? "still going" : host.Failure.Message)); }
                    if (host.Failure != null) return;
                }
                var moving = new byte[63];
                moving[13] = 0x21; moving[32] = 1;
                hands.Gyro = moving;
                host.Replace(() => new VirtualPad(PadKind.PlayStation));
                Check(Await(() => pads.List().Any(x => { var m = x.IsPlayStation ? pads.Motion(x.Slot) : null; return m != null && m[13] == 0x21; }), 6000), "the gyroscope goes through, even sent before Windows is ready");
                hands.Gyro = null;
                Await(() => seen(held), 6000);
                // Every state is another one: the last must arrive, whatever was refused on the way.
                for (int i = 0; i < 3000; i++) { hands.Now = new Pad { LX = (short)(i * 10), LT = (byte)i }; if (i % 7 == 0) Thread.Sleep(1); }
                hands.Now = new Pad { LX = -20000 };
                Check(Await(() => seen(hands.Now), 1000) && host.Failure == null, "3000 states in a row: the last one arrives");
            }
        }

        static void SonyLoopback()
        {
            HidPads.AllowVirtual = HidHide.AllowVirtual = true;
            using (var real = new VirtualPad(PadKind.PlayStation))
            using (var pads = new Pads())
            {
                PadInfo found = null;
                for (int i = 0; i < 100 && found == null; i++) { Thread.Sleep(50); found = pads.List().FirstOrDefault(p => p.IsPlayStation); }
                if (found == null) throw new InvalidOperationException("The PS4 controller doesn't show up.");
                Check(found.Slot >= HidPads.FirstSlot && found.Name == "DualShock 4 (PS4)" && !found.Wireless, "PS4 controller found: " + found.Name + ", slot " + found.Slot);
                Func<Pads, int, Pad, bool> reads = (from, slot, p) =>
                {
                    Pad got = new Pad();
                    for (int i = 0; i < 40; i++) { Thread.Sleep(10); if (from.TryRead(slot, out got) && DualShock.Report(got).SequenceEqual(DualShock.Report(p))) return true; }
                    return false;
                };
                // Nothing Steam could take for a click or its own button.
                var shapes = new[] { With(Btn.L3, Btn.Touchpad), With(Btn.View), new Pad { LX = 9000, LY = -300, RX = -1000, LT = 40 }, new Pad() };
                Check(shapes.All(p => { real.Submit(p); return reads(pads, found.Slot, p); }), "buttons, sticks and triggers read");

                byte large = 0, small = 0;
                real.Rumble += (l, s) => { large = Math.Max(large, l); small = Math.Max(small, s); };
                pads.Rumble(found.Slot, 210, 70);
                Thread.Sleep(150);
                pads.Rumble(found.Slot, 0, 0);
                pads.SetLight(found.Slot, Color.FromRgb(10, 200, 30));
                Thread.Sleep(150);
                Check(large == 210 && small == 70, "vibration reaches it: " + large + ", " + small);
                Check(real.LightAsked != null && real.LightAsked.SequenceEqual(new byte[] { 10, 200, 30 }), "so does the colour of the light: " + (real.LightAsked == null ? "none" : BitConverter.ToString(real.LightAsked)));
                var nodes = HidHide.Instances(found);
                Check(nodes.Count > 0 && nodes.All(n => n.Contains("VID_054C")), "HidHide would hide " + string.Join(" and ", nodes));

                using (var other = new Pads())
                using (var host = new Host(new Profile { Rules = { new Rule { Source = "PAD:L3", Mode = RuleMode.Recoil, Recoil = "0/50:100" } } }, new OnlyPad(pads, found.Slot), () => None, () => new VirtualPad(PadKind.PlayStation)))
                {
                    PadInfo seen = null;
                    // The new one is the one that is pulled down when the button of the first is held.
                    real.Submit(With(Btn.L3));
                    for (int i = 0; i < 100 && seen == null; i++) { Thread.Sleep(50); seen = other.List().FirstOrDefault(p => { Pad now; return p.IsPlayStation && other.TryRead(p.Slot, out now) && now.RY < -15000; }); }
                    Check(seen != null, "a game reads the recoil on the virtual PS4 controller");
                    if (seen == null) return;
                    var moving = new byte[63];
                    moving[13] = 0x21; moving[20] = 0x43; moving[32] = 1; moving[34] = 3; moving[35] = 0x55;
                    real.Submit(new Pad(), moving);
                    byte[] got = null;
                    for (int i = 0; i < 40; i++) { Thread.Sleep(10); got = other.Motion(seen.Slot); if (got != null && got[13] == 0x21) break; }
                    Check(got != null && got[13] == 0x21 && got[20] == 0x43 && got[34] == 3 && got[35] == 0x55, "gyroscope and touchpad go through too");
                    Check(host.Failure == null, "no error in the loop");
                }
                real.Dispose();
                Thread.Sleep(600);
                Check(!pads.List().Any(p => p.IsPlayStation), "gone once unplugged");
                Pad left;
                Check(!pads.TryRead(found.Slot, out left), "and no longer read");
            }
            HidPads.AllowVirtual = false;
            using (var ours = new VirtualPad(PadKind.PlayStation))
            using (var pads = new Pads())
            {
                bool taken = false;
                for (int i = 0; i < 40; i++) { Thread.Sleep(50); taken |= pads.List().Any(p => p.IsPlayStation); }
                Check(!taken, "the virtual controller of the tool is never taken for a real one");
            }
        }

        static void Options(string folder)
        {
            var work = Path.Combine(folder, "app");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            var path = Path.Combine(work, "config.json");
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Motion.Force = false;
            bool bus = false, hide = false;
            var pads = new FakePads();
            var hid = new FakeHidHide();
            var outs = new List<FakeOut>();
            var installer = new FakeInstaller { Done = d => { if (d == Driver.ViGEmBus) bus = true; else hide = true; } };
            var w = OpenWindow(new SafeServices(work) { Pads = pads, HidHide = hid, Installer = installer, CanHide = () => hide, HasBus = () => bus, FrontProcess = () => 1, ProcessName = id => "other", NewPad = kind => { var o = new FakeOut { Kind = kind }; outs.Add(o); return o; } });
            var root = (FrameworkElement)w.Content;
            var ed = w.Editor.Root;
            var note = Find<Border>(root, "DriverNote");
            var noteText = Find<TextBlock>(root, "DriverNoteText");
            var install = Find<Button>(root, "InstallDrivers");
            var start = Find<Button>(root, "StartButton");

            Check(note.IsVisible && noteText.Text.StartsWith("Two drivers") && (string)install.Content == "Install both" && Find<TextBlock>(root, "DriverNoteHelp").Text.Contains("14 MB"), "missing drivers: said on the first page, with one button for both");
            Shoot(w, Path.Combine(folder, "1-missing.png"));
            Click(start);
            Pump(50);
            Check(w.ToastMessage.Contains("ViGEmBus") && installer.Asked.Count == 0, "start without the driver: explained, nothing is installed without a click");
            installer.Go.Reset();
            Click(Find<Button>(root, "ToastAction"));
            Check(WaitFor(() => noteText.Text == "Downloading ViGEmBus: 45%") && !install.IsVisible, "progress shown");
            Click(Find<RadioButton>(root, "TabControllers"));
            Shoot(w, Path.Combine(folder, "2-installing.png"));
            w.Close();
            Pump(50);
            Check(w.IsVisible && w.ToastMessage.StartsWith("Wait for"), "closing waits for the end of the installation");
            w.Config.StayOpen = true;
            w.Quit();
            Pump(50);
            Check(w.IsVisible, "and so does Quit");
            w.Config.StayOpen = false;
            installer.Go.Set();
            Check(WaitFor(() => !w.Installing) && installer.Asked.SequenceEqual(new[] { "ViGEmBus", "HidHide" }) && w.ToastMessage == "Installed: ViGEmBus + HidHide", "both installed one after the other");
            Pump(50);
            Check(!note.IsVisible && Find<TextBlock>(root, "ModeHelp").Text.StartsWith("Every setting") && Find<RadioButton>(root, "ModeHidden").IsChecked == true, "usable at once, without opening the tool again");

            hide = false;
            Check(WaitFor(() => note.IsVisible && noteText.Text.StartsWith("HidHide is missing")) && Find<Button>(root, "SkipHidHide").IsVisible, "a driver removed outside the tool is noticed");
            installer.Fail = new OperationCanceledException();
            Click(install);
            Check(WaitFor(() => w.ToastMessage == "Installation of HidHide cancelled.") && install.IsVisible, "refused in Windows: nothing breaks, can be tried again");
            installer.Fail = new InvalidDataException("not the official one");
            Click(install);
            Check(WaitFor(() => w.ToastMessage.StartsWith("HidHide was not installed")) && (string)Find<Button>(root, "ToastAction").Content == "Official page", "failure: says why and offers the official page");
            Click(Find<Button>(root, "SkipHidHide"));
            Pump(50);
            Check(!note.IsVisible && !Config.Load(path).HideRealController, "simple mode chosen instead: the note goes away");
            installer.Fail = null; installer.Restart = true;
            Click(All<Button>(Find<StackPanel>(root, "DriverList")).First());
            Check(WaitFor(() => !w.Installing && w.ToastMessage.StartsWith("Restart Windows")) && note.IsVisible && !Find<FrameworkElement>(root, "ModeChoice").IsEnabled, "Windows must restart first: said, and hiding is not offered yet");
            Shoot(w, Path.Combine(folder, "3-restart.png"));
            Click(Find<Button>(root, "NoteClose"));
            Pump(50);
            Check(!note.IsVisible, "it can be closed");
            w.SetLanguage(L.French);
            Pump(900);
            Check(!note.IsVisible && All<TextBlock>(Find<StackPanel>(root, "DriverList")).Any(t => t.Text.Contains("redémarre")), "and stays closed: " + string.Join(" / ", All<TextBlock>(Find<StackPanel>(root, "DriverList")).Select(t => t.Text).Take(4)));
            w.SetLanguage(L.English);
            hide = true;
            Pump(900);
            hide = false;
            Check(!note.IsVisible, "still closed: nothing new to say");
            Pump(50);
            w.Close();
            Pump(50);

            installer.Restart = false;
            w = OpenWindow(new SafeServices(work) { Pads = pads, HidHide = hid, Installer = installer, CanHide = () => true, HasBus = () => true, FrontProcess = () => 1, ProcessName = id => "other", NewPad = kind => { var o = new FakeOut { Kind = kind }; outs.Add(o); return o; } });
            root = (FrameworkElement)w.Content;
            ed = w.Editor.Root;
            Click(Find<RadioButton>(root, "TabControllers"));
            Click(Find<RadioButton>(root, "ModeHidden"));
            w.Rules.Add(new Rule { Source = "KEY:97", Target = "A+LB", RateHz = 15 });
            w.Rules.Add(new Rule { Source = "PAD:R3", Mode = RuleMode.Macro, Macro = "A:50, -:50, B:80, X:60, Y:90, Touchpad:70" });
            Click(Find<Button>(root, "StartButton"));
            WaitFor(() => !w.Busy);
            pads.Present = false; WaitFor(() => w.StatusSummary.Contains("not found")); pads.Present = true;
            Check(WaitFor(() => w.StatusSummary.StartsWith("Active")) && outs.Last().Kind == PadKind.Xbox, "running, games see an Xbox controller");

            int hides = hid.Hides;
            pads.Now = With(Btn.B);
            Click(Find<RadioButton>(root, "KindPlayStation"));
            Check(WaitFor(() => !w.Busy && outs.Last().Kind == PadKind.PlayStation) && WaitFor(() => outs.Last().Last.IsDown(Btn.B)) && outs[outs.Count - 2].Disposed, "PS4 chosen while running: the game gets the new controller, buttons already down included");
            Check(w.StatusSummary.StartsWith("Active") && hid.Hides == hides && Config.Load(path).PlayStation, "no need to replug, and the choice is saved");
            pads.Now = new Pad();
            Shoot(w, Path.Combine(folder, "4-ps4-options.png"));
            Click(Find<RadioButton>(root, "TabRules"));
            Pump(50);
            Check(All<TextBlock>(Find<StackPanel>(root, "RuleList")).Any(x => x.Text == "\u2715"), "the rules show PS4 symbols");
            Shoot(w, Path.Combine(folder, "5-ps4-rules.png"));
            w.Edit(w.Rules[1]);
            Pump(50);
            var grid = Find<ButtonGrid>(ed, "TargetGrid");
            Check(grid.ToolTips.Contains("Cross") && grid.ToolTips.Contains("Touchpad click") && Find<ButtonGrid>(ed, "SourceGrid").ToolTips.Contains("A"), "buttons to send have PS4 names, the ones you press keep theirs");
            Shoot(w, Path.Combine(folder, "6-ps4-macro.png"));
            w.Editor.Escape();

            Click(Find<RadioButton>(root, "TabControllers"));
            pads.Others.Add(new PadInfo { Slot = 2, Vid = Models.Microsoft, Pid = 0x0B12 });
            Pump(50);
            Check(Find<TextBlock>(root, "PadText").Text == "GameSir G7 Pro", "the model is shown: " + Find<TextBlock>(root, "PadText").Text);
            Check(WaitFor(() => w.SeatCount == 2 && !w.Busy && hid.Last.Pid == 0x0B12, 3000) && Find<FrameworkElement>(root, "PadStrip").IsVisible && Find<TextBlock>(root, "PadText").Text == "GameSir G7 Pro", "another controller plugged in while running: hidden and used too, the first one stays on screen");
            w.ChooseSlot(2);
            Pump(50);
            Check(Find<TextBlock>(root, "PadText").Text == "Xbox Series X|S" && Config.Load(path).Controller == "045E:0B12", "chosen by hand: shown, and remembered");
            Pump(450);
            Check(!w.Report().Contains(Environment.UserName) && w.Report().Contains("3537:6700 GameSir G7 Pro") && w.Report().Contains("045E:0B12 Xbox Series X|S (shown)") && w.Report().Contains("games see: PS4"), "report: useful and nothing personal");
            File.WriteAllText(Path.Combine(folder, "example.txt"), w.Report());
            w.ChooseSlot(0);
            pads.Others.Clear();

            Click(Find<RadioButton>(root, "KindXbox"));
            Check(WaitFor(() => !w.Busy && outs.Last().Kind == PadKind.Xbox), "back to Xbox");
            Click(Find<RadioButton>(root, "TabRules"));
            Pump(50);
            Check(!All<TextBlock>(Find<StackPanel>(root, "RuleList")).Any(x => x.Text == "\u2715"), "and to its names");

            Click(Find<RadioButton>(root, "TabSticks"));
            Pump(50);
            var stick = (FrameworkElement)Find<ContentControl>(root, "LeftStick").Content;
            var curve = Find<CurveView>(stick, "Curve");
            var s = w.Config.Profile.LeftStick;
            curve.Drag(0, .12, .1); curve.Drag(2, .85, 1);
            Check(s.DeadZone == 12 && s.AntiDead == 10 && s.Outer == 85 && Find<Slider>(stick, "DeadZone").Value == 12, "ends of the curve dragged: same as the sliders");
            curve.Drag(1, .5, .35);
            double middle = s.Respond((.12 + .85) / 2);
            Check(s.Curve > 0 && Math.Abs(middle - .35) < .03 && Find<Slider>(stick, "Response").Value == s.Curve, "middle dragged: the response goes through the mouse, " + middle.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
            curve.Drag(1, .5, -3); curve.Drag(1, .5, 9); curve.Drag(0, -5, 0); curve.Drag(2, 7, 1);
            Check(s.Curve == -100 && s.DeadZone == 0 && s.Outer == 100 && s.AntiDead == 0, "dragged far outside: stays within limits");
            curve.Drag(0, .1, 0); curve.Drag(1, .5, .3);
            pads.Now = new Pad { LX = 17000, LY = 9000 };

            var line = Find<StackPanel>(root, "TabBar");
            foreach (var theme in Palette.Themes)
            {
                Click(Find<RadioButton>(root, "TabApp"));
                Click(All<RadioButton>(Find<Panel>(root, "ThemeList")).ElementAt(Array.IndexOf(Palette.Themes, theme)));
                Pump(30);
                Check(((SolidColorBrush)((Panel)root).Background).Color == Palette.Parse(theme.Bg) && ((SolidColorBrush)w.Background).Color == Palette.Parse(theme.Bg), "theme " + theme.Name + ": the whole window follows");
                Find<ScrollViewer>(root, "AppPage").ScrollToVerticalOffset(theme.Light ? 340 : 0);
                Shoot(w, Path.Combine(folder, "7-" + theme.Id + "-options.png"));
                Click(Find<RadioButton>(root, "TabSticks"));
                Shoot(w, Path.Combine(folder, "7-" + theme.Id + "-sticks.png"));
                Click(Find<RadioButton>(root, "TabRules"));
                pads.Now.Set(Btn.Y, true);
                Shoot(w, Path.Combine(folder, "7-" + theme.Id + "-rules.png"));
                pads.Now.Set(Btn.Y, false);
            }
            w.Edit(w.Rules[1]);
            Shoot(w, Path.Combine(folder, "7-light-macro.png"));
            w.Editor.Escape();
            Click(Find<RadioButton>(root, "TabApp"));
            Click(All<RadioButton>(Find<Panel>(root, "ThemeList")).First());
            Click(All<RadioButton>(Find<Panel>(root, "AccentList")).ElementAt(5));
            Check(Palette.Get("Accent") == Palette.Parse(Palette.Accents[4]) && All<RadioButton>(Find<Panel>(root, "AccentList")).Count(r => r.IsChecked == true) == 1, "colour chosen among the ready-made ones");
            Find<HueStrip>(root, "Hue").Pick(265);
            Pump(500);
            var kept = Config.Load(path);
            Check(kept.Theme == "original" && Math.Abs(Palette.Hue(Palette.Parse(kept.Accent)) - 265) < 2 && !All<RadioButton>(Find<Panel>(root, "AccentList")).Any(r => r.IsChecked == true), "a colour of your own, saved: " + kept.Accent);
            Find<ScrollViewer>(root, "AppPage").ScrollToEnd();
            Shoot(w, Path.Combine(folder, "8-own-colour.png"));

            Func<Color> behind = () => ((SolidColorBrush)((Panel)root).Background).Color;
            Func<List<RadioButton>> backs = () => All<RadioButton>(Find<Panel>(root, "BackList")).ToList();
            Click(backs().ElementAt(2));
            Check(behind() == Palette.Parse(Palette.Backgrounds[1]) && backs().Count(r => r.IsChecked == true) == 1 && Find<HueStrip>(root, "BackHue").Hue < 0, "background chosen among the ready-made ones");
            Find<HueStrip>(root, "BackHue").Pick(140);
            Check(Math.Abs(Palette.Hue(behind()) - 140) < 6 && !backs().Any(r => r.IsChecked == true), "background of your own: " + Palette.Text(behind()));
            Find<HueStrip>(root, "BackShade").Pick(0);
            Find<HueStrip>(root, "BackShade").Pick(359);
            Find<HueStrip>(root, "BackShade").Pick(80);
            Check(Math.Abs(Palette.Hue(behind()) - 140) < 6 && Math.Abs(Palette.Split(behind())[2] - .234) < .01, "darker and lighter, the hue stays: " + Palette.Text(behind()));
            Pump(500);
            Check(Config.Load(path).Background == Palette.Text(behind()) && Config.Load(path).Theme == "original", "background saved");
            foreach (var shot in new[] { new double[] { 140, 80 }, new double[] { 25, 45 }, new double[] { 260, 190 }, new double[] { 45, 320 } })
            {
                Find<HueStrip>(root, "BackHue").Pick(shot[0]);
                Find<HueStrip>(root, "BackShade").Pick(shot[1]);
                Click(Find<RadioButton>(root, "TabApp"));
                Find<ScrollViewer>(root, "AppPage").ScrollToVerticalOffset(520);
                Shoot(w, Path.Combine(folder, "8-back-" + shot[0] + "-options.png"));
                Click(Find<RadioButton>(root, "TabRules"));
                Shoot(w, Path.Combine(folder, "8-back-" + shot[0] + "-rules.png"));
            }
            Click(Find<RadioButton>(root, "TabApp"));
            Click(All<RadioButton>(Find<Panel>(root, "ThemeList")).First());
            Check(behind() == Palette.Parse(Palette.Themes[0].Bg) && w.Config.Background == "" && backs()[0].IsChecked == true, "choosing a theme brings its own background back");

            var file = Path.Combine(folder, "backup.json");
            kept.Save(file);
            Click(All<RadioButton>(Find<Panel>(root, "AccentList")).First());
            w.Rules.Clear();
            w.Config.Profile.Names["KEY:97"] = "Changed";
            w.SetLanguage(L.French);
            w.RestoreFile(file).Wait(1);
            Check(WaitFor(() => !w.Busy && w.ToastMessage == "Settings restored") && w.Rules.Count == 2 && w.Config.Accent == kept.Accent && Palette.Get("Accent") != Palette.Parse(Palette.Themes[0].Accent) && L.Language == L.English && !w.Config.Profile.Names.ContainsKey("KEY:97"), "backup restored: rules, names, colours and language");
            Click(Find<Button>(root, "ToastAction"));
            Check(WaitFor(() => !w.Busy && w.Rules.Count == 0) && L.Language == L.French && w.Config.Profile.Names["KEY:97"] == "Changed", "restoring undone");
            w.SetLanguage(L.English);
            File.WriteAllText(file, "{\"Name\":\"X\",\"Rules\":[]}");
            w.RestoreFile(file).Wait(1);
            Pump(50);
            Check(w.ToastMessage.StartsWith("This file doesn't contain the settings") && w.Config.Profiles.Count == 1, "a profile alone is not a backup: refused, nothing lost");

            w.SetLanguage(L.French);
            w.SetKind(PadKind.PlayStation).Wait(1);
            WaitFor(() => !w.Busy);
            w.Width = 1020; w.Height = 600;
            foreach (int y in new[] { 0, 420, 2000 })
            {
                Find<ScrollViewer>(root, "AppPage").ScrollToVerticalOffset(y);
                Shoot(w, Path.Combine(folder, "9-fr-small-" + y + ".png"));
            }
            Check(L.Missing.Count == 0, "no missing translation " + string.Join(" / ", L.Missing));
            w.Close();
            Pump(50);
            Labels.PlayStation = false;
        }

        static void Detection()
        {
            var pads = new FakePads();
            Func<int, int, int, PadInfo> at = (slot, vid, pid) => new PadInfo { Slot = slot, Vid = vid, Pid = pid };
            PadInfo series = at(0, 0x045E, 0x0B12), g7 = at(1, 0x3537, 0x6700), made = at(2, 0x045E, 0x028E), hori = at(3, 0x0F0D, 0x0063);
            Check(pads.Choose(new[] { series, g7, made }) == g7 && pads.Choose(new[] { made, series }) == series && pads.Choose(new[] { hori }) == hori && pads.Choose(new[] { made }) == null, "GameSir first, then any Xbox controller, never a virtual one");
            Check(pads.Claim("one", 1) && !pads.Claim("two", 1) && pads.Choose(new[] { g7, series }) == series && pads.Choose(new[] { g7, series }, "one") == g7, "a controller that someone plays with is not free");
            pads.Release("one");
            Check(!g7.SameModel(at(1, 0x3537, 0x1050)) && g7.SameModel(at(0, 0x3537, 0x090B)) && g7.Model == at(0, 0x3537, 0x090B).Model && at(1, 0x3537, 0x1050).Name == "GameSir Tarantula Pro", "one GameSir controller is not another, but it stays itself in another mode");
            pads.Real360 = true;
            Check(pads.Choose(new[] { made }) == made && pads.Choose(new[] { made, hori }) == hori, "a real Xbox 360 controller is accepted");
            pads.AddOwn(2);
            Check(pads.Choose(new[] { made }) == null, "the tool never reads its own virtual controller");
            Check(series.Name == "Xbox Series X|S" && g7.Name == "GameSir G7 Pro" && hori.Name == "Hori controller" && at(0, 0x1234, 1).Name == "Xbox compatible controller" && Models.NameOf("3537:1010") == "GameSir G7 SE", "names of the controllers");
            Check(at(0, 0x3537, 0x100A).InStandardMode && !g7.InStandardMode && !series.InStandardMode && !at(0, 0x3537, 0x1010).InStandardMode, "advanced mode only matters for the G7 Pro");

            int v, p;
            Check(DeviceTree.TryId(@"HID\VID_045E&PID_02FF&IG_00\8&1&0&0000", out v, out p) && v == 0x45E && p == 0x2FF && DeviceTree.TryId(@"BTHLEDEVICE\{00001812-0000-1000-8000-00805F9B34FB}_DEV_VID&02045E_PID&0B13_REV&0509_1\9", out v, out p) && v == 0x45E && p == 0xB13 && !DeviceTree.TryId(@"ACPI\PNP0303\4", out v, out p), "USB and Bluetooth identifiers");
            Check(DeviceTree.Only(new[] { @"USB\VID_3537&PID_090B\7" }) == 0x3537090B && DeviceTree.Only(new[] { @"USB\VID_3537&PID_090B\7", @"USB\VID_045E&PID_0B12\8" }) == 0 && DeviceTree.Only(new string[] { null }) == 0 && DeviceTree.Only(None) == 0, "controller behind the shared Xbox One ID");
            // As Windows 11 places the G7 Pro.
            var above = new Dictionary<string, string>
            {
                { @"HID\VID_045E&PID_02FF&IG_00\7&3&0&0000", @"USB\VID_045E&PID_02FF&IG_00\00&00&0000096D47" }, { @"USB\VID_045E&PID_02FF&IG_00\00&00&0000096D47", @"USB\VID_3537&PID_090B\0000096D47" },
                { @"USB\VID_3537&PID_090B\0000096D47", @"USB\ROOT_HUB30\4&3&0&0" }, { @"HID\VID_045E&PID_02FF&IG_00\8", @"USB\VID_045E&PID_02FF&IG_00\9" }
            };
            Func<string, string> up = id => above.ContainsKey(id) ? above[id] : null;
            Check(DeviceTree.Only(new[] { DeviceTree.Above(above.Keys.First(), up) }) == 0x3537090B && DeviceTree.Above(@"HID\VID_045E&PID_02FF&IG_00\8", up) == null, "even with one more device in between");
            var chains = new List<List<string>>
            {
                new List<string> { @"HID\VID_3537&PID_6700&MI_00&IG_00\1", @"USB\VID_3537&PID_6700&MI_00\2" },
                new List<string> { @"HID\VID_045E&PID_02FF&IG_00\3", @"USB\VID_045E&PID_0B12\4" },
                new List<string> { @"HID\VID_054C&PID_0CE6&MI_03\5" }
            };
            Check(HidHide.Pick(chains, g7).Single() == chains[0] && HidHide.Pick(chains, series).Single() == chains[1], "hiding: only the controller in use, found through its parent when Windows renames it");
            Check(HidHide.Pick(chains, at(0, 0x045E, 0x02EA)).Count == 0 && HidHide.Pick(chains, at(0, 0x3537, 0x1050)).Count == 0, "hiding: never another controller of the same maker");
            var nameless = new List<List<string>> { new List<string> { @"HID\VID_045E&PID_02FF&IG_00\3", @"USB\VID_0F0D&PID_9999\4" }, chains[2] };
            Check(HidHide.Pick(chains, hori).Count == 0 && HidHide.Pick(chains.Skip(1).ToList(), hori).Count == 0 && HidHide.Pick(nameless, hori).Single() == nameless[0], "hiding: an unknown one only when there is no doubt");
            Together();

            pads = new FakePads { Real360 = true };
            pads.Others.Add(at(3, 0x045E, 0x0B12));
            using (var host = new Host(new Profile(), pads, () => None, () => { pads.Others.Add(at(1, 0x045E, 0x028E)); return new FakeOut(); }))
            {
                Thread.Sleep(350);
                Check(pads.IsOwn(1) && host.Slot == 0, "the slot of the virtual controller is recognised");
                pads.Present = false;
                Thread.Sleep(700);
                Check(host.Slot < 0, "unplugged: the tool waits for it instead of taking someone else's controller");
                pads.Product = 0x100A;
                pads.Present = true;
                Thread.Sleep(400);
                Check(host.Slot == 0 && host.Reconnections == 1 && host.Current.Pid == 0x100A, "plugged back in, in another mode: found in less than half a second");
                pads.Others.RemoveAll(o => o.Slot == 1);
                host.Replace(() => new FakeOut { Kind = PadKind.PlayStation });
                Thread.Sleep(300);
                Check(!pads.IsOwn(1) && host.Failure == null, "a PS4 controller takes no slot");
            }
        }

        static void PlayStation()
        {
            Func<Pad, string> hex = p => BitConverter.ToString(DualShock.Report(p));
            Check(hex(new Pad()) == "80-80-80-80-08-00-00-00-00", "PS4: at rest " + hex(new Pad()));
            Check(hex(new Pad { LX = 32767, LY = 32767, RX = -32768, RY = -32768 }) == "FF-00-00-FF-08-00-00-00-00", "PS4: sticks, up is up");
            Check(hex(With(Btn.A)).Substring(12, 2) == "28" && hex(With(Btn.B)).Substring(12, 2) == "48" && hex(With(Btn.X)).Substring(12, 2) == "18" && hex(With(Btn.Y)).Substring(12, 2) == "88", "PS4: A cross, B circle, X square, Y triangle");
            Check(hex(With(Btn.Up, Btn.Right)).Substring(13, 1) == "1" && hex(With(Btn.Down)).Substring(13, 1) == "4" && hex(With(Btn.Left, Btn.Up)).Substring(13, 1) == "7" && hex(With(Btn.Left, Btn.Right)).Substring(13, 1) == "8" && hex(With(Btn.Left, Btn.Right, Btn.Down)).Substring(13, 1) == "4", "PS4: eight directions, opposite ones cancel out");
            Check(hex(With(Btn.LT, Btn.LB, Btn.View, Btn.L3)).EndsWith("08-55-00-FF-00") && hex(With(Btn.RT, Btn.RB, Btn.Menu, Btn.R3)).EndsWith("08-AA-00-00-FF"), "PS4: L1 L2 L3 Share, R1 R2 R3 Options");
            Check(hex(With(Btn.Guide, Btn.Touchpad)).Substring(18, 2) == "03" && hex(new Pad { LT = 40 }).EndsWith("08-04-00-28-00"), "PS4: PS button, touchpad, trigger half way");
            Check(!new Pad { Buttons = 0xF7FF }.IsDown(Btn.Touchpad) && MacroText.Format(MacroText.Parse("touchpad:50")) == "Touchpad:50", "the touchpad can be used in a macro");
        }

        static void Colours()
        {
            var weak = new List<string>();
            foreach (var t in Palette.Themes)
                foreach (var accent in new[] { "" }.Concat(Palette.Accents).Concat(new[] { "#000000", "#FFFFFF", "#2030A0" }))
                {
                    Palette.Apply(t.Id, accent);
                    Action<string, string, double> need = (a, b, min) => { double c = Palette.Contrast(Palette.Get(a), Palette.Get(b)); if (c < min) weak.Add(t.Id + " " + accent + " " + a + "/" + b + " " + c.ToString("0.0")); };
                    foreach (var back in new[] { "Bg", "Surface" }) { need("Text", back, 7); need("Muted", back, 4.5); need("Amber", back, 4.4); need("Red", back, 4.4); need("Rule", back, 4.4); need("Neutral", back, 4.5); }
                    foreach (var face in new[] { "FaceA", "FaceB", "FaceX", "FaceY", "Pink" }) need(face, "Raised", 3.8);
                    need("Accent", "Surface", 4.4); need("OnLight", "Accent", 4.4); need("OnLight", "Text", 7);
                }
            Check(weak.Count == 0, "every theme stays readable with any colour " + string.Join(", ", weak.Distinct().Take(8)));
            int tried = 0;
            foreach (var back in Palette.Backgrounds.Concat(new[] { "#000000", "#FFFFFF", "#777777", "#FF0000", "#0000FF" }).Concat(Enumerable.Range(0, 12 * 25).Select(i => Palette.Text(Palette.FromHue(i % 12 * 30, .45 + i % 3 * .25, .02 + i / 12 * .04)))))
                foreach (var accent in new[] { "", "#000000", "#FFFFFF", back })
                {
                    Palette.Apply(null, accent, back);
                    tried++;
                    Action<string, string, double> need = (a, b, min) => { double c = Palette.Contrast(Palette.Get(a), Palette.Get(b)); if (c < min) weak.Add(back + " " + accent + " " + a + "/" + b + " " + c.ToString("0.0")); };
                    foreach (var b in new[] { "Bg", "Surface", "Raised" }) foreach (var a in new[] { "Text", "Muted", "Amber", "Red", "Rule", "Neutral", "FaceA", "FaceB", "FaceX", "FaceY", "Pink" }) need(a, b, 4.4);
                    need("Text", "Surface", 7); need("Accent", "Surface", 4.4); need("Accent", "Bg", 2.95); need("OnLight", "Accent", 4); need("OnLight", "Text", 7);
                    if (Palette.Get("Bg") != Palette.Parse(back)) weak.Add(back + " changed");
                }
            Check(weak.Count == 0, "readable on any background, " + tried + " tried " + string.Join(", ", weak.Distinct().Take(8)));
            Check(new[] { "#0E1013", "#3A7F10", "#F3EADB", "#FF0000", "#808080" }.All(x => { var h = Palette.Split(Palette.Parse(x)); return Palette.Text(Palette.FromHue(h[0], h[1], h[2])) == x; }), "a colour taken apart and put back is the same");
            Palette.Apply(null, null);
            Check(Palette.Text(Palette.Get("Accent")) == "#3DD68C" && Palette.Text(Palette.Get("Rule")) == "#8AB4FF", "original colours unchanged");
            Check(Enumerable.Range(0, 24).All(i => Math.Abs(Palette.Hue(Palette.FromHue(i * 15)) - i * 15) < 1.5), "colour strip: the colour is the one under the mouse");
            var c2 = Config.Parse("{\"Theme\":\"nope\",\"Accent\":\"red\",\"Background\":\"blue\",\"Controller\":null}");
            Check(c2.Theme == "original" && c2.Accent == "" && c2.Background == "" && c2.Controller == "", "unknown theme or colour in the file: original look");
        }

        class LocalInstaller : Installer
        {
            public int Code;
            public string Ran;
            public bool Locked;
            protected override int Run(string path, string arguments)
            {
                Ran = File.ReadAllText(path);
                try { File.WriteAllText(path, "x"); } catch (IOException) { Locked = true; }
                return Code;
            }
        }

        static void Installing()
        {
            var file = Path.GetTempFileName();
            try
            {
                File.WriteAllText(file, "installer");
                Func<string, Driver> driver = hash => new Driver { Name = "X", File = "x.exe", Address = new Uri(file).AbsoluteUri, Bytes = 9, Sha256 = hash };
                string right;
                using (var s = File.OpenRead(file)) right = Installer.Hash(s);
                var steps = new List<InstallStep>();
                double last = 0;
                var i = new LocalInstaller();
                Check(!i.Install(driver(right), (step, part) => { steps.Add(step); if (step == InstallStep.Download) last = part; }) && i.Ran == "installer" && last == 1 && steps.Distinct().Count() == 3, "driver downloaded, checked, then installed");
                Check(i.Locked, "the checked file can't be replaced before it runs");
                i = new LocalInstaller { Code = 3010 };
                Check(i.Install(driver(right), (step, part) => { }), "restart needed: reported");
                Func<Installer, Driver, Type> thrown = (x, d) => { try { x.Install(d, (step, part) => { }); return null; } catch (Exception e) { return e.GetType(); } };
                i = new LocalInstaller();
                Check(thrown(i, driver(new string('0', 64))) == typeof(InvalidDataException) && i.Ran == null, "another file than the official one: never started");
                Check(thrown(new LocalInstaller { Code = 1223 }, driver(right)) == typeof(OperationCanceledException) && thrown(new LocalInstaller { Code = 1602 }, driver(right)) == typeof(OperationCanceledException) && thrown(new LocalInstaller { Code = 1603 }, driver(right)) == typeof(InvalidOperationException), "cancelled or failed installation");
                File.WriteAllText(file, "installer, and much more behind it");
                i = new LocalInstaller();
                Check(thrown(i, driver(right)) == typeof(InvalidDataException) && i.Ran == null, "a file that is too long is refused");
                Check(!Directory.GetDirectories(Path.GetTempPath(), "g7-*").Any(d => File.Exists(Path.Combine(d, "x.exe"))), "nothing left behind");
                Check(new[] { Driver.ViGEmBus, Driver.HidHide }.All(d => d.Address.StartsWith("https://github.com/nefarius/") && d.Address.EndsWith("/" + d.File) && d.Sha256.Length == 64), "official addresses");
            }
            finally { File.Delete(file); }
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint create, uint flags, IntPtr template);

        // Reads and shakes the virtual controller the way a game does.
        static void RealPlayStation()
        {
            string before = Slots();
            Check(FindRaw("VID_054C&PID_05C4", 2, true) == IntPtr.Zero, "no PS4 controller at first");
            using (var pad = new VirtualPad(PadKind.PlayStation))
            {
                IntPtr device = IntPtr.Zero;
                for (int i = 0; i < 100 && device == IntPtr.Zero; i++) { Thread.Sleep(50); device = FindRaw("VID_054C&PID_05C4", 2, true); }
                Check(device != IntPtr.Zero, "Windows sees a DualShock 4");
                Check(Slots() == before, "it takes no Xbox slot: " + Slots());
                var nodes = DeviceTree.Known(@"USB\VID_054C&PID_05C4&REV_0100", true);
                Check(nodes.Count == 1 && nodes.All(DeviceTree.IsVirtual), "recognised as virtual: " + string.Join(", ", nodes.Select(n => n + " in " + DeviceTree.Parent(n))));
                byte large = 0, small = 0;
                pad.Rumble += (l, s) => { large = Math.Max(large, l); small = Math.Max(small, s); };
                using (var handle = CreateFileW(RawName(device), 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
                using (var game = new FileStream(handle, FileAccess.ReadWrite, 1))
                {
                    Func<Pad, string> read = p =>
                    {
                        pad.Submit(p);
                        var got = new byte[64];
                        var reading = System.Threading.Tasks.Task.Run(() => { for (int i = 0; i < 40; i++) game.Read(got, 0, 64); });
                        return reading.Wait(3000) ? BitConverter.ToString(got, 0, 10) : "nothing";
                    };
                    foreach (var p in new[] { new Pad(), With(Btn.A, Btn.Up), With(Btn.Guide, Btn.Touchpad, Btn.RB), new Pad { LX = 32767, LY = 32767, RX = -9000, RT = 200 } })
                    {
                        var got = read(p);
                        var bytes = DualShock.Report(p);
                        // The upper bits of the 7th byte are a counter.
                        var wanted = "01-" + BitConverter.ToString(bytes);
                        Check(got.Length == wanted.Length && got.Remove(21, 2) == wanted.Remove(21, 2) && (Convert.ToByte(got.Substring(21, 2), 16) & 3) == (bytes[6] & 3), "a game reads what was sent: " + got);
                    }
                    var shake = new byte[32];
                    shake[0] = 5; shake[1] = 7; shake[4] = 60; shake[5] = 220;
                    game.Write(shake, 0, shake.Length);
                    Thread.Sleep(200);
                    Check(large == 220 && small == 60, "vibration of the game received: strong " + large + ", weak " + small);
                }
            }
            Thread.Sleep(700);
            Check(FindRaw("VID_054C&PID_05C4", 2, true) == IntPtr.Zero, "gone once closed");
        }

        static string RawName(IntPtr device)
        {
            var name = new char[512];
            uint length = 512;
            GetDeviceName(device, 0x20000007, name, ref length);
            return new string(name).TrimEnd('\0');
        }

        static ContextMenu Shown()
        {
            return PresentationSource.CurrentSources.Cast<PresentationSource>().Select(x => x.RootVisual).Where(x => x != null).SelectMany(x => All<ContextMenu>(x)).LastOrDefault(m => m.IsOpen);
        }

        static void StartUp()
        {
            var clock = Stopwatch.StartNew();
            MainWindow w = null;
            string status = null;
            double cpu = -1, shownAfter = 0;
            int second = -1;
            bool tucked = false, back = false, away = false;
            Program.Run("MoreBetter-test", () =>
            {
                w = new MainWindow(new Services(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings")) { Covered = x => true }) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = 0 };
                w.ContentRendered += (s, e) =>
                {
                    shownAfter = clock.Elapsed.TotalMilliseconds;
                    w.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                    {
                        Pump(1500);
                        status = w.StatusSummary;
                        var me = Process.GetCurrentProcess();
                        var before = me.TotalProcessorTime;
                        Pump(5000);
                        me.Refresh();
                        cpu = (me.TotalProcessorTime - before).TotalMilliseconds / 5000 * 100;
                        w.Config.MinimizeToTray = true;
                        w.WindowState = WindowState.Minimized;
                        Pump(300);
                        tucked = !w.IsVisible;
                        var again = Process.Start(new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location, "--start-again") { UseShellExecute = false });
                        WaitFor(() => again.HasExited, 8000);
                        second = again.HasExited ? again.ExitCode : -2;
                        back = WaitFor(() => w.IsVisible && w.WindowState == WindowState.Normal, 2000);
                        w.Config.StayOpen = true;
                        w.Close();
                        Pump(300);
                        away = !w.IsVisible;
                        again = Process.Start(new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location, "--start-again") { UseShellExecute = false });
                        WaitFor(() => again.HasExited, 8000);
                        away &= WaitFor(() => w.IsVisible, 2000);
                        w.Quit();
                    }));
                };
                return w;
            });
            report.Add("status shown: " + status);
            Check(status != null, "the tool opens, window ready in " + shownAfter.ToString("0") + " ms");
            Check(cpu >= 0 && cpu < 10, "idle behind a game: " + cpu.ToString("0.0") + " % of one core");
            Check(tucked, "minimized next to the clock");
            Check(second == 0 && back, "starting the tool again brings the open window back");
            Check(away, "closed with the background option: still there, back when started again, and Quit ends it");
        }

        static void Full(string folder)
        {
            IntPtr keys = FindRaw("VID_3537&PID_6700&MI_01&COL01", 1, true);
            if (keys == IntPtr.Zero) throw new InvalidOperationException("G7 Pro missing or not in advanced mode.");
            var services = new Services(AppDomain.CurrentDomain.BaseDirectory);
            if (File.Exists(Path.Combine(services.Folder, "config.json"))) throw new InvalidOperationException("Run this from a copy: config.json already exists here.");
            // Only LB and LT are pressed so nothing gets clicked on the desktop.
            var c = new Config();
            c.Profile.Rules.Add(new Rule { Source = "KEY:97", Target = "LB" });
            c.Profile.Rules.Add(new Rule { Source = "KEY:98", Target = "LT" });
            c.Save(Path.Combine(services.Folder, "config.json"));
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var w = OpenWindow(services);
            var used = Used();
            var starting = w.StartAsync();
            try
            {
                Check(WaitFor(() => !w.Busy, 15000), "started");
                int slot = WaitNew(used);
                if (slot < 0) throw new InvalidOperationException("No virtual controller: " + w.StatusSummary + " " + w.ToastMessage);
                foreach (var pair in new[] { Tuple.Create((ushort)97, Btn.LB), Tuple.Create((ushort)98, Btn.LT) })
                {
                    w.Raw.Process(Message(1, keys, Key(pair.Item1, false)));
                    var presses = Watch(slot, pair.Item2, 1000);
                    Check(presses.Count >= 11 && presses.Count <= 13, "key " + pair.Item1 + " held for 1 s: " + presses.Count + " presses of " + pair.Item2 + " read by a game (expected 12)");
                    w.Raw.Process(Message(1, keys, Key(pair.Item1, true)));
                    Pump(100);
                    Pad p; XInput.TryRead(slot, out p);
                    Check(!p.IsDown(pair.Item2), "stops when released");
                }
                Check(w.StatusSummary.Contains("Unplug the controller, then plug"), "the window asks to replug the controller");
                w.Host.NoteReconnection();
                Check(WaitFor(() => w.StatusSummary.StartsWith("Active"), 8000), "after replugging: the window becomes active");
                var seen = SeenByGame();
                Check(!seen.Contains("3537"), "a game only sees the virtual controller: " + seen);
            }
            finally { w.Close(); }
            Check(!services.HidHide.HasPendingUndo, "clean stop");
        }

        static List<int> Used()
        {
            Pad ignored;
            return Enumerable.Range(0, 4).Where(i => XInput.TryRead(i, out ignored)).ToList();
        }

        // ViGEm's own index is wrong next to the G7 Pro's driver.
        static int WaitNew(List<int> before)
        {
            for (int i = 0; i < 100; i++)
            {
                var now = Used().Except(before).ToList();
                if (now.Count == 1) { Thread.Sleep(200); return now[0]; }
                Thread.Sleep(50);
            }
            return -1;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetRawInputDeviceList(byte[] list, ref uint count, uint size);
        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetRawInputDeviceInfoW", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern uint GetDeviceName(IntPtr h, uint cmd, char[] data, ref uint size);

        // The keys sent by the rear buttons of the G7 Pro, or simulated ones.
        static IntPtr RearKeys()
        {
            var keys = FindRaw("VID_3537&PID_6700&MI_01&COL01", 1, true);
            if (keys != IntPtr.Zero) return keys;
            report.Add("note  no G7 Pro in advanced mode: its rear buttons are simulated");
            return RawInput.Simulated = new IntPtr(0x7FFF0001);
        }

        static IntPtr FindRaw(string text, uint type, bool wanted)
        {
            uint n = 0;
            GetRawInputDeviceList(null, ref n, 16);
            var list = new byte[16 * n];
            GetRawInputDeviceList(list, ref n, 16);
            for (int i = 0; i < n; i++)
            {
                if (BitConverter.ToUInt32(list, i * 16 + 8) != type) continue;
                var h = (IntPtr)BitConverter.ToInt64(list, i * 16);
                var name = new char[512];
                uint len = 512;
                GetDeviceName(h, 0x20000007, name, ref len);
                if ((new string(name).ToUpperInvariant().Contains(text)) == wanted) return h;
            }
            return IntPtr.Zero;
        }

        static byte[] Message(uint type, IntPtr device, byte[] body)
        {
            var d = new byte[24 + body.Length];
            BitConverter.GetBytes(type).CopyTo(d, 0);
            BitConverter.GetBytes(d.Length).CopyTo(d, 4);
            BitConverter.GetBytes(device.ToInt64()).CopyTo(d, 8);
            body.CopyTo(d, 24);
            return d;
        }

        static byte[] Report(params byte[] report)
        {
            return BitConverter.GetBytes(report.Length).Concat(BitConverter.GetBytes(1)).Concat(report).ToArray();
        }

        static byte[] Key(ushort vk, bool up)
        {
            var b = new byte[16];
            b[2] = (byte)(up ? 1 : 0);
            BitConverter.GetBytes(vk).CopyTo(b, 6);
            return b;
        }

        // Recorded from the G7 Pro's right rear button.
        static readonly byte[] RearRightPress = { 0x02, 0xB7, 0x00, 0x00, 0x00 }, RearRightRelease = { 0x02, 0x00, 0x00, 0x00, 0x00 };

        static void Signals()
        {
            IntPtr media = FindRaw("VID_3537&PID_6700&MI_01&COL02", 2, true), keys = FindRaw("VID_3537&PID_6700&MI_01&COL01", 1, true), other = FindRaw("VID_3537", 1, false);
            if (media == IntPtr.Zero || keys == IntPtr.Zero) throw new InvalidOperationException("G7 Pro missing or not in advanced mode.");
            var raw = new RawInput();
            raw.Process(Message(2, media, Report(RearRightPress)));
            Check(raw.Down.SequenceEqual(new[] { "MEDIA:183" }), "real press of the right rear button recognised: " + string.Join(",", raw.Down.Select(Labels.Source)));
            var p = new Engine(new[] { new Rule { Source = "MEDIA:183", Target = "RT" } }).Tick(0, new Pad(), raw.Down);
            Check(p.IsDown(Btn.RT), "a rule on that button is triggered");
            raw.Process(Message(2, media, Report(RearRightRelease)));
            Check(raw.Down.Count == 0, "release recognised");
            raw.Process(Message(1, keys, Key(0x61, false)));
            raw.Process(Message(1, keys, Key(0x62, false)));
            Check(raw.Down.Contains("KEY:97") && raw.Down.Contains("KEY:98"), "two buttons assigned to the numpad, held together");
            raw.Process(Message(1, keys, Key(0x61, true)));
            raw.Process(Message(1, keys, Key(0x62, true)));
            Check(raw.Down.Count == 0, "keys released");
            Gyroscope(raw);
            raw.Process(Message(1, keys, Key(0x23, false)));
            Check(raw.Down.SequenceEqual(new[] { "KEY:97" }), "Num Lock off: numpad 1 is still numpad 1");
            raw.Process(Message(1, keys, Key(0x61, true)));
            Check(raw.Down.Count == 0, "released after Num Lock is back on");
            var end = Key(0x23, false); end[2] = 2;
            raw.Process(Message(1, keys, end));
            Check(raw.Down.SequenceEqual(new[] { "KEY:35" }), "the real End key is still the End key");
            raw.Clear();
            raw.Process(Message(2, media, Report(RearRightPress)));
            raw.Forget(media);
            Check(raw.Down.Count == 0, "controller unplugged with a button down: nothing stays stuck");
            raw.Clear();
            raw.Follow(new PadInfo { Vid = 0x0F0D, Pid = 0x0063 });
            raw.Process(Message(1, keys, Key(0x61, false)));
            Check(raw.Down.Count == 0, "another controller in use: the keys of this one are ignored");
            raw.Follow(new PadInfo { Vid = Models.GameSir, Pid = 0x6700 });

            var real = new Pads().Find();
            // A running copy of the tool hides it from this one.
            if (real == null && Process.GetProcessesByName(MainWindow.AppName).Length > 1) report.Add("skip  the real controller: hidden by the tool that is running");
            else Check(real != null && real.Name == "GameSir G7 Pro" && !real.InStandardMode, "the real controller is found and recognised: " + (real == null ? "none" : real.Id + " " + real.Name));
            if (HidHide.Installed && real != null)
            {
                var nodes = HidHide.Instances(real);
                Check(nodes.Count == 2 && nodes.All(n => n.Contains("VID_3537") && n.Contains("MI_00") && !DeviceTree.IsVirtual(n)), "HidHide would hide its gamepad only, not its keyboard: " + string.Join(", ", nodes.Select(n => n.Substring(0, n.LastIndexOf('\\')))));
            }
            if (other != IntPtr.Zero)
            {
                raw.Process(Message(1, other, Key(0x61, false)));
                Check(raw.Down.Count == 0, "the same key on the real keyboard is ignored");
            }
        }

        // Another list of controllers, reduced to one of them.
        class OnlyPad : Pads
        {
            readonly Pads from;
            readonly int slot;
            public OnlyPad(Pads from, int slot) { this.from = from; this.slot = slot; }
            public override List<PadInfo> List() { return from.List().Where(p => p.Slot == slot).ToList(); }
            public override bool TryRead(int s, out Pad pad) { return from.TryRead(s, out pad); }
            public override byte[] Motion(int s) { return from.Motion(s); }
            public override void Rumble(int s, byte large, byte small) { from.Rumble(s, large, small); }
        }

        class OneSlot : Pads
        {
            readonly Func<int> slot;
            public OneSlot(Func<int> slot) { this.slot = slot; }
            public override List<PadInfo> List() { Pad ignored; return slot() < 0 || !XInput.TryRead(slot(), out ignored) ? new List<PadInfo>() : new List<PadInfo> { new PadInfo { Slot = slot(), Vid = Models.Microsoft, Pid = Models.Xbox360 } }; }
            protected override bool HasRealXbox360() { return true; }
        }

        static void Loopback()
        {
            report.Add("before: " + Slots());
            var used = Used();
            using (var fake = new VirtualPad())
            {
                int inSlot = WaitNew(used);
                if (inSlot < 0) throw new InvalidOperationException("The simulated controller doesn't show up: " + Slots());
                used = Used();
                Check(inSlot >= 0, "simulated controller created (slot " + inSlot + ")");
                var rules = new[] { new Rule { Source = "PAD:LB", Target = "LB", RateHz = 10 } };
                using (var host = new Host(new Profile { Rules = rules.ToList() }, new OneSlot(() => inSlot), () => None, () => new VirtualPad()))
                {
                    int outSlot = WaitNew(used);
                    if (outSlot < 0) throw new InvalidOperationException("The virtual controller doesn't show up: " + Slots());
                    Check(outSlot >= 0 && outSlot != inSlot, "virtual controller created (slot " + outSlot + ")");

                    var sticks = new Pad { LT = 7, LX = 900, LY = -900, RX = 500, RY = -500 };
                    fake.Submit(sticks);
                    Thread.Sleep(100);
                    Pad got; XInput.TryRead(outSlot, out got);
                    Check(got.SameAs(sticks), "sticks and triggers passed on unchanged");

                    fake.Submit(With(Btn.LB));
                    var presses = Watch(outSlot, Btn.LB, 2000);
                    fake.Submit(new Pad());
                    var gaps = presses.Zip(presses.Skip(1), (a, b) => b - a).ToList();
                    Check(presses.Count >= 19 && presses.Count <= 21, "real turbo 10/s for 2 s: " + presses.Count + " presses");
                    if (gaps.Count > 0) Check(gaps.All(g => Math.Abs(g - 100) < 20), string.Format("regularity: {0:0.0} to {1:0.0} ms between presses (expected 100)", gaps.Min(), gaps.Max()));
                    Thread.Sleep(100);
                    XInput.TryRead(outSlot, out got);
                    Check(!got.IsDown(Btn.LB), "the turbo stops when released");

                    host.SetProfile(new Profile { Rules = { new Rule { Source = "PAD:LB", Mode = RuleMode.Macro, Trigger = TriggerMode.Once, Macro = "LB:60, -:60, LB:60" } } });
                    fake.Submit(With(Btn.LB));
                    presses = Watch(outSlot, Btn.LB, 600);
                    fake.Submit(new Pad());
                    Check(presses.Count == 2 && Math.Abs(presses[1] - presses[0] - 120) < 20, "real macro: " + presses.Count + " presses");

                    byte large = 0, small = 0;
                    fake.Rumble += (l, s) => { large = Math.Max(large, l); small = Math.Max(small, s); };
                    XInput.Rumble(outSlot, 100, 50);
                    Thread.Sleep(200);
                    XInput.Rumble(outSlot, 0, 0);
                    Check(large == 100 && small == 50, "vibration sent back to the real controller (" + large + ", " + small + ")");

                    fake.Dispose();
                    Thread.Sleep(300);
                    Check(host.Slot < 0, "unplugging noticed");
                    used = Used();
                    using (var again = new VirtualPad())
                    {
                        inSlot = WaitNew(used);
                        Thread.Sleep(1200);
                        Check(host.Reconnections == 1 && host.Slot == inSlot, "replugging noticed");
                        host.SetProfile(new Profile { Rules = rules.ToList() });
                        again.Submit(With(Btn.LB));
                        presses = Watch(outSlot, Btn.LB, 1000);
                        Check(presses.Count >= 9 && presses.Count <= 11, "the turbo works again after replugging: " + presses.Count + " presses");
                    }
                    Check(host.Failure == null, "no error in the loop");
                }
            }
            Thread.Sleep(500);
            report.Add("after: " + Slots());
        }

        static List<double> Watch(int slot, Btn b, int ms)
        {
            var times = new List<double>();
            var clock = Stopwatch.StartNew();
            bool was = false;
            while (clock.ElapsedMilliseconds < ms)
            {
                Pad p; XInput.TryRead(slot, out p);
                bool d = p.IsDown(b);
                if (d && !was) times.Add(clock.Elapsed.TotalMilliseconds);
                was = d;
                Thread.Sleep(1);
            }
            return times;
        }

        static string Slots()
        {
            var list = XInput.List();
            return string.Join(" | ", Enumerable.Range(0, 4).Select(i =>
            {
                var p = list.FirstOrDefault(x => x.Slot == i);
                return i + ":" + (p != null ? p.Id.Replace(':', '/') : "empty");
            }));
        }

        // A copy of this exe acts as a game: a program HidHide does not know.
        static string SeenByGame()
        {
            var dir = Path.Combine(Path.GetTempPath(), "g7proturbo-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var exe = Path.Combine(dir, "FakeGame.exe");
                var log = Path.Combine(dir, "slots.txt");
                File.Copy(System.Reflection.Assembly.GetExecutingAssembly().Location, exe);
                using (var p = Process.Start(new ProcessStartInfo(exe, "--slots \"" + log + "\"") { UseShellExecute = false })) p.WaitForExit(15000);
                return File.ReadAllLines(log)[0];
            }
            finally { Directory.Delete(dir, true); }
        }

        static void Replug()
        {
            const string id = "045E/028E";
            var exe = System.Reflection.Assembly.GetExecutingAssembly().Location;
            var folder = Path.GetDirectoryName(exe);
            if (HidHide.Run("--cloak-state").Contains("--cloak-on")) throw new InvalidOperationException("HidHide is already in use: stop the tool first.");
            var hh = new HidHide(Path.Combine(folder, "hidhide-undo.txt"));
            var used = Used();
            var pad = new VirtualPad();
            Process game = null;
            var log = Path.Combine(folder, "oldgame.txt");
            try
            {
                if (WaitNew(used) < 0) throw new InvalidOperationException("Simulated controller missing.");
                var gameExe = Path.Combine(folder, "OldGame.exe");
                game = Process.Start(new ProcessStartInfo(gameExe, "\"" + log + "\" 20") { UseShellExecute = false, CreateNoWindow = true });
                Thread.Sleep(700);
                Func<string> seen = () => { using (var r = new StreamReader(new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))) return r.ReadToEnd().Trim().Split('\n').Last(); };
                Check(seen().Contains(id), "game already open: sees the controller");
                HidHide.AllowVirtual = true;
                var info = new PadInfo { Vid = Models.Microsoft, Pid = Models.Xbox360 };
                hh.Hide(exe, info);
                Thread.Sleep(1000);
                Check(!SeenByGame().Contains(id), "a game started after hiding doesn't see it");
                Check(seen().Contains(id), "a game started before still sees it (the cause of doubled actions)");
                pad.Dispose();
                Thread.Sleep(1000);
                used = Used();
                pad = new VirtualPad();
                Check(WaitNew(used) >= 0, "after replugging: the tool sees it");
                Check(hh.CoversConnected(info) == true, "the replugged controller is still hidden");
                Thread.Sleep(3000);
                Check(!seen().Contains(id), "after replugging: the game already open no longer sees it");
                report.Add("log of the game:\r\n" + File.ReadAllText(CopyOf(log)));
            }
            finally
            {
                hh.Restore();
                pad.Dispose();
                if (game != null && !game.HasExited) game.Kill();
            }
        }

        static string CopyOf(string path)
        {
            using (var from = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var to = File.Create(path + ".copy")) from.CopyTo(to);
            return path + ".copy";
        }

        static void Hide()
        {
            var exe = System.Reflection.Assembly.GetExecutingAssembly().Location;
            var journal = Path.Combine(Path.GetDirectoryName(exe), "hidhide-undo.txt");
            if (File.Exists(journal)) throw new InvalidOperationException("An old hidhide-undo.txt exists: open the tool first to show the controller again.");
            Func<string> state = () => HidHide.Run("--cloak-state").Trim() + " # " + HidHide.Run("--app-list").Trim() + " # " + HidHide.Run("--dev-list").Trim();
            string before = state(), id = "3537/";
            report.Add("game, before: " + SeenByGame());
            var hh = new HidHide(journal);
            try
            {
                hh.Hide(exe, new Pads().Find());
                report.Add("HidHide: " + HidHide.Run("--dev-list").Trim().Replace("\r\n", " ; "));
                string game = SeenByGame(), self = Slots();
                report.Add("game, controller hidden: " + game);
                report.Add("tool, controller hidden: " + self);
                Check(!game.Contains(id), "the game no longer sees the real controller");
                Check(self.Contains(id), "the tool still sees it");
                var used = Used();
                using (var host = new Host(new Profile(), new Pads(), () => None, () => new VirtualPad()))
                {
                    int s = WaitNew(used);
                    game = SeenByGame();
                    report.Add("game, tool running: " + game);
                    Check(host.Slot >= 0 && s >= 0 && s != host.Slot, "the tool reads the real G7 Pro (slot " + host.Slot + ")");
                    Check(game.Contains("045E/028E") && !game.Contains(id), "the game only sees the virtual controller");
                }
            }
            finally { hh.Restore(); }
            Check(state() == before, "HidHide settings back as before");
            var after = SeenByGame();
            report.Add("game, after: " + after);
            Check(after.Contains(id), "the real controller is visible again");
        }
    }
}
