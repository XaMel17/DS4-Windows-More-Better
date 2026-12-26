using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace MoreBetter
{
    // A profile as a line of text that can be sent in a message: MB1-AAF3k9...
    // Only what differs from a new profile is in it, so another number is needed the day a default value changes.
    static class ShareCode
    {
        const string Start = "MB1-";
        const int MostText = 2000000, MostRead = 1000000, Head = 3, Check = 4;
        // A message of Discord holds 2000 characters.
        public const int OneMessage = 1900;

        public static string Write(Profile p)
        {
            var sent = p.Clone();
            // The place of a program and the title of a window say things about this PC.
            sent.Program = sent.GameTitle = "";
            sent.Rules.RemoveAll(r => r.Mode == RuleMode.Action && r.Action == Act.Run);
            var text = Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(Slim(sent, "Rules")));
            using (var packed = new MemoryStream())
            {
                using (var deflate = new DeflateStream(packed, CompressionLevel.Optimal, true)) deflate.Write(text, 0, text.Length);
                int size = (int)packed.Length + Check;
                var all = new[] { (byte)(size >> 16), (byte)(size >> 8), (byte)size }.Concat(BitConverter.GetBytes(Sum(text))).Concat(packed.ToArray()).ToArray();
                return Start + Convert.ToBase64String(all).TrimEnd('=');
            }
        }

        public static bool IsIn(string text) { return text != null && text.Length < MostText && Regex.IsMatch(text, @"\bMB\d+-"); }

        // Finds the code in a message, even cut in lines or with words around it, and gives the file it stands for.
        public static string Read(string text)
        {
            if (!IsIn(text)) throw new FormatException(L.T("There is no profile code in what you copied."));
            int at = text.IndexOf(Start, StringComparison.Ordinal);
            if (at < 0) throw new FormatException(L.T("This code comes from a newer version of the tool: update it first."));
            var found = new StringBuilder();
            int needed = Head * 8 / 6;
            byte[] all = null;
            for (int i = at + Start.Length; i < text.Length && found.Length < needed; i++)
            {
                char c = text[i];
                if (!(c < 128 && char.IsLetterOrDigit(c) || c == '+' || c == '/')) { if (char.IsWhiteSpace(c) || char.IsControl(c) || c > 127 || c == '>' || c == '`') continue; break; }
                found.Append(c);
                if (all != null || found.Length < needed) continue;
                all = Convert.FromBase64String(found.ToString());
                int size = Head + (all[0] << 16 | all[1] << 8 | all[2]);
                needed = (size * 8 + 5) / 6;
            }
            var damaged = new FormatException(L.T("This code is not complete: copy it again from the first to the last character."));
            if (all == null || found.Length < needed || needed <= (Head + Check) * 8 / 6) throw damaged;
            try
            {
                all = Convert.FromBase64String(found.ToString().PadRight((found.Length + 3) / 4 * 4, '='));
                using (var deflate = new DeflateStream(new MemoryStream(all, Head + Check, all.Length - Head - Check), CompressionMode.Decompress))
                using (var plain = new MemoryStream())
                {
                    var part = new byte[8192];
                    for (int n; (n = deflate.Read(part, 0, part.Length)) > 0; plain.Write(part, 0, n)) if (plain.Length > MostRead) throw damaged;
                    if (Sum(plain.ToArray()) != BitConverter.ToUInt32(all, Head)) throw damaged;
                    return Encoding.UTF8.GetString(plain.ToArray());
                }
            }
            catch (InvalidDataException) { throw damaged; }
            catch (FormatException) { throw damaged; }
        }

        static uint Sum(byte[] text) { return SonyReport.Checksum(0, text, text.Length); }

        // The fields that differ from those of a new object.
        static object Slim(object value, string always = null)
        {
            var list = value as IList;
            if (list != null) return list.Cast<object>().Select(x => Slim(x)).ToList();
            var type = value == null ? null : value.GetType();
            if (type == null || !type.IsClass || type.Namespace != typeof(Profile).Namespace) return value;
            var json = new JavaScriptSerializer();
            object usual = Activator.CreateInstance(type);
            var slim = new Dictionary<string, object>();
            foreach (var f in type.GetFields().Where(f => !f.IsStatic && !f.IsLiteral && !f.IsInitOnly && !f.IsDefined(typeof(ScriptIgnoreAttribute), false)))
            {
                object v = f.GetValue(value);
                if (f.Name == always || json.Serialize(v) != json.Serialize(f.GetValue(usual))) slim[f.Name] = Slim(v);
            }
            return slim;
        }
    }

    public partial class MainWindow
    {
        FrameworkElement codePanel;
        TextBox codeBox;
        Button codeCopy;
        TextBlock codeState;
        int codeShown;

        internal bool CodeOpen { get { return codePanel != null && codePanel.Visibility == Visibility.Visible; } }

        void BuildCode()
        {
            codePanel = Get<FrameworkElement>("CodePanel");
            codeBox = Get<TextBox>("CodeBox");
            codeCopy = Get<Button>("CodeCopy");
            codeState = Get<TextBlock>("CodeState");
            codeCopy.Click += async (s, e) => await CopyCode();
            Get<Button>("CodeClose").Click += (s, e) => CloseCode();
            codeBox.PreviewMouseLeftButtonUp += (s, e) => { if (codeBox.SelectionLength == 0) codeBox.SelectAll(); };
            // Beside the card.
            codePanel.MouseLeftButtonDown += (s, e) => { if (e.OriginalSource == codePanel) CloseCode(); };
        }

        internal void ShowCode(Profile p)
        {
            HideToast();
            codeShown++;
            codeBox.Text = ShareCode.Write(p);
            codeBox.ScrollToHome();
            Get<TextBlock>("CodeTitle").Text = L.T("Code of “{0}”", p.Name);
            SayLength();
            Mark(false);
            codePanel.Visibility = Visibility.Visible;
            Motion.Enter(Get<FrameworkElement>("CodeCard"), 0, 16);
            codeCopy.Focus();
        }

        internal void CloseCode()
        {
            codeShown++;
            codePanel.Visibility = Visibility.Collapsed;
            Keyboard.ClearFocus();
        }

        void SayLength()
        {
            int n = codeBox.Text.Length;
            bool fits = n <= ShareCode.OneMessage;
            Say(fits ? L.T("{0} characters: it fits in one message.", n) : L.T("{0} characters: too many for one Discord message. Use Export… to send a file instead.", n), !fits);
        }

        void Say(string text, bool problem) { codeState.Text = text; codeState.Foreground = Ui.Brush(problem ? "Amber" : "Muted"); }

        void Mark(bool copied) { codeCopy.Content = copied ? L.T("Copied") : L.T("Copy"); codeCopy.Tag = copied ? "\uE73E" : "\uE8C8"; }

        internal async Task CopyCode()
        {
            int mine = ++codeShown;
            bool done = await Board.Put(codeBox.Text);
            if (mine != codeShown) return;
            if (!done) { Say(Board.Busy, true); codeBox.Focus(); codeBox.SelectAll(); return; }
            SayLength();
            Mark(true);
            await Task.Delay(CopiedMs);
            if (mine == codeShown) Mark(false);
        }

        const int CopiedMs = 2000;

        internal async Task PasteCode()
        {
            var text = await Board.Take();
            if (text == null) { Toast(Board.Busy, isProblem: true); return; }
            var off = new List<Rule>();
            Profile p;
            try { p = Config.Import(ShareCode.Read(text), off)[0]; }
            catch (Exception e)
            {
                if (!(e is FormatException || e is ArgumentException || e is InvalidOperationException)) throw;
                Toast(e is FormatException ? e.Message : L.T("This code doesn't contain a profile."), isProblem: true);
                return;
            }
            // The website gives the keyboard of the author with the code.
            Letters.Move(p, Letters.In(text), Letters.Mine());
            AddShared(new List<Profile> { p }, off);
        }

        // What comes from someone else: a file or a code.
        void AddShared(List<Profile> found, List<Rule> off)
        {
            foreach (var p in found)
            {
                p.Name = FreeName(p.Name);
                if (config.Profiles.Any(x => string.Equals(x.Game, p.Game, StringComparison.OrdinalIgnoreCase))) p.Game = p.GameTitle = "";
                config.Profiles.Add(p);
            }
            SwitchProfile(found[0], found.Count == 1 ? L.T("Profile “{0}” imported", found[0].Name) : L.T("{0} profiles imported", found.Count));
            if (off.Count > 0) Toast(off.Count == 1 ? L.T("Imported. One rule that uses the Windows key or starts a program is switched off: look at it before switching it on.") : L.T("Imported. {0} rules that use the Windows key or start a program are switched off: look at them before switching them on.", off.Count));
        }

        // Ctrl + V anywhere but in a text.
        bool PastesCode(KeyEventArgs e) { return e.Key == Key.V && Keyboard.Modifiers == ModifierKeys.Control && !e.IsRepeat && !EditorOpen && !DriftOpen && !KeysOpen && !CodeOpen && !(Keyboard.FocusedElement is TextBoxBase); }
    }
}
