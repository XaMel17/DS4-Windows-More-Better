using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Path = System.IO.Path;

namespace MoreBetter
{
    static partial class Tests
    {
        // A controller on a table with the mistakes of its gyroscope, and the hand that does what the tool asks for.
        sealed class TableGyro
        {
            // In degrees per second at rest, trembling, part of the real speed that it says, front raised, and shaking of a hand that holds it.
            public double X, Y, Z, Noise, Says = 1, Raised, Hand;
            // What the hand misses at the end of each turn, and how long one takes.
            public Queue<double> Misses = new Queue<double>();
            public double TurnMs = 4000;
            public bool Left = true, Lifts, Hurried;

            public double Angle; // where it really is
            public bool Press;
            public double Lean;
            readonly Random chance;
            double at, turnedFrom = -1, wanted, start, waitUntil, liftedAt = -1;
            public double Speed;
            int number;

            public TableGyro(int seed) { chance = new Random(seed); }
            double Noisy(double by) { return by * Math.Sqrt(-2 * Math.Log(1 - chance.NextDouble())) * Math.Cos(2 * Math.PI * chance.NextDouble()); }

            public byte[] Read(double ms)
            {
                at += ms;
                double tilt = (Raised + Lean) * Math.PI / 180, sway = Hand * Math.Sin(at / 130);
                return MotionBlock.Make(++number, at, (X + Noisy(Noise) + sway) * 16.384, (Speed * Says * Math.Cos(tilt) + Y + Noisy(Noise)) * 16.384, (-Speed * Says * Math.Sin(tilt) + Z + Noisy(Noise) + sway) * 16.384, 0, 8192 * Math.Cos(tilt), -8192 * Math.Sin(tilt));
            }

            // One moment of the hand. True while it presses A.
            public bool Obey(CalibrationTest t, double ms)
            {
                Speed = 0;
                Press = false;
                if (t.Now != CalibrationTest.Step.Turn) { turnedFrom = -1; return false; }
                if (Hurried) { Hurried = false; return Press = true; }
                if (t.Says == CalibrationTest.Ask.Lifted) { if (liftedAt < 0) liftedAt = at; if (at - liftedAt > 900) { Lean = 0; Lifts = false; } turnedFrom = -1; waitUntil = at + 1500; return false; }
                if (t.Says == CalibrationTest.Ask.Settle || at < waitUntil) return false;
                if (turnedFrom < 0) { turnedFrom = at; start = Angle; wanted = (Left ? 1 : -1) * (360 + (Misses.Count > 0 ? Misses.Dequeue() : 0)); }
                double part = Math.Min(1, (at - turnedFrom) / TurnMs), next = start + wanted * (1 - Math.Cos(Math.PI * part)) / 2;
                Speed = (next - Angle) / ms * 1000;
                Angle = next;
                if (Lifts && part > .5) { Lean = 50; return false; }
                if (part < 1) return false;
                Speed = 0;
                turnedFrom = -1;
                waitUntil = at + 700;
                return Press = true;
            }
        }

        static CalibrationTest Calibrated(TableGyro g, double most = 60000)
        {
            var t = new CalibrationTest();
            for (double ms = 0; ms < most && t.Now != CalibrationTest.Step.Done; ms += 16) { bool a = g.Obey(t, 16); t.See(ms, g.Read(16), a); }
            return t;
        }

        // What the mouse does with these movements, one message each 4 ms.
        static double Slid(TableGyro g, Calibration c, GyroSettings set, double ms, Func<double, double> speed)
        {
            var fix = new Calibrator(); var s = new Senses(); var a = new Aim(); var p = new Profile { Gyro = set };
            double x = 0;
            for (double t = 0; t < ms; t += 4) { g.Speed = speed(t); var q = new Pad(); s.Read(t, ref q, fix.Fix(c, g.Read(4)), false, c); a.Tick(t, s, new Pad(), p, ref q); x += a.X; }
            return x;
        }

