using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;

namespace MoreBetter
{
    static partial class Tests
    {
        static void Share(string folder)
        {
            ShareLogic();
            ShareSafety();
            RealBoard();
            ShareWindow(folder);
        }

        // Windows doesn't always give the fields in the same order.
        static string Whole(Profile p) { return Sorted(new JavaScriptSerializer().DeserializeObject(new JavaScriptSerializer().Serialize(p))); }

        static string Sorted(object v)
        {
            var fields = v as Dictionary<string, object>;
            var list = v as object[];
            return fields != null ? "{" + string.Join(",", fields.OrderBy(f => f.Key, StringComparer.Ordinal).Select(f => new JavaScriptSerializer().Serialize(f.Key) + ":" + Sorted(f.Value))) + "}"
                : list != null ? "[" + string.Join(",", list.Select(Sorted)) + "]" : new JavaScriptSerializer().Serialize(v);
        }

        static string Refused(string code) { try { ShareCode.Read(code); return ""; } catch (FormatException e) { return e.Message; } }

        // Every number, word and switch moved away from its default value.
        static void Stir(object o, Random random)
        {
            foreach (var f in o.GetType().GetFields().Where(f => !f.IsStatic && !f.IsLiteral && !f.IsInitOnly))
            {
                var v = f.GetValue(o);
                if (v is bool) f.SetValue(o, !(bool)v);
                else if (v is int) f.SetValue(o, (int)v + random.Next(1, 9));
                else if (v is double) f.SetValue(o, (double)v + random.Next(1, 9) / 8.0);
                else if (v is Enum) f.SetValue(o, Enum.GetValues(f.FieldType).GetValue(1));
                else if (v != null && f.FieldType.IsClass && f.FieldType.Namespace == "MoreBetter") Stir(v, random);
            }
        }

        static Profile Rich()
        {
            var p = new Profile { Name = "Été “à fond” 日本", Game = "Fortress", Vibration = 60, SwapSticks = true, Debounce = 12 };
            p.Rules.Add(new Rule { Source = "PAD:RT", Mode = RuleMode.Turbo, RateHz = 14.5 });
            p.Rules.Add(new Rule { Source = "KEY:97", While = "PAD:LB", Mode = RuleMode.Macro, Macro = "A:50, -:30, B+X:80", Enabled = false });
            p.Rules.Add(new Rule { Source = "PAD:LT+PAD:RT", Mode = RuleMode.Recoil, Recoil = RecoilText.Format(RecoilText.Parse("0/-25:400")), Power = 120 });
            p.Rules.Add(new Rule { Source = "PAD:Up", Mode = RuleMode.Wheel, Wheel = "Medkit=K52,Shield=A+LB" });
            p.Names["KEY:97"] = "Reload";
            p.LeftStick.DeadZone = 9; p.RightTrigger.Repair(); p.Sound.On = true; p.Sound.Power = 130;
            p.Repair();
            return p;
        }

        static void ShareLogic()
        {
            var rich = Rich();
            var code = ShareCode.Write(rich);
            var back = Config.Import(ShareCode.Read(code)).Single();
            Check(Whole(back) == Whole(rich), "a full profile comes back exactly the same");
            Check(code.StartsWith("MB1-") && code.Skip(4).All(c => c < 128 && (char.IsLetterOrDigit(c) || c == '+' || c == '/')), "only letters and digits: no chat changes it");
            var plain = ShareCode.Write(new Profile());
            Check(plain.Length < 80 && code.Length < 700 && Whole(Config.Import(ShareCode.Read(plain)).Single()) == Whole(new Profile()), "short: " + plain.Length + " characters for an empty one, " + code.Length + " for a full one");

            var random = new Random(3);
            var moved = new Profile { Name = "Moved" };
            Stir(moved, random);
            moved.Program = ""; moved.GameTitle = "";
            for (int i = 0; i < 3; i++) { var r = new Rule(); Stir(r, random); r.Mode = RuleMode.Remap; moved.Rules.Add(r); }
            moved = moved.Clone();
            moved.Repair();
            Check(Whole(Config.Import(ShareCode.Read(ShareCode.Write(moved))).Single()) == Whole(moved), "every setting moved: all of them follow");
            Check(Whole(moved).Length > 1500 && moved.Sound.On && !moved.Gyro.IsDefault(), "and they really were moved");

            Func<string, bool> reads = t => ShareCode.Read(t) == ShareCode.Read(code);
            var cut = string.Join("\r\n", Enumerable.Range(0, code.Length / 60 + 1).Select(i => new string(code.Skip(60 * i).Take(60).ToArray())));
            Check(reads("Salut ! Mon profil : " + code + " amuse toi bien") && reads("```\n" + code + "\n```") && reads("> " + cut.Replace("\n", "\n> ")) && reads("  " + code + ".") && reads("\"" + code + "\""), "found inside a message, cut in lines, quoted, or with a full stop behind");
            Check(Refused(code.Substring(0, code.Length - 1)).StartsWith("This code is not complete") && Refused(code.Substring(0, 20)).StartsWith("This code is not complete") && Refused("MB1-") != "" && Refused("MB1-AAAA") != "" && Refused("MB1-AAAEAAAAAA") != "", "a piece missing: said");
            int caught = 0;
            for (int i = 4; i < code.Length; i++) { var bad = code.ToCharArray(); bad[i] = bad[i] == 'A' ? 'B' : 'A'; var t = new string(bad); string got; try { got = ShareCode.Read(t); } catch (FormatException) { got = null; } if (got == null || got == ShareCode.Read(code)) caught++; }
            Check(caught == code.Length - 4, "one wrong character anywhere: never another profile");
            Check(Refused("MB2-AAAA").Contains("newer version") && Refused("").StartsWith("There is no") && Refused(null).StartsWith("There is no") && Refused("https://discord.com/x").StartsWith("There is no"), "a code of a later version, or something else copied: said");
            int odd = 0;
            for (int i = 0; i < 2000; i++) { var bytes = new byte[random.Next(0, 90)]; random.NextBytes(bytes); if (Refused("MB1-" + Convert.ToBase64String(bytes)) != "") odd++; }
            Check(odd == 2000, "random codes: all refused, no crash");
            var many = new Profile { Rules = Enumerable.Range(0, 500).Select(i => new Rule { Mode = RuleMode.Macro, Macro = string.Join(", ", Enumerable.Repeat("A:50, -:50", 200)) }).ToList() };
            Check(Refused(ShareCode.Write(many)) != "", "a small code that unpacks into something huge: refused");
            Check(rich.Rules.Count(r => r.Validate() == null) == 4, "with real rules in it");
        }

