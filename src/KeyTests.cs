using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace MoreBetter
{
    static partial class Tests
    {
        const int KeyW = 17, KeyA = 30, KeyS = 31, KeyD = 32, KeyE = 18, KeyQ = 16, KeySpace = 57, KeyShift = 42, KeyCaps = 58, KeyF8 = 66, KeyF9 = 67, KeyT = 20;

        // The keyboard and the mouse as a controller: the keys alone, then the whole tool.
        static void Keyboard(string folder)
        {
            KeyLogic();
            MouseLogic();
            KeyHooks();
            KeyWindow(folder);
        }

        static void KeyLogic()
        {
            double now = 0;
            int front = 7;
            var layout = new KeyLayout();
            var k = new KeyPad(() => now) { Front = () => front, Own = 1 };
            Func<Pad> step = () => { now += 5; return k.Step(layout); };
            Action<int> tap = key => { k.Key(key, true); k.Key(key, false); };

            Check(!k.Key(KeyF8, true) && !k.Key(KeyF8, false) && !k.On, "nothing starts while the tool is stopped");
            k.Armed = true;
            Check(!k.Key(KeyW, true) && step().LY == 0 && !k.Key(KeyW, false), "before the start key, the keys are those of Windows");
            Check(k.Key(KeyF8, true) && k.Key(KeyF8, true) && k.Key(KeyF8, false) && k.On && k.Live, "F8 starts, once even when it is held, and nobody else sees it");
            Check(k.Key(KeyW, true) && step().LY == 32767 && step().LX == 0, "W pushes the left stick up");
            k.Key(KeyD, true);
            var p = step();
            Check(p.LX == p.LY && Math.Abs(p.LX - 23169) < 5, "W and D: on the circle, " + p.LX);
            k.Key(KeyCaps, true);
            Check(Math.Abs(step().LX - 11584) < 5, "half as far with the key to walk");
            k.Key(KeyCaps, false);
            k.Key(KeyA, true);
            Check(step().LX == 0 && step().LY == 32767, "two opposite keys: nothing on that side");
            foreach (var key in new[] { KeyW, KeyA, KeyD }) k.Key(key, false);
            Check(step().SameAs(new Pad()), "everything let go: the stick is back");
            k.Key(KeySpace, true); k.Button(1, true); k.Button(2, true);
            Check(step().SameAs(With(Btn.A, Btn.RT, Btn.LT)), "Space, left click and right click: A, RT and LT");
            k.Key(KeySpace, false); k.Button(1, false); k.Button(2, false);
            Check(!k.Key(KeyT, true) && !k.Key(KeyT, false), "a key without a button goes on its way");

            k.Key(KeyNames.Alt, true);
            Check(!k.Key(KeyNames.Tab, true) && !k.Key(KeyNames.Tab, false) && step().Buttons == 0, "Alt + Tab still works");
            k.Key(KeyNames.Alt, false);
            Check(k.Key(KeyNames.Tab, true) && step().IsDown(Btn.View) && k.Key(KeyNames.Tab, false), "Tab alone is View");
            Check(!k.Key(KeyNames.Win, true) && !k.Key(KeyD, true) && !k.Key(KeyD, false) && !k.Key(KeyNames.Win, false), "so do the shortcuts of Windows");
            Check(k.Key(KeyShift, true) && step().IsDown(Btn.L3) && k.Key(KeyShift, false), "left Shift is L3");

            k.Turn(2);
            int notches = 0;
            bool was = false;
            for (int i = 0; i < 60; i++) { bool d = step().IsDown(Btn.LB); if (d && !was) notches++; was = d; }
            Check(notches == 2, "two notches of the wheel: two presses of LB");

            k.Key(KeyW, true);
            front = 8; k.Look();
            Check(!k.Live && k.On && step().SameAs(new Pad()) && k.Key(KeyW, true) && k.Key(KeyW, false) && !k.Key(KeyW, true) && !k.Key(KeyW, false), "another window in front: given back, the key held first");
            front = 7; k.Look();
            Check(k.Live && k.Key(KeyW, true) && step().LY > 0 && k.Key(KeyW, false), "back in the game: they play again");
            tap(KeyF8);
            Check(!k.On && !k.Key(KeyW, true) && !k.Key(KeyW, false), "F8 again gives them back");

            k.Key(KeyW, true);
            tap(KeyF8);
            Check(!k.Key(KeyW, true) && step().LY > 0 && !k.Key(KeyW, false) && step().LY == 0, "a key already held when it starts: Windows also sees it let go");
            k.Key(KeyS, true);
            tap(KeyF8);
            Check(k.Key(KeyS, true) && k.Key(KeyS, false) && !k.Key(KeyS, true) && !k.Key(KeyS, false), "and one held when it ends stays unseen until it is let go");

            tap(KeyF8);
            k.Key(KeyQ, true);
            step();
            layout = new KeyLayout();
            Check(step().IsDown(Btn.LB), "a key held while the profile changes stays held");
            layout = new KeyLayout { Map = new Dictionary<string, string> { { "K17", "LUp" } } };
            Check(step().SameAs(new Pad()) && k.Key(KeyQ, false), "or does nothing when the other profile has no use for it");
            layout = new KeyLayout();
            step();
            front = 9;
            tap(KeyF8);
            k.Look();
            Check(k.Live, "F8 in another game: it plays there");
            bool? told = null;
            k.Switched += on => told = on;
            k.Armed = false;
            Check(!k.On && told == false, "the tool stops: they are given back, and it is said");
            front = 1;
            Check(!k.Key(KeyF8, true) && !k.Key(KeyF8, false), "not in the window of the tool");
            k.Here = true;
            k.Key(KeySpace, true);
            Check(step().SameAs(new Pad()) && k.Now.IsDown(Btn.A), "on their page, the keys only light up");
            tap(KeyF8);
            Check(k.Live, "and F8 tries them for real");
            k.Here = false;
            Check(!k.On, "until the page is left");

            string heard = null;
            k.Wanted = id => heard = id;
            Check(k.Key(KeyF8, true) && heard == "K66" && !k.On && k.Key(KeyF8, false), "a key that is asked does nothing else");

            var l = new KeyLayout { Map = new Dictionary<string, string> { { "K17", "A" }, { "K9999", "B" }, { "M7", "B" }, { "Q", "X" }, { "K18", "LTFull" }, { "K19", "3" }, { "W+", "Slow" } }, Speed = 9000, Small = -4 };
            l.Repair();
            Check(l.Map.Count == 2 && l.Map["K17"] == "A" && l.Map["W+"] == "Slow" && l.Speed == 500 && l.Small == 0, "damaged settings are repaired");
            Check(new KeyLayout { Map = new Dictionary<string, string>(KeyLayout.Usual) }.With(x => x.Repair()).IsDefault(), "the usual keys are not written down");
            Check(KeyLayout.Usual.Concat(KeyLayout.Racing).All(m => { Btn b; return KeyNames.Knows(m.Key) && KeyPad.TryTarget(m.Value, out b); }), "the ready-made keys are all valid");
            var missing = Enumerable.Range(0, (int)Btn.Touchpad).Select(b => ((Btn)b).ToString()).Except(KeyLayout.Usual.Values).ToList();
            Check(missing.Count == 1 && missing[0] == "Guide", "every button has a key, except the one of the Xbox menu: " + string.Join(" ", missing));
        }

        static void MouseLogic()
        {
            double now = 0;
            var k = new KeyPad(() => now) { Front = () => 7, Own = 1, Armed = true };
            var layout = new KeyLayout { Small = 0 };
            k.Key(KeyF8, true); k.Key(KeyF8, false);
            k.Step(layout);

            // As a stick held at this place turns the view by its tilt times the time, what is sent must be what the hand did.
            Func<double, double, double, double[]> move = (every, speed, forMs) =>
            {
                double sum = 0, most = 0, least = 1, next = 0, end = now + forMs, stop = -1;
                for (double t0 = now; now < end + 200; now += .5)
                {
                    if (now < end && now >= t0 + next) { k.Move((int)Math.Round(speed * every), 0); next += every; }
                    double x = k.Step(layout).RX / 32767.0;
                    sum += x * .5;
                    if (now > t0 + forMs / 2 && now < end) { most = Math.Max(most, x); least = Math.Min(least, x); }
                    if (now >= end && stop < 0 && x == 0) stop = now - end;
                }
                return new[] { sum, least, most, stop };
            };
            foreach (var every in new[] { 1.0, 2, 8 })
            {
                var r = move(every, 2, 400);
                Check(Math.Abs(r[0] - 200) < 6, string.Format("a message every {0} ms: the view turns as far as the hand ({1:0} for 200)", every, r[0]));
                Check(r[1] > .35 && r[2] < .65, string.Format("and evenly ({0:0.00} to {1:0.00} for 0.50)", r[1], r[2]));
                Check(r[3] >= 0 && r[3] < 120, string.Format("it stops {0:0} ms after the hand", r[3]));
            }
            var fast = move(1, 20, 200);
            Check(fast[2] > .99 && fast[3] < 180, string.Format("too fast for a stick: pushed all the way, then it stops {0:0} ms later", fast[3]));
            layout = new KeyLayout { Small = 20, Invert = true, Speed = 200 };
            for (int i = 0; i < 100; i++) { now += 1; if (i % 10 == 0) k.Move(0, 1); k.Step(layout); }
            var p = k.Now;
            Check(p.RY > 32767 * .2 && p.RY < 32767 * .5 && p.RX == 0, "a small movement gets past the part that games ignore, and upside down when asked: " + p.RY * 100 / 32767 + "%");
            layout = layout.With(l => l.Aims = false);
            k.Step(layout);
            Check(!k.Aims, "a mouse that doesn't aim stays a mouse");
        }

        // The real thing, on a desktop where nobody types: it comes and goes, and gives the mouse back.
        static void KeyHooks()
        {
            var raw = new RawInput();
            var window = new System.Windows.Interop.HwndSource(new System.Windows.Interop.HwndSourceParameters("raw") { ParentWindow = new IntPtr(-3) });
            raw.Register(window.Handle);
            var k = new KeyPad { Front = () => 7, Own = 1, Armed = true };
            var clock = Stopwatch.StartNew();
            var ears = new KeyEars(k, raw);
            Check(ears.Failure == null, "Windows lets the tool hear the keyboard" + (ears.Failure != null ? ": " + ears.Failure.Message : " (" + clock.ElapsedMilliseconds + " ms)"));
            Check(!ears.HasMouse && raw.MouseTarget() == window.Handle, "the mouse is left alone");
            k.Key(KeyF8, true); k.Key(KeyF8, false);
            Check(WaitFor(() => ears.HasMouse && raw.MouseTarget() != window.Handle, 1000), "heard as soon as it plays");
            k.Key(KeyF8, true); k.Key(KeyF8, false);
            Check(WaitFor(() => !ears.HasMouse && raw.MouseTarget() == window.Handle, 1000), "given back at once");
            k.Key(KeyF8, true); k.Key(KeyF8, false);
            WaitFor(() => ears.HasMouse, 1000);
            clock.Restart();
            ears.Dispose();
            Check(!ears.HasMouse && raw.MouseTarget() == window.Handle && clock.ElapsedMilliseconds < 1000, "and also when it is closed while it plays");
            window.Dispose();
        }

        static void KeyWindow(string folder)
        {
            var d = SetDesk(folder);
            var pads = d.Pads; var w = d.Window; var root = d.Root;
            int own = Process.GetCurrentProcess().Id;
            Func<string> text = () => Find<TextBlock>(root, "StatusText").Text;
            Action<int> tap = key => { w.Keys.Key(key, true); Pump(40); w.Keys.Key(key, false); Pump(60); };
            Func<int, bool, Pad> hold = (key, down) => { w.Keys.Key(key, down); Pump(60); return d.Outs.Last(o => !o.Disposed).Last; };

            pads.Present = false;
            Check(WaitFor(() => w.SeatCount == 0), "no controller");
            Shoot(w, Path.Combine(folder, "1-no-controller.png"));
            Click(Find<Button>(root, "KeysHere"));
            Check(WaitFor(() => w.KeysOpen && w.SeatCount == 1), "one click: the keyboard takes the place of the controller, and its page opens");
            Check(w.ToastMessage == "" || w.ToastMessage.StartsWith("Keyboard and mouse ready"), "what comes next is said: " + w.ToastMessage);
            var page = w.KeyPage;
            Shoot(w, Path.Combine(folder, "2-keys.png"));
            Check(page.Map.ActionOf("A").StartsWith("Space / Enter") && page.Map.ActionOf("RS") == "Mouse" && page.Map.ActionOf("RT") == "Left click", "the keys are ready: " + page.Map.ActionOf("A") + ", " + page.Map.ActionOf("LS"));

            d.Front = own;
            w.Keys.Key(KeySpace, true);
            Pump(80);
            Check(page.Map.View.LightOf(Btn.A) == 1 && d.Outs.Count == 0, "a key pressed there lights up its button");
            w.Keys.Key(KeySpace, false);

            page.Map.LabelOf("B").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Check(page.Asking, "a click on a button asks for its key");
            Pump(50);
            Shoot(w, Path.Combine(folder, "3-asking.png"));
            w.Keys.Key(KeyE, true); w.Keys.Key(KeyE, false);
            Check(WaitFor(() => !page.Asking) && page.Map.ActionOf("B") == "E" && page.Map.ActionOf("RB") == "Wheel down", "E in place of the others: " + page.Map.ActionOf("B") + ", RB: " + page.Map.ActionOf("RB"));
            Check(w.ToastMessage == "E now presses B, and no longer RB", "and what it did before is said: " + w.ToastMessage);
            Shoot(w, Path.Combine(folder, "4-changed.png"));
            Click(Find<Button>(root, "ToastAction"));
            Check(page.Map.ActionOf("RB").Contains("E") && w.Config.Profile.Keys.IsDefault(), "one click undoes it");
            page.Map.LabelOf("LS").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            foreach (var key in new[] { 23, 36, 37, 38 }) { w.Keys.Key(key, true); w.Keys.Key(key, false); Pump(50); }
            Check(!page.Asking && page.Map.ActionOf("LS") == "I J K L", "the four ways of a stick, one after the other: " + page.Map.ActionOf("LS"));
            page.Map.LabelOf("X").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            w.Keys.Key(1, true); w.Keys.Key(1, false);
            Check(WaitFor(() => !page.Asking) && w.KeysOpen && page.Map.ActionOf("X").Contains("R"), "Esc changes its mind");
            page.Map.LabelOf("X").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            w.Keys.Key(KeyF8, true); w.Keys.Key(KeyF8, false);
            Pump(60);
            Check(page.Asking && !w.Keys.On, "the start key can't be a button");
            page.Cancel();
            Click(Find<RadioButton>(page.Root, "Racing"));
            Check(page.Map.ActionOf("RT").StartsWith(KeyNames.Name("K17")) && page.Map.ActionOf("LS") == KeyNames.Name("K30") + " " + KeyNames.Name("K32"), "ready-made keys for racing: " + page.Map.ActionOf("RT") + ", " + page.Map.ActionOf("LS"));
            Shoot(w, Path.Combine(folder, "5-racing.png"));
            Click(Find<RadioButton>(page.Root, "Usual"));
            Find<Slider>(page.Root, "Speed").Value = 150;
            Check(WaitFor(() => Config.Load(d.Path).Profiles[0].Keys.Speed == 150, 2000) && Config.Load(d.Path).Keys.On && Config.Load(d.Path).Profiles[0].Keys.Map == null, "the choices are kept in the profile");

            Click(Find<Button>(root, "StartButton"));
            Check(WaitFor(() => !w.Busy && d.Outs.Count == 1) && w.StatusSummary.StartsWith("Active"), "it starts without a controller: " + w.StatusSummary);
            Check(WaitFor(() => d.Said.EndsWith("F8: keyboard and mouse"), 1500), "the key is said over the game: " + d.Said);
            d.Front = 50;
            Pump(80);
            Check(hold(KeySpace, true).Buttons == 0, "nothing before F8");
            hold(KeySpace, false);
            tap(KeyF8);
            Check(WaitFor(() => d.Said.StartsWith("Keyboard and mouse: they are"), 1500) && w.Keys.Live, "F8 in the game: " + d.Said);
            Check(hold(KeySpace, true).IsDown(Btn.A) && !hold(KeySpace, false).IsDown(Btn.A), "the game gets the button");
            Check(hold(KeyW, true).LY == 32767 && hold(KeyW, false).LY == 0, "and the stick");
            w.Keys.Move(100, 0);
            Check(WaitFor(() => d.Outs[0].Last.RX > 6000, 300) | d.Outs[0].Presses(Btn.RRight) > 0, "and the mouse");
            Click(Find<Button>(page.Root, "Back"));
            Check(!w.KeysOpen && w.Keys.Live, "leaving the page changes nothing for the game");
            w.Keys.Key(KeyShift, true); Pump(30); w.Keys.Key(KeyShift, false); Pump(200);
            int turbo = d.Outs[0].Presses(Btn.L3);
            Pump(400);
            Check(d.Outs[0].Presses(Btn.L3) > turbo + 2, "the rules of the profile work with the keys too: L3 in turbo");
            tap(KeyShift);
            w.Keys.Key(KeyW, true);
            Pump(60);
            Shoot(w, Path.Combine(folder, "6-playing.png"));
            w.Keys.Key(KeyW, false);

            pads.Present = true;
            Check(WaitFor(() => w.SeatCount == 1 && w.ChosenSlot == 0), "a controller is plugged in: it joins the keyboard");
            Click(Find<Button>(root, "SkipReplug"));
            Check(d.Outs.Count == 1 && !d.Outs[0].Disposed, "the game keeps the same virtual controller");
            pads.Now = With(Btn.B);
            Check(WaitFor(() => d.Outs[0].Last.IsDown(Btn.B)) && hold(KeySpace, true).IsDown(Btn.B) && d.Outs[0].Last.IsDown(Btn.A), "both play as one");
            pads.Now = new Pad();
            hold(KeySpace, false);

            Click(Find<RadioButton>(root, "TabControllers"));
            Pump(300);
            Shoot(w, Path.Combine(folder, "7-tab.png"));
            w.Config.Keys.Apart = true;
            Check(WaitFor(() => d.Outs.Count == 2 && w.SeatCount == 2, 4000), "for another player: a second controller");
            Pump(500);
            Check(hold(KeySpace, true).IsDown(Btn.A) && !d.Outs[0].Last.IsDown(Btn.A), "that only the keyboard plays");
            hold(KeySpace, false);
            Shoot(w, Path.Combine(folder, "8-two-players.png"));
            w.Config.Keys.Apart = false;
            Check(WaitFor(() => d.Outs[1].Disposed && w.SeatCount == 1, 4000) && !d.Outs[0].Disposed, "and back together");
            Pump(500);
            w.Keys.Key(KeySpace, true);
            Check(WaitFor(() => d.Outs[0].Last.IsDown(Btn.A), 1000), "the keyboard plays with the first one again");
            w.Keys.Key(KeySpace, false);

            Click(Find<Button>(root, "SkipReplug"));
            Click(Find<CheckBox>(root, "UseKeys"));
            Pump(200);
            Check(!w.Keys.On && w.Config.Keys.On == false && w.StatusSummary.StartsWith("Active"), "switched off: only the controller is left: " + w.StatusSummary + ", " + w.Config.Keys.On);
            Click(Find<CheckBox>(root, "UseKeys"));
            pads.Present = false;
            Pump(2500);
            tap(KeyF8);
            Check(w.SeatCount == 1 && hold(KeySpace, true).IsDown(Btn.A), "the controller leaves in the middle of a game: the keyboard goes on");
            hold(KeySpace, false);
            pads.Present = true;
            Check(WaitFor(() => w.ChosenSlot == 0) && d.Outs.Count == 2, "and it comes back");
            w.StopAsync().Wait(1);
            Check(WaitFor(() => !w.Busy) && !w.Keys.On && !w.Keys.Key(KeySpace, true), "stopped: the keyboard is itself");
            w.Keys.Key(KeySpace, false);
            pads.Present = false;
            WaitFor(() => w.SeatCount == 1 && w.ChosenSlot == KeyPad.Slot);
            w.StartAsync().Wait(1);
            WaitFor(() => !w.Busy);
            Click(Find<CheckBox>(root, "UseKeys"));
            Check(WaitFor(() => !w.Busy && w.SeatCount == 0) && w.StatusSummary.StartsWith("Controller not found"), "switched off when it was alone: the tool stops");
            pads.Present = true;
            WaitFor(() => w.SeatCount == 1);

            w.SetMode(false).Wait(1);
            Pump(100);
            Click(Find<CheckBox>(root, "UseKeys"));
            w.StartAsync().Wait(1);
            WaitFor(() => !w.Busy && w.StatusSummary.Contains("simple"));
            tap(KeyF8);
            var last = d.Outs.Last();
            pads.Now = With(Btn.B);
            Check(hold(KeySpace, true).SameAs(With(Btn.A)), "simple mode: the game reads the controller itself, and gets the keys");
            pads.Now = new Pad();
            hold(KeySpace, false);
            last.Clear();
            w.Keys.Key(KeyShift, true); Pump(30); w.Keys.Key(KeyShift, false);
            Pump(500);
            Check(last.Presses(Btn.L3) > 3, "the rules too: " + last.Presses(Btn.L3) + " presses of L3");
            tap(KeyShift);

            w.OpenKeys();
            foreach (var language in new[] { "fr", "de", "pt" })
            {
                w.SetLanguage(language);
                Pump(200);
                Shoot(w, Path.Combine(folder, "9-" + language + ".png"));
            }
            w.SetLanguage("en");
            foreach (var name in new[] { "A", "LS", "RS" })
            {
                page.Map.LabelOf(name).RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Right) { RoutedEvent = UIElement.MouseRightButtonUpEvent });
                Pump(150);
                var items = System.Windows.PresentationSource.CurrentSources.Cast<PresentationSource>().Where(s => s.RootVisual != null).SelectMany(s => All<MenuItem>(s.RootVisual)).ToList();
                Check(items.Count > 1, name + ", right click: " + string.Join(", ", items.Select(i => ((TextBlock)i.Header).Text)));
                if (items.Count == 0) continue;
                if (name == "A") items.Last().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                var menu = ItemsControl.ItemsControlFromItemContainer(items[0]) as ContextMenu;
                if (menu != null) menu.IsOpen = false;
                Pump(200);
            }
            Check(page.Map.ActionOf("A") == KeyNames.Name("K57"), "one of its keys is taken away: " + page.Map.ActionOf("A"));
            w.StopAsync().Wait(1);
            WaitFor(() => !w.Busy);
            Click(Find<RadioButton>(root, "KindPlayStation"));
            Pump(200);
            Click(Find<Button>(page.Root, "Back"));
            w.OpenKeys();
            Pump(300);
            Shoot(w, Path.Combine(folder, "11-ps4.png"));
            Click(Find<RadioButton>(root, "KindXbox"));
            w.StartAsync().Wait(1);
            WaitFor(() => !w.Busy);
            w.Width = w.MinWidth; w.Height = w.MinHeight;
            Pump(300);
            Shoot(w, Path.Combine(folder, "10-small.png"));
            w.Quit();
            Check(!w.Keys.On, "closed: the keyboard is itself");
        }
    }
}
