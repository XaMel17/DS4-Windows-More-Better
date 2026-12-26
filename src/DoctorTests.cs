using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Keys = System.Windows.Input.Key;

namespace MoreBetter
{
    // "Why isn't it working?", the ticket, and the search.
    static partial class Tests
    {
        static Facts AllGood() { return new Facts { Bus = true, HidHide = true, Found = true, Name = "Pad", Running = true, Made = true, Asked = true, Covered = true, Replugged = true, Profile = "Mine", Rules = 2, On = 2 }; }

        static void Diagnosis(string folder)
        {
            Func<Action<Facts>, string> look = change =>
            {
                var f = AllGood();
                change(f);
                return string.Join(" ", Doctor.Look(f).Select((x, i) => new { x, i }).Where(v => v.x.Sign != Sign.Good).Select(v => v.i + ":" + v.x.Sign + (v.x.Repair != Repair.None ? "/" + v.x.Repair : "")));
            };
            Action<string, string, Action<Facts>> same = (what, wanted, change) => { var got = look(change); Check(got == wanted, what + ": " + (got.Length > 0 ? got : "all good")); };
            same("everything in place", "", f => { });
            same("no ViGEmBus", "0:Bad/Install 2:Bad 3:Idle 4:Idle", f => { f.Bus = f.Running = f.Made = false; });
            same("no HidHide", "0:Bad/Install 4:Look", f => f.HidHide = false);
            same("Windows to restart", "0:Bad", f => f.BusWaits = true);
            same("simple mode without HidHide", "4:Look", f => { f.HidHide = false; f.WantsSimple = true; });
            same("no controller", "1:Bad 2:Bad 3:Idle 4:Idle", f => { f.Found = f.Running = f.Made = false; });
            same("left alone", "1:Bad/Use 2:Bad 3:Idle 4:Idle", f => { f.Off = true; f.Running = f.Made = false; });
            same("rear buttons unseen over Bluetooth", "1:Look", f => f.Special = "why");
            same("stopped", "2:Bad/Start 3:Idle 4:Idle", f => { f.Running = f.Made = false; });
            same("virtual controller lost", "3:Bad/Again", f => f.Made = false);
            same("keyboard and mouse only", "3:Look", f => f.NoPad = true);
            same("simple mode", "4:Look/Hide", f => f.WantsSimple = true);
            same("a phone has nothing to hide", "", f => { f.Phone = f.Unseen = true; f.Covered = null; });
            same("not seen by HidHide", "4:Bad", f => f.Covered = null);
            same("not hidden", "4:Bad/Again", f => f.Covered = false);
            same("not asked yet", "4:Idle", f => f.Asked = false);
            same("a game still has it, cable", "4:Bad/Replug", f => { f.Replugged = false; f.CanCycle = true; });
            same("a game still has it, Bluetooth", "4:Bad", f => { f.Replugged = false; f.Wireless = true; });
            same("another program", "5:Look", f => f.Rivals.Add("DS4Windows"));
            same("no rule", "6:Look/NewRule", f => f.Rules = f.On = 0);
            same("rules all off", "6:Bad/RuleOn", f => f.On = 0);
            Check(string.Join(",", Doctor.Rivals(new[] { "explorer", "ds4windows", "reWASDUI", "reWASDEngine", "chrome" })) == "DS4Windows,reWASD", "programs known by their name");

            var turbo = new Rule { Source = "PAD:A", Target = "A", Mode = RuleMode.Turbo };
            Func<PressFacts, string> press = p => { var f = Doctor.Press(p); return f.Sign + "/" + f.Repair; };
            Check(press(new PressFacts()) == "Idle/Detect" && press(new PressFacts { Special = "why" }) == "Idle/None", "nothing pressed yet");
            Check(press(new PressFacts { Signal = "PAD:A", Running = true }) == "Look/GiveRule", "a button without a rule");
            Check(press(new PressFacts { Signal = "PAD:A", Rule = turbo, Running = true, Fired = true }) == "Good/None", "its rule plays");
            Check(press(new PressFacts { Signal = "PAD:A", Rule = turbo, Running = true }) == "Idle/None" && press(new PressFacts { Signal = "PAD:A", Rule = turbo, Running = true, Late = true }) == "Bad/Again", "its rule doesn't play: said after a moment");
            Check(press(new PressFacts { Signal = "PAD:A", Rule = turbo }) == "Bad/Start", "the tool is stopped");
            turbo.Gesture = Gesture.Long;
            Check(press(new PressFacts { Signal = "PAD:A", Rule = turbo, Running = true, Late = true }) == "Look/None", "a long press");
            turbo.Gesture = Gesture.Press; turbo.Source = "PAD:LB+PAD:A";
            Check(press(new PressFacts { Signal = "PAD:A", Rule = turbo, Running = true, Late = true }) == "Look/None" && Doctor.Press(new PressFacts { Signal = "PAD:A", Rule = turbo, Running = true, Late = true }).Text.Contains("LB"), "a combination: it says which");
            turbo.Enabled = false;
            Check(press(new PressFacts { Signal = "PAD:A", Rule = turbo, Running = true }) == "Bad/RuleOn", "a rule turned off");

            Tickets();
            DoctorWindow(folder);
        }