        static void ShareSafety()
        {
            var p = Rich();
            p.Program = @"C:\Users\Someone\secret.exe"; p.GameTitle = "Fortress - someone@home";
            p.Rules.Add(new Rule { Source = "PAD:B", Mode = RuleMode.Action, Action = Act.Run, Argument = @"C:\Users\Someone\other.exe" });
            var sent = ShareCode.Read(ShareCode.Write(p));
            Check(!sent.Contains("Someone") && !sent.Contains("someone") && sent.Contains("Fortress") && p.Program.Length > 0 && p.Rules.Count == 5, "no path and no title of a window in the code, and the profile itself isn't changed");
            Func<Rule, bool> off = r => { var list = new List<Rule>(); var got = Config.Import(Whole(new Profile { Rules = { r } }), list).Single().Rules[0]; return !got.Enabled && list.Count == 1; };
            Check(off(new Rule { Mode = RuleMode.Action, Action = Act.Run, Argument = "x.exe" }) && off(new Rule { Mode = RuleMode.Remap, Target = "K91" }) && off(new Rule { Mode = RuleMode.Macro, Macro = "K091+K82:50, -:200, K67:50" }) && off(new Rule { Mode = RuleMode.Macro, Macro = "K162+K27:50" }) && off(new Rule { Mode = RuleMode.Wheel, Wheel = "Ok=A,Win=K92" }) && off(new Rule { Mode = RuleMode.Macro, Macro = "K182:50" }), "what starts a program or opens the Start menu arrives switched off");
            Check(!off(new Rule { Mode = RuleMode.Remap, Target = "K27" }) && !off(new Rule { Mode = RuleMode.Macro, Macro = "K17+K67:50, K9:50" }) && !off(new Rule { Mode = RuleMode.Remap, Target = "K191" }) && !off(new Rule { Mode = RuleMode.Turbo, Target = "A" }) && !off(new Rule { Mode = RuleMode.Remap, Target = "A", Macro = "K91:50" }), "the other rules arrive as they are");
            var evil = Config.Import(Whole(p)).Single();
            Check(evil.Program == "" && !evil.Rules.Last().Enabled, "the same for a file");
        }

