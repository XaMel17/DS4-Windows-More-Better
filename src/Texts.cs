using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace MoreBetter
{
    interface ILocalized { void Localize(); }

    // The code is in English. fr.txt has one "English => French" line per text.
    static class L
    {
        public const string English = "en", French = "fr";

        static readonly Dictionary<string, string> french = Read("fr.txt");
        static readonly HashSet<string> missing = new HashSet<string>();
        static readonly DependencyProperty[] Translated = { TextBlock.TextProperty, ContentControl.ContentProperty, FrameworkElement.ToolTipProperty, FrameworkElement.TagProperty, AutomationProperties.NameProperty };
        static readonly DependencyProperty OriginalsProperty = DependencyProperty.RegisterAttached("Originals", typeof(Dictionary<DependencyProperty, string>), typeof(L));
        static volatile string language = English;

        public static string Language { get { return language; } }
        public static CultureInfo Culture { get { return CultureInfo.GetCultureInfo(language == French ? "fr-FR" : "en-US"); } }

        public static List<string> Missing { get { lock (missing) return missing.ToList(); } }

        static Dictionary<string, string> Read(string file)
        {
            var texts = new Dictionary<string, string>();
            using (var s = new StreamReader(typeof(L).Assembly.GetManifestResourceStream(file)))
                for (string line; (line = s.ReadLine()) != null; )
                {
                    int i = line.IndexOf(" => ", StringComparison.Ordinal);
                    if (i > 0) texts[line.Substring(0, i)] = line.Substring(i + 4);
                }
            return texts;
        }

        public static void Use(string wanted) { language = wanted == French ? French : English; }

        public static string T(string text)
        {
            if (language != French) return text;
            string t;
            if (french.TryGetValue(text, out t)) return t;
            lock (missing) missing.Add(text);
            return text;
        }

        public static string T(string format, params object[] values) { return string.Format(Culture, T(format), values); }

        public static void Learn(DependencyObject root)
        {
            foreach (var x in Tree(root).ToList())
            {
                var originals = Translated.Select(p => new { Key = p, Text = x.ReadLocalValue(p) as string }).Where(o => o.Text != null && french.ContainsKey(o.Text)).ToDictionary(o => o.Key, o => o.Text);
                if (originals.Count > 0) x.SetValue(OriginalsProperty, originals);
            }
            Refresh(root);
        }

        public static void Refresh(DependencyObject root)
        {
            foreach (var x in Tree(root).ToList())
            {
                var own = x as ILocalized;
                if (own != null) own.Localize();
                var originals = (Dictionary<DependencyProperty, string>)x.GetValue(OriginalsProperty);
                if (originals != null) foreach (var o in originals) x.SetValue(o.Key, T(o.Value));
            }
        }

        static IEnumerable<DependencyObject> Tree(DependencyObject root)
        {
            yield return root;
            if (root is ILocalized) yield break; // names its own children
            foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<FrameworkElement>())
                foreach (var x in Tree(child)) yield return x;
        }
    }
}
