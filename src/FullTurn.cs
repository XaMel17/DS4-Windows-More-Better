using System;
using System.Windows;

namespace MoreBetter
{
    // Finds how far a mouse goes for a full turn of the view, in the game itself: the hand makes one turn, the tool repeats it,
    // and the hand puts right what is missing.
    sealed class FullTurn
    {
        public enum Step { Turn, Replay, Check, Saved, Left, Slow }

        const double Edge = .12, Fast = 2.2, Fine = .8, RushMs = 2500, WaitMs = 350, OnceMs = 1300, ForgetMs = 180000;
        const int Repeats = 3; // the smallest mistake shows

        volatile Step step;
        volatile bool early;
        double last = -1, usedAt, from, done, moved, pushedMs, way = 1, distance;
        bool held = true;
        volatile int turns = 1;

        public Step Now { get { return step; } }
        // A was pressed before the view had turned.
        public bool Early { get { return early; } }
        public int Turns { get { return turns; } }
        // In pixels of a mouse, once saved.
        public int Distance { get { return (int)Math.Round(distance); } }
        public bool Over { get { return step >= Step.Saved; } }
        // To move by, since the last call.
        public double X { get; private set; }

        public void Tick(double now, Pad p)
        {
            double ms = last < 0 ? 0 : Math.Min(50, now - last);
            if (last < 0) usedAt = now;
            last = now;
            X = 0;
            if (Over) return;
            bool yes = p.IsDown(Btn.A), no = p.IsDown(Btn.B), pressed = !held && yes;
            if (!held && no || now - usedAt > ForgetMs) { step = Step.Left; return; }
            held = yes || no;
            if (held) usedAt = now;

            if (step == Step.Replay)
            {
                double t = Math.Max(0, Math.Min(1, (now - from - WaitMs) / (OnceMs * turns)));
                double wanted = way * distance * turns * (1 - Math.Cos(Math.PI * t)) / 2;
                X = wanted - done;
                done = wanted;
                usedAt = now;
                if (t >= 1) { moved = 0; step = Step.Check; }
                return;
            }
            moved += X = Push(p, ms);
            if (X != 0) { usedAt = now; early = false; }
            if (!pressed) return;
            if (step == Step.Turn)
            {
                if (Math.Abs(moved) < StickSettings.LeastTurn) { early = true; return; }
                way = Math.Sign(moved);
                distance = Math.Abs(moved);
            }
            else
            {
                if (Math.Abs(moved) < 1) { step = Step.Saved; return; }
                distance = Math.Max(StickSettings.LeastTurn, distance + way * moved / turns);
                turns = Repeats;
            }
            if (distance > StickSettings.MostTurn) { step = Step.Slow; return; }
            from = now;
            done = 0;
            step = Step.Replay;
        }

        // Very slow close to the middle, to stop right on the mark, and faster and faster at the end.
        double Push(Pad p, double ms)
        {
            double x = (Math.Abs((int)p.LX) > Math.Abs((int)p.RX) ? p.LX : p.RX) / 32767.0, far = Math.Min(1, (Math.Abs(x) - Edge) / (1 - Edge));
            if (far <= 0) { pushedMs = 0; return 0; }
            pushedMs = far > .95 ? Math.Min(RushMs, pushedMs + ms) : 0;
            double speed = step == Step.Turn ? Fast * (1 + 2 * pushedMs / RushMs) : Fine;
            return Math.Sign(x) * Math.Pow(far, 2.2) * speed * ms;
        }
    }

    public partial class MainWindow
    {
        FullTurn turning;
        Host turnedOn;
        Action<int> turnFound;
        string turnSaid, turnDone;
        double turnAgain;

        internal FullTurn Turning { get { return turning; } }

        // Done: what to say at the end instead of the distance, or null.
        void AskTurn(Action<int> found, string done)
        {
            if (turning != null) { EndTurn(L.T("The full turn stays as it was."), false); return; }
            if (Slot < 0) { Toast(L.T("Plug in the controller first."), isProblem: true); return; }
            if (host == null || state != RunState.Running) { Toast(L.T("Start the tool first: it turns the view of your game."), L.T("Start"), ToggleRun, isProblem: true); return; }
            if (Simple) { Toast(L.T("In simple mode the game reads the real controller: hide it completely first."), isProblem: true); return; }
            if (placing != null) return;
            turnFound = found;
            turnDone = done;
            turnedOn = host;
            turnSaid = "";
            turnedOn.Turning = turning = new FullTurn();
            ShowTurning();
            Toast(L.T("Go to your game: the next steps are written over it."));
        }

        void ShowTurning() { motion.Turning = turning != null; foreach (var c in cards) c.Turning = turning != null; }

        string TurnText()
        {
            string yes = Labels.Short(Btn.A), no = Labels.Short(Btn.B);
            if (turning.Now == FullTurn.Step.Replay) return turning.Turns == 1 ? L.T("Look: the tool makes one full turn by itself.") : L.T("Look: the tool makes {0} full turns by itself.", turning.Turns);
            if (turning.Now == FullTurn.Step.Check) return L.T("Back on the same thing? Press {0} to keep it. If not, put it back in front of you with the stick, then press {0}. {1}: cancel", yes, no);
            return turning.Early ? L.T("Turn the view all the way around first, then press {0}. {1}: cancel", yes, no)
                : L.T("In your game, look at something easy to find. Hold a stick to the right until it is back in front of you, then press {0}. {1}: cancel", yes, no);
        }

        // Each time the window draws itself.
        void WatchTurn(double now)
        {
            if (turning == null) return;
            if (host != turnedOn || Slot < 0) { EndTurn(L.T("The full turn stays as it was."), false); return; }
            switch (turning.Now)
            {
                case FullTurn.Step.Left: EndTurn(L.T("The full turn stays as it was."), false); return;
                case FullTurn.Step.Slow: EndTurn(L.T("Your game turns too slowly for this. Raise the speed of the mouse in its settings, then start again."), false); return;
                case FullTurn.Step.Saved:
                    turnFound(turning.Distance);
                    EndTurn(turnDone ?? L.T("Full turn set: {0} pixels", turning.Distance), true);
                    OpenProfile();
                    Tuned();
                    return;
            }
            var text = TurnText();
            if (text == turnSaid && now < turnAgain) return;
            turnSaid = text;
            turnAgain = now + 1000; // it stays there as long as it is needed
            MakeMessage();
            message.Say(text, SignTurn, "Accent", config.NoticeLook, services.GameScreen());
        }

        void EndTurn(string text, bool done)
        {
            turnedOn.Turning = null;
            turning = null;
            turnedOn = null;
            ShowTurning();
            Toast(text, isProblem: !done);
            MakeMessage();
            message.Say(text, done ? SignTurn : SignProblem, done ? "Accent" : "Amber", config.NoticeLook, services.GameScreen());
        }
    }
}