        static void CalibrationMath()
        {
            Func<Calibration, TableGyro, double> wrong = (c, g) => Math.Sqrt(Math.Pow(c.X - g.X, 2) + Math.Pow(c.Y - g.Y, 2) + Math.Pow(c.Z - g.Z, 2));
            var kinds = new Dictionary<string, Func<int, TableGyro>>
            {
                { "good one", n => new TableGyro(n) { X = .05, Y = -.04, Noise = .05 } },
                { "slides", n => new TableGyro(n) { X = 1.3, Y = -2.6, Z = .8, Noise = .1 } },
                { "slides a lot, trembles", n => new TableGyro(n) { X = -7, Y = 12, Z = 3, Noise = .8 } },
                { "front raised, as it lies on its back", n => new TableGyro(n) { Y = .7, Noise = .1, Raised = 16 } },
                { "7% too slow", n => new TableGyro(n) { Y = .7, Noise = .1, Says = .93, Raised = 10 } },
                { "12% too fast, to the right", n => new TableGyro(n) { X = 2, Noise = .1, Says = 1.12, Left = false } }
            };
            foreach (var k in kinds)
            {
                double worstRest = 0, worstTurn = 0, shake = 0; bool done = true;
                for (int seed = 1; seed <= 10; seed++)
                {
                    var g = k.Value(seed);
                    var hand = new Random(seed); for (int i = 0; i < 4; i++) g.Misses.Enqueue(hand.NextDouble() * 6 - 3);
                    var t = Calibrated(g);
                    var c = t.Result(); c.Model = "x";
                    done &= t.Now == CalibrationTest.Step.Done && t.Turned && c.IsValid();
                    worstRest = Math.Max(worstRest, wrong(c, g)); worstTurn = Math.Max(worstTurn, Math.Abs(c.Scale * g.Says - 1)); shake = Math.Max(shake, c.Shake);
                }
                Check(done && worstRest < (k.Key.Contains("trembles") ? .3 : .06) && worstTurn < .02, "gyroscope, " + k.Key + ": rest found within " + worstRest.ToString("0.00") + "°/s, full turn within " + (worstTurn * 100).ToString("0.0") + "%, trembling " + shake.ToString("0.0"));
            }

            var clumsy = new TableGyro(1) { Noise = .1, Misses = new Queue<double>(new[] { -25.0, 2 }) };
            var one = Calibrated(clumsy);
            Check(one.Now == CalibrationTest.Step.Done && one.Scale == 1, "a hand that stops too early: a second turn is asked for, the controller isn't blamed");
            var half = new TableGyro(1) { Noise = .1, Misses = new Queue<double>(new[] { -200.0, -210, 1 }) };
            Check(Calibrated(half).Scale == 1, "half turns are not believed");
            var early = new TableGyro(2) { Noise = .1, Hurried = true }; bool told = false;
            var e = new CalibrationTest();
            for (double ms = 0; ms < 30000 && e.Now != CalibrationTest.Step.Done; ms += 16) { bool a = early.Obey(e, 16); e.See(ms, early.Read(16), a); told |= e.Says == CalibrationTest.Ask.Early; }
            Check(told && e.Now == CalibrationTest.Step.Done && e.Scale == 1, "A pressed before turning: said, then it goes on");
            var lifted = new TableGyro(3) { Noise = .1, Lifts = true }; told = false;
            e = new CalibrationTest();
            for (double ms = 0; ms < 40000 && e.Now != CalibrationTest.Step.Done; ms += 16) { bool a = lifted.Obey(e, 16); e.See(ms, lifted.Read(16), a); told |= e.Says == CalibrationTest.Ask.Lifted; }
            Check(told && e.Now == CalibrationTest.Step.Done && e.Scale == 1, "lifted from the table: this turn starts again");

            var held = new TableGyro(4) { Noise = .1, Hand = 2 };
            e = new CalibrationTest(); double most = 0;
            for (double ms = 0; ms < 20000; ms += 16) { e.See(ms, held.Read(16), false); most = Math.Max(most, e.Progress); }
            Check(e.Now == CalibrationTest.Step.Rest && e.Says == CalibrationTest.Ask.Shaky, "kept in the hands: nothing measured (" + most.ToString("0.0") + "), and the tool says why");
            var skipped = new CalibrationTest(); var calm = new TableGyro(5) { Y = 1, Noise = .1 };
            for (double ms = 0; ms < 5000 && skipped.Now == CalibrationTest.Step.Rest; ms += 16) skipped.See(ms, calm.Read(16), false);
            skipped.Skip(new Calibration { Scale = 1.05, Counted = 343 });
            Check(skipped.Now == CalibrationTest.Step.Done && skipped.Scale == 1.05 && Math.Abs(skipped.Result().Y - 1) < .05 && !skipped.Turned, "full turn skipped: the speed known from before stays");

            // What it changes for the aim.
            var bad = new Func<TableGyro>(() => new TableGyro(6) { X = .5, Y = 3.4, Noise = .15, Says = .92 });
            var fix = Calibrated(bad()).Result();
            fix.Model = "x";
            var mouse = new GyroSettings { Use = GyroUse.Mouse };
            double first = Slid(bad(), null, mouse, 900, t => 0), after = Slid(bad(), fix, mouse, 900, t => 0), minute = Slid(bad(), fix, mouse, 60000, t => 0);
            Check(Math.Abs(first) > 40 && Math.Abs(after) < .5 && Math.Abs(minute) < 1, "nobody touches it: the pointer slides by " + first.ToString("0") + " pixels at once, " + after.ToString("0.0") + " once calibrated, " + minute.ToString("0.0") + " in a minute");
            double before = Slid(bad(), null, mouse, 4000, t => t < 1500 ? 0 : -1.8), now = Slid(bad(), fix, mouse, 4000, t => t < 1500 ? 0 : -1.8);
            Check(now > 15, "a slow and steady aim is no longer taken for a mistake: " + now.ToString("0") + " pixels instead of " + before.ToString("0"));
            var game = new GyroSettings { Use = GyroUse.Mouse, GameTurn = 7200 };
            foreach (var round in new[] { 1000.0, 4000 })
            {
                double x = Slid(bad(), fix, game, round + 200, t => t < 100 || t >= 100 + round ? 0 : -360 / round * 1000);
                Check(Math.Abs(x / 7200 - 1) < .02, "a full turn of the hands in " + round / 1000 + " s: " + x.ToString("0") + " pixels, for a game that wants 7200");
            }

            var c1 = new Calibration { Model = "m", X = 1, Y = -2, Z = .5, Scale = 1.1 };
            var f = new Calibrator(); var raw = Moves(0, 0, 0, 0, 1, 0); double sum = 0;
            Check(f.Fix(null, raw) == raw && f.Fix(new Calibration { Off = true, X = 5 }, raw) == raw && f.Fix(c1, null) == null, "without a calibration, or turned off: untouched");
            Check(f.Fix(c1, new byte[63]).All(b => b == 0), "nothing measured: untouched");
            var some = Moves(1, -2, .5, .1, .9, .2);
            var got = f.Fix(c1, some);
            Check(got != some && f.Fix(c1, some) == got && Senses.TurningOf(some)[1] < -1.9 && Senses.GravityOf(got).SequenceEqual(Senses.GravityOf(some)), "the message of the controller isn't changed, the same one gives the same");
            for (int i = 0; i < 1000; i++) sum += Senses.TurningOf(f.Fix(c1, Moves(1, -2.01, .5, 0, 1, 0)))[1];
            Check(Math.Abs(sum / 1000 - (Senses.TurningOf(Moves(1, -2.01, .5, 0, 1, 0))[1] + 2) * 1.1) < .001, "rounding adds no mistake of its own");
            Check(Senses.TurningOf(f.Fix(c1, Moves(1, -1999, 0, 0, 1, 0)))[1] < -1999, "never wraps around at full speed");

            var kept = Config.Parse(new Config { Calibrations = new List<Calibration> { c1, null, new Calibration(), new Calibration { Model = "bad", X = double.NaN }, new Calibration { Model = "bad", Scale = 9 } } }.ToText());
            Check(kept.Calibrations.Count == 1 && kept.Calibrations[0].Scale == 1.1 && kept.Calibrations[0].Y == -2, "kept in the settings, wrong ones left out");
            var g1 = new GyroSettings { GameTurn = 90000 }; g1.Repair(); var g2 = new GyroSettings { GameTurn = -4 }; g2.Repair();
            Check(g1.GameTurn == StickSettings.MostTurn && g2.GameTurn == 0, "a wrong distance in the settings is put right");
        }

