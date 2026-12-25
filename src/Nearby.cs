using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using Windows.Devices.Enumeration;
using Windows.Foundation;

namespace MoreBetter
{
    public enum LinkStep { Connecting, Linked, Failed }

    // Looks for Nintendo controllers over Bluetooth and links them to this PC, like the page of Windows would.
    public class Nearby : IDisposable
    {
        const int TickMs = 500, RetryMs = 3000, AskMs = 3000, SettleMs = 15000;
        const string AnyBluetooth = "System.Devices.Aep.ProtocolId:=\"{e0cbf06c-cd8b-4647-bb8a-263b43f0f974}\"", Linked = "System.Devices.Aep.IsConnected", Here = "System.Devices.Aep.IsPresent", Seen = "System.Devices.Aep.Bluetooth.LastSeenTime";
        static readonly Regex Names = new Regex(@"^(Joy-Con \([LR]\)|(Lic )?Pro Controller)$");

        internal enum Next { Nothing, Pair, Forget }

        readonly object gate = new object();
        readonly Dictionary<string, DeviceInformation> seen = new Dictionary<string, DeviceInformation>();
        readonly Dictionary<string, long> tried = new Dictionary<string, long>(), asking = new Dictionary<string, long>();
        readonly Dictionary<string, DateTimeOffset> settled = new Dictionary<string, DateTimeOffset>();
        readonly HashSet<string> busy = new HashSet<string>();
        readonly List<IAsyncOperation<DevicePairingResult>> talks = new List<IAsyncOperation<DevicePairingResult>>();
        DeviceWatcher watcher;
        Timer timer;
        Stopwatch clock;
        DateTimeOffset since;
        int turn; // one more at each stop: what was asked before no longer counts

        public event Action<string, LinkStep> Moved;
        protected void Say(string name, LinkStep step) { var h = Moved; if (h != null) h(name, step); }

        public virtual bool Available { get { return BluetoothRadio.Present; } }
        internal static bool Fits(string name) { return name != null && Names.IsMatch(name); }

        // A controller already known only needs a button to be pressed. When it keeps asking to be paired all the same,
        // it has been used with a console since: Windows has to meet it again.
        internal static Next Decide(bool paired, bool connected, bool present, long askedMs, long sinceTryMs)
        {
            if (sinceTryMs < RetryMs) return Next.Nothing;
            if (!paired) return present ? Next.Pair : Next.Nothing;
            return !connected && askedMs >= AskMs ? Next.Forget : Next.Nothing;
        }

        public virtual void Start()
        {
            lock (gate)
            {
                if (watcher != null) return;
                clock = Stopwatch.StartNew();
                since = DateTimeOffset.Now;
                watcher = DeviceInformation.CreateWatcher(AnyBluetooth, new[] { Linked, Here, Seen }, DeviceInformationKind.AssociationEndpoint);
                watcher.Added += Added;
                watcher.Updated += Updated;
                watcher.Removed += Removed;
                watcher.EnumerationCompleted += Completed;
                try { watcher.Start(); }
                catch { watcher = null; throw; }
                timer = new Timer(x => Tick(), null, TickMs, TickMs);
            }
        }

        void Added(DeviceWatcher w, DeviceInformation d) { lock (gate) if (w == watcher) seen[d.Id] = d; }
        void Removed(DeviceWatcher w, DeviceInformationUpdate u) { lock (gate) if (w == watcher) seen.Remove(u.Id); }
        void Updated(DeviceWatcher w, DeviceInformationUpdate u)
        {
            DeviceInformation d;
            lock (gate) if (w == watcher && seen.TryGetValue(u.Id, out d)) d.Update(u);
        }

        // Windows only listens for half a minute, then has to be asked again.
        void Completed(DeviceWatcher w, object o) { lock (gate) if (w == watcher) w.Stop(); }
        bool Listening()
        {
            if (watcher.Status != DeviceWatcherStatus.Stopped && watcher.Status != DeviceWatcherStatus.Aborted) return true;
            seen.Clear();
            try { watcher.Start(); }
            catch (Exception) { } // Bluetooth has just been turned off: asked again at the next tick
            return false;
        }

