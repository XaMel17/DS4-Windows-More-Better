using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Shapes;

namespace MoreBetter
{
    // One line of the diagnosis: a mark, what was looked at, what was found, and the button that repairs it.
    sealed class FindingRow : Grid
    {
        readonly TextBlock mark, title, text;
        readonly Ellipse halo;
        readonly Button repair;
        Finding shown;
        public event Action<Repair> Asked;

        public FindingRow()
        {
            Margin = new Thickness(0, 14, 0, 0);
            foreach (var w in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) ColumnDefinitions.Add(new ColumnDefinition { Width = w });
            var round = new Grid { Width = 26, Height = 26, Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Top };
            halo = new Ellipse { Opacity = .16 };
            mark = Ui.Icon("", "Muted", 12);
            round.Children.Add(halo);
            round.Children.Add(mark);
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            title = new TextBlock { FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
            text = new TextBlock { Style = Ui.Res<Style>("Help"), Margin = new Thickness(0, 2, 0, 0) };
            words.Children.Add(title);
            words.Children.Add(text);
            repair = new Button { Style = Ui.Res<Style>("Button"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0), Padding = new Thickness(12, 6, 12, 6) };
            repair.Click += (s, e) => { if (shown != null && Asked != null) Asked(shown.Repair); };
            SetColumn(words, 1);
            SetColumn(repair, 2);
            Children.Add(round);
            Children.Add(words);
            Children.Add(repair);
        }

        internal Finding Shown { get { return shown; } }
        internal Button Button { get { return repair; } }

        public void Show(Finding f)
        {
            if (shown != null && shown.Sign == f.Sign && shown.Title == f.Title && shown.Text == f.Text && shown.Repair == f.Repair) return;
            bool turned = shown != null && shown.Sign != f.Sign;
            shown = f;
            var color = f.Sign == Sign.Good ? "Accent" : f.Sign == Sign.Bad ? "Red" : f.Sign == Sign.Look ? "Amber" : "Muted";
            mark.Text = f.Sign == Sign.Good ? "\uE73E" : f.Sign == Sign.Bad ? "\uE711" : f.Sign == Sign.Look ? "\uE783" : "\uE712";
            mark.Foreground = Ui.Brush(color);
            halo.Fill = Ui.Brush(color);
            title.Text = f.Title;
            text.Text = f.Text;
            repair.Content = f.Button;
            repair.Visibility = f.Repair != Repair.None ? Visibility.Visible : Visibility.Collapsed;
            AutomationProperties.SetName(repair, f.Button + ": " + f.Title);
            if (turned) Motion.Pop(mark);
        }
    }

    sealed class DoctorPage
    {
        public readonly FrameworkElement Root = (FrameworkElement)Ui.Load("Doctor.xaml");
        public event Action Closed, TicketAsked, CopyAsked;
        public event Action<Repair> Asked;
        // For the last button pressed.
        public event Action<Repair> PressAsked;
        readonly List<FindingRow> rows = new List<FindingRow>();
        readonly FindingRow press = new FindingRow();

        public DoctorPage()
        {
            Get<Button>("Back").Click += (s, e) => Closed();
            Get<Button>("WriteTicket").Click += (s, e) => TicketAsked();
            Get<Button>("CopyAll").Click += (s, e) => CopyAsked();
            press.Asked += r => PressAsked(r);
            Get<StackPanel>("Press").Children.Add(press);
        }

        internal T Get<T>(string name) where T : class
        {
            var x = Root.FindName(name) as T;
            if (x == null) throw new InvalidOperationException("Missing from Doctor.xaml: " + name);
            return x;
        }

        public string Words { get { return Get<TextBox>("Words").Text; } set { Get<TextBox>("Words").Text = value; } }
        internal IEnumerable<Finding> Shown { get { return rows.Select(r => r.Shown); } }
        internal Finding PressShown { get { return press.Shown; } }
        internal Button ButtonOf(int row) { return rows[row].Button; }
        internal Button PressButton { get { return press.Button; } }

        public void Show(string pad, List<Finding> all, Finding pressed)
        {
            var list = Get<StackPanel>("Steps");
            while (rows.Count < all.Count) { var row = new FindingRow(); row.Asked += r => Asked(r); rows.Add(row); list.Children.Add(row); }
            for (int i = 0; i < all.Count; i++) rows[i].Show(all[i]);
            press.Show(pressed);
            Get<TextBlock>("PadName").Text = pad;
            int bad = all.Count(f => f.Sign == Sign.Bad);
            var verdict = Get<TextBlock>("Verdict");
            verdict.Text = bad == 0 ? all.Any(f => f.Sign == Sign.Idle) ? L.T("One moment") : L.T("Everything is in place") : bad == 1 ? L.T("One thing to repair") : L.T("{0} things to repair", bad);
            verdict.Foreground = Ui.Brush(bad > 0 ? "Red" : "Text");
            Get<TextBlock>("VerdictHelp").Text = bad > 0 ? L.T("Start with the first red mark: the others often depend on it.") : L.T("If one button still does nothing, press it now: the box on the right follows it up to your game.");
        }
    }

