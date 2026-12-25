using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MoreBetter
{
    static partial class Tests
    {
        static string Words(MenuItem m) { return ((TextBlock)m.Header).Text; }

        static void Pick(ContextMenu menu, string text)
        {
            var item = menu.Items.Cast<MenuItem>().First(m => Words(m) == text);
            if (!item.IsEnabled) throw new InvalidOperationException("Disabled: " + text);
            menu.IsOpen = false;
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Pump(120);
        }

        // A rule of one profile, copied to the others.
        static void Copies(string folder)
        {
            var work = Path.Combine(folder, "app");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            var path = Path.Combine(work, "config.json");
            var first = new Config { HideRealController = true };
            Func<string, string, Rule> to = (source, target) => new Rule { Source = source, Mode = RuleMode.Remap, Target = target };
            var main = first.Profile;
            main.Name = "One";
            main.Rules.Add(new Rule { Source = "PAD:A", Mode = RuleMode.Macro, Trigger = TriggerMode.Once, Macro = "LB:60, -:40, RB+RS 0/-60:700" });
            main.Rules.Add(to("KEY:97", "Y"));
            main.Rules.Add(new Rule { Source = "PAD:RT", Mode = RuleMode.Turbo, Target = "RT", RateHz = 14 });
            main.Rules.Add(new Rule { Source = "PAD:RT", Mode = RuleMode.Remap, Target = "RB" });
            main.Rules.Add(new Rule { Source = "PAD:Guide", Mode = RuleMode.Action, Action = Act.Profile, Argument = "Two" });
            main.Rules.Add(new Rule { Source = "PAD:X", Mode = RuleMode.Remap, Target = "B", Enabled = false });
            main.Names["KEY:97"] = "Loot";
            first.Profiles.Add(new Profile { Name = "Two", Rules = { to("PAD:B", "LB"), to("PAD:A", "Y"), to("KEY:105", "X"), to("PAD:Guide", "B") } });
            first.Profiles.Add(new Profile { Name = "Three" });
            first.Pads.Add(new PadSetup { Id = "3537:1050", Profile = "Two", Rear = { { "L4", "KEY:105" } } });
            first.Save(path);

            Motion.Force = false;
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var pads = new FakePads();
            Plug(pads, Other(1, 0x3537, 0x1050));
            var outs = new List<FakeOut>();
            var w = OpenWindow(new SafeServices(work) { Pads = pads, HidHide = new FakeHidHide(), CanHide = () => true, HasBus = () => true, FrontProcess = () => 1, ProcessName = id => "other", NewPad = kind => { var o = new FakeOut { Kind = kind }; lock (outs) outs.Add(o); return o; } });
            var root = (FrameworkElement)w.Content;
            var list = Find<StackPanel>(root, "RuleList");
            Check(WaitFor(() => w.SeatCount == 2) && w.Config.Profile.Name == "One", "two controllers, each with its profile");
            var ignored = w.StartAsync();
            WaitFor(() => !w.Busy && outs.Count == 2, 8000);
            Click(Find<Button>(root, "SkipReplug"));
            Pump(50);
            Check(w.StatusSummary.StartsWith("Active"), "both play: " + w.StatusSummary);
            FakeOut one = outs[0], two = outs[1];

            Func<int, ContextMenu> open = i => { Click(All<Button>(list.Children[i]).ElementAt(1)); Pump(250); return Shown(); };
            Func<ContextMenu, string> items = m => string.Join("|", m.Items.Cast<MenuItem>().Select(x => Words(x) + (x.IsEnabled ? "" : " (off)")));
            Func<int, Profile> profile = i => w.Config.Profiles[i];
            Func<int, string> rules = i => string.Join(" ", profile(i).Rules.Select(r => r.Source + ">" + (r.Mode == RuleMode.Macro ? "macro" : r.Mode == RuleMode.Action ? r.Argument : r.Target) + (r.Enabled ? "" : "-")));
            Action undo = () => { Click(Find<Button>(root, "ToastAction")); Pump(80); };
            string before = rules(1);

            var menu = open(0);
            Check(items(menu) == "For another button|To “Two”|To “Three”|To all the other profiles|To a new profile", "the copy button of a rule: " + items(menu));
            Shoot(w, Path.Combine(folder, "1-list.png"));
            Picture(menu, Path.Combine(folder, "2-menu.png"));
            Pick(menu, "To “Three”");
            var there = profile(2).Rules.Single();
            Check(there.Macro == w.Rules[0].Macro && there.Trigger == TriggerMode.Once && !ReferenceEquals(there, w.Rules[0]) && w.Rules.Count == 6 && w.Config.Profile.Name == "One", "macro copied whole, sticks included, and this profile stays open");
            Check(w.ToastMessage == "Copied to “Three”" && Config.Load(path).Profiles[2].Rules.Count == 1, "said, and kept in the settings: " + w.ToastMessage);
            Check(All<TextBlock>(Find<StackPanel>(root, "ProfileList").Children[2]).Any(t => t.Text == "1 rule"), "the list of profiles counts it");
            Shoot(w, Path.Combine(folder, "3-copied.png"));
            Pick(open(0), "To “Three”");
            Check(profile(2).Rules.Count == 1 && w.ToastMessage == "“Three” already has this rule", "copied again: nothing twice");
            w.Rules[0].Macro = "LB:200";
            Pick(open(0), "To “Three”");
            Check(profile(2).Rules.Single().Macro == "LB:200" && w.ToastMessage == "Copied to “Three”, instead of its rule for this button", "changed then copied again: the copy follows");
            undo();
            Check(profile(2).Rules.Single().Macro.StartsWith("LB:60"), "undone: the one of before is back");

            Press(pads, 1, Btn.A);
            Check(WaitFor(() => two.Last.SameAs(With(Btn.Y))), "the second controller plays with the other profile");
            Press(pads, 1);
            WaitFor(() => two.Last.SameAs(new Pad()));
            Pick(open(0), "To “Two”");
            Check(rules(1) == "PAD:B>LB PAD:A>macro KEY:105>X PAD:Guide>B", "takes the place of the rule for the same button: " + rules(1));
            two.Clear();
            Press(pads, 1, Btn.A);
            Check(WaitFor(() => two.Presses(Btn.LB) == 1 && two.Last.SameAs(new Pad())) && two.Presses(Btn.Y) == 0 && one.Last.SameAs(new Pad()), "and the second controller has it at once, without a restart: " + two.Presses(Btn.LB) + " " + two.Presses(Btn.Y));
            Press(pads, 1);
            undo();
            Check(rules(1) == before, "undone: back where it was " + rules(1));
            Press(pads, 1, Btn.A);
            Check(WaitFor(() => two.Last.SameAs(With(Btn.Y))), "for the second controller too");
            Press(pads, 1);

            Pick(open(1), "To “Two”");
            Check(rules(1) == "PAD:B>LB PAD:A>Y KEY:105>Y PAD:Guide>B" && profile(1).Names.Count == 0, "L4 is written as this profile writes it: " + rules(1));
            undo();
            Pick(open(1), "To “Three”");
            Check(rules(2) == "PAD:A>macro KEY:97>Y" && profile(2).Names["KEY:97"] == "Loot", "a rear button brings its name where it is not used yet: " + rules(2));
            undo();
            Check(rules(2) == "PAD:A>macro" && profile(2).Names.Count == 0, "undone, the name too");

            Pick(open(2), "To “Three”");
            Pick(open(3), "To “Three”");
            Check(rules(2) == "PAD:A>macro PAD:RT>RT PAD:RT>RB", "two rules of the same button stay together: " + rules(2));
            Check(w.ToastMessage == "Copied to “Three”", "and nothing is said to be replaced: " + w.ToastMessage);

            menu = open(4);
            Check(items(menu).Contains("To “Two” (off)"), "a rule that brings a profile is not copied into it: " + items(menu));
            Pick(menu, "To all the other profiles");
            Check(rules(1) == before && rules(2).EndsWith("PAD:Guide>Two"), "nor with all of them: " + rules(1) + " / " + rules(2));
            undo();
            Pick(open(5), "To all the other profiles");
            Check(rules(1) == before + " PAD:X>B" && rules(2).EndsWith("PAD:X>B") && w.ToastMessage == "Copied to 2 profiles" && !w.Rules[5].Enabled, "to all at once, and turned on there: " + rules(2));
            Pick(open(5), "To all the other profiles");
            Check(w.ToastMessage == "The other profiles already have this rule", "again: " + w.ToastMessage);

            Pick(open(1), "To a new profile");
            Check(w.Config.Profiles.Count == 4 && w.Config.Profile == profile(3) && rules(3) == "KEY:97>Y" && All<TextBox>(Find<StackPanel>(root, "ProfileList")).Any(), "to a new profile: open, ready for a name");
            Shoot(w, Path.Combine(folder, "4-new.png"));
            w.SwitchProfile(profile(0), null);
            Pump(50);
            Pick(open(0), "For another button");
            Check(w.Editor.Root.IsVisible && Find<RadioButton>(w.Editor.Root, "ModeMacro").IsChecked == true, "for another button: as before");
            w.Editor.Escape(); w.Editor.Escape();
            Pump(50);
            Check(!w.EditorOpen, "left without saving");

            Check(profile(0).Rules.Select(r => r.Start).Count() == 6, "the rules copied never leave their profile");
            foreach (var code in new[] { "fr", "es", "de", "it", "pt" })
            {
                w.SetLanguage(code);
                Pump(80);
                menu = open(0);
                Picture(menu, Path.Combine(folder, "5-" + code + ".png"));
                menu.IsOpen = false;
                Pump(60);
            }
            w.SetLanguage("fr");
            w.Width = w.MinWidth;
            Pump(80);
            menu = open(0);
            menu.IsOpen = false;
            ((MenuItem)menu.Items[4]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Pump(400);
            Shoot(w, Path.Combine(folder, "6-fr.png"));
            Check(L.Missing.Count == 0, "no missing translation " + string.Join(" / ", L.Missing));

            while (w.Config.Profiles.Count > 1) w.Config.Profiles.RemoveAt(w.Config.Profiles.Count - 1);
            w.SetLanguage("en");
            w.SwitchProfile(profile(0), null);
            Pump(50);
            menu = open(0);
            Check(items(menu) == "For another button|To a new profile", "a single profile: " + items(menu));
            menu.IsOpen = false;
            w.Quit();
        }

        static void Picture(FrameworkElement what, string file)
        {
            var image = new RenderTargetBitmap((int)what.ActualWidth + 1, (int)what.ActualHeight + 1, 96, 96, PixelFormats.Pbgra32);
            image.Render(what);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(image));
            using (var s = File.Create(file)) png.Save(s);
        }
    }
}
