using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using Keys = System.Windows.Input.Key;

namespace MoreBetter
{
    static partial class Tests
    {
        class FakeLibrarian : Librarian
        {
            public string Answer = "{\"profiles\":[]}";
            public bool Fails;
            public volatile int Asked;
            public override string Fetch() { Asked++; if (Fails) throw new System.Net.WebException("no network"); return Answer; }
        }

        const string Qwerty = "C031323334353637383930BDBB51574552545955494F50DBDD4153444647484A4B4CBADEDC5A584356424E4DBCBEBFE2",
            Azerty = "DE31323334353637383930DBBB415A4552545955494F50DDBA5153444647484A4B4C4DC0DC57584356424EBCBEBFDFE2";

        static string Entry(string id, string game, string name, string about, Profile p, string more = "")
        {
            var json = new JavaScriptSerializer();
            return "{\"id\":" + json.Serialize(id) + ",\"game\":" + json.Serialize(game) + ",\"name\":" + json.Serialize(name) + ",\"about\":" + json.Serialize(about) + ",\"by\":\"Someone\",\"code\":" + json.Serialize(ShareCode.Write(p)) + more + "}";
        }

        static string Shelves(params string[] entries) { return "{\"profiles\":[" + string.Join(",", entries) + "]}"; }

        static Profile Keyboardish()
        {
            var p = new Profile { Name = "x", Game = "blocks", NoPad = true, LeftStick = new StickSettings { Use = StickUse.Keys }, RightStick = new StickSettings { Use = StickUse.Mouse } };
            p.Rules.Add(new Rule { Source = "PAD:A", Mode = RuleMode.Remap, Target = "K81" });
            p.Rules.Add(new Rule { Source = "PAD:B", Mode = RuleMode.Remap, Target = "K160+K69" });
            p.Rules.Add(new Rule { Source = "PAD:X", Mode = RuleMode.Macro, Macro = "K87:50, -:20, K81+K90:50, LS 0/100:40" });
            p.Rules.Add(new Rule { Source = "PAD:Y", Mode = RuleMode.Wheel, Wheel = "K81=K81, Two=K77" });
            return p;
        }