    public partial class MainWindow
    {
        const int LateMs = 700, AskHiddenMs = 2500, RivalsMs = 5000;
        ContentControl doctorHost;
        DoctorPage doctorPage;
        // What was asked to HidHide, for which controller and when.
        Seat askedFor;
        bool? coveredNow;
        bool askedHidden, askingHidden, reading;
        double nextHidden, nextRivals, pressedAt;
        List<string> rivals = new List<string>();
        readonly HashSet<string> heldNow = new HashSet<string>();
        PressFacts pressed = new PressFacts();

        internal bool DoctorOpen { get { return doctorHost != null && doctorHost.Visibility == Visibility.Visible; } }
        internal DoctorPage DoctorPage { get { return doctorPage; } }

        void BuildDoctor()
        {
            doctorPage = new DoctorPage();
            doctorHost = Get<ContentControl>("DoctorHost");
            doctorHost.Content = doctorPage.Root;
            doctorPage.Closed += LeaveDoctor;
            doctorPage.Asked += async r => await RepairIt(r);
            doctorPage.PressAsked += async r => await RepairPress(r);
            doctorPage.TicketAsked += WriteTicket;
            doctorPage.CopyAsked += async () => await CopyReport();
            foreach (var name in new[] { "DoctorHere", "FindOut" }) Get<Button>(name).Click += (s, e) => OpenDoctor();
        }

        internal void OpenDoctor()
        {
            if (EditorOpen || DoctorOpen) return;
            LeaveGuides();
            LeaveKeys();
            LeaveTest();
            LeaveLibrary();
            StopLearning();
            HideToast();
            pressed = new PressFacts();
            heldNow.Clear();
            nextHidden = nextRivals = 0;
            askedFor = null;
            ShowDoctor(clock.Elapsed.TotalMilliseconds);
            doctorHost.Visibility = Visibility.Visible;
            pagesBox.Visibility = side.Visibility = Visibility.Collapsed;
            Motion.Enter(doctorHost, 28, 0);
        }

        void LeaveDoctor()
        {
            if (!DoctorOpen) return;
            doctorHost.Visibility = Visibility.Collapsed;
            pagesBox.Visibility = Visibility.Visible;
            ShowPage(false);
            Motion.Enter(pagesBox, -28, 0);
            if (side.Visibility == Visibility.Visible) Motion.Enter(side, -28, 0);
        }

        Facts ReadFacts()
        {
            var seen = Seen;
            bool running = state == RunState.Running;
            var profile = Playing;
            return new Facts
            {
                Bus = services.HasBus(), HidHide = services.CanHide(), BusWaits = waitingRestart.Contains(Driver.ViGEmBus.Name), HideWaits = waitingRestart.Contains(Driver.HidHide.Name),
                Found = seen != null, Off = seen != null && chosen.Setup.Off, Keys = seen != null && seen.IsKeys, Phone = seen != null && seen.IsPhone, Wireless = seen != null && seen.Wireless, Unseen = seen != null && seen.IsUnseen, Whole = seen != null && (seen.IsUnseen || seen.IsGeneric), Several = Several,
                Name = seen != null ? NameOf(chosen) : "", Special = WhyNoRear(),
                Running = running, Busy = state == RunState.Busy, Problem = lastProblem,
                Made = host != null && host.Failure == null, WantsSimple = !config.HideRealController, NoPad = profile.NoPad, Kind = Kind,
                Asked = askedHidden && askedFor == chosen, Covered = coveredNow, Replugged = chosen != null && chosen.Replugged, CanCycle = seen != null && UsbPort.CanCycle(seen),
                Profile = profile.Name, Rules = profile.Rules.Count, On = profile.Rules.Count(r => r.Enabled), Rivals = rivals
            };
        }

        Profile Playing { get { var h = host; return h != null && h.Layer != null ? h.Layer : config.Profile; } }

        // Said under the drawing of the controller too.
        string WhyNoRear() { return Seen == null || !Seen.Poses && !StandardMode ? "" : rearHelp.Text; }

        // While the page is open, 60 times a second.
        void TickDoctor(double now, Pad input, ICollection<string> signals)
        {
            if (now >= nextHidden && !askingHidden && state == RunState.Running && wantHidden && Seen != null && !Seen.IsUnseen) AskHidden(now);
            if (now >= nextRivals && !reading) FindRivals(now);
            var down = new HashSet<string>(input.HeldWithSticks().Select(b => "PAD:" + b).Concat(signals));
            var fresh = down.Where(s => !heldNow.Contains(s)).ToList();
            heldNow.Clear();
            heldNow.UnionWith(down);
            if (fresh.Count > 0) { pressed = new PressFacts { Signal = fresh[0], Rule = RuleOn(fresh[0]) }; pressedAt = now; }
            // Another button completes the combination.
            var h = host;
            if (pressed.Rule != null && h != null && h.IsActive(pressed.Rule)) pressed.Fired = true;
            ShowDoctor(now);
        }