        static void ShareWindow(string folder)
        {
            var work = Path.Combine(folder, "share");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Directory.CreateDirectory(work);
            var path = Path.Combine(work, "config.json");
            var first = new Config { HideRealController = true, Profiles = new List<Profile> { Rich() } };
            first.Save(path);
            Motion.Force = false;
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var pads = new FakePads();
            var services = new SafeServices(work) { Pads = pads, HidHide = new FakeHidHide(), CanHide = () => true, HasBus = () => true, FrontProcess = () => 1, ProcessName = id => "other", NewPad = kind => new FakeOut { Kind = kind } };
            var w = OpenWindow(services);
            var root = (FrameworkElement)w.Content;
            Action<Button, string> choose = (near, text) => { Click(near); Pump(250); Pick(Shown(), text); Pump(60); };
            choose(All<Button>(Find<StackPanel>(root, "ProfileList")).First(), "Share with a code");
            Func<string, TextBlock> label = name => Find<TextBlock>(root, name);
            var box = Find<TextBox>(root, "CodeBox");
            var button = Find<Button>(root, "CodeCopy");
            Check(w.CodeOpen && services.Copied == "" && box.IsReadOnly && box.Text.StartsWith("MB1-") && label("CodeTitle").Text == "Code of “Été “à fond” 日本”" && label("CodeState").Text == box.Text.Length + " characters: it fits in one message.", "shown with its button: " + label("CodeState").Text);
            Shoot(w, Path.Combine(folder, "1-code.png"));
            Click(button);
            Check(WaitFor(() => (string)button.Content == "Copied") && services.Copied == box.Text, "one click: copied, and the button says so");
            Shoot(w, Path.Combine(folder, "1-copied.png"));
            Check(WaitFor(() => (string)button.Content == "Copy", 4000), "then it is ready again");
            Click(Find<Button>(root, "CodeClose"));
            Check(!w.CodeOpen, "closed");
            var code = services.Copied;
            services.Copied = "tiens " + code + " essaie";
            choose(Find<Button>(root, "AddProfile"), "Paste a code from a friend");
            Check(w.Config.Profiles.Count == 2 && w.Config.Profile == w.Config.Profiles[1] && w.Config.Profile.Name == "Été “à fond” 日本 (2)" && w.Config.Profile.Rules.Count == 4, "pasted: added next to the others and switched on");
            Check(w.Config.Profile.Game == "" && w.Config.Profiles[0].Game == "Fortress", "the game keeps the profile it already had");
            Check(w.ToastMessage == "Profile “Été “à fond” 日本 (2)” imported" && Config.Load(path).Profiles.Count == 2, "said, and saved: " + w.ToastMessage);
            Shoot(w, Path.Combine(folder, "2-pasted.png"));
            services.Copied = "hello";
            Finish(w.PasteCode());
            Check(w.Config.Profiles.Count == 2 && w.ToastMessage.StartsWith("There is no profile code"), "something else was copied: " + w.ToastMessage);
            services.Copied = ShareCode.Write(Desktop.Make());
            Finish(w.PasteCode());
            Check(w.Config.Profiles.Count == 3 && w.Config.Profile.Rules.Count(r => !r.Enabled) == 2 && w.ToastMessage.StartsWith("Imported. 2 rules that use the Windows key"), "rules to look at first: " + w.ToastMessage);
            Shoot(w, Path.Combine(folder, "3-off.png"));
            int left = 12;
            var given = ShareCode.Write(new Profile { Name = "Late" });
            Board.TryGet = () => left-- > 0 ? null : given;
            Finish(w.PasteCode());
            Check(w.Config.Profiles.Count == 4 && w.Config.Profile.Name == "Late", "clipboard busy for a moment: waited for, nothing to do again");
            left = 12;
            Board.TrySet = t => { if (left-- > 0) return false; services.Copied = t; return true; };
            w.ShowCode(w.Config.Profile);
            Finish(w.CopyCode());
            Check(services.Copied == given, "the same to copy");
            Board.TryGet = () => null;
            Board.TrySet = t => false;
            Finish(w.PasteCode());
            bool said = w.ToastMessage == "The clipboard is busy. Try again.";
            Board.Holder = () => "Notes";
            Finish(w.CopyCode());
            Check(said && label("CodeState").Text == "Notes is using the clipboard. Try again." && box.SelectedText == given && w.Config.Profiles.Count == 4, "held for good: said, with the name of the program, and the code stays there, selected: " + label("CodeState").Text);
            Shoot(w, Path.Combine(folder, "5-busy.png"));
            Board.TrySet = t => { services.Copied = t; return true; };
            Finish(w.CopyCode());
            Check(label("CodeState").Text.EndsWith("it fits in one message."), "free again: the warning goes away");
            var random = new Random(1);
            var big = new Profile { Name = "Big", Rules = Enumerable.Range(0, 60).Select(i => new Rule { Mode = RuleMode.Macro, Macro = string.Join(", ", Enumerable.Range(0, 12).Select(j => "AXBY"[random.Next(4)] + ":" + random.Next(20, 900))) }).ToList() };
            Board.TrySet = t => { services.Copied = t; return true; };
            w.ShowCode(big);
            Check(box.Text.Length > ShareCode.OneMessage && label("CodeState").Text.Contains("too many for one Discord message"), "a very big one: a file is advised: " + label("CodeState").Text);
            foreach (var language in new[] { "fr", "de" }) { w.SetLanguage(language); w.ShowCode(big); Pump(80); Shoot(w, Path.Combine(folder, "4-" + language + ".png")); }
            Check(L.Missing.Count == 0, "no missing translation " + string.Join(" / ", L.Missing));
            w.SetLanguage("en");
            w.Close();
            Pump(50);
        }
    }
}
