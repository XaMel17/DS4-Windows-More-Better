using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using Path = System.IO.Path;

namespace MoreBetter
{
    static partial class Tests
    {
        static void NearbyLogic()
        {
            Check(new[] { "Joy-Con (L)", "Joy-Con (R)", "Pro Controller", "Lic Pro Controller" }.All(Nearby.Fits) && !new[] { null, "", "Joy-Con 2 (L)", "Wireless Controller", "My Pro Controller", "Joy-Con (L) 2" }.Any(Nearby.Fits), "Bluetooth: only the controllers of a Switch are touched");
            Func<bool, bool, bool, int, int, Nearby.Next> next = (paired, connected, present, asked, since) => Nearby.Decide(paired, connected, present, asked, since);
            Check(next(false, false, true, 0, 3000) == Nearby.Next.Pair, "a new one in reach is linked");
            Check(next(false, false, false, -1, 3000) == Nearby.Next.Nothing && next(false, false, true, 0, 500) == Nearby.Next.Nothing, "not when it is out of reach, nor twice in a row");
            Check(next(true, true, true, 60000, 3000) == Nearby.Next.Nothing, "one that is connected is left alone");
            Check(next(true, false, true, -1, 80000) == Nearby.Next.Nothing, "one that is only turned off is never removed from Windows");
            Check(next(true, false, true, 1000, 3000) == Nearby.Next.Nothing && next(true, false, true, 3000, 3000) == Nearby.Next.Forget, "a known one has time to come back by itself. If it still asks to be paired, it meets the PC again");
        }

        // The real Bluetooth, listened to without linking or forgetting anything.
        class Listener : Nearby
        {
            public readonly List<string> Wanted = new List<string>();
            internal override void Act(Windows.Devices.Enumeration.DeviceInformation d, Next next) { lock (Wanted) Wanted.Add(next.ToString()); }
        }

        static void RealNearby()
        {
            var n = new Listener();
            Check(n.Available, "Bluetooth is on");
            n.Start();
            Check(Until(() => n.Known > 0), "Windows names the Bluetooth devices");
            n.Stop();
            Check(n.Known == 0, "stopped");
            n.Start();
            System.Threading.Thread.Sleep(34000);
            Check(n.Known > 0, "still listening after half a minute");
            n.Dispose();
            report.Add("      would have done: " + (n.Wanted.Count == 0 ? "nothing" : string.Join(", ", n.Wanted)));
        }

        static void Large(MainWindow w, FrameworkElement root, string file)
        {
            Click(Find<RadioButton>(root, "ViewMap"));
            Pump(300);
            Shoot(w, file);
            Check(w.Map.Zoom > .8, "large drawing: it fills the page, " + w.Map.Zoom.ToString("0.0"));
            Click(Find<RadioButton>(root, "ViewList"));
        }

