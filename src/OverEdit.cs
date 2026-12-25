using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Rectangle = System.Drawing.Rectangle;

namespace MoreBetter
{
    // Full screen, above the game: what is drawn over it is dragged, resized and coloured there.
    public class OverEditor : Window
    {
        const double Grip = 13;
        const int Near = 9;
        static readonly string[] Backs = new[] { "#000000" }.Concat(Palette.Backgrounds).ToArray();

        internal class Item
        {
            public IOverPiece Piece;
            public OverLook Look, Usual;
            public bool On;
            public Rectangle Place;
            public readonly Grid Box = new Grid { Cursor = Cursors.SizeAll, Background = Brushes.Transparent };
            public readonly Border Frame = new Border { BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(4), Margin = new Thickness(-5) };
            public readonly Border[] Grips = new Border[4];
        }

        readonly FrameworkElement root = (FrameworkElement)Ui.Load("OverEdit.xaml");
        readonly Rectangle screen;
        readonly Func<OverLook, Dictionary<string, Brush>> colours;
        readonly Canvas stage;
        readonly FrameworkElement panel;
        readonly Item[] items;
        readonly RadioButton[] tabs;
        readonly CheckBox shown;
        readonly HueStrip accentHue, backHue;
        readonly Slider size, opacity;
        readonly Dictionary<string, RadioButton> accents = new Dictionary<string, RadioButton>(), backs = new Dictionary<string, RadioButton>();
        readonly Line across = Guide(), along = Guide();
        Item chosen;
        bool filling;
        double scale = 1;

        // What the mouse holds: an item by its middle (-1) or by one of its corners, or the panel.
        Item held;
        int grip;
        Point from;
        Rectangle start;
        int startSize;
        bool panelHeld;
        Point panelAt;

        internal bool Kept { get; private set; }
        internal Item Message { get { return items[0]; } }
        internal Item Controller { get { return items[1]; } }
        internal Item Chosen { get { return chosen; } }
        internal Item Held { get { return held; } }
        internal bool PanelHeld { get { return panelHeld; } }
        internal FrameworkElement Root { get { return root; } }
        T Get<T>(string name) where T : class { return (T)root.FindName(name); }
        static Line Guide() { return new Line { Stroke = Ui.Brush("Accent"), StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 5, 4 }, Visibility = Visibility.Collapsed, IsHitTestVisible = false }; }

        public OverEditor(Config config, Rectangle screen, MessageCard card, PadPicture picture, Func<OverLook, Dictionary<string, Brush>> colours)
        {
            this.screen = screen;
            this.colours = colours;
            Title = "DS4 Windows More Better";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = Top = -30000;
            Content = root;
            stage = Get<Canvas>("Stage");
            panel = Get<FrameworkElement>("Panel");
            items = new[]
            {
                new Item { Piece = card, Look = config.NoticeLook.Copy(), Usual = OverLook.OfMessages(), On = config.Notices },
                new Item { Piece = picture, Look = config.PadLook.Copy(), Usual = OverLook.OfController(), On = config.PadOver }
            };
            stage.Children.Add(across);
            stage.Children.Add(along);
            foreach (var item in items) Build(item);

            tabs = new[] { Get<RadioButton>("ForMessages"), Get<RadioButton>("ForController") };
            for (int i = 0; i < tabs.Length; i++) { var item = items[i]; tabs[i].Click += (s, e) => Choose(item); }
            shown = Get<CheckBox>("Shown");
            shown.Click += (s, e) => { chosen.On = shown.IsChecked == true; Draw(chosen); };
            FillSpots("AccentList", accents, Palette.Accents, c => chosen.Look.Accent = c);
            FillSpots("BackList", backs, Backs, c => chosen.Look.Back = c);
            accentHue = Get<HueStrip>("AccentHue");
            accentHue.Picked += h => { chosen.Look.Accent = Palette.Text(Palette.FromHue(h)); Recolour(); };
            backHue = Get<HueStrip>("BackHue");
            backHue.Show(part => BackOf(part * 360));
            backHue.Picked += h => { chosen.Look.Back = Palette.Text(BackOf(h)); Recolour(); };
            size = Get<Slider>("Size");
            size.ValueChanged += (s, e) => { if (filling) return; chosen.Look.Size = (int)size.Value; Draw(chosen); };
            opacity = Get<Slider>("Opacity");
            opacity.ValueChanged += (s, e) => { if (filling) return; chosen.Look.Opacity = (int)opacity.Value; Draw(chosen); };
            Get<Button>("Reset").Click += (s, e) => { chosen.Look = chosen.Usual.Copy(); Recolour(); };
            Get<Button>("Cancel").Click += (s, e) => Close();
            Get<Button>("Done").Click += (s, e) => Keep();

            stage.MouseMove += (s, e) => { if (held != null) Drag(e.GetPosition(stage)); };
            stage.MouseLeftButtonUp += (s, e) => stage.ReleaseMouseCapture();
            stage.LostMouseCapture += (s, e) => LetGo();
            panel.MouseLeftButtonDown += (s, e) => { panelHeld = true; from = e.GetPosition(root); panelAt = new Point(Canvas.GetLeft(panel), Canvas.GetTop(panel)); panel.CaptureMouse(); e.Handled = true; };
            panel.MouseMove += (s, e) => { if (panelHeld) PutPanel(panelAt + (e.GetPosition(root) - from)); };
            panel.MouseLeftButtonUp += (s, e) => panel.ReleaseMouseCapture();
            panel.LostMouseCapture += (s, e) => { if (e.OriginalSource == panel) panelHeld = false; };

            chosen = items.LastOrDefault(i => i.On) ?? items[0];
            SourceInitialized += (s, e) => Overlay.Put(this, screen, false);
            Loaded += (s, e) =>
            {
                Overlay.Put(this, screen, false); // the size follows the scale of that screen
                Rescale(VisualTreeHelper.GetDpi(this).DpiScaleX);
            };
        }

