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
        // The settings of version 6, used from their pages.
        static void NewPages(string folder)
        {
            var work = Path.Combine(folder, "app");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            var path = Path.Combine(work, "config.json");
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Motion.Force = false;
            var pads = new FakePads { Vid = Models.Sony, Product = 0x0CE6, Gyro = Moves(0, 0, 0, 0, 1, 0) };
            var outs = new List<FakeOut>();
            var services = new SafeServices(work) { Pads = pads, HidHide = new FakeHidHide(), CanHide = () => true, HasBus = () => true, FrontProcess = () => 1, ProcessName = id => "other", NewPad = kind => { var x = new FakeOut { Kind = kind }; outs.Add(x); return x; } };
            var w = OpenWindow(services);
            var root = (FrameworkElement)w.Content;
            WaitFor(() => Labels.HeldPlayStation);
            Func<Profile> kept = () => w.Config.Profile;
            Click(Find<Button>(root, "StartButton"));
            Check(WaitFor(() => outs.Count == 1 && !w.Busy), "started");
            var game = outs[0];

            // Triggers: a second action at the end of the travel.
            Click(Find<RadioButton>(root, "TabTriggers"));
            var trigger = (FrameworkElement)Find<ContentControl>(root, "LeftTrigger").Content;
            Check(!Find<FrameworkElement>(trigger, "StageRow").IsVisible, "trigger: nothing more to choose without a second action");
            Click(Find<Button>(trigger, "FullAction"));
            Check(w.EditorOpen && Find<TextBlock>(w.Editor.Root, "SourceName").Text.Length > 0, "its button opens a rule for the end of the travel: " + Find<TextBlock>(w.Editor.Root, "SourceName").Text);
            Click(Find<RadioButton>(w.Editor.Root, "ModeRemap"));
            w.Editor.Pick(Btn.Y);
            w.Editor.Save();
            Check(WaitFor(() => !w.EditorOpen) && w.Rules.Count == 1 && w.Rules[0].Source == "PAD:LTFull", "kept: " + string.Join(",", w.Rules.Select(r => r.Source)));
            Click(Find<RadioButton>(root, "TabTriggers"));
            Check(WaitFor(() => Find<FrameworkElement>(trigger, "StageRow").IsVisible) && Find<Button>(trigger, "FullAction").Content is string && (string)Find<Button>(trigger, "FullAction").Content != "Add", "shown on the trigger page");
            w.LeftTriggerCard.ChooseStage(TriggerStage.Choose);
            Check(Find<FrameworkElement>(trigger, "StageMsRow").IsVisible && kept().LeftTrigger.Stage == TriggerStage.Choose, "how the two actions share the trigger is kept");
            Shoot(w, Path.Combine(folder, "1-trigger.png"));
            w.LeftTriggerCard.ChooseStage(TriggerStage.Replace);
            game.Clear();
            pads.Now = new Pad { LT = 128 };
            Check(WaitFor(() => game.Last.LT > 100 && !game.Last.IsDown(Btn.Y)), "half way: the normal press");
            pads.Now = new Pad { LT = 255 };
            Check(WaitFor(() => game.Last.IsDown(Btn.Y) && game.Last.LT == 0), "all the way: the second action instead");
            pads.Now = new Pad();
            Check(WaitFor(() => !game.Last.IsDown(Btn.Y)), "let go");
            Find<Slider>(root, "Debounce").Value = 30; Find<Slider>(root, "MouseSpeed").Value = 150;
            Click(Find<CheckBox>(root, "MouseRush"));
            Check(kept().Debounce == 30 && kept().MouseSpeed == 150 && kept().MouseRush, "worn buttons and speed of the mouse kept");
            Click(Find<CheckBox>(root, "KeysOnly"));
            pads.Now = With(Btn.B);
            Pump(200);
            Check(kept().NoPad && !game.Last.IsDown(Btn.B), "keyboard and mouse only: the virtual controller stays still");
            Click(Find<CheckBox>(root, "KeysOnly"));
            Check(WaitFor(() => game.Last.IsDown(Btn.B)), "and works again");
            pads.Now = new Pad();
            Find<Slider>(root, "Debounce").Value = 0;
            Bottom(w, "TriggersPage");
            Shoot(w, Path.Combine(folder, "2-buttons.png"));

            // Sticks: a curve drawn by hand, and what is under "more".
            Click(Find<RadioButton>(root, "TabSticks"));
            var stick = (FrameworkElement)Find<ContentControl>(root, "LeftStick").Content;
            Click(Find<RadioButton>(stick, "CurveOwn"));
            var curve = Find<CurveView>(stick, "Curve");
            curve.Drag(1, .3, .1);
            Check(kept().LeftStick.Bent && kept().LeftStick.BendX1 == 30 && kept().LeftStick.BendY1 == 10, "curve drawn by hand: " + kept().LeftStick.BendX1 + "," + kept().LeftStick.BendY1);
            pads.Now = new Pad { LX = (short)(32767 * .3) };
            Check(WaitFor(() => game.Last.LX > 1000 && game.Last.LX < 9000), "followed: 30% becomes " + Math.Round(game.Last.LX / 327.67) + "%");
            pads.Now = new Pad();
            Click(Find<Button>(stick, "More"));
            Find<Slider>(stick, "Vertical").Value = 50; Find<Slider>(stick, "Edge").Value = 90; Find<Slider>(stick, "Kick").Value = 40;
            Click(Find<CheckBox>(stick, "Inside"));
            var s = kept().LeftStick;
            Check(s.Vertical == 50 && s.Edge == 90 && s.Kick == 40 && s.Inside, "the rest of the stick kept");
            Pump(200);
            Bottom(w, "SticksPage");
            Shoot(w, Path.Combine(folder, "3-stick.png"));

            // Motion: steering wheel over several turns, button held.
            Click(Find<RadioButton>(root, "TabMotion"));
            var page = w.MotionTab.Root;
            Click(Find<RadioButton>(page, "GyroWheel"));
            Find<Slider>(page, "Angle").Value = 270;
            Check(kept().Gyro.Use == GyroUse.Wheel && kept().Gyro.Angle == 270 && WaitFor(() => Find<TextBlock>(page, "AngleHelp").Text.Contains("540")), "steering wheel of 270 degrees");
            Click(Find<RadioButton>(page, "WheelTriggers"));
            Check(kept().Gyro.Wheel == WheelOn.Triggers, "sent on the triggers");
            pads.Gyro = Moves(0, 0, 0, .2, .98, 0);
            Click(Find<Button>(page, "Straight"));
            Check(WaitFor(() => !w.Busy), "straight ahead set");
            Shoot(w, Path.Combine(folder, "4-wheel.png"));
            Click(Find<RadioButton>(page, "GyroMouse"));
            Click(Find<RadioButton>(page, "WhenHeld"));
            w.MotionTab.ChooseButton(Btn.LB);
            Check(kept().Gyro.When == GyroWhen.Held && kept().Gyro.Held().Contains(Btn.LB), "only while a button is held: " + string.Join("+", kept().Gyro.Held()));
            Click(Find<RadioButton>(page, "TouchPoint"));
            Check(kept().Touch.Use == TouchUse.Point, "touchpad as the screen");
            Click(Find<RadioButton>(page, "TouchMouse"));
            Click(Find<CheckBox>(page, "Drag"));
            Find<Slider>(page, "Glide").Value = 60;
            Check(kept().Touch.Drag && kept().Touch.Glide == 60, "tap twice to drag, and the pointer that rolls");
            Bottom(w, "MotionBox");
            Shoot(w, Path.Combine(folder, "5-touchpad.png"));

            // A rule only while another button is held.
            Click(Find<RadioButton>(root, "TabRules"));
            Click(Find<Button>(root, "AddButton"));
            w.Editor.Pick(Btn.A);
            Click(Find<RadioButton>(w.Editor.Root, "ModeRemap"));
            w.Editor.Pick(Btn.X);
            w.Editor.ChooseHold("PAD:LB");
            Shoot(w, Path.Combine(folder, "6-hold.png"));
            w.Editor.Save();
            Check(WaitFor(() => !w.EditorOpen) && kept().Rules.Any(r => r.Source == "PAD:A" && r.While == "PAD:LB"), "rule with a button to hold kept");
            Pump(600);
            pads.Now = With(Btn.A);
            Check(WaitFor(() => game.Last.IsDown(Btn.A)) && !game.Last.IsDown(Btn.X), "A alone: as usual");
            pads.Now = new Pad(); WaitFor(() => !game.Last.IsDown(Btn.A));
            pads.Now = With(Btn.LB); WaitFor(() => game.Last.IsDown(Btn.LB));
            pads.Now = With(Btn.LB, Btn.A);
            Check(WaitFor(() => game.Last.IsDown(Btn.X)) && !game.Last.IsDown(Btn.A), "with L1 held: its second action");
            pads.Now = new Pad();
            Shoot(w, Path.Combine(folder, "7-rules.png"));

            // Options: readings, update, languages.
            Click(Find<RadioButton>(root, "TabControllers"));
            Check(services.Page.Asked == 1 && !Find<FrameworkElement>(root, "Offer").IsVisible && !Find<Button>(root, "CheckUpdate").IsVisible, "GitHub asked once, by itself: nothing newer, nothing shown");
            Click(Find<Button>(root, "ShowReadings"));
            pads.Now = new Pad { LX = 16384, RT = 77 };
            Check(WaitFor(() => Find<TextBlock>(root, "Readings").Text.Contains("50") && Find<TextBlock>(root, "Readings").Text.Contains("77")), "exact values of the controller");
            Click(Find<RadioButton>(root, "TabApp"));
            services.Page.Answer = new Release { Version = new Version(99, 1), Page = "https://github.com/", Address = "https://github.com/x.exe", Bytes = 10 };
            Func<bool> offered = () => Find<FrameworkElement>(root, "Offer").IsVisible;
            var ignored = w.AskForUpdate();
            Check(WaitFor(offered) && Find<TextBlock>(root, "OfferText").Text.Contains("99.1") && (string)Find<Button>(root, "OfferInstall").Content == "Install", "a newer version: the popup offers it (" + Find<TextBlock>(root, "OfferText").Text + ")");
            Pump(350);
            Shoot(w, Path.Combine(folder, "8-offer.png"));
            w.Toast("Something to say meanwhile, long enough to be as wide as a message of the tool can be, over two lines.");
            Pump(300);
            var offer = Find<FrameworkElement>(root, "Offer"); var said = Find<FrameworkElement>(root, "Toast");
            Check(said.TranslatePoint(new Point(0, said.ActualHeight), root).Y <= offer.TranslatePoint(new Point(), root).Y, "messages stay above it");
            Click(Find<Button>(root, "OfferLater"));
            Check(!offered() && Config.Load(path).LaterOn.Length > 0 && services.Page.Installed == 0, "later: closed, nothing installed");
            ignored = w.AskForUpdate();
            Pump(300);
            Check(!offered(), "not offered again the same day");
            Check(Find<TextBlock>(root, "UpdateText").Text.Contains("99.1") && (string)Find<Button>(root, "CheckUpdate").Content == "Install" && Find<Button>(root, "CheckUpdate").IsVisible, "but still there in the options");
            w.Config.LaterOn = "2026-01-01";
            ignored = w.AskForUpdate();
            Check(WaitFor(offered), "offered again another day");
            Click(Find<CheckBox>(root, "Updates"));
            int before = services.Page.Asked;
            Check(!offered() && !w.Config.Updates, "turned off in the options: closed");
            ignored = w.AskForUpdate();
            Pump(300);
            Check(!offered(), "and it stays closed");
            Click(Find<CheckBox>(root, "Updates"));
            Check(WaitFor(offered) && services.Page.Asked > before + 1, "turned on: asked at once");
            Bottom(w, "AppPage");
            Shoot(w, Path.Combine(folder, "8-options.png"));
            Check(w.Config.AskedOn.Length > 0, "asked for the day, GitHub having answered");
            services.Page.Fails = true;
            Click(Find<Button>(root, "OfferInstall"));
            Check(WaitFor(() => Find<FrameworkElement>(root, "Toast").IsVisible && Find<TextBlock>(root, "ToastText").Text.Contains("disk")) && w.IsVisible && Find<Button>(root, "OfferInstall").IsEnabled, "it can't be installed: said, and the tool goes on");
            services.Page.Fails = false;
            pads.Now = new Pad();

            foreach (var code in new[] { "fr", "es", "de", "it", "pt" })
            {
                w.SetLanguage(code);
                Pump(100);
                var cut = new List<string>();
                foreach (var tab in new[] { "TabRules", "TabSticks", "TabTriggers", "TabMotion", "TabControllers", "TabApp" })
                {
                    Click(Find<RadioButton>(root, tab));
                    Pump(60);
                    cut.AddRange(Cut(root).Split(new[] { ", " }, StringSplitOptions.RemoveEmptyEntries));
                    Shoot(w, Path.Combine(folder, code + "-" + tab + ".png"));
                }
                Check(cut.Count == 0, code + ": no text is cut " + string.Join(", ", cut.Distinct()));
            }
            Check(WaitFor(() => File.Exists(path) && File.ReadAllText(path).Contains("\"pt\"")), "language kept");
            w.SetLanguage("en");

            services.Page.Installed = 0;
            Click(Find<RadioButton>(root, "TabApp"));
            services.Page.Blocked = true;
            Click(Find<Button>(root, "OfferInstall"));
            Check(WaitFor(() => services.Page.Undone == 1 && outs.Count == 2 && !w.Busy, 5000) && w.IsVisible && Find<TextBlock>(root, "ToastText").Text.Contains("could not be installed"), "the new version can't be opened: the old one is put back and goes on");
            services.Page.Blocked = false;
            services.Page.Installed = 0;
            game = outs[1];
            w.Config.StayOpen = true;
            Click(Find<Button>(root, "OfferInstall"));
            Check(WaitFor(() => services.Page.Installed == 1 && services.Page.Restarted == 1 && !w.IsVisible, 5000) && game.Disposed && services.Page.Resumed, "update installed: the tool stops, closes, and the new one goes on");
        }

        static void Bottom(MainWindow w, string page)
        {
            var p = Find<FrameworkElement>((FrameworkElement)w.Content, page);
            while (p != null && !(p is ScrollViewer)) p = p.Parent as FrameworkElement;
            if (p == null) return;
            ((ScrollViewer)p).ScrollToEnd();
            Pump(80);
        }
    }
}
