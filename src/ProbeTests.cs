using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace MoreBetter
{
    // The ready-made settings, and the page that tests a controller.
    static partial class Tests
    {
        static short Tilt(double v) { return (short)Math.Round(Math.Max(-1, Math.Min(1, v)) * 32767); }

        static void Ready(string folder)
        {
            var mine = new StickSettings { Use = StickUse.Mouse, InvertY = true, Turn = 7, Speed = 60, DeadZone = 22, Curve = -80, Bent = true, Kick = 10 };
            foreach (Presets.Stick p in Enum.GetValues(typeof(Presets.Stick)))
            {
                var next = Presets.With(mine, p);
                Check(next.Use == StickUse.Mouse && next.InvertY && next.Turn == 7 && next.Speed == 60 && !next.Bent && next.Kick == 0 && Presets.Of(next) == p && mine.DeadZone == 22, Presets.NameOf(p) + ": the use and the directions stay");
            }
            Check(Presets.Of(mine) == null && Presets.Of(new StickSettings()) == Presets.Stick.Normal && Presets.Of(new TriggerSettings()) == Presets.Trigger.Normal, "which one is on");
            Func<Presets.Stick, double, double> sent = (p, v) => { short x = Tilt(v), y = 0; Presets.With(new StickSettings(), p).Apply(ref x, ref y); return x / 32767.0; };
            Check(sent(Presets.Stick.Precise, .5) < .4 && sent(Presets.Stick.Precise, 1) > .99 && sent(Presets.Stick.Quick, .5) > .58 && sent(Presets.Stick.Quick, .92) > .99, "precise: slower in the middle. Quick: faster, and full before the edge");
            Check(sent(Presets.Stick.Small, .06) > .14 && sent(Presets.Stick.Small, .02) == 0 && sent(Presets.Stick.Worn, .12) == 0 && sent(Presets.Stick.Worn, .93) > .99 && sent(Presets.Stick.Worn, .3) > .1, "small movements arrive, a worn stick stays still");
            Func<Presets.Trigger, int, int> pulled = (p, v) => { bool on = false; return Presets.With(new TriggerSettings(), p).Apply((byte)v, ref on); };
            Check(pulled(Presets.Trigger.Shot, 40) == 255 && pulled(Presets.Trigger.Shot, 10) == 0 && pulled(Presets.Trigger.Racing, 128) < 110 && pulled(Presets.Trigger.Racing, 255) == 255 && pulled(Presets.Trigger.Resting, 60) == 0 && pulled(Presets.Trigger.Resting, 255) == 255 && pulled(Presets.Trigger.Worn, 220) == 255 && pulled(Presets.Trigger.Worn, 25) == 0, "triggers");
            var held = new TriggerSettings { Stage = TriggerStage.Replace, FullAt = 88, Start = 44 };
            Check(Presets.With(held, Presets.Trigger.Shot).Stage == TriggerStage.Replace && Presets.With(held, Presets.Trigger.Shot).FullAt == 88, "the second action of a trigger stays");

            var work = Path.Combine(folder, "ready");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Directory.CreateDirectory(work);
            Motion.Force = false;
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var w = OpenWindow(new SafeServices(work) { Pads = new FakePads(), HidHide = new FakeHidHide(), CanHide = () => true, HasBus = () => true, NewPad = kind => new FakeOut { Kind = kind } });
            var root = (FrameworkElement)w.Content;
            var profile = w.Config.Profile;
            Click(Find<RadioButton>(root, "TabSticks"));
            Pump(300);
            var card = w.RightStickCard;
            var button = (Button)card.Root.FindName("ReadyChoice");
            Func<string> label = () => { Pump(60); return string.Join("", All<TextBlock>(button).Select(t => t.Text).Where(t => t.Length > 1)); };
            Check(label().StartsWith("Normal"), "says which one is on: " + label());
            card.ChooseReady(Presets.Stick.Precise);
            Check(label().StartsWith("Precise aim") && profile.RightStick.Curve == 45 && profile.LeftStick.IsDefault() && w.ToastMessage.StartsWith("Precise aim"), "one click: " + w.ToastMessage);
            Shoot(w, Path.Combine(folder, "1-stick.png"));
            Click(Find<Button>(root, "ToastAction"));
            Check(label().StartsWith("Normal") && profile.RightStick.IsDefault(), "Cancel gives back what was there");
            card.ChooseReady(Presets.Stick.Quick);
            ((Slider)card.Root.FindName("DeadZone")).Value = 9;
            Check(label().StartsWith("Yours"), "changed by hand: yours");
            Click(Find<RadioButton>(root, "TabTriggers"));
            Pump(300);
            w.LeftTriggerCard.ChooseReady(Presets.Trigger.Racing);
            Check(profile.LeftTrigger.Curve == 35 && profile.RightTrigger.IsDefault() && w.ToastMessage.StartsWith("Pedal"), "the same for a trigger");
            Shoot(w, Path.Combine(folder, "2-trigger.png"));
            string cut = "";
            w.Width = w.MinWidth; w.Height = w.MinHeight;
            foreach (var l in L.All)
            {
                w.SetLanguage(l.Key);
                foreach (var tab in new[] { "TabSticks", "TabTriggers" }) { Click(Find<RadioButton>(root, tab)); Pump(300); var c = Cut(root); if (c.Length > 0) cut += l.Key + ": " + c + " "; }
                foreach (Presets.Stick p in Enum.GetValues(typeof(Presets.Stick))) { Presets.NameOf(p); Presets.HelpOf(p); }
                foreach (Presets.Trigger p in Enum.GetValues(typeof(Presets.Trigger))) { Presets.NameOf(p); Presets.HelpOf(p); }
            }
            Check(cut == "", "nothing cut in the smallest window " + cut);
            Check(L.Missing.Count == 0, "every text translated " + string.Join(" / ", L.Missing));
            w.Close();
            Pump(200);
        }

        // Turns by so many degrees every 16 ms, then lets go.
        static StickProbe Turned(Func<double, double> reach, double step, double restX = 0, double tremble = 0)
        {
            var s = new StickProbe();
            double now = 0;
            for (double a = 0; a <= 800; a += step, now += 16) { double k = a * Math.PI / 180; s.Add(reach(a % 360) * Math.Cos(k), reach(a % 360) * Math.Sin(k), now); }
            for (int i = 0; i < 80; i++, now += 16) s.Add(restX + (i % 2 == 0 ? tremble : 0), 0, now);
            return s;
        }

        static void Probes(string folder)
        {
            var good = Turned(a => 1, 4, .01);
            Check(good.Off >= 0 && good.Off < .005 && good.Least > .99 && Math.Abs(good.Rest - .01) < .001 && good.Turned == 1, "a perfect stick: circle " + good.Off.ToString("0.000") + ", rest " + good.Rest.ToString("0.000"));
            var quick = Turned(a => 1, 50);
            Check(quick.Turned > .95 && quick.Off >= 0 && quick.Off < .01, "turned in a tenth of a second: nothing missed");
            var square = Turned(a => Math.Min(1.12, 1 / Math.Max(Math.Abs(Math.Cos(a * Math.PI / 180)), Math.Abs(Math.Sin(a * Math.PI / 180)))), 3);
            Check(square.Off > .05 && square.Off < .13, "one that goes further in the corners: " + square.Off.ToString("0.000"));
            var worn = Turned(a => a > 150 && a < 210 ? .85 : 1, 3, .13, .01);
            Check(worn.Left > .8 && worn.Left < .88 && worn.Least == worn.Left && worn.Rest > .125 && worn.Rest < .14 && worn.Shiver > .009, "a worn one: 85% to the left, rests at 13%, trembles");
            var half = new StickProbe();
            for (int i = 0; i < 90; i++) half.Add(Math.Cos(i * Math.PI / 90), Math.Sin(i * Math.PI / 90), i * 16);
            Check(half.Off < 0 && half.Turned > .45 && half.Turned < .55 && half.Rest < 0, "half of the way: no verdict yet");
            var still = new StickProbe();
            for (int i = 0; i < 90; i++) still.Add(.02, 0, i * 16);
            Check(!still.Seen && still.Rest < 0, "never moved: nothing is said");

            Func<double, double, TriggerProbe> pull = (most, rest) => { var t = new TriggerProbe(); double now = 0; for (int i = 0; i <= 20; i++, now += 16) t.Add(most * i / 20, now); for (int i = 0; i < 60; i++, now += 16) t.Add(rest, now); return t; };
            Check(pull(1, 0).Most == 1 && pull(1, 0).Rest == 0 && pull(.9, .06).Most > .89 && pull(.9, .06).Rest > .05 && pull(.3, 0).Rest < 0, "triggers");
            foreach (var f in new Func<double, double[]>[] { Feelings.Shot, Feelings.Engine, Feelings.Heart, Feelings.Rain })
            {
                var all = Enumerable.Range(0, Feelings.LengthMs / 10).Select(i => f(i * 10)).ToList();
                Check(all.All(v => v.Length == 2 && v.All(x => x > -.05 && x <= 1)) && all.Max(v => v.Max()) > .4 && all.Select(v => Math.Round(v[0] * 9) + " " + Math.Round(v[1] * 9)).Distinct().Count() > 1, "an effect that changes, within what motors can do");
            }

            var work = Path.Combine(folder, "test");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Directory.CreateDirectory(work);
            var first = new Config { HideRealController = true };
            first.Profile.Rules.Add(new Rule { Source = "PAD:A", Target = "B", Mode = RuleMode.Remap });
            first.Save(Path.Combine(work, "config.json"));
            Motion.Force = false;
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var pads = new FakePads { Vid = Models.Microsoft, Product = 0x0B12 };
            FakeOut game = null;
            var services = new SafeServices(work) { Pads = pads, HidHide = new FakeHidHide(), CanHide = () => true, HasBus = () => true, NewPad = kind => game = new FakeOut { Kind = kind } };
            var w = OpenWindow(services);
            var root = (FrameworkElement)w.Content;
            Func<string, TextBlock> text = name => (TextBlock)w.TestPage.Root.FindName(name);
            Func<string, Button> button = name => (Button)w.TestPage.Root.FindName(name);
            Click(Find<RadioButton>(root, "TabControllers"));
            Pump(300);
            Shoot(w, Path.Combine(folder, "0-options.png"));
            Click(Find<Button>(root, "OpenTest"));
            foreach (var b in new[] { Btn.A, Btn.B, Btn.X, Btn.Y, Btn.LB, Btn.RB, Btn.Up, Btn.Down, Btn.Left, Btn.LT, Btn.L3 }) { pads.Now.Set(b, true); Pump(40); pads.Now = new Pad(); Pump(20); }
            for (int a = 0; a <= 400; a += 5) { double k = a * Math.PI / 180, far = a > 150 && a < 215 ? .88 : 1; pads.Now = new Pad { LX = Tilt(far * Math.Cos(k)), LY = Tilt(far * Math.Sin(k)), RX = Tilt(Math.Cos(k)), RY = Tilt(Math.Sin(k)), RT = (byte)(a < 200 ? a : 200) }; Pump(16); }
            for (int i = 1; i <= 40; i++) { pads.Now = new Pad { LX = Tilt(.77 - i * .016), LY = Tilt(.64 - i * .016), RT = 158 }; Pump(16); }
            Pump(900);
            Shoot(w, Path.Combine(folder, "5-page.png"));
            Check(text("Apart").Visibility == Visibility.Hidden, "stopped: the page doesn't say that the game is cut off");
            Click(button("Back"));
            pads.Now = new Pad();
            Pump(300);
            var ignored = w.StartAsync();
            Check(WaitFor(() => !w.Busy && game != null, 8000), "started");
            Click(Find<Button>(root, "OpenTest"));
            Pump(300);
            Check(w.TestOpen && text("Count").Text == "0 of 16 buttons" && text("Missing").Text.StartsWith("Press every button once") && button("LeftMotor").IsVisible, "open: " + text("Count").Text);
            Shoot(w, Path.Combine(folder, "1-empty.png"));
            Check(text("Apart").IsVisible, "hidden mode: it says so");
            game.Clear();
            pads.Now.Set(Btn.A, true);
            Check(WaitFor(() => text("Count").Text == "1 of 16 buttons") && !text("Missing").Text.Contains("A,"), "one press counts");
            Pump(200);
            Check(game.Presses(Btn.B) == 0 && game.Presses(Btn.A) == 0, "the game receives nothing");
            pads.Now = new Pad();
            foreach (var b in new[] { Btn.B, Btn.X, Btn.Y, Btn.LB, Btn.Up, Btn.Down, Btn.LT }) { pads.Now.Set(b, true); Pump(60); pads.Now = new Pad(); Pump(30); }
            Check(WaitFor(() => text("Count").Text == "8 of 16 buttons") && text("Missing").Text == "Still to press: RT, RB, L3, R3, \u2190, \u2192, View, Menu", text("Missing").Text);
            for (int a = 0; a <= 400; a += 8) { double k = a * Math.PI / 180; pads.Now.LX = Tilt(Math.Cos(k)); pads.Now.LY = Tilt(Math.Sin(k)); if (a < 200) { pads.Now.RX = Tilt(Math.Cos(k)); pads.Now.RY = Tilt(Math.Sin(k)); } pads.Now.RT = (byte)Math.Min(255, a); Pump(16); }
            Shoot(w, Path.Combine(folder, "2-half.png"));
            pads.Now = new Pad { LX = Tilt(.15) };
            Check(WaitFor(() => text("LeftVerdict").Text == "It doesn't come back to the middle.") && button("LeftMend").IsVisible && text("LeftRest").Text.Contains("15%"), "a stick that drifts: " + text("LeftRest").Text + " " + text("LeftReach").Text + " " + text("LeftRound").Text);
            Check(text("RightRound").Text.StartsWith("Edge followed") && text("RightVerdict").Text == "", "the other one is not finished: " + text("RightRound").Text);
            Check(WaitFor(() => text("RightTold").Text == "From 0% to 100%: this trigger is fine."), "a good trigger: " + text("RightTold").Text);
            foreach (var b in new[] { Btn.RB, Btn.L3, Btn.R3, Btn.Left, Btn.Right, Btn.View, Btn.Menu }) { pads.Now.Set(b, true); Pump(60); pads.Now.Set(b, false); Pump(30); }
            Check(WaitFor(() => w.TestPage.Complete) && text("Count").Text == "All 16 buttons work" && text("Missing").Text == "", "all of them");
            Shoot(w, Path.Combine(folder, "3-all.png"));

            pads.ShakeNow = 0;
            Click(button("Strong"));
            Check(WaitFor(() => pads.ShakeNow == 255) && WaitFor(() => pads.ShakeNow == 0), "the strong motor alone, then nothing");
            Click(button("Light"));
            Check(WaitFor(() => pads.ShakeNow == 255 * 256) && WaitFor(() => pads.ShakeNow == 0), "the gentle one alone");
            Click(button("LeftMotor"));
            Check(WaitFor(() => { lock (services.Motors) return services.Motors.Count == 1 && services.Motors[0].Felt.Count == 1 && services.Motors[0].Felt[0] == 255; }), "a trigger alone");
            Click(button("Rain"));
            Check(WaitFor(() => pads.ShakeNow > 256), "an effect");
            Click(button("Again"));
            Check(text("Count").Text == "0 of 16 buttons" || WaitFor(() => text("Count").Text == "0 of 16 buttons"), "Start again");
            Click(button("Back"));
            Pump(300);
            Check(!w.TestOpen && pads.ShakeNow == 0 && Find<FrameworkElement>(root, "PadRows").IsVisible, "Back: the vibration stops and the page closes");
            pads.Now.Set(Btn.A, true);
            Check(WaitFor(() => game.Last.IsDown(Btn.B)), "and the game plays again");
            pads.Now = new Pad();
            Click(Find<Button>(root, "OpenTest"));
            pads.Present = false;
            Check(WaitFor(() => !w.TestOpen && w.ToastMessage.StartsWith("The controller left"), 5000), "unplugged: closed, and said");
            pads.Present = true;
            pads.Vid = Models.GameSir;
            pads.Product = 0x6700;
            Pump(1500);

            string cut = "";
            w.Width = w.MinWidth; w.Height = w.MinHeight;
            foreach (var l in L.All)
            {
                w.SetLanguage(l.Key);
                Click(Find<RadioButton>(root, "TabControllers"));
                Click(Find<Button>(root, "OpenTest"));
                pads.Now = new Pad { LX = Tilt(.9), RT = 200 }; Pump(150);
                pads.Now = new Pad { LX = Tilt(.2), RT = 20 }; Pump(1000);
                var c = Cut(w.TestPage.Root);
                if (c.Length > 0) cut += l.Key + ": " + c + " ";
                Shoot(w, Path.Combine(folder, "4-" + l.Key + ".png"));
                pads.Now = new Pad();
                Click(button("Back"));
                Pump(200);
            }
            Check(cut == "", "nothing cut in the smallest window " + cut);
            Check(L.Missing.Count == 0, "every text translated " + string.Join(" / ", L.Missing));
            w.Close();
            Pump(200);
        }
    }
}
