using System;
using System.Collections.Generic;
using System.Linq;

namespace MoreBetter
{
    // A rear button has another signal on each controller. Its name, L4 for example, tells that it is the same one.
    public sealed class RearMap
    {
        // Numpad 1 to 4 is the order given in the README. Anything else is learned with Detect.
        public static readonly string[] Names = { "L4", "R4", "L5", "R5" }, UsualKeys = { "KEY:97", "KEY:98", "KEY:99", "KEY:100" };
        public static readonly RearMap Empty = new RearMap(new Dictionary<string, string>(), new Dictionary<string, string>[0]);

        readonly Dictionary<string, string> own = new Dictionary<string, string>(), here = new Dictionary<string, string>(), away = new Dictionary<string, string>();

        // Both are written name => signal: this controller, then the others.
        public RearMap(IDictionary<string, string> mine, IEnumerable<IDictionary<string, string>> others)
        {
            foreach (var r in mine) { own[r.Value] = r.Key; here[r.Key] = r.Value; }
            var unclear = new HashSet<string>();
            foreach (var r in others.SelectMany(o => o))
            {
                string name;
                if (away.TryGetValue(r.Value, out name) && name != r.Key) unclear.Add(r.Value); else away[r.Value] = r.Key;
            }
            // Those keys belong to this controller as soon as it types one of them.
            if (!UsualKeys.Any(own.ContainsKey)) for (int i = 0; i < Names.Length; i++) if (!away.ContainsKey(UsualKeys[i])) away[UsualKeys[i]] = Names[i];
            foreach (var s in unclear.Concat(own.Keys)) away.Remove(s);
        }

        public bool IsOwn(string signal) { return own.ContainsKey(signal); }

        // Name of a button that only another controller sends, or null.
        public string NameAway(string signal) { string name; return away.TryGetValue(signal, out name) ? name : null; }

        // What this controller sends for the same button, or null.
        public string Here(string signal) { string name, s; return away.TryGetValue(signal, out name) && here.TryGetValue(name, out s) ? s : null; }

        public string Plain(string source) { return Rule.Key(string.Join("+", Rule.Parts(source).Select(p => Here(p) ?? p))); }
    }

    // How the rules of a profile are read with one controller. A button keeps a single signal in a profile, whichever controller it is used from.
    // When a profile has rules for the button of this controller, those made with another one are left to that one.
    public sealed class RearLinks
    {
        readonly RearMap map;
        readonly Dictionary<string, string> kept = new Dictionary<string, string>();

        public RearLinks(RearMap map, IEnumerable<Rule> rules, IEnumerable<string> named = null, Rule always = null)
        {
            this.map = map;
            var list = rules.ToList();
            if (always != null) Take(Signals(always).Where(s => map.Here(s) != null));
            Take(list.Where(r => r.Enabled).SelectMany(Signals));
            Take(list.Where(r => !r.Enabled).SelectMany(Signals));
            if (named != null) Take(named);
        }

        static IEnumerable<string> Signals(Rule r) { return Rule.Parts(r.Source).Concat(Rule.Parts(r.While)).Where(p => !p.StartsWith("PAD:")); }

        void Take(IEnumerable<string> signals)
        {
            var list = signals.ToList();
            foreach (var s in list.Where(map.IsOwn)) if (!kept.ContainsKey(s)) kept[s] = s;
            foreach (var s in list) { var h = map.Here(s); if (h != null && !kept.ContainsKey(h)) kept[h] = s; }
        }

        // The signal to wait for, for one written in the profile.
        public string Mine(string signal)
        {
            string first;
            var h = map.Here(signal);
            return h == null || kept.TryGetValue(h, out first) && first != signal ? signal : h;
        }

        // The other way round: how the profile writes a button of this controller.
        public string Kept(string signal) { string s; return kept.TryGetValue(signal, out s) ? s : signal; }

        public Rule Mine(Rule r) { return Change(r, Mine); }
        public Rule Kept(Rule r) { return Change(r, Kept); }

        static Rule Change(Rule r, Func<string, string> change)
        {
            var copy = r.Clone();
            if (!string.IsNullOrEmpty(r.Source)) copy.Source = string.Join("+", Rule.Parts(r.Source).Select(change));
            copy.While = change(r.While);
            return copy;
        }
    }
}