        // Second: a controller already calibrated.
        static void Calibrate(string folder, bool second)
        {
            var work = Path.Combine(folder, "app");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            var path = Path.Combine(work, "config.json");
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Motion.Force = false;
            var pads = new FakePads { Vid = Models.Sony, Product = 0x0CE6, Place = HidPads.FirstSlot };
            pads.Units[pads.Place] = "mine";
            if (second) new Config { Calibrations = new List<Calibration> { new Calibration { Model = "054C:0CE6", Id = "054C:0CE6", Unit = "mine", X = .6, Y = 3.2, Z = -.4, Shake = .5, Scale = 1 / .93, Counted = 334.8 } } }.Save(path);
            var outs = new List<FakeOut>();
            Func<SafeServices> make = () => new SafeServices(work) { Pads = pads, HidHide = new FakeHidHide(), CanHide = () => true, HasBus = () => true, FrontProcess = () => 1, ProcessName = id => "other", NewPad = kind => { var x = new FakeOut { Kind = kind }; outs.Add(x); return x; } };
            var services = make();
            var w = OpenWindow(services);
            var root = (FrameworkElement)w.Content;
            var page = w.MotionTab.Root;
            Func<string, bool> seen = name => Find<FrameworkElement>(page, name).IsVisible;
            Func<string> says = () => Find<TextBlock>(page, "CalibrationText").Text;
            Func<string, string> guide = name => Find<TextBlock>(w.CalibrationPage.Root, name).Text;

            var table = new TableGyro(1) { X = .6, Y = 3.2, Z = -.4, Noise = .15, Says = .93, Raised = 8, TurnMs = 2500, Misses = new Queue<double>(new[] { 1.0, -1 }) };
            bool obeys = true, still = false;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            double last = 0, free = 0, pressedAt = -1000;
            // The controller goes on by itself, whatever the window does.
            bool open = false, over = false;
            var hand = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(8) };
            hand.Tick += (s, e) => { open = w.CalibrationOpen; if (obeys) pads.Now = clock.Elapsed.TotalMilliseconds - pressedAt < 80 ? With(Btn.A) : new Pad(); };
            pads.Gyro = table.Read(8);
            hand.Start();
            new System.Threading.Thread(() =>
            {
                while (!over)
                {
                    System.Threading.Thread.Sleep(4);
                    double now = clock.Elapsed.TotalMilliseconds, ms = Math.Max(1, now - last);
                    last = now;
                    if (!hand.IsEnabled) continue;
                    if (open && obeys) { if (table.Obey(w.CalibrationPage.Current, ms)) pressedAt = now; } else table.Speed = still ? 0 : free;
                    pads.Gyro = table.Read(ms);
                }
            }) { IsBackground = true }.Start();
            w.Closed += (s, e) => over = true;

