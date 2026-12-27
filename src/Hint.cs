using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace MoreBetter
{
    // An explanation. The page only keeps the titles: it shows when the mouse rests on what it is about.
    // A warning, which is coloured, or what has to be read now stays in the page.
    public sealed class Hint : TextBlock
    {
        // What it explains, when that isn't the row or the title right above.
        public static readonly DependencyProperty AboutProperty = DependencyProperty.Register("About", typeof(FrameworkElement), typeof(Hint), new PropertyMetadata(null, Again));
        public FrameworkElement About { get { return (FrameworkElement)GetValue(AboutProperty); } set { SetValue(AboutProperty, value); } }

        public static readonly DependencyProperty StaysProperty = DependencyProperty.Register("Stays", typeof(bool), typeof(Hint), new PropertyMetadata(false, Again));
        public bool Stays { get { return (bool)GetValue(StaysProperty); } set { SetValue(StaysProperty, value); } }

        static readonly DependencyProperty HintsProperty = DependencyProperty.RegisterAttached("Hints", typeof(List<Hint>), typeof(Hint));
        static void Again(DependencyObject x, DependencyPropertyChangedEventArgs e) { ((Hint)x).Follow(); }

        static Hint()
        {
            TextProperty.OverrideMetadata(typeof(Hint), new FrameworkPropertyMetadata(new PropertyChangedCallback(Again)));
            ForegroundProperty.OverrideMetadata(typeof(Hint), new FrameworkPropertyMetadata(new PropertyChangedCallback(Again)));
        }

        FrameworkElement over;
        Thickness? margin;

        public Hint()
        {
            Loaded += (s, e) => Follow();
            IsVisibleChanged += (s, e) => Follow();
        }

        internal FrameworkElement Over { get { return over; } }
        public bool Waits { get { return margin.HasValue; } }

        protected override void OnInitialized(EventArgs e)
        {
            base.OnInitialized(e);
            Follow();
        }

        void Follow()
        {
            if (!IsInitialized) return;
            bool waits = !Stays && ColourOf(Foreground) != ColourOf(Ui.Brush("Amber"));
            if (waits && !margin.HasValue) { margin = Margin; Margin = new Thickness(0); Height = 0; }
            else if (!waits && margin.HasValue) { Margin = margin.Value; margin = null; ClearValue(HeightProperty); }

            var now = Parent == null ? null : Area();
            if (now != over && over != null) { Of(over).Remove(this); Tell(over); }
            over = now;
            if (over == null) return;
            var all = Of(over);
            if (!all.Contains(this)) all.Add(this);
            Tell(over);
        }

        static Color? ColourOf(Brush b) { var plain = b as SolidColorBrush; return plain != null ? plain.Color : (Color?)null; }

        static List<Hint> Of(FrameworkElement x)
        {
            var all = (List<Hint>)x.GetValue(HintsProperty);
            if (all == null) x.SetValue(HintsProperty, all = new List<Hint>());
            return all;
        }

        static void Tell(FrameworkElement x)
        {
            var text = string.Join("\n", Of(x).Where(h => h.Waits && h.IsVisible && h.Text.Length > 0).Select(h => h.Text));
            if (text.Length == 0) { x.ClearValue(ToolTipProperty); return; }
            if ((x.ToolTip as string) == text) return;
            x.ToolTip = text;
            ToolTipService.SetInitialShowDelay(x, 250);
            ToolTipService.SetShowDuration(x, 60000);
            ToolTipService.SetShowOnDisabled(x, true);
            ToolTipService.SetPlacement(x, PlacementMode.Bottom);
            ToolTipService.SetVerticalOffset(x, x is TextBlock ? 4 : 0);
            // The empty part of a row counts too.
            var panel = x as Panel;
            if (panel != null && panel.Background == null) panel.Background = Brushes.Transparent;
            var border = x as Border;
            if (border != null && border.Background == null) border.Background = Brushes.Transparent;
        }

        FrameworkElement Area()
        {
            if (About != null) return About;
            for (var x = Parent as FrameworkElement; x is Panel || x is ToggleButton; x = x.Parent as FrameworkElement) if (x is ToggleButton) return x;
            var panel = Parent as Panel;
            if (panel == null) return null;
            if (OnlyTexts(panel))
            {
                var row = panel.Parent as DockPanel;
                return row != null && row.Children.Cast<UIElement>().All(c => c == panel || c is ButtonBase || c is Border || c is TextBlock || c is StackPanel && ((StackPanel)c).Children.OfType<TextBlock>().Count() == 0) ? (FrameworkElement)row : panel;
            }
            for (int i = panel.Children.IndexOf(this) - 1; i >= 0; i--) if (!(panel.Children[i] is Hint)) return panel.Children[i] as FrameworkElement;
            return panel;
        }

        static bool OnlyTexts(Panel p) { return p.Children.Cast<UIElement>().All(c => c is TextBlock || c is Panel && OnlyTexts((Panel)c)) && p.Children.OfType<Hint>().Count() < p.Children.Count; }
    }
}
