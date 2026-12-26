using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Shapes;

namespace MoreBetter
{
    public partial class MainWindow
    {
        void BuildProfiles()
        {
            profileList.Children.Clear();
            for (int i = 0; i < config.Profiles.Count; i++) profileList.Children.Add(ProfileRow(config.Profiles[i], i == config.Current));
            NameMap();
        }

        FrameworkElement ProfileRow(Profile p, bool current)
        {
            var texts = new StackPanel();
            texts.Children.Add(new TextBlock { Text = p.Name, TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = current ? FontWeights.SemiBold : FontWeights.Normal });
            int n = p.Rules.Count(r => r.Enabled);
            var about = (n == 0 ? L.T("No rule") : n == 1 ? L.T("1 rule") : L.T("{0} rules", n)) + (p.IsPlain() ? "" : ", " + L.T("custom settings")) + (p.Game.Length > 0 ? ", " + L.T("with {0}", GameName(p)) : "") + (IsHome(p) ? ", " + L.T("after games") : "");
            texts.Children.Add(new TextBlock { Text = about, Style = Ui.Res<Style>("Help"), TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis });
            var choice = new RadioButton { Style = Ui.Res<Style>("ProfileRow"), Tag = (config.Profiles.IndexOf(p) + 1).ToString(), Content = texts, IsChecked = current };
            AutomationProperties.SetName(choice, L.T("Profile {0}", p.Name));
            choice.Click += (s, e) => { afterGame = false; if (config.Profile != p) SwitchProfile(p, null); };
            choice.MouseDoubleClick += (s, e) => { if (config.Profile == p) Rename(p); };

            Button more = null;
            more = Ui.IconButton("\uE712", L.T("Options of profile {0}", p.Name), () => ProfileMenu(p, more));
            DockPanel.SetDock(more, Dock.Right);
            var row = new DockPanel { Tag = p, Margin = new Thickness(0, 0, 0, 2) };
            row.Children.Add(more);
            row.Children.Add(choice);
            return row;
        }

        static string GameName(Profile p) { return p.GameTitle.Length > 0 ? p.GameTitle : p.Game; }

        void ProfileMenu(Profile p, UIElement near)
        {
            var menu = Menu(near);
            Add(menu, "\uE8AC", L.T("Rename"), () => Rename(p));
            Add(menu, "\uE8C8", L.T("Duplicate"), () => { var c = p.Clone(); c.Name = FreeName(p.Name); c.Game = c.GameTitle = ""; Append(c); });
            if (p.Game.Length > 0) Add(menu, "\uE711", L.T("Unlink from {0}", GameName(p)), () => { p.Game = p.GameTitle = ""; ProfilesChanged(); });
            else Add(menu, "\uE7FC", L.T("Switch on with a game…"), () => GameMenu(p, near));
            Add(menu, IsHome(p) ? "\uE711" : "\uE80F", IsHome(p) ? L.T("Don't come back to it after a game") : L.T("Come back to it after a game"), () => SetHome(IsHome(p) ? null : p));
            if (p.Program.Length > 0) Add(menu, "\uE711", L.T("No longer start {0}", System.IO.Path.GetFileNameWithoutExtension(p.Program)), () => { p.Program = ""; ProfilesChanged(); });
            else Add(menu, "\uE768", L.T("Start a program with it…"), () => { var file = services.AskProgram(this); if (string.IsNullOrEmpty(file)) return; p.Program = file; ProfilesChanged(); });
            Add(menu, "\uE72D", L.T("Share with a code"), () => ShowCode(p));
            Add(menu, "\uE82D", L.T("Offer it to the library…"), async () => await Share(p));
            Add(menu, "\uE898", L.T("Export…"), () => Export(p));
            Add(menu, "\uE74D", L.T("Delete"), () => DeleteProfile(p)).IsEnabled = config.Profiles.Count > 1;
            menu.IsOpen = true;
        }

        bool IsHome(Profile p) { return config.Home.Length > 0 && config.Home == p.Name; }

