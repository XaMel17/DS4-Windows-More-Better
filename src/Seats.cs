using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace MoreBetter
{
    // What is remembered of one model of controller.
    public class PadSetup
    {
        public string Id = "", Profile = "";
        public bool Off, PlayStation, DualSense;
        public PadKind Kind() { return !PlayStation ? PadKind.Xbox : DualSense ? PadKind.DualSense : PadKind.PlayStation; }
        // Rear buttons recognised by the user: L4 => KEY:97.
        public Dictionary<string, string> Rear = new Dictionary<string, string>();
        // Whether the user felt the motors of its triggers, empty when it was never tried. See Motors.cs.
        public string Triggers = "";
        // The user was told that the tool guessed its buttons.
        public bool GuessTold;
    }

    // A controller plugged in, and the engine that makes the one seen by games.
    class Seat
    {
        public PadInfo Pad;
        public PadSetup Setup;
        public Host Host;
        public int Port;
        public bool Gone, Refused;
        // Unplugged since it was hidden, so no program still has it open.
        public bool Replugged;
        // HidHide is being asked about it.
        public bool Checking;
        // One of two Joy-Con came or left. Windows may not have known it when the other one was hidden from games.
        public bool HalfChanged, HalfSeen;
        public int SeenReconnections;
        public int Battery = -1;
        public bool Charging, LowTold;
        public double GoneAt, NextTurnOff;
        public bool LossTold;
        // Sent away with the button of the tool: not a surprise.
        public double SentAway = double.MinValue;
        public string Feel = "";
        public readonly HashSet<string> Heard = new HashSet<string>();
        public PadIcon Icon;
        // Reads the buttons that only this tool knows.
        public IEars Ears;
        public string EarsKey = "";
        // Which one of its model it is, for each stick, and the corrections of the sticks. See StickWear.
        public string[] Units = { "", "" };
        public string UnitsKey;
        public int UnitTries;
        public StickWear[] Wear = new StickWear[2];
        // What its gyroscope gets wrong, or null.
        public Calibration Tuned;
        public bool DriftTold;
        public IMotors Motors;
        public int Slot { get { return Host != null ? Host.Slot : Gone ? -1 : Pad.Slot; } }
    }

    public partial class MainWindow
    {
        const int SettleMs = 1500, TakeOverMs = 1200, FirstEars = -100;
        readonly List<Seat> seats = new List<Seat>();
        Seat chosen;
        bool joining;
        StackPanel padTabs, padRows;
        string shownPads = "", keep = "";

        Host host { get { return chosen != null ? chosen.Host : null; } }
        IEnumerable<Host> Hosts { get { return seats.Where(s => s.Host != null).Select(s => s.Host); } }
        int battery { get { return chosen != null ? chosen.Battery : -1; } }
        bool charging { get { return chosen != null && chosen.Charging; } }
        bool Several { get { return seats.Count > 1; } }
        internal int SeatCount { get { return seats.Count; } }
        internal int ChosenSlot { get { return Slot; } }

        Profile ProfileOf(Seat s) { return s == chosen ? config.Profile : config.Profiles.FirstOrDefault(p => p.Name == s.Setup.Profile) ?? config.Profile; }
        string NameOf(Seat s)
        {
            var twins = seats.Where(o => o.Pad.Name == s.Pad.Name).ToList();
            return s.Pad.Name + (twins.Count > 1 ? " " + (twins.IndexOf(s) + 1) : "");
        }
        // Said in front of a message when there are several controllers.
        string Of(Seat s, string text) { return Several ? NameOf(s) + ": " + text : text; }

        // A controller still without its name keeps nothing.
        PadSetup SetupOf(PadInfo pad)
        {
            var found = config.Pads.FirstOrDefault(p => p.Id == pad.Model);
            if (found != null) return found;
            var setup = new PadSetup { Id = pad.IsVague ? "" : pad.Model, Profile = config.Profile.Name, PlayStation = config.PlayStation, DualSense = config.DualSense, Off = pad.IsGeneric && pad.Guessed && pad.IsJoystick };
            if (!pad.IsVague) config.Pads.Add(setup);
            return setup;
        }

        void Use(Seat s, PadSetup setup)
        {
            s.Setup = setup;
            var h = s.Host;
            if (s == chosen) Open(s);
            else if (h != null) h.SetProfile(ProfileOf(s), config.Profiles, RearOf(s));
        }

        // Every 400 ms: who is there, who left, who came back in another mode.
        void Look()
        {
            double now = clock.Elapsed.TotalMilliseconds;
            var list = Pads.Sort(pads.Real(pads.List())).ToList();
            FollowSearch(list, now);
            SettleKeys(list);
            if (KeysSit(list)) list.Add(new PadInfo { Slot = KeyPad.Slot });
            foreach (var s in seats)
            {
                var me = s;
                PadInfo found;
                if (s.Host != null)
                {
                    if (s.Host.Slot >= 0 && (s.Host.Current.IsVague || s.Host.Current.IsJoyCon || s.Host.Current.Devices.Length == 0)) s.Host.Recognise(list);
                    found = s.Host.Slot >= 0 ? s.Host.Current : null;
                }
                else
                {
                    var free = list.Where(p => seats.All(o => o == me || o.Slot != p.Slot)).ToList();
                    found = free.FirstOrDefault(p => p.Slot == me.Pad.Slot && (p.SameModel(me.Pad) || me.Pad.IsVague || p.IsVague)) ?? free.FirstOrDefault(p => p.SameModel(me.Pad));
                }
                if (found == null) { if (!s.Gone) { s.Gone = true; s.GoneAt = now; } continue; }
                if (s.Gone) nextBattery = 0;
                s.Gone = false;
                s.HalfChanged |= found.Pid != s.Pad.Pid && found.IsJoyCon;
                s.Pad = found;
                if (!found.IsVague && s.Setup.Id != found.Model) Use(s, SetupOf(found));
            }
            foreach (var s in seats.Where(s => s.Gone && s.Host == null).ToList()) { Listen(s); seats.Remove(s); }
            foreach (var pad in list.Where(p => seats.All(s => s.Slot != p.Slot))) Welcome(pad, now);
            if (state == RunState.Running) foreach (var s in seats.Where(s => s.Host == null && !s.Gone && !s.Setup.Off && !s.Refused && !joining).Take(1).ToList()) Join(s);
            if (chosen != null && !seats.Contains(chosen) && chosen.Setup.Id.Length > 0) keep = chosen.Setup.Id;
            if (chosen == null || !seats.Contains(chosen)) Choose(seats.FirstOrDefault(IsWanted) ?? seats.FirstOrDefault(), false);
            else if (!IsWanted(chosen) && !EditorOpen) { var wanted = seats.FirstOrDefault(IsWanted); if (wanted != null) Choose(wanted, false); }
            foreach (var s in seats) { Listen(s); Mend(s); }
            ShowDrift();
            FollowKeys();
            FollowSound();
            FollowMotors();
            FollowHomeKeys();
            TellGuess();
            Gather();
            raw.Follow(seats.Where(s => s.Slot >= 0 && !s.Pad.IsUnseen).Select(s => s.Pad).ToArray());
            var moving = GyroSeat;
            pads.GyroSlot = Several && moving != null ? moving.Slot : -1;
            ShowPads();
        }

        Task closing = Task.FromResult(0);
        void Close(IEars e) { if (e == null) return; var before = closing; closing = Task.Run(() => { before.Wait(); e.Dispose(); }); }

        // Extra buttons found by Detect that Windows doesn't show as keys.
        void Listen(Seat s)
        {
            var bits = s.Slot < 0 || finder != null && s == chosen ? new List<BitSignal>() : Taught(s).Values.Select(BitSignal.Read).Where(b => b != null).ToList();
            bool twin = seats.Any(o => o != s && o.Pad.Id == s.Pad.Id);
            var unit = raw.UnitOf(s.Slot);
            if (twin && unit == null) bits.Clear(); // nothing says yet which one it is
            var key = bits.Count == 0 ? "" : s.Slot + " " + s.Pad.Id + " " + unit + " " + string.Join(" ", bits);
            if (key == s.EarsKey) return;
            if (key.Length > 0 && !closing.IsCompleted) return;
            Close(s.Ears);
            s.Ears = null;
            s.EarsKey = key;
            int from = FirstEars - s.Port;
            raw.Hold(from, new string[0], s.Slot);
            if (key.Length == 0) return;
            var held = new HashSet<string>();
            var ears = s.Ears = services.NewEars(s.Pad, unit, bits.Select(b => b.Side).Distinct().ToList());
            ears.Heard += (side, report) =>
            {
                lock (held)
                {
                    bool changed = false;
                    foreach (var b in bits) if (b.Report == report[0] && b.Side == side) changed |= b.IsDown(report) ? held.Add(b.ToString()) : held.Remove(b.ToString());
                    if (changed && s.Ears == ears) raw.Hold(from, held.ToList(), s.Slot);
                }
            };
            ears.Start();
        }

        // The last one chosen by hand.
        bool IsWanted(Seat s) { var id = config.Controller.Length > 0 ? config.Controller : keep; return id.Length > 0 && (s.Setup.Id == id || s.Pad.Id == id); }

        // The gyroscope outside XInput comes from one GameSir controller at a time.
        Seat GyroSeat { get { return seats.FirstOrDefault(s => s.Slot >= 0 && DirectGyro.Fits(s.Pad)) ?? seats.FirstOrDefault(s => s.Slot >= 0 && s.Pad.IsGameSir && !s.Pad.IsGeneric); } }

        void Welcome(PadInfo pad, double now)
        {
            var alone = pad.IsKeys || config.Keys.Apart ? null : seats.FirstOrDefault(s => s.Host != null && s.Slot == KeyPad.Slot);
            if (alone != null)
            {
                // The keyboard and the mouse stay with it, and the game keeps the same virtual controller.
                var mine = SetupOf(pad);
                if (!mine.Off && alone.Host.Change(pad)) { alone.Pad = pad; alone.SeenReconnections = -1; Use(alone, mine); return; }
            }
            var empty = pad.IsKeys ? new List<Seat>() : seats.Where(s => s.Host != null && s.Gone).ToList();
            // Its own engine takes it back by itself.
            if (empty.Any(s => s.Pad.SameModel(pad) || pad.IsVague && now - s.GoneAt < SettleMs + 10000)) return;
            var setup = SetupOf(pad);
            var seat = setup.Off ? null : empty.FirstOrDefault(s => now - s.GoneAt > TakeOverMs);
            if (seat == null && empty.Count > 0 && !setup.Off) return;
            // Another controller in place of the one that left: the game keeps the same virtual one.
            if (seat != null && seat.Host.Take(pad))
            {
                seat.Pad = pad;
                seat.Gone = false;
                seat.SeenReconnections = -1;
                Use(seat, setup);
                return;
            }
            if (seat != null) return;
            int port = 0;
            while (seats.Any(s => s.Port == port)) port++;
            nextBattery = 0;
            seats.Add(new Seat { Pad = pad, Setup = setup, Port = port });
        }

        internal void ChooseSlot(int slot) { var s = seats.FirstOrDefault(x => x.Slot == slot); if (s != null) Choose(s, true); }

        void Choose(Seat s, bool byHand)
        {
            if (byHand && s.Setup.Id.Length > 0) config.Controller = s.Setup.Id;
            if (s == chosen) return;
            if (EditorOpen) editor.Leave();
            if (DriftOpen) { if (byHand) LeaveDrift(); else DriftLost(); }
            if (CalibrationOpen) { if (byHand) LeaveCalibration(); else CalibrationLost(); }
            LeaveTest();
            LeaveTeach();
            StopLearning();
            chosen = s;
            if (s != null) Open(s);
            if (byHand) { SaveConfig(); ShowPads(); if (MapShown) Motion.Enter(map, 0, 10); else Motion.Cascade(ruleList); }
        }

        void Open(Seat s)
        {
            int i = config.Profiles.FindIndex(p => p.Name == s.Setup.Profile);
            if (i >= 0) config.Current = i; else s.Setup.Profile = config.Profile.Name;
            Labels.Seen = LeadOf(s).Setup.Kind();
            wantsPs5 = false;
            shownLight = null;
            if (!Hold(s.Slot >= 0 ? s.Pad : null)) { OpenProfile(); ShowMode(); }
            var h = s.Host;
            if (h != null) h.SetProfile(config.Profile, config.Profiles, RearOf(s));
            UpdateStatus();
        }

        // The virtual controllers made before are found first, so that this one can't be taken for one of them.
        Host Make(PadInfo pad, Profile profile, List<Profile> all, PadKind kind, int port, bool addOnly, List<Host> before, Host into = null)
        {
            for (int waited = 0; waited < SettleMs && before.Any(h => !h.Settled && h.Failure == null); waited += 10) Thread.Sleep(10);
            Host made = null;
            made = new Host(profile, pads, () => { var h = made; return raw.DownAt(h == null ? pad.Slot : h.Slot); }, () => into != null ? new Joint(into) : services.NewPad(kind), addOnly, services.NewHands(), all, pad, port);
            return made;
        }

        void Seated(Seat s, Host made)
        {
            s.Host = made;
            s.SeenReconnections = 0;
            made.Asked += r => Dispatcher.BeginInvoke(new Action(() => Do(s, r)));
            made.Adjusted += (r, n) => Dispatcher.BeginInvoke(new Action(() => RecoilAdjusted(r, n)));
            made.Turned += (r, n) => Dispatcher.BeginInvoke(new Action(() => TurnWheel(made, r, n)));
            made.Server = server;
            made.Wear = s.Wear;
            made.Tuned = s.Tuned;
            made.Sound = sound;
            if (s == TypedSeat) made.Typing = keys;
            made.SetProfile(ProfileOf(s), config.Profiles, RearOf(s));
        }

        // One more controller while the tool is running.
        async void Join(Seat s)
        {
            joining = true;
            bool hide = wantHidden, covered = false;
            var pad = s.Pad;
            var profile = ProfileOf(s);
            var all = config.Profiles.ToList();
            var kind = s.Setup.Kind();
            var before = Hosts.ToList();
            var into = LeadOf(s).Host;
            Host made = null;
            Exception error = null;
            try
            {
                made = await Task.Run(() =>
                {
                    if (hide) lock (hidGate)
                    {
                        if (!wantHidden) return null;
                        covered = pad.IsUnseen || hidHide.CoversConnected(pad) == true;
                        if (!covered && HideAll(new List<PadInfo> { pad }).Count > 0) throw new InvalidOperationException(NotSeen(new[] { pad }));
                    }
                    return Make(pad, profile, all, kind, s.Port, !hide, before, into);
                });
            }
            catch (Exception e) { error = e; }
            joining = false;
            if (made != null && (state != RunState.Running || !seats.Contains(s) || s.Setup.Off)) { await Task.Run((Action)made.Dispose); made = null; }
            if (error != null) { s.Refused = true; Toast(error.Message, isProblem: true); }
            if (made == null) return;
            s.Replugged = covered;
            Seated(s, made);
            ShowPads();
            UpdateStatus();
        }

        async Task Leave(Seat s)
        {
            var h = s.Host;
            s.Host = null;
            FollowMotors();
            if (h == null) return;
            if (wheelOf == h) HideWheel();
            await Task.Run((Action)h.Dispose);
            if (server != null) server.Leave(s.Port);
        }

        // Left alone by the tool: games see it as it is.
        internal async Task SetUsed(int slot, bool used)
        {
            var s = seats.FirstOrDefault(x => x.Slot == slot);
            if (s == null || s.Setup.Off != used) return;
            s.Setup.Off = !used;
            s.Refused = false;
            SaveConfig();
            if (state == RunState.Running)
            {
                if (!used && Hosts.Count() == 1) await StopAsync();
                else if (!used)
                {
                    var others = seats.Where(x => x != s && x.Host != null).Select(x => x.Pad).ToArray();
                    await Leave(s);
                    try { if (wantHidden && !s.Pad.IsUnseen) await Task.Run(() => { lock (hidGate) hidHide.Show(s.Pad, others); }); }
                    catch (Exception e) { Toast(L.T("The real controller could not be shown again: {0}", e.Message), isProblem: true); }
                }
            }
            nextSlow = 0;
            shownPads = "";
            ShowPads();
            UpdateStatus();
        }

        void BuildPads()
        {
            padTabs = Get<StackPanel>("PadTabs");
            padRows = Get<StackPanel>("PadRows");
            Get<Button>("LeaveHere").Click += async (o, e) => { if (chosen != null) await SendAway(chosen); };
        }

        // The strip under the title, and the list of the Options page.
        void ShowPads()
        {
            var now = string.Join("|", seats.Select(s => s.Slot + NameOf(s) + s.Setup.Profile + s.Setup.Off + s.Battery + s.Charging + (s.Host != null) + s.Gone + s.Pad.Wireless + s.Pad.Guessed)) + "/" + seats.IndexOf(chosen) + L.Language + config.Keys.On + AsOne + string.Join("", seats.Select(s => seats.IndexOf(LeadOf(s)))) + config.Theme + config.Accent + Busy;
            if (now == shownPads) return;
            shownPads = now;
            Get<FrameworkElement>("PadStrip").Visibility = Several ? Visibility.Visible : Visibility.Collapsed;
            padTabs.Children.Clear();
            padRows.Children.Clear();
            foreach (var seat in seats)
            {
                var s = seat;
                s.Icon = new PadIcon { Kind = PadIcon.KindOf(s.Pad), Margin = new Thickness(0, 0, 9, 0) };
                var line = new StackPanel { Orientation = Orientation.Horizontal };
                line.Children.Add(s.Icon);
                line.Children.Add(new TextBlock { Text = NameOf(s), VerticalAlignment = VerticalAlignment.Center });
                line.Children.Add(new TextBlock { Text = s.Gone ? L.T("unplugged") : s.Setup.Off ? L.T("not used") : s.Setup.Profile, Style = Ui.Res<Style>("Help"), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 130, Margin = new Thickness(9, 1, 0, 0) });
                var tab = new RadioButton { Style = Ui.Res<Style>("Segment"), GroupName = "Pad", Padding = new Thickness(14, 7, 14, 7), Content = line, IsChecked = s == chosen, Tag = null };
                AutomationProperties.SetName(tab, NameOf(s));
                tab.Click += (o, e) => { Choose(s, true); shownPads = ""; ShowPads(); };
                padTabs.Children.Add(tab);
                if (!s.Pad.IsKeys) padRows.Children.Add(PadRow(s));
            }
            Get<FrameworkElement>("NoneHere").Visibility = seats.All(s => s.Gone || s.Pad.IsKeys) ? Visibility.Visible : Visibility.Collapsed;
            Get<FrameworkElement>("KeysHere").Visibility = config.Keys.On ? Visibility.Collapsed : Visibility.Visible;
            if (seats.Any(s => s.Pad.IsJoyCon)) Get<FrameworkElement>("JoyConsApart").Visibility = Visibility.Visible;
            Get<FrameworkElement>("NoPad").Visibility = seats.All(s => s.Pad.IsKeys) ? Visibility.Visible : Visibility.Collapsed;
            // One virtual controller for each real one, or one for all of them.
            int places = seats.Count(s => s.Pad.UsesSlot);
            Get<FrameworkElement>("PadPlaces").Visibility = places > 1 && places + (AsOne ? 1 : places) >= 4 ? Visibility.Visible : Visibility.Collapsed;
            ShowTogether();
        }

        FrameworkElement PadRow(Seat s)
        {
            var used = new CheckBox { Style = Ui.Res<Style>("Switch"), Padding = new Thickness(0, 8, 12, 8), IsChecked = !s.Setup.Off, IsEnabled = !Busy, ToolTip = L.T("Off: the tool leaves this controller alone.") };
            AutomationProperties.SetName(used, L.T("Use {0}", NameOf(s)));
            var texts = new StackPanel();
            var name = new StackPanel { Orientation = Orientation.Horizontal };
            name.Children.Add(new PadIcon { Kind = PadIcon.KindOf(s.Pad), Fill = Ui.Brush(s.Gone ? "Red" : s.Setup.Off ? "Muted" : "Text"), Margin = new Thickness(0, 0, 9, 0) });
            name.Children.Add(new TextBlock { Text = NameOf(s) });
            texts.Children.Add(name);
            var about = new List<string> { s.Gone ? L.T("unplugged") : s.Pad.IsPhone ? "Wi-Fi" : s.Pad.Wireless ? "Bluetooth" : "USB" };
            if (s.Battery >= 0) about.Add(L.T("battery {0}%", s.Battery));
            if (s.Pad.IsGeneric && s.Pad.Guessed) about.Add(L.T("buttons guessed"));
            about.Add(s.Setup.Off ? L.T("left alone") : L.T("profile “{0}”", s.Setup.Profile));
            var lead = LeadOf(s);
            if (lead != s) about.Add(L.T("plays with {0}", NameOf(lead)));
            else if (!s.Setup.Off) about.Add(L.T("games see {0}", Labels.NameOf(s.Setup.Kind())));
            texts.Children.Add(new TextBlock { Text = string.Join(", ", about), Style = Ui.Res<Style>("Help") });
            used.Content = texts;
            used.Click += async (o, e) => await SetUsed(s.Slot, used.IsChecked == true);
            var leave = new Button { Style = Ui.Res<Style>("Quiet"), Tag = "\uE7E8", Content = L.T("Disconnect"), IsEnabled = s.Slot >= 0 && s.Pad.CanLeave, ToolTip = s.Gone ? null : LeaveHelp(s), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            ToolTipService.SetShowOnDisabled(leave, true);
            AutomationProperties.SetName(leave, L.T("Disconnect {0}", NameOf(s)));
            leave.Click += async (o, e) => await SendAway(s);
            var row = new DockPanel();
            DockPanel.SetDock(leave, Dock.Right);
            row.Children.Add(leave);
            if (s.Pad.IsGeneric)
            {
                var teach = new Button { Style = Ui.Res<Style>("Quiet"), Tag = "\uE7FC", Content = L.T("Show its buttons"), IsEnabled = s.Slot >= 0, ToolTip = L.T("If a button is not the right one: press each of them once, and the tool remembers this controller."), VerticalAlignment = VerticalAlignment.Center };
                AutomationProperties.SetName(teach, L.T("Show the buttons of {0}", NameOf(s)));
                teach.Click += (o, e) => OpenTeach(s);
                DockPanel.SetDock(teach, Dock.Right);
                row.Children.Add(teach);
            }
            row.Children.Add(used);
            return row;
        }

        static string LeaveHelp(Seat s)
        {
            return s.Pad.IsPhone ? L.T("Closes its link with this PC. A button on its screen brings it back.")
                : s.Pad.CanLeave ? L.T("Cuts its Bluetooth link, so that it turns off. Turn it on again to bring it back.")
                : s.Pad.Wireless ? L.T("Windows can't cut the link of this controller: hold its own button to turn it off.")
                : L.T("On a cable or a receiver, only your hand can do that. To leave it plugged in without using it, click the switch of its line.");
        }

        internal async Task SendAway(Seat s)
        {
            int slot = s.Slot;
            if (slot < 0) return;
            if (!s.Pad.CanLeave) { Toast(L.T("Only a controller connected over Bluetooth can be disconnected from here."), isProblem: true); return; }
            var name = NameOf(s);
            s.SentAway = clock.Elapsed.TotalMilliseconds;
            bool done = await Task.Run(() => pads.TurnOff(slot));
            if (!done) s.SentAway = double.MinValue;
            Toast(done ? s.Pad.IsPhone ? L.T("{0} is disconnected. Touch “Play again” on its screen to bring it back.", name) : L.T("{0} is disconnected. Turn it on again to bring it back.", name) : L.T("Windows didn't cut the link of {0}. Hold its own button to turn it off.", name), isProblem: !done);
        }

        // Press a button to see which controller is which.
        void ShowDots()
        {
            if (!Several || padTabs == null) return;
            foreach (var s in seats.Where(x => x.Icon != null))
            {
                Pad p;
                bool pressed = s.Slot >= 0 && ReadSlot(s.Slot, out p) && p.Held().Count > 0;
                s.Icon.Fill = Ui.Brush(pressed ? "Text" : s.Slot < 0 ? "Red" : s.Host != null ? "Accent" : "Muted");
            }
        }
    }
}
