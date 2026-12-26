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

        // Each language in its own words. English is in the code, the others in a file named after them.
        public static readonly KeyValuePair<string, string>[] All = new[] { English, "English", French, "Français", "es", "Español", "de", "Deutsch", "it", "Italiano", "pt", "Português" }
            .Select((x, i) => new { x, i }).GroupBy(p => p.i / 2, p => p.x).Select(g => new KeyValuePair<string, string>(g.First(), g.Last())).ToArray();
        static readonly Dictionary<string, Dictionary<string, string>> files = All.Skip(1).ToDictionary(a => a.Key, a => Read(a.Key + ".txt"));
        static readonly Dictionary<string, string> french = files[French];
        static volatile Dictionary<string, string> texts;
        static readonly HashSet<string> missing = new HashSet<string>();
        static readonly DependencyProperty[] Translated = { TextBlock.TextProperty, ContentControl.ContentProperty, FrameworkElement.ToolTipProperty, FrameworkElement.TagProperty, AutomationProperties.NameProperty };
        static readonly DependencyProperty OriginalsProperty = DependencyProperty.RegisterAttached("Originals", typeof(Dictionary<DependencyProperty, string>), typeof(L));
        static volatile string language = English;

        public static string Language { get { return language; } }
        public static CultureInfo Culture { get { return CultureInfo.GetCultureInfo(language == English ? "en-US" : language + "-" + (language == "pt" ? "BR" : language.ToUpperInvariant())); } }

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

        public static bool Knows(string wanted) { return All.Any(a => a.Key == wanted); }
        public static string NameOf(string wanted) { return All.First(a => a.Key == wanted).Value; }

        public static void Use(string wanted)
        {
            language = Knows(wanted) ? wanted : English;
            texts = language == English ? null : files[language];
        }

        // For a report that everybody can read, whatever the language of the window.
        [ThreadStatic] static bool plain;
        public static T InEnglish<T>(Func<T> make)
        {
            bool was = plain;
            plain = true;
            try { return make(); }
            finally { plain = was; }
        }

        public static string T(string text)
        {
            var known = plain ? null : texts;
            if (known == null) return text;
            string t;
            if (known.TryGetValue(text, out t)) return t;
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