        protected override void OnDpiChanged(DpiScale before, DpiScale now)
        {
            base.OnDpiChanged(before, now);
            if (!IsLoaded) return;
            Overlay.Put(this, screen, false);
            Rescale(now.DpiScaleX);
        }

        // Places are in pixels, WPF draws in units that Windows enlarges.
        internal void Rescale(double now)
        {
            scale = now;
            foreach (var item in items) Draw(item);
            Choose(chosen);
            panel.UpdateLayout();
            PutPanel(new Point((screen.Width / scale - panel.ActualWidth) / 2, (screen.Height / scale - panel.ActualHeight) / 2));
        }

        static Color BackOf(double hue) { return Palette.FromHue(hue % 360, .5, .17); }

        void Build(Item item)
        {
            var look = (FrameworkElement)item.Piece;
            look.IsHitTestVisible = false;
            item.Box.Children.Add(item.Frame);
            item.Box.Children.Add(look);
            for (int i = 0; i < 4; i++)
            {
                int corner = i;
                var g = item.Grips[i] = new Border { Width = Grip, Height = Grip, CornerRadius = new CornerRadius(3), Background = Ui.Brush("Text"), BorderBrush = Ui.Brush("Accent"), BorderThickness = new Thickness(2), Cursor = i == 0 || i == 3 ? Cursors.SizeNWSE : Cursors.SizeNESW };
                g.HorizontalAlignment = i % 2 == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right;
                g.VerticalAlignment = i < 2 ? VerticalAlignment.Top : VerticalAlignment.Bottom;
                g.Margin = new Thickness(-5 - Grip / 2);
                g.MouseLeftButtonDown += (s, e) => { Hold(item, corner, e.GetPosition(stage)); stage.CaptureMouse(); e.Handled = true; };
                item.Box.Children.Add(g);
            }
            item.Box.MouseLeftButtonDown += (s, e) => { Hold(item, -1, e.GetPosition(stage)); stage.CaptureMouse(); e.Handled = true; };
            stage.Children.Add(item.Box);
        }