        static void Hit(Window w, Keys key)
        {
            w.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(w), 0, key) { RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent });
            Pump(60);
        }

        static string Part(string address, string name)
        {
            var all = address.Substring(address.IndexOf('?') + 1).Split('&').Select(p => p.Split(new[] { '=' }, 2)).ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1].Replace("+", " ")));
            return all[name];
        }

        static void Tickets()
        {
            var all = Doctor.Look(AllGood());
            Check(Ticket.Title("", all, "Pad") == "It doesn't work with Pad" && Ticket.Title("", Doctor.Look(new Facts()), "") .StartsWith("Drivers: ViGEmBus is missing"), "a title by itself");
            Check(Ticket.Title("The turbo stops\nafter a minute", all, "Pad") == "The turbo stops" && Ticket.Title(new string('a', 300), all, "").Length == 90, "or from what was typed");
            var body = Ticket.Body("It's 100% dead & gone + more #1 é 日本 \U0001F3AE", all, "line 1\r\nline 2 ```");
            var address = Ticket.Address("a & b", body);
            Check(address.StartsWith("https://github.com/XaMel17/DS4-Windows-More-Better/issues/new?title=a+%26+b&body=") && Part(address, "body") == body && Part(address, "title") == "a & b" && !address.Contains(" "), "arrives as it was written, " + address.Length + " characters");
            Check(body.Contains("- OK: Drivers.") && body.Contains("line 1\nline 2 '''\n```"), "what was checked, then the report");
            var many = Ticket.Address("t", Ticket.Body(string.Concat(Enumerable.Repeat("日\U0001F3AE", 200)), all, new string('x', 9000)));
            Check(many.Length <= 4500 && many.Length > 4400 && Part(many, "body").EndsWith("\n(cut)\n```\n"), "too long: cut, " + many.Length + " characters");
            Check(Ticket.Address("t", string.Concat(Enumerable.Repeat("\U0001F3AE", 3000))).Length <= 4500, "never in the middle of a character");
            string program, rest;
            Check(Ticket.Split("\"C:\\a b\\brave.exe\" --single-argument %1", "https://x", out program, out rest) && program == "C:\\a b\\brave.exe" && rest == "--single-argument https://x", "given to the browser itself");
            Check(Ticket.Split("\"C:\\f\\firefox.exe\" -osint -url \"%1\"", "https://x", out program, out rest) && rest == "-osint -url \"https://x\"" && Ticket.Split("C:\\f\\old.exe %1", "https://x", out program, out rest) && program == "C:\\f\\old.exe", "other browsers");
            Check(!Ticket.Split("\"C:\\a\\x.exe\"", "https://x", out program, out rest) && !Ticket.Split("", "https://x", out program, out rest), "a command that takes no address is left alone");
        }

        static void DoctorWindow(string folder)
        {
            var work = Path.Combine(folder, "doctor");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Directory.CreateDirectory(work);
            var first = new Config { HideRealController = true };
            first.Profile.Name = "Private name";
            first.Profile.Rules.Add(new Rule { Source = "PAD:A", Target = "B", Mode = RuleMode.Remap });
            first.Profile.Rules.Add(new Rule { Source = "PAD:X", Target = "Y", Mode = RuleMode.Turbo, Enabled = false });
            first.Save(Path.Combine(work, "config.json"));
            Motion.Force = false;
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var pads = new FakePads();
            var hide = new FakeHidHide();
            bool bus = true;
            var rivals = new List<string>();
            var services = new SafeServices(work) { Pads = pads, HidHide = hide, CanHide = () => true, HasBus = () => bus, NewPad = kind => new FakeOut { Kind = kind }, Rivals = () => rivals.ToList() };
            var w = OpenWindow(services);
            var root = (FrameworkElement)w.Content;
            var page = w.DoctorPage;
            Func<string> shown = () => string.Join(" ", page.Shown.Select((x, i) => new { x, i }).Where(v => v.x.Sign != Sign.Good).Select(v => v.i + ":" + v.x.Sign));
            Func<string, TextBlock> text = name => (TextBlock)page.Root.FindName(name);
            Action<Btn> tap = b => { pads.Now = With(b); Pump(120); pads.Now = new Pad(); Pump(60); };

            Click(Find<Button>(root, "DoctorHere"));
            Pump(200);
            Check(w.DoctorOpen && shown() == "2:Bad 3:Idle 4:Idle" && text("Verdict").Text == "One thing to repair", "stopped: " + text("Verdict").Text + " " + shown());
            tap(Btn.A);
            Check(page.PressShown.Sign == Sign.Bad && page.PressShown.Repair == Repair.Start, "the button has a rule, the tool is stopped");
            Shoot(w, Path.Combine(folder, "1-stopped.png"));
            Click(page.ButtonOf(2));
            Check(WaitFor(() => w.Host != null && !w.Busy && page.Shown.ElementAt(4).Sign != Sign.Idle, 8000), "started from the page: " + shown());
            Check(shown() == "4:Bad" && page.Shown.ElementAt(4).Text.Contains("twice"), "the game opened before still has the real one: " + page.Shown.ElementAt(4).Text);
            pads.Present = false;
            WaitFor(() => page.Shown.ElementAt(1).Sign == Sign.Bad);
            Check(shown().StartsWith("1:Bad"), "unplugged: " + shown());
            pads.Present = true;
            Check(WaitFor(() => shown() == "", 9000) && text("Verdict").Text == "Everything is in place", "plugged back in: " + text("Verdict").Text + " " + shown());
            tap(Btn.A);
            Check(page.PressShown.Sign == Sign.Good && page.PressShown.Title.StartsWith("A ") && page.PressShown.Text.Contains("B"), page.PressShown.Title + " " + page.PressShown.Text);
            Shoot(w, Path.Combine(folder, "2-good.png"));
            tap(Btn.X);
            Check(page.PressShown.Repair == Repair.RuleOn, "a rule turned off: " + page.PressShown.Text);
            Click(page.PressButton);
            Pump(100);
            tap(Btn.X);
            Check(page.PressShown.Sign == Sign.Good, "turned on from there: " + page.PressShown.Text);
            tap(Btn.Y);
            Check(page.PressShown.Repair == Repair.GiveRule, "a button without a rule");
            rivals.Add("DS4Windows");
            hide.Covered = false;
            Check(WaitFor(() => shown().Contains("5:Look") && shown().Contains("4:Bad"), 9000), "another program, and no longer hidden: " + shown());
            Shoot(w, Path.Combine(folder, "3-bad.png"));

            page.Words = "The menu doesn't open";
            w.SetLanguage("fr");
            Click(page.Get<Button>("WriteTicket"));
            var body = Part(services.Shown, "body");
            Check(Part(services.Shown, "title") == "The menu doesn't open" && body.Contains("- **WRONG**: Real controller hidden. Games still see it") && body.Contains("NOTE: Other programs. DS4Windows also") && body.Contains(w.Report().Split('\n')[0].Trim()), "the ticket is in English");
            Check(!body.Contains("Private name") && !body.Contains(Environment.UserName) && !body.Contains(folder), "nothing personal in it");
            Check(services.Shown.Length <= 4500, services.Shown.Length + " characters");
            Check(L.T("Start") != "Start", "the window stays in its language");
            File.WriteAllText(Path.Combine(folder, "ticket.txt"), body);
            w.SetLanguage("en");
            services.Browse = a => { throw new System.ComponentModel.Win32Exception(2); };
            Click(page.Get<Button>("WriteTicket"));
            Check(w.ToastMessage.Contains("github.com/XaMel17"), "no browser: " + w.ToastMessage);
            Click(page.Get<Button>("CopyAll"));
            Check(WaitFor(() => services.Copied.Length > 0), "the report can be copied");

            tap(Btn.Y);
            Click(page.PressButton);
            Pump(300);
            Check(w.EditorOpen && !w.DoctorOpen, "a rule for this button");
            Check(!Find<Button>(root, "DoctorHere").IsEnabled && !Find<Button>(root, "SearchHere").IsEnabled, "the editor stays alone");
            Hit(w, Keys.Escape);
            Pump(300);
            w.OpenDoctor();
            Pump(100);
            Hit(w, Keys.Escape);
            Check(!w.DoctorOpen, "Esc closes it");

            var cut = "";
            w.Width = w.MinWidth; w.Height = w.MinHeight;
            foreach (var l in L.All)
            {
                w.SetLanguage(l.Key);
                w.OpenDoctor();
                Pump(250);
                if (!w.DoctorOpen) cut += l.Key + ": not open ";
                var c = Cut(root);
                if (c.Length > 0) cut += l.Key + ": " + c + " ";
                if (l.Key == "de") Shoot(w, Path.Combine(folder, "4-small.png"));
                Hit(w, Keys.Escape);
                // Every sentence, to be sure it has its translation.
                foreach (var change in new Action<Facts>[] { f => { }, f => f.Bus = false, f => f.HidHide = false, f => { f.HidHide = false; f.WantsSimple = true; }, f => f.BusWaits = f.HideWaits = true, f => f.Found = false, f => f.Off = f.Several = true, f => f.Keys = f.Unseen = true, f => f.Phone = true, f => f.Wireless = true, f => { f.Running = false; f.Problem = "x"; }, f => f.Running = false, f => f.Busy = true, f => f.Made = false, f => f.NoPad = true, f => f.WantsSimple = true, f => f.Covered = null, f => f.Covered = false, f => f.Replugged = false, f => { f.Replugged = false; f.Wireless = true; }, f => f.Asked = false, f => f.Rules = 0, f => f.On = 0, f => f.Rivals.Add("x") }) { var f = AllGood(); change(f); Doctor.Look(f); }
                foreach (Repair r in Enum.GetValues(typeof(Repair))) Doctor.Label(r);
                foreach (var g in new[] { Gesture.Press, Gesture.Long, Gesture.Double }) Doctor.Press(new PressFacts { Signal = "PAD:A", Running = true, Late = true, Rule = new Rule { Source = "PAD:A", Target = "A", Gesture = g } });
                Doctor.Press(new PressFacts { Signal = "PAD:A", Running = true, Late = true, Rule = new Rule { Source = "PAD:A+PAD:B", Target = "A" } });
                L.T("{0} things to repair", 2);
                L.T("Windows could not open the browser. Copy the report, then paste it on the page of the project: {0}", "x");
            }
            Check(cut == "", "nothing cut in the smallest window " + cut);
            Check(L.Missing.Count == 0, "every text translated " + string.Join(" / ", L.Missing));
            w.Close();
            Pump(200);
        }

        static void SearchWords(string folder)
        {
            Check(string.Join(" ", Lookup.Cut("Zone morte, à l'ÉCRAN !")) == "zone morte a l ecran", "accents and signs don't count");
            Check(Lookup.Near("vibraton", "vibration") && Lookup.Near("trubo", "turbo") && Lookup.Near("gyroscop", "gyroscope") && !Lookup.Near("micro", "macros") && !Lookup.Near("turbo", "tab"), "small typing mistakes");

            var work = Path.Combine(folder, "search");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Directory.CreateDirectory(work);
            var first = new Config();
            first.Profile.Name = "Racing";
            first.Profile.Rules.Add(new Rule { Source = "PAD:LB", Target = "B", Mode = RuleMode.Turbo });
            first.Save(Path.Combine(work, "config.json"));
            Motion.Force = false;
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var services = new SafeServices(work) { Pads = new FakePads(), HidHide = new FakeHidHide(), CanHide = () => true, HasBus = () => true, NewPad = kind => new FakeOut { Kind = kind } };
            var w = OpenWindow(services);
            var root = (FrameworkElement)w.Content;
            var box = Find<TextBox>(root, "SearchBox");
            Func<string, string> ask = words => { if (!w.SearchOpen) w.OpenSearch(); box.Text = words; return string.Join(" | ", w.Hits.Select(p => p.Title)); };
            Func<string, string> tab = name => new[] { "TabRules", "TabSticks", "TabTriggers", "TabMotion", "TabControllers", "TabApp" }.First(t => Find<RadioButton>(root, t).IsChecked == true);

            Click(Find<Button>(root, "SearchHere"));
            Pump(200);
            Check(w.SearchOpen && w.Hits.Count >= 6, "before typing: " + string.Join(" | ", w.Hits.Select(p => p.Title)));
            Check(w.Places.Count > 80 && w.Places.All(p => p.Title.Trim().Length > 2), w.Places.Count + " things to find");
            File.WriteAllLines(Path.Combine(folder, "places.txt"), w.Places.Select(p => p.Where + " > " + p.Title + "   [" + p.Words.Trim() + "]"));
            Shoot(w, Path.Combine(folder, "1-usual.png"));
            foreach (var want in new[] { "vibration=Vibration", "dead zone=Dead zone", "deadzone=Dead zone", "drift=Stick drift", "vibraton=Vibration", "gyro=Gyroscope", "latency=Response time", "phone=Phone as a controller", "language=Language", "turbo=Turbo", "macro=Macro", "weapon wheel=Radial menu", "remap=Other button", "backup=Your settings", "dark theme=Colours", "overlay=Over the game", "LED=Light of the controller", "racing=Racing", "bug=Why isn't it working?", "rapid fire=Turbo", "paddles=Rear buttons", "windows startup=Start with Windows", "phone keyboard=Phone as a controller" })
            {
                var p = want.Split('=');
                var got = ask(p[0]);
                Check(got.Split(new[] { " | " }, StringSplitOptions.None).Take(2).Contains(p[1]), p[0] + ": " + got);
            }
            Check(ask("zzzzqq") == "" && Find<TextBlock>(root, "NothingFound").IsVisible, "nothing found: it says so");
            Check(w.Hits.Count <= 7 && ask("a").Length > 0, "one letter");

            ask("vibration");
            Shoot(w, Path.Combine(folder, "2-found.png"));
            Hit(w, Keys.Enter);
            Pump(400);
            Check(!w.SearchOpen && tab("") == "TabTriggers", "Enter opens the tab: " + tab(""));
            Shoot(w, Path.Combine(folder, "3-there.png"));
            ask("reach the corners");
            Hit(w, Keys.Enter);
            Pump(400);
            Check(tab("") == "TabSticks" && All<TextBlock>(root).Any(t => t.IsVisible && t.Text == "Reach the corners"), "unfolds what was hidden: " + tab(""));
            Shoot(w, Path.Combine(folder, "4-unfolded.png"));
            foreach (var place in w.Places.Where(p => p.Where != "New rule" && p.Where != "Rules" && p.Where != "Profiles").ToList())
            {
                w.GoTo(place);
                Pump(20);
            }
            Pump(300);
            Hit(w, Keys.Escape);
            Check(!w.DoctorOpen, "every place can be opened");
            ask("turbo");
            Hit(w, Keys.Down); Hit(w, Keys.Up); Hit(w, Keys.Enter);
            Pump(400);
            Check(w.EditorOpen, "a new rule");
            w.OpenSearch();
            Check(!w.SearchOpen, "not while a rule is open");
            Hit(w, Keys.Escape);
            Pump(300);
            w.OpenSearch();
            Hit(w, Keys.Escape);
            Check(!w.SearchOpen && !w.EditorOpen, "Esc closes it");

            var cut = "";
            w.Width = w.MinWidth; w.Height = w.MinHeight;
            var said = new List<string>();
            foreach (var l in L.All)
            {
                w.SetLanguage(l.Key);
                foreach (var asked in new[] { "Vibration", "Dead zone", "Phone as a controller" }) if (!ask(L.T(asked)).Split(new[] { " | " }, StringSplitOptions.None).Contains(L.T(asked))) said.Add(l.Key + " " + asked);
                Pump(200);
                var c = Cut(root);
                if (c.Length > 0) cut += l.Key + ": " + c + " ";
                if (l.Key == "fr") { var got = ask("zone morte"); Check(got.StartsWith("Zone morte"), "in French: " + got); got = ask("telephone"); Check(got.Contains("Téléphone"), "without its accents: " + got); Shoot(w, Path.Combine(folder, "5-french.png")); }
                foreach (var words in Lookup.Same) L.T(words);
                Hit(w, Keys.Escape);
            }
            Check(said.Count == 0, "found in every language " + string.Join(", ", said));
            Check(cut == "", "nothing cut in the smallest window " + cut);
            Check(L.Missing.Count == 0, "every text translated " + string.Join(" / ", L.Missing));
            w.Close();
            Pump(200);
        }
    }
}