        internal int Known { get { lock (gate) return seen.Count; } }
        // One that Windows knows but that is not connected.
        public virtual string Absent { get { lock (gate) return seen.Values.Where(d => Fits(d.Name) && d.Pairing.IsPaired && !Is(d, Linked)).Select(d => d.Name).FirstOrDefault(); } }
        static bool Is(DeviceInformation d, string what) { object v; return d.Properties.TryGetValue(what, out v) && v is bool && (bool)v; }

        // For how long it has been asking, or -1.
        long Asks(DeviceInformation d, long now)
        {
            object v;
            DateTimeOffset from;
            if (!settled.TryGetValue(d.Id, out from)) from = since;
            if (Is(d, Linked) || !d.Properties.TryGetValue(Seen, out v) || !(v is DateTimeOffset) || (DateTimeOffset)v <= from) { asking.Remove(d.Id); return -1; }
            long first;
            if (!asking.TryGetValue(d.Id, out first)) asking[d.Id] = first = now;
            return now - first;
        }

        void Tick()
        {
            lock (gate)
            {
                if (watcher == null || !Listening()) return;
                long now = clock.ElapsedMilliseconds, last;
                foreach (var d in seen.Values.Where(d => Fits(d.Name) && !busy.Contains(d.Id)).ToList())
                {
                    var next = Decide(d.Pairing.IsPaired, Is(d, Linked), Is(d, Here), Asks(d, now), tried.TryGetValue(d.Id, out last) ? now - last : RetryMs);
                    if (next == Next.Nothing) continue;
                    busy.Add(d.Id);
                    try { Act(d, next); }
                    catch (Exception) { Ended(d.Id, false, turn); }
                }
            }
        }

        internal virtual void Act(DeviceInformation d, Next next) { if (next == Next.Pair) Pair(d); else Forget(d); }

        bool Ended(string id, bool linked, int when)
        {
            lock (gate)
            {
                if (when != turn) return false;
                busy.Remove(id);
                asking.Remove(id);
                tried[id] = clock.ElapsedMilliseconds;
                if (linked) settled[id] = DateTimeOffset.Now.AddMilliseconds(SettleMs);
                return true;
            }
        }

        void Pair(DeviceInformation d)
        {
            int when = turn;
            Say(d.Name, LinkStep.Connecting);
            var pairing = d.Pairing.Custom;
            TypedEventHandler<DeviceInformationCustomPairing, DevicePairingRequestedEventArgs> accept = (s, e) => { lock (gate) if (when != turn) return; e.Accept(); };
            pairing.PairingRequested += accept;
            var talk = pairing.PairAsync(DevicePairingKinds.ConfirmOnly | DevicePairingKinds.ConfirmPinMatch);
            talks.Add(talk);
            talk.Completed = (o, status) =>
            {
                pairing.PairingRequested -= accept;
                bool ok = status == AsyncStatus.Completed && (o.GetResults().Status == DevicePairingResultStatus.Paired || o.GetResults().Status == DevicePairingResultStatus.AlreadyPaired);
                if (Ended(d.Id, ok, when)) Say(d.Name, ok ? LinkStep.Linked : LinkStep.Failed);
            };
        }

        void Forget(DeviceInformation d) { int when = turn; d.Pairing.UnpairAsync().Completed = (o, status) => Ended(d.Id, false, when); }

        public virtual void Stop()
        {
            var left = new List<IAsyncOperation<DevicePairingResult>>();
            lock (gate)
            {
                if (watcher == null) return;
                var w = watcher;
                watcher = null;
                turn++;
                timer.Dispose();
                left.AddRange(talks);
                seen.Clear(); tried.Clear(); asking.Clear(); settled.Clear(); busy.Clear(); talks.Clear();
                if (w.Status == DeviceWatcherStatus.Started || w.Status == DeviceWatcherStatus.EnumerationCompleted) w.Stop();
            }
            foreach (var t in left) if (t.Status == AsyncStatus.Started) t.Cancel();
        }

        public void Dispose() { Stop(); }
    }

    public partial class MainWindow
    {
        const double SearchMs = 90000;
        double searchUntil;
        int[] near; // left, right and Pro ones that were there before the search
        bool arrived;
        readonly HashSet<string> linked = new HashSet<string>();
        string linkText = "";

        internal bool Searching { get { return searchUntil > 0; } }