        // The one that plays, or else the closest to it.
        Rule RuleOn(string signal)
        {
            var read = chosen != null ? new RearLinks(RearOf(chosen), Playing.Rules, Playing.Names.Keys) : links;
            Func<string, bool> mine = p => p == signal || read.Mine(p) == signal;
            var list = Playing.Rules.Where(r => Rule.Parts(r.Source).Concat(Rule.Parts(r.While)).Any(mine)).ToList();
            Func<Rule, bool> ready = r => Rule.Parts(r.Source).Concat(Rule.Parts(r.While)).All(p => heldNow.Contains(p) || heldNow.Contains(read.Mine(p)));
            return list.OrderBy(r => r.Enabled ? 0 : 1).ThenBy(r => ready(r) ? 0 : 1).ThenByDescending(r => ready(r) ? Rule.Parts(r.Source).Length + Rule.Parts(r.While).Length : 0).ThenBy(r => Rule.Parts(r.Source).Length + Rule.Parts(r.While).Length).ThenBy(r => (int)r.Gesture).FirstOrDefault();
        }

        void ShowDoctor(double now)
        {
            pressed.Running = state == RunState.Running;
            pressed.Late = now - pressedAt > LateMs;
            pressed.Simple = AddsOnly;
            pressed.Special = WhyNoRear();
            doctorPage.Show(Seen != null ? NameOf(chosen) : "", Doctor.Look(ReadFacts()), Doctor.Press(pressed));
        }

        async void AskHidden(double now)
        {
            askingHidden = true;
            var seat = chosen;
            var pad = Seen;
            bool? covered = null;
            try { covered = await Task.Run(() => { lock (hidGate) return hidHide.CoversConnected(pad); }); }
            catch (Exception e) { if (!(e is InvalidOperationException || e is Win32Exception || e is System.IO.IOException || e is TimeoutException)) throw; }
            askingHidden = false;
            coveredNow = covered;
            askedFor = seat;
            askedHidden = true;
            nextHidden = now + AskHiddenMs;
        }

        async void FindRivals(double now)
        {
            reading = true;
            rivals = await Task.Run(services.Rivals);
            reading = false;
            nextRivals = now + RivalsMs;
        }

        async Task RepairIt(Repair r)
        {
            nextHidden = 0;
            if (r == Repair.Install) await InstallAsync(Needed());
            else if (r == Repair.Use) await SetUsed(Slot, true);
            else if (r == Repair.Start) await StartAsync();
            else if (r == Repair.Again) await StartAgain();
            else if (r == Repair.Hide) await SetMode(true);
            else if (r == Repair.Replug) await ReplugAsync();
            else if (r == Repair.NewRule) { LeaveDoctor(); NewRule(); }
            else if (r == Repair.RuleOn) { LeaveDoctor(); tabs[0].IsChecked = true; }
        }

        async Task StartAgain()
        {
            if (state == RunState.Running) await StopAsync();
            if (state == RunState.Stopped) await StartAsync();
        }

        async Task RepairPress(Repair r)
        {
            var signal = pressed.Signal;
            var rule = pressed.Rule;
            if (r == Repair.Detect) { LeaveDoctor(); tabs[0].IsChecked = true; Learn(GamepadView.RearNames, true); }
            else if (r == Repair.GiveRule) { LeaveDoctor(); OpenFor(signal); }
            else if (r == Repair.RuleOn)
            {
                rule.Enabled = true;
                if (rule.Validate() != null) { rule.Enabled = false; LeaveDoctor(); if (Rules.Contains(rule)) Edit(rule); return; }
                Changed();
            }
            else await RepairIt(r);
        }

        void WriteTicket()
        {
            string title = null, body = null;
            var words = doctorPage.Words;
            L.InEnglish(() =>
            {
                var facts = ReadFacts();
                facts.Profile = "...";
                facts.Special = facts.Special.Length == 0 ? "" : Seen.Poses ? "It passes itself off as a PS4 controller over Bluetooth." : "It is in standard mode.";
                var all = Doctor.Look(facts);
                if (pressed.Signal != null) all.Add(Doctor.Press(pressed));
                title = Ticket.Title(words, all, facts.Name);
                body = Ticket.Body(words, all, Report());
                return 0;
            });
            try { services.Browse(Ticket.Address(title, body)); }
            catch (Exception e)
            {
                if (!(e is Win32Exception || e is System.IO.IOException)) throw;
                Toast(L.T("Windows could not open the browser. Copy the report, then paste it on the page of the project: {0}", Ticket.Page.Substring(8)), isProblem: true);
                return;
            }
            Toast(L.T("The ticket is open in your browser. Read it, then send it."));
        }
    }
}
