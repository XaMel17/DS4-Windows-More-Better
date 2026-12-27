using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MoreBetter
{
    // Only the titles in the pages, and the explanations under the mouse.
    static partial class Tests
    {
        // What the mouse gets there: the nearest hint, going up.
        static string HintAt(FrameworkElement root, FrameworkElement title)
        {
            var at = title.TranslatePoint(new Point(Math.Min(title.ActualWidth, 20) / 2, title.ActualHeight / 2), root);
            for (var x = root.InputHitTest(at) as DependencyObject; x != null; x = VisualTreeHelper.GetParent(x))
            {
                var tip = x is FrameworkElement ? ((FrameworkElement)x).ToolTip as string : null;
                if (!string.IsNullOrEmpty(tip)) return tip;
            }
            return "";
        }

        static FrameworkElement TitleOf(FrameworkElement over)
        {
            if (over is TextBlock) return over;
            var titles = All<TextBlock>(over).Where(t => !(t is Hint) && t.IsVisible && t.ActualWidth > 0 && t.Text.Length > 1 && t.Style != Ui.Res<Style>("Icon")).ToList();
            var buttons = over is ButtonBase ? new List<TextBlock>() : All<ButtonBase>(over).SelectMany(b => All<TextBlock>(b)).ToList();
            return titles.FirstOrDefault(t => !buttons.Contains(t)) ?? titles.FirstOrDefault() ?? over;
        }

        // As Windows shows it, drawn in the picture of the window.
        static void ShootHint(MainWindow w, FrameworkElement over, string file)
        {
            var root = (FrameworkElement)w.Content;
            var tip = new ToolTip { Content = over.ToolTip };
            tip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            tip.Arrange(new Rect(tip.DesiredSize));
            tip.UpdateLayout();
            Pump(350);
            var all = new DrawingVisual();
            using (var dc = all.RenderOpen())
            {
                dc.DrawRectangle(new VisualBrush(root) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, root.ActualWidth, root.ActualHeight) }, null, new Rect(root.RenderSize));
                var at = over.TranslatePoint(new Point(0, over.ActualHeight + ToolTipService.GetVerticalOffset(over)), root);
                dc.DrawRectangle(new VisualBrush(tip) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, new Rect(at, tip.DesiredSize));
            }
            var image = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            image.Render(all);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(image));
            using (var s = File.Create(file)) png.Save(s);
        }

        static void Hints(string folder)
        {
            var work = Path.Combine(folder, "app");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            var first = new Config { StartOnOpen = true };
            first.Profile.Rules.Add(new Rule { Source = "PAD:B", Target = "X", Mode = RuleMode.Remap });
            first.Save(Path.Combine(work, "config.json"));
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Motion.Force = false;

            var hint = new Hint { Text = "Why", Style = Ui.Res<Style>("Help"), Margin = new Thickness(0, 4, 0, 0) };
            var more = new Hint { Text = "And how", Style = Ui.Res<Style>("Help") };
            var texts = new StackPanel { Children = { new TextBlock { Text = "Title" }, hint, more } };
            var row = new DockPanel { Children = { new Button(), texts } };
            var alone = new Hint { Text = "About the row", Style = Ui.Res<Style>("Help"), About = row };
            var title = new TextBlock { Text = "Other title" };
            var under = new Hint { Text = "Under it", Style = Ui.Res<Style>("Help") };
            var check = new CheckBox { Content = new StackPanel { Children = { new TextBlock { Text = "Switch" }, new Hint { Text = "What it does", Style = Ui.Res<Style>("Help") } } } };
            var small = new Window { Left = -20000, Width = 300, Height = 300, ShowActivated = false, ShowInTaskbar = false, Content = new StackPanel { Children = { row, alone, title, under, new Slider(), check } } };
            small.Show();
            Pump(100);
            Check((string)row.ToolTip == "About the row\nWhy\nAnd how" && hint.DesiredSize.Height == 0 && hint.Margin == new Thickness(0), "out of the page, all of them on their row");
            Check((string)title.ToolTip == "Under it" && (string)check.ToolTip == "What it does", "on the title above, or on the whole switch");
            hint.Foreground = Ui.Brush("Amber");
            Pump(50);
            Check((string)row.ToolTip == "About the row\nAnd how" && hint.DesiredSize.Height > 10 && hint.Margin.Top == 4, "a warning comes back in the page");
            hint.Foreground = Ui.Brush("Muted");
            more.Stays = true;
            Pump(50);
            Check((string)row.ToolTip == "About the row\nWhy" && hint.DesiredSize.Height == 0 && more.DesiredSize.Height > 10, "and goes once it is solved; what has to be read now stays");
            hint.Text = ""; alone.Visibility = Visibility.Collapsed; under.Text = "Changed";
            Pump(50);
            Check(row.ToolTip == null && (string)title.ToolTip == "Changed", "nothing to say: no empty box, and it follows the text");
            small.Close();

            foreach (var kind in new[] { "xbox", "ps5" })
            {
                var pads = new FakePads();
                var w = OpenWindow(new SafeServices(work) { Pads = pads, HidHide = new FakeHidHide(), CanHide = () => true, HasBus = () => true, FrontProcess = () => 1, ProcessName = id => "other", NewPad = k => new FakeOut() });
                var root = (FrameworkElement)w.Content;
                if (kind == "ps5") { pads.Vid = Models.Sony; pads.Product = Models.DualSense; }
                Pump(800);
                int seen = 0;
                var silent = new List<string>();
                var stays = new List<string>();
                foreach (var tab in new[] { "TabRules", "TabSticks", "TabTriggers", "TabMotion", "TabControllers", "TabApp" })
                {
                    Click(Find<RadioButton>(root, tab));
                    Pump(200);
                    foreach (var b in All<Button>(root).Where(b => b.IsVisible && (b.Name == "More")).ToList()) { Click(b); Pump(60); }
                    foreach (var h in All<Hint>(root).Where(h => h.IsVisible && h.Waits && h.Text.Length > 0).ToList())
                    {
                        seen++;
                        var over = h.Over;
                        if (over == null) { silent.Add(h.Text); continue; }
                        var name = TitleOf(over);
                        name.BringIntoView();
                        Pump(15);
                        if (h.DesiredSize.Height > 0 || !HintAt(root, name).Contains(h.Text)) silent.Add(tab + ": " + h.Text + " (" + HintAt(root, name) + ")");
                    }
                    stays.AddRange(All<TextBlock>(root).Where(t => t.IsVisible && t.DesiredSize.Height > 0 && t.Text.Length > 45).Select(t => tab + ": " + t.Text));
                }
                Check(seen > 25 && silent.Count == 0, kind + ": " + seen + " explanations, each one under the mouse " + string.Join(" | ", silent));
                foreach (var t in stays.Distinct()) report.Add("      stays: " + t);
                if (kind == "xbox")
                {
                    Click(Find<RadioButton>(root, "TabControllers"));
                    Pump(200);
                    Find<ScrollViewer>(root, "ControllersPage").ScrollToTop();
                    ShootHint(w, Find<CheckBox>(root, "UsePhone"), Path.Combine(folder, "1-over.png"));
                    w.SetLanguage("fr");
                    Pump(200);
                    ShootHint(w, Find<CheckBox>(root, "UsePhone"), Path.Combine(folder, "2-over-fr.png"));
                    ShootHint(w, Find<Hint>(root, "ModeHelp").Over, Path.Combine(folder, "3-over-fr.png"));
                }
                w.Quit();
            }
        }
    }
}
