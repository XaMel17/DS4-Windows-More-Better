using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace MoreBetter
{
    static partial class Tests
    {
        static void Pair(string folder)
        {
            PairLogic();
            PairWindow(folder);
        }

        static Pad Sticks(int lx, int ly, int rx = 0, int ry = 0) { return new Pad { LX = (short)lx, LY = (short)ly, RX = (short)rx, RY = (short)ry }; }

        static void PairLogic()
        {
            Pad a = With(Btn.A), b = With(Btn.B);
            a.LT = 100; b.LT = 40; b.RT = 255;
            var both = a.With(b);
            Check(both.IsDown(Btn.A) && both.IsDown(Btn.B) && both.LT == 100 && both.RT == 255, "together: the buttons of both, and the trigger pressed the most");
            Check(Sticks(12000, 0).With(new Pad()).SameAs(Sticks(12000, 0)) && new Pad().With(Sticks(12000, -9000)).SameAs(Sticks(12000, -9000)), "one stick alone: exactly as it is");
            Check(Sticks(9000, 0).With(Sticks(1500, 1500)).SameAs(Sticks(9000, 0)), "a stick at rest that isn't quite in the middle doesn't move the other one");
            Check(Sticks(20000, 0).With(Sticks(0, 20000)).SameAs(Sticks(20000, 20000)), "one goes to the side, the other one forward: both");
            var far = Sticks(30000, 0).With(Sticks(30000, 0));
            var corner = Sticks(32767, 0).With(Sticks(0, 32767));
            Check(far.LX == 32767 && far.LY == 0 && Math.Abs(StickSettings.Tilt(corner.LX, corner.LY) - 1) < .001 && corner.LX == corner.LY, "never further than a real stick: " + far.LX + ", " + corner.LX);
            Check(Sticks(20000, 0).With(Sticks(-20000, 0)).SameAs(new Pad()), "one against the other: nothing");
            Check(Sticks(32767, 32767).With(Sticks(10000, 10000)).SameAs(Sticks(32767, 32767)), "square corners stay square");
            int last = -1;
            bool smooth = true;
            for (int x = 0; x <= 32767; x += 50) { int now = new Pad().With(Sticks(x, 0)).LX; smooth &= now >= last && now - last < 400; last = now; }
            Check(smooth && last > 32700, "the small dead zone has no step: " + last);
        }

        static void PairWindow(string folder)
        {
            var work = Path.Combine(folder, "pair");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Directory.CreateDirectory(work);
            var path = Path.Combine(work, "config.json");
            var first = new Config { HideRealController = false };
            first.Profile.Name = "One";
            first.Profile.Rules.Add(new Rule { Source = "PAD:A", Mode = RuleMode.Remap, Target = "X" });
            first.Profiles.Add(new Profile { Name = "Two", Vibration = 50, Rules = { new Rule { Source = "PAD:A", Mode = RuleMode.Remap, Target = "Y" } } });
            first.Pads.Add(new PadSetup { Id = "3537:1050", Profile = "Two", PlayStation = true });
            first.Save(path);

            Motion.Force = false;
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var pads = new FakePads();
            var hid = new FakeHidHide();
            var outs = new List<FakeOut>();
            var sound = new FakeSound();
            bool driver = false;
            var w = OpenWindow(new SafeServices(work) { Pads = pads, HidHide = hid, CanHide = () => driver, HasBus = () => true, FrontProcess = () => 1, ProcessName = id => "other", NewPad = kind => { var o = new FakeOut { Kind = kind }; lock (outs) outs.Add(o); return o; }, NewSound = () => sound });
            var root = (FrameworkElement)w.Content;
            Func<string, TextBlock> text = name => Find<TextBlock>(root, name);
            Func<List<FakeOut>> live = () => { lock (outs) return outs.Where(o => !o.Disposed).ToList(); };
            Click(Find<RadioButton>(root, "TabControllers"));
            Pump(100);
            var box = Find<CheckBox>(root, "Together");
            var here = Find<Button>(root, "TogetherHere");
            Check(box.IsVisible && box.IsChecked == false && !here.IsVisible && text("TogetherHelp").Text.StartsWith("A friend"), "offered in the list of controllers, off");

            Click(box);
            Pump(50);
            Check(!w.Config.Together && box.IsChecked == false && w.ToastMessage.StartsWith("HidHide is needed"), "without HidHide: what is missing is said, and nothing changes: " + w.ToastMessage);
            driver = true;
            Pump(500);
            Click(box);
            WaitFor(() => w.Config.Together && w.Config.HideRealController);
            Check(w.Config.Together && w.Config.HideRealController && w.ToastMessage.StartsWith("Connect a second controller"), "with one controller: ready for the second one, and simple mode is left: " + w.ToastMessage);
            Click(box);
            Pump(50);
            Check(!w.Config.Together, "off again");

            Plug(pads, Other(1, 0x3537, 0x1050));
            Check(WaitFor(() => here.IsVisible) && (string)here.Content == "Play as one" && text("PadHint").Text.StartsWith("Each controller"), "two controllers: offered at the top too");
            Shoot(w, Path.Combine(folder, "1-two.png"));
            Click(here);
            Pump(80);
            Check(w.Config.Together && box.IsChecked == true && (string)here.Content == "Separate them" && w.ToastMessage == "They now play as one controller." && text("PadHint").Text.StartsWith("They play as one"), "one click: " + w.ToastMessage);
            Check(Config.Load(path).Together, "and it is saved");
            Shoot(w, Path.Combine(folder, "2-one.png"));

            var ignored = w.StartAsync();
            Check(WaitFor(() => !w.Busy && live().Count > 0, 8000) && outs.Count == 1 && outs[0].Kind == PadKind.Xbox, "started: games see a single controller: " + outs.Count);
            Check(hid.All.Select(p => p.Pid).Distinct().Count() == 2, "both real ones are hidden");
            Click(Find<Button>(root, "SkipReplug"));
            Check(WaitFor(() => w.StatusSummary == "Active : GameSir G7 Pro + GameSir Tarantula Pro play as one controller."), "said at the top: " + w.StatusSummary);
            Check(WaitFor(() => w.MessageShown != null && w.MessageShown.Text == "GameSir G7 Pro + GameSir Tarantula Pro play as one controller"), "and over the game: " + (w.MessageShown == null ? "" : w.MessageShown.Text));
            var one = outs[0];
            pads.Now = With(Btn.A);
            Check(WaitFor(() => one.Last.SameAs(With(Btn.X))), "the first one plays, with its rules");
            Press(pads, 1, Btn.A);
            Check(WaitFor(() => one.Last.SameAs(With(Btn.X, Btn.Y))), "the second one plays on the same controller, with the rules of its own profile");
            pads.Now = Sticks(20000, 0);
            lock (pads.Held) pads.Held[1] = Sticks(0, 0, 0, 25000);
            Check(WaitFor(() => one.Last.LX > 19000 && one.Last.RY > 24000), "one walks, the other one aims: " + one.Last.LX + ", " + one.Last.RY);
            pads.Now = new Pad();
            Press(pads, 1);
            one.Shake(200);
            Check(pads.ShakeOf(0) == 200 && pads.ShakeOf(1) == 100, "both vibrate, each with its strength: " + pads.ShakeOf(0) + ", " + pads.ShakeOf(1));
            one.Shake(0);

            Profile mine = w.Config.Profiles.First(p => p.Name == "One"), other = w.Config.Profiles.First(p => p.Name == "Two");
            Pump(600);
            Check(!sound.Asked, "nobody wants the sound of the game: not listened to");
            mine.Sound.On = true;
            sound.Low = 1;
            Check(WaitFor(() => sound.Asked && pads.ShakeOf(0) == 255 && pads.ShakeOf(1) == 255, 2000), "the sound asked by one profile is felt in both controllers: " + pads.ShakeOf(0) + ", " + pads.ShakeOf(1));
            mine.Sound.Power = 50;
            sound.Low = .99f;
            Check(WaitFor(() => pads.ShakeOf(1) == mine.Sound.Motor(.99) && pads.ShakeOf(0) == pads.ShakeOf(1), 2000), "with the same strength: " + pads.ShakeOf(1));
            other.Sound.On = true;
            Check(WaitFor(() => pads.ShakeOf(1) == other.Sound.Motor(.99), 2000) && pads.ShakeOf(1) > pads.ShakeOf(0), "a second one with its own setting keeps it: " + pads.ShakeOf(1));
            mine.Sound.On = false;
            Check(WaitFor(() => pads.ShakeOf(0) == other.Sound.Motor(.99), 2000), "asked by the second one only: the first one feels it too");
            other.Sound.On = false; mine.Sound.On = true; other.Vibration = 0;
            Check(WaitFor(() => pads.ShakeOf(1) == 0 && pads.ShakeOf(0) > 0, 2000), "a profile without any vibration is left in peace");
            other.Vibration = 50;
            w.ChooseSlot(1);
            Click(Find<RadioButton>(root, "TabTriggers"));
            Check(WaitFor(() => text("SoundState").IsVisible && text("SoundState").Text == "It plays with GameSir G7 Pro, and feels the sound like it.", 2000) && !Find<FrameworkElement>(root, "SoundTune").IsVisible && Find<CheckBox>(root, "SoundOn").IsChecked == false, "its page says why it vibrates: " + text("SoundState").Text);
            Find<ScrollViewer>(root, "TriggersPage").ScrollToEnd();
            Shoot(w, Path.Combine(folder, "6-sound.png"));
            Click(here);
            Check(WaitFor(() => live().Count == 2 && pads.ShakeOf(1) == 0 && pads.ShakeOf(0) > 0, 4000), "separated: each one follows its own profile again");
            Click(here);
            Check(WaitFor(() => live().Count == 1 && pads.ShakeOf(1) > 0, 4000), "and together again");
            mine.Sound.On = false;
            Check(WaitFor(() => !sound.Asked && pads.ShakeOf(0) == 0 && pads.ShakeOf(1) == 0, 2000), "turned off: both stop");
            sound.Low = 0;
            Click(Find<RadioButton>(root, "TabControllers"));
            Pump(60);

            w.ChooseSlot(1);
            Pump(60);
            Check(Find<RadioButton>(root, "KindXbox").IsChecked == true && text("KindTitle").Text == "Controller seen by games", "the second one chosen: what games see is still the same controller");
            Check(All<TextBlock>(Find<StackPanel>(root, "PadRows")).Any(t => t.Text.EndsWith("plays with GameSir G7 Pro")), "its line says who it plays with");
            Shoot(w, Path.Combine(folder, "3-playing.png"));
            Click(Find<RadioButton>(root, "KindPlayStation"));
            Check(WaitFor(() => !w.Busy && live().Count == 1 && live()[0].Kind == PadKind.PlayStation, 4000), "PS4 chosen from there: the controller seen by games changes, still a single one");
            one = live()[0];
            Press(pads, 1, Btn.A);
            Check(WaitFor(() => one.Last.SameAs(With(Btn.Y))), "and the second one still plays through it");
            Press(pads, 1);

            pads.Present = false;
            Pump(600);
            Press(pads, 1, Btn.A);
            Check(WaitFor(() => one.Last.SameAs(With(Btn.Y))) && !one.Disposed && live().Count == 1, "the first one unplugged: the second one keeps playing on the same controller");
            Press(pads, 1);
            pads.Present = true;
            Pump(900);
            pads.Now = With(Btn.A);
            Check(WaitFor(() => one.Last.SameAs(With(Btn.X))) && live().Count == 1, "plugged back in: it plays again too");
            pads.Now = new Pad();

            Plug(pads, Other(2, 0x045E, 0x0B12));
            Check(WaitFor(() => w.SeatCount == 3, 3000), "a third one while playing");
            Pump(900);
            Press(pads, 2, Btn.B);
            Check(WaitFor(() => one.Last.SameAs(With(Btn.B))) && live().Count == 1, "it joins too, without another virtual controller even for a moment: " + outs.Count);
            Press(pads, 2);
            Unplug(pads, 2);

            Click(here);
            Check(WaitFor(() => live().Count == 3, 4000) && !one.Disposed && (string)here.Content == "Play as one", "separated while playing: each one its own, the first one keeps its place");
            Press(pads, 1, Btn.A);
            Check(WaitFor(() => live().Skip(1).Any(o => o.Last.SameAs(With(Btn.Y)))) && one.Last.SameAs(new Pad()), "and the second one no longer moves the first");
            Press(pads, 1);
            Click(here);
            Check(WaitFor(() => live().Count == 1, 4000) && !one.Disposed, "together again: back to one");

            w.SetUsed(0, false).Wait(1);
            Check(WaitFor(() => !w.Busy && one.Disposed && live().Count >= 1, 6000), "the first one left alone by the tool: the next one takes the lead");
            Pump(600);
            Press(pads, 1, Btn.A);
            Check(WaitFor(() => live().Count == 1 && live()[0].Last.SameAs(With(Btn.Y)), 3000), "and still reaches the game: " + live().Count);
            Press(pads, 1);
            w.SetUsed(0, true).Wait(1);
            Pump(900);
            pads.Now = With(Btn.A);
            Check(WaitFor(() => live().Count == 1 && live()[0].Last.SameAs(With(Btn.X)), 4000), "used again: it joins");
            pads.Now = new Pad();

            w.SetMode(false).Wait(1);
            Check(WaitFor(() => !w.Busy && live().Count > 1, 8000) && text("TogetherHelp").Text.StartsWith("Waiting"), "simple mode chosen: separated, and it says why: " + live().Count);
            Shoot(w, Path.Combine(folder, "4-waiting.png"));
            w.SetMode(true).Wait(1);
            Check(WaitFor(() => !w.Busy && live().Count == 1, 8000), "hidden again: together again");
            w.StopAsync().Wait(1);
            Check(WaitFor(() => !w.Busy && live().Count == 0, 5000), "stopped: nothing stays");
            foreach (var language in new[] { "fr", "de", "pt" }) { w.SetLanguage(language); Pump(80); Shoot(w, Path.Combine(folder, "5-" + language + ".png")); }
            Check(L.Missing.Count == 0, "no missing translation " + string.Join(" / ", L.Missing));
            w.SetLanguage("en");
            w.Close();
            Pump(50);
            Labels.PlayStation = Labels.HeldPlayStation = Labels.HeldDualSense = false;
        }
    }
}
