using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;

namespace MoreBetter
{
    // The mouse and the keyboard of this PC, held by a phone. What it types goes straight to Windows and is kept nowhere.
    public sealed class PhoneDesk
    {
        const int FarthestMove = 20000, MostTurn = 6000, Backspace = 0x08, Tab = 0x09, Enter = 0x0D, Shift = 0x10;
        // The only keys that its page has.
        static readonly HashSet<int> Keys = new HashSet<int>(new[] { Backspace, Tab, Enter, Shift, 0x11, 0x12, 0x1B, 0x20, 0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28, 0x2E, 0x5B, 0xAD, 0xAE, 0xAF, 0xB0, 0xB1, 0xB3 }.Concat(Enumerable.Range(0x70, 12)));

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern short VkKeyScan(char c);

        readonly IHands to;
        readonly object gate = new object();
        readonly Dictionary<int, HashSet<Btn>> held = new Dictionary<int, HashSet<Btn>>();
        double restX, restY;

        public PhoneDesk(IHands to) { this.to = to; }

        HashSet<Btn> Of(int slot) { HashSet<Btn> h; if (!held.TryGetValue(slot, out h)) held[slot] = h = new HashSet<Btn>(); return h; }

        // "p,dx,dy" in tenths of a pixel, "w,turn" in hundred-twentieths of a notch, "b,button,down", "k,key,down", "x,text".
        public void Hear(int slot, string text)
        {
            lock (gate)
            {
                if (text[0] == 'x') { Type(Of(slot), text.Substring(2)); return; }
                var n = new List<int>();
                foreach (var part in text.Substring(2).Split(',')) { int v; if (!int.TryParse(part, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out v)) return; n.Add(v); }
                if (text[0] == 'p' && n.Count == 2) Move(n[0] / 10.0, n[1] / 10.0);
                else if (text[0] == 'w' && n.Count == 1) to.Wheel(Math.Max(-MostTurn, Math.Min(MostTurn, n[0])));
                else if (text[0] == 'b' && n.Count == 2 && n[0] >= 1 && n[0] <= 3) Press(slot, (Btn)((int)Pc.LeftClick + n[0] - 1), n[1] == 1);
                else if (text[0] == 'k' && n.Count == 2 && Keys.Contains(n[0])) Press(slot, Pc.Key(n[0]), n[1] == 1);
            }
        }

        void Move(double x, double y)
        {
            restX = Math.Max(-FarthestMove, Math.Min(FarthestMove, restX + x));
            restY = Math.Max(-FarthestMove, Math.Min(FarthestMove, restY + y));
            int px = (int)restX, py = (int)restY;
            restX -= px; restY -= py;
            if (px != 0 || py != 0) to.Move(px, py);
        }

        // Pressed again while it is held: the key repeats.
        void Press(int slot, Btn b, bool down)
        {
            if (down) Of(slot).Add(b); else if (!Of(slot).Remove(b)) return;
            to.Press(b, down);
        }

        void Tap(Btn b) { to.Press(b, true); to.Press(b, false); }

        void Type(HashSet<Btn> down, string written)
        {
            string text;
            try { text = Uri.UnescapeDataString(written); }
            catch (UriFormatException) { return; }
            // Ctrl + C wants the key, not the letter.
            bool asKeys = down.Any(b => Pc.IsModifier(b));
            foreach (var c in text)
            {
                if (c == '\b') Tap(Pc.Key(Backspace));
                else if (c == '\n') Tap(Pc.Key(Enter));
                else if (c == '\t') Tap(Pc.Key(Tab));
                else if (c < ' ') continue;
                else
                {
                    int key = asKeys ? VkKeyScan(c) : -1;
                    // The high part: 1 for Shift, more for Alt Gr.
                    if (key == -1 || key >> 8 > 1) { to.Write(c); continue; }
                    bool shift = key >> 8 == 1 && !down.Contains(Pc.Key(Shift));
                    if (shift) to.Press(Pc.Key(Shift), true);
                    Tap(Pc.Key(key & 0xFF));
                    if (shift) to.Press(Pc.Key(Shift), false);
                }
            }
        }

        // It left, went silent, or shows something else.
        public void Release(int slot)
        {
            lock (gate)
            {
                HashSet<Btn> down;
                if (!held.TryGetValue(slot, out down)) return;
                held.Remove(slot);
                foreach (var b in down.OrderBy(b => Pc.IsModifier(b))) to.Press(b, false);
            }
        }
    }
}