        void BuildJoin()
        {
            foreach (var name in new[] { "Join", "JoinHere" }) Get<Button>(name).Click += (s, e) => Search();
            Get<Button>("JoinStop").Click += (s, e) => EndSearch();
            Option("JoyConsApart", on => { config.JoyConsApart = on; pads.Apart = on; SaveConfig(); });
            pads.Apart = config.JoyConsApart;
            services.Nearby.Moved += (name, step) => Dispatcher.BeginInvoke(new Action(() => Linking(name, step)));
        }

        internal void Search()
        {
            if (Searching) return;
            if (!services.Nearby.Available) { Toast(L.T("Bluetooth is turned off, or this PC has none."), L.T("Bluetooth settings"), () => Process.Start("ms-settings:bluetooth"), true); return; }
            try { services.Nearby.Start(); }
            catch (Exception e) { Toast(L.T("Bluetooth can't be used: {0}", e.Message), isProblem: true); return; }
            HideToast();
            linked.Clear();
            linkText = "";
            near = Near(pads.Real(pads.List()));
            arrived = false;
            searchUntil = clock.Elapsed.TotalMilliseconds + SearchMs;
            ShowSearch();
            Motion.Enter(Get<FrameworkElement>("JoinStrip"), 0, -10);
        }

        internal void HurrySearch() { searchUntil = 1; }

        internal void EndSearch()
        {
            if (!Searching) return;
            searchUntil = 0;
            services.Nearby.Stop();
            ShowSearch();
        }

        void Linking(string name, LinkStep step)
        {
            if (!Searching) return;
            linkText = step == LinkStep.Connecting ? L.T("{0} found, one moment.", name) : step == LinkStep.Linked ? L.T("{0} connected. Windows is getting it ready.", name) : L.T("{0} did not answer. Hold its small round button again.", name);
            ShowSearch();
        }

        static int[] Near(IEnumerable<PadInfo> list)
        {
            var here = list.Where(p => p.IsNintendo && p.Wireless).ToList();
            return new[] { here.Count(p => p.Pid == Models.LeftJoyCon || p.Pid == Models.JoyCons), here.Count(p => p.Pid == Models.RightJoyCon || p.Pid == Models.JoyCons), here.Count(p => p.Pid == Models.SwitchPro) };
        }

        // With every look at the controllers. Those that were already there are not the ones expected.
        void FollowSearch(IEnumerable<PadInfo> list, double now)
        {
            if (!Searching) return;
            var here = Near(list);
            bool left = here[0] > near[0], right = here[1] > near[1], pro = here[2] > near[2];
            for (int i = 0; i < near.Length; i++) near[i] = Math.Min(near[i], here[i]);
            arrived |= left || right || pro;
            if (pro || (left || right) && here[0] == here[1])
            {
                EndSearch();
                Toast(pro ? L.T("Switch Pro Controller connected.") : config.JoyConsApart ? L.T("Joy-Con connected.") : L.T("Joy-Con connected: they play as one controller."));
                return;
            }
            int before = linked.Count;
            if (left || here[0] > here[1]) linked.Add("L");
            if (right || here[1] > here[0]) linked.Add("R");
            if (linked.Count != before) { linkText = L.T("Now the other one. With a single Joy-Con, hold it sideways: it is ready."); ShowSearch(); }
            if (now <= searchUntil) return;
            var absent = services.Nearby.Absent;
            EndSearch();
            if (arrived) return;
            if (absent != null) Toast(L.T("Windows already knows {0}, but it did not come. If it was used with a console since, remove it in the Bluetooth settings, then search again.", absent), L.T("Bluetooth settings"), () => Process.Start("ms-settings:bluetooth"), true);
            else Toast(L.T("No Joy-Con found. Hold the small round button until the green lights run, then search again."), L.T("Search again"), Search, true);
        }

        void ShowSearch()
        {
            Get<FrameworkElement>("JoinStrip").Visibility = Searching ? Visibility.Visible : Visibility.Collapsed;
            Get<TextBlock>("JoinText").Text = linkText.Length > 0 ? linkText : L.T("Hold the small round button on the rail of each Joy-Con until its green lights run: the rest is automatic. Already used with this PC? Any button is enough.");
            Get<Ellipse>("JoinLeft").Fill = Ui.Brush(linked.Contains("L") ? "Accent" : "LineStrong");
            Get<Ellipse>("JoinRight").Fill = Ui.Brush(linked.Contains("R") ? "Accent" : "LineStrong");
            Get<Button>("Join").IsEnabled = Get<Button>("JoinHere").IsEnabled = !Searching;
        }
    }
}
