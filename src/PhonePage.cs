using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MoreBetter
{
    // A phone that plays like any other controller: a switch, a code to photograph, and nothing to install.
    public partial class MainWindow
    {
        const int PhoneEars = -300;
        const double PhonePlaceMs = 5000;
        CheckBox usePhone, useDesk;
        PhoneDesk phoneDesk;
        bool phoneAllowed, phoneAsks;
        int phonePlace; // the one of the addresses that is shown
        List<string> phoneAt = new List<string>();
        double nextPhonePlace;
        string shownPhone = "", phoneLook = "", phoneProblem = "";

        internal string PhoneLink { get { return phoneAt.Count == 0 || !pads.Phones.Runs ? "" : "http://" + phoneAt[phonePlace % phoneAt.Count] + ":" + pads.Phones.Port + "/"; } }

        void BuildPhone()
        {
            pads.Phones.Touched += (slot, held) => raw.Hold(PhoneEars - slot, held, slot);
            pads.Phones.Papers = () => PhonePapers.Of(services.Folder, services.PhoneAddresses);
            pads.Phones.LookOf = (id, about) => config.Phone.LookOf(id, about);
            pads.Phones.Arranged += (id, about, places) => Dispatcher.BeginInvoke(new Action(() => { config.Phone.Keep(id, about, places); SaveConfig(); }));
            usePhone = Option("UsePhone", on => UsePhone(on));
            phoneDesk = new PhoneDesk(services.NewHands());
            pads.Phones.Typed += (slot, text) => { if (text == null) phoneDesk.Release(slot); else phoneDesk.Hear(slot, text); };
            pads.Phones.DeskAsked += slot => Dispatcher.BeginInvoke(new Action(AskDesk));
            pads.Phones.MayType = config.Phone.Desk;
            useDesk = Option("UseDesk", on => UseDesk(on));
            Get<Button>("AllowPhone").Click += async (s, e) => await LetPhonesIn();
            Get<Button>("OtherAddress").Click += (s, e) => { phonePlace++; ShowPhone(); };
            Get<Button>("NewPhoneKey").Click += (s, e) => ChangePhoneKey();
            if (config.Phone.On) OpenPhone();
            ShowPhone();
        }

        internal void UsePhone(bool on)
        {
            config.Phone.On = on;
            SaveConfig();
            if (on) OpenPhone(); else pads.Phones.Stop();
            nextSlow = nextPhonePlace = 0;
            ShowPhone();
        }

        internal void UseDesk(bool on)
        {
            config.Phone.Desk = pads.Phones.MayType = on;
            SaveConfig();
            nextSlow = 0;
            ShowPhone();
        }

        void AskDesk()
        {
            if (config.Phone.Desk) return;
            Toast(L.T("A phone wants to be the mouse and the keyboard of this PC."), L.T("Allow"), () => UseDesk(true));
        }

        // Windows would ask its own question if the tool listened to the network before it is allowed to.
        void OpenPhone()
        {
            if (config.Phone.Key.Length == 0) { config.Phone.Key = PhoneSetup.NewKey(); SaveConfig(); }
            DressPhone();
            phoneProblem = "";
            phoneAllowed = services.PhonesMayEnter();
            if (phoneAllowed && !pads.Phones.Start(services.PhoneDoor, config.Phone.Key)) phoneProblem = L.T("The ports {0} to {1} of this PC are already used by other programs.", Phones.FirstPort, Phones.LastPort);
        }

        internal async Task LetPhonesIn()
        {
            if (phoneAsks) return;
            phoneAsks = true;
            ShowPhone();
            int answer = await Task.Run(services.LetPhonesIn);
            phoneAsks = false;
            if (config.Phone.On) OpenPhone();
            ShowPhone();
            if (!phoneAllowed && answer != MouseSide.Cancelled) Toast(L.T("Windows still keeps phones out. Another firewall, or a rule of your network, may decide for it."), isProblem: true);
        }

        void ChangePhoneKey()
        {
            var old = config.Phone.Key;
            Action<string> take = key => { config.Phone.Key = key; SaveConfig(); pads.Phones.Change(key); shownPhone = ""; ShowPhone(); };
            take(PhoneSetup.NewKey());
            Toast(L.T("New code: the phones that used the old one can no longer play."), L.T("Cancel"), () => take(old));
        }

        // Every 400 ms.
        void WatchPhones(double now)
        {
            if (!config.Phone.On) return;
            DressPhone();
            pads.Phones.Rest();
            foreach (var s in seats.Where(x => x.Pad.IsPhone && x.Slot >= 0)) pads.Phones.Tell(s.Slot, WordsFor(s));
            foreach (var slot in pads.Phones.Desks()) pads.Phones.Tell(slot, new JavaScriptSerializer().Serialize(new Dictionary<string, object> { { "desk", config.Phone.Desk }, { "names", new Dictionary<string, string>() } }));
            if (Seen != null && Seen.IsPhone)
            {
                Labels.Seen = Kind; // the one it plays with may have left
                Hold(Seen);
                ShowPhoneShake();
            }
            if (now >= nextPhonePlace && pages[4].IsVisible) { nextPhonePlace = now + PhonePlaceMs; FindPlaces(); }
            ShowPhone();
        }

        // Only the browser of the phone knows. See Phones.Shakes.
        void ShowPhoneShake()
        {
            var can = Seen != null && Seen.IsPhone ? pads.Phones.Shakes(Slot) : null;
            var said = Get<Hint>("PhoneShake");
            said.Visibility = can.HasValue ? Visibility.Visible : Visibility.Collapsed;
            if (!can.HasValue) return;
            said.Stays = !can.Value;
            var browser = pads.Phones.BrowserOf(Slot);
            said.Text = (browser.Length > 0 ? browser + ". " : "") + (can.Value ? L.T("This phone vibrates through its browser. If you feel nothing: touch its screen once, take it out of silent mode, and raise “Media vibration” in its sound settings.")
                : L.T("The browser of this phone can't vibrate: no iPhone can, and neither can Firefox. It hums with its speaker and lights up the edges of its screen instead. On Android, open the page with Chrome."));
        }

        async void FindPlaces()
        {
            phoneAt = await Task.Run(services.PhoneAddresses);
            ShowPhone();
        }

        void ShowPhone()
        {
            bool on = config.Phone.On, runs = pads.Phones.Runs;
            var link = PhoneLink;
            int here = seats.Count(s => s.Pad.IsPhone && !s.Gone) + pads.Phones.Desks().Count;
            useDesk.IsChecked = config.Phone.Desk;
            var now = string.Join("|", on, runs, link, config.Phone.Key, phoneAt.Count, here, phoneAllowed, phoneAsks, phoneProblem, L.Language, state);
            if (now == shownPhone) return;
            shownPhone = now;
            usePhone.IsChecked = on;
            Get<FrameworkElement>("PhoneBox").Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            if (!on) return;
            Get<FrameworkElement>("PhoneCode").Visibility = link.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            Get<QrView>("PhoneQr").Text = link.Length > 0 ? link + "#" + config.Phone.Key : "";
            Get<TextBlock>("PhoneAddress").Text = link + "#" + config.Phone.Key;
            Get<TextBlock>("PhoneThird").Text = state == RunState.Running ? L.T("3. That's it: hold the phone sideways and play.") : L.T("3. Click Start at the top of this window, then hold the phone sideways and play.");
            Get<TextBlock>("PhoneHere").Text = here == 0 ? "" : here == 1 ? L.T("1 phone connected") : L.T("{0} phones connected", here);
            Get<TextBlock>("PhoneHere").Visibility = here > 0 ? Visibility.Visible : Visibility.Collapsed;
            Get<Button>("OtherAddress").Visibility = phoneAt.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            var told = Get<TextBlock>("PhoneTold");
            told.Text = phoneAsks ? L.T("Waiting for your answer to Windows.") : !phoneAllowed ? L.T("Windows keeps phones out for now. Allow this tool to answer the devices of your own network, and nothing else.")
                : phoneProblem.Length > 0 ? phoneProblem : runs && phoneAt.Count == 0 ? L.T("This PC is not connected to any network.") : "";
            told.Visibility = told.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            var allow = Get<Button>("AllowPhone");
            allow.Visibility = phoneAllowed ? Visibility.Collapsed : Visibility.Visible;
            allow.IsEnabled = !phoneAsks;
        }

        // The page that phones open, in the language and the colours of this window.
        void DressPhone()
        {
            var accent = Palette.Get("Accent");
            var look = L.Language + accent;
            if (look == phoneLook) return;
            phoneLook = look;
            string page;
            using (var r = new StreamReader(GetType().Assembly.GetManifestResourceStream("phone.html"))) page = r.ReadToEnd();
            var texts = new Dictionary<string, string>
            {
                { "waits", L.T("Looking for the PC…") }, { "start", L.T("Click Start on the PC") }, { "wrong", L.T("This code is no longer the right one. Scan the one shown on the PC again.") },
                { "full", L.T("Four phones are already playing.") }, { "away", L.T("Disconnected from the PC.") }, { "again", L.T("Play again") }, { "turn", L.T("Turn the phone sideways to play.") },
                { "whole", L.T("Full screen") }, { "pad", L.T("Controller") }, { "buttons", L.T("8 buttons") }, { "none", L.T("No action yet") }, { "more", L.T("Settings") }, { "close", L.T("Close") },
                { "move", L.T("Move the buttons") }, { "moveHelp", L.T("Their place and their size, for this phone.") }, { "drag", L.T("Drag a button. Pinch it to change its size.") }, { "size", L.T("Size") }, { "reset", L.T("Put them back") }, { "done", L.T("Done") },
                { "desk", L.T("Mouse and keyboard") }, { "deskHelp", string.Join("\n", L.T("Slide to move the pointer, tap to click."), L.T("Two fingers: slide to scroll, tap for a right click."), L.T("Tap, then touch again and slide: drag.")) },
                { "deskAsk", L.T("On the PC, click Allow so this phone can be its mouse and keyboard. The switch is in the Controllers tab, under the code.") }, { "deskWait", L.T("Not allowed yet") }, { "connected", L.T("Connected") },
                { "left", L.T("Left click") }, { "right", L.T("Right click") }, { "type", L.T("Type on the PC") }, { "pace", L.T("Speed of the pointer") },
                { "gyro", L.T("Gyroscope") }, { "gyroHelp", L.T("Aim or steer by turning the phone. What it does is chosen on the PC, in Motion. The sticks also answer a little sooner.") }, { "edit", L.T("Edit") }, { "on", L.T("Turn on") }, { "off", L.T("Turn off") },
                { "gyroAsk", L.T("Browsers only share their movements with a protected page. Yours will show a warning, because this page comes from your PC and not from a website. Choose Advanced, then Continue.") },
                { "gyroAskApple", L.T("Browsers only share their movements with a protected page. Yours will show a warning, because this page comes from your PC and not from a website. Choose Show Details, then visit this website.") },
                { "next", L.T("Continue") }, { "cancel", L.T("Cancel") }, { "gyroTouch", L.T("Your phone wants a touch before it shares its movements.") },
                { "gyroSite", L.T("The gyroscope needs a protected page: yours will open from the website of this tool. Your browser then asks if it may reach the devices of your network. Choose Allow, that is how it finds your PC. What you play goes from the phone to the PC, never through the internet.") },
                { "mute", L.T("Gyroscope: nothing received") }, { "retry", L.T("Try again") }, { "refused", L.T("This browser was told not to share the movements of the phone. Close this page, open it again, then choose Allow.") }, { "noGyro", L.T("This phone has no gyroscope. Everything else works.") },
                { "blocked", string.Join("\n", L.T("{0} blocks the motion sensors: the PC receives no movement."), L.T("1. Open the menu of {0}, then Settings."), L.T("2. Touch Site settings, then Motion sensors, and turn them on."), L.T("3. Come back here and touch Try again.")) },
                { "nothing", L.T("No movement comes from this phone. Its browser may keep the motion sensors for itself: look at the settings for sites, or open this page with Chrome.") },
                { "vibration", L.T("Vibration") }, { "test", L.T("Test") }, { "shakes", L.T("Nothing felt? Take the phone out of silent mode, and raise “Media vibration” in its sound settings.") },
                { "still", L.T("This browser can't make the phone vibrate. No iPhone can, on Android use Chrome.") }, { "hum", L.T("Hum with the speaker instead") }, { "slow", L.T("Slow Wi-Fi") }
            };
            bool bright = accent.R * .3 + accent.G * .59 + accent.B * .11 > 128;
            pads.Phones.Page = page.Replace("{{lang}}", L.Language).Replace("{{accent}}", "#" + accent.ToString().Substring(3)).Replace("{{on}}", bright ? "#08130D" : "#FFFFFF").Replace("{{site}}", Phones.SitePage).Replace("{{texts}}", new JavaScriptSerializer().Serialize(texts));
            if (pads.Phones.Icon.Length > 0) return;
            using (var s = GetType().Assembly.GetManifestResourceStream("app.ico"))
            using (var made = new MemoryStream())
            {
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(BitmapDecoder.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.OrderByDescending(f => f.PixelWidth).First()));
                png.Save(made);
                pads.Phones.Icon = made.ToArray();
            }
        }

        // What each button of that phone does, in a few words written on it.
        string WordsFor(Seat s)
        {
            var profile = (s.Host == null ? null : s.Host.Layer) ?? ProfileOf(s);
            var map = RearOf(s);
            var read = new RearLinks(map, profile.Rules, profile.Names.Keys);
            var names = new Dictionary<string, string>();
            foreach (var r in profile.Rules.Where(r => r.Enabled && r.While.Length == 0 && Rule.Parts(r.Source).Length == 1))
            {
                var signal = read.Mine(r.Source);
                var button = Labels.IsPad(signal) ? signal.Substring(4) : Models.OwnRearName(signal);
                if (button == null || names.ContainsKey(button)) continue;
                string own;
                names[button] = Short(!Labels.IsPad(signal) && profile.Names.TryGetValue(r.Source, out own) ? own : Labels.Action(r, true));
            }
            return new JavaScriptSerializer().Serialize(new Dictionary<string, object>
            {
                { "sony", LeadOf(s).Setup.Kind() != PadKind.Xbox }, { "playing", s.Host != null && state == RunState.Running }, { "profile", profile.Name }, { "names", names }, { "desk", config.Phone.Desk }
            });
        }

        static string Short(string text) { return text.Length <= 28 ? char.ToUpper(text[0]) + text.Substring(1) : char.ToUpper(text[0]) + text.Substring(1, 26) + "…"; }
    }
}