        internal void SetHome(Profile p)
        {
            config.Home = p == null ? "" : p.Name;
            ProfilesChanged();
            if (p != null) Toast(config.Profiles.Any(x => x != p && x.Game.Length > 0) ? L.T("“{0}” will come back each time you leave a game that has its own profile.", p.Name) : L.T("“{0}” will come back when you leave a game. Now choose “Switch on with a game” for the profile of that game.", p.Name));
        }

        void AddMenu(UIElement near)
        {
            var menu = Menu(near);
            Add(menu, "\uE710", L.T("Empty profile"), NewProfile);
            Add(menu, "\uE962", L.T("Desktop: the controller moves the mouse"), NewDesktop);
            Add(menu, "\uE82D", L.T("Find one in the library"), async () => await OpenLibrary());
            Add(menu, "\uE77F", L.T("Paste a code from a friend"), async () => await PasteCode());
            menu.IsOpen = true;
        }

        internal void NewDesktop()
        {
            var p = Desktop.Make();
            p.Name = FreeName(L.T("Desktop"));
            Append(p);
            var text = Simple ? L.T("“{0}” added. In simple mode only its buttons work: the sticks move the mouse when the real controller is hidden.", p.Name) : L.T("“{0}” added. Left stick: the mouse. Right stick: scrolling. A: click.", p.Name);
            if (IsHome(p)) Toast(text); else Toast(text, L.T("Come back to it after a game"), () => SetHome(p));
        }

        void GameMenu(Profile p, UIElement near)
        {
            var menu = Menu(near);
            foreach (var program in services.Programs())
            {
                var x = program;
                Add(menu, "\uE7FC", x.Value, () => { p.Game = x.Key; p.GameTitle = x.Value; ProfilesChanged(); Toast(L.T("“{0}” will switch on when {1} comes to the front.", p.Name, x.Value)); });
            }
            Add(menu, "", menu.Items.Count == 0 ? L.T("Start your game first, then come back here.") : L.T("Your game is not listed? Start it first."), () => { }).IsEnabled = false;
            menu.IsOpen = true;
        }

        internal static ContextMenu Menu(UIElement near) { return new ContextMenu { PlacementTarget = near, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom }; }

        internal static MenuItem Add(ContextMenu menu, string icon, string text, Action click)
        {
            var item = new MenuItem { Header = new TextBlock { Text = text, MaxWidth = 320, TextTrimming = TextTrimming.CharacterEllipsis }, Tag = icon };
            item.Click += (s, e) => click();
            menu.Items.Add(item);
            return item;
        }

        internal void Rename(Profile p)
        {
            var row = profileList.Children.Cast<DockPanel>().FirstOrDefault(r => r.Tag == p);
            if (row == null) return;
            var box = new TextBox { Style = Ui.Res<Style>("Input"), Text = p.Name, MaxLength = 40, Margin = new Thickness(8, 5, 0, 5) };
            AutomationProperties.SetName(box, L.T("Profile name"));
            bool done = false;
            Action<bool> end = keep =>
            {
                if (done) return;
                done = true;
                if (keep && box.Text.Trim().Length > 0) RenameTo(p, box.Text.Trim());
                ProfilesChanged();
            };
            box.PreviewKeyDown += (s, e) =>
            {
                if (e.Key != Key.Enter && e.Key != Key.Escape) return;
                e.Handled = true;
                end(e.Key == Key.Enter);
            };
            box.LostKeyboardFocus += (s, e) => end(true);
            row.Children.RemoveAt(1);
            row.Children.Add(box);
            box.SelectAll();
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, new Action(() => box.Focus()));
        }

        // The rules that call this profile follow its new name.
        internal void RenameTo(Profile p, string name)
        {
            if (config.Profiles.Any(x => x != p && x.Name == name)) name = FreeName(name);
            foreach (var r in config.Profiles.SelectMany(x => x.Rules)) if (Act.NeedsProfile(r.Action) && r.Argument == p.Name) r.Argument = name;
            foreach (var setup in config.Pads.Concat(seats.Select(s => s.Setup)).Where(s => s.Profile == p.Name).ToList()) setup.Profile = name;
            if (IsHome(p)) config.Home = name;
            p.Name = name;
            Spread();
        }

