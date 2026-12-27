using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace MoreBetter
{
    sealed class LibraryPage
    {
        public readonly FrameworkElement Root = (FrameworkElement)Ui.Load("Library.xaml");
        public event Action Closed, RetryAsked, ShareAsked, OfferClosed, OfferSent;
        public event Action<UIElement> ProfileAsked;
        public event Action<Book> Taken, Seen;
        List<Book> books = new List<Book>(), found = new List<Book>();
        HashSet<string> open = new HashSet<string>();

        public LibraryPage()
        {
            Get<Button>("Back").Click += (s, e) => Closed();
            Get<Button>("Retry").Click += (s, e) => RetryAsked();
            Get<Button>("ShareOne").Click += (s, e) => ShareAsked();
            Get<Button>("OfferClosed").Click += (s, e) => OfferClosed();
            Get<Button>("OfferSend").Click += (s, e) => OfferSent();
            Get<Button>("OfferProfile").Click += (s, e) => ProfileAsked((UIElement)s);
            Get<Button>("Take").Click += (s, e) => { if (Chosen != null) Taken(Chosen); };
            Get<TextBox>("Ask").TextChanged += (s, e) => Fill();
            foreach (var box in new[] { "OfferGame", "OfferName", "OfferAbout" }) Get<TextBox>(box).TextChanged += (s, e) => SayOffer("");
        }

        internal T Get<T>(string name) where T : class
        {
            var x = Root.FindName(name) as T;
            if (x == null) throw new InvalidOperationException("Missing from Library.xaml: " + name);
            return x;
        }

        public Book Chosen { get; private set; }
        internal List<Book> Found { get { return found; } }
        public bool Offering { get { return Get<Border>("OfferCard").Visibility == Visibility.Visible; } }

        // programs: what is open now, or already has a profile.
        public void Show(List<Book> all, IEnumerable<string> programs)
        {
            books = all;
            open = new HashSet<string>(programs, StringComparer.OrdinalIgnoreCase);
            var same = Chosen == null ? null : books.FirstOrDefault(b => b.Id == Chosen.Id);
            Chosen = same;
            Fill();
        }

        public void Say(string text, string help, bool retry)
        {
            Get<TextBlock>("EmptyText").Text = text;
            Get<TextBlock>("EmptyHelp").Text = help;
            Get<Button>("Retry").Visibility = retry ? Visibility.Visible : Visibility.Collapsed;
            Get<FrameworkElement>("Empty").Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        void Fill()
        {
            var text = Get<TextBox>("Ask").Text;
            found = books.Where(b => b.Matches(text)).OrderBy(b => b.IsFor(open) ? 0 : b.Request > 0 ? 1 : b.Inside.Game.Length > 0 ? 2 : 3).ThenByDescending(b => b.Request).ThenBy(b => b.Game, StringComparer.CurrentCultureIgnoreCase).ThenBy(b => b.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            var list = Get<StackPanel>("List");
            list.Children.Clear();
            string group = null;
            foreach (var book in found)
            {
                var b = book;
                var title = b.IsFor(open) ? L.T("Your games") : b.Request > 0 ? L.T("Made by players") : b.Inside.Game.Length > 0 ? L.T("Games") : L.T("Any game");
                if (title != group) { list.Children.Add(new TextBlock { Text = title, Style = Ui.Res<Style>("Help"), Margin = new Thickness(10, group == null ? 2 : 14, 0, 4) }); group = title; }
                var lines = new StackPanel();
                lines.Children.Add(new TextBlock { Text = b.Game, TextTrimming = TextTrimming.CharacterEllipsis });
                lines.Children.Add(new TextBlock { Text = b.Request > 0 && b.By.Length > 0 ? L.T("{0}, by {1}", b.Name, b.By) : b.Name, Style = Ui.Res<Style>("Help"), TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis });
                var row = new RadioButton { Style = Ui.Res<Style>("ProfileRow"), GroupName = "Book", Tag = System.Globalization.StringInfo.GetNextTextElement(b.Game).ToUpper(), Content = lines, Margin = new Thickness(0, 0, 0, 2) };
                AutomationProperties.SetName(row, b.Game + ", " + b.Name);
                row.Checked += (s, e) => Chosen = b;
                row.Click += (s, e) => Seen(b);
                list.Children.Add(row);
            }
            if (books.Count > 0) Say(found.Count > 0 ? "" : L.T("Nothing for this yet"), found.Count > 0 ? "" : L.T("Make the first one, then share it: it will help the next player."), false);
            var first = found.Contains(Chosen) ? Chosen : found.FirstOrDefault();
            if (first == null) { Chosen = null; Get<Border>("Shown").Visibility = Visibility.Collapsed; return; }
            list.Children.OfType<RadioButton>().ElementAt(found.IndexOf(first)).IsChecked = true;
            if (!Offering) Seen(first);
        }

        public void Detail(Book b, IEnumerable<string> notes, bool taken)
        {
            Get<Border>("OfferCard").Visibility = Visibility.Collapsed;
            Get<Border>("Shown").Visibility = Visibility.Visible;
            Get<TextBlock>("ShownGame").Text = b.By.Length > 0 ? L.T("{0}, by {1}", b.Game, b.By) : b.Game;
            Get<TextBlock>("ShownName").Text = b.Name;
            Get<TextBlock>("ShownAbout").Text = b.About;
            var box = Get<StackPanel>("Notes");
            box.Children.Clear();
            foreach (var note in notes)
            {
                var line = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
                var icon = Ui.Icon("\uE946");
                icon.Margin = new Thickness(0, 2, 8, 0);
                icon.VerticalAlignment = VerticalAlignment.Top;
                line.Children.Add(icon);
                line.Children.Add(new TextBlock { Text = note, Style = Ui.Res<Style>("Help") });
                box.Children.Add(line);
            }
            var take = Get<Button>("Take");
            take.Content = taken ? L.T("See it") : L.T("Add this profile");
            take.Tag = taken ? "\uE73E" : "\uE710";
            var lines = Get<StackPanel>("Lines");
            lines.Children.Clear();
            foreach (var x in Contents.Of(b.Inside))
            {
                var line = new Grid { Margin = new Thickness(0, 3, 0, 3) };
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
                line.Children.Add(new TextBlock { Text = x.Key, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 12, 0) });
                var does = new TextBlock { Text = x.Value, TextWrapping = TextWrapping.Wrap, Foreground = Ui.Brush("Muted") };
                Grid.SetColumn(does, 1);
                line.Children.Add(does);
                lines.Children.Add(line);
            }
        }

        public string Game { get { return Get<TextBox>("OfferGame").Text.Trim(); } set { Get<TextBox>("OfferGame").Text = value; } }
        public string Name { get { return Get<TextBox>("OfferName").Text.Trim(); } set { Get<TextBox>("OfferName").Text = value; } }
        public string About { get { return Get<TextBox>("OfferAbout").Text.Trim(); } set { Get<TextBox>("OfferAbout").Text = value; } }

        public void ShowOffer(Profile p)
        {
            Get<Border>("Shown").Visibility = Visibility.Collapsed;
            Get<Border>("OfferCard").Visibility = Visibility.Visible;
            Get<Button>("OfferProfile").Content = Ui.WithArrow(p.Name);
            AutomationProperties.SetName(Get<Button>("OfferProfile"), L.T("Profile {0}", p.Name));
            SayOffer("");
        }

        public void HideOffer()
        {
            Get<Border>("OfferCard").Visibility = Visibility.Collapsed;
            if (Chosen != null) Seen(Chosen);
        }

        public void SayOffer(string problem, string box = null)
        {
            var state = Get<TextBlock>("OfferState");
            state.Text = problem;
            state.Foreground = Ui.Brush("Amber");
            state.Visibility = problem.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (box != null) Get<TextBox>(box).Focus();
        }
    }

    public partial class MainWindow
    {
        const double FreshMs = 60000;
        ContentControl libraryHost;
        LibraryPage libraryPage;
        List<Book> books;
        string booksText, booksIn;
        // When the list was asked for, even without an answer.
        internal double BooksAt;
        internal bool? LookedAt; // said by the tests, whose window is never in front
        bool fetching;
        // Added since the tool was opened.
        readonly Dictionary<string, Profile> taken = new Dictionary<string, Profile>();
        Profile offered;

        internal bool LibraryOpen { get { return libraryHost != null && libraryHost.Visibility == Visibility.Visible; } }
        internal LibraryPage LibraryPage { get { return libraryPage; } }

        void BuildLibrary()
        {
            libraryPage = new LibraryPage();
            libraryHost = Get<ContentControl>("LibraryHost");
            libraryHost.Content = libraryPage.Root;
            libraryPage.Closed += LeaveLibrary;
            libraryPage.RetryAsked += async () => await FetchBooks();
            libraryPage.Seen += ShowBook;
            libraryPage.Taken += TakeBook;
            libraryPage.ShareAsked += () => OfferIt(config.Profile);
            libraryPage.OfferClosed += libraryPage.HideOffer;
            libraryPage.OfferSent += async () => await SendOffer();
            libraryPage.ProfileAsked += near =>
            {
                var menu = Menu(near);
                foreach (var profile in config.Profiles) { var p = profile; Add(menu, p == offered ? "\uE73E" : "", p.Name, () => OfferIt(p)); }
                menu.IsOpen = true;
            };
            Get<Button>("OpenLibrary").Click += async (s, e) => await OpenLibrary();
        }

        internal async Task OpenLibrary()
        {
            if (EditorOpen || LibraryOpen) return;
            Home();
            StopLearning();
            HideToast();
            libraryHost.Visibility = Visibility.Visible;
            pagesBox.Visibility = side.Visibility = Visibility.Collapsed;
            Motion.Enter(libraryHost, 28, 0);
            libraryPage.Get<TextBox>("Ask").Text = "";
            var keyboard = Letters.Mine();
            if (books != null && booksIn != L.Language + keyboard) { books = Librarian.Read(booksText, L.Language, keyboard); booksIn = L.Language + keyboard; }
            ShowBooks();
            if (books == null || clock.Elapsed.TotalMilliseconds > BooksAt + FreshMs) await FetchBooks();
        }

        void LeaveLibrary()
        {
            if (!LibraryOpen) return;
            libraryPage.HideOffer();
            libraryHost.Visibility = Visibility.Collapsed;
            pagesBox.Visibility = Visibility.Visible;
            ShowPage(false);
            Motion.Enter(pagesBox, -28, 0);
            if (side.Visibility == Visibility.Visible) Motion.Enter(side, -28, 0);
        }

        // A profile accepted meanwhile appears without leaving the page.
        void WatchLibrary(double now)
        {
            if (LibraryOpen && (LookedAt ?? IsActive) && now > BooksAt + FreshMs) { var ignored = FetchBooks(); }
        }

        // Asked only while this page is open.
        internal async Task FetchBooks()
        {
            if (fetching) return;
            fetching = true;
            BooksAt = clock.Elapsed.TotalMilliseconds;
            if (books == null) libraryPage.Say(L.T("Opening the library…"), "", false);
            var language = L.Language;
            var keyboard = Letters.Mine();
            try
            {
                string text = null, known = booksIn == language + keyboard ? booksText : null;
                var read = await Task.Run(() => (text = services.Librarian.Fetch()) == known ? null : Librarian.Read(text, language, keyboard));
                if (read == null) return;
                books = read;
                booksText = text;
                booksIn = language + keyboard;
                ShowBooks();
            }
            catch (Exception e)
            {
                if (!(e is WebException || e is IOException || e is InvalidDataException || e is FormatException || e is ArgumentException || e is InvalidOperationException)) throw;
                if (books == null) libraryPage.Say(L.T("The library can't be reached"), L.T("Look at your internet connection, then try again."), true);
            }
            finally { fetching = false; }
        }

        void ShowBooks()
        {
            if (books == null) { libraryPage.Say(L.T("Opening the library…"), "", false); return; }
            libraryPage.Show(books, services.Programs().Keys.Concat(config.Profiles.Select(p => p.Game)).Where(g => g.Length > 0));
            if (books.Count == 0) libraryPage.Say(L.T("Nothing for this yet"), L.T("Make the first one, then share it: it will help the next player."), false);
        }

        void ShowBook(Book b) { libraryPage.Detail(b, NotesOn(b), TakenOf(b) != null); }

        Profile TakenOf(Book b) { Profile p; return taken.TryGetValue(b.Id, out p) && config.Profiles.Contains(p) ? p : null; }

        internal IEnumerable<string> NotesOn(Book b)
        {
            var p = b.Inside;
            if (!b.Tried) yield return p.Game.Length > 0 ? L.T("Not tried in the game yet: made from its usual keys.") : L.T("Not tried in a real game yet.");
            var linked = p.Game.Length == 0 ? null : config.Profiles.FirstOrDefault(x => string.Equals(x.Game, p.Game, StringComparison.OrdinalIgnoreCase));
            if (linked != null && linked != TakenOf(b)) yield return L.T("“{0}” already switches on with this game: this one will not.", linked.Name);
            else if (p.Game.Length > 0) yield return L.T("Switches on by itself with the game.");
            if (!p.Gyro.IsDefault()) yield return L.T("Needs a controller with a gyroscope.");
            if (Simple && (!p.LeftStick.IsDefault() || !p.RightStick.IsDefault() || p.NoPad)) yield return L.T("In simple mode the game also receives the real controller. Choose “Completely hidden” for this one.");
            if (Letters.Move(b.Open(null, null), b.Keys, Letters.Mine())) yield return L.T("Made on another kind of keyboard: its keys are now at the same places on yours.");
            int off = p.Rules.Count(Config.Starts);
            if (off > 0) yield return off == 1 ? L.T("One rule uses the Windows key: it arrives switched off.") : L.T("{0} rules use the Windows key: they arrive switched off.", off);
        }

        internal void TakeBook(Book b)
        {
            var had = TakenOf(b);
            if (had != null) { HideToast(); LeaveLibrary(); tabs[0].IsChecked = true; if (config.Profile != had) SwitchProfile(had, null); return; }
            var off = new List<Rule>();
            var p = b.Open(Letters.Mine(), off);
            AddShared(new List<Profile> { p }, off);
            taken[b.Id] = p;
            ShowBook(b);
            if (off.Count == 0) Toast(p.Game.Length > 0 ? L.T("“{0}” added. It switches on with {1}.", p.Name, p.GameTitle) : L.T("“{0}” added, and in use now.", p.Name), L.T("See it"), () => TakeBook(b));
        }

        // Also from the menu of a profile.
        internal async Task Share(Profile p)
        {
            var opened = OpenLibrary();
            OfferIt(p);
            await opened;
        }

        internal void OfferIt(Profile p)
        {
            if (offered != p) { libraryPage.Game = GameName(p); libraryPage.Name = p.Name; }
            offered = p;
            libraryPage.ShowOffer(p);
        }

        internal async Task SendOffer()
        {
            var p = offered;
            string game = Librarian.Tidy(libraryPage.Game, Book.MostGame), name = Librarian.Tidy(libraryPage.Name, Book.MostName), about = Librarian.Tidy(libraryPage.About, Book.MostAbout);
            if (p.IsPlain() && p.Rules.Count == 0) { libraryPage.SayOffer(L.T("This profile changes nothing yet.")); return; }
            if (game.Length < 2) { libraryPage.SayOffer(L.T("Which game is it for?"), "OfferGame"); return; }
            if (name.Length < 2) { libraryPage.SayOffer(L.T("Give it a name."), "OfferName"); return; }
            if (about.Length < 10) { libraryPage.SayOffer(L.T("Say in a few words what it does: the others can't guess."), "OfferAbout"); return; }
            libraryPage.SayOffer("");
            var code = ShareCode.Write(p);
            string title = Offer.Title(game, name), body = Offer.Body(game, name, about, Letters.Mine(), code);
            bool fits = Ticket.Fits(title, body);
            if (!fits)
            {
                if (!await Board.Put(code)) { libraryPage.SayOffer(Board.Busy); return; }
                body = Offer.Body(game, name, about, Letters.Mine(), null);
            }
            try { services.Browse(Ticket.Address(title, body)); }
            catch (Exception e)
            {
                if (!(e is Win32Exception || e is IOException)) throw;
                Toast(L.T("Windows could not open the browser."), isProblem: true);
                return;
            }
            Toast(fits ? L.T("The request is open in your browser. Read it, then send it.") : L.T("This profile is too long for the page: its code is copied. Paste it where the page says, with Ctrl + V, then send."));
        }
    }
}
