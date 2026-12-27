using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace MoreBetter
{
    // The response time, in the options: one number, and the one thing that would make it smaller.
    public partial class MainWindow
    {
        const double HalfRate = 700, SpeedCheckMs = 5000, SlowAir = 12;
        internal static int StartingMs = 2000;
        CheckBox fastResponse;
        string timedUnit = "";
        double nextPace, nextSpeedCheck, interval; // announced by the controller on its cable, in milliseconds
        Action paceAct;
        // hidusbf: in use for this controller, being explained, being set up.
        bool speedOn, speedAsked, speedTurning, speedLooking;
        string speedGuards = "", speedTold = "";

        void BuildPace()
        {
            fastResponse = Option("FastResponse", on => { config.FastResponse = Pace.Fast = on; SaveConfig(); });
            Get<Button>("PaceAct").Click += (s, e) => { if (paceAct != null) paceAct(); };
            Get<Button>("PaceSkip").Click += (s, e) => { speedAsked = false; ShowPace(); };
        }

        void UsePace() { fastResponse.IsChecked = Pace.Fast = config.FastResponse; }

        async void TimeCable(PadInfo pad)
        {
            var unit = pad == null || pad.Wireless ? "" : pad.Unit;
            if (unit == timedUnit) return;
            timedUnit = unit;
            interval = 0;
            speedOn = speedAsked = false;
            if (unit.Length == 0) return;
            bool suits = UsbSpeed.Suits(pad);
            var found = await Task.Run(() => Tuple.Create(services.CableInterval(unit), suits && services.Speed.IsOn(unit)));
            if (unit != timedUnit) return;
            interval = found.Item1;
            speedOn = found.Item2;
        }

        static string Number(double v) { return v.ToString(v < 10 ? "0.00" : "0.0", System.Globalization.CultureInfo.CurrentCulture); }

        // From the hand to the game, on average: a press waits for half the time between two messages, then for the tool. Below 0 when it isn't known.
        internal static double Reaction(double rate, double interval, double added)
        {
            double between = rate > 0 ? 1000 / rate : interval;
            return between <= 0 || added < 0 ? -1 : between / 2 + added;
        }

        void ShowPace()
        {
            var pad = Seen;
            TimeCable(pad);
            var h = host;
            bool phone = pad != null && pad.IsPhone;
            double rate = h != null ? h.Rate : 0, air = phone ? pads.Phones.DelayOf(Slot) : -1;
            double total = h == null ? -1 : phone ? (air < 0 ? -1 : air + Math.Max(0, h.Delay)) : Reaction(rate, interval, Simple ? 0 : h.Delay);
            Get<TextBlock>("PaceTotal").Text = total < 0 ? "-" : Number(total) + " ms";
            Get<Hint>("PaceHelp").Stays = total < 0;
            Get<Hint>("PaceHelp").Text = pad == null ? L.T("Not plugged in") : h == null ? L.T("Start the tool to measure it.")
                : phone ? L.T("Measured live, from the phone to the game. The game itself and the screen add their own.")
                : total < 0 ? L.T("Turn a stick in circles for a few seconds to measure it.") : L.T("Measured live, from the controller to the game. The game itself and the screen add their own.");

            string act;
            paceAct = null;
            var tip = PaceTip(pad, rate, out act);
            Get<TextBlock>("PaceTip").Text = tip;
            Get<FrameworkElement>("PaceRow").Visibility = tip.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            var button = Get<Button>("PaceAct");
            button.Visibility = act.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            button.Content = act;
            Get<Button>("PaceSkip").Visibility = act.Length > 0 && speedAsked ? Visibility.Visible : Visibility.Collapsed;
        }

        // The one thing that would help this controller, or why nothing does.
        string PaceTip(PadInfo pad, double rate, out string act)
        {
            act = "";
            if (speedTurning) return L.T("One moment: the controller goes off, then comes back.");
            if (pad == null) return "";
            if (pad.IsPhone) return pads.Phones.DelayOf(Slot) < SlowAir ? "" : L.T("Most of it is the Wi-Fi. The 5 GHz network of your box helps, and so does this PC on a network cable. Or turn on the mobile hotspot of Windows and connect the phone to it: nothing stands between them any more.");
            if (pad.IsGameSir && Models.IsG7Pro(pad.Pid))
            {
                if (pad.IsGeneric) return L.T("Over Bluetooth, this controller sends about 260 messages per second. With its cable or its receiver, it goes up to 1000.");
                if (DirectGyro.InXboxMode(pad) && config.DirectGyro)
                {
                    act = L.T("Turn the gyroscope off");
                    paceAct = () => UseDirect(false);
                    return config.Profiles.Any(p => p.HasMotion()) ? L.T("Its gyroscope only works in a mode limited to 500 messages per second. Without it, this controller goes up to 1000, but your movement settings do nothing. Its rear buttons then need a key given in GameSir Nexus.")
                        : L.T("Its gyroscope only works in a mode limited to 500 messages per second, and none of your profiles uses it. Without it, this controller goes up to 1000. Its rear buttons then need a key given in GameSir Nexus.");
                }
                if (DirectGyro.InXboxMode(pad)) return L.T("This controller is in Xbox mode, limited to 500 messages per second. Hold its Xbox and Share buttons for 3 seconds: it goes up to 1000.");
                return rate > 0 && rate < HalfRate ? L.T("Choose 1000 Hz in GameSir Nexus, then close Nexus.") : "";
            }
            if (UsbSpeed.Suits(pad)) return SpeedTip(pad, out act);
            if (pad.IsNintendo) return L.T("Switch controllers send few messages, and nothing changes that.");
            if (pad.Vid == Models.Microsoft && !pad.IsVague) return L.T("Xbox controllers are made this way: there is nothing to gain here.");
            return "";
        }

        string SpeedTip(PadInfo pad, out string act)
        {
            act = "";
            var unit = pad.Unit;
            if (speedOn)
            {
                act = L.T("Back to normal");
                paceAct = () => { var ignored = TurnSpeed(unit, false); };
                return L.T("hidusbf is in use on this USB port: 1000 messages per second instead of 250.");
            }
            if (interval < UsbSpeed.Slow) return "";
            if (!services.Speed.Possible) return L.T("This controller is quicker without its cable: about 800 messages per second over Bluetooth, instead of 250.");
            if (!speedAsked)
            {
                act = L.T("Go to 1000");
                paceAct = () => { speedAsked = true; speedGuards = string.Join(", ", services.Speed.AntiCheats()); ShowPace(); };
                return L.T("On its cable, this controller sends 250 messages per second. It can send 1000 with a small driver, or about 800 over Bluetooth with nothing to install.");
            }
            act = L.T("Install");
            paceAct = () => { speedAsked = false; var ignored = TurnSpeed(unit, true); };
            return L.T("The tool installs hidusbf, a free driver by SweetLow, for this controller only. If it doesn't help, everything is put back. An anti-cheat can block this driver or refuse to start a game: go back to normal if that happens.")
                + (speedGuards.Length > 0 ? " " + L.T("Found on this PC: {0}. Better not to install it here.", speedGuards) : "");
        }

        async Task TurnSpeed(string unit, bool on)
        {
            if (speedTurning) return;
            speedTurning = true;
            ShowPace();
            string problem = null;
            int error = 0;
            try { error = await Task.Run(() => services.Speed.Turn(unit, on)); }
            catch (Exception e) { problem = L.T("{0} was not installed: {1}", UsbSpeed.Package.Name, e.Message); }
            speedTurning = false;
            timedUnit = "";
            if (problem != null) Toast(problem, isProblem: true);
            else if (error == 0) Toast(on ? L.T("Done: the controller is now asked for 1000 messages per second.") : L.T("Done: this controller is back to normal."));
            else Toast(error == MouseSide.Cancelled ? L.T("Windows needs your permission: nothing was changed.")
                : error == UsbSpeed.NoGain ? L.T("This controller is not quicker with it: everything was put back.")
                : error == UsbSpeed.NotBack ? L.T("The controller did not start with this driver: everything was put back. Unplug it and plug it back in if needed.")
                : on ? L.T("Windows refused this driver (error {0}): nothing was changed.", error) : L.T("Windows could not do it (error {0}).", error), isProblem: true);
            ShowPace();
        }

        // A controller whose driver is blocked doesn't work at all, and no other page would say why.
        async void WatchSpeed(double now)
        {
            if (now < nextSpeedCheck || speedTurning || speedLooking) return;
            nextSpeedCheck = now + SpeedCheckMs;
            speedLooking = true;
            var stuck = await Task.Run(() =>
            {
                var first = services.Speed.Stuck();
                if (first.Count == 0) return "";
                System.Threading.Thread.Sleep(StartingMs); // it may only be starting
                return services.Speed.Stuck().Intersect(first).FirstOrDefault() ?? "";
            });
            speedLooking = false;
            if (stuck == speedTold) return;
            speedTold = stuck;
            if (stuck.Length > 0) Toast(L.T("hidusbf is blocked on this PC, perhaps by an anti-cheat: your controller can't start."), L.T("Back to normal"), () => { speedTold = ""; var ignored = TurnSpeed(stuck, false); }, true);
        }
    }
}
