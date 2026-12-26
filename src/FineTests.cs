using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace MoreBetter
{
    static partial class Tests
    {
        static void FineSettings()
        {
            TriggerLevels();
            SecondActions();
            FineSticks();
            DriftMath();
            FineMotion();
            FineTouch();
            FineMouse();
            NewActions();
            Updating();
            Nintendo();
        }

        static void TriggerLevels()
        {
            // Pressed to "to" after "gently" ms at 60 %. What the game got, and when "all the way" was on.
            Func<TriggerSettings, double, byte, int[]> press = (s, gently, to) =>
            {
                var shaper = new Shaper();
                var p = new Profile { LeftTrigger = s };
                int normal = 0, both = 0, full = 0;
                for (double t = 0; t < 600; t += 2)
                {
                    byte raw = t < 100 ? (byte)0 : t < 100 + gently ? (byte)150 : t < 400 ? to : (byte)0;
                    var o = shaper.Shape(new Pad { LT = raw }, p, t);
                    bool f = o.IsDown(Btn.LTFull);
                    if (f) full++;
                    if (o.LT > 0) normal++;
                    if (f && o.LT > 0) both++;
                }
                return new[] { normal, both, full };
            };
            Func<TriggerStage, TriggerSettings> of = stage => new TriggerSettings { Stage = stage, StageMs = 100 };
            var plain = press(of(TriggerStage.Both), 50, 255);
            Check(plain[0] == 150 && plain[1] == plain[2] && plain[2] == 125, "trigger pressed all the way: the normal press stays");
            var one = press(of(TriggerStage.Replace), 50, 255);
            Check(one[0] == 25 && one[1] == 0 && one[2] == 125, "or it is let go at the end of the travel");
            var quick = press(of(TriggerStage.Choose), 20, 255);
            var slow = press(of(TriggerStage.Choose), 200, 255);
            Check(quick[0] == 0 && quick[2] == 140 && slow[0] > 90 && slow[2] == 50 && slow[1] == 50, "pressed at once: only the second action, gently first: both");
            slow = press(of(TriggerStage.One), 200, 255);
            Check(press(of(TriggerStage.One), 20, 255)[2] == 140 && slow[0] > 90 && slow[2] == 0, "only one of the two: the first one reached decides");
            var tap = press(of(TriggerStage.Choose), 40, 0);
            Check(tap[0] == 30 && tap[2] == 0, "a press too short to choose is still a normal press");
            var idle = new Shaper();
            var gone = new Profile { LeftTrigger = of(TriggerStage.Replace), RightTrigger = of(TriggerStage.Choose) };
            var o2 = idle.Shape(new Pad { LT = 255, RT = 255 }, gone, 0, new Engine(new Rule[0]));
            Check(o2.LT == 255 && o2.RT == 255, "its second action deleted: the trigger works as usual");
            gone.SwapTriggers = gone.SwapSticks = true;
            gone.RightTrigger = new TriggerSettings();
            o2 = new Shaper().Shape(new Pad { LT = 255, LX = 32767 }, gone, 0, new Engine(new[] { new Rule { Source = "PAD:LTFull", Target = "Y", Mode = RuleMode.Remap } }));
            Check(o2.LT == 0 && o2.RT == 0 && o2.IsDown(Btn.LTFull) && !o2.IsDown(Btn.RTFull) && o2.RX == 32767 && o2.IsDown(Btn.LRing) && !o2.IsDown(Btn.RRing), "triggers and sticks swapped: the second action stays under the same finger");
            Check(press(new TriggerSettings { FullAt = 60 }, 0, 160)[2] == 150 && press(new TriggerSettings(), 0, 160)[2] == 0, "the end of the travel can start earlier");
        }

        static void SecondActions()
        {
            Func<string, string, string, Rule> rule = (source, hold, target) => new Rule { Source = source, While = hold, Target = target, Mode = RuleMode.Remap };
            var e = new Engine(new[] { rule("PAD:A", "", "X"), rule("PAD:A", "PAD:LB", "Y") });
            double t = 0;
            Func<Pad, string> play = p => { t += 10; var o = e.Tick(t, p, None); return string.Join(" ", new[] { Btn.A, Btn.X, Btn.Y, Btn.LB }.Where(o.IsDown)); };
            Check(play(With(Btn.A)) == "X" && play(new Pad()) == "" && play(With(Btn.LB)) == "LB" && play(With(Btn.LB, Btn.A)) == "Y LB", "second action while another button is held, which the game still gets");
            var after = play(With(Btn.A));
            Check(!after.Contains("A") && play(new Pad()) == "" && play(With(Btn.A)) == "X", "the held button let go first: no button by mistake (" + after + ")");
            e = new Engine(new[] { rule("PAD:A", "PAD:LB", "Y") });
            t = 0;
            Check(play(With(Btn.A)) == "A" && play(new Pad()) == "" && play(With(Btn.LB)) == "LB" && play(With(Btn.LB, Btn.A)) == "Y LB", "on its own, the button stays normal");
            e = new Engine(new[] { rule("PAD:B", "KEY:97", "Y") });
            var rear = e.Tick(500, With(Btn.B), new[] { "KEY:97" });
            Check(rear.IsDown(Btn.Y) && !rear.IsDown(Btn.B), "the other button can be a rear one");
            Check(rule("PAD:A", "PAD:A", "X").Validate() != null && rule("PAD:A", "PAD:Nothing", "X").Validate() != null && rule("PAD:A", "PAD:LB", "X").Validate() == null, "the button to hold must be another one");
            Check(rule("PAD:A", "PAD:LB", "X").Start != rule("PAD:A", "", "X").Start, "two rules on the same button, told apart");
            var copy = Config.Parse(new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(new { Profiles = new[] { new { Name = "P", Rules = new[] { new { Source = "PAD:A", While = "PAD:LB", Target = "X", Mode = 1 } } } } }));
            Check(copy.Profile.Rules.Count == 1 && copy.Profile.Rules[0].While == "PAD:LB", "kept in the settings");
        }

        static void FineSticks()
        {
            Func<StickSettings, double, double, int[]> at = (s, a, b) => { short x = (short)Percent(a), y = (short)Percent(b); s.Apply(ref x, ref y); return new[] { (int)Math.Round(x / 327.67), (int)Math.Round(y / 327.67) }; };
            var straight = new StickSettings { Bent = true, BendX1 = 33, BendY1 = 33, BendX2 = 67, BendY2 = 67 };
            var precise = new StickSettings { Bent = true, BendX1 = 60, BendY1 = 0, BendX2 = 90, BendY2 = 40 };
            Check(Math.Abs(at(straight, 40, 0)[0] - 40) <= 1 && at(precise, 40, 0)[0] < 15 && at(precise, 100, 0)[0] == 100 && at(precise, 0, 0)[0] == 0, "curve drawn by hand");
            Check(at(new StickSettings { Vertical = 50 }, 0, 80)[1] == 40 && at(new StickSettings { Vertical = 50 }, 80, 0)[0] == 80 && at(new StickSettings { Vertical = 0 }, 60, 60)[1] == 0, "up and down on their own");
            Check(at(new StickSettings { Cross = true, DeadZone = 5, CrossY = 30 }, 90, 25)[1] == 0 && at(new StickSettings { Cross = true, DeadZone = 30, CrossY = 5 }, 25, 90)[0] == 0 && at(new StickSettings { Cross = true, DeadZone = 5, CrossY = 30 }, 25, 90)[0] > 0, "another dead zone up and down");

            Func<int, double, double> peak = (kick, ms) =>
            {
                var shaper = new Shaper();
                var p = new Profile { RightStick = new StickSettings { Kick = kick } };
                double most = 0;
                for (int t = 0; t < 400; t += 2) most = Math.Max(most, shaper.Shape(new Pad { RX = (short)Percent(Math.Min(40, t < 100 ? 0 : (t - 100) * 40 / ms)) }, p, t).RX / 327.67);
                return most;
            };
            Check(Math.Abs(peak(0, 20) - 40) < 1 && peak(100, 20) > 60 && Math.Abs(peak(100, 280) - 40) < 1, "quick movements go further: " + Math.Round(peak(100, 20)) + " %, slow ones stay the same");

            Func<StickSettings, double, bool> ring = (s, tilt) => new Shaper().Shape(new Pad { LX = (short)Percent(tilt) }, new Profile { LeftStick = s }, 0).IsDown(Btn.LRing);
            Check(ring(new StickSettings(), 95) && !ring(new StickSettings(), 80) && ring(new StickSettings { Edge = 60 }, 70) && ring(new StickSettings { Edge = 60, Inside = true }, 40) && !ring(new StickSettings { Edge = 60, Inside = true }, 70) && !ring(new StickSettings { Edge = 60, Inside = true }, 3), "edge of the stick moved, or the part before it");

            Func<StickSettings, double> flick = s =>
            {
                var shaper = new Shaper();
                var p = new Profile { RightStick = s };
                double turned = 0;
                shaper.Shape(new Pad(), p, 0);
                for (int t = 1; t < 700; t++) { shaper.Shape(new Pad { RX = 5000, RY = 32000 }, p, t); turned += shaper.RightMotion.X; }
                return turned;
            };
            Check(Math.Abs(flick(new StickSettings { Use = StickUse.Flick, FlickTurn = 3600 })) > 60 && flick(new StickSettings { Use = StickUse.Flick, FlickTurn = 3600, FlickSkip = 20 }) == 0, "flick stick: nothing close to the front, when asked");
            Func<bool, double> far = rush => { var shaper = new Shaper(); var p = new Profile { RightStick = new StickSettings { Use = StickUse.Mouse, Rush = rush } }; double x = 0; for (int t = 0; t < 1000; t++) { shaper.Shape(new Pad { RX = 32767 }, p, t); x += shaper.RightMotion.X; } return x; };
            Check(far(true) > far(false) * 1.7, "stick as a mouse: faster and faster");

            var steady = new Steady();
            var seen = new List<ushort>();
            for (int t = 0; t < 100; t++) seen.Add(steady.Tick(t, 20, (ushort)(t < 10 ? 0 : t < 13 ? 1 : t < 16 ? 0 : t < 60 ? 1 : 0)));
            Check(seen[10] == 1 && seen.Skip(10).Take(50).All(b => b == 1) && seen[60] == 0 && new Steady().Tick(5, 0, 3) == 3, "worn button: pressed twice, seen once, and at once");
        }

        // The settings of "g", with a controller that turns or leans for a while.
        static Pad Moved(Profile p, Func<double, byte[]> motion, Func<double, Pad> held, double ms, Aim aim = null, Senses senses = null, Action<double, Aim> each = null)
        {
            aim = aim ?? new Aim();
            senses = senses ?? new Senses();
            var o = new Pad();
            for (double t = 0; t <= ms; t += 4)
            {
                var q = held(t);
                senses.Read(t, ref q, motion(t));
                o = q;
                aim.Tick(t, senses, q, p, ref o);
                if (each != null) each(t, aim);
            }
            return o;
        }

        static void FineMotion()
        {
            Func<GyroSettings, Profile> of = g => { g.Still = 0; return new Profile { Gyro = g }; };
            Func<double, Pad> nothing = t => new Pad();
            Func<double, byte[]> right = t => Moves(-45, -90, 0, 0, 1, 0);
            var o = Moved(of(new GyroSettings { Use = GyroUse.Stick, Left = true, Way = GyroWay.Side }), right, nothing, 200);
            Check(o.LX > 8000 && o.LY == 0 && o.RX == 0, "gyroscope to the left stick, left and right only");
            o = Moved(of(new GyroSettings { Use = GyroUse.Stick, Way = GyroWay.Up, Max = 30, Speed = 1000 }), right, nothing, 200);
            Check(o.RX == 0 && Math.Abs(Math.Abs(o.RY) - Percent(30)) < 200, "up and down only, with a highest value");

            var g2 = of(new GyroSettings { Use = GyroUse.Mouse, When = GyroWhen.Held });
            g2.Gyro.Hold(Btn.LB, true);
            Check(g2.Gyro.Held().SequenceEqual(new[] { Btn.LT, Btn.LB }) && g2.Gyro.Button == Btn.LT, "several buttons for the gyroscope");
            Func<Pad, double> moved = held => { double x = 0; Moved(g2, right, t => held, 200, null, null, (t, a) => x += a.X); return x; };
            bool any = moved(With(Btn.LB)) > 100 && moved(With(Btn.LT)) > 100 && moved(new Pad()) == 0;
            g2.Gyro.Every = true;
            Check(any && moved(With(Btn.LB)) == 0 && moved(With(Btn.LB, Btn.LT)) > 100, "any of them, or all together");
            g2.Gyro.Hold(Btn.LT, false);
            Check(g2.Gyro.Buttons == "" && g2.Gyro.Button == Btn.LB, "back to one button");
            g2.Gyro.When = GyroWhen.Toggle;
            double first = 0, second = 0, third = 0;
            Moved(g2, right, t => t > 100 && t < 140 || t > 300 && t < 340 ? With(Btn.LB) : new Pad(), 500, null, null, (t, a) => { if (t < 100) first += a.X; else if (t > 150 && t < 290) second += a.X; else if (t > 350) third += a.X; });
            Check(first == 0 && second > 50 && third == 0, "one press starts it, another stops it");

            // Upright, turned to the right by 200 degrees in a second.
            Func<double, double> angle = t => Math.Min(200, t * .2);
            Func<double, byte[]> wheel = t => { double a = angle(t) * Math.PI / 180; return Moves(0, t < 1000 ? -200 : 0, 0, -Math.Sin(a), 0, -Math.Cos(a)); };
            var senses = new Senses();
            o = Moved(of(new GyroSettings { Use = GyroUse.Wheel, Angle = 400 }), wheel, nothing, 1400, null, senses);
            Check(Math.Abs(senses.Wheel - 200) < 4 && Math.Abs(o.LX - 16384) < 500, "steering wheel over more than half a turn: " + Math.Round(senses.Wheel) + "°");
            senses.Centre();
            Check(Math.Abs(senses.Wheel) < .01, "straight ahead chosen again");
            // Steady at 15 degrees per second, first right after the button, then long after it.
            Func<double, double> learnt = from =>
            {
                var s = new Senses();
                var none = new Pad();
                s.Centre();
                for (double t = 0; t < 6000; t += 5) s.Read(t, ref none, Moves(0, t < from ? (t % 100 < 50 ? 60 : -60) : 15, 0, 0, 1, 0));
                return s.Yaw;
            };
            Check(Math.Abs(learnt(500)) < 1 && Math.Abs(learnt(3500)) > 14, "mistakes at rest measured right after the button, never later while aiming: " + learnt(3500).ToString("0.0"));
            o = Moved(of(new GyroSettings { Use = GyroUse.Wheel, Angle = 400, Wheel = WheelOn.Triggers }), wheel, nothing, 1400);
            var back = Moved(of(new GyroSettings { Use = GyroUse.Wheel, Angle = 400, Wheel = WheelOn.Triggers, InvertX = true }), wheel, nothing, 1400);
            Check(Math.Abs(o.RT - 128) < 6 && o.LT == 0 && o.LX == 0 && Math.Abs(back.LT - 128) < 6 && back.RT == 0, "the wheel on the triggers");
            Check(Moved(of(new GyroSettings { Use = GyroUse.Wheel, Angle = 400, Middle = 20, Wheel = WheelOn.RightStick }), t => wheel(200), nothing, 300).RX == 0, "dead zone in the middle of the wheel");

            Func<bool, double, double> late = (quick, speed) => { double x = 0; Moved(of(new GyroSettings { Use = GyroUse.Mouse, Smooth = 100, Quick = quick }), t => Moves(0, -speed, 0, 0, 1, 0), nothing, 60, null, null, (t, a) => x += a.X); return x / speed; };
            Check(late(true, 300) > late(false, 300) * 1.5 && late(true, 2) < late(true, 300) * .8, "only slow movements are smoothed");

            Func<double, double, Btn[]> jerk = (yaw, pitch) =>
            {
                var s = new Senses();
                var found = new List<Btn>();
                bool was = false;
                for (double t = 0; t < 900; t += 4)
                {
                    var q = new Pad();
                    double k = t < 300 || t > 400 && t < 410 || t > 510 ? 0 : t < 400 ? 1 : -1;
                    s.Read(t, ref q, Moves(pitch * k, yaw * k, 0, 0, 1, 0));
                    var on = new[] { Btn.TurnUp, Btn.TurnDown, Btn.TurnLeft, Btn.TurnRight }.Where(q.IsDown).ToList();
                    if (on.Count > 0 && !was) found.AddRange(on);
                    was = on.Count > 0;
                }
                return found.ToArray();
            };
            Check(jerk(-500, 0).SequenceEqual(new[] { Btn.TurnRight }) && jerk(500, 0).SequenceEqual(new[] { Btn.TurnLeft }) && jerk(0, 500).SequenceEqual(new[] { Btn.TurnUp }) && jerk(0, -500).SequenceEqual(new[] { Btn.TurnDown }) && jerk(150, 0).Length == 0, "quick turn of the wrists: one press, not two on the way back");
        }

        static void FineTouch()
        {
            var set = new TouchSettings { Use = TouchUse.Mouse };
            var p = new Profile { Touch = set };
            Aim aim = null; Senses s = null;
            Func<double, int[], bool, Aim> slide = (t, at, click) => { var q = click ? With(Btn.Touchpad) : new Pad(); s.Read(t, ref q, Moves(0, 0, 0, 0, 1, 0, at)); aim.Tick(t, s, q, p, ref q); return aim; };
            Action start = () => { aim = new Aim(); s = new Senses(); slide(0, null, false); };
            Func<double> throwIt = () =>
            {
                start();
                for (int i = 0; i <= 20; i++) slide(10 + 4 * i, new[] { 300 + 8 * i, 400 }, false);
                double x = 0;
                for (int i = 1; i < 1000; i++) x += slide(90 + 4 * i, null, false).X;
                return x;
            };
            double none = throwIt();
            set.Glide = 50;
            double far = throwIt();
            Check(none == 0 && far > 300 && far < 2500 && aim.X == 0, "thrown, the pointer keeps rolling, then stops: " + Math.Round(far));
            set.Glide = 0;
            start(); slide(10, new[] { 1500, 800 }, false);
            bool left = slide(20, new[] { 1500, 800 }, true).Clicks.Contains(Pc.LeftClick);
            set.Corner = true;
            Check(left && slide(30, new[] { 1500, 800 }, true).Clicks.Single() == Pc.RightClick && slide(40, new[] { 300, 800 }, true).Clicks.Single() == Pc.LeftClick, "right click in the corner");
            set.Drag = true;
            start(); slide(100, new[] { 500, 500 }, false); slide(150, null, false); slide(230, null, false);
            slide(250, new[] { 500, 500 }, false);
            bool held = slide(900, new[] { 700, 500 }, false).Clicks.Contains(Pc.LeftClick) && aim.X > 0;
            Check(held && slide(910, null, false).Clicks.Count == 0, "tap twice to drag");
            set.InvertX = true; set.Turn = 0;
            start(); slide(10, new[] { 500, 500 }, false);
            Check(slide(20, new[] { 540, 500 }, false).X == -40, "touchpad inverted");
            set.InvertX = false; set.Turn = 45;
            start(); slide(10, new[] { 500, 500 }, false);
            slide(20, new[] { 540, 500 }, false);
            Check(Math.Abs(aim.X - 28.3) < .1 && Math.Abs(aim.Y - 28.3) < .1, "touchpad turned");
            set.Turn = 0; set.Use = TouchUse.Point;
            start(); slide(10, new[] { 960, 471 }, false);
            bool middle = aim.Points && Math.Abs(aim.PointX - .5) < .01 && Math.Abs(aim.PointY - .5) < .01;
            slide(20, new[] { 1900, 5 }, false);
            Check(middle && aim.PointX == 1 && aim.PointY == 0 && !slide(30, null, false).Points, "the whole touchpad is the whole screen");
            set.Use = TouchUse.Stick; set.Left = true;
            start(); slide(10, new[] { 500, 500 }, false);
            var o = new Pad();
            for (int i = 1; i < 12; i++) { var q = new Pad(); s.Read(10 + 4 * i, ref q, Moves(0, 0, 0, 0, 1, 0, new[] { 500 + 20 * i, 500 })); aim.Tick(10 + 4 * i, s, q, p, ref q); o = q; }
            Check(o.LX > 3000 && o.RX == 0, "touchpad as the left stick");
        }

        static void FineMouse()
        {
            Func<int, bool, int, int> run = (speed, rush, ms) =>
            {
                var log = new FakeHands();
                var hands = new Hands(log) { Speed = speed, Rush = rush };
                for (int t = 0; t < ms; t++) hands.Show(t, new[] { Pc.MoveRight }, 0, 0, 0);
                return log.X;
            };
            int usual = run(100, false, 1000);
            Check(Math.Abs(run(200, false, 1000) - 2 * usual) < 4 && run(100, true, 100) < run(100, false, 100) * .7 && run(100, true, 1000) > usual * 1.3, "mouse moved by buttons: its speed, and faster and faster");
            var place = new FakeHands();
            var point = new Hands(place);
            point.Point(.25, .75);
            Check(place.At == "0.25 0.75", "pointer sent straight to a place");
            place.At = ""; point.Point(.25, .75);
            Check(place.At == "", "and left alone while the finger does not move");
        }

        static void NewActions()
        {
            Func<string, string, Rule> act = (source, action) => new Rule { Source = source, Mode = RuleMode.Action, Action = action };
            Check(act("PAD:A", Act.Centre).Validate() == null && act("PAD:A", Act.Picture).Validate() == null && act("PAD:A", Act.Film).Validate() == null, "new special actions known");
            var pads = new FakePads();
            FakeOut made = null;
            var hands = new FakeHands();
            var p = new Profile { Rules = { act("PAD:L3", Act.Picture), act("PAD:R3", Act.Film) } };
            using (var host = new Host(p, pads, () => None, () => made = new FakeOut(), false, hands, new[] { p }))
            {
                WaitFor(() => host.Slot >= 0 && made != null);
                Thread.Sleep(60); hands.Take();
                pads.Now = With(Btn.L3);
                string typed = "";
                WaitFor(() => { typed += hands.Take() + " "; return typed.Contains("-K44"); });
                Check(typed.Contains("+K91") && typed.Contains("+K18") && typed.Contains("+K44") && typed.Contains("-K91"), "picture of the game: Windows + Alt + Print Screen (" + typed.Trim() + ")");
                pads.Now = new Pad(); Thread.Sleep(40);
                pads.Now = With(Btn.R3);
                typed = "";
                WaitFor(() => { typed += hands.Take() + " "; return typed.Contains("-K82"); });
                Check(typed.Contains("+K91") && typed.Contains("+K82"), "film of the game: Windows + Alt + R");
                var alone = new Profile { NoPad = true, Rules = { new Rule { Source = "PAD:A", Target = "K65", Mode = RuleMode.Remap } } };
                host.SetProfile(alone);
                pads.Now = new Pad(); Thread.Sleep(60); hands.Take();
                pads.Now = With(Btn.A, Btn.B);
                Check(WaitFor(() => hands.Take().Contains("+K65")) && made.Last.SameAs(new Pad()), "only the keyboard and the mouse: the virtual controller stays still");
            }
            pads.Now = new Pad();
            using (var host = new Host(new Profile(), pads, () => None, () => made = new FakeOut { Busy = 40 }))
            {
                pads.Now = With(Btn.LB);
                Check(WaitFor(() => made.Last.IsDown(Btn.LB)) && host.Failure == null, "Windows not ready yet: the button held arrives as soon as it is");
                host.Replace(() => made = new FakeOut { Kind = PadKind.PlayStation, Busy = 40 });
                Check(WaitFor(() => made.Last.IsDown(Btn.LB)) && host.Failure == null, "the same when the kind of controller changes");
                made.Busy = 40;
                pads.Now = new Pad();
                Check(WaitFor(() => !made.Last.IsDown(Btn.LB)), "and a button let go meanwhile doesn't stay held");
            }
        }

        static void Updating()
        {
            var mine = Updater.Mine;
            Func<string, string, string> page = (tag, files) => "{\"tag_name\":\"" + tag + "\",\"html_url\":\"https://github.com/XaMel17/DS4-Windows-More-Better/releases/tag/x\",\"assets\":[" + files + "]}";
            string good = "{\"name\":\"DS4.exe\",\"size\":9,\"browser_download_url\":\"https://github.com/XaMel17/DS4-Windows-More-Better/releases/download/x/DS4.exe\",\"digest\":\"sha256:" + new string('a', 64) + "\"}";
            var next = Updater.Read(page("v" + (mine.Major + 1) + ".0", "{\"name\":\"notes.txt\",\"size\":1,\"browser_download_url\":\"https://github.com/XaMel17/x\"}," + good));
            Check(Updater.IsNewer(next) && next.Address.EndsWith("/DS4.exe") && next.Bytes == 9 && next.Sha256 == new string('A', 64), "newer version found on the page");
            Check(!Updater.IsNewer(Updater.Read(page("v" + mine.ToString(3), good))) && !Updater.IsNewer(Updater.Read(page("v1.0", good))) && Updater.Read(page("latest", good)) == null && !Updater.IsNewer(null), "the same version or an older one: nothing to do");
            var small = new Version(mine.Major, mine.Minor, mine.Build + 1).ToString();
            var fix = Updater.Read(page("v" + small, good));
            Check(Updater.IsNewer(fix) && fix.Number == small && next.Number == (mine.Major + 1) + ".0", "a small correction is a new version too");
            Check(Updater.Read(page("v99.0", good.Replace("XaMel17", "Someone"))).Address == null && Updater.Read(page("v99.0", good.Replace("sha256:", "md5:"))).Address == null && Updater.Read(page("v99.0", "")).Address == null, "a file from elsewhere, or that can't be checked, is never downloaded");

            var folder = Path.Combine(Path.GetTempPath(), "g7-update-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string exe = Path.Combine(folder, "tool.exe"), from = Path.Combine(folder, "from.bin"), sha;
                File.WriteAllText(exe, "old");
                File.WriteAllText(from, "new tool!");
                using (var f = File.OpenRead(from)) sha = Installer.Hash(f);
                var r = new Release { Version = new Version(99, 0), Address = new Uri(from).AbsoluteUri, Bytes = 9, Sha256 = new string('0', 64) };
                bool refused = false;
                try { new Updater().Install(r, exe, x => { }); } catch (InvalidDataException) { refused = true; }
                Check(refused && File.ReadAllText(exe) == "old" && Directory.GetFiles(folder).Length == 2, "a damaged file changes nothing");
                r.Sha256 = sha;
                // Windows lets a running program be renamed, not replaced.
                using (new FileStream(exe, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete)) new Updater().Install(r, exe, x => { });
                bool done = File.ReadAllText(exe) == "new tool!" && File.ReadAllText(exe + ".old") == "old";
                new Updater().Undo(exe);
                Check(File.ReadAllText(exe) == "old" && !File.Exists(exe + ".old"), "the new one can't be opened: the old one is back");
                new Updater().Install(r, exe, x => { });
                Updater.CleanUp(exe);
                Check(done && !File.Exists(exe + ".old") && !File.Exists(exe + ".new"), "new version in place of the old one, which is then removed");
            }
            finally { Directory.Delete(folder, true); }
        }

        // Answers like a Nintendo controller.
        sealed class FakeSwitch : IWire
        {
            readonly BlockingCollection<byte[]> waiting = new BlockingCollection<byte[]>();
            readonly CancellationTokenSource end = new CancellationTokenSource();
            public readonly List<byte[]> Written = new List<byte[]>();
            public byte Kind = 3;
            public bool Air;
            public int Deaf; // first messages that get no answer
            public bool Ready;

            public bool Bluetooth { get { return Air; } }
            public int InputLength { get { return 64; } }
            public int OutputLength { get { return Air ? 49 : 64; } }
            public void Cancel() { end.Cancel(); }
            public bool TurnOff() { return Air; }
            public void Dispose() { }

            public bool Read(byte[] report)
            {
                byte[] next;
                try { next = waiting.Take(end.Token); } catch (OperationCanceledException) { return false; }
                Array.Clear(report, 0, report.Length);
                next.CopyTo(report, 0);
                return true;
            }

            public bool Write(byte[] r)
            {
                lock (Written) Written.Add(r);
                if (Deaf-- > 0) return true;
                if (r[0] == 0x80 && r[1] != 4) waiting.Add(new byte[] { 0x81, r[1] });
                if (r[0] != 1) return true;
                var a = new byte[64];
                a[0] = 0x21; a[13] = 0x80; a[14] = r[10];
                if (r[10] == 2) a[17] = Kind;
                if (r[10] == 3) Ready = true;
                if (r[10] == 0x10)
                {
                    Array.Copy(r, 11, a, 15, 5);
                    int where = BitConverter.ToInt32(r, 11);
                    for (int i = 0; i < r[15]; i++) a[20 + i] = 0xFF;
                    if (where == 0x603D) { Six(1500, 1600, 2000, 2100, 1400, 1300).CopyTo(a, 20); Six(2100, 2000, 1200, 1300, 1600, 1500).CopyTo(a, 29); }
                }
                waiting.Add(a);
                return true;
            }

            public void Say(byte[] report) { waiting.Add(report); }

            static byte[] Six(params int[] v) { return new[] { 0, 2, 4 }.SelectMany(i => new[] { (byte)v[i], (byte)(v[i] >> 8 | (v[i + 1] & 15) << 4), (byte)(v[i + 1] >> 4) }).ToArray(); }

            public static byte[] Report(int right, int shared, int left, int lx, int ly, int rx, int ry, double[] weight = null, double[] turn = null)
            {
                var r = new byte[64];
                r[0] = 0x30; r[2] = 0x90; r[3] = (byte)right; r[4] = (byte)shared; r[5] = (byte)left;
                Six(lx, ly, rx, ry, 0, 0).Take(6).ToArray().CopyTo(r, 6);
                for (int sample = 0; sample < 3; sample++) for (int i = 0; i < 3; i++)
                {
                    BitConverter.GetBytes((short)((weight == null ? 0 : weight[i]) * 4096)).CopyTo(r, 13 + 12 * sample + 2 * i);
                    BitConverter.GetBytes((short)((turn == null ? 0 : turn[i]) * 14.2842)).CopyTo(r, 19 + 12 * sample + 2 * i);
                }
                return r;
            }
        }

        static void Nintendo()
        {
            var known = new PadInfo { Vid = 0x057E, Pid = 0x2009 };
            var pair = new PadInfo { Vid = 0x057E, Pid = 0x200E };
            var half = new PadInfo { Vid = 0x057E, Pid = 0x2006 };
            Check(known.Name == "Switch Pro Controller" && known.IsNintendo && !known.IsJoyCon && pair.IsJoyCon && !pair.IsHalf && half.IsHalf && half.SameModel(pair) && !known.SameModel(pair) && pair.Holds(0x057E, 0x2007) && !pair.Holds(0x057E, 0x2009), "Nintendo controllers recognised");
            int v, i;
            Check(DeviceTree.TryId(@"\\?\hid#{00001124-0000-1000-8000-00805f9b34fb}_vid&0002057e_pid&2006#8&1#{4d1e55b2}", out v, out i) && v == 0x057E && i == 0x2006, "Joy-Con found over Bluetooth");

            var wire = new FakeSwitch { Deaf = 1 };
            using (var pad = new SwitchPad("usb", 0x2009, 4, () => wire))
            {
                bool ready = WaitFor(() => wire.Ready);
                wire.Say(FakeSwitch.Report(0x04 | 0x80, 0x10 | 0x20, 0x02 | 0x40, 2000 + 750, 2100 + 800, 2100, 2000 - 650, new double[] { 0, 0, 1 }, new double[] { 0, 0, 90 }));
                Pad now = new Pad();
                Check(ready && WaitFor(() => pad.TryRead(out now) && now.Buttons != 0) && now.IsDown(Btn.A) && !now.IsDown(Btn.B) && now.RT == 255 && now.LT == 0 && now.IsDown(Btn.Guide) && now.IsDown(Btn.Capture) && now.IsDown(Btn.Up) && now.IsDown(Btn.LB), "Switch Pro on the cable: woken up, then its buttons by their place");
                Check(Math.Abs(now.LX - 16384) < 60 && Math.Abs(now.LY - 16384) < 60 && now.RX == 0 && Math.Abs(now.RY + 16384) < 900, "its sticks, with their own limits: " + now.LX + " " + now.LY + " " + now.RY);
                var senses = new Senses(); var q = new Pad(); senses.Read(0, ref q, pad.Motion, true);
                Check(senses.HasMotion && Math.Abs(senses.G[1] - 1) < .01 && Math.Abs(senses.Yaw - 90) < 1 && Math.Abs(senses.Pitch) < 1 && senses.Count == 0, "its gyroscope: turning left at 90° per second");
                Check(pad.Battery == 100 && pad.Charging && !pad.Bluetooth, "its battery");
                pad.Shake(255, 0);
                Check(WaitFor(() => { lock (wire.Written) return wire.Written.Any(r => r[0] == 0x10 && r[5] == 0x72 && r[9] == 0x72 && r[3] == 0); }), "its vibration");
                pad.SetPlayer(2);
                Check(WaitFor(() => { lock (wire.Written) return wire.Written.Any(r => r[0] == 1 && r[10] == 0x30 && r[11] == 3); }), "its lights: second player");
                lock (wire.Written) Check(wire.Written.All(r => r[0] == 0x80 && r[1] <= 4 || r[0] == 0x10 || r[0] == 1 && new byte[] { 2, 3, 0x10, 0x30, 0x40, 0x48 }.Contains(r[10])), "nothing is ever written in the memory of the controller");
            }
            lock (wire.Written) { var last = wire.Written.Skip(wire.Written.Count - 2).ToList(); Check(last[0][0] == 0x10 && last[0][2] == 0 && last[1][0] == 1 && last[1][10] == 3 && last[1][11] == 0x3F, "vibration stopped at the end, and it speaks to Windows as before"); }

            var silent = new FakeSwitch { Deaf = 1000 };
            using (var pad = new SwitchPad("usb", 0x2009, 4, () => silent)) Check(WaitFor(() => pad.Ended) && !pad.Connected, "a controller that never answers is given up, then tried again");

            // The rail is up on both: stick to the left, buttons to the right.
            var t = new SwitchTuning();
            Func<SwitchSide, bool, int, int, int, int, Pad> read = (side, alone, right, left, x, y) => SwitchReport.Read(FakeSwitch.Report(right, 0, left, x, y, x, y), side, t, alone);
            Check(read(SwitchSide.Left, true, 0, 0x08, 2048, 2048).IsDown(Btn.A) && read(SwitchSide.Left, true, 0, 0x01, 2048, 2048).IsDown(Btn.B) && read(SwitchSide.Left, true, 0, 0x04, 2048, 2048).IsDown(Btn.Y) && read(SwitchSide.Left, true, 0, 0x20, 2048, 2048).IsDown(Btn.LB) && read(SwitchSide.Right, true, 0x08, 0, 2048, 2048).IsDown(Btn.A) && read(SwitchSide.Right, true, 0x02, 0, 2048, 2048).IsDown(Btn.B), "one Joy-Con held sideways: buttons");
            var l = read(SwitchSide.Left, true, 0, 0, 3448, 2048);
            var r2 = read(SwitchSide.Right, true, 0, 0, 648, 2048);
            Check(l.LY == 32767 && l.LX == 0 && r2.LY == 32767 && r2.LX == 0 && r2.RX == 0 && read(SwitchSide.Left, true, 0, 0, 2048, 648).LX == 32767 && read(SwitchSide.Right, true, 0, 0, 2048, 3448).LX == 32767, "and its stick");
            Func<SwitchSide, bool, double[], Senses> lean = (side, alone, g) => { var s = new Senses(); var q = new Pad(); s.Read(0, ref q, SwitchReport.Motion(FakeSwitch.Report(0, 0, 0, 2048, 2048, 2048, 2048, g), side, t, alone, 0), true); return s; };
            Check(Math.Abs(lean(SwitchSide.Left, true, new[] { 0, 0, 1.0 }).G[1] - 1) < .01 && Math.Abs(lean(SwitchSide.Right, true, new[] { 0, 0, -1.0 }).G[1] - 1) < .01 && Math.Abs(lean(SwitchSide.Right, false, new[] { 0, 0, -1.0 }).G[1] - 1) < .01, "lying flat, whatever the side");

            FakeSwitch a = new FakeSwitch { Air = true, Kind = 1 }, b = new FakeSwitch { Air = true, Kind = 2 };
            using (var one = new SwitchPad("l", 0x2006, 4, () => a)) using (var two = new SwitchPad("r", 0x2007, 5, () => b))
            {
                WaitFor(() => a.Ready && b.Ready);
                a.Say(FakeSwitch.Report(0, 0, 0x80 | 0x01, 2048, 2048, 0, 0)); b.Say(FakeSwitch.Report(0x01, 0x02, 0, 0, 0, 2048, 2048, new double[] { 0, 0, -1 }));
                WaitFor(() => one.Connected && two.Connected);
                var alone = JoyPair.Join(new IHidPad[] { one }, false);
                Check(alone.Single() == one && one.Alone, "one Joy-Con: held sideways");
                var both = JoyPair.Join(new IHidPad[] { one, two }, false);
                Check(both.Count == 1 && both[0].Pid == 0x200E && both[0].Slot == 4 && !one.Alone && !two.Alone && both[0].Bluetooth, "the second one arrives: a single controller, without any setting");
                a.Say(FakeSwitch.Report(0, 0, 0x80 | 0x01, 2048, 4000, 0, 0)); b.Say(FakeSwitch.Report(0x01, 0x02, 0, 0, 0, 4000, 2048, new double[] { 0, 0, -1 }));
                Pad all = new Pad();
                Check(WaitFor(() => both[0].TryRead(out all) && all.RX > 30000 && all.LY > 30000) && all.LT == 255 && all.IsDown(Btn.Down) && all.IsDown(Btn.X) && all.IsDown(Btn.Menu) && both[0].Motion != null, "both halves played together");
                a.Written.Clear();
                both[0].Shake(200, 100);
                Check(WaitFor(() => { lock (a.Written) lock (b.Written) return a.Written.Any(x => x[0] == 0x10 && x[3] > 0) && b.Written.Any(x => x[0] == 0x10 && x[3] > 0); }), "both vibrate");
                FakeSwitch c = new FakeSwitch { Air = true, Kind = 1 }, d = new FakeSwitch { Air = true, Kind = 2 };
                using (var three = new SwitchPad("l2", 0x2006, 2, () => c)) using (var four = new SwitchPad("r2", 0x2007, 3, () => d))
                {
                    WaitFor(() => c.Ready && d.Ready);
                    c.Say(FakeSwitch.Report(0, 0, 0, 2048, 2048, 0, 0)); d.Say(FakeSwitch.Report(0, 0, 0, 0, 0, 2048, 2048));
                    WaitFor(() => three.Connected && four.Connected);
                    var all4 = new IHidPad[] { one, two, three, four };
                    var pairs = JoyPair.Join(all4, false).Cast<JoyPair>().ToList();
                    Check(pairs.Count == 2 && pairs.Any(x => x.Left == one && x.Right == two) && pairs.Any(x => x.Left == three && x.Right == four), "two more: those who play together stay together");
                    d.Cancel();
                    WaitFor(() => four.Ended);
                    var rest = JoyPair.Join(all4, false).Where(x => x.Connected).ToList();
                    Check(rest.Count == 2 && rest.OfType<JoyPair>().Single().Right == two && rest.OfType<JoyPair>().Single().Left == one && rest.Contains(three) && three.Alone, "one of the second player leaves: the first player keeps both");
                }
                Check(c.Written.Any(x => x[0] == 1 && x[10] == 3 && x[11] == 0x3F), "let go: it speaks to Windows as before");
                var apart = JoyPair.Join(new IHidPad[] { one, two }, true);
                Check(apart.Count == 2 && one.Alone && two.Alone, "or two players, when asked");
                b.Cancel();
                Check(WaitFor(() => two.Ended) && !both[0].Connected && JoyPair.Join(new IHidPad[] { one, two }, false).Count(p => p.Connected) == 1 && one.Alone, "one of them leaves: the other goes on alone");
            }

            var old = new byte[50];
            old[3] = 0x01 | 0x10; old[4] = 0x02 | 0x40; old[5] = 1; old[7] = 255; old[8] = 0; old[9] = old[10] = 128; old[20] = 200; old[31] = 0xEE;
            var ps3 = OldSonyPad.Read(old);
            bool cable;
            Check(ps3.IsDown(Btn.View) && ps3.IsDown(Btn.Up) && ps3.IsDown(Btn.A) && ps3.IsDown(Btn.Guide) && ps3.RT == 200 && ps3.LT == 0 && ps3.LX == 32767 && ps3.LY == 32767 && ps3.RX == 0, "PS3 controller read");
            Check(OldSonyPad.LevelOf(0xEE, out cable) == -1 && cable && OldSonyPad.LevelOf(4, out cable) == 75 && !cable && OldSonyPad.Write(50, 90, 10)[8] == 90 && OldSonyPad.Write(50, 90, 10)[6] == 1, "its battery and vibration");
            Check(new PadInfo { Vid = 0x054C, Pid = 0x0268 }.IsPlayStation && new PadInfo { Vid = 0x7331, Pid = 1 }.IsPlayStation, "with both modes of its driver");
        }
    }
}
