namespace MoreBetter
{
    // A ready-made profile to use Windows from the sofa.
    static class Desktop
    {
        public static Profile Make()
        {
            var p = new Profile { NoPad = true };
            p.LeftStick = new StickSettings { Use = StickUse.Mouse, DeadZone = 10, Curve = 50, Rush = true };
            p.RightStick = new StickSettings { Use = StickUse.Scroll, DeadZone = 15, Speed = 70 };
            Send(p, Btn.A, Pc.LeftClick);
            Send(p, Btn.X, Pc.RightClick);
            Send(p, Btn.L3, Pc.MiddleClick);
            Send(p, Btn.B, Pc.Key(0x1B));
            Send(p, Btn.Y, Pc.Key(0x0D));
            Send(p, Btn.LB, Pc.Back);
            Send(p, Btn.RB, Pc.Forward);
            Send(p, Btn.Menu, Pc.Key(0x5B));
            Send(p, Btn.View, Pc.Key(0x5B), Pc.Key(0x09));
            Again(p, Btn.Up, 0x26);
            Again(p, Btn.Down, 0x28);
            Again(p, Btn.Left, 0x25);
            Again(p, Btn.Right, 0x27);
            return p;
        }

        static void Send(Profile p, Btn from, params Btn[] to) { p.Rules.Add(new Rule { Source = "PAD:" + from, Mode = RuleMode.Remap, Target = string.Join("+", System.Linq.Enumerable.Select(to, Pc.Text)) }); }

        // An arrow held down repeats, like on a keyboard.
        static void Again(Profile p, Btn from, int key) { p.Rules.Add(new Rule { Source = "PAD:" + from, Mode = RuleMode.Turbo, RateHz = 7, Target = Pc.Text(Pc.Key(key)) }); }
    }
}