        static void JoyCons(string folder)
        {
            NearbyLogic();
            var work = Path.Combine(folder, "app");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Motion.Force = false;
            var pads = new FakePads { Present = false, Vid = Models.Nintendo, Wireless = true };
            var outs = new List<FakeOut>();
            var hid = new FakeHidHide();
            var services = new SafeServices(work) { Pads = pads, HidHide = hid, CanHide = () => true, HasBus = () => true, FrontProcess = () => 1, ProcessName = id => "other", NewPad = kind => { var x = new FakeOut { Kind = kind }; outs.Add(x); return x; } };
            var w = OpenWindow(services);
            var root = (FrameworkElement)w.Content;
            Func<string, bool> seen = name => Find<FrameworkElement>(root, name).IsVisible;
            Func<string, string> text = name => Find<TextBlock>(root, name).Text;
            Func<string, bool> lit = name => Find<Ellipse>(root, name).Fill == Ui.Brush("Accent");
            var air = services.Air;
            Check(WaitFor(() => seen("JoinHere")) && !seen("JoinStrip"), "no controller: one button to connect Joy-Con");
            Shoot(w, Path.Combine(folder, "1-nobody.png"));

            air.On = false;
            Click(Find<Button>(root, "JoinHere"));
            Check(air.Starts == 0 && !w.Searching && WaitFor(() => seen("Toast")) && text("ToastText").Contains("Bluetooth"), "Bluetooth off: it says so and gives the way to its settings");
            air.On = true;
            Click(Find<Button>(root, "JoinHere"));
            Check(air.Starts == 1 && w.Searching && WaitFor(() => seen("JoinStrip")) && text("JoinText").StartsWith("Hold the small round button") && !Find<Button>(root, "Join").IsEnabled, "one click: it searches and says what to do");
            Shoot(w, Path.Combine(folder, "2-search.png"));
            air.Tell("Joy-Con (L)", LinkStep.Connecting);
            Check(WaitFor(() => text("JoinText").Contains("Joy-Con (L) found")), "the first one found");
            air.Tell("Joy-Con (L)", LinkStep.Linked);
            Check(WaitFor(() => text("JoinText").Contains("connected")) && !lit("JoinLeft"), "linked");
            pads.Product = Models.LeftJoyCon; pads.Present = true;
            Check(WaitFor(() => lit("JoinLeft") && !lit("JoinRight")) && w.Searching && text("JoinText").Contains("other one"), "there: its light, and the other one is waited for");
            Check(WaitFor(() => w.Map.View.Kind == PadShape.LeftJoyCon) && Find<GamepadView>(root, "PadView").Kind == PadShape.LeftJoyCon, "alone: drawn sideways");
            pads.Now = With(Btn.A, Btn.LB);
            Pump(200);
            Shoot(w, Path.Combine(folder, "3-left.png"));
            Large(w, root, Path.Combine(folder, "map-left.png"));
            air.Tell("Joy-Con (R)", LinkStep.Failed);
            Check(WaitFor(() => text("JoinText").Contains("did not answer")), "the other one does not answer: said, and the search goes on");
            pads.Product = Models.JoyCons;
            Check(WaitFor(() => !w.Searching && !seen("JoinStrip")) && air.Stops == 1 && WaitFor(() => seen("Toast")) && text("ToastText").Contains("one controller"), "both there: the search ends by itself");
            Check(WaitFor(() => w.Map.View.Kind == PadShape.JoyCons) && w.SeatCount == 1 && text("PadText").StartsWith("Joy-Con") && !seen("JoinHere") && !seen("RearBox"), "drawn as one controller: " + text("PadText"));
            pads.Now = With(Btn.Up, Btn.B, Btn.LB, Btn.LeftSL);
            Pump(200);
            Shoot(w, Path.Combine(folder, "4-both.png"));
            Large(w, root, Path.Combine(folder, "map-both.png"));
            Check(!Find<FrameworkElement>(w.MotionTab.Root, "TouchCard").IsVisible && w.Map.LabelOf("A") != null && w.Map.LabelOf("Capture") != null, "with its capture button");
            pads.Product = Models.RightJoyCon;
            Check(WaitFor(() => w.Map.View.Kind == PadShape.RightJoyCon), "the left one turned off: the right one alone");
            Pump(200);
            Shoot(w, Path.Combine(folder, "5-right.png"));
            Large(w, root, Path.Combine(folder, "map-right.png"));

            pads.Product = Models.JoyCons;
            pads.Now = With(Btn.A, Btn.Up);
            pads.Gyro = Moves(0, 0, 0, -.3, .95, 0);
            Click(Find<RadioButton>(root, "TabMotion"));
            Check(WaitFor(() => w.MotionTab.Model.IsVisible && w.MotionTab.Model.Kind == PadShape.JoyCons && w.MotionTab.Model.Lit == 2), "motion: Joy-Con in 3D");
            Pump(300);
            Shoot(w, Path.Combine(folder, "6-3d.png"));
            pads.Product = Models.LeftJoyCon;
            Check(WaitFor(() => w.MotionTab.Model.Kind == PadShape.LeftJoyCon), "motion: the left one alone in 3D");

            Click(Find<RadioButton>(root, "TabControllers"));
            Check(WaitFor(() => seen("Join") && seen("JoyConsApart")), "options: the same button, and the choice for two players");
            Shoot(w, Path.Combine(folder, "7-options.png"));
            Click(Find<CheckBox>(root, "JoyConsApart"));
            Check(w.Config.JoyConsApart, "one Joy-Con for each player: used at once and kept");
            Click(Find<Button>(root, "Join"));
            Check(w.Searching && air.Starts == 2, "searched again from the options");
            Pump(900);
            Check(w.Searching && lit("JoinLeft") && !lit("JoinRight"), "the one that was already there does not end the search");
            Click(Find<Button>(root, "JoinStop"));
            Check(!w.Searching && air.Stops == 2 && WaitFor(() => !seen("JoinStrip")), "stopped");
            WaitFor(() => text("PadText").Contains("(L)"));
            Click(Find<Button>(root, "StartButton"));
            Check(WaitFor(() => outs.Count == 1 && !w.Busy) && hid.All.Any(p => p.IsJoyCon), "started with the left one alone, hidden from games");
            Click(Find<Button>(root, "SkipReplug"));
            hid.All.Clear(); hid.Covered = false;
            pads.Product = Models.JoyCons;
            Check(WaitFor(() => { lock (hid.All) return hid.All.Any(p => p.Pid == Models.JoyCons); }) && WaitFor(() => text("ToastText").Contains("turn it off and on again once") && text("StatusTitle").StartsWith("Turn the controller off")), "the other half arrives, never seen by Windows: hidden too, and it says what to do");
            hid.Covered = true;
            pads.Product = Models.LeftJoyCon; WaitFor(() => text("PadText").Contains("(L)"));
            pads.Product = Models.JoyCons;
            Check(WaitFor(() => !text("StatusTitle").StartsWith("Turn the controller off")), "turned off and on: ready");
            Click(Find<Button>(root, "StartButton"));
            WaitFor(() => !w.Busy);
            pads.Product = Models.SwitchPro;
            WaitFor(() => text("PadText").Contains("Pro"));
            Click(Find<Button>(root, "Join"));
            Pump(900);
            Check(w.Searching, "a Pro Controller that was already there neither");
            air.Quiet = "Joy-Con (R)";
            w.HurrySearch();
            Check(WaitFor(() => !w.Searching && seen("Toast")) && text("ToastText").Contains("Joy-Con (R)"), "known by Windows and silent: it says what to do, and removes nothing by itself");
            Shoot(w, Path.Combine(folder, "8-known.png"));
            Click(Find<Button>(root, "Join"));
            w.Close();
            Check(air.Stops == air.Starts, "closed while searching: Bluetooth left alone");
        }
    }
}
