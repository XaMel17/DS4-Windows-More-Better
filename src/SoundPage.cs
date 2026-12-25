using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MoreBetter
{
    public partial class MainWindow
    {
        GameSound sound;
        CheckBox soundOn;
        Slider soundPower, soundSmall;
        ScaleTransform soundLevel;

        internal static int ReadShell()
        {
            int id;
            GetWindowThreadProcessId(GetShellWindow(), out id);
            return id;
        }

        void BuildSound()
        {
            sound = services.NewSound();
            sound.Front = services.FrontProcess;
            soundOn = Option("SoundOn", on => { config.Profile.Sound.On = on; Tuned(); FollowSound(); });
            soundPower = Get<Slider>("SoundPower");
            soundSmall = Get<Slider>("SoundSmall");
            soundPower.ValueChanged += (s, e) => { if (openingProfile) return; config.Profile.Sound.Power = (int)soundPower.Value; Tuned(); };
            soundSmall.ValueChanged += (s, e) => { if (openingProfile) return; config.Profile.Sound.Small = (int)soundSmall.Value; Tuned(); };
            soundLevel = new ScaleTransform(0, 1);
            Get<FrameworkElement>("SoundLevel").RenderTransform = soundLevel;
        }

        void OpenSound(SoundSettings s)
        {
            soundOn.IsChecked = s.On;
            soundPower.Value = s.Power;
            soundSmall.Value = s.Small;
        }

        void ShowSound()
        {
            var s = config.Profile.Sound;
            var from = s.On ? null : LenderOf(chosen);
            Get<FrameworkElement>("SoundTune").Visibility = s.On ? Visibility.Visible : Visibility.Collapsed;
            Get<FrameworkElement>("SoundBox").Visibility = s.On || from != null ? Visibility.Visible : Visibility.Collapsed;
            Get<TextBlock>("SoundPowerText").Text = L.T("{0}%", s.Power);
            Get<TextBlock>("SoundSmallText").Text = L.T("{0}%", s.Small);
            bool bad = sound.Failure != null && state == RunState.Running;
            var text = Get<TextBlock>("SoundState");
            var name = sound.Heard > 0 ? services.ProcessName(sound.Heard) : "";
            text.Text = from != null ? L.T("It plays with {0}, and feels the sound like it.", NameOf(from))
                : Simple ? L.T("Waiting for the “Completely hidden” mode, chosen in the Controllers tab.")
                : state != RunState.Running ? L.T("Click Start, then go to your game.")
                : bad ? L.T("The sound can't be heard: {0}", sound.Failure.Message)
                : name.Length == 0 ? L.T("Go to your game: its sound will be felt.")
                : sound.Whole ? L.T("This version of Windows can't separate the sounds: all those of the PC are felt.")
                : L.T("Listening to {0}.", name);
            text.Foreground = Ui.Brush(bad || Simple ? "Amber" : "Muted");
        }

        static SoundSettings SoundOf(MainWindow w, Seat s) { return ((s.Host == null ? null : s.Host.Layer) ?? w.ProfileOf(s)).Sound; }

        // Controllers that play as one feel the same game: one profile that asks for the sound is enough.
        Seat LenderOf(Seat s)
        {
            if (s == null || !AsOne || !Partners.Contains(s) || ProfileOf(s).Vibration == 0) return null;
            var lead = LeadOf(s);
            return Partners.Where(x => x != s).OrderBy(x => x == lead ? 0 : 1).FirstOrDefault(x => SoundOf(this, x).On);
        }

        // Windows is only listened to while a controller needs it.
        void FollowSound()
        {
            bool any = false;
            foreach (var s in seats.Where(x => x.Host != null))
            {
                var from = LenderOf(s);
                s.Host.Lent = from == null ? null : SoundOf(this, from);
                any |= s.Slot >= 0 && !s.Pad.IsKeys && (from != null || SoundOf(this, s).On);
            }
            sound.Wanted = any && state == RunState.Running && !Simple;
            if (pages[2].IsVisible) ShowSound();
        }

        // The strongest of the two motors, as they turn now.
        void TickSound()
        {
            var s = config.Profile.Sound;
            if (s.On) soundLevel.ScaleX = Math.Max(s.Motor(sound.Deep), s.Motor(sound.Sharp)) / 255.0;
        }
    }
}
