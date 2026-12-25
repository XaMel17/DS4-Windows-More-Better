using System;
using System.Threading;

namespace MoreBetter
{
    // The background threads of the tool. An error in one of them must not close the window in the middle of a game.
    static class Work
    {
        static Exception failure;

        public static Thread Make(string name, Action work, ThreadPriority priority = ThreadPriority.Normal)
        {
            return new Thread(() =>
            {
                try { work(); }
                catch (Exception e) { Interlocked.CompareExchange(ref failure, e, null); }
            }) { IsBackground = true, Name = name, Priority = priority };
        }

        // Given once, to the window.
        public static Exception TakeFailure() { return Interlocked.Exchange(ref failure, null); }
    }
}
