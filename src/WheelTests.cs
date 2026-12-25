using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace MoreBetter
{
    static partial class Tests
    {
        const string FourWays = "Medkit=K52, Shield=A+LB, =Y, Reload%2C%20all=X";

        static Pad Aim(double degrees, double tilt, bool left = false, params Btn[] held)
        {
            var p = With(held);
            short x = (short)(32767 * tilt * Math.Sin(degrees * Math.PI / 180)), y = (short)(32767 * tilt * Math.Cos(degrees * Math.PI / 180));
            if (left) { p.LX = x; p.LY = y; } else { p.RX = x; p.RY = y; }
            return p;
        }

        static void WheelRules()
        {
            var list = WheelText.Parse(FourWays);
            Check(list.Count == 4 && list[0].Name == "Medkit" && list[3].Name == "Reload, all" && list[1].Buttons.Count == 2 && WheelText.Format(list) == FourWays, "choices as text and back: " + WheelText.Format(list));
            Check(WheelText.Check(list) == null && WheelText.Check(WheelText.Parse("a=A")) != null && WheelText.Check(WheelText.Parse("a=A, b=")).Contains("2") && WheelText.Check(WheelText.Parse("a=A, b=LTFull")) != null, "what is missing is told");

            var rule = new Rule { Source = "KEY:97", Mode = RuleMode.Wheel, Wheel = FourWays };
            var on = new[] { "KEY:97" };
            var e = new Engine(new[] { rule });
            double t = 0;
            Func<double, Pad, ICollection<string>, Pad> play = (ms, pad, keys) => { var o = new Pad(); for (double end = t + ms; t < end; t++) o = e.Tick(t, pad, keys); return o; };
            Check(play(5, Aim(90, 1), None).RX > 32000 && e.Open == null, "without the button the stick is free");
            play(50, new Pad(), None);
            Check(play(5, new Pad(), on).SameAs(new Pad()) && e.Open == rule && e.Aimed == -1 && e.IsActive(rule), "button held: the wheel opens, nothing aimed at");
            Check(play(20, Aim(90, 1), on).SameAs(new Pad()) && e.Aimed == 1, "stick to the right: second choice, and the game doesn't see the stick");
            Check(play(20, Aim(138, 1), on).SameAs(new Pad()) && e.Aimed == 1, "just past the edge: no hesitation");
            play(20, Aim(180, .3), on);
            Check(e.Aimed == 1, "a stick on its way back keeps the choice");
            var o1 = play(20, Aim(100, .6), None);
            Check(e.Open == null && o1.SameAs(With(Btn.A, Btn.LB)), "let go: the choice is sent, without the stick: " + MacroText.Join(o1.Held()));
            Check(play(100, Aim(100, .6), None).SameAs(new Pad()), "then released, and the stick still waits for the middle");
            play(5, new Pad(), None);
            Check(play(5, Aim(100, .6), None).RX > 10000, "back in the middle once: the stick is free again");

            play(5, new Pad(), on); play(20, Aim(0, 1), on); play(100, new Pad(), on);
            Check(e.Aimed == 0, "stick back in the middle for a tenth of a second: still chosen");
            play(5, new Pad(), None);
            Check(e.Keys.Single() == Pc.Key(52), "a choice can be a keyboard key");
            play(100, new Pad(), None);
            Check(e.Keys.Count == 0, "released after a moment");
            play(5, new Pad(), on); play(20, Aim(0, 1), on); play(500, new Pad(), on);
            Check(e.Aimed == -1 && play(20, new Pad(), None).SameAs(new Pad()) && e.Keys.Count == 0, "left in the middle for longer: cancelled");

            var hand = new WheelHand();
            var found = Enumerable.Range(0, 8).Select(i => { hand.Move(0, Aim(i * 45, 1).RX, Aim(i * 45, 1).RY, 8); return hand.At; }).ToArray();
            Check(found.SequenceEqual(Enumerable.Range(0, 8)), "eight choices, all reachable: " + string.Join(" ", found));

            // Long press on a front button: a short one stays itself.
            var longer = new Rule { Source = "PAD:LB", Gesture = Gesture.Long, Mode = RuleMode.Wheel, Wheel = FourWays, WheelLeft = true };
            e = new Engine(new[] { longer }); t = 0;
            play(100, With(Btn.LB), None);
            bool closed = e.Open == null;
            var shortPress = play(20, new Pad(), None);
            play(200, new Pad(), None);
            play(400, With(Btn.LB), None);
            Check(closed && shortPress.SameAs(With(Btn.LB)) && e.Open == longer, "long press: opens the wheel, a short one is still sent");
            Check(play(20, Aim(180, 1, true, Btn.LB), None).SameAs(new Pad()) && e.Aimed == 2, "chosen with the left stick");
            Check(play(20, new Pad(), None).SameAs(With(Btn.Y)), "sent when let go");

            // Another profile while it is open.
            e = new Engine(new[] { rule }); t = 0;
            play(5, new Pad(), on); play(10, Aim(90, 1), on);
            e = new Engine(new[] { rule, new Rule { Source = "PAD:A", Mode = RuleMode.Remap, Target = "B" } }, e);
            Check(play(5, Aim(90, 1), on).SameAs(new Pad()) && e.Open == rule && e.Aimed == 1, "a rule added meanwhile: the wheel stays");
            e = new Engine(new Rule[0], e);
            Check(play(5, Aim(90, 1), on).SameAs(new Pad()) && e.Open == null && play(5, new Pad(), None).SameAs(new Pad()), "another profile: closed, nothing sent");
            e = new Engine(new[] { rule }, new Engine(new Rule[0]));
            Check(play(5, new Pad(), on).SameAs(new Pad()) && e.Open == null, "a button already held when the profile changed doesn't open it");

            var adds = new Engine(new[] { rule });
            adds.Tick(0, new Pad(), on, true); adds.Tick(1, Aim(90, 1), on, true);
            Check(adds.Tick(2, Aim(90, 1), None, true).SameAs(With(Btn.A, Btn.LB)), "simple mode: only the choice is added");
        }

        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", EntryPoint = "GetWindowLong")] static extern int StyleOf(IntPtr window, int index);

        static void Wheels(string folder)
        {
            WheelRules();
            var work = Path.Combine(folder, "wheel");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Motion.Force = false;
            var pads = new FakePads();
            var outs = new List<FakeOut>();
            var services = new SafeServices(work) { Pads = pads, HidHide = new FakeHidHide(), CanHide = () => true, HasBus = () => true, FrontProcess = () => 1, ProcessName = id => "other", NewPad = kind => { var o = new FakeOut { Kind = kind }; outs.Add(o); return o; } };
            var w = OpenWindow(services);
            var root = (FrameworkElement)w.Content;
            var ed = w.Editor.Root;
            Func<string, string> text = name => Find<TextBlock>(ed, name).Text;

            w.NewRule("KEY:97");
            Click(Find<RadioButton>(ed, "ModeRemap"));
            w.Editor.Pick(Btn.B);
            Click(Find<RadioButton>(ed, "ModeWheel"));
            Pump(50);
            var view = Find<WheelView>(ed, "Wheel");
            Check(view.IsVisible && text("SliceTitle") == "Choice 1 of 4" && !Find<Button>(ed, "Save").IsEnabled && text("Summary").Contains("2"), "a new radial menu: four choices, the first one takes the button already chosen: " + text("Summary"));
            var name1 = Find<TextBox>(ed, "SliceName");
            name1.Text = "Medkit";
            for (int i = 1; i < 4; i++) { view.Pick(i); name1.Text = new[] { "", "Shield", "", "Ammo, all" }[i]; w.Editor.Pick(new[] { Btn.A, Btn.X, Btn.Y, Btn.Up }[i]); }
            Check(Find<Button>(ed, "Save").IsEnabled && text("ButtonsTitle") == "“Ammo, all” sends" && text("Summary").StartsWith("While you hold") && text("Summary").Contains("right stick"), "each choice has its name and its buttons: " + text("Summary"));
            Click(Find<Button>(ed, "SliceAdd"));
            Check(text("SliceTitle") == "Choice 5 of 5" && name1.Text == "" && !Find<Button>(ed, "Save").IsEnabled, "one more choice, still empty");
            w.Editor.Pick(Btn.LB);
            Click(Find<Button>(ed, "SliceOn"));
            Check(text("SliceTitle") == "Choice 1 of 5", "moved around the wheel");
            pads.Now = Aim(72, 1);
            Pump(80);
            Check(view.Aimed == 1, "the real stick shows what it would choose: " + view.Aimed);
            Shoot(w, Path.Combine(folder, "1-editor.png"));
            Find<FrameworkElement>(ed, "ButtonsRow").BringIntoView();
            Shoot(w, Path.Combine(folder, "1b-editor.png"));
            pads.Now = new Pad();
            Click(Find<Button>(ed, "SliceDelete"));
            Check(text("SliceTitle") == "Choice 1 of 4" && name1.Text == "Medkit", "and deleted");
            var delete = Find<Button>(ed, "SliceDelete");
            Check(delete.IsVisible && (string)delete.Content == "Delete this choice" && delete.IsEnabled && delete.ToolTip == null, "the button that deletes a choice says so");
            w.Editor.Save();
            Pump(50);
            var saved = Config.Load(Path.Combine(work, "config.json")).Profile.Rules.Single();
            Check(saved.Mode == RuleMode.Wheel && WheelText.Format(WheelText.Parse(saved.Wheel)) == "Medkit=B, Shield=X, =Y, Ammo%2C%20all=Up" && saved.Validate() == null, "saved: " + saved.Wheel);
            var cards = All<TextBlock>(Find<StackPanel>(root, "RuleList")).Select(x => x.Text).ToList();
            w.Edit(w.Rules.Single());
            Click(Find<Button>(ed, "SliceDelete"));
            Click(Find<Button>(ed, "SliceDelete"));
            Check(text("SliceTitle") == "Choice 1 of 2" && !delete.IsEnabled && ((string)delete.ToolTip).Contains("two"), "two choices stay, and the button says why");
            Shoot(w, Path.Combine(folder, "1c-two.png"));
            w.Editor.Open(new Rule { Source = "KEY:97" }, "");
            w.Editor.Escape();
            Check(cards.Contains("Radial menu") && cards.Contains("Medkit, Shield, Y, Ammo, all"), "said in the list");
            Shoot(w, Path.Combine(folder, "2-list.png"));

            Check(w.WheelShown == null, "no window for it before the start");
            w.StartAsync().Wait(1);
            WaitFor(() => !w.Busy && outs.Count == 1);
            var before = GetForegroundWindow();
            Check(w.WheelShown != null && !w.WheelShown.IsVisible, "started: ready, not shown");
            w.Raw.Hold(-10, new[] { "KEY:97" }, 0);
            Check(WaitFor(() => w.WheelShown.IsVisible) && w.WheelShown.View.Aimed == -1, "button held: the wheel is on the screen");
            const int through = 0x20 | 0x08000000 | 0x80000;
            Check((StyleOf(new WindowInteropHelper(w.WheelShown).Handle, -20) & through) == through && GetForegroundWindow() == before && !w.WheelShown.IsActive, "the mouse goes through it, and the game keeps the keyboard");
            pads.Now = Aim(90, 1);
            Check(WaitFor(() => w.WheelShown.View.Aimed == 1) && outs[0].Last.SameAs(new Pad()), "the choice lights up, the game sees nothing of the stick");
            var picture = w.WheelShown;
            Check(picture.ActualWidth > 300 && Math.Abs(picture.ActualWidth - picture.ActualHeight) < 1, "large enough: " + picture.ActualWidth);
            Shoot(picture, Path.Combine(folder, "3-wheel.png"));
            outs[0].Clear();
            w.Raw.Hold(-10, None, 0);
            Check(WaitFor(() => !w.WheelShown.IsVisible) && outs[0].Presses(Btn.X) == 1, "let go: the wheel leaves, the choice is sent once");
            pads.Now = new Pad();
            Pump(60);
            w.Raw.Hold(-10, new[] { "KEY:97" }, 0);
            WaitFor(() => w.WheelShown.IsVisible);
            w.StopAsync().Wait(1);
            Check(WaitFor(() => !w.Busy && !w.WheelShown.IsVisible), "tool stopped: nothing stays on the screen");
            w.Raw.Hold(-10, None, 0);

            w.Edit(w.Rules[0]);
            foreach (var language in L.All.Select(l => l.Key))
            {
                w.SetLanguage(language);
                w.Editor.Rename();
                Pump(60);
                Check(L.Missing.Count == 0, language + ": no missing translation " + string.Join(" / ", L.Missing));
                Find<FrameworkElement>(ed, "ButtonsRow").BringIntoView();
                Shoot(w, Path.Combine(folder, "4-" + language + ".png"));
            }
            w.SetLanguage(L.English);
            w.Close();
            Pump(50);
        }
    }
}
