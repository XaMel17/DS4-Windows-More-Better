using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows;

namespace MoreBetter
{
    public partial class MainWindow
    {
        sealed class Copied { public Profile To; public bool Replaced; public Action Undo; }

        void CopyMenu(Rule rule, UIElement near)
        {
            var from = config.Profile;
            var others = config.Profiles.Where(p => p != from).ToList();
            var menu = Menu(near);
            Add(menu, "\uE8C8", L.T("For another button"), () => Duplicate(rule));
            foreach (var other in others) { var p = other; Add(menu, "\uE72A", L.T("To “{0}”", p.Name), () => CopyTo(rule, from, new[] { p })).IsEnabled = !LeadsTo(rule, p); }
            if (others.Count > 1) Add(menu, "\uE72A", L.T("To all the other profiles"), () => CopyTo(rule, from, others));
            Add(menu, "\uE710", L.T("To a new profile"), () =>
            {
                var p = new Profile { Name = FreeName(L.T("New profile")) };
                Copy(rule, from, p);
                Append(p);
                Rename(p);
            });
            menu.IsOpen = true;
        }

        // In the profile it brings, a rule would do nothing, or take the place of the one that comes back.
        static bool LeadsTo(Rule rule, Profile p) { return rule.Mode == RuleMode.Action && Act.NeedsProfile(rule.Action) && rule.Argument == p.Name; }

        void CopyTo(Rule rule, Profile from, ICollection<Profile> chosen)
        {
            var done = chosen.Where(p => !LeadsTo(rule, p)).Select(p => Copy(rule, from, p)).Where(c => c != null).ToList();
            if (done.Count == 0) { Toast(chosen.Count == 1 ? L.T("“{0}” already has this rule", chosen.First().Name) : L.T("The other profiles already have this rule")); return; }
            var changed = done.Select(c => c.To).ToList();
            ShowCopies(changed);
            bool one = done.Count == 1, replaced = done.Any(c => c.Replaced);
            var text = one ? replaced ? L.T("Copied to “{0}”, instead of its rule for this button", changed[0].Name) : L.T("Copied to “{0}”", changed[0].Name)
                : replaced ? L.T("Copied to {0} profiles, instead of their rules for this button", done.Count) : L.T("Copied to {0} profiles", done.Count);
            Toast(text, L.T("Cancel"), () => { foreach (var c in done) c.Undo(); ShowCopies(changed); });
        }

        void ShowCopies(ICollection<Profile> changed)
        {
            if (changed.Contains(config.Profile)) BuildRules();
            BuildProfiles();
            Apply();
            foreach (var s in seats.Where(x => x != chosen && x.Host != null && changed.Contains(ProfileOf(x)))) s.Host.SetProfile(ProfileOf(s), config.Profiles, RearOf(s));
        }

        // Null when the profile has this rule already.
        Copied Copy(Rule rule, Profile from, Profile to)
        {
            RearLinks here = new RearLinks(rearMap, from.Rules, from.Names.Keys), there = new RearLinks(rearMap, to.Rules, to.Names.Keys);
            Func<Rule, Rule> carry = r => there.Kept(here.Mine(r));
            var copy = carry(rule);
            copy.Enabled = copy.Validate() == null;
            var text = Written(copy);
            // Two rules can share a button on purpose: copied one after the other, they stay together.
            var beside = new HashSet<string>(from.Rules.Where(r => r != rule).Select(r => Written(carry(r))));
            var old = to.Rules.Where(r => Written(r) == text || r.Enabled && SameButton(r, copy) && !beside.Contains(Written(r))).ToList();
            if (old.Any(r => r.Enabled == copy.Enabled && Written(r) == text)) return null;

            var names = new List<string>();
            var used = new HashSet<string>(to.Rules.SelectMany(Signals));
            foreach (var pair in Signals(rule).Zip(Signals(copy), (a, b) => new { From = a, To = b }))
            {
                string name;
                if (!from.Names.TryGetValue(pair.From, out name) || used.Contains(pair.To) || to.Names.ContainsKey(pair.To)) continue;
                to.Names[pair.To] = name;
                names.Add(pair.To);
            }

            var places = old.Select(r => new KeyValuePair<int, Rule>(to.Rules.IndexOf(r), r)).ToList();
            foreach (var r in old) to.Rules.Remove(r);
            to.Rules.Insert(places.Count > 0 ? places[0].Key : to.Rules.Count, copy);
            return new Copied
            {
                To = to, Replaced = old.Any(r => r.Enabled),
                Undo = () =>
                {
                    if (!to.Rules.Remove(copy)) return;
                    foreach (var p in places) to.Rules.Insert(Math.Min(p.Key, to.Rules.Count), p.Value);
                    foreach (var n in names) to.Names.Remove(n);
                }
            };
        }

        static IEnumerable<string> Signals(Rule r) { return Rule.Parts(r.Source).Concat(Rule.Parts(r.While)); }

        // A recoil rule leaves its button to the others.
        static bool SameButton(Rule a, Rule b) { return a.Start == b.Start && a.Gesture == b.Gesture && (a.Mode == RuleMode.Recoil) == (b.Mode == RuleMode.Recoil); }

        static string Written(Rule r)
        {
            var c = r.Clone();
            c.Enabled = true;
            c.Source = Rule.Key(c.Source);
            return new JavaScriptSerializer().Serialize(c);
        }
    }
}