        void FillSpots(string list, Dictionary<string, RadioButton> tiles, string[] offered, Action<string> choose)
        {
            foreach (var color in new[] { "" }.Concat(offered))
            {
                var c = color;
                var spot = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), BorderBrush = Ui.Brush("LineStrong") };
                if (c.Length > 0) spot.Background = new SolidColorBrush(Palette.Parse(c));
                var tile = tiles[c] = new RadioButton { Style = Ui.Res<Style>("Tile"), GroupName = list, Content = spot };
                tile.Click += (s, e) => { choose(c); Recolour(); };
                Get<Panel>(list).Children.Add(tile);
            }
        }

        internal void Choose(Item item)
        {
            chosen = item;
            for (int i = 0; i < items.Length; i++)
            {
                bool on = items[i] == item;
                tabs[i].IsChecked = on;
                items[i].Frame.BorderBrush = Ui.Brush(on ? "Accent" : "Muted");
                foreach (var g in items[i].Grips) g.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
                Panel.SetZIndex(items[i].Box, on ? 1 : 0);
            }
            Fill();
        }

        void Fill()
        {
            filling = true;
            var look = chosen.Look;
            shown.IsChecked = chosen.On;
            size.Value = look.Size;
            opacity.Value = look.Opacity;
            Get<TextBlock>("SizeText").Text = L.T("{0}%", look.Size);
            Get<TextBlock>("OpacityText").Text = L.T("{0}%", look.Opacity);
            MainWindow.ShowSpots(accents, look.Accent, Palette.Text(Palette.Get("Accent")));
            MainWindow.ShowSpots(backs, look.Back, Palette.Text(Palette.Get("Bg")));
            accentHue.Hue = accents.ContainsKey(look.Accent) ? -1 : Palette.Hue(Palette.Parse(look.Accent));
            backHue.Hue = backs.ContainsKey(look.Back) ? -1 : Palette.Hue(Palette.Parse(look.Back));
            filling = false;
        }

        void Recolour() { Draw(chosen); }

        void Draw(Item item)
        {
            item.Piece.Paint(colours(item.Look));
            var look = (FrameworkElement)item.Piece;
            look.Opacity = item.Look.Opacity / 100.0 * (item.On ? 1 : .3);
            var s = item.Piece.SizeOn(screen, item.Look.Size);
            item.Place = item.Look.On(screen, s.Width, s.Height);
            Canvas.SetLeft(item.Box, (item.Place.X - screen.X) / scale);
            Canvas.SetTop(item.Box, (item.Place.Y - screen.Y) / scale);
            item.Box.Width = item.Place.Width / scale;
            item.Box.Height = item.Place.Height / scale;
            if (item == chosen) Fill();
        }

        // Always whole on the screen.
        void PutPanel(Point at)
        {
            Canvas.SetLeft(panel, Math.Max(0, Math.Min(screen.Width / scale - panel.ActualWidth, at.X)));
            Canvas.SetTop(panel, Math.Max(0, Math.Min(screen.Height / scale - panel.ActualHeight, at.Y)));
        }

        internal void Hold(Item item, int corner, Point mouse)
        {
            Choose(item);
            Focus();
            held = item;
            grip = corner;
            from = mouse;
            start = item.Place;
            startSize = item.Look.Size;
        }

        internal void Drag(Point mouse)
        {
            int dx = (int)Math.Round((mouse.X - from.X) * scale), dy = (int)Math.Round((mouse.Y - from.Y) * scale);
            if (grip < 0) Move(start.X + dx, start.Y + dy, true); else Stretch(dx, dy);
        }

        internal void LetGo()
        {
            held = null;
            across.Visibility = along.Visibility = Visibility.Collapsed;
        }

        // Holds a little on the edges and on the middle of the screen.
        void Move(int x, int y, bool sticky)
        {
            var p = chosen.Place;
            int edge = screen.Height / 45;
            bool midX = false, midY = false;
            if (sticky)
            {
                x = Stick(x, screen.X + edge, screen.Right - edge - p.Width, screen.X + (screen.Width - p.Width) / 2, out midX);
                y = Stick(y, screen.Y + edge, screen.Bottom - edge - p.Height, screen.Y + (screen.Height - p.Height) / 2, out midY);
            }
            chosen.Look.MoveTo(screen, x, y, p.Width, p.Height);
            Draw(chosen);
            double w = screen.Width / scale, h = screen.Height / scale;
            along.X1 = along.X2 = w / 2; along.Y2 = h;
            across.Y1 = across.Y2 = h / 2; across.X2 = w;
            along.Visibility = midX ? Visibility.Visible : Visibility.Collapsed;
            across.Visibility = midY ? Visibility.Visible : Visibility.Collapsed;
        }

        int Stick(int at, int first, int last, int middle, out bool isMiddle)
        {
            int near = (int)(Near * scale);
            isMiddle = Math.Abs(at - middle) <= near;
            return isMiddle ? middle : Math.Abs(at - first) <= near ? first : Math.Abs(at - last) <= near ? last : at;
        }

        // The opposite corner stays where it is.
        void Stretch(int dx, int dy)
        {
            bool right = grip % 2 == 1, bottom = grip >= 2;
            int fixedX = right ? start.X : start.Right, fixedY = bottom ? start.Y : start.Bottom;
            double wider = (start.Width + (right ? dx : -dx)) / (double)start.Width, taller = (start.Height + (bottom ? dy : -dy)) / (double)start.Height;
            double room = Math.Min((right ? screen.Right - fixedX : fixedX - screen.X) / (double)start.Width, (bottom ? screen.Bottom - fixedY : fixedY - screen.Y) / (double)start.Height);
            chosen.Look.Size = Math.Max(OverLook.Least, Math.Min(OverLook.Most, (int)(startSize * Math.Min(room, Math.Max(wider, taller)))));
            var s = chosen.Piece.SizeOn(screen, chosen.Look.Size);
            chosen.Look.MoveTo(screen, right ? fixedX : fixedX - s.Width, bottom ? fixedY : fixedY - s.Height, s.Width, s.Height);
            Draw(chosen);
        }

        void Keep() { Kept = true; Close(); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled) return;
            e.Handled = true;
            int step = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 10 : 1;
            var p = chosen.Place;
            if (e.Key == Key.Escape) Close();
            else if (e.Key == Key.Enter) Keep();
            else if (e.Key == Key.Left) Move(p.X - step, p.Y, false);
            else if (e.Key == Key.Right) Move(p.X + step, p.Y, false);
            else if (e.Key == Key.Up) Move(p.X, p.Y - step, false);
            else if (e.Key == Key.Down) Move(p.X, p.Y + step, false);
            else e.Handled = false;
        }
    }
}
