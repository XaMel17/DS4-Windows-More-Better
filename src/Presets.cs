using System;
using System.Linq;

namespace MoreBetter
{
    // Settings made in one click. They only touch how far the stick or the trigger has to go: what it is used as, its directions and the rest stay.
    static class Presets
    {
        public enum Stick { Normal, Precise, Quick, Small, Worn }
        public enum Trigger { Normal, Shot, Racing, Resting, Worn }

        static readonly StickSettings[] Sticks =
        {
            new StickSettings(),
            new StickSettings { DeadZone = 5, Outer = 98, Curve = 45 },
            new StickSettings { DeadZone = 3, Outer = 90, Curve = -30 },
            new StickSettings { DeadZone = 4, AntiDead = 15 },
            new StickSettings { DeadZone = 14, Outer = 92, Steady = 2 }
        };

        static readonly TriggerSettings[] Triggers =
        {
            new TriggerSettings(),
            new TriggerSettings { Start = 10, Instant = true },
            new TriggerSettings { Start = 3, Curve = 35 },
            new TriggerSettings { Start = 30 },
            new TriggerSettings { Start = 12, End = 85 }
        };

        public static string NameOf(Stick p)
        {
            return p == Stick.Precise ? L.T("Precise aim") : p == Stick.Quick ? L.T("Quick") : p == Stick.Small ? L.T("Small movements count") : p == Stick.Worn ? L.T("Worn stick") : L.T("Normal");
        }

        public static string HelpOf(Stick p)
        {
            return p == Stick.Precise ? L.T("Slow in the middle to aim finely, still at the maximum at the edge.")
                : p == Stick.Quick ? L.T("Answers at once and reaches the maximum before the edge.")
                : p == Stick.Small ? L.T("For a game that ignores the first movements of the stick.")
                : p == Stick.Worn ? L.T("Ignores a stick that moves on its own or no longer goes to the edge.")
                : L.T("As it comes from the controller.");
        }

        public static string NameOf(Trigger p)
        {
            return p == Trigger.Shot ? L.T("Quick shot") : p == Trigger.Racing ? L.T("Pedal") : p == Trigger.Resting ? L.T("Resting finger") : p == Trigger.Worn ? L.T("Worn trigger") : L.T("Normal");
        }

        public static string HelpOf(Trigger p)
        {
            return p == Trigger.Shot ? L.T("Fires as soon as the finger moves.")
                : p == Trigger.Racing ? L.T("Gentle at first, to accelerate and brake smoothly.")
                : p == Trigger.Resting ? L.T("The weight of a finger does nothing: press for real.")
                : p == Trigger.Worn ? L.T("For a trigger that doesn't come back to zero or no longer goes all the way.")
                : L.T("As it comes from the controller.");
        }

        static void Copy(StickSettings from, StickSettings to)
        {
            to.DeadZone = from.DeadZone; to.Outer = from.Outer; to.Curve = from.Curve; to.Bent = from.Bent; to.AntiDead = from.AntiDead;
            to.Max = from.Max; to.Steady = from.Steady; to.Square = from.Square; to.Cross = from.Cross; to.CrossY = from.CrossY; to.Kick = from.Kick;
        }

        static void Copy(TriggerSettings from, TriggerSettings to)
        {
            to.Start = from.Start; to.End = from.End; to.Instant = from.Instant; to.First = from.First; to.Max = from.Max; to.Curve = from.Curve;
        }

        public static StickSettings With(StickSettings now, Stick p)
        {
            var next = new StickSettings();
            Fields.Copy(now, next);
            Copy(Sticks[(int)p], next);
            return next;
        }

        public static TriggerSettings With(TriggerSettings now, Trigger p)
        {
            var next = new TriggerSettings();
            Fields.Copy(now, next);
            Copy(Triggers[(int)p], next);
            return next;
        }

        static bool Same(object a, object b) { return a.GetType().GetFields().Where(f => !f.IsStatic).All(f => Equals(f.GetValue(a), f.GetValue(b))); }

        // The one that is on, or null when the settings were made by hand.
        public static Stick? Of(StickSettings now) { foreach (Stick p in Enum.GetValues(typeof(Stick))) if (Same(now, With(now, p))) return p; return null; }
        public static Trigger? Of(TriggerSettings now) { foreach (Trigger p in Enum.GetValues(typeof(Trigger))) if (Same(now, With(now, p))) return p; return null; }
    }
}