        string FreeName(string wanted)
        {
            var name = wanted;
            for (int n = 2; config.Profiles.Any(p => p.Name == name); n++) name = wanted + " (" + n + ")";
            return name;
        }

        void ProfilesChanged() { BuildProfiles(); SaveConfig(); }

        void Append(Profile p)
        {
            config.Profiles.Add(p);
            SwitchProfile(p, null);
        }

        internal void NewProfile()
        {
            var p = new Profile { Name = FreeName(L.T("New profile")) };
            Append(p);
            Rename(p);
        }

        internal void SwitchProfile(Profile p, string message)
        {
            int i = config.Profiles.IndexOf(p);
            if (i < 0) return;
            if (EditorOpen) editor.Leave();
            config.Current = i;
            if (chosen != null) chosen.Setup.Profile = p.Name;
            OpenProfile();
            Apply();
            ShowPads();
            if (MapShown) Motion.Enter(map, 0, 10); else Motion.Cascade(ruleList);
            if (p.Program.Length > 0) Launch(p.Program, true);
            if (message != null) Notify(message);
        }

        void OpenProfile()
        {
            var p = config.Profile;
            BuildProfiles();
            BuildRules();
            cards[0].Open(p.LeftStick); cards[1].Open(p.RightStick);
            triggerCards[0].Open(p.LeftTrigger); triggerCards[1].Open(p.RightTrigger);
            swapSticks.IsChecked = p.SwapSticks;
            swapTriggers.IsChecked = p.SwapTriggers;
            vibration.Value = p.Vibration;
            OpenExtras(p);
            ShowLight();
            ShowTuning();
            if (KeysOpen) FillKeys();
        }

        void DeleteProfile(Profile p)
        {
            int i = config.Profiles.IndexOf(p);
            if (i < 0 || config.Profiles.Count < 2) return;
            var next = config.Profile == p ? config.Profiles[i > 0 ? i - 1 : 1] : config.Profile;
            bool wasCurrent = config.Profile == p, wasHome = IsHome(p);
            if (wasHome) config.Home = "";
            var users = config.Pads.Where(x => x.Profile == p.Name).ToList();
            foreach (var x in users) x.Profile = next.Name;
            config.Profiles.RemoveAt(i);
            config.Current = config.Profiles.IndexOf(next);
            if (wasCurrent) SwitchProfile(next, null); else ProfilesChanged();
            Follow();
            Toast(L.T("Profile “{0}” deleted", p.Name), L.T("Cancel"), () =>
            {
                var now = config.Profile;
                config.Profiles.Insert(Math.Min(i, config.Profiles.Count), p);
                config.Current = config.Profiles.IndexOf(now);
                foreach (var x in users) x.Profile = p.Name;
                if (wasHome && config.Home.Length == 0) config.Home = p.Name;
                if (wasCurrent) SwitchProfile(p, null); else ProfilesChanged();
                Follow();
            });
        }

        // Controllers that are not shown, after their profile changed under them.
        void Follow() { foreach (var s in seats.Where(x => x != chosen && x.Host != null)) s.Host.SetProfile(ProfileOf(s), config.Profiles, RearOf(s)); ShowPads(); }

        void Export(Profile p)
        {
            var name = new string(p.Name.Select(c => System.IO.Path.GetInvalidFileNameChars().Contains(c) ? '-' : c).ToArray());
            var dialog = new Microsoft.Win32.SaveFileDialog { FileName = "G7 Pro - " + name + ".json", Filter = L.T("Profile (*.json)|*.json") };
            if (dialog.ShowDialog(this) != true) return;
            try { File.WriteAllText(dialog.FileName, new JavaScriptSerializer().Serialize(p)); Toast(L.T("Profile exported")); }
            catch (Exception e) { Toast(L.T("Export failed: {0}", e.Message), isProblem: true); }
        }