            Click(Find<RadioButton>(root, "TabMotion"));
            Click(Find<Button>(root, "StartButton"));
            Check(WaitFor(() => outs.Count == 1 && !w.Busy), "started");
            var skip = Find<Button>(root, "SkipReplug"); if (skip.IsVisible) Click(skip);
            if (second) { Again(w, root, page, folder, path, pads, table, hand, seen, says, guide, on => obeys = on, on => still = on); return; }
            Check(WaitFor(() => seen("CalibrationCard")) && !seen("UseCalibration") && says().StartsWith("Does the view turn"), "movements received: the page offers to calibrate");
            Check(!seen("TurnRow"), "nothing about the game while the gyroscope isn't a mouse");
            Shoot(w, Path.Combine(folder, "1-offered.png"));
            Click(Find<Button>(page, "Calibrate"));
            Check(w.CalibrationOpen && !page.IsVisible && w.CalibrationPage.Current.Now == CalibrationTest.Step.Rest, "its button opens the guided page");
            obeys = false; Pump(1500);
            Shoot(w, Path.Combine(folder, "2-rest.png"));
            Check(guide("Order") == "Leave it alone" && guide("Which") == "Step 1 of 3", "left alone on the table");
            Check(WaitFor(() => w.CalibrationPage.Current.Now == CalibrationTest.Step.Turn, 6000), "measured by itself");
            Pump(1200);
            Shoot(w, Path.Combine(folder, "3-turn.png"));
            obeys = true;
            Check(WaitFor(() => w.CalibrationPage.Current.Angle > 200, 8000), "turned");
            Shoot(w, Path.Combine(folder, "4-turning.png"));
            Check(WaitFor(() => guide("Order") == "Back exactly where it was? Press A" || guide("Order").Contains("Press"), 6000), "nearly around: asks to confirm: " + guide("Order"));
            Check(WaitFor(() => guide("Order") == "Once more", 6000) && guide("Why").Contains("33"), "not the 360° expected: asks for a second turn: " + guide("Why"));
            Shoot(w, Path.Combine(folder, "5-again.png"));
            Check(WaitFor(() => Find<FrameworkElement>(w.CalibrationPage.Root, "Done").IsVisible, 15000), "the second one says the same: believed");
            still = true;
            Check(outs[0].Presses(Btn.A) == 0, "the game got none of these presses");
            Pump(4000);
            var test = w.CalibrationPage.Current;
            Check(Math.Abs(test.Before) > 8 && Math.Abs(test.After) < 1, "on the table: " + test.Before.ToString("0.0") + "° without the correction, " + test.After.ToString("0.0") + "° with it");
            Shoot(w, Path.Combine(folder, "6-result.png"));
            Check(guide("RestNumber").EndsWith("→ 0°") && guide("TurnNumber").EndsWith("→ 360°") && guide("TurnText").Contains("less than"), "said: " + guide("RestNumber") + ", " + guide("ShakeNumber") + ", " + guide("TurnNumber") + ", " + guide("TurnText"));
            Click(Find<Button>(w.CalibrationPage.Root, "KeepIt"));
            Check(!w.CalibrationOpen && page.IsVisible && w.Config.Calibrations.Count == 1 && w.Config.Calibrations[0].Unit == "mine" && Math.Abs(w.Config.Calibrations[0].Scale - 1 / .93) < .02, "kept for this controller: " + w.ToastMessage);
            Check(WaitFor(() => seen("UseCalibration") && Find<CheckBox>(page, "UseCalibration").IsChecked == true && says().Contains("→ 0°") && says().Contains("→ 360°")), "said on the page: " + says());
            Check(WaitFor(() => Find<TextBlock>(page, "GyroLive").Text.StartsWith("Turning 0°")), "the page reads zero");

