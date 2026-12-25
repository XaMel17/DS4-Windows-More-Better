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
        // The two pages of options, and the tool that goes on once its window is closed.
        static void Away(string folder)
        {
            var work = Path.Combine(folder, "app");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            var path = Path.Combine(work, "config.json");
            var first = new Config { StartOnOpen = true, HideRealController = false };
            first.Profile.Rules.Add(new Rule { Source = "PAD:B", Mode = RuleMode.Remap, Target = "X" });
            first.Profile.LeftStick.DeadZone = 9; first.Profile.LeftTrigger.Start = 9; first.Profile.Gyro.Use = GyroUse.Mouse;
            first.Save(path);
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Motion.Force = false;
            var pads = new FakePads();
            var outs = new List<FakeOut>();
            Func<SafeServices> make = () => new SafeServices(work) { Pads = pads, HidHide = new FakeHidHide(), CanHide = () => true, HasBus = () => true, FrontProcess = () => 1, ProcessName = id => "other", NewPad = kind => { var o = new FakeOut { Kind = kind }; outs.Add(o); return o; } };
            var w = OpenWindow(make());
            var root = (FrameworkElement)w.Content;
            Func<string, bool> seen = name => Find<FrameworkElement>(root, name).IsVisible;
            Check(WaitFor(() => outs.Count == 1 && w.StatusSummary.StartsWith("Active")), "playing");

            Click(Find<RadioButton>(root, "TabControllers"));
            Pump(300);
            Check(new[] { "PadRows", "KindChoice", "ModeChoice", "PaceTotal", "AlertChoice", "ShowReadings", "DriverList" }.All(seen) && !seen("AutoStart") && !seen("ThemeList"), "one page for the controllers");
            Shoot(w, Path.Combine(folder, "1-controllers.png"));
            Click(Find<RadioButton>(root, "TabApp"));
            Pump(300);
            Check(new[] { "WithWindows", "AutoStart", "StayOpen", "ToTray", "Notices", "LanguageChoice", "ThemeList", "BackUp", "CopyReport", "Version" }.All(seen) && !seen("PadRows") && !seen("PaceTotal"), "and one for the tool");
            Shoot(w, Path.Combine(folder, "2-app.png"));

            Check(!w.Config.StayOpen && Find<CheckBox>(root, "StayOpen").IsChecked == false, "closing the window closes the tool, unless asked");
            Click(Find<CheckBox>(root, "StayOpen"));
            Check(Config.Load(path).StayOpen, "asked: kept in the settings");
            var game = outs[0];
            w.Width = 1100;
            w.Close();
            Pump(100);
            Check(!w.IsVisible && !game.Disposed && w.StatusSummary.StartsWith("Active") && Math.Abs(Config.Load(path).Window[2] - 1100) < 2, "window closed: the tool goes on, and its size is kept");
            pads.Now = With(Btn.B);
            Check(WaitFor(() => game.Last.IsDown(Btn.X) && !game.Last.IsDown(Btn.B)), "rules still work");
            pads.Now = new Pad();
            w.Toast("Said while nobody was looking");
            Pump(3600);
            w.ShowAgain();
            Pump(50);
            Check(w.IsVisible && Find<FrameworkElement>(root, "Toast").IsVisible && outs.Count == 1, "opened again from its icon: same tool, and the message is still there");

            w.NewRule();
            Click(Find<RadioButton>(w.Editor.Root, "ModeMacro"));
            w.Close(); Pump(50); w.ShowAgain(); Pump(50);
            Check(w.Editor.Root.IsVisible && Find<RadioButton>(w.Editor.Root, "ModeMacro").IsChecked == true, "a rule being written is not lost");
            w.Editor.Escape(); w.Editor.Escape();

            Click(Find<Button>(root, "StartButton"));
            WaitFor(() => !w.Busy && game.Disposed);
            Click(Find<Button>(root, "StartButton"));
            w.Close();
            Check(!w.IsVisible && WaitFor(() => outs.Count == 2 && !w.Busy && w.StatusSummary.StartsWith("Active")), "closed while it starts: hidden at once, and it does start");
            w.Quit();
            Pump(100);
            bool gone = false;
            try { w.Show(); } catch (InvalidOperationException) { gone = true; }
            Check(gone && outs[1].Disposed, "Quit closes it for good");

            w = OpenWindow(make());
            Check(WaitFor(() => outs.Count == 3) && Find<CheckBox>((FrameworkElement)w.Content, "StayOpen").IsChecked == true, "the choice is still there the next time");
            w.WindowsCloses(null, null);
            w.Close();
            Pump(100);
            Check(outs[2].Disposed, "Windows shutting down: closed for good, the controller is given back");

            w = OpenWindow(make());
            root = (FrameworkElement)w.Content;
            WaitFor(() => outs.Count == 4 && !w.Busy);
            w.Width = w.MinWidth; w.Height = 700;
            var bar = Find<StackPanel>(root, "TabBar");
            var tabs = bar.Children.Cast<RadioButton>().ToList();
            foreach (var code in new[] { "en", "fr", "es", "de", "it", "pt" })
            {
                w.SetLanguage(code);
                Pump(100);
                double room = ((FrameworkElement)bar.Parent).ActualWidth, end = tabs.Last().TranslatePoint(new Point(tabs.Last().ActualWidth, 0), bar).X;
                Check(tabs.Count == 6 && tabs.Count(t => (string)t.Tag == "changed") == 3 && end <= room + .5, code + ": the six tabs fit in the smallest window, " + Math.Round(end) + " of " + Math.Round(room) + ", " + tabs[0].Margin.Right + " apart");
                var cut = "";
                foreach (var name in new[] { "TabControllers", "TabApp" })
                {
                    Click(Find<RadioButton>(root, name));
                    Pump(60);
                    cut += Cut(root);
                    Shoot(w, Path.Combine(folder, "3-" + code + "-" + name + ".png"));
                }
                Check(cut.Length == 0, code + ": no text is cut " + cut);
            }
            w.Quit();
        }
    }
}