        void Import()
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = L.T("Profile (*.json)|*.json") };
            if (dialog.ShowDialog(this) == true) ImportFile(dialog.FileName);
        }

        internal void ImportFile(string file)
        {
            List<Profile> found;
            var off = new List<Rule>();
            try { found = Config.Import(File.ReadAllText(file), off); }
            catch (Exception e) { Toast(L.T("Import failed: {0}", e is FormatException ? e.Message : L.T("This file doesn't contain a profile.")), isProblem: true); return; }
            AddShared(found, off);
        }

        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr window, out int process);
        int frontProcess;
        internal static int LeftGameMs = 1200;
        double leftAt = -1;
        bool? afterGame; // the profile now on came with a game: the base one can take over

        // Only when the game comes to the front or leaves it, so a manual choice stays.
        void WatchGames()
        {
            if (afterGame == null) afterGame = Leading.Game.Length > 0; // opened with the profile of a game
            if (config.Profiles.All(p => p.Game.Length == 0) || EditorOpen) return;
            double now = clock.Elapsed.TotalMilliseconds;
            int id = services.FrontProcess();
            if (id == frontProcess)
            {
                if (leftAt < 0 || now < leftAt + LeftGameMs) return;
                leftAt = -1;
                afterGame = false;
                var home = config.Profiles.FirstOrDefault(IsHome);
                if (home != null && PlayAll(home)) Notify(L.T("Back to the profile “{0}”", home.Name));
                return;
            }
            frontProcess = id;
            leftAt = -1;
            var name = services.ProcessName(id);
            var linked = config.Profiles.FirstOrDefault(p => p.Game.Length > 0 && string.Equals(p.Game, name, StringComparison.OrdinalIgnoreCase));
            // In this window the profile of the game can be changed without losing it.
            if (linked == null) { if (afterGame == true && id != Own) leftAt = now; return; }
            afterGame = true;
            if (PlayAll(linked)) Notify(L.T("Profile “{0}” switched on with {1}", linked.Name, GameName(linked)));
        }

        Profile Leading { get { return seats.Count > 0 ? ProfileOf(seats[0]) : config.Profile; } }

        // The first controller, and those that play like it. A guest keeps another profile.
        bool PlayAll(Profile p)
        {
            var before = Leading;
            if (before == p) return false;
            if (seats.Count == 0) SwitchProfile(p, null);
            foreach (var s in seats.Where(x => ProfileOf(x) == before).ToList()) Give(s, p);
            return true;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Edges { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Edges e);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr window, int index);

        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        static readonly int Own = Process.GetCurrentProcess().Id;

        // Is this window entirely under the one in front? The desktop, or one that can be seen through, doesn't count.
        internal static bool IsCovered(IntPtr window)
        {
            var front = GetForegroundWindow();
            int id, desktop;
            GetWindowThreadProcessId(front, out id);
            GetWindowThreadProcessId(GetShellWindow(), out desktop);
            Edges a, b;
            if (front == IntPtr.Zero || id == Own || id == desktop || (GetWindowLong(front, -20) & 0x80020) != 0 || !GetWindowRect(front, out a) || !GetWindowRect(window, out b)) return false;
            return a.Left <= b.Left && a.Top <= b.Top && a.Right >= b.Right && a.Bottom >= b.Bottom;
        }

        internal static int ReadFrontProcess()
        {
            int id;
            GetWindowThreadProcessId(GetForegroundWindow(), out id);
            return id;
        }

        internal static string ReadProcessName(int id)
        {
            try { using (var p = Process.GetProcessById(id)) return p.ProcessName; }
            catch (Exception e) { if (e is ArgumentException || e is InvalidOperationException) return ""; throw; }
        }

        internal static Dictionary<string, string> ReadPrograms()
        {
            var ignored = new[] { "explorer", "ApplicationFrameHost", "TextInputHost", "SystemSettings", Process.GetCurrentProcess().ProcessName };
            var list = new Dictionary<string, string>();
            foreach (var p in Process.GetProcesses())
                using (p)
                {
                    var title = p.MainWindowTitle.Trim();
                    if (title.Length > 0 && !ignored.Contains(p.ProcessName, StringComparer.OrdinalIgnoreCase)) list[p.ProcessName] = title.Length > 60 ? title.Substring(0, 60) : title;
                }
            return list.OrderBy(x => x.Value).ToDictionary(x => x.Key, x => x.Value);
        }
    }
}