            // The game that wants a controller with movements gets them corrected too.
            Click(Find<RadioButton>(page, "GyroMouse"));
            Check(seen("TurnRow") && !seen("ForgetTurn"), "as a mouse: the last step is offered");
            Pump(300);
            services.Hands.X = 0; Pump(1500);
            Check(Math.Abs(services.Hands.X) <= 1, "the pointer stays where it is: " + services.Hands.X);
            w.Config.Profile.Gyro.Speed = 160;
            Click(Find<CheckBox>(page, "UseCalibration"));
            Check(w.Config.Calibrations[0].Off && WaitFor(() => says().Contains("is off")), "turned off");
            Click(Find<CheckBox>(page, "UseCalibration"));
            Shoot(w, Path.Combine(folder, "7-kept.png"));

            // In the game: one full turn of the view.
            obeys = false; pads.Now = new Pad(); Pump(100);
            Click(Find<Button>(page, "FindTurn"));
            Check(w.Turning != null && (string)Find<Button>(page, "FindTurn").Content == "Cancel", "set in the game: " + w.ToastMessage);
            services.Hands.Take(); int start = services.Hands.X;
            pads.Now = Sticks(0, 0, 32767, 0); WaitFor(() => services.Hands.X - start > 3000); pads.Now = new Pad(); Pump(100);
            pads.Now = With(Btn.A); WaitFor(() => w.Turning.Now == FullTurn.Step.Replay); pads.Now = new Pad();
            WaitFor(() => w.Turning.Now == FullTurn.Step.Check, 4000);
            pads.Now = With(Btn.A);
            Check(WaitFor(() => w.Turning == null) && w.Config.Profile.Gyro.GameTurn > 3000 && w.Config.Profile.Gyro.Speed == 100 && w.ToastMessage.Contains("like your hands"), "kept in the profile: " + w.Config.Profile.Gyro.GameTurn + " pixels, " + w.ToastMessage);
            pads.Now = new Pad();
            Check(WaitFor(() => seen("ForgetTurn") && seen("TurnDone")), "and shown");
            Pump(400);
            services.Hands.X = 0; double from = clock.Elapsed.TotalMilliseconds;
            still = false; free = -120; Pump(1500); free = 0; double took = clock.Elapsed.TotalMilliseconds - from; Pump(200);
            double real = took * .12, viewed = services.Hands.X * 360.0 / w.Config.Profile.Gyro.GameTurn;
            Check(Math.Abs(viewed - real) < 12, "the hands turn by " + real.ToString("0") + "°, the view by " + viewed.ToString("0") + "°");
            Shoot(w, Path.Combine(folder, "8-game.png"));
            Click(Find<Button>(page, "ForgetTurn"));
            Check(w.Config.Profile.Gyro.GameTurn == 0 && !seen("ForgetTurn"), "forgotten when asked");
            hand.Stop();
            w.Close();
            Check(Config.Load(path).Calibrations.Count == 1, "written down");
        }

