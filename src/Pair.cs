using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace MoreBetter
{
    // What a controller sends goes to the game through another one: two hands, or two people, on the same virtual controller.
    public sealed class Joint : IVirtualPad
    {
        readonly object gate = new object();
        Pad now;

        public readonly Host Lead;
        public event Action<byte, byte> Rumble;
        public event Action<byte[], byte[]> Resist;

        public Joint(Host lead) { Lead = lead; lead.Add(this); }

        public Pad Now { get { lock (gate) return now; } }
        public bool UsesSlot { get { return false; } }
        public System.Windows.Media.Color? Light { get { return Lead.GameLight; } }
        public bool Submit(Pad pad, byte[] motion = null) { lock (gate) now = pad; return true; }
        internal void Shake(byte large, byte small) { var h = Rumble; if (h != null) h(large, small); }
        internal void Harden(byte[] left, byte[] right) { var h = Resist; if (h != null) h(left, right); }
        public void Dispose() { Lead.Remove(this); }
    }

    public partial class MainWindow
    {
        bool gathering;
        string saidOne = "";
        CheckBox together;
        Button togetherHere;

        bool AsOne { get { return config.Together && !Simple; } }
        List<Seat> Partners { get { return seats.Where(s => !s.Pad.IsKeys && !s.Setup.Off).ToList(); } }

        // The controller whose virtual one the game sees: itself, unless several play as one.
        Seat LeadOf(Seat s)
        {
            if (!AsOne || s.Pad.IsKeys || s.Setup.Off) return s;
            var all = Partners;
            return all.FirstOrDefault(x => x.Host != null && x.Host.Into == null) ?? all.FirstOrDefault(x => x.Host != null) ?? all.FirstOrDefault() ?? s;
        }

        void BuildTogether()
        {
            together = Option("Together", on => { var ignored = PlayTogether(on); });
            togetherHere = Get<Button>("TogetherHere");
            togetherHere.Click += async (s, e) => await PlayTogether(!AsOne);
            ShowTogether();
        }

        void ShowTogether()
        {
            together.IsChecked = config.Together;
            bool waits = config.Together && Simple;
            var help = Get<TextBlock>("TogetherHelp");
            help.Text = waits ? L.T("Waiting for the “Completely hidden” mode, chosen below.") : L.T("A friend helps you with a second controller, or you hold one in each hand. Games see only one, and each keeps its own profile.");
            help.Foreground = Ui.Brush(waits ? "Amber" : "Muted");
            bool several = Partners.Count > 1;
            togetherHere.Visibility = several ? Visibility.Visible : Visibility.Collapsed;
            togetherHere.Content = AsOne ? L.T("Separate them") : L.T("Play as one");
            Get<TextBlock>("PadHint").Text = AsOne && several ? L.T("They play as one controller, each with its own profile.") : L.T("Each controller has its own profile. Press a button to see which one it is.");
        }

        internal async Task PlayTogether(bool on)
        {
            if (Busy) { ShowTogether(); return; }
            if (on && !CanHide)
            {
                ShowTogether();
                Toast(L.T("HidHide is needed for this: it hides the real controllers, so that games see only one."), L.T("Install"), async () => await InstallAsync(Needed()), true);
                return;
            }
            bool hides = on && Simple;
            config.Together = on;
            SaveConfig();
            if (hides) await SetMode(true);
            shownPads = "";
            if (!Hold(Seen)) ShowKind();
            Look();
            if (on) Toast(Partners.Count < 2 ? L.T("Connect a second controller: it will play with the first one.") : hides ? L.T("They now play as one controller. The real ones are hidden from games for that.") : L.T("They now play as one controller."));
            UpdateStatus();
        }

        // Each one that plays goes through the first, or gets its own virtual controller back.
        async void Gather()
        {
            if (gathering || joining || state != RunState.Running) return;
            var playing = Partners.Where(s => s.Host != null).ToList();
            var lead = playing.Count > 0 ? LeadOf(playing[0]) : null;
            foreach (var s in playing.OrderBy(x => x == lead ? 0 : 1))
            {
                var h = s.Host;
                var into = LeadOf(s) == s ? null : LeadOf(s).Host;
                if (h.Into == into) continue;
                gathering = true;
                var kind = s.Setup.Kind();
                Exception error = null;
                try { await Task.Run(() => h.Replace(() => into != null ? new Joint(into) : services.NewPad(kind))); }
                catch (Exception e) { error = e; }
                gathering = false;
                if (error != null && state == RunState.Running) { Problem(error.Message); await StopAsync(); return; }
                shownPads = "";
                nextSlow = 0;
                return; // the list may have changed meanwhile: the next one at the next look
            }
            var names = AsOne && playing.Count > 1 ? string.Join(" + ", playing.Select(NameOf)) : "";
            if (names != saidOne && names.Length > 0) Over(L.T("{0} play as one controller", names), SignPad);
            saidOne = names;
        }
    }
}
