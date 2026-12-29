using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace MoreBetter
{
    public partial class MainWindow
    {
        // Installed, but Windows must restart before they work.
        readonly HashSet<string> waitingRestart = new HashSet<string>();
        string driverNote = "", closedNote = ""; // what it is about, whatever the language
        readonly Dictionary<string, Hint> driverTexts = new Dictionary<string, Hint>();
        readonly Dictionary<string, RadioButton> themeTiles = new Dictionary<string, RadioButton>(), accentTiles = new Dictionary<string, RadioButton>(), backTiles = new Dictionary<string, RadioButton>();
        // Hue, strength and light of the background: black and white would forget the first two.
        double[] tint = { 0, 0, 0 };
        HueStrip backHue, backShade;
        const double Darkest = .02, Lightest = .98;
        readonly Dictionary<string, RadioButton> lightTiles = new Dictionary<string, RadioButton>();
        HueStrip hue, lightHue;
        Driver installing;
        string installText = "";
        bool hadBus, couldHide, restarting;

        bool HasBus { get { return services.HasBus() && !waitingRestart.Contains(Driver.ViGEmBus.Name); } }
        bool CanHide { get { return services.CanHide() && !waitingRestart.Contains(Driver.HidHide.Name); } }
        // PS5 was clicked, but it isn't ready.
        bool wantsPs5;
        PadKind Kind { get { return chosen != null ? LeadOf(chosen).Setup.Kind() : new PadSetup { PlayStation = config.PlayStation, DualSense = config.DualSense }.Kind(); } }
        internal bool Installing { get { return installing != null; } }

        void BuildOptions()
        {
            Get<RadioButton>("KindXbox").Click += async (s, e) => await SetKind(PadKind.Xbox);
            Get<RadioButton>("KindPlayStation").Click += async (s, e) => await SetKind(PadKind.PlayStation);
            Get<RadioButton>("KindDualSense").Click += async (s, e) => await SetKind(PadKind.DualSense);
            Get<Button>("InstallPs5").Click += async (s, e) => await InstallPs5();
            Get<Button>("SkipPs5").Click += (s, e) => { wantsPs5 = false; ShowMode(); };
            Get<Button>("NoteClose").Click += (s, e) => { closedNote = driverNote; ShowDriverNote(); };
            Get<Button>("InstallDrivers").Click += async (s, e) => await InstallAsync(Needed());
            Get<Button>("SkipHidHide").Click += async (s, e) => { await SetMode(false); ShowMode(); };
            Get<Button>("BackUp").Click += (s, e) => BackUp();
            Get<Button>("Restore").Click += (s, e) => RestoreMenu((Button)s);
            Get<Button>("CopyReport").Click += async (s, e) => await CopyReport();
            BuildAppearance();
            BuildLight();
        }

        // The settings that live outside this window.
        void UseSettings()
        {
            Labels.Given = () => config.Profile.Names;
            Labels.Kept = signal => links.Kept(signal);
            Labels.Seen = Kind;
            pads.Learn(config.Layouts);
            L.Use(config.Language);
            Palette.Apply(config.Theme, config.Accent, config.Background);
            DressOver();
        }

        async Task Restart()
        {
            restarting = true;
            await StopAsync();
            restarting = false;
            if (state == RunState.Stopped && !closeWhenReady) await StartAsync();
        }

        internal async Task SetKind(PadKind kind)
        {
            wantsPs5 = kind == PadKind.DualSense && kind != Kind && (MissingForPs5().Any() || Ps5Waits);
            if (Kind == kind || Busy || wantsPs5) { ShowMode(); if (wantsPs5) Get<FrameworkElement>("Ps5Box").BringIntoView(); return; }
            Labels.Seen = kind;
            bool playStation = kind != PadKind.Xbox, dualSense = kind == PadKind.DualSense;
            var seen = chosen != null ? LeadOf(chosen) : null;
            if (seen != null) { seen.Setup.PlayStation = playStation; seen.Setup.DualSense = dualSense; }
            if (!Several) { config.PlayStation = playStation; config.DualSense = dualSense; } // also for the next controller
            SaveConfig();
            if (!Hold(Seen)) Localize();
            var h = seen != null ? seen.Host : null;
            if (state != RunState.Running || h == null) return;
            state = RunState.Busy;
            busyText = L.T("Creating the virtual controller.");
            UpdateStatus();
            Exception error = null;
            try { await Task.Run(() => h.Replace(() => services.NewPad(kind))); }
            catch (Exception e) { error = e; }
            if (error == null) { Ready(RunState.Running); return; }
            state = RunState.Running;
            Problem(error.Message);
            await StopAsync();
        }

        void ShowKind()
        {
            ShowLight();
            var kind = Kind;
            Get<RadioButton>("KindXbox").IsChecked = kind == PadKind.Xbox && !wantsPs5;
            Get<RadioButton>("KindPlayStation").IsChecked = kind == PadKind.PlayStation && !wantsPs5;
            Get<RadioButton>("KindDualSense").IsChecked = kind == PadKind.DualSense || wantsPs5;
            ShowPs5();
            Get<TextBlock>("KindTitle").Text = Several && LeadOf(chosen) == chosen && !(AsOne && Partners.Count > 1) ? L.T("{0}: seen by games as", NameOf(chosen)) : L.T("Controller seen by games");
            Get<TextBlock>("KindHelp").Visibility = wantsPs5 ? Visibility.Collapsed : Visibility.Visible;
            Get<TextBlock>("KindHelp").Text = kind == PadKind.Xbox ? L.T("Works with almost every PC game.")
                : (kind == PadKind.DualSense ? L.T("Games see a DualSense, with its symbols, its light and the effects of its triggers. Still new: choose PS4 if a game doesn't react.")
                : Labels.HeldPlayStation ? L.T("Games see a DualShock 4, with its gyroscope and touchpad.") : L.T("Games see a DualShock 4 and show its symbols: A becomes ✕, B ○, X ☐, Y △.")) + (Simple ? " " + L.T("In simple mode, they still see your real controller as well: “Completely hidden” works better.") : "");
        }

        IEnumerable<Driver> MissingForPs5()
        {
            if (!services.Viiper.HasServer) yield return Viiper.Server;
            if (!services.Viiper.HasDriver && !Ps5Waits) yield return Viiper.Plug;
        }

        bool Ps5Waits { get { return waitingRestart.Contains(Viiper.Plug.Name); } }

        void ShowPs5()
        {
            Get<FrameworkElement>("Ps5Box").Visibility = wantsPs5 ? Visibility.Visible : Visibility.Collapsed;
            if (!wantsPs5) return;
            var missing = MissingForPs5().ToList();
            bool now = installing != null && (installing == Viiper.Server || installing == Viiper.Plug), ask = missing.Count > 0 && installing == null;
            Get<TextBlock>("Ps5Text").Text = now ? installText : missing.Count == 0 ? L.T("Restart Windows, then choose PS5 here.") : L.T("PS5 also needs: {0}", string.Join(" + ", missing.Select(d => d.Name)));
            Get<TextBlock>("Ps5Help").Text = L.T("VIIPER makes the controller, usbip-win2 plugs it into Windows. This driver is recent: during the installation all USB devices restart, then Windows must restart too. Save your work first. Some games with an anti-cheat may refuse it.")
                + " " + L.T("The tool downloads the official version ({0} MB) and checks it, then Windows asks for your permission.", missing.Sum(d => d.Megabytes).ToString("0", L.Culture));
            Get<FrameworkElement>("Ps5Help").Visibility = ask ? Visibility.Visible : Visibility.Collapsed;
            Get<FrameworkElement>("InstallPs5").Visibility = ask ? Visibility.Visible : Visibility.Collapsed;
            Get<FrameworkElement>("SkipPs5").Visibility = now ? Visibility.Collapsed : Visibility.Visible;
        }

        async Task InstallPs5()
        {
            await InstallAsync(MissingForPs5());
            if (wantsPs5 && !Ps5Waits && !MissingForPs5().Any()) await SetKind(PadKind.DualSense);
        }

        IEnumerable<Driver> Needed()
        {
            if (!services.HasBus() && !waitingRestart.Contains(Driver.ViGEmBus.Name)) yield return Driver.ViGEmBus;
            if (!services.CanHide() && !waitingRestart.Contains(Driver.HidHide.Name) && config.HideRealController) yield return Driver.HidHide;
        }

        void ShowDriverNote()
        {
            var needed = Needed().ToList();
            var text = installing != null ? installText
                : needed.Count == 2 ? L.T("Two drivers are missing: ViGEmBus creates the virtual controller, HidHide hides the real one.")
                : needed.Contains(Driver.ViGEmBus) ? L.T("ViGEmBus is missing: it creates the virtual controller that games see.")
                : needed.Count == 1 ? L.T("HidHide is missing: without it, games also see your real controller.")
                : waitingRestart.Count > 0 ? L.T("Restart Windows to finish installing {0}.", string.Join(" + ", waitingRestart)) : "";
            // Closed until there is something else to say, or until the tool is opened again.
            driverNote = installing != null ? "" : string.Join("+", needed.Select(d => d.Name)) + "|" + string.Join("+", waitingRestart);
            if (installing != null) closedNote = "";
            Get<FrameworkElement>("DriverNote").Visibility = text.Length > 0 && (installing != null || driverNote != closedNote) ? Visibility.Visible : Visibility.Collapsed;
            Get<Button>("NoteClose").Visibility = installing == null ? Visibility.Visible : Visibility.Collapsed;
            Get<TextBlock>("DriverNoteText").Text = text;
            Get<TextBlock>("DriverNoteHelp").Visibility = needed.Count > 0 && installing == null ? Visibility.Visible : Visibility.Collapsed;
            Get<TextBlock>("DriverNoteHelp").Text = L.T("The tool downloads the official version ({0} MB) and checks it, then Windows asks for your permission.", needed.Sum(d => d.Megabytes).ToString("0", L.Culture));
            var install = Get<Button>("InstallDrivers");
            install.Visibility = needed.Count > 0 && installing == null ? Visibility.Visible : Visibility.Collapsed;
            install.Content = needed.Count == 2 ? L.T("Install both") : L.T("Install");
            Get<Button>("SkipHidHide").Visibility = install.Visibility == Visibility.Visible && !needed.Contains(Driver.ViGEmBus) ? Visibility.Visible : Visibility.Collapsed;
        }

        void BuildDrivers()
        {
            hadBus = HasBus;
            couldHide = CanHide;
            var list = Get<StackPanel>("DriverList");
            list.Children.Clear();
            driverTexts.Clear();
            DriverRow(list, Driver.ViGEmBus, L.T("Creates the virtual controller that games see."), services.HasBus());
            DriverRow(list, Driver.HidHide, L.T("Hides the real controller. Not needed in simple mode."), services.CanHide());
            if (services.Viiper.HasServer || Ps5Waits || Kind == PadKind.DualSense)
            {
                DriverRow(list, Viiper.Server, L.T("Makes the PS5 controller."), services.Viiper.HasServer);
                DriverRow(list, Viiper.Plug, L.T("Plugs the PS5 controller into Windows."), services.Viiper.HasDriver);
            }
            ShowDriverNote();
        }

        void DriverRow(Panel list, Driver driver, string use, bool there)
        {
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 6) };
            bool restart = waitingRestart.Contains(driver.Name);
            if (!there && !restart)
            {
                var get = new Button { Style = Ui.Res<Style>("Button"), Content = L.T("Install"), Tag = "\uE896", IsEnabled = installing == null };
                get.Click += async (s, e) => await InstallAsync(new[] { driver });
                var page = new Button { Style = Ui.Res<Style>("Quiet"), Content = L.T("Official page"), ToolTip = driver.Page, Margin = new Thickness(0, 0, 4, 0) };
                page.Click += (s, e) => Process.Start(driver.Page);
                foreach (var b in new[] { get, page }) { DockPanel.SetDock(b, Dock.Right); row.Children.Add(b); }
            }
            var icon = Ui.Icon(there && !restart ? "\uE73E" : "\uE7BA", there && !restart ? "Accent" : "Amber");
            icon.Margin = new Thickness(0, 0, 12, 0);
            row.Children.Add(icon);
            var texts = new StackPanel();
            texts.Children.Add(new TextBlock { Text = restart ? L.T("{0}: restart Windows to finish", driver.Name) : there ? L.T("{0}: installed", driver.Name) : L.T("{0}: missing", driver.Name) });
            var help = driverTexts[driver.Name] = new Hint { Text = installing == driver ? installText : use, Stays = installing == driver, Style = Ui.Res<Style>("Help") };
            texts.Children.Add(help);
            row.Children.Add(texts);
            list.Children.Add(row);
        }

        void ShowInstall(Driver driver, InstallStep step, double part)
        {
            if (installing != driver) return;
            var text = step == InstallStep.Download ? L.T("Downloading {0}: {1}%", driver.Name, Math.Floor(part * 100)) : step == InstallStep.Check ? L.T("Checking {0}…", driver.Name) : L.T("Installing {0}. Accept the Windows prompt, then wait a moment.", driver.Name);
            if (text == installText) return;
            installText = text;
            Hint row;
            if (driverTexts.TryGetValue(driver.Name, out row)) { row.Text = text; row.Stays = true; }
            ShowDriverNote();
            ShowPs5();
        }

        internal async Task InstallAsync(IEnumerable<Driver> wanted)
        {
            if (installing != null) return;
            var list = wanted.ToList();
            HideToast();
            string problem = null;
            Driver failed = null;
            foreach (var driver in list)
            {
                var d = driver;
                installing = d;
                installText = L.T("Downloading {0}: {1}%", d.Name, 0);
                BuildDrivers();
                ShowPs5();
                try
                {
                    bool restart = await Task.Run(() => services.Installer.Install(d, (step, part) => Dispatcher.BeginInvoke(new Action(() => ShowInstall(d, step, part)))));
                    if (restart) waitingRestart.Add(d.Name);
                }
                catch (OperationCanceledException) { problem = L.T("Installation of {0} cancelled.", d.Name); }
                catch (Exception e) { problem = L.T("{0} was not installed: {1}", d.Name, e.Message); failed = d; }
                if (problem != null) break;
            }
            installing = null;
            if (failed != null) Toast(problem, L.T("Official page"), () => Process.Start(failed.Page), true);
            else if (problem != null) Toast(problem, isProblem: true);
            else Toast(waitingRestart.Count > 0 ? L.T("Restart Windows to finish installing {0}.", string.Join(" + ", waitingRestart)) : L.T("Installed: {0}", string.Join(" + ", list.Select(d => d.Name))));
            await DriversChanged();
        }

        // Also reached when a driver is installed or removed outside the tool.
        async Task DriversChanged()
        {
            BuildDrivers();
            ShowMode();
            BuildRules();
            UpdateStatus();
            if (state == RunState.Running && wantHidden == Simple) await Restart();
        }

        void BuildAppearance()
        {
            var themes = Get<Panel>("ThemeList");
            foreach (var theme in Palette.Themes)
            {
                var t = theme;
                var look = new StackPanel();
                look.Children.Add(new ThemePreview(t) { Width = 92, Height = 58 });
                look.Children.Add(new TextBlock { Style = Ui.Res<Style>("Help"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 5, 0, 1) });
                var tile = themeTiles[t.Id] = new RadioButton { Style = Ui.Res<Style>("Tile"), GroupName = "Theme", Content = look, Margin = new Thickness(0, 0, 6, 0) };
                tile.Click += (s, e) => { config.Theme = t.Id; config.Background = ""; Recolour(); };
                themes.Children.Add(tile);
            }
            FillSpots("BackList", backTiles, Palette.Backgrounds, "Background", c => config.Background = c);
            FillSpots("AccentList", accentTiles, Palette.Accents, "Accent", c => config.Accent = c);
            backHue = Get<HueStrip>("BackHue");
            backShade = Get<HueStrip>("BackShade");
            backHue.Picked += h => Tint(h, tint[1] < .2 ? .45 : tint[1], Math.Max(.1, Math.Min(.92, tint[2])));
            backShade.Picked += v => Tint(tint[0], tint[1], Darkest + v / 359 * (Lightest - Darkest));
            hue = Get<HueStrip>("Hue");
            hue.Picked += h => { config.Accent = Palette.Text(Palette.FromHue(h)); Recolour(); };
        }

        void FillSpots(string list, Dictionary<string, RadioButton> tiles, string[] colors, string group, Action<string> choose)
        {
            foreach (var color in new[] { "" }.Concat(colors))
            {
                var c = color;
                var spot = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(7) };
                if (group == "Background") { spot.BorderBrush = Ui.Brush("LineStrong"); spot.BorderThickness = new Thickness(1); }
                if (c.Length > 0) spot.Background = new SolidColorBrush(Palette.Parse(c));
                var tile = tiles[c] = new RadioButton { Style = Ui.Res<Style>("Tile"), GroupName = group, Content = spot };
                tile.Click += (s, e) => { choose(c); Recolour(); };
                Get<Panel>(list).Children.Add(tile);
            }
        }

        void Tint(double h, double strength, double light)
        {
            tint = new[] { h, strength, light };
            config.Background = Palette.Text(Palette.FromHue(h, strength, light));
            Recolour();
        }

        void Recolour()
        {
            Palette.Apply(config.Theme, config.Accent, config.Background);
            DressOver();
            ShowAppearance();
            ColourCaption();
            saveTimer.Stop();
            saveTimer.Start();
        }

        void ShowAppearance()
        {
            foreach (var t in Palette.Themes)
            {
                var tile = themeTiles[t.Id];
                tile.IsChecked = config.Theme == t.Id;
                ((TextBlock)((Panel)tile.Content).Children[1]).Text = L.T(t.Name);
                AutomationProperties.SetName(tile, L.T(t.Name));
            }
            ShowSpots(accentTiles, config.Accent, Palette.Find(config.Theme).Accent);
            ShowSpots(backTiles, config.Background, Palette.Find(config.Theme).Bg);
            var back = Palette.Get("Bg");
            if (Palette.FromHue(tint[0], tint[1], tint[2]) != back) tint = Palette.Split(back);
            backHue.Hue = backTiles.ContainsKey(config.Background) ? -1 : tint[0];
            backShade.Show(part => Palette.FromHue(tint[0], tint[1], Darkest + part * (Lightest - Darkest)));
            backShade.Hue = Math.Max(0, Math.Min(359, (tint[2] - Darkest) / (Lightest - Darkest) * 359));
            if (accentTiles.ContainsKey(config.Accent)) hue.Hue = -1;
            else if (hue.Hue < 0 || Palette.Text(Palette.FromHue(hue.Hue)) != config.Accent) hue.Hue = Palette.Hue(Palette.Parse(config.Accent));
        }

        internal static void ShowSpots(Dictionary<string, RadioButton> tiles, string now, string own)
        {
            foreach (var a in tiles)
            {
                a.Value.IsChecked = now == a.Key || a.Key.Length == 0 && now == own;
                a.Value.Visibility = a.Key == own ? Visibility.Collapsed : Visibility.Visible; // already the first one
                a.Value.ToolTip = a.Key.Length == 0 ? L.T("Colour of the theme") : null;
                AutomationProperties.SetName(a.Value, a.Key.Length == 0 ? L.T("Colour of the theme") : L.T("Colour {0}", a.Key));
            }
            ((Border)tiles[""].Content).Background = new SolidColorBrush(Palette.Parse(own));
        }

        // Pure colours: a light has no use for soft ones. Empty leaves the controller alone, black turns the light off.
        static readonly string[] Lights = { "", "#0040FF", "#00C0FF", "#00FF50", "#FFB000", "#FF4000", "#FF0000", "#FF0090", "#8000FF", "#FFFFFF", "#000000", LightShow.Battery, LightShow.Rainbow, LightShow.Game };

        void BuildLight()
        {
            var list = Get<Panel>("LightList");
            foreach (var color in Lights)
            {
                var c = color;
                var spot = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1.5), BorderBrush = Ui.Brush("LineStrong") };
                if (c == LightShow.Rainbow) spot.Background = new LinearGradientBrush(new GradientStopCollection(Enumerable.Range(0, 7).Select(i => new GradientStop(Palette.FromHue(i * 60 % 360, 1, .5), i / 6.0))), 0);
                else if (c.Length > 0 && !LightShow.Moves(c)) spot.Background = new SolidColorBrush(Palette.Parse(c));
                else { var none = Ui.Icon(c == LightShow.Battery ? "\uE83F" : c == LightShow.Game ? "\uE7FC" : "\uE711", "Muted", c.Length == 0 ? 10 : 12); none.HorizontalAlignment = HorizontalAlignment.Center; spot.Child = none; }
                var tile = lightTiles[c] = new RadioButton { Style = Ui.Res<Style>("Tile"), GroupName = "Light", Content = spot };
                tile.Click += (s, e) => SetLight(c);
                list.Children.Add(tile);
            }
            lightHue = Get<HueStrip>("LightHue");
            lightHue.Picked += h => SetLight(Palette.Text(lightHue.ColorOf(h)));
        }

        internal void SetLight(string color)
        {
            LightChosen = color;
            ShowLight();
            ShowLightNow(clock.Elapsed.TotalMilliseconds);
            saveTimer.Stop();
            saveTimer.Start();
        }

        void ShowLight()
        {
            var pad = Seen;
            bool can = Labels.HeldPlayStation;
            Get<FrameworkElement>("LightChoice").Visibility = can ? Visibility.Visible : Visibility.Collapsed;
            Get<TextBlock>("LightHelp").Text = can ? L.T("Colour of the light bar. It changes at once and comes back each time the controller is plugged in.")
                : pad != null && pad.IsElite2 ? L.T("Microsoft's Xbox Accessories app changes the colour of the Xbox button on this controller.")
                : L.T("No known command changes the colour of the Xbox button on this controller. With a PS4 or PS5 controller, the colour of its light bar is chosen here.");
            var light = LightChosen;
            foreach (var t in lightTiles)
            {
                t.Value.IsChecked = light == t.Key;
                var about = t.Key == LightShow.Battery ? L.T("Battery level, from red to green") : t.Key == LightShow.Rainbow ? L.T("All colours in turn") : t.Key == LightShow.Game ? L.T("Colour chosen by the game, when it sees a PS4 or PS5 controller")
                    : t.Key.Length == 0 ? L.T("Leave the light as it is") : t.Key == "#000000" ? L.T("Light off") : L.T("Colour {0}", t.Key);
                t.Value.ToolTip = about;
                AutomationProperties.SetName(t.Value, about);
            }
            if (lightTiles.ContainsKey(light)) lightHue.Hue = -1;
            else if (lightHue.Hue < 0 || Palette.Text(lightHue.ColorOf(lightHue.Hue)) != light) lightHue.Hue = Palette.Hue(Palette.Parse(light));
        }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        void ColourCaption()
        {
            var handle = new WindowInteropHelper(this).Handle;
            if (handle == IntPtr.Zero) return;
            var c = Palette.Get("Surface");
            int dark = Palette.IsLight ? 0 : 1, caption = c.R | c.G << 8 | c.B << 16;
            DwmSetWindowAttribute(handle, 20, ref dark, 4);
            DwmSetWindowAttribute(handle, 35, ref caption, 4); // ignored before Windows 11
        }

        void BackUp()
        {
            var dialog = new Microsoft.Win32.SaveFileDialog { FileName = AppName + " " + DateTime.Now.ToString("yyyy-MM-dd") + ".json", Filter = L.T("Settings (*.json)|*.json") };
            if (dialog.ShowDialog(this) != true) return;
            try { config.Save(dialog.FileName); Toast(L.T("Settings saved to a file")); }
            catch (Exception e) { Toast(L.T("Settings not saved: {0}", e.Message), isProblem: true); }
        }

        History Copies { get { return new History(System.IO.Path.Combine(services.Folder, "history")); } }

        // The settings must be saved even when a copy can't be.
        void KeepCopy()
        {
            try { Copies.Keep(ConfigPath, config); }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }
        }

        void RestoreMenu(UIElement near)
        {
            var menu = Menu(near);
            foreach (var copy in Copies.All())
            {
                var file = copy.File;
                Add(menu, "\uE81C", DayOf(copy.On), async () => await RestoreFile(file));
            }
            if (menu.Items.Count == 0) Add(menu, "", L.T("No automatic copy yet: the first one is made when you change something."), () => { }).IsEnabled = false;
            menu.Items.Add(new Separator());
            Add(menu, "\uE838", L.T("Choose a file…"), async () =>
            {
                var dialog = new Microsoft.Win32.OpenFileDialog { Filter = L.T("Settings (*.json)|*.json") };
                if (dialog.ShowDialog(this) == true) await RestoreFile(dialog.FileName);
            });
            menu.IsOpen = true;
        }

        internal static string DayOf(DateTime on)
        {
            var time = on.ToString("t", L.Culture);
            int days = (DateTime.Today - on.Date).Days;
            return days == 0 ? L.T("Today, {0}", time) : days == 1 ? L.T("Yesterday, {0}", time) : on.ToString("dddd d MMMM", L.Culture) + ", " + time;
        }

        void Damaged(string problem)
        {
            var last = Copies.All().FirstOrDefault();
            if (last == null) Toast(problem, isProblem: true);
            else Toast(problem, L.T("Restore"), async () => await RestoreFile(last.File), true);
        }

        internal async Task RestoreFile(string file)
        {
            Config found;
            try { found = Config.ParseBackup(File.ReadAllText(file)); }
            catch (Exception) { Toast(L.T("This file doesn't contain the settings of the tool."), isProblem: true); return; }
            var old = Config.ParseBackup(config.ToText());
            await Take(found);
            Toast(L.T("Settings restored"), L.T("Cancel"), async () => await Take(old));
        }

        async Task Take(Config from)
        {
            config.Take(from);
            SaveConfig();
            foreach (var s in seats) s.Setup = SetupOf(s.Pad);
            UseSettings();
            UseServer();
            ColourCaption();
            autoStart.IsChecked = config.StartOnOpen;
            toTray.IsChecked = config.MinimizeToTray;
            stayOpen.IsChecked = config.StayOpen;
            Get<RadioButton>(config.ShowMap ? "ViewMap" : "ViewList").IsChecked = true;
            Localize();
            if (state == RunState.Running) await Restart();
        }

        async Task CopyReport()
        {
            var text = await Task.Run(() => Report());
            if (await Board.Put(text)) Toast(L.T("Report copied. Paste it where you ask for help.")); else Toast(Board.Busy, isProblem: true);
        }

        // What a controller has, and which part was taken for which button.
        string AboutLayout(PadInfo p)
        {
            var parts = pads.PartsOf(p.Slot);
            return (config.Layouts.ContainsKey(p.Id) ? "taught" : p.Guessed ? "guessed" : "known") + ": " + pads.LayoutOf(p.Slot) + (parts == null ? "" : "; axes " + string.Join(" ", parts.Axes.Select(a => a.ToString("X"))) + ", buttons " + parts.Buttons.Length + ", hats " + parts.Hats);
        }

        // For someone who helps: no name, no serial number, no path.
        internal string Report()
        {
            var lines = new List<string>();
            lines.Add(AppName + " " + Release.Short(Updater.Mine) + ", Windows " + Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuild", "?"));
            lines.Add("ViGEmBus: " + (services.HasBus() ? VirtualPad.Version : "missing") + ", HidHide: " + (services.CanHide() ? HidHide.Version : "missing") + (waitingRestart.Count > 0 ? ", waiting for a restart" : ""));
            var used = Seen;
            var list = pads.List();
            if (list.Count == 0) lines.Add("No controller");
            foreach (var p in list) lines.Add("Slot " + p.Slot + ": " + p.Id + " " + p.Name + (pads.IsOwn(p.Slot) ? " (virtual, made by the tool)" : used != null && p.Slot == used.Slot ? " (shown)" : "") + (p.IsGeneric ? ", " + AboutLayout(p) : ""));
            lines.Add("Mode: " + (Simple ? "simple" : "hidden") + ", state: " + state);
            foreach (var s in seats)
            {
                var line = "Seat " + (s.Port + 1) + ": " + s.Pad.Id + ", slot " + s.Slot + ", games see: " + Labels.NameOf(s.Setup.Kind()) + (s.Pad.Wireless ? ", Bluetooth" : "") + (s.Setup.Off ? ", not used" : "") + ", battery: " + s.Battery + (s.Charging ? ", charging" : "");
                if (s.Host != null) line += ", unplugged since start: " + s.Host.Reconnections + ", replug done: " + (!wantHidden || s.Replugged);
                if (s.Host != null && wantHidden && s.Slot >= 0)
                {
                    try { lock (hidGate) line += ", hidden: " + hidHide.CoversConnected(s.Pad); }
                    catch (Exception e) { line += ", HidHide: " + e.GetType().Name; }
                }
                lines.Add(line);
            }
            lines.Add("Rules: " + string.Join(", ", config.Profile.Rules.GroupBy(r => r.Mode).Select(g => g.Count() + " " + g.Key)) + ". Rear keys: " + string.Join(", ", rear.Select(r => r.Key + "=" + r.Value)));
            lines.Add("Gyroscope: " + config.Profile.Gyro.Use + (chosen == null || chosen.Tuned == null ? "" : ", calibrated") + ", touchpad: " + config.Profile.Touch.Use + ", motion server: " + (server == null ? "off" : server.Listeners + " listening"));
            lines.Add("Mouse of the controller: " + (services.MouseSide.Kept ? "kept for the tool" : services.MouseSide.Found ? "used by Windows" : "none") + ", movements: " + (pads.FromMouse.Received ? "received" : "none") + ", read from the controller: " + (config.DirectGyro ? pads.Direct.Now.ToString() : "off") + (pads.Direct.Installed ? "" : ", no service") + ", scale: " + Math.Round(pads.FromMouse.Scale, 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
            foreach (var problem in new[] { lastProblem, lastError }) if (!string.IsNullOrEmpty(problem)) lines.Add("Last problem: " + problem.Replace("\\" + Environment.UserName + "\\", "\\...\\"));
            return string.Join("\r\n", lines);
        }
    }
}
