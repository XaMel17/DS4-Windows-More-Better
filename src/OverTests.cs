using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace MoreBetter
{
    static partial class Tests
    {
        class Desk
        {
            public FakePads Pads = new FakePads();
            public List<FakeOut> Outs = new List<FakeOut>();
            public volatile int Front = 1;
            public volatile string Game = "other";
            public SafeServices Services;
            public MainWindow Window;
            public FrameworkElement Root;
            public string Path;
            public string Said { get { return Window.MessageShown == null ? "" : Window.MessageShown.Text; } }
            public void Tap(Btn b) { Pads.Now = With(b); Pump(90); Pads.Now = new Pad(); Pump(90); }
            public void Bring(string game) { Game = game; Front++; }

            public void Open(string work)
            {
                Services = new SafeServices(work) { Pads = Pads, HidHide = new FakeHidHide(), CanHide = () => true, HasBus = () => true, FrontProcess = () => Front, ProcessName = id => Game, NewPad = kind => { var o = new FakeOut { Kind = kind }; Outs.Add(o); return o; } };
                Window = OpenWindow(Services);
                Root = (FrameworkElement)Window.Content;
            }
        }

        // Two profiles that a button exchanges.
        static Desk SetDesk(string folder)
        {
            var work = System.IO.Path.Combine(folder, "settings");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Motion.Force = false;
            MainWindow.LeftGameMs = 300;
            var first = new Config();
            first.Profiles[0].Rules.Add(new Rule { Source = "PAD:View", Mode = RuleMode.Action, Action = Act.Next });
            first.Profiles[0].Rules.Add(new Rule { Source = "PAD:Menu", Mode = RuleMode.Action, Action = Act.Overlay });
            first.Profiles[0].Rules.Add(new Rule { Source = "PAD:L3", Mode = RuleMode.Turbo, Target = "L3", Trigger = TriggerMode.Toggle });
            first.Profiles.Add(new Profile { Name = "Two", Rules = { new Rule { Source = "PAD:View", Mode = RuleMode.Action, Action = Act.Next }, new Rule { Source = "PAD:RT", Mode = RuleMode.Recoil, Recoil = "0/40:300", Live = true } } });
            var d = new Desk { Path = System.IO.Path.Combine(work, "config.json") };
            first.Save(d.Path);
            d.Open(work);
            return d;
        }

        static void Begin(Desk d)
        {
            d.Window.StartAsync().Wait(1);
            WaitFor(() => !d.Window.Busy && d.Outs.Count == 1);
            Click(Find<Button>(d.Root, "SkipReplug"));
        }

        // Messages and controller over the game.
        static void Over(string folder)
        {
            var d = SetDesk(folder);
            var pads = d.Pads; var services = d.Services; var w = d.Window; var root = d.Root;
            Func<string> said = () => d.Said;
            Action<Btn> tap = d.Tap;
            InPlace();
            Check(w.MessageShown == null && w.PadShown == null, "no window over the game before the start");
            Check(services.Guarded == 0, "no guard either: nothing is hidden");
            Begin(d);
            Check(services.Guarded == 1, "the guard starts with the hidden mode");
            Check(WaitFor(() => said() == "Active: profile “Main”", 1500), "the start is said over the game: " + said());

            int pulses = pads.Pulses;
            tap(Btn.View);
            Check(w.Config.Profile.Name == "Two" && said() == "Profile “Two”", "the profile changes: said over the game: " + said());
            var place = w.MessageShown.Place;
            Check(place.X > -20000 && place.X < -19900 && place.Y > 0 && place.Y < 60 && place.Height > 40 && place.Height < 80 && place.Width < 400, "small, in the corner at the top left: " + place);
            Check(pads.Pulses == pulses, "no vibration unless asked");
            Shoot(w.MessageShown, Path.Combine(folder, "1-message.png"));
            Check(WaitFor(() => !w.MessageShown.IsVisible, 4000), "it leaves by itself");

            Click(Find<RadioButton>(root, "TabApp"));
            Pump(50);
            Click(Find<CheckBox>(root, "NoticeShake"));
            Pump(100);
            Check(said() == "Messages will be shown here" && WaitFor(() => pads.Pulses > pulses, 1000), "the vibration is felt at once, with an example");
            tap(Btn.View);
            Check(w.Config.Profile.Name == "Main" && said() == "Profile “Main”", "back to the first one: " + said());

            Check(w.PadShown == null, "the drawing of the controller is off by default");
            Click(Find<CheckBox>(root, "PadOver"));
            Pump(120);
            var over = w.PadShown;
            Check(over != null && over.Shown && over.Place.Height == 216 && over.Place.X > -20000 && over.Place.X < -19900 && over.Place.Bottom > 1000, "switched on: drawn at the bottom left: " + (over == null ? "" : over.Place + ""));
            pads.Now = new Pad { Buttons = With(Btn.A, Btn.RB).Buttons, LX = 20000, LY = 20000, RT = 160 }; Pump(120);
            Check(over.View.LightOf(Btn.A) > 0 && over.View.LightOf(Btn.RB) > 0 && over.View.LightOf(Btn.B) == 0, "the buttons held light up");
            Shoot(over, Path.Combine(folder, "2-pad.png"));
            pads.Now = new Pad();
            Shoot(w, Path.Combine(folder, "3-options.png"));
            w.WindowState = WindowState.Minimized;
            pads.Now = With(Btn.X); Pump(400);
            Check(over.View.LightOf(Btn.X) > 0, "also while the window is minimized");
            // The best of three: a game open beside the test disturbs it.
            double shown = 1000, hidden = 1000;
            for (int i = 0; i < 3; i++)
            {
                shown = Math.Min(shown, Cost(pads));
                w.Config.PadOver = false; Pump(100);
                hidden = Math.Min(hidden, Cost(pads));
                w.Config.PadOver = true; Pump(100);
            }
            Check(shown - hidden < 15, "a stick that keeps turning: the drawing takes " + (shown - hidden).ToString("0.0") + "% of one core more (" + hidden.ToString("0.0") + "% without it)");
            pads.Now = new Pad(); Pump(60);
            w.WindowState = WindowState.Normal;
            Place(d, folder);
            tap(Btn.Menu);
            Check(!w.Config.PadOver && WaitFor(() => !over.IsVisible, 1000) && Find<CheckBox>(root, "PadOver").IsChecked == false, "a button of the controller hides it");
            tap(Btn.Menu);
            Check(w.Config.PadOver && WaitFor(() => over.IsVisible, 1000), "and shows it again");
            pads.Present = false;
            Check(WaitFor(() => !over.IsVisible, 3000), "nothing drawn without a controller");
            pads.Present = true;
            Check(WaitFor(() => over.IsVisible, 4000), "it comes back with it");
            Click(Find<CheckBox>(root, "PadOver"));
            Click(Find<CheckBox>(root, "Notices"));
            Pump(2600);
            tap(Btn.View);
            Check(w.Config.Profile.Name == "Two" && said() == "", "messages off: nothing over the game");
            Click(Find<CheckBox>(root, "Notices"));
            pads.Now = new Pad { RT = 255 }; Pump(150);
            pads.Now = new Pad { RT = 255, Buttons = With(Btn.Up).Buttons }; Pump(120);
            pads.Now = new Pad(); Pump(60);
            Check(said().StartsWith("Recoil: strength 4") && said() != "Recoil: strength 40%", "the recoil changed while playing: " + said());

            Switches(d);
            w.Config.PadOver = true;
            int at = 10;
            foreach (var code in new[] { "fr", "es", "de", "it", "pt" })
            {
                w.SetLanguage(code);
                Pump(80);
                Shoot(w, Path.Combine(folder, at++ + "-" + code + ".png"));
                Click(Find<Button>(root, "EditOver"));
                Pump(150);
                Shoot(w.Placing, Path.Combine(folder, at++ + "-" + code + "-edit.png"));
                Press(w.Placing, System.Windows.Input.Key.Escape);
            }
            w.SetLanguage(L.English);
            Click(Find<Button>(root, "EditOver"));
            Pump(100);
            var open = w.Placing;
            w.Close();
            Pump(100);
            Check(!w.MessageShown.IsVisible && !over.IsVisible && !open.IsVisible && !w.IsVisible, "closed during the edit mode: nothing left over the game");
        }

        // Base profile, Desktop, guard and copies of the settings.
        static void Safe(string folder)
        {
            var d = SetDesk(folder);
            var pads = d.Pads; var services = d.Services; var w = d.Window; var root = d.Root; var outs = d.Outs;
            Func<string> said = () => d.Said;
            Action<Btn> tap = d.Tap;
            Action<string> bring = d.Bring;
            GuardAlone(Path.Combine(folder, "guard"));
            Kept(Path.Combine(folder, "copies"));
            Begin(d);
            var main = w.Config.Profiles[0]; var two = w.Config.Profiles[1];
            Click(Find<RadioButton>(root, "TabRules"));
            Func<int, ContextMenu> open = i => { Click(All<Button>(Find<StackPanel>(root, "ProfileList").Children[i]).First()); Pump(250); return Shown(); };
            Pick(open(0), "Come back to it after a game");
            Check(w.Config.Home == "Main" && w.ToastMessage.Contains("Now choose"), "base profile, with what is left to do: " + w.ToastMessage);
            w.SwitchProfile(two, null);
            two.Game = "shooter"; two.GameTitle = "Shooter";
            bring("editor"); Pump(900);
            Check(w.Config.Profile == two, "without any game, nothing changes");
            w.SwitchProfile(main, null);
            bring("shooter");
            Check(WaitFor(() => w.Config.Profile == two), "the game brings its profile");
            Pump(500);
            bring("chat");
            Check(WaitFor(() => w.Config.Profile == main, 2500) && said() == "Back to the profile “Main”", "left: the base profile is back: " + said());
            bring("shooter"); WaitFor(() => w.Config.Profile == two);
            d.Front = Process.GetCurrentProcess().Id; d.Game = "me"; Pump(1300);
            Check(w.Config.Profile == two, "the window of the tool in front: the profile of the game stays");
            d.Front = 500; bring("shooter"); Pump(600);
            w.SwitchProfile(main, null);
            bring("chat"); Pump(1200);
            Check(w.Config.Profile == main, "already the base one: nothing to do");
            bring("other"); w.SwitchProfile(two, null); Pump(1300);
            Check(w.Config.Profile == two, "a choice made outside the game stays");
            w.RenameTo(main, "Home sweet home");
            Check(w.Config.Home == "Home sweet home" && Config.Parse(w.Config.ToText()).Home == "Home sweet home", "renamed: it stays the base one");
            Pick(open(0), "Delete");
            Check(w.Config.Home == "", "deleted: no base profile any more");
            Click(Find<Button>(root, "ToastAction"));
            Check(w.Config.Home == "Home sweet home", "undone");
            Check(Config.Parse("{\"Home\":\"Nobody\"}").Home == "" && Config.Parse("{\"Home\":null}").Home == "", "a base profile that isn't there is forgotten");

            // The Desktop.
            Click(Find<Button>(root, "AddProfile")); Pump(250);
            var add = Shown();
            Picture(add, Path.Combine(folder, "4-add.png"));
            Pick(add, "Desktop: the controller moves the mouse");
            Pump(200);
            var desk = w.Config.Profile;
            Check(desk.Name == "Desktop" && desk.Rules.Count == 13 && desk.Rules.All(r => r.Validate() == null) && desk.NoPad, "the Desktop profile: " + desk.Rules.Count + " rules");
            services.Hands.X = 0;
            pads.Now = new Pad { LX = 30000 }; Pump(200);
            Check(services.Hands.X > 50 && outs.Last().Last.SameAs(new Pad()), "the left stick moves the mouse, games see nothing: " + services.Hands.X);
            pads.Now = new Pad { RY = -30000 }; Pump(400);
            Check(services.Hands.Turned < 0, "the right stick scrolls: " + services.Hands.Turned);
            pads.Now = new Pad(); Pump(60); services.Hands.Take();
            tap(Btn.A); tap(Btn.B);
            var hands = services.Hands.Take();
            Check(hands.Contains("M1") && hands.Contains("K27"), "A clicks, B is Escape: " + hands);
            pads.Now = With(Btn.Down); Pump(700); pads.Now = new Pad(); Pump(60);
            hands = services.Hands.Take();
            int times = hands.Split(new[] { "K40" }, StringSplitOptions.None).Length - 1;
            Check(times >= 6 && times <= 14, "an arrow held repeats: " + times + " changes");
            Shoot(w, Path.Combine(folder, "5-desktop.png"));
            w.NewDesktop();
            Click(Find<Button>(root, "ToastAction"));
            Check(w.Config.Home == "Desktop (2)", "and it can come back after a game: " + w.Config.Home);

            // Restoring.
            Click(Find<RadioButton>(root, "TabApp"));
            Click(Find<Button>(root, "Restore")); Pump(250);
            var menu = Shown();
            var copies = menu.Items.OfType<MenuItem>().Select(Words).ToList();
            Check(copies.Count == 2 && copies[0].StartsWith("Today, ") && copies[1] == "Choose a file…", "the copies are in the menu: " + string.Join("|", copies));
            Picture(menu, Path.Combine(folder, "6-restore.png"));
            menu.IsOpen = false;
            ((MenuItem)menu.Items[0]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Check(WaitFor(() => w.Config.Profiles.Count == 2 && !w.Busy, 8000) && w.Config.Home == "", "restored: " + w.Config.Profiles.Count + " profiles");
            Click(Find<Button>(root, "ToastAction"));
            Check(WaitFor(() => w.Config.Profiles.Count == 4 && !w.Busy, 8000) && w.Config.Home == "Desktop (2)", "and undone");
            Pump(300);

            w.Close();
            Pump(200);

            File.WriteAllText(d.Path, "nonsense");
            d.Open(Path.GetDirectoryName(d.Path));
            w = d.Window; root = d.Root;
            Check(w.ToastMessage.Contains("can't be read") && w.Config.Profiles.Count == 1 && Find<Button>(root, "ToastAction").IsVisible, "damaged settings: a copy is offered");
            Click(Find<Button>(root, "ToastAction"));
            Check(WaitFor(() => w.Config.Profiles.Count > 1, 5000), "and put back: " + w.Config.Profiles.Count + " profiles");
            w.Close();

            var left = new Config { Home = "Main" };
            left.Profiles.Add(new Profile { Name = "Two", Game = "shooter" });
            left.Current = 1;
            left.Save(d.Path);
            d.Open(Path.GetDirectoryName(d.Path));
            Check(WaitFor(() => d.Window.Config.Profile.Name == "Main", 3000), "opened with the profile of a game that is over: the base one comes");
            d.Window.Close();
        }

        // The message comes, changes and leaves smoothly. The pictures are side by side in one file.
        static void Smooth(string folder)
        {
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var screen = new System.Drawing.Rectangle(-20000, 0, 1920, 1080);
            var colours = Palette.Paint("", "", "", "", "");
            Func<OverLook, string, MessageWindow, MessageWindow> say = (look, text, on) =>
            {
                var m = on ?? new MessageWindow();
                m.Card.Paint(colours);
                m.Say(text, "\uE7FC", "Accent", look, screen);
                return m;
            };
            Motion.Force = false;
            var top = OverLook.OfMessages();
            var plain = say(top, "Profile “Two”", null);
            Check(plain.Opacity == 1 && plain.Shown, "animations off in Windows: the message is there at once");
            Pump(60);
            var still = Pixels(plain);
            var place = plain.Place;
            plain.Close();

            Motion.Force = true;
            var w = say(top, "Profile “Two”", null);
            var seen = Film(w, 420, Path.Combine(folder, "1-comes.png"));
            Check(seen.Count > 4 && seen[0].Opacity < .5 && seen.Last().Opacity == 1, "it appears little by little: " + string.Join(" ", seen.Select(s => s.Opacity.ToString("0.00"))));
            Check(seen.Zip(seen.Skip(1), (a, b) => b.Opacity >= a.Opacity && b.Slide >= a.Slide).All(ok => ok) && seen[0].Slide < -1 && seen.Last().Slide == 0, "it comes down from the edge without going back: " + string.Join(" ", seen.Select(s => s.Slide.ToString("0.0"))));
            Pump(150);
            Check(w.Place == place && Pixels(w).SequenceEqual(still), "at the end, exactly the same picture as without animation");
            var frame = new Size(w.ActualWidth, w.ActualHeight);

            say(top, "GameSir Tarantula Pro: battery at 15%", w);
            var wide = Film(w, 420, Path.Combine(folder, "2-changes.png"));
            Check(wide[0].Width < wide.Last().Width - 40 && wide.Zip(wide.Skip(1), (a, b) => b.Width >= a.Width).All(ok => ok) && wide.All(s => s.Opacity == 1), "another text: the card stretches and stays there: " + string.Join(" ", wide.Select(s => s.Width.ToString("0"))));
            Check(w.ActualWidth == frame.Width && w.ActualHeight == frame.Height, "the window behind it does not move");
            say(top, "The tool stopped: HidHide can't find this controller: GameSir G7 Pro. Unplug it and plug it back in, or choose simple mode in the Controllers tab.", w);
            Pump(60);
            say(top, "Recoil: strength 40%", w); // before the end of the one before
            Pump(500);
            var alone = say(top, "Recoil: strength 40%", null);
            Pump(500);
            Check(w.Place == alone.Place && Pixels(w).SequenceEqual(Pixels(alone)), "texts that follow each other quickly: the last one is right");
            alone.Close();
            double at = w.Seen.Width;
            say(top, "Recoil: strength 40%", w);
            Check(w.Seen.Width == at && w.Opacity == 1, "the same text again: nothing moves");

            Check(WaitFor(() => !w.Shown, 4000) && w.IsVisible, "it starts to leave");
            var left = Film(w, 300, Path.Combine(folder, "3-leaves.png"));
            Check(left.Zip(left.Skip(1), (a, b) => b.Opacity <= a.Opacity).All(ok => ok) && !w.IsVisible, "and fades out: " + string.Join(" ", left.Select(s => s.Opacity.ToString("0.00"))));
            say(top, "Profile “Main”", w);
            Pump(400);
            Check(w.Shown && w.Opacity == 1, "shown again after that");
            WaitFor(() => !w.Shown, 4000);
            Pump(70);
            double half = w.Opacity;
            say(top, "Profile “Two”", w);
            Check(half > 0 && half < 1 && Math.Abs(w.Opacity - half) < .35, "called back while it leaves: it starts from what is seen, " + half.ToString("0.00") + " then " + w.Opacity.ToString("0.00"));
            Pump(500);
            Check(w.Shown && w.Opacity == 1 && Pixels(w).SequenceEqual(still), "and it is whole again");
            w.Close();
            var low = new OverLook { X = 1, Y = 1, Size = 150 };
            var corner = say(low, "Profile “Two”", null);
            var up = Film(corner, 420, Path.Combine(folder, "4-from-below.png"));
            Check(up[0].Slide > 1 && up.Last().Slide == 0 && corner.Place.Right == -20000 + 1920 && corner.Place.Bottom == 1080, "at the bottom of the screen it comes from below, up to the corner: " + corner.Place);
            corner.Close();
        }

        class Frame { public double Opacity, Slide, Width; }

        static byte[] Pixels(MessageWindow w)
        {
            var root = (FrameworkElement)w.Content;
            var image = new System.Windows.Media.Imaging.RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            image.Render(root);
            var all = new byte[image.PixelWidth * image.PixelHeight * 4];
            image.CopyPixels(all, image.PixelWidth * 4, 0);
            return all;
        }

        static List<Frame> Film(MessageWindow w, int ms, string file)
        {
            var frames = new List<Frame>();
            var sheet = new System.Windows.Media.DrawingVisual();
            double width = w.ActualWidth, height = w.ActualHeight;
            Pump(12); // until the first image
            var clock = Stopwatch.StartNew();
            using (var draw = sheet.RenderOpen())
            {
                draw.DrawRectangle(System.Windows.Media.Brushes.SlateGray, null, new Rect(0, 0, width * 2, height * 6));
                while (clock.ElapsedMilliseconds < ms && w.IsVisible)
                {
                    var group = (System.Windows.Media.TransformGroup)w.Card.RenderTransform;
                    frames.Add(new Frame { Opacity = w.Opacity, Slide = ((System.Windows.Media.TranslateTransform)group.Children[1]).Y, Width = w.Seen.Width });
                    if (frames.Count <= 12)
                    {
                        var image = new System.Windows.Media.Imaging.RenderTargetBitmap((int)width, (int)height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                        image.Render((FrameworkElement)w.Content);
                        draw.PushOpacity(w.Opacity);
                        draw.DrawImage(image, new Rect((frames.Count - 1) % 2 * width, (frames.Count - 1) / 2 * height, width, height));
                        draw.Pop();
                    }
                    Pump(25);
                }
            }
            var all = new System.Windows.Media.Imaging.RenderTargetBitmap((int)width * 2, (int)height * 6, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            all.Render(sheet);
            var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
            png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(all));
            using (var s = File.Create(file)) png.Save(s);
            return frames;
        }

        // Processor time while the left stick turns all the time, in percent of one core.
        static double Cost(FakePads pads)
        {
            var me = Process.GetCurrentProcess();
            var before = me.TotalProcessorTime;
            var clock = Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < 1500) { double a = clock.ElapsedMilliseconds / 160.0; pads.Now = new Pad { LX = (short)(30000 * Math.Sin(a)), LY = (short)(30000 * Math.Cos(a)) }; Pump(16); }
            me.Refresh();
            return (me.TotalProcessorTime - before).TotalMilliseconds / clock.ElapsedMilliseconds * 100;
        }

        static void Press(Window w, System.Windows.Input.Key key)
        {
            w.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(w), 0, key) { RoutedEvent = UIElement.KeyDownEvent });
            Pump(60);
        }

        // The edit mode, as the mouse would use it.
        static void Place(Desk d, string folder)
        {
            var w = d.Window; var root = d.Root;
            Action<OverEditor.Item, int, double, double> drag = (item, grip, dx, dy) =>
            {
                w.Placing.Hold(item, grip, new Point(500, 500));
                w.Placing.Drag(new Point(500 + dx / 2, 500 + dy / 2));
                w.Placing.Drag(new Point(500 + dx, 500 + dy));
            };
            Click(Find<Button>(root, "EditOver"));
            Pump(200);
            var e = w.Placing;
            Check(e != null && e.IsVisible && !w.IsVisible && !w.PadShown.IsVisible && !w.MessageShown.IsVisible, "the edit mode takes the place of the window and of what was over the game");
            Check(e.ActualWidth == 1920 && e.ActualHeight == 1080, "over the whole screen: " + e.ActualWidth + "x" + e.ActualHeight);
            Check(e.Chosen == e.Controller && e.Controller.Place == w.PadShown.Place, "the controller is where it was: " + e.Controller.Place);
            d.Tap(Btn.View); d.Tap(Btn.View); Pump(150);
            Check(!w.MessageShown.IsVisible && !w.PadShown.IsVisible, "no message meanwhile");
            Shoot(e, Path.Combine(folder, "4-edit.png"));

            var was = e.Controller.Place;
            drag(e.Controller, -1, 400, -300);
            Check(e.Controller.Place.X == was.X + 400 && e.Controller.Place.Y == was.Y - 300 && e.Controller.Place.Size == was.Size, "dragged: " + e.Controller.Place);
            e.LetGo();
            drag(e.Controller, 2 + 1, 120, 40);
            Check(e.Controller.Place.X == was.X + 400 && e.Controller.Place.Y == was.Y - 300 && Math.Abs(e.Controller.Place.Width - was.Width - 120) <= 4, "a corner pulled: larger, the opposite one doesn't move: " + e.Controller.Place);
            e.LetGo();
            var large = e.Controller.Place;
            drag(e.Controller, 0, 60, 60);
            Check(Math.Abs(e.Controller.Place.Right - large.Right) <= 1 && Math.Abs(e.Controller.Place.Bottom - large.Bottom) <= 1 && e.Controller.Place.Width < large.Width, "the first corner pushed: smaller, from the other side: " + e.Controller.Place);
            e.LetGo();
            drag(e.Controller, 3, 9000, 9000);
            Check(e.Controller.Place.Right <= -20000 + 1920 && e.Controller.Place.Bottom <= 1080, "never larger than the room left: " + e.Controller.Place);
            e.LetGo();
            Find<Slider>(e.Root, "Size").Value = 150;
            drag(e.Controller, -1, -20000 + 960 + 5 - e.Controller.Place.Width / 2 - e.Controller.Place.X, 0);
            Check(Math.Abs(e.Controller.Place.X + e.Controller.Place.Width / 2 + 20000 - 960) <= 1 && All<System.Windows.Shapes.Line>(e.Root).Count(l => l.IsVisible) == 1, "near the middle it holds there, with a line: " + e.Controller.Place);
            e.LetGo();
            Check(All<System.Windows.Shapes.Line>(e.Root).Count(l => l.IsVisible) == 0, "the line leaves with the mouse");
            drag(e.Controller, -1, 9000, 9000); e.LetGo();
            Check(e.Controller.Place.Right == -20000 + 1920 && e.Controller.Place.Bottom == 1080, "thrown outside: it stops at the edge");
            Press(e, System.Windows.Input.Key.Left); Press(e, System.Windows.Input.Key.Up); Press(e, System.Windows.Input.Key.Up);
            Check(e.Controller.Place.Right == -20000 + 1919 && e.Controller.Place.Bottom == 1078, "the arrow keys, pixel by pixel: " + e.Controller.Place);

            Click(All<RadioButton>(Find<Panel>(e.Root, "AccentList")).ElementAt(5));
            Click(All<RadioButton>(Find<Panel>(e.Root, "BackList")).ElementAt(3));
            Find<Slider>(e.Root, "Opacity").Value = 60;
            Check(e.Controller.Look.Accent == Palette.Accents[4] && e.Controller.Look.Back == Palette.Backgrounds[1] && ((UIElement)e.Controller.Piece).Opacity == .6, "its colours and its opacity");
            Click(Find<RadioButton>(e.Root, "ForMessages"));
            Check(e.Chosen == e.Message && Find<Slider>(e.Root, "Size").Value == 100 && Find<Slider>(e.Root, "Opacity").Value == 100, "the messages have their own choices");
            drag(e.Message, -1, 700, 30); e.LetGo();
            Find<HueStrip>(e.Root, "AccentHue").Pick(200);
            Find<HueStrip>(e.Root, "BackHue").Pick(280);
            Check(e.Message.Look.Accent == Palette.Text(Palette.FromHue(200)) && e.Message.Look.Back.Length == 7 && e.Controller.Look.Accent == Palette.Accents[4], "any other colour, for them alone: " + e.Message.Look.Accent + " " + e.Message.Look.Back);
            Shoot(e, Path.Combine(folder, "5-edited.png"));
            var message = e.Message.Place; var pad = e.Controller.Place;
            Click(Find<Button>(e.Root, "Done"));
            Check(WaitFor(() => w.IsVisible && w.PadShown.Shown && w.MessageShown.Shown, 2000) && w.Placing == null, "done: the window is back, and both are over the game");
            Check(w.PadShown.Place == pad && w.MessageShown.Place == message, "exactly where they were placed: " + w.PadShown.Place + " " + w.MessageShown.Place + ", placed " + pad + " " + message);
            Check(w.PadShown.Picture.Opacity == .6 && ((System.Windows.Media.SolidColorBrush)w.MessageShown.Card.Ink).Color == Palette.FromHue(200), "with their colours");
            Shoot(w.PadShown, Path.Combine(folder, "6-pad.png"));
            Shoot(w.MessageShown, Path.Combine(folder, "7-message.png"));
            var saved = Config.Load(d.Path);
            Check(saved.PadLook.Size == 150 && saved.PadLook.Opacity == 60 && saved.NoticeLook.Accent == w.Config.NoticeLook.Accent, "saved");
            d.Tap(Btn.View); d.Tap(Btn.View);
            Check(d.Said == "Profile “Main”" && Math.Abs(w.MessageShown.Place.Y - message.Y) <= 1, "the next messages go there too: " + w.MessageShown.Place);

            Click(Find<Button>(root, "EditOver")); Pump(150);
            e = w.Placing;
            Click(Find<CheckBox>(e.Root, "Shown"));
            drag(e.Controller, -1, -500, -500); e.LetGo();
            Press(e, System.Windows.Input.Key.Escape);
            Check(w.IsVisible && w.Config.PadOver && w.Config.PadLook.Size == 150 && WaitFor(() => w.PadShown.Place == pad && w.PadShown.Shown, 1500), "Esc: nothing changed");
            Click(Find<Button>(root, "EditOver")); Pump(150);
            e = w.Placing;
            // As the mouse does it: each part takes its own click.
            Action<UIElement> press = x => x.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = System.Windows.Input.Mouse.MouseDownEvent });
            press(Find<HueStrip>(e.Root, "BackHue"));
            Check(!e.PanelHeld && e.Held == null, "the colours don't move the panel");
            press(e.Message.Box);
            Check(e.Held == e.Message && e.Chosen == e.Message && !e.PanelHeld, "a click on the message takes it");
            e.LetGo();
            press(e.Message.Grips[2]);
            Check(e.Held == e.Message, "a corner too");
            e.LetGo();
            press(Find<FrameworkElement>(e.Root, "SizeText"));
            Check(e.PanelHeld && e.Held == null, "and the panel is taken by its background");
            // Windows enlarging everything by half.
            e.Rescale(1.5);
            var there = e.Controller.Place;
            Check(there == pad && Math.Abs(e.Controller.Box.Width * 1.5 - there.Width) < .01 && Math.Abs(System.Windows.Controls.Canvas.GetLeft(e.Controller.Box) * 1.5 - there.X - 20000) < .01, "on an enlarged screen, the same place: " + there);
            e.Hold(e.Controller, -1, new Point(500, 500)); e.Drag(new Point(400, 440));
            Check(e.Controller.Place.X == there.X - 150 && e.Controller.Place.Y == there.Y - 90, "and it follows the mouse exactly: " + e.Controller.Place);
            e.LetGo();
            var side = Find<FrameworkElement>(e.Root, "Panel");
            Check(System.Windows.Controls.Canvas.GetLeft(side) >= 0 && System.Windows.Controls.Canvas.GetLeft(side) + side.ActualWidth <= 1280 && System.Windows.Controls.Canvas.GetTop(side) + side.ActualHeight <= 720, "the panel is whole");
            e.Rescale(1);
            Click(Find<RadioButton>(e.Root, "ForController"));
            Click(Find<Button>(e.Root, "Reset"));
            Check(e.Controller.Look.Size == 100 && e.Controller.Look.Accent == "" && e.Controller.Place == was && e.Message.Look.Accent != "", "as before: only the one chosen, " + e.Controller.Place);
            Click(Find<RadioButton>(e.Root, "ForMessages"));
            Click(Find<Button>(e.Root, "Reset"));
            Click(Find<CheckBox>(e.Root, "Shown"));
            Press(e, System.Windows.Input.Key.Enter);
            Check(!w.Config.Notices && Find<CheckBox>(root, "Notices").IsChecked == false && !w.MessageShown.IsVisible, "messages switched off from there");
            Click(Find<CheckBox>(root, "Notices"));
            Check(WaitFor(() => d.Said == "Messages will be shown here", 1000), "and on again, with an example");
        }

        // What else is said: a rule left on, the controller unplugged.
        static void Switches(Desk d)
        {
            var w = d.Window;
            w.SwitchProfile(w.Config.Profiles[0], null); Pump(100);
            d.Tap(Btn.L3);
            Check(WaitFor(() => d.Said == "Turbo Left stick press: on" || d.Said.StartsWith("Turbo") && d.Said.EndsWith(": on"), 1000), "a turbo left on: " + d.Said);
            d.Tap(Btn.L3);
            Check(WaitFor(() => d.Said.StartsWith("Turbo") && d.Said.EndsWith(": off"), 1000), "and off: " + d.Said);
            d.Tap(Btn.L3); Pump(60);
            d.Tap(Btn.View); Pump(300);
            Check(d.Said == "Profile “Two”", "another profile: only its name is said: " + d.Said);
            d.Tap(Btn.View); Pump(300);
            Check(d.Said == "Profile “Main”", "and back: " + d.Said);
            d.Pads.Present = false;
            Check(WaitFor(() => d.Said.EndsWith(": unplugged"), 4000), "the controller lost during the game: " + d.Said);
            d.Pads.Present = true;
            Check(WaitFor(() => d.Said.EndsWith(": plugged back in"), 4000), "and found again: " + d.Said);
        }

        static void InPlace()
        {
            var small = new System.Drawing.Rectangle(1920, 0, 2560, 1440);
            var tall = new System.Drawing.Rectangle(-1080, -200, 1080, 1920);
            foreach (var screen in new[] { small, tall })
                Check(new[] { 0, .5, 1 }.All(x => new[] { 0, .5, 1 }.All(y => screen.Contains(new OverLook { X = x, Y = y }.On(screen, 300, 60)))), "anywhere, it is whole on the screen " + screen);
            var look = new OverLook();
            look.MoveTo(small, 1920 + 700, 333, 300, 60);
            Check(look.On(small, 300, 60) == new System.Drawing.Rectangle(2620, 333, 300, 60), "it stays where it was dropped: " + look.On(small, 300, 60));
            look.MoveTo(small, 9000, -50, 300, 60);
            Check(look.X == 1 && look.Y == 0, "dropped outside: brought back to the edge");
            var odd = Config.Parse("{\"NoticeLook\":{\"X\":-3,\"Y\":7,\"Size\":9000,\"Opacity\":0,\"Accent\":\"red\"},\"PadLook\":null,\"PadCorner\":2}");
            Check(odd.NoticeLook.X == 0 && odd.NoticeLook.Y == 1 && odd.NoticeLook.Size == 300 && odd.NoticeLook.Opacity == 20 && odd.NoticeLook.Accent == "" && odd.PadLook.Size == 100, "damaged choices are put right");
            var kept = new Config { PadLook = new OverLook { X = .25, Y = .5, Size = 140, Opacity = 60, Accent = "#FF7AB6", Back = "#F3EADB" } };
            var read = Config.Parse(kept.ToText()).PadLook;
            Check(read.X == .25 && read.Y == .5 && read.Size == 140 && read.Opacity == 60 && read.Accent == "#FF7AB6" && read.Back == "#F3EADB", "saved and read again");
            double least = 21;
            foreach (var back in Palette.Backgrounds.Concat(new[] { "#000000", "#FFFFFF", "#808080", "#FF0000", "#00FF00" }))
                foreach (var accent in Palette.Accents.Concat(new[] { "#000080", "#FFFFFF", "#000000" }))
                {
                    var c = Palette.Paint("black", accent, "", accent, back);
                    Func<string, System.Windows.Media.Color> of = k => ((System.Windows.Media.SolidColorBrush)c[k]).Color;
                    least = Math.Min(least, Math.Min(Palette.Contrast(of("Text"), of("Surface")) / 4.5, Palette.Contrast(of("Accent"), of("Surface")) / 3));
                }
            Check(least >= 1, "any colour can be read on any background: " + least.ToString("0.00"));
        }

        // For real: another program is ended, and the guard puts things back.
        static void GuardAlone(string folder)
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);
            var exe = System.Windows.Forms.Application.ExecutablePath;
            var journal = HidHide.JournalIn(folder);
            foreach (bool killed in new[] { true, false })
            {
                File.WriteAllText(journal, "\r\n"); // nothing to undo: HidHide is not touched
                var tool = Process.Start(new ProcessStartInfo("ping.exe", "-n 60 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true });
                using (var start = Process.Start(new ProcessStartInfo(exe, Guard.First + " " + tool.Id + " \"" + folder + "\"") { UseShellExecute = false }))
                    Check(start.WaitForExit(10000), "the copy that starts the guard ends at once");
                Func<bool> guarded = () => { Mutex m; if (!Mutex.TryOpenExisting("MoreBetter-guard-" + tool.Id, out m)) return false; m.Dispose(); return true; };
                Check(WaitFor(guarded, 8000), "the guard waits");
                Thread.Sleep(300);
                Check(File.Exists(journal), "and does nothing while the tool runs");
                if (!killed) File.Delete(journal);
                tool.Kill();
                Check(WaitFor(() => !guarded(), 5000) && !File.Exists(journal), killed ? "tool killed: the real controller is given back" : "tool closed normally");
                Check(Guard.Acted(folder) == killed && !Guard.Acted(folder), killed ? "the next opening says it, once" : "nothing to say");
                tool.Dispose();
            }
        }

        static void Kept(string folder)
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, "config.json");
            var history = new History(Path.Combine(folder, "history"));
            var c = new Config();
            Action<DateTime> save = on => { history.Keep(file, c); c.Save(file); File.SetLastWriteTime(file, on); };
            save(DateTime.Now.AddDays(-20));
            Check(history.All().Count == 0, "nothing to keep the first time");
            c.Maximized = true; c.AskedOn = "today"; c.Current = 0;
            save(DateTime.Now.AddDays(-20));
            Check(history.All().Count == 0, "the place of the window is not worth a copy");
            for (int d = 19; d >= 1; d--)
                for (int n = 0; n < 2; n++) { c.Profile.Vibration = 10 * d + n; save(DateTime.Now.AddDays(-d).AddMinutes(n)); }
            var all = history.All();
            Check(all.Count == 12 && all.Select(x => x.On.Date).Distinct().Count() == 10, "the last ones, then one a day for ten days: " + all.Count);
            Check(Config.Load(all[0].File).Profile.Vibration == 10 && (DateTime.Now - all[0].On).TotalHours < 25, "the newest is the state before the last change: " + Config.Load(all[0].File).Profile.Vibration);
            c.Profile.Vibration = 77; save(DateTime.Now);
            int count = history.All().Count;
            c.Profile.Vibration = 78; save(DateTime.Now);
            c.Profile.Vibration = 79; save(DateTime.Now);
            Check(Config.Load(history.All()[0].File).Profile.Vibration == 77, "a new day: one copy, and not one for each change");
            File.WriteAllText(file, "nonsense");
            File.SetLastWriteTime(file, DateTime.Now.AddHours(1));
            save(DateTime.Now);
            Check(history.All().All(x => Config.Load(x.File).Profiles.Count == 1), "a damaged file is never kept");
            Check(MainWindow.DayOf(DateTime.Today.AddHours(9)).StartsWith("Today, ") && MainWindow.DayOf(DateTime.Today.AddHours(-3)).StartsWith("Yesterday, ") && MainWindow.DayOf(new DateTime(2026, 1, 5, 9, 0, 0)).StartsWith("Monday"), "dates written like people say them: " + MainWindow.DayOf(new DateTime(2026, 1, 5, 9, 0, 0)));
        }
    }
}
