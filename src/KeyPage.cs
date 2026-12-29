using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace MoreBetter
{
    // Which key is which button. Everything is ready: this page is for those who want something else.
    sealed class KeyPage
    {
        const Btn StartKey = (Btn)901;
        const string LeftStick = "LS", RightStick = "RS";
        static readonly Btn[] LeftWays = { Btn.LUp, Btn.LLeft, Btn.LDown, Btn.LRight }, RightWays = { Btn.RUp, Btn.RLeft, Btn.RDown, Btn.RRight };

        public readonly FrameworkElement Root = (FrameworkElement)Ui.Load("Keys.xaml");
        public event Action Closed;
        public event Action<KeyLayout> Changed;
        public event Action<string> StartChosen;
        public event Action<bool> Used, Parted;
        // A sentence, and what undoes it.
        public event Action<string, Action> Told;

        readonly KeyPad keys;
        readonly ButtonMap map;
        readonly CheckBox on;
        KeyLayout layout = new KeyLayout(), before;
        KeySetup setup = new KeySetup();
        // Asked one after the other. More: added to the keys it already has.
        readonly List<Btn> asked = new List<Btn>();
        bool more, filling, running;

        public KeyPage(KeyPad keys)
        {
            this.keys = keys;
            map = Get<ButtonMap>("Map");
            map.ForKeys = true;
            on = Get<CheckBox>("On");
            map.Picked += b => Ask(false, b);
            map.RearPicked += PickStick;
            map.MenuAsked += OpenMenu;
            Root.PreviewMouseDown += Pressed;
            Root.PreviewMouseWheel += Turned;
            // A key tried here must not press the button clicked last.
            Root.MouseUp += (s, e) => Keyboard.ClearFocus();
            Get<Button>("Back").Click += (s, e) => Closed();
            Get<Button>("Cancel").Click += (s, e) => Cancel();
            Get<Button>("Remove").Click += (s, e) => { var b = asked[0]; Cancel(); Clear(b); };
            Get<Button>("ChangeStart").Click += (s, e) => Ask(false, StartKey);
            Get<Button>("More").Click += (s, e) => OpenMore((Button)s);
            on.Click += (s, e) => Used(on.IsChecked == true);
            Get<RadioButton>("Usual").Click += (s, e) => TakeAll(KeyLayout.Usual);
            Get<RadioButton>("Racing").Click += (s, e) => TakeAll(KeyLayout.Racing);
            Slide("Speed", (l, v) => l.Speed = v);
            Slide("Small", (l, v) => l.Small = v);
        }

        T Get<T>(string name) where T : class
        {
            var x = Root.FindName(name) as T;
            if (x == null) throw new InvalidOperationException("Missing from Keys.xaml: " + name);
            return x;
        }

        void Slide(string name, Action<KeyLayout, int> set)
        {
            var slider = Get<Slider>(name);
            slider.ValueChanged += (s, e) => { if (!filling) Change(layout.With(l => set(l, (int)slider.Value))); };
        }

        internal bool Asking { get { return asked.Count > 0; } }
        internal ButtonMap Map { get { return map; } }

        public void Open(KeyLayout from, KeySetup now, PadShape shape, string name)
        {
            Cancel();
            layout = from;
            setup = now;
            map.SetLook(shape);
            Get<TextBlock>("Of").Text = name;
            Fill();
        }

        void Change(KeyLayout next)
        {
            layout = next;
            Changed(next);
            Fill();
        }

        void Fill()
        {
            filling = true;
            on.IsChecked = setup.On;
            Get<TextBlock>("OnText").Text = setup.On ? L.T("On") : L.T("Off");
            Get<Slider>("Speed").Value = layout.Speed;
            Get<Slider>("Small").Value = layout.Small;
            Get<TextBlock>("SpeedText").Text = L.T("{0}%", layout.Speed);
            Get<TextBlock>("SmallText").Text = L.T("{0}%", layout.Small);
            Get<Slider>("Speed").IsEnabled = Get<Slider>("Small").IsEnabled = layout.Aims;
            Get<RadioButton>("Usual").IsChecked = layout.Map == null;
            Get<RadioButton>("Racing").IsChecked = KeyLayout.Same(layout.Keys, KeyLayout.Racing);
            filling = false;
            map.Fill(TextOf, name => name == LeftStick ? TextOf(LeftWays) : RightText(), b => About(Labels.LongSent(b), TextOf(b)), name => name == LeftStick ? About(L.T("Left stick"), TextOf(LeftWays)) : About(L.T("Right stick"), RightText()));
            ShowOrder();
        }

        static string About(string name, string has) { return name + "\n" + (has == null ? "" : has + "\n") + L.T("Click to choose its key. Right-click for more."); }

        string TextOf(Btn b)
        {
            var name = NameOf(b);
            var all = layout.Keys.Where(m => m.Value == name).Select(m => KeyNames.Name(m.Key)).ToList();
            return all.Count == 0 ? null : string.Join(" / ", all);
        }

        // The first key of each way: W A S D.
        string TextOf(Btn[] ways)
        {
            var all = ways.Select(w => layout.Keys.Where(m => m.Value == w.ToString()).Select(m => KeyNames.Name(m.Key)).FirstOrDefault()).Where(x => x != null).ToList();
            return all.Count == 0 ? null : string.Join(" ", all);
        }

        string RightText()
        {
            var typed = TextOf(RightWays);
            return !layout.Aims ? typed : L.T("Mouse") + (typed == null ? "" : " / " + typed);
        }

        static string NameOf(Btn b) { return b == KeyPad.Slow ? "Slow" : b.ToString(); }
        static string Said(Btn b) { return b == KeyPad.Slow ? L.T("Walk slowly") : Labels.LongSent(b); }

        void ShowOrder()
        {
            string start = KeyNames.Name(setup.Start), order, why;
            bool playing = keys.On;
            if (Asking)
            {
                bool forStart = asked[0] == StartKey;
                order = forStart ? L.T("Press the key that starts and stops") : L.T("{0}: press a key or a mouse button", Said(asked[0]));
                why = forStart ? L.T("Choose one that your games don't use.") : asked.Count > 1 ? L.T("Then the other ways, one after the other.") : L.T("The wheel works too.");
            }
            else if (playing) { order = L.T("The keyboard and the mouse are a controller"); why = L.T("{0} gives them back.", start); }
            else
            {
                order = running ? L.T("In your game, press {0}", start) : L.T("Click Start, then press {0} in your game", start);
                why = L.T("The keyboard and the mouse become a controller, and {0} gives them back. To change a key, click its button below.", start);
            }
            Get<TextBlock>("Order").Text = order;
            Get<TextBlock>("Why").Text = why;
            Get<TextBlock>("Sign").Text = playing && !Asking ? "\uE7FC" : "\uE765";
            Get<TextBlock>("Sign").Foreground = Ui.Brush(Asking ? "Amber" : "Accent");
            Show("Cancel", Asking);
            Show("Remove", asked.Count == 1 && asked[0] != StartKey && TextOf(asked[0]) != null);
            Show("ChangeStart", !Asking);
        }

        void Show(string name, bool shown) { Get<FrameworkElement>(name).Visibility = shown ? Visibility.Visible : Visibility.Collapsed; }

        void Ask(bool adds, params Btn[] what)
        {
            Cancel();
            if (keys.On) keys.Stop();
            before = layout;
            more = adds;
            asked.AddRange(what);
            Wait();
        }

        void Wait()
        {
            keys.Wanted = id => Root.Dispatcher.BeginInvoke(new Action(() => Heard(id)));
            map.Mark(asked[0] == StartKey ? null : LeftWays.Contains(asked[0]) ? LeftStick : RightWays.Contains(asked[0]) ? RightStick : asked[0].ToString());
            ShowOrder();
        }

        void End()
        {
            asked.Clear();
            keys.Wanted = null;
            map.Mark(null);
            ShowOrder();
        }

        internal void Cancel()
        {
            if (!Asking) return;
            End();
            if (layout != before) Change(before);
        }

        void Pressed(object sender, MouseButtonEventArgs e)
        {
            if (!Asking || InStrip(e)) return;
            e.Handled = true;
            Heard("M" + ((int)e.ChangedButton == 0 ? 1 : e.ChangedButton == MouseButton.Right ? 2 : e.ChangedButton == MouseButton.Middle ? 3 : e.ChangedButton == MouseButton.XButton1 ? 4 : 5));
        }

        void Turned(object sender, MouseWheelEventArgs e)
        {
            if (!Asking || InStrip(e)) return;
            e.Handled = true;
            Heard(e.Delta > 0 ? "W+" : "W-");
        }

        // Its buttons still work with the mouse.
        bool InStrip(MouseEventArgs e)
        {
            var strip = Get<Border>("Strip");
            return new Rect(strip.RenderSize).Contains(e.GetPosition(strip));
        }

        internal void Heard(string id)
        {
            if (!Asking) return;
            var b = asked[0];
            if (id == KeyNames.Of(KeyNames.Escape) && b != Btn.Menu) { Cancel(); return; }
            if (b == StartKey)
            {
                if (id[0] != 'K') { Wait(); return; }
                End();
                StartChosen(id);
                Fill();
                return;
            }
            if (id == setup.Start) { Get<TextBlock>("Why").Text = L.T("{0} already starts and stops. Press another one.", KeyNames.Name(id)); keys.Wanted = x => Root.Dispatcher.BeginInvoke(new Action(() => Heard(x))); return; }
            var all = new Dictionary<string, string>(layout.Keys);
            string lost;
            Btn old;
            all.TryGetValue(id, out lost);
            if (!more) foreach (var k in all.Where(m => m.Value == NameOf(b)).Select(m => m.Key).ToList()) all.Remove(k);
            all.Remove(id);
            all[id] = NameOf(b);
            bool right = RightWays.Contains(b);
            var undo = before;
            asked.RemoveAt(0);
            Change(layout.With(all).With(l => l.Aims = l.Aims && !right));
            if (Asking) { Wait(); return; }
            End();
            if (lost != null && lost != NameOf(b) && KeyPad.TryTarget(lost, out old)) Told(L.T("{0} now presses {1}, and no longer {2}", KeyNames.Name(id), Said(b), Said(old)), () => Change(undo));
        }

        void TakeAll(Dictionary<string, string> all)
        {
            Cancel();
            var undo = layout;
            Change(layout.With(new Dictionary<string, string>(all)).With(l => l.Aims = true));
            if (undo.Map != null && !KeyLayout.Same(undo.Keys, KeyLayout.Racing)) Told(L.T("Ready-made keys in place of yours"), () => Change(undo));
        }

        void Clear(params Btn[] what)
        {
            var names = what.Select(NameOf).ToList();
            Change(layout.With(layout.Keys.Where(m => !names.Contains(m.Value)).ToDictionary(m => m.Key, m => m.Value)));
        }

        void Drop(string id) { Change(layout.With(layout.Keys.Where(m => m.Key != id).ToDictionary(m => m.Key, m => m.Value))); }

        void PickStick(string name)
        {
            if (Asking) return;
            if (name == LeftStick) Ask(false, LeftWays); else OpenMenu(name, map.LabelOf(name));
        }

        // The keys that a button has can also be taken away one by one.
        void OpenMenu(string name, UIElement near)
        {
            if (Asking) return;
            var menu = MainWindow.Menu(near);
            Btn b;
            if (name == LeftStick || name == RightStick)
            {
                var ways = name == LeftStick ? LeftWays : RightWays;
                if (name == RightStick) MainWindow.Add(menu, layout.Aims ? "\uE73E" : "", L.T("The mouse"), () => Change(layout.With(l => l.Aims = !l.Aims)));
                MainWindow.Add(menu, "\uE765", L.T("Four keys"), () => Ask(false, ways));
                if (TextOf(ways) != null) MainWindow.Add(menu, "\uE74D", L.T("Remove {0}", TextOf(ways)), () => Clear(ways));
            }
            else if (KeyPad.TryTarget(name, out b))
            {
                MainWindow.Add(menu, "\uE765", L.T("Another key"), () => Ask(false, b));
                if (TextOf(b) != null) MainWindow.Add(menu, "\uE710", L.T("One more key"), () => Ask(true, b));
                foreach (var key in layout.Keys.Where(m => m.Value == name).Select(m => m.Key).ToList()) { var id = key; MainWindow.Add(menu, "\uE74D", L.T("Remove {0}", KeyNames.Name(id)), () => Drop(id)); }
            }
            menu.IsOpen = true;
        }

        void OpenMore(Button near)
        {
            var menu = MainWindow.Menu(near);
            MainWindow.Add(menu, setup.Apart ? "\uE73E" : "", L.T("As another player, next to your controller"), () => { Parted(!setup.Apart); Fill(); });
            MainWindow.Add(menu, layout.Invert ? "\uE73E" : "", L.T("Turn the mouse upside down"), () => Change(layout.With(l => l.Invert = !l.Invert)));
            var walk = TextOf(KeyPad.Slow);
            MainWindow.Add(menu, "", walk == null ? L.T("Choose the key to walk slowly") : L.T("Walk slowly: {0}", walk), () => Ask(false, KeyPad.Slow));
            menu.IsOpen = true;
        }

        // Lit in white while a key is only tried, in green when the controller sends it.
        public void Tick(double now, Pad pad, bool runs)
        {
            bool sends = keys.Live;
            var held = pad.Held();
            var sticks = new List<string>();
            if (pad.LX != 0 || pad.LY != 0) sticks.Add(LeftStick);
            if (pad.RX != 0 || pad.RY != 0) sticks.Add(RightStick);
            map.Show(true, sends ? new Pad() : pad, sends ? (ICollection<Btn>)held : new List<Btn>(), sends ? pad : (Pad?)null, now, sticks);
            if (sends != wasPlaying || runs != running) { wasPlaying = sends; running = runs; ShowOrder(); }
        }
        bool wasPlaying;
    }

    public partial class MainWindow
    {
        readonly KeyPad keys = new KeyPad();
        KeyPage keyPage;
        ContentControl keysHost;
        CheckBox useKeys;
        IDisposable keyEars;
        bool leavingKeys;

        internal KeyPad Keys { get { return keys; } }
        internal KeyPage KeyPage { get { return keyPage; } }
        internal bool KeysOpen { get { return keysHost != null && keysHost.Visibility == Visibility.Visible; } }

        // The controller that the keyboard and the mouse play with, or their own place.
        Seat TypedSeat
        {
            get
            {
                if (!config.Keys.On) return null;
                return seats.FirstOrDefault(s => s.Pad.IsKeys) ?? (config.Keys.Apart ? null : seats.FirstOrDefault(s => s.Host != null && s.Slot >= 0) ?? seats.FirstOrDefault(s => s.Host != null) ?? seats.FirstOrDefault(s => !s.Gone && !s.Setup.Off));
            }
        }

        Profile KeysProfile { get { var s = TypedSeat; return s != null ? ProfileOf(s) : config.Profile; } }

        void BuildKeys()
        {
            keys.Own = Own;
            keys.Front = services.FrontProcess;
            keys.Start = config.Keys.Start;
            keys.Switched += on => Dispatcher.BeginInvoke(new Action(() => KeysSwitched(on)));
            keyPage = new KeyPage(keys);
            keysHost = Get<ContentControl>("KeysHost");
            keysHost.Content = keyPage.Root;
            keyPage.Closed += LeaveKeys;
            keyPage.Changed += next => { KeysProfile.Keys = next; Tuned(); };
            keyPage.StartChosen += id => { config.Keys.Start = keys.Start = id; SaveConfig(); ShowKeys(); };
            keyPage.Used += on => { var ignored = UseKeys(on); };
            keyPage.Parted += apart => { config.Keys.Apart = apart; SaveConfig(); nextSlow = 0; };
            keyPage.Told += (text, undo) => Toast(text, L.T("Cancel"), undo);
            useKeys = Option("UseKeys", on => { var ignored = UseKeys(on); });
            Get<Button>("OpenKeys").Click += (s, e) => OpenKeys();
            Get<Button>("KeysHere").Click += async (s, e) => { await UseKeys(true); OpenKeys(); };
            ShowKeys();
        }

        void ShowKeys()
        {
            useKeys.IsChecked = config.Keys.On;
            Get<TextBlock>("KeysHelp").Text = L.T("In your game, {0} turns them into a controller, and gives them back. The keys are ready to use.", KeyNames.Name(config.Keys.Start));
        }

        internal async Task UseKeys(bool on)
        {
            if (config.Keys.On == on) return;
            config.Keys.On = on;
            SaveConfig();
            ShowKeys();
            if (!on)
            {
                keys.Stop();
                if (state == RunState.Running && Hosts.Count() == 1 && seats.Any(s => s.Pad.IsKeys && s.Host != null)) await StopAsync();
            }
            nextSlow = 0;
            Look();
            HearKeys();
            if (KeysOpen) FillKeys();
            if (on && state == RunState.Stopped) Toast(L.T("Keyboard and mouse ready. Click Start, then press {0} in your game.", KeyNames.Name(config.Keys.Start)), L.T("Start"), ToggleRun);
            else if (on && !KeysOpen) Toast(L.T("In your game, press {0}: the keyboard and the mouse become a controller.", KeyNames.Name(config.Keys.Start)));
            UpdateStatus();
        }

        void FillKeys()
        {
            var s = TypedSeat;
            var kind = (s != null ? s.Setup : new PadSetup { PlayStation = config.PlayStation, DualSense = config.DualSense }).Kind();
            keyPage.Open(KeysProfile.Keys, config.Keys, kind == PadKind.Xbox ? PadShape.Xbox : PadShape.PlayStation, L.T("Profile “{0}”", KeysProfile.Name));
        }

        internal void OpenKeys()
        {
            if (EditorOpen || KeysOpen) return;
            LeaveGuides();
            LeaveTest();
            LeaveDoctor();
            LeaveLibrary();
            StopLearning();
            HideToast();
            keysHost.Visibility = Visibility.Visible;
            pagesBox.Visibility = side.Visibility = Visibility.Collapsed;
            FillKeys();
            HearKeys();
            Motion.Enter(keysHost, 28, 0);
        }

        void LeaveKeys()
        {
            if (!KeysOpen) return;
            keyPage.Cancel();
            keysHost.Visibility = Visibility.Collapsed;
            pagesBox.Visibility = Visibility.Visible;
            ShowPage(false);
            HearKeys();
            Motion.Enter(pagesBox, -28, 0);
            if (side.Visibility == Visibility.Visible) Motion.Enter(side, -28, 0);
        }

        // Windows is only listened to while it is of use.
        void HearKeys()
        {
            bool plays = config.Keys.On && state == RunState.Running;
            keys.Here = KeysOpen && (IsActive || services.Alone);
            keys.Armed = plays;
            if ((plays || KeysOpen) == (keyEars != null)) return;
            if (keyEars != null) { var old = keyEars; keyEars = null; old.Dispose(); return; }
            keyEars = services.NewKeyEars(keys, raw);
            var heard = keyEars as KeyEars;
            if (heard != null && heard.Failure != null) Toast(L.T("The keyboard can't be used as a controller: {0}", heard.Failure.Message), isProblem: true);
        }

        void KeysSwitched(bool on)
        {
            var key = KeyNames.Name(config.Keys.Start);
            Over(on ? L.T("Keyboard and mouse: they are a controller. {0} gives them back", key) : L.T("Keyboard and mouse given back"), on ? SignPad : SignKeys, null, false);
            UpdateStatus();
        }

        // In place of a controller that is not there, or next to it for another player.
        bool KeysSit(List<PadInfo> list)
        {
            return config.Keys.On && (config.Keys.Apart || list.All(p => config.Pads.Any(x => x.Id == p.Model && x.Off)) && seats.All(s => s.Host == null || s.Pad.IsKeys));
        }

        // The keyboard no longer has a place of its own. Its virtual controller goes away, unless a real one takes it over in Welcome.
        async void SettleKeys(List<PadInfo> list)
        {
            var mine = seats.FirstOrDefault(s => s.Pad.IsKeys && s.Host != null);
            if (mine == null || leavingKeys || state != RunState.Running || KeysSit(list) || Hosts.Count() == 1) return;
            leavingKeys = true;
            await Leave(mine);
            leavingKeys = false;
        }

        void FollowKeys()
        {
            var typed = TypedSeat;
            foreach (var s in seats.Where(s => s.Host != null)) s.Host.Typing = s == typed ? keys : null;
            HearKeys();
        }

        void TickKeys(double now)
        {
            var typed = TypedSeat;
            keyPage.Tick(now, typed != null && typed.Host != null ? keys.Now : Tried(), state == RunState.Running && config.Keys.On);
        }

        // Without a controller for the games, the page alone reads the keys.
        Pad Tried() { keys.Step(KeysProfile.Keys); return keys.Now; }
    }
}
