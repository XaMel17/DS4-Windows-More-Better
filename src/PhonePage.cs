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
        CheckBox usePhone;
        bool phoneAllowed, phoneAsks;
        int phonePlace; // the one of the addresses that is shown
        List<string> phoneAt = new List<string>();
        double nextPhonePlace;
        string shownPhone = "", phoneLook = "", phoneProblem = "";

        internal string PhoneLink { get { return phoneAt.Count == 0 || !pads.Phones.Runs ? "" : "http://" + phoneAt[phonePlace % phoneAt.Count] + ":" + pads.Phones.Port + "/"; } }

        void BuildPhone()
        {
            pads.Phones.Touched += (slot, held) => raw.Hold(PhoneEars - slot, held, slot);
            usePhone = Option("UsePhone", on => UsePhone(on));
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
            foreach (var s in seats.Where(x => x.Pad.IsPhone && x.Slot >= 0)) pads.Phones.Tell(s.Slot, WordsFor(s));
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
            var said = Get<TextBlock>("PhoneShake");
            said.Visibility = can.HasValue ? Visibility.Visible : Visibility.Collapsed;
            if (can.HasValue) said.Text = can.Value ? L.T("This phone vibrates through its browser. If you feel nothing, touch its screen once and check that it is not in silent mode.") : L.T("The browser of this phone can't vibrate: no iPhone can, and neither can Firefox. The edges of its screen light up instead. On Android, open the page with Chrome.");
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
            int here = seats.Count(s => s.Pad.IsPhone && !s.Gone);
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
                { "whole", L.T("Full screen") }, { "pad", L.T("Controller") }, { "buttons", L.T("8 buttons") }, { "none", L.T("No action yet") }
            };
            bool bright = accent.R * .3 + accent.G * .59 + accent.B * .11 > 128;
            pads.Phones.Page = page.Replace("{{lang}}", L.Language).Replace("{{accent}}", "#" + accent.ToString().Substring(3)).Replace("{{on}}", bright ? "#08130D" : "#FFFFFF").Replace("{{texts}}", new JavaScriptSerializer().Serialize(texts));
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
                { "sony", LeadOf(s).Setup.Kind() != PadKind.Xbox }, { "playing", s.Host != null && state == RunState.Running }, { "profile", profile.Name }, { "names", names }
            });
        }

        static string Short(string text) { return text.Length <= 28 ? char.ToUpper(text[0]) + text.Substring(1) : char.ToUpper(text[0]) + text.Substring(1, 26) + "…"; }
    }
}
