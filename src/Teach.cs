using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MoreBetter
{
    // Learns which part of a controller is which button, by asking for them one after the other.
    public sealed class PadTeacher
    {
        public enum Says { Rest, Press, LetGo, Taken }

        // In the words of PadLayout. A stick is asked to the right, then up.
        public static readonly string[] Targets =
        {
            "a", "b", "x", "y", "leftshoulder", "rightshoulder", "lefttrigger", "righttrigger", "back", "start", "dpup", "dpdown", "dpleft", "dpright", "leftstick", "rightstick",
            "leftx", "lefty", "rightx", "righty", "guide"
        };
        const double StillMs = 500, Still = .12, PushedFrom = .6, PulledFrom = .35, HalfFrom = .55, BackWithin = .3;

        readonly PadParts parts;
        readonly List<string>[] found = new List<string>[Targets.Length];
        RawState rest, last;
        double stillSince = -1;
        // Since the hand moved something: the furthest each axis went, and the first of each other kind.
        double[] furthest;
        string button, hat, key;
        bool moved;

        public int At { get; private set; }
        public Says Now { get; private set; }
        // What the part just pressed is already.
        public string TakenBy { get; private set; }
        public bool Done { get { return At >= Targets.Length; } }
        public string Target { get { return Done ? null : Targets[At]; } }

        public PadTeacher(PadParts parts) { this.parts = parts; }

        public string Layout { get { return string.Join(",", Targets.SelectMany((t, i) => (found[i] ?? new List<string>()).Select((s, n) => (n == 0 ? t : PadLayout.Also) + ":" + s))); } }
        // Without the main button, a controller is of no use.
        public bool Enough { get { return found.Count(f => f != null) >= 4; } }

        public void Skip() { if (!Done) { found[At] = null; At++; Start(); } }
        public void Previous() { if (At > 0) { At--; found[At] = null; Start(); } }

        void Start() { Now = rest == null ? Says.Rest : Says.Press; Forget(); }
        void Forget() { furthest = new double[parts.Axes.Length]; button = hat = key = null; moved = false; }

        static bool IsStick(string target) { return target.EndsWith("x") && target.Length > 1 || target.EndsWith("y") && target.Length > 1; }
        static bool IsTrigger(string target) { return target.EndsWith("trigger"); }
        // On old controllers, the cross is two axes. A stick that moves with the hand is no answer for the other buttons.
        static bool MayBeAxis(string target) { return target.StartsWith("dp") || target.EndsWith("shoulder"); }

        public void See(RawState s, double now)
        {
            if (Done) return;
            if (rest == null)
            {
                // Its place at rest counts from when nothing has moved for a moment.
                if (last == null || !Same(s, last)) { last = s; stillSince = now; }
                else if (now - stillSince > StillMs) { rest = s; Start(); }
                return;
            }
            for (int i = 0; i < furthest.Length; i++) { double d = s.Axes[i] - rest.Axes[i]; if (Math.Abs(d) > Math.Abs(furthest[i])) furthest[i] = d; }
            ulong pressed = s.Buttons & ~rest.Buttons;
            for (int i = 0; button == null && i < parts.Buttons.Length; i++) if ((pressed >> i & 1) != 0) button = "b" + i;
            for (int i = 0; i < s.Hats.Length; i++) if (s.Hats[i] >= 0 && s.Hats[i] != rest.Hats[i] && s.Hats[i] % 2 == 0) hat = hat ?? "h" + i + "." + (1 << s.Hats[i] / 2);
            if (s.Home && !rest.Home) key = "k" + PadLayout.HomeKey;
            if (s.Back && !rest.Back) key = "k" + PadLayout.BackKey;
            moved |= Choose().Count > 0;
            if (!moved) return;
            if (!Released(s)) { Now = Says.LetGo; return; }
            var chosen = Choose();
            int other = Array.FindIndex(found, 0, At, f => f != null && Clash(f[0], chosen[0]));
            if (other >= 0) { TakenBy = Targets[other]; Forget(); Now = Says.Taken; return; }
            found[At++] = chosen;
            Start();
        }

        static bool Same(RawState a, RawState b)
        {
            return a.Buttons == b.Buttons && a.Hats.SequenceEqual(b.Hats) && a.Home == b.Home && a.Back == b.Back && !a.Axes.Where((v, i) => Math.Abs(v - b.Axes[i]) > Still).Any();
        }

        bool Released(RawState s)
        {
            return (s.Buttons & ~rest.Buttons) == 0 && s.Hats.SequenceEqual(rest.Hats) && s.Home == rest.Home && s.Back == rest.Back && !s.Axes.Where((v, i) => Math.Abs(v - rest.Axes[i]) > BackWithin).Any();
        }

        // Two halves of the same axis are two parts: some controllers put both triggers on one.
        static bool Clash(string a, string b)
        {
            PadLayout.Source x, y;
            if (!PadLayout.Source.TryRead(a, out x) || !PadLayout.Source.TryRead(b, out y) || x.Kind != y.Kind || x.At != y.At) return false;
            return x.Kind != 'a' && x.Part == y.Part || x.Kind == 'a' && (x.Part == 0 || y.Part == 0 || x.Part == y.Part);
        }

        // The best way to read what was just moved, then the others that come with it.
        List<string> Choose()
        {
            var all = new List<string>();
            var target = Target;
            int axis = -1;
            for (int i = 0; i < furthest.Length; i++) if (axis < 0 || Math.Abs(furthest[i]) > Math.Abs(furthest[axis])) axis = i;
            double far = axis < 0 ? 0 : furthest[axis];
            if (IsStick(target))
            {
                // Up is the low side, as in the list.
                if (Math.Abs(far) >= PushedFrom) all.Add("a" + axis + (far > 0 == target.EndsWith("x") ? "" : "~"));
                return all;
            }
            string half = axis < 0 ? null : (far > 0 ? "+a" : "-a") + axis;
            if (IsTrigger(target))
            {
                double level = axis < 0 ? .5 : rest.Levels[axis];
                // From one end to the other it moves twice as far as from the middle.
                if (level < .1 && far / 2 >= PulledFrom) all.Add("a" + axis);
                else if (level > .9 && -far / 2 >= PulledFrom) all.Add("a" + axis + "~");
                else if (level >= .1 && level <= .9 && Math.Abs(far) >= PulledFrom) all.Add(half);
                foreach (var other in new[] { button, hat, key }) if (other != null) all.Add(other);
                return all;
            }
            foreach (var other in new[] { button, hat, key }) if (other != null) { all.Add(other); return all; }
            if (MayBeAxis(target) && Math.Abs(far) >= HalfFrom && rest.Levels[axis] > .1 && rest.Levels[axis] < .9) all.Add(half);
            return all;
        }
    }

    // The page that asks, then lets the user try.
    sealed class TeachPage
    {
        public readonly FrameworkElement Root = (FrameworkElement)Ui.Load("Teach.xaml");
        public event Action Closed, Forgotten;
        public event Action<string> Kept;

        readonly GamepadView view, tried;
        PadTeacher teacher;
        PadParts parts;
        PadLayout layout;
        string shown = "";

        public TeachPage()
        {
            view = Get<GamepadView>("View");
            tried = Get<GamepadView>("Tried");
            Get<Button>("Back").Click += (s, e) => Closed();
            Get<Button>("Previous").Click += (s, e) => { teacher.Previous(); shown = ""; };
            Get<Button>("Skip").Click += (s, e) => { teacher.Skip(); shown = ""; };
            Get<Button>("Redo").Click += (s, e) => Restart();
            Get<Button>("Again").Click += (s, e) => Restart();
            Get<Button>("Forget").Click += (s, e) => Forgotten();
            Get<Button>("KeepIt").Click += (s, e) => Kept(teacher.Layout);
        }

        T Get<T>(string name) where T : class
        {
            var x = Root.FindName(name) as T;
            if (x == null) throw new InvalidOperationException("Missing from Teach.xaml: " + name);
            return x;
        }
        void Show(string name, bool on) { Get<FrameworkElement>(name).Visibility = on ? Visibility.Visible : Visibility.Collapsed; }

        internal PadTeacher Teacher { get { return teacher; } }
        internal bool Trying { get { return layout != null; } }

        public void Open(string name, PadShape shape, PadParts has, bool taught)
        {
            Get<TextBlock>("PadName").Text = name;
            parts = has;
            view.Kind = tried.Kind = shape;
            view.WithoutRear();
            tried.WithoutRear();
            Show("Forget", taught);
            Restart();
        }

        void Restart()
        {
            teacher = new PadTeacher(parts);
            layout = null;
            shown = "";
            Show("Doing", true);
            Show("Done", false);
        }

        public void Tick(RawState s, double now)
        {
            if (layout != null) { tried.Show(true, layout.Play(s), new Btn[0], null, now); return; }
            teacher.See(s, now);
            if (teacher.Done) { Finish(); return; }
            Guide(now);
        }

        void Finish()
        {
            layout = PadLayout.Read(teacher.Layout, parts);
            if (layout == null) { Restart(); return; }
            Get<Button>("KeepIt").IsEnabled = teacher.Enough;
            Show("Doing", false);
            Show("Done", true);
            Motion.Enter(Get<FrameworkElement>("Done"), 0, 14);
        }

        static readonly Dictionary<string, Btn> Buttons = new Dictionary<string, Btn>
        {
            { "a", Btn.A }, { "b", Btn.B }, { "x", Btn.X }, { "y", Btn.Y }, { "leftshoulder", Btn.LB }, { "rightshoulder", Btn.RB }, { "lefttrigger", Btn.LT }, { "righttrigger", Btn.RT }, { "back", Btn.View }, { "start", Btn.Menu },
            { "dpup", Btn.Up }, { "dpdown", Btn.Down }, { "dpleft", Btn.Left }, { "dpright", Btn.Right }, { "leftstick", Btn.L3 }, { "rightstick", Btn.R3 }, { "guide", Btn.Guide }
        };

        // Lights the part that is asked on the drawing.
        void Guide(double now)
        {
            var target = teacher.Target;
            Btn b;
            var sent = Buttons.TryGetValue(target, out b) && teacher.Now != PadTeacher.Says.Rest ? new[] { b } : new Btn[0];
            var game = new Pad();
            if (teacher.Now != PadTeacher.Says.Rest)
            {
                if (target == "lefttrigger") game.LT = 255;
                if (target == "righttrigger") game.RT = 255;
                if (target == "leftx") game.LX = 32767;
                if (target == "lefty") game.LY = 32767;
                if (target == "rightx") game.RX = 32767;
                if (target == "righty") game.RY = 32767;
            }
            view.Show(true, new Pad(), sent, game, now);
            var state = teacher.At + " " + teacher.Now + teacher.TakenBy + L.Language;
            if (state == shown) return;
            shown = state;
            Get<TextBlock>("Which").Text = L.T("{0} of {1}", teacher.At + 1, PadTeacher.Targets.Length);
            Get<TextBlock>("Order").Text = teacher.Now == PadTeacher.Says.Rest ? L.T("Put the controller down") : teacher.Now == PadTeacher.Says.LetGo ? L.T("Now let go") : Order(target);
            var why = Get<TextBlock>("Why");
            why.Text = teacher.Now == PadTeacher.Says.Rest ? L.T("The tool looks at how it is when nobody touches it.")
                : teacher.Now == PadTeacher.Says.Taken ? L.T("You already gave this one: {0}. Press another one, or skip it.", Name(teacher.TakenBy)) : Where(target);
            why.Foreground = Ui.Brush(teacher.Now == PadTeacher.Says.Taken ? "Amber" : "Muted");
            Get<ScaleTransform>("Level").ScaleX = teacher.At / (double)PadTeacher.Targets.Length;
            Get<Button>("Previous").IsEnabled = teacher.At > 0;
            Get<Button>("Skip").IsEnabled = teacher.Now != PadTeacher.Says.Rest;
        }

        static string Name(string target)
        {
            Btn b;
            return Buttons.TryGetValue(target, out b) ? Labels.Short(b) : L.T(target.StartsWith("left") ? "Left stick" : "Right stick");
        }

        static string Order(string target)
        {
            switch (target)
            {
                case "leftx": return L.T("Push the left stick to the right");
                case "lefty": return L.T("Push the left stick up");
                case "rightx": return L.T("Push the right stick to the right");
                case "righty": return L.T("Push the right stick up");
                case "leftstick": return L.T("Press the left stick in");
                case "rightstick": return L.T("Press the right stick in");
                default: return L.T("Press {0}", Labels.Short(Buttons[target]));
            }
        }

        // By its place: the names printed on it can be others.
        static string Where(string target)
        {
            switch (target)
            {
                case "a": return L.T("The lowest of the four buttons on the right. Go by the place shown here, not by what is printed on yours.");
                case "b": return L.T("The one on the right of the four buttons.");
                case "x": return L.T("The one on the left of the four buttons.");
                case "y": return L.T("The highest of the four buttons.");
                case "leftshoulder": return L.T("On the edge, on the left: the small one above the trigger.");
                case "rightshoulder": return L.T("On the edge, on the right: the small one above the trigger.");
                case "lefttrigger": return L.T("On the edge, on the left: all the way in.");
                case "righttrigger": return L.T("On the edge, on the right: all the way in.");
                case "back": return L.T("In the middle, the one on the left.");
                case "start": return L.T("In the middle, the one on the right.");
                case "dpup": case "dpdown": case "dpleft": case "dpright": return L.T("On the directional cross.");
                case "leftstick": case "rightstick": return L.T("Straight down, like a button, without tilting it.");
                case "guide": return L.T("The one with the logo, if there is one.");
                default: return L.T("All the way, then let go.");
            }
        }
    }

    public partial class MainWindow
    {
        const int GenericEars = -400; // apart from the ears of Detect and of the phones
        TeachPage teachPage;
        ContentControl teachHost;
        IDisposable homeKeys;

        internal bool TeachOpen { get { return teachHost != null && teachHost.Visibility == Visibility.Visible; } }
        internal TeachPage TeachPage { get { return teachPage; } }

        void BuildTeach()
        {
            teachPage = new TeachPage();
            teachHost = Get<ContentControl>("TeachHost");
            teachHost.Content = teachPage.Root;
            teachPage.Closed += LeaveTeach;
            teachPage.Kept += KeepLayout;
            teachPage.Forgotten += ForgetLayout;
            Get<Button>("TeachHere").Click += (s, e) => { if (chosen != null) OpenTeach(chosen); };
            pads.Touched += (slot, held) => raw.Hold(GenericEars - slot, held, slot);
        }

        internal void OpenTeach(Seat s)
        {
            if (s == null || s.Slot < 0 || !s.Pad.IsGeneric) { Toast(L.T("Plug in the controller first."), isProblem: true); return; }
            if (EditorOpen || TeachOpen) return;
            if (s != chosen) Choose(s, true);
            var parts = pads.PartsOf(s.Slot);
            if (parts == null) return;
            Home();
            StopLearning();
            HideToast();
            teachPage.Open(NameOf(s), Labels.HeldShape, parts, config.Layouts.ContainsKey(s.Pad.Id));
            teachHost.Visibility = Visibility.Visible;
            pagesBox.Visibility = side.Visibility = Visibility.Collapsed;
            Motion.Enter(teachHost, 28, 0);
        }

        void LeaveTeach()
        {
            if (!TeachOpen) return;
            teachHost.Visibility = Visibility.Collapsed;
            pagesBox.Visibility = Visibility.Visible;
            ShowPage(false);
            Motion.Enter(pagesBox, -28, 0);
            if (side.Visibility == Visibility.Visible) Motion.Enter(side, -28, 0);
        }

        void TickTeach(double now)
        {
            var state = Slot < 0 ? null : pads.RawOf(Slot);
            if (state == null) { LeaveTeach(); Toast(L.T("The controller left: its buttons were not kept."), isProblem: true); return; }
            teachPage.Tick(state, now);
        }

        async void KeepLayout(string layout)
        {
            var s = chosen;
            LeaveTeach();
            if (s == null) return;
            config.Layouts[s.Pad.Id] = layout;
            await UseLayouts(s);
            Action go = ToggleRun;
            Toast(L.T("Buttons kept. They come back by themselves each time this controller is connected."), state == RunState.Stopped ? L.T("Start") : null, state == RunState.Stopped ? go : null);
        }

        async void ForgetLayout()
        {
            var s = chosen;
            LeaveTeach();
            if (s == null || !config.Layouts.Remove(s.Pad.Id)) return;
            await UseLayouts(s);
            Toast(L.T("The tool chooses its buttons by itself again."));
        }

        async Task UseLayouts(Seat s)
        {
            pads.Learn(config.Layouts);
            s.Setup.GuessTold = true;
            SaveConfig();
            shownPads = "";
            nextSlow = 0;
            // One that waited to be known.
            if (s.Setup.Off && s.Slot >= 0) await SetUsed(s.Slot, true);
            ShowPads();
            UpdateStatus();
        }

        // Once for each controller whose buttons were guessed.
        void TellGuess()
        {
            var s = chosen;
            if (s == null || s.Slot < 0 || !s.Pad.IsGeneric || !s.Pad.Guessed || s.Setup.GuessTold || Busy || loading || EditorOpen || TeachOpen || TestOpen || GuideOpen || toast.Visibility == Visibility.Visible) return;
            s.Setup.GuessTold = true;
            SaveConfig();
            Toast(s.Setup.Off ? L.T("New controller: show the tool its buttons once, and it can be used.") : L.T("New controller. If a button is not the right one, show the tool which is which."), L.T("Show its buttons"), () => OpenTeach(s));
        }

        // While a controller that sends the Home key of the browser is used.
        void FollowHomeKeys()
        {
            bool needed = seats.Any(s => s.Host != null && s.Slot >= 0 && s.Pad.SendsKeys);
            if (needed == (homeKeys != null)) return;
            var old = homeKeys;
            homeKeys = needed ? services.NewHomeKeys() : null;
            if (old != null) Task.Run((Action)old.Dispose);
        }
    }
}
