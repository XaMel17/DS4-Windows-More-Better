using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Rectangle = System.Drawing.Rectangle;

namespace MoreBetter
{
    // Where something is drawn over the game, and how. X and Y go from 0 to 1 over the room left on the screen: they suit all of them.
    public class OverLook
    {
        public const int Least = 50, Most = 300, Faintest = 20;
        const double Edge = .015;

        public double X, Y;
        public int Size = 100, Opacity = 100;
        // Empty for the colours of the tool.
        public string Accent = "", Back = "";

        public static OverLook OfMessages() { return new OverLook { X = Edge, Y = .022 }; }
        public static OverLook OfController() { return new OverLook { X = Edge, Y = .97 }; }
        public OverLook Copy() { return (OverLook)MemberwiseClone(); }

        internal void Repair()
        {
            Color ignored;
            X = Part(X);
            Y = Part(Y);
            Size = Math.Max(Least, Math.Min(Most, Size));
            Opacity = Math.Max(Faintest, Math.Min(100, Opacity));
            if (!Palette.TryParse(Accent, out ignored)) Accent = "";
            if (!Palette.TryParse(Back, out ignored)) Back = "";
        }

        static double Part(double v) { return v > 0 ? Math.Min(1, v) : 0; }
        static double Part(int at, int room) { return room > 0 ? Part(at / (double)room) : 0; }

        internal Rectangle On(Rectangle screen, int w, int h) { return new Rectangle(screen.X + (int)Math.Round(X * Math.Max(0, screen.Width - w)), screen.Y + (int)Math.Round(Y * Math.Max(0, screen.Height - h)), w, h); }
        internal void MoveTo(Rectangle screen, int x, int y, int w, int h)
        {
            X = Part(x - screen.X, screen.Width - w);
            Y = Part(y - screen.Y, screen.Height - h);
        }
    }

    // What the edit mode can place.
    public interface IOverPiece
    {
        void Paint(Dictionary<string, Brush> colours);
        System.Drawing.Size SizeOn(Rectangle screen, int percent);
    }