        static void Again(MainWindow w, FrameworkElement root, FrameworkElement page, string folder, string path, FakePads pads, TableGyro table, System.Windows.Threading.DispatcherTimer hand, Func<string, bool> seen, Func<string> says, Func<string, string> guide, Action<bool> obey, Action<bool> rest)
        {
            Check(WaitFor(() => seen("UseCalibration") && says().Contains("→ 0°")), "calibrated the last time: corrected as soon as it is there");
            // Another one of the same model, then this one again.
            pads.Present = false; Pump(900);
            lock (pads.Units) pads.Units[pads.Place] = "another";
            pads.Present = true;
            Check(WaitFor(() => says().StartsWith("Does the view turn")) && !seen("UseCalibration"), "another one of the same model: not corrected with the mistakes of the first");
            lock (pads.Units) pads.Units[pads.Place] = null;
            pads.Present = false; Pump(900); pads.Present = true;
            Check(WaitFor(() => says().StartsWith("Press any button")) && !Find<Button>(page, "Calibrate").IsEnabled, "two alike: asks for a button first");
            pads.Present = false; Pump(900);
            lock (pads.Units) pads.Units[pads.Place] = "mine";
            pads.Present = true;
            Check(WaitFor(() => says().Contains("→ 0°")), "unplugged and back: corrected again by itself");

            // Leaving in the middle.
            obey(true);
            Click(Find<Button>(page, "Calibrate")); Pump(200);
            Click(Find<Button>(w.CalibrationPage.Root, "Back"));
            Check(!w.CalibrationOpen && page.IsVisible && w.Config.Calibrations.Count == 1, "left: nothing changed");
            Click(Find<Button>(page, "Calibrate")); Pump(200);
            w.NewRule();
            Check(!w.CalibrationOpen && w.EditorOpen, "a rule opened meanwhile takes its place");
            w.Editor.Leave();
            Click(Find<RadioButton>(root, "TabMotion"));
            Click(Find<Button>(page, "Calibrate")); Pump(200);
            pads.Present = false;
            Check(WaitFor(() => !w.CalibrationOpen, 5000) && w.ToastMessage.Contains("stopped"), "controller gone: stopped, and said: " + w.ToastMessage);
            pads.Present = true;
            WaitFor(() => w.ChosenSlot == pads.Place && seen("CalibrationCard"));
            obey(false); rest(true);
            Click(Find<Button>(page, "Calibrate"));
            WaitFor(() => w.CalibrationPage.Current.Now == CalibrationTest.Step.Turn, 8000);
            Click(Find<Button>(w.CalibrationPage.Root, "Skip"));
            Check(WaitFor(() => Find<FrameworkElement>(w.CalibrationPage.Root, "Done").IsVisible) && guide("TurnNumber").EndsWith("→ 360°"), "full turn skipped: the one from before stays");
            Click(Find<RadioButton>(page, "GyroGame"));
            Click(Find<Button>(w.CalibrationPage.Root, "InGame"));
            Check(w.Config.Calibrations.Count == 1 && w.Config.Profile.Gyro.Use == GyroUse.Mouse && w.Turning != null, "kept, then straight to the game, with the gyroscope as a mouse");
            w.SetLanguage("de");
            Check((string)Find<Button>(page, "FindTurn").Tag == "\uE711" && (string)Find<Button>(page, "FindTurn").Content == L.T("Cancel"), "its button still cancels in another language");
            pads.Now = new Pad(); Pump(150);
            pads.Now = With(Btn.B); Check(WaitFor(() => w.Turning == null), "B: cancelled"); pads.Now = new Pad();

            foreach (var language in new[] { "fr" })
            {
                L.Missing.Clear();
                w.SetLanguage(language);
                WaitFor(() => seen("CalibrationCard"));
                Pump(200);
                Shoot(w, Path.Combine(folder, "9-" + language + "-page.png"));
                foreach (var at in Enumerable.Range(0, 3))
                {
                    var g = new TableGyro(9) { Y = 2.4, Noise = .2, Says = .95, Misses = new Queue<double>(new[] { 0.0, 0 }) };
                    var t = at == 2 ? Calibrated(g) : new CalibrationTest();
                    if (at == 1) for (double ms = 0; ms < 6300; ms += 16) { bool a = g.Obey(t, 16); t.See(ms, g.Read(16), a); }
                    hand.Stop(); pads.Gyro = Moves(0, 0, 0, 0, 1, 0);
                    Click(Find<Button>(page, "Calibrate"));
                    w.CalibrationPage.Present(t);
                    Shoot(w, Path.Combine(folder, "9-" + language + "-" + at + ".png"));
                    Click(Find<Button>(w.CalibrationPage.Root, "Back"));
                    pads.Gyro = new byte[63]; hand.Start(); Pump(100);
                }
            }
            hand.Stop();
            w.Close();
            Check(File.ReadAllText(path).Contains("\"Calibrations\"") && Config.Load(path).Calibrations.Count == 1, "written down");
        }

        // Every sentence of the page, in every language.
        static void CalibrationWords()
        {
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            foreach (var l in L.All)
            {
                L.Use(l.Key);
                L.Missing.Clear();
                var p = new CalibrationPage();
                L.Refresh(p.Root);
                foreach (var pad in new[] { new PadInfo { Vid = Models.Sony, Pid = 0x0CE6 }, new PadInfo { Slot = Phones.FirstSlot } })
                {
                    p.Open("x", pad, null);
                    foreach (CalibrationTest.Ask ask in Enum.GetValues(typeof(CalibrationTest.Ask))) p.Present(new CalibrationTest(ask));
                }
                foreach (var says in new[] { 1, .93, 1.1 }) p.Present(Calibrated(new TableGyro(1) { Y = says == 1 ? 0 : 2, Noise = .1, Says = says }));
                Check(L.Missing.Count == 0, l.Value + ": " + (L.Missing.Count == 0 ? "everything is translated" : string.Join(" | ", L.Missing)));
            }
            L.Use(L.English);
        }
    }
}
