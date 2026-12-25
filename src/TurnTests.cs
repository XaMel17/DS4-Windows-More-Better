using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace MoreBetter
{
    static partial class Tests
    {
        // Someone who plays: turns until the mark is back, a little beside it the first time, then puts it right.
        static double TurnBy(double real, double miss, bool toTheLeft = false)
        {
            var t = new FullTurn();
            double view = 0, now = 0;
            bool pressed = false;
            for (; now < 200000 && !t.Over; now++)
            {
                double goal = t.Now == FullTurn.Step.Turn ? real * (toTheLeft ? -1 : 1) + miss : Math.Round(view / real) * real, off = goal - view;
                var p = new Pad();
                if (now < 50 || t.Now == FullTurn.Step.Replay) { }
                else if (Math.Abs(off) > 1.5) { p.RX = (short)(Math.Sign(off) * (Math.Abs(off) > 150 ? 32767 : 9000)); pressed = false; }
                else if (!pressed || now % 400 < 200) { p.Set(Btn.A, true); pressed = true; }
                t.Tick(now, p);
                view += t.X;
            }
            return t.Now == FullTurn.Step.Saved ? t.Distance : -(int)t.Now;
        }

        static void Turn(string folder)
        {
            Check(Math.Abs(TurnBy(5000, 60) - 5000) < 4 && Math.Abs(TurnBy(1234, -30) - 1234) < 4 && Math.Abs(TurnBy(21000, 200) - 21000) < 4, "found within a few pixels, even when the first turn was not quite right: " + TurnBy(5000, 60) + ", " + TurnBy(1234, -30) + ", " + TurnBy(21000, 200));
            Check(Math.Abs(TurnBy(5000, 60, true) - 5000) < 4, "to the left too");
            Check(TurnBy(60000, 0) == -(int)FullTurn.Step.Slow, "a game that turns much too slowly: said");
            var idle = new FullTurn();
            for (double t = 0; t < 181000; t += 10) idle.Tick(t, new Pad());
            Check(idle.Now == FullTurn.Step.Left, "forgotten: it ends by itself");
            var soon = new FullTurn();
            soon.Tick(0, With(Btn.A)); soon.Tick(1, With(Btn.A));
            Check(!soon.Early, "a button already held counts for nothing");
            soon.Tick(2, new Pad()); soon.Tick(3, With(Btn.A));
            Check(soon.Early && soon.Now == FullTurn.Step.Turn, "pressed too early: asks again");

            var work = Path.Combine(folder, "turn");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Directory.CreateDirectory(work);
            var path = Path.Combine(work, "config.json");
            var first = new Config { HideRealController = true };
            first.Profile.RightStick.Use = StickUse.Flick;
            first.Notices = false;
            first.Save(path);
            Motion.Force = false;
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var pads = new FakePads();
            FakeOut game = null;
            var services = new SafeServices(work) { Pads = pads, HidHide = new FakeHidHide(), CanHide = () => true, HasBus = () => true, NewPad = kind => game = new FakeOut { Kind = kind } };
            var w = OpenWindow(services);
            var root = (FrameworkElement)w.Content;
            Click(Find<RadioButton>(root, "TabSticks"));
            Pump(200);
            var card = (FrameworkElement)Find<ContentControl>(root, "RightStick").Content;
            var find = Find<Button>(card, "FindTurn");
            Check(find.IsVisible && !Find<Button>((FrameworkElement)Find<ContentControl>(root, "LeftStick").Content, "FindTurn").IsVisible, "offered for the stick that turns the view");
            Click(find);
            Check(w.Turning == null && w.ToastMessage.StartsWith("Start the tool first"), "stopped: what is missing is said");
            Shoot(w, Path.Combine(folder, "1-stick.png"));
            var ignored = w.StartAsync();
            WaitFor(() => !w.Busy && w.Host != null, 8000);
            Click(Find<Button>(root, "SkipReplug"));
            Check(WaitFor(() => w.StatusSummary.StartsWith("Active")), "started: " + w.StatusSummary);
            Click(find);
            Check(w.Turning != null && (string)find.Content == "Cancel" && WaitFor(() => w.MessageShown != null && w.MessageShown.Text.StartsWith("In your game, look at something")), "what to do is written over the game, even with the messages off");
            Directory.CreateDirectory(folder);
            ShootCard(w.MessageShown, Path.Combine(folder, "2-message.png"));
            game.Clear();
            services.Hands.Take();
            int start = services.Hands.X;
            pads.Now = Sticks(0, 0, 32767, 0);
            Check(WaitFor(() => services.Hands.X - start > 1500), "the stick turns the view");
            pads.Now = new Pad();
            Pump(100);
            int once = services.Hands.X - start;
            pads.Now = With(Btn.A);
            Check(WaitFor(() => w.MessageShown.Text.StartsWith("Look: the tool makes one")), "then the tool repeats it");
            pads.Now = new Pad();
            Check(WaitFor(() => w.Turning.Now == FullTurn.Step.Check, 4000) && Math.Abs(services.Hands.X - start - 2 * once) <= 2, "by the same distance: " + once + ", then " + (services.Hands.X - start - once));
            pads.Now = With(Btn.A);
            Check(WaitFor(() => w.Turning == null) && Math.Abs(w.Config.Profile.RightStick.FlickTurn - once) <= 1 && w.ToastMessage == "Full turn set: " + w.Config.Profile.RightStick.FlickTurn + " pixels" && (string)find.Content == "Set it in the game", "kept: " + w.ToastMessage);
            Pump(200);
            Check(game.Last.SameAs(new Pad()) && game.Presses(Btn.A) == 0, "the game got none of these buttons");
            pads.Now = new Pad(); Pump(100);
            pads.Now = With(Btn.A);
            Check(WaitFor(() => game.Presses(Btn.A) == 1), "and gets them again afterwards");
            pads.Now = new Pad();
            Pump(500);
            Check(Config.Load(path).Profile.RightStick.FlickTurn == w.Config.Profile.RightStick.FlickTurn && Find<TextBlock>(card, "FlickTurnText").Text.StartsWith(w.Config.Profile.RightStick.FlickTurn.ToString()), "saved and shown");

            int kept = w.Config.Profile.RightStick.FlickTurn;
            Click(find);
            Pump(100);
            pads.Now = With(Btn.B);
            Check(WaitFor(() => w.Turning == null) && w.ToastMessage == "The full turn stays as it was." && w.Config.Profile.RightStick.FlickTurn == kept, "B: cancelled");
            pads.Now = new Pad(); Pump(100);
            Click(find); Pump(50); Click(find);
            Check(w.Turning == null, "so does a second click");
            Click(find); Pump(100);
            pads.Present = false;
            Check(WaitFor(() => w.Turning == null), "and the controller that leaves");
            w.Close();
            Pump(200);
        }

        static void ShootCard(Window over, string file)
        {
            Pump(500);
            var root = (FrameworkElement)over.Content;
            var image = new System.Windows.Media.Imaging.RenderTargetBitmap(Math.Max(1, (int)root.ActualWidth), Math.Max(1, (int)root.ActualHeight), 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            image.Render(root);
            var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
            png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
            using (var s = File.Create(file)) png.Save(s);
        }
    }
}
