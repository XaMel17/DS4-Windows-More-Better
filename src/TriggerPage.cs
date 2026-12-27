using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace MoreBetter
{
    // Vibration in the triggers. Nothing says whether a controller has motors there: they are shaken once, and the user says what was felt.
    public partial class MainWindow
    {
        const int ReadyMs = 300, ShakeMs = 700, BetweenMs = 300;
        const byte TrialPower = 255;

        CheckBox triggerShake;
        Slider triggerPower;
        bool trying, trialAsks;
        TaskCompletionSource<int> trialAnswer;
        const int Stopped = 0, Yes = 1, No = 2, Again = 3;

        internal bool Trying { get { return trying; } }

        void BuildMotors()
        {
            triggerShake = Option("TriggerShake", AskTriggers);
            triggerPower = Get<Slider>("TriggerPower");
            triggerPower.ValueChanged += (s, e) => { if (openingProfile) return; config.Profile.TriggerPower = (int)triggerPower.Value; Tuned(); };
            Get<Button>("TrialYes").Click += (s, e) => Answer(Yes);
            Get<Button>("TrialNo").Click += (s, e) => Answer(No);
            Get<Button>("TrialAgain").Click += (s, e) => Answer(Again);
            Get<Button>("TrialStop").Click += (s, e) => StopTrial();
            Get<Button>("TriggerFind").Click += (s, e) => TryTriggers();
        }

        void OpenMotors(Profile p)
        {
            triggerShake.IsChecked = p.TriggerShake;
            triggerPower.Value = p.TriggerPower;
        }

        static bool Shakes(Seat s) { return TriggerMotors.MayFit(s.Pad) && s.Setup.Triggers == TriggerMotors.Felt; }

        void AskTriggers(bool on)
        {
            if (!on) StopTrial();
            config.Profile.TriggerShake = on;
            Tuned();
            FollowMotors();
            if (on && chosen != null && !Shakes(chosen)) TryTriggers();
        }

        void ShowMotors()
        {
            var p = config.Profile;
            var s = chosen != null && Slot >= 0 ? chosen : null;
            bool fits = s != null && TriggerMotors.MayFit(s.Pad), found = fits && Shakes(s), never = fits && s.Setup.Triggers == TriggerMotors.None;
            Get<FrameworkElement>("TriggerBox").Visibility = p.TriggerShake || trying ? Visibility.Visible : Visibility.Collapsed;
            Get<FrameworkElement>("TriggerTune").Visibility = trying ? Visibility.Collapsed : Visibility.Visible;
            Get<FrameworkElement>("TriggerTrial").Visibility = trying ? Visibility.Visible : Visibility.Collapsed;
            Get<FrameworkElement>("TrialAnswers").Visibility = trialAsks ? Visibility.Visible : Visibility.Collapsed;
            Get<TextBlock>("TriggerPowerText").Text = L.T("{0}%", p.TriggerPower);
            var find = Get<Button>("TriggerFind");
            find.Visibility = fits && !found && !trying ? Visibility.Visible : Visibility.Collapsed;
            find.Content = L.T("Try it");
            var text = Get<Hint>("TriggerState");
            int error = s != null && s.Motors != null ? s.Motors.Error : 0;
            text.Visibility = trying ? Visibility.Collapsed : Visibility.Visible;
            text.Stays = s == null || !found;
            text.Text = s == null ? L.T("Plug in the controller first.")
                : !fits ? L.T("This controller has no motor in its triggers.")
                : never ? L.T("Nothing was felt in the triggers of this controller: everything stays in the grips.")
                : !found ? L.T("Not tried yet with this controller.")
                : Simple ? L.T("Waiting for the “Completely hidden” mode, chosen in the Controllers tab.")
                : error != 0 ? L.T("The triggers can't be reached for now (error {0}): everything is felt in the grips.", error)
                : p.Sound.On ? L.T("The light vibrations of the game and its sharp sounds go to the triggers.")
                : L.T("The light vibrations of the game go to the triggers. With “Feel the sound of the game”, its shots go there too.");
            text.Foreground = Ui.Brush(error != 0 || s != null && (!fits || never || Simple) ? "Amber" : "Muted");
        }

        // Kept ready as long as the profile of the controller asks for them.
        void FollowMotors()
        {
            foreach (var s in seats)
            {
                var layer = s.Host == null ? null : s.Host.Layer;
                bool wanted = s.Host != null && !Simple && !trying && Shakes(s) && (ProfileOf(s).TriggerShake || layer != null && layer.TriggerShake);
                var old = s.Motors;
                if (wanted == (old == null)) s.Motors = wanted ? services.NewMotors() : null;
                if (s.Host != null && s.Host.Four != s.Motors) s.Host.Four = s.Motors;
                if (old != null && s.Motors == null) Task.Run((Action)old.Dispose);
            }
            if (pages[2].IsVisible) ShowMotors();
        }

        void ShowTrial(string text, bool asks)
        {
            trialAsks = asks;
            Get<TextBlock>("TrialText").Text = text;
            ShowMotors();
        }

        void Answer(int what) { var a = trialAnswer; trialAnswer = null; if (a != null) a.TrySetResult(what); }

        void StopTrial()
        {
            trying = trialAsks = false;
            Answer(Stopped);
        }

        // One trigger, then the other.
        static async Task ShakeBoth(IMotors by, PadInfo pad, byte power, Func<bool> goOn)
        {
            by.Set(pad, 0, 0, 0, 0);
            await Task.Delay(ReadyMs);
            foreach (bool left in new[] { true, false })
            {
                if (!goOn() || by.Error != 0) return;
                by.Set(pad, left ? power : (byte)0, left ? (byte)0 : power, 0, 0);
                await Task.Delay(ShakeMs);
                by.Set(pad, 0, 0, 0, 0);
                await Task.Delay(BetweenMs);
            }
        }

        async void TryTriggers()
        {
            var seat = chosen;
            if (trying || seat == null || Slot < 0 || !TriggerMotors.MayFit(seat.Pad)) return;
            var pad = seat.Pad;
            trying = true;
            FollowMotors();
            Func<bool> goOn = () => trying && seat == chosen && seat.Slot >= 0;
            int answer = Again, error = 0;
            while (answer == Again)
            {
                ShowTrial(L.T("Keep the controller in your hands: the left trigger shakes, then the right one."), false);
                var by = services.NewMotors();
                await ShakeBoth(by, pad, TrialPower, goOn);
                error = by.Error;
                await Task.Run((Action)by.Dispose);
                if (!goOn()) { answer = Stopped; break; }
                if (error != 0) { answer = No; break; }
                trialAnswer = new TaskCompletionSource<int>();
                var said = trialAnswer.Task;
                ShowTrial(L.T("Did the triggers shake, one after the other?"), true);
                answer = await said;
            }
            StopTrial();
            if (answer == Yes) { seat.Setup.Triggers = TriggerMotors.Felt; Toast(L.T("The triggers will shake")); }
            else if (error != 0) Toast(L.T("Windows can't reach the triggers of this controller (error {0}).", error), isProblem: true);
            else if (answer == No) { seat.Setup.Triggers = TriggerMotors.None; Toast(L.T("Nothing felt in the triggers: everything stays in the grips."), isProblem: true); }
            if (!Shakes(seat) && seat == chosen) config.Profile.TriggerShake = false;
            triggerShake.IsChecked = config.Profile.TriggerShake;
            SaveConfig();
            Tuned();
            FollowMotors();
        }

        // The button that tests the vibration: the triggers first, then the grips.
        async Task TestTriggers()
        {
            var s = chosen;
            var p = config.Profile;
            if (s == null || trying || !p.TriggerShake || !Shakes(s)) return;
            var mine = s.Motors == null ? services.NewMotors() : null;
            await ShakeBoth(mine ?? s.Motors, s.Pad, (byte)Math.Min(255, 255 * p.TriggerPower / 100), () => s.Slot >= 0);
            if (mine != null) await Task.Run((Action)mine.Dispose);
        }
    }
}