    // Drawn over the game like any other window, which the mouse and the keyboard go through.
    public class Overlay : Window
    {
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr window, int index, int value);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags);
        const int ExtendedStyle = -20, ClickThrough = 0x20, NoActivate = 0x08000000, ToolWindow = 0x80;
        const uint KeepFocus = 0x10;
        static readonly IntPtr OnTop = new IntPtr(-1);

        bool leaving;
        internal Rectangle Place { get; private set; }
        internal bool Shown { get { return IsVisible && !leaving; } }

        public Overlay(UIElement content)
        {
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = ShowActivated = Focusable = IsHitTestVisible = false;
            Topmost = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = Top = -30000;
            Width = Height = 200;
            Content = content;
            new WindowInteropHelper(this).EnsureHandle();
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            var me = new WindowInteropHelper(this).Handle;
            SetWindowLong(me, ExtendedStyle, GetWindowLong(me, ExtendedStyle) | ClickThrough | NoActivate | ToolWindow);
        }

        // In the pixels of the screen, whatever its scale.
        protected void ShowAt(Rectangle place)
        {
            leaving = false;
            BeginAnimation(OpacityProperty, null);
            Place = place;
            Move();
            if (IsVisible) return;
            Show();
            Move(); // the size follows the scale of that screen
        }

        void Move() { Put(this, Place, true); }

        internal static void Put(Window window, Rectangle place, bool keepFocus) { SetWindowPos(new WindowInteropHelper(window).Handle, OnTop, place.X, place.Y, place.Width, place.Height, keepFocus ? KeepFocus : 0); }

        protected void Fade(int after, int ms)
        {
            if (!Shown) return;
            if (!Motion.Allowed) { Hide(); return; }
            leaving = true;
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(ms)) { BeginTime = TimeSpan.FromMilliseconds(after) };
            fade.Completed += (s, e) => { if (!leaving) return; leaving = false; Hide(); };
            BeginAnimation(OpacityProperty, fade);
        }
    }

    public class MessageCard : Viewbox, IOverPiece
    {
        const double Lines = 830; // height of the screen at the size the text is written in

        readonly TextBlock icon = new TextBlock { FontSize = 16, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 11, 0) };
        readonly TextBlock words = new TextBlock { FontSize = 14.5, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, MaxWidth = 420, VerticalAlignment = VerticalAlignment.Center };
        readonly Border card = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(15, 10, 17, 11) };
        Dictionary<string, Brush> colours;
        string colour = "Accent";

        internal string Text { get { return words.Text; } }
        internal Brush Ink { get { return icon.Foreground; } }

        public MessageCard()
        {
            // The same letters wherever it is shown.
            UseLayoutRounding = false;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            words.FontFamily = Ui.Res<FontFamily>("Sans");
            icon.FontFamily = Ui.Res<FontFamily>("Icons");
            card.Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { icon, words } };
            Child = card;
        }

        public void Write(string text, string sign, string colour)
        {
            this.colour = colour;
            icon.Text = sign;
            words.Text = text;
            if (colours != null) icon.Foreground = colours[colour];
        }

        public void Paint(Dictionary<string, Brush> colours)
        {
            this.colours = colours;
            icon.Foreground = colours[colour];
            words.Foreground = colours["Text"];
            card.Background = colours["Surface"];
            card.BorderBrush = colours["LineStrong"];
        }

        public System.Drawing.Size SizeOn(Rectangle screen, int percent)
        {
            card.Child.InvalidateMeasure(); // otherwise it keeps the width of the text before
            card.InvalidateMeasure();
            card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double k = screen.Height / Lines * percent / 100;
            k = Math.Min(k, screen.Width / card.DesiredSize.Width);
            return new System.Drawing.Size((int)Math.Ceiling(card.DesiredSize.Width * k), (int)Math.Ceiling(card.DesiredSize.Height * k));
        }
    }

    // A few words, for a moment.
    public class MessageWindow : Overlay
    {
        const int LeastMs = 2200, LetterMs = 55, FadeMs = 220;

        readonly DispatcherTimer timer = new DispatcherTimer();
        internal MessageCard Card { get { return (MessageCard)Content; } }
        internal string Text { get { return Shown ? Card.Text : ""; } }

        public MessageWindow() : base(new MessageCard()) { timer.Tick += (s, e) => { timer.Stop(); Fade(0, FadeMs); }; }

        public void Say(string text, string sign, string colour, OverLook look, Rectangle screen)
        {
            Card.Write(text, sign, colour);
            var size = Card.SizeOn(screen, look.Size);
            ShowAt(look.On(screen, size.Width, size.Height));
            timer.Stop();
            timer.Interval = TimeSpan.FromMilliseconds(Math.Max(LeastMs, text.Length * LetterMs));
            timer.Start();
        }

        protected override void OnClosed(EventArgs e) { timer.Stop(); base.OnClosed(e); }
    }

    public class PadPicture : Grid, IOverPiece
    {
        const double Part = .2; // of the height of the screen
        // The controller at rest is kept as an image: drawing it again each time would take the processor from the game.
        readonly GamepadView still = new GamepadView { OnlyKnown = true, CacheMode = new BitmapCache() };
        internal readonly GamepadView View = new GamepadView { OnlyKnown = true, OnlyMoves = true };

        public PadPicture()
        {
            Children.Add(still);
            Children.Add(View);
            still.Show(true, new Pad(), new Btn[0], null, 0);
        }

        public void Look(PadShape kind, Color? light, ICollection<string> rear)
        {
            foreach (var v in new[] { still, View }) { v.Kind = kind; v.SetRear(rear, new string[0], null); }
            Light = light;
        }
        public Color? Light { set { still.LightBar = value; } }

        public void Paint(Dictionary<string, Brush> colours) { still.Own = View.Own = colours; }

        public System.Drawing.Size SizeOn(Rectangle screen, int percent)
        {
            int h = (int)(screen.Height * Part * percent / 100);
            return new System.Drawing.Size((int)(h * GamepadView.Ratio), h);
        }

        // Stays sharp on a screen that Windows enlarges.
        public void Sharpen()
        {
            double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            var image = (BitmapCache)still.CacheMode;
            if (image.RenderAtScale != scale) image.RenderAtScale = scale;
        }
    }

    // The controller and the buttons held, for those who film their games or like to see it.
    public class PadWindow : Overlay
    {
        internal PadPicture Picture { get { return (PadPicture)Content; } }
        internal GamepadView View { get { return Picture.View; } }

        public PadWindow() : base(new PadPicture()) { }

        public void Put(OverLook look, Rectangle screen, bool again)
        {
            var size = Picture.SizeOn(screen, look.Size);
            var place = look.On(screen, size.Width, size.Height);
            if (Shown && !again && place == Place) return;
            ShowAt(place);
            Picture.Sharpen();
        }
    }

    public partial class MainWindow
    {
        const string SignPad = "\uE7FC", SignAim = "\uE81D", SignBattery = "\uEBA6", SignTurn = "\uE7AD", SignProblem = "\uE7BA", SignRule = "\uE945";
        const int LostMs = 1500;
        MessageWindow message;
        PadWindow padOver;
        OverEditor placing;
        int padOverFront;
        double nextPlace;
        // The rules that a press switches on and another one off, and whether they were on.
        Dictionary<Rule, bool> switched = new Dictionary<Rule, bool>();

        internal MessageWindow MessageShown { get { return message; } }
        internal PadWindow PadShown { get { return padOver; } }
        internal OverEditor Placing { get { return placing; } }

        void BuildOver()
        {
            notices = Option("Notices", on => { config.Notices = on; SaveConfig(); ShowOver(); if (on) Try(); });
            noticeShake = Option("NoticeShake", on => { config.NoticeShake = on; SaveConfig(); if (on) Try(); });
            Option("PadOver", on => ShowPadOver(on));
            Get<Button>("EditOver").Click += (s, e) => EditOver();
        }

        void ShowOver()
        {
            notices.IsChecked = config.Notices;
            noticeShake.IsChecked = config.NoticeShake;
            Get<CheckBox>("PadOver").IsChecked = config.PadOver;
            noticeShake.Visibility = config.Notices ? Visibility.Visible : Visibility.Collapsed;
        }

        // Shows at once what was just chosen.
        void Try() { Over(L.T("Messages will be shown here"), SignPad); }

        // Seen over a game, unlike the messages of the window.
        void Over(string text, string sign, Seat of = null, bool shake = true)
        {
            if (!config.Notices || placing != null) return;
            MakeMessage();
            message.Say(text, sign, sign == SignProblem ? "Amber" : "Accent", config.NoticeLook, services.GameScreen());
            if (shake && config.NoticeShake) foreach (var h in seats.Where(s => of == null || s == of).Select(s => s.Host).Where(h => h != null)) h.Feel();
        }

        void MakeMessage()
        {
            if (message != null) return;
            message = new MessageWindow();
            Dress(message.Card, config.NoticeLook);
        }

        // Making the window takes a moment, so it is ready before the first message.
        void PrepareOver()
        {
            if (state != RunState.Running) { switched.Clear(); return; }
            Over(L.T("Active: profile “{0}”", config.Profile.Name), SignPad, null, false);
        }

        // What a press switched on stays on without showing it: said each time it changes.
        void WatchSwitches(double now)
        {
            var seen = new Dictionary<Rule, bool>();
            foreach (var s in seats.Where(x => x.Host != null))
            {
                if (s.Host.Layer == null) foreach (var r in ProfileOf(s).Rules.Where(r => r.Enabled && r.Trigger == TriggerMode.Toggle && r.Mode != RuleMode.Action && r.Mode != RuleMode.Wheel))
                {
                    bool on = s.Host.IsActive(r), before;
                    if (switched.TryGetValue(r, out before) && before != on && !EditorOpen) Over(Of(s, Labels.Switched(r, on)), r.Mode == RuleMode.Recoil ? SignAim : SignRule, s);
                    seen[r] = on;
                }
                bool lost = s.Gone && now - s.GoneAt > LostMs;
                if (lost == s.LossTold || s.Gone && !lost) continue;
                s.LossTold = lost;
                Over(lost ? L.T("{0}: unplugged", NameOf(s)) : L.T("{0}: plugged back in", NameOf(s)), lost ? SignProblem : SignPad, s);
            }
            switched = seen; // a rule of another profile starts again from nothing
        }

        void ShowPadOver(bool on)
        {
            config.PadOver = on;
            SaveConfig();
            ShowOver();
        }

        bool PadOverWanted { get { return config.PadOver && Slot >= 0 && placing == null; } }

        void DrawPadOver(double now, Pad input, ICollection<Btn> sent, Pad? output, ICollection<string> down)
        {
            if (padOver == null) { padOver = new PadWindow(); Dress(padOver.Picture, config.PadLook); LookOver(); }
            if (now >= nextPlace || !padOver.Shown)
            {
                nextPlace = now + 400;
                int front = services.FrontProcess();
                padOver.Put(config.PadLook, services.GameScreen(), front != padOverFront);
                padOverFront = front;
            }
            // Without the hidden mode the game also has the real controller: both are shown as one.
            if (output == null || Simple) { output = Both(input, output ?? new Pad()); sent = sent.Union(output.Value.Held()).ToList(); }
            padOver.View.Show(true, input, sent, output, now);
            padOver.View.ShowRear(down);
        }

        static Pad Both(Pad mine, Pad added)
        {
            mine.Buttons |= added.Buttons;
            mine.More |= added.More;
            mine.LT = Math.Max(mine.LT, added.LT);
            mine.RT = Math.Max(mine.RT, added.RT);
            if (added.LX != 0 || added.LY != 0) { mine.LX = added.LX; mine.LY = added.LY; }
            if (added.RX != 0 || added.RY != 0) { mine.RX = added.RX; mine.RY = added.RY; }
            return mine;
        }

        // The drawing follows the controller chosen in the window.
        void LookOver() { if (padOver != null) LookLikeMine(padOver.Picture); }
        void LookLikeMine(PadPicture picture) { picture.Look(Labels.HeldShape, shownLight, rear.Keys.Where(GamepadView.RearNames.Contains).ToList()); }

        Dictionary<string, Brush> ColoursOf(OverLook look) { return Palette.Paint(config.Theme, config.Accent, config.Background, look.Accent, look.Back); }

        void Dress(IOverPiece piece, OverLook look)
        {
            piece.Paint(ColoursOf(look));
            ((UIElement)piece).Opacity = look.Opacity / 100.0;
        }

        void DressOver()
        {
            if (message != null) Dress(message.Card, config.NoticeLook);
            if (padOver != null) Dress(padOver.Picture, config.PadLook);
            nextPlace = 0;
        }

        // The window leaves meanwhile: the game is behind what is being placed.
        void EditOver()
        {
            if (placing != null) return;
            var card = new MessageCard();
            card.Write(L.T("Messages will be shown here"), SignPad, "Accent");
            var picture = new PadPicture();
            LookLikeMine(picture);
            var sample = new Pad { LX = 14000, LY = 20000, RT = 170 };
            sample.Set(Btn.A, true);
            sample.Set(Btn.RB, true);
            picture.View.Show(true, sample, sample.Held(), sample, 0);
            var editor = placing = new OverEditor(config, services.GameScreen(), card, picture, ColoursOf) { ShowActivated = ShowActivated };
            editor.Closed += (s, e) =>
            {
                if (placing == null) return; // the tool closes
                placing = null;
                if (editor.Kept)
                {
                    config.Notices = editor.Message.On;
                    config.NoticeLook = editor.Message.Look;
                    config.PadOver = editor.Controller.On;
                    config.PadLook = editor.Controller.Look;
                    SaveConfig();
                    DressOver();
                    ShowOver();
                }
                ShowAgain();
                if (editor.Kept) Try();
            };
            if (message != null) message.Hide();
            if (padOver != null) padOver.Hide();
            Hide();
            editor.Show();
            if (ShowActivated) editor.Activate();
        }

        void CloseOver()
        {
            var editor = placing;
            placing = null;
            if (editor != null) editor.Close();
            if (message != null) message.Close();
            if (padOver != null) padOver.Close();
        }
    }
}