        // --library report.txt: also looks at the real list when list.json is next to the report.
        static void Library(string folder)
        {
            var azerty = Azerty;
            var moved = Keyboardish();
            Check(Letters.Move(moved, Qwerty, azerty), "keys moved for another keyboard");
            var rules = moved.Rules;
            Check(rules[0].Target == "K65" && rules[1].Target == "K160+K69", "Q becomes the key at its place, E and Shift stay: " + rules[0].Target + " " + rules[1].Target);
            Check(rules[2].Macro.StartsWith("K90:50, -:20, K65+K87:50, LS"), "the same in a macro: " + rules[2].Macro);
            Check(rules[3].Wheel.Replace(" ", "") == "K81=K65,Two=K188", "in a radial menu, but not its names: " + rules[3].Wheel);
            Check(rules.All(r => r.Validate() == null), "still valid " + string.Join(" / ", rules.Select(r => r.Validate())));
            var same = Keyboardish();
            Check(!Letters.Move(same, Qwerty, Qwerty) && !Letters.Move(same, "", azerty) && !Letters.Move(same, "zz", azerty) && !Letters.Move(same, Qwerty, null) && same.Rules[0].Target == "K81", "nothing to move, or not known: as it is");
            Letters.Move(moved, azerty, Qwerty);
            Check(moved.Rules[0].Target == "K81" && moved.Rules[2].Macro == Keyboardish().Rules[2].Macro, "and back");
            var mine = Letters.Mine();
            Check(Letters.In("MB1-" + Qwerty + "\nKeyboard " + azerty + "\n") == azerty && Letters.In("MB1-" + Qwerty) == "" && Letters.In(null) == "", "the keyboard written next to a code");
            Check(mine.Length == Qwerty.Length && Letters.Differ(mine, new string('0', Qwerty.Length)), "this keyboard: " + mine);

            Keyboards();
            var run = new Profile { Name = "r" };
            run.Rules.Add(new Rule { Source = "PAD:A", Mode = RuleMode.Remap, Target = "K91" });
            var list = Librarian.Read(Shelves(
                Entry("a", "Blocks", "Play", "About", Keyboardish(), ",\"keys\":\"" + Qwerty + "\",\"tried\":false,\"in\":{\"fr\":[\"Cubes\",\"Jouer\",\"À propos\"],\"de\":[\"x\"]}"),
                "{\"id\":\"b\",\"game\":\"g\",\"name\":\"n\",\"code\":\"MB1-broken\"}", "{\"id\":\"c\",\"game\":\"g\",\"name\":\"n\",\"code\":\"MB9-AAAA\"}", "{\"id\":\"d\"}", "12", "null", "{\"id\":5,\"game\":[],\"name\":{},\"code\":true}",
                Entry("e", "G\u202Eame\u0007", new string('n', 90), new string('a', 2000) , run),
                Entry("a2", "", "No game", "", run)), "fr", azerty);
            Check(string.Join(" ", list.Select(b => b.Id)) == "a e", "what can't be read is left out: " + string.Join(" ", list.Select(b => b.Id)));
            Check(list[0].Game == "Cubes" && list[0].Name == "Jouer" && list[0].About == "À propos" && !list[0].Tried && list[0].Inside.Rules[0].Target == "K65" && list[0].Inside.GameTitle == "Cubes" && list[0].Inside.Game == "blocks", "in the language of the tool, for this keyboard");
            Check(list[1].Game == "Game" && list[1].Name.Length == Book.MostName && list[1].About.Length == Book.MostAbout && list[1].Tried, "hidden characters and long texts are cut");
            var off = new List<Rule>();
            Check(!list[1].Open(mine, off).Rules[0].Enabled && off.Count == 1, "a rule with the Windows key arrives switched off");
            foreach (var bad in new[] { "", "[]", "{}", "{\"profiles\":3}", "<html>" }) { var refused = false; try { Librarian.Read(bad, "en", mine); } catch (Exception e) { refused = e is FormatException || e is ArgumentException || e is InvalidOperationException; } Check(refused, "not a list: " + bad); }
            Check(list[0].Matches("cube") && list[0].Matches("CUBSE") && list[0].Matches("jouer cubes") && !list[0].Matches("racing") && list[0].Matches(""), "search");

            var body = Offer.Body("Game", "Name", "Line\n### Code\n# x\nend", mine, "MB1-abc");
            Check(body.Split(new[] { "\n### " }, StringSplitOptions.None).Length == 5 && body.Contains("\nCode\nx\nend\n") && body.EndsWith("```\nMB1-abc\n```\n"), "a text can't look like another part of the request");

            var real = Path.Combine(folder, "list.json");
            if (File.Exists(real))
            {
                var text = File.ReadAllText(real);
                int count = ((object[])((Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(text))["profiles"]).Length;
                foreach (var l in L.All)
                    foreach (var keyboard in new[] { Qwerty, azerty })
                    {
                        var all = Librarian.Read(text, l.Key, keyboard);
                        Check(all.Count == count && all.All(b => b.Inside.Rules.All(r => r.Validate() == null && (r.Enabled || b.Request > 0)) && b.About.Length >= 10), l.Key + ": the " + count + " profiles of the real list are fine");
                    }
            }
            LibraryWindow(folder);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int GetKeyboardLayoutList(int most, IntPtr[] all);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr ActivateKeyboardLayout(IntPtr layout, uint flags);

        // With each keyboard this PC has, chosen for this thread only.
        static void Keyboards()
        {
            var all = new IntPtr[20];
            int count = GetKeyboardLayoutList(all.Length, all);
            var usual = ActivateKeyboardLayout(all[0], 0);
            var hands = new WindowsHands();
            var seen = new List<string>();
            bool extended;
            int held = 0, heldAt = 0;
            for (int i = 0; i < count; i++)
            {
                ActivateKeyboardLayout(all[i], 0);
                if (i > 0) Check(hands.Held(held, false, out extended) == heldAt, "a key comes up where it went down");
                Pc.ForgetLayout();
                var places = new[] { 0x10, 0x11, 0x1E, 0x1F, 0x20, 0x2C, 0x32, 0x33 };
                seen.Add(string.Concat(places.Select(p => Pc.Name(Pc.At(p)))));
                Check(places.All(p => WindowsHands.PlaceOf(Pc.Code(Pc.At(p)), out extended) == p) && Letters.Mine().StartsWith(Pc.Code(Pc.At(0x29)).ToString("X2")), "keyboard " + (i + 1) + " of " + count + ": the place of each key, " + seen.Last());
                var p2 = Keyboardish();
                Letters.Move(p2, Qwerty, Letters.Mine());
                Check(WindowsHands.PlaceOf(Pc.Code(MacroText.ParseButtons(p2.Rules[0].Target).First()), out extended) == 0x10, "a key of the library is sent at its place");
                held = Pc.Code(Pc.At(0x10));
                heldAt = hands.Held(held, true, out extended);
                Check(heldAt == 0x10, "and held there");
            }
            ActivateKeyboardLayout(usual, 0);
            Pc.ForgetLayout();
        }

        static void LibraryWindow(string folder)
        {
            var work = Path.Combine(folder, "app");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Directory.CreateDirectory(work);
            var path = Path.Combine(work, "config.json");
            var first = new Config();
            first.Profile.Rules.Add(new Rule { Source = "PAD:LB", Target = "B", Mode = RuleMode.Turbo });
            first.Profiles.Add(new Profile { Name = "Empty one" });
            first.Profiles.Add(new Profile { Name = "Mine", Game = "tower", GameTitle = "Tower" });
            first.Save(path);
            Motion.Force = false;
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var services = new SafeServices(work) { Pads = new FakePads(), HidHide = new FakeHidHide(), CanHide = () => true, HasBus = () => true, FrontProcess = () => 1, ProcessName = id => "other", Programs = () => new Dictionary<string, string> { { "race", "Race 3" } }, NewPad = kind => new FakeOut { Kind = kind } };
            var shelf = services.Shelf;
            shelf.Fails = true;
            var w = OpenWindow(services);
            var root = (FrameworkElement)w.Content;
            var page = w.LibraryPage;
            Func<string, string> text = name => page.Get<TextBlock>(name).Text;
            Func<string, bool> seen = name => page.Get<FrameworkElement>(name).IsVisible;
            Func<List<RadioButton>> rows = () => All<RadioButton>(page.Get<StackPanel>("List")).ToList();
            Check(shelf.Asked == 0, "nothing asked before the page is opened");
            Click(Find<Button>(root, "OpenLibrary"));
            Check(WaitFor(() => seen("Retry")) && text("EmptyText") == "The library can't be reached" && !seen("Shown"), "no internet: it says so, with a button to try again");
            Shoot(w, Path.Combine(folder, "1-offline.png"));

            var gyro = new Profile { Name = "g", Gyro = new GyroSettings { Use = GyroUse.Stick, When = GyroWhen.Held } };
            var tower = new Profile { Name = "t", Game = "TOWER" };
            tower.Rules.Add(new Rule { Source = "PAD:A", Target = "X", Mode = RuleMode.Turbo });
            var windows = new Profile { Name = "w" };
            windows.Rules.Add(new Rule { Source = "PAD:Menu", Mode = RuleMode.Remap, Target = "K91" });
            shelf.Answer = File.Exists(Path.Combine(folder, "list.json")) ? File.ReadAllText(Path.Combine(folder, "list.json")) : Shelves(Entry("m", "Minecraft", "Play with a controller", "Left stick: walk.", Keyboardish(), ",\"tried\":false"));
            shelf.Fails = false;
            Click(page.Get<Button>("Retry"));
            Check(WaitFor(() => rows().Count > 0) && text("ShownName") == page.Found[0].Name, "tried again: here it is");
            Click(rows()[page.Found.FindIndex(b => b.Name == "Play with a controller")]);
            Shoot(w, Path.Combine(folder, "library.png"));
            shelf.Answer = shelf.Answer.TrimEnd().TrimEnd('}').TrimEnd().TrimEnd(']') + "," + string.Join(",", Entry("race", "Race 3", "Steering wheel", "Turn it.", new Profile { Name = "r", Game = "Race", Gyro = new GyroSettings { Use = GyroUse.Wheel } }), Entry("gyro", "Any shooter game", "Aim by moving it", "Hold LT.", gyro), Entry("tower", "Tower", "Fast hammer", "A hits faster.", tower), Entry("windows", "The desktop", "Start menu", "Menu opens it.", windows)) + "]}";
            Finish(w.FetchBooks());
            Check(WaitFor(() => rows().Count >= 5) && !seen("Empty") && seen("Shown"), rows().Count + " profiles, the first one is shown");
            Check(text("ShownName") == "Play with a controller", "the one that was looked at stays");
            Click(rows()[0]);
            Check(text("ShownName") == "Steering wheel" && text("ShownGame") == "Race 3, by Someone", "a game that is open comes first: " + text("ShownGame"));
            Check(All<TextBlock>(page.Get<StackPanel>("Notes")).Any(t => t.Text == "Needs a controller with a gyroscope.") && All<TextBlock>(page.Get<StackPanel>("Lines")).Any(t => t.Text == "Steering wheel"), "what it needs and what it changes");
            Shoot(w, Path.Combine(folder, "2-list.png"));
            Func<int, string> line = n => string.Join(" / ", All<TextBlock>(rows()[n]).Select(t => t.Text).Where(t => t.Length > 1));
            Func<List<string>> groups = () => page.Get<StackPanel>("List").Children.OfType<TextBlock>().Select(t => t.Text).ToList();
            int before = shelf.Asked, count = rows().Count;
            w.BooksAt = -1e9;
            w.LookedAt = true;
            Check(WaitFor(() => shelf.Asked > before) && rows().Count == count && text("ShownName") == "Steering wheel", "asked again while the page is open: nothing new, nothing moves");
            var original = shelf.Answer;
            shelf.Answer = original.Substring(0, original.LastIndexOf(']')) + "," + Entry("9000007", "Zebra Run", "Main", "Older one.", gyro) + "," + Entry("9000012", "Test game", "Main", "A few macros.", gyro) + "]}";
            w.BooksAt = -1e9;
            Check(WaitFor(() => rows().Count == count + 2), "accepted meanwhile: it appears by itself");
            Check(groups()[0] == "Your games" && groups()[1] == "Made by players" && page.Found.FindIndex(b => b.Request > 0) == page.Found.Count(b => b.Inside.Game == "Race" || b.Inside.Game == "TOWER") && page.Found.First(b => b.Request > 0).Id == "9000012" && page.Found.Where(b => b.Request > 0).ElementAt(1).Id == "9000007", "what the players made comes next, the newest first: " + string.Join(", ", groups()));
            int newest = page.Found.FindIndex(b => b.Request > 0);
            Check(line(newest) == "Test game / Main, by Someone" && line(0) == "Race 3 / Steering wheel", "the game first, then the name and its author: " + line(newest));
            Check(text("ShownName") == "Steering wheel", "the one that was looked at stays");
            Shoot(w, Path.Combine(folder, "2-players.png"));
            before = shelf.Asked;
            Pump(1000);
            Check(shelf.Asked == before, "not asked again right after");
            shelf.Fails = true;
            w.BooksAt = -1e9;
            Check(WaitFor(() => shelf.Asked > before) && rows().Count == count + 2 && !seen("Empty"), "the internet is lost: the list stays");
            Pump(1000);
            Check(shelf.Asked == before + 1, "and it waits before asking again");
            shelf.Fails = false;
            var ask = page.Get<TextBox>("Ask");
            ask.Text = "minecrft";
            Check(page.Found.Count == 1 && text("ShownName") == "Play with a controller" && All<TextBlock>(page.Get<StackPanel>("Notes")).Any(t => t.Text.StartsWith("Not tried in the game yet")), "found with a typing mistake, and it says that nobody tried it");
            Shoot(w, Path.Combine(folder, "3-found.png"));
            ask.Text = "zzzzz";
            Check(page.Found.Count == 0 && text("EmptyText") == "Nothing for this yet" && !seen("Retry") && !seen("Shown"), "nothing for this game");
            Shoot(w, Path.Combine(folder, "4-nothing.png"));
            ask.Text = "minecraft";
            Click(page.Get<Button>("Take"));
            var got = w.Config.Profile;
            Check(w.Config.Profiles.Count == 4 && got.Name == "Play with a controller" && got.Game.Length > 0 && got.GameTitle.StartsWith("Minecraft") && got.Rules.Count > 3 && Config.Load(path).Profiles.Count == 4, "one click: added, linked to its game, in use and saved");
            Check(w.ToastMessage.StartsWith("“Play with a controller” added. It switches on with Minecraft") && (string)page.Get<Button>("Take").Content == "See it" && w.LibraryOpen, "said: " + w.ToastMessage);
            Shoot(w, Path.Combine(folder, "5-added.png"));
            Click(page.Get<Button>("Take"));
            Check(!w.LibraryOpen && w.Config.Profiles.Count == 4 && Find<RadioButton>(root, "TabRules").IsChecked == true, "the same button then shows it");
            Shoot(w, Path.Combine(folder, "6-seen.png"));

            int asked = shelf.Asked;
            Finish(w.OpenLibrary());
            Check(shelf.Asked == asked && rows().Count >= 5, "opened again: not asked again for a while");
            ask.Text = "tower";
            Check(All<TextBlock>(page.Get<StackPanel>("Notes")).Any(t => t.Text == "“Mine” already switches on with this game: this one will not."), "the game has a profile already: said before");
            Click(page.Get<Button>("Take"));
            Check(w.Config.Profile.Name == "Fast hammer" && w.Config.Profile.Game == "" && w.Config.Profiles.Single(p => p.Name == "Mine").Game == "tower", "and it keeps it");
            ask.Text = "start menu";
            Click(page.Get<Button>("Take"));
            Check(!w.Config.Profile.Rules[0].Enabled && w.ToastMessage.StartsWith("Imported. One rule that uses the Windows key"), "a rule to look at first: " + w.ToastMessage);
            ask.Text = "";

            Click(page.Get<Button>("ShareOne"));
            Check(page.Offering && !seen("Shown") && page.Name == "Start menu", "share one of mine");
            var send = page.Get<Button>("OfferSend");
            w.OfferIt(w.Config.Profiles[1]);
            page.Game = "Chess";
            Click(send);
            Check(text("OfferState") == "This profile changes nothing yet." && services.Shown == "", "an empty one is refused");
            w.OfferIt(w.Config.Profiles[0]);
            Check(page.Game == "" && page.Name == "Main", "another one: its own name");
            Click(send);
            Check(text("OfferState") == "Which game is it for?", "the game is asked");
            page.Game = "Chess & co";
            page.About = "short";
            Click(send);
            Check(text("OfferState").StartsWith("Say in a few words") && services.Shown == "", "and what it does");
            page.About = "LB repeats B.\nSet the sticks to 5 in the game.";
            Shoot(w, Path.Combine(folder, "7-offer.png"));
            services.Copied = "";
            Click(send);
            Check(WaitFor(() => services.Shown != "") && services.Shown.StartsWith("https://github.com/XaMel17/DS4-Windows-More-Better/issues/new?title=Library%3A+Chess+%26+co%2C+Main&body="), "the page of the request: " + services.Shown.Substring(0, 110));
            var body = Part(services.Shown, "body");
            Check(body.Contains("### Game\n\nChess & co\n") && body.Contains("### Name\n\nMain\n") && body.Contains("LB repeats B.\nSet the sticks") && body.Contains(ShareCode.Write(w.Config.Profiles[0])) && Letters.In(body).Length == Qwerty.Length && services.Copied == "" && w.ToastMessage.StartsWith("The request is open"), "with everything in it");
            File.WriteAllText(Path.Combine(folder, "request.txt"), Part(services.Shown, "title") + "\n" + body);
            // A keyboard where Q and R are swapped.
            var other = System.Text.RegularExpressions.Regex.Replace(Letters.Mine(), "..", m => m.Value == "51" ? "52" : m.Value == "52" ? "51" : m.Value);
            Func<string, string> pasted = more => { services.Copied = ShareCode.Write(Keyboardish()) + more; Finish(w.PasteCode()); return w.Config.Profile.Rules[1].Target; };
            string plain = pasted(""), placed = pasted("\nKeyboard " + other + "\n");
            Check(plain == "K160+K69" && placed == plain && w.Config.Profile.Rules[0].Target == "K82", "a code of the website, with the keyboard of its author: " + w.Config.Profile.Rules[0].Target);
            w.SwitchProfile(w.Config.Profiles[0], null);
            var random = new Random(1);
            var big = new Profile { Name = "Big", Rules = Enumerable.Range(0, 200).Select(i => new Rule { Mode = RuleMode.Macro, Macro = string.Join(", ", Enumerable.Range(0, 12).Select(j => "AXBY"[random.Next(4)] + ":" + random.Next(20, 900))) }).ToList() };
            services.Shown = "";
            w.OfferIt(big);
            page.Game = "Chess";
            Click(send);
            Check(WaitFor(() => services.Shown != "") && services.Copied == ShareCode.Write(big) && Part(services.Shown, "body").Contains(Offer.PasteHere) && services.Shown.Length < 4500 && w.ToastMessage.Contains("Ctrl + V"), "too long for an address: copied, to paste: " + w.ToastMessage);
            Hit(w, Keys.Escape);
            Check(!page.Offering && w.LibraryOpen && seen("Shown"), "Esc goes back to the list");
            Hit(w, Keys.Escape);
            Check(!w.LibraryOpen, "then closes it");
            Finish(w.Share(w.Config.Profiles[0]));
            Check(w.LibraryOpen && page.Offering && page.Name == "Main", "from the menu of a profile");
            w.OpenDoctor();
            Check(!w.LibraryOpen && w.DoctorOpen, "one page at a time");
            Hit(w, Keys.Escape);

            var cut = "";
            w.Width = w.MinWidth; w.Height = w.MinHeight;
            foreach (var l in L.All)
            {
                w.SetLanguage(l.Key);
                Finish(w.OpenLibrary());
                Pump(200);
                var c = Cut(root);
                if (l.Key == "fr" || l.Key == "de") { ask.Text = "sims"; Shoot(w, Path.Combine(folder, "8-small-" + l.Key + ".png")); ask.Text = "zzzzz"; ask.Text = ""; }
                foreach (var b in page.Found) w.NotesOn(b).ToList();
                w.OfferIt(w.Config.Profiles[0]);
                Pump(150);
                c += Cut(root);
                if (l.Key == "de") Shoot(w, Path.Combine(folder, "9-offer-de.png"));
                if (c.Length > 0) cut += l.Key + ": " + c + " ";
                foreach (var t in new[] { "Opening the library…", "The library can't be reached", "Look at your internet connection, then try again.", "This profile changes nothing yet.", "Which game is it for?", "Give it a name.", "Say in a few words what it does: the others can't guess.", "Windows could not open the browser.", "The request is open in your browser. Read it, then send it.", "This profile is too long for the page: its code is copied. Paste it where the page says, with Ctrl + V, then send.", "Find one in the library", "Offer it to the library…", "See it", "Add this profile", "Not tried in a real game yet.", "In simple mode the game also receives the real controller. Choose “Completely hidden” for this one.", "Made on another kind of keyboard: its keys are now at the same places on yours." }) L.T(t);
                foreach (var t in new[] { "“{0}” added. It switches on with {1}.", "“{0}” added, and in use now.", "{0} rules use the Windows key: they arrive switched off.", "{0}, by {1}" }) L.T(t, "x", "y");
                Hit(w, Keys.Escape); Hit(w, Keys.Escape);
            }
            Check(cut == "", "nothing cut in the smallest window " + cut);
            Check(L.Missing.Count == 0, "every text translated " + string.Join(" / ", L.Missing));
            File.WriteAllLines(Path.Combine(folder, "missing.txt"), L.Missing);
            w.Close();
            Pump(200);
        }
    }
}
