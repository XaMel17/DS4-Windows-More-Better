using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace MoreBetter
{
    static partial class Tests
    {
        class FakeMotors : IMotors
        {
            public volatile bool Closed;
            public volatile int Problem; // the error of Windows
            public volatile int Triggers, Grips, Orders; // left + right * 256, large + small * 256
            public readonly List<int> Felt = new List<int>();
            public int Error { get { return Problem; } }
            public void Set(PadInfo pad, byte left, byte right, byte large, byte small)
            {
                Triggers = left + right * 256; Grips = large + small * 256; Orders++;
                if (Triggers > 0) lock (Felt) if (Felt.Count == 0 || Felt[Felt.Count - 1] != Triggers) Felt.Add(Triggers);
            }
            public void Dispose() { Closed = true; Triggers = Grips = 0; }
        }

        class FakeLine : IMotorLine
        {
            public static readonly List<byte[]> Sent = new List<byte[]>();
            public static volatile bool Cut;
            public static volatile int Opened, Closed;
            public FakeLine() { if (Cut) throw new Win32Exception(1167); Opened++; }
            public void Send(byte[] order) { if (Cut) throw new Win32Exception(1167); lock (Sent) Sent.Add(order); }
            public void Dispose() { Closed++; }
            public static List<byte[]> Take() { lock (Sent) { var all = Sent.ToList(); Sent.Clear(); return all; } }
        }

        static void MotorTests()
        {
            MotorOrders();
            MotorMix();
        }

        static void MotorOrders()
        {
            Check(DriverLine.Write(10, 20, 30, 40).SequenceEqual(new byte[] { 0, 0, 30, 40, 2, 1, 1, 10, 20 }), "the message of XInput, with the two triggers at its end");
            Func<int, int, bool> fits = (vid, pid) => TriggerMotors.MayFit(new PadInfo { Slot = 0, Vid = vid, Pid = pid });
            Check(fits(0x3537, 0x6700) && fits(0x045E, 0x0B12) && !fits(0x045E, 0x028E) && !fits(0x045E, 0x0719) && !TriggerMotors.MayFit(null) && !TriggerMotors.MayFit(new PadInfo { Slot = HidPads.FirstSlot, Vid = 0x054C, Pid = 0x0CE6 }), "only for controllers that can have these motors");
            int code = 0;
            try { new DriverLine(new PadInfo { Slot = 0, Vid = 0x1234, Pid = 0x5678, Devices = new[] { @"HID\VID_1234&PID_5678&IG_00\NOWHERE" } }); }
            catch (Win32Exception e) { code = e.NativeErrorCode; }
            Check(code == 1167, "a controller that is not there: said, and nothing is opened");
            var pad = new PadInfo { Slot = 0, Vid = 0x3537, Pid = 0x6700 };
            using (var m = new TriggerMotors(p => new FakeLine()))
            {
                Thread.Sleep(100);
                Check(FakeLine.Opened == 0, "nothing is opened before the first order");
                m.Set(pad, 200, 0, 0, 0);
                Check(WaitFor(() => { lock (FakeLine.Sent) return FakeLine.Sent.Count == 1; }) && FakeLine.Take()[0][7] == 200 && m.Error == 0, "an order is sent once, the driver keeps it");
                Thread.Sleep(400);
                Check(FakeLine.Take().Count == 0, "and then silent");
                FakeLine.Cut = true;
                m.Set(pad, 100, 100, 0, 0);
                Check(WaitFor(() => m.Error == 1167), "the controller leaves: said");
                FakeLine.Cut = false;
                Check(WaitFor(() => m.Error == 0, 3000) && FakeLine.Opened == 2 && FakeLine.Take().Last()[8] == 100, "it comes back: found again by itself, with the last order");
            }
            Check(FakeLine.Take().Last().Skip(7).All(b => b == 0) && FakeLine.Closed == FakeLine.Opened, "closed: the motors are stopped first");
            FakeLine.Opened = 0;
            new TriggerMotors(p => new FakeLine()).Dispose();
            Check(FakeLine.Opened == 0, "closed before any order: nothing is sent");
        }

        static void MotorMix()
        {
            var pads = new FakePads();
            FakeOut made = null;
            var sound = new FakeSound();
            var motors = new FakeMotors();
            var on = new Profile { TriggerShake = true };
            using (var host = new Host(on, pads, () => None, () => made = new FakeOut()) { Sound = sound })
            {
                pads.Now = With(Btn.A);
                made.Shake(100);
                Check(WaitFor(() => pads.ShakeNow == 100 + 100 * 256), "without a way to the triggers, the grips as before");
                host.Four = motors;
                made.Shake(120);
                Check(WaitFor(() => motors.Triggers == 120 + 120 * 256 && motors.Grips == 120 + 120 * 256) && pads.ShakeNow == 0, "the light vibration of the game is in both triggers too, and the usual way is quiet");
                pads.Now = new Pad { RT = 200 };
                Check(WaitFor(() => motors.Triggers == 120 * 256), "a trigger held: only there");
                pads.Now = new Pad { LT = 200, RT = 200 };
                Check(WaitFor(() => motors.Triggers == 120 + 120 * 256), "both held: both");
                pads.Now = new Pad { LT = 200 };
                Check(WaitFor(() => motors.Triggers == 120), "the left one alone");
                int wrong = 0;
                pads.RumbleMs = 2; // as slow as a real one
                for (int i = 0; i < 100; i++)
                {
                    bool left = i % 2 == 0;
                    host.Four = null;
                    made.Shake(0);
                    pads.Now = new Pad();
                    Thread.Sleep(3);
                    host.Four = motors;
                    pads.Now = left ? new Pad { LT = 200 } : new Pad { RT = 200 };
                    Thread.SpinWait(i * 400 % 30000);
                    made.Shake(77);
                    if (!SpinWait.SpinUntil(() => motors.Triggers == (left ? 77 : 77 * 256), 60)) wrong++;
                }
                pads.RumbleMs = 0;
                Check(wrong == 0, "a trigger pulled at the very moment the game shakes: always the right one, " + wrong + " wrong out of 100");
                pads.Now = new Pad { LT = 200 };
                on.TriggerPower = 50;
                made.Shake(100);
                Check(WaitFor(() => motors.Triggers == 50 && motors.Grips == 100 + 100 * 256), "its strength only changes the triggers");
                on.TriggerPower = 100;
                made.Shake(0);
                Check(WaitFor(() => motors.Triggers == 0 && motors.Grips == 0), "the game stops: everything stops");
                on.Sound.On = true;
                sound.High = 1;
                Check(WaitFor(() => motors.Triggers == 255 && motors.Grips == 0), "a shot heard: in the trigger that is held, not in the grips");
                sound.High = 0; sound.Low = 1;
                Check(WaitFor(() => motors.Triggers == 0 && motors.Grips == 255), "an explosion: in the grips");
                on.SwapMotors = true;
                Check(WaitFor(() => motors.Grips == 255 * 256), "the grips can still be swapped");
                on.SwapMotors = false;
                sound.Low = 0; sound.High = 1;
                WaitFor(() => motors.Triggers == 255);
                motors.Problem = 1167;
                Check(WaitFor(() => pads.ShakeNow == 255 * 256), "the way is lost: back in the grips");
                motors.Problem = 0;
                Check(WaitFor(() => motors.Triggers == 255 && pads.ShakeNow == 0), "found again: back in the triggers");
                host.SetProfile(new Profile { Sound = { On = true } });
                Check(WaitFor(() => motors.Triggers == 0 && motors.Grips == 255 * 256), "a profile without it: all in the grips");
                host.Four = null;
                sound.High = 0;
                Check(WaitFor(() => pads.ShakeNow == 0), "the end");
            }
            sound.High = 1;
            using (var host = new Host(on, pads, () => None, () => made = new FakeOut(), true) { Sound = sound, Four = motors })
            {
                int before = motors.Orders;
                made.Shake(100);
                Thread.Sleep(80);
                Check(motors.Orders == before, "simple mode: the real controller is left to the game");
            }
        }

        static void MotorWindow(string folder)
        {
            var work = Path.Combine(folder, "trial");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Directory.CreateDirectory(work);
            var path = Path.Combine(work, "config.json");
            var first = new Config { HideRealController = true };
            first.Profiles.Add(new Profile { Name = "Two" });
            first.Save(path);
            Motion.Force = false;
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var pads = new FakePads();
            FakeOut game = null;
            var services = new SafeServices(work) { Pads = pads, HidHide = new FakeHidHide(), CanHide = () => true, HasBus = () => true, NewPad = kind => game = new FakeOut { Kind = kind } };
            var w = OpenWindow(services);
            var root = (FrameworkElement)w.Content;
            Func<string> says = () => Find<TextBlock>(root, "TriggerState").Text, asks = () => Find<TextBlock>(root, "TrialText").Text;
            Func<string, bool> seen = name => Find<FrameworkElement>(root, name).IsVisible;
            Func<string, bool> waits = text => WaitFor(() => seen("TrialAnswers") && asks().StartsWith(text), 6000);
            Func<int, FakeMotors> tried = i => { lock (services.Motors) return services.Motors.Count > i ? services.Motors[i] : null; };
            Func<string> kept = () => Config.Load(path).Pads.First().Triggers;
            Click(Find<RadioButton>(root, "TabTriggers"));
            Pump(100);
            var box = Find<CheckBox>(root, "TriggerShake");
            Check(box.IsChecked == false && !seen("TriggerBox"), "off: one line on the page");
            Click(box);
            Check(WaitFor(() => tried(0) != null) && !seen("TrialAnswers") && !seen("TriggerTune") && asks().StartsWith("Keep the controller in your hands"), "on: the triggers are tried first");
            Check(waits("Did the triggers shake") && tried(0).Felt.SequenceEqual(new[] { 255, 255 * 256 }) && tried(0).Closed, "the left trigger, then the right one, and the question");
            Find<ScrollViewer>(root, "TriggersPage").ScrollToEnd();
            Pump(100);
            Shoot(w, Path.Combine(folder, "1-question.png"));
            Click(Find<Button>(root, "TrialAgain"));
            Check(WaitFor(() => tried(1) != null) && waits("Did the triggers shake"), "once more");
            Click(Find<Button>(root, "TrialStop"));
            Check(WaitFor(() => !w.Trying && box.IsChecked == false) && !w.Config.Profile.TriggerShake && w.Config.Pads.All(x => x.Triggers == ""), "cancelled: off, and nothing remembered");
            Click(box);
            waits("Did the triggers shake");
            Click(Find<Button>(root, "TrialNo"));
            Check(WaitFor(() => !w.Trying && kept() == TriggerMotors.None) && box.IsChecked == false && w.ToastMessage.StartsWith("Nothing felt in the triggers") && !seen("TriggerBox"), "nothing felt: said, and remembered");
            services.Refusal = 87;
            Click(box);
            Check(WaitFor(() => !w.Trying && w.ToastMessage.Contains("(error 87)"), 4000) && box.IsChecked == false, "Windows refuses: said, without a question: " + w.ToastMessage);
            services.Refusal = 0;

            var ignored = w.StartAsync();
            WaitFor(() => !w.Busy && w.Host != null, 8000);
            Click(Find<Button>(root, "SkipReplug"));
            lock (services.Motors) services.Motors.Clear();
            Click(box);
            waits("Did the triggers shake");
            Click(Find<Button>(root, "TrialYes"));
            Check(WaitFor(() => !w.Trying && kept() == TriggerMotors.Felt) && box.IsChecked == true && Config.Load(path).Profile.TriggerShake, "felt: remembered for this controller");
            Check(WaitFor(() => tried(1) != null && w.Host.Four == tried(1)) && WaitFor(() => says().StartsWith("The light vibrations of the game go")) && seen("TriggerTune") && !seen("TriggerFind"), "and used at once: " + says());
            tried(1).Problem = 1167;
            Check(WaitFor(() => says().StartsWith("The triggers can't be reached for now (error 1167)")), "a problem while playing: said here");
            tried(1).Problem = 0;
            pads.Now = new Pad { RT = 255 };
            game.Shake(80);
            Check(WaitFor(() => tried(1).Triggers == 80 * 256), "the game shakes the trigger that is held");
            Find<Slider>(root, "TriggerPower").Value = 200;
            game.Shake(90);
            Check(WaitFor(() => tried(1).Triggers == 180 * 256) && Find<TextBlock>(root, "TriggerPowerText").Text == "200%", "as strong as asked");
            game.Shake(0);
            pads.Now = new Pad();
            Pump(100);
            Shoot(w, Path.Combine(folder, "3-on.png"));
            lock (tried(1).Felt) tried(1).Felt.Clear();
            Click(Find<Button>(root, "TestVibration"));
            Check(WaitFor(() => { lock (tried(1).Felt) return tried(1).Felt.SequenceEqual(new[] { 255, 255 * 256 }); }, 4000) && WaitFor(() => pads.ShakeNow > 0) && WaitFor(() => pads.ShakeNow == 0), "the test: one trigger, the other one, then the grips");
            w.SwitchProfile(w.Config.Profiles[1], null);
            Check(WaitFor(() => tried(1).Closed && w.Host.Four == null) && box.IsChecked == false && !seen("TriggerBox"), "a profile without it: closed");
            w.SwitchProfile(w.Config.Profiles[0], null);
            Check(WaitFor(() => tried(2) != null && w.Host.Four == tried(2)) && !w.Trying && box.IsChecked == true, "and back, without asking again");
            Click(box);
            Check(WaitFor(() => w.Host.Four == null && tried(2).Closed) && kept() == TriggerMotors.Felt, "turned off: closed, what was known stays");
            Click(box);
            Check(WaitFor(() => w.Host.Four != null) && !w.Trying, "on again: straight to work");
            w.Config.Pads.First().Triggers = "";
            Check(WaitFor(() => seen("TriggerFind") && says() == "Not tried yet with this controller."), "another controller never tried: offered");
            Shoot(w, Path.Combine(folder, "2-new.png"));
            Click(Find<Button>(root, "TriggerFind"));
            WaitFor(() => w.Trying);
            pads.Present = false;
            Check(WaitFor(() => !w.Trying, 6000), "unplugged during the test: it ends");
            pads.Present = true;
            WaitFor(() => w.Host.Slot >= 0, 4000);
            Click(box);
            waits("Did the triggers shake");
            Click(Find<Button>(root, "TrialYes"));
            WaitFor(() => !w.Trying && box.IsChecked == true);
            w.Width = w.MinWidth;
            var cut = "";
            var card = (FrameworkElement)box.Parent;
            var page = Find<ScrollViewer>(root, "TriggersPage");
            foreach (var l in L.All.Select(x => x.Key).Where(x => x != L.English))
            {
                w.SetLanguage(l);
                Pump(700);
                page.ScrollToEnd();
                Pump(60);
                Shoot(w, Path.Combine(folder, "4-" + l + ".png"));
                cut += Cut(card);
            }
            w.SetLanguage(L.French);
            w.Config.Pads.First().Triggers = "";
            WaitFor(() => seen("TriggerFind"));
            cut += Cut(card);
            Click(Find<Button>(root, "TriggerFind"));
            WaitFor(() => seen("TrialAnswers"), 6000);
            cut += Cut(card);
            Shoot(w, Path.Combine(folder, "5-fr.png"));
            Click(Find<Button>(root, "TrialYes"));
            WaitFor(() => !w.Trying);
            Check(cut.Length == 0, "smallest window, in every language: no text is cut " + cut);
            Check(L.Missing.Count == 0, "every text is translated " + string.Join(" / ", L.Missing));
            var stops = w.StopAsync();
            WaitFor(() => stops.IsCompleted, 5000);
            Check(WaitFor(() => { lock (services.Motors) return services.Motors.All(m => m.Closed); }), "stopped: every way is closed");
            w.Close();
            Pump(200);
        }
    }
}
