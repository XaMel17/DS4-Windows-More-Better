using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace MoreBetter
{
    static partial class Tests
    {
        // Writes what a GameSir controller on a cable says, asked the way the search for extra buttons asks it. Ends when "stop" appears next to the report.
        static void ListenLive(string folder)
        {
            var pad = new PadInfo { Vid = Models.GameSir, Pid = 0x1050 };
            var clock = Stopwatch.StartNew();
            var last = new Dictionary<string, byte[]>();
            var stop = Path.Combine(folder, "stop");
            int heard = 0;
            using (var file = new StreamWriter(Path.Combine(folder, "messages.txt")) { AutoFlush = true })
                while (clock.Elapsed.TotalMinutes < 9 && !File.Exists(stop))
                {
                    if (!Hid.Paths().Any(p => p.IndexOf("vid_3537&pid_1050", StringComparison.OrdinalIgnoreCase) >= 0)) { Thread.Sleep(300); continue; }
                    Thread.Sleep(1500); // all its sides are there
                    file.WriteLine(clock.ElapsedMilliseconds + " plugged");
                    using (var ears = new Ears(pad, null, null))
                    {
                        ears.Heard += (side, message) =>
                        {
                            lock (last)
                            {
                                byte[] before;
                                var key = side + ":" + message[0];
                                heard++;
                                if (last.TryGetValue(key, out before) && before.SequenceEqual(message)) return;
                                last[key] = (byte[])message.Clone();
                                file.WriteLine(clock.ElapsedMilliseconds + " " + side + " " + string.Concat(message.Select(b => b.ToString("x2"))));
                            }
                        };
                        ears.Start();
                        while (clock.Elapsed.TotalMinutes < 9 && !File.Exists(stop) && Hid.Paths().Any(p => p.IndexOf("vid_3537&pid_1050", StringComparison.OrdinalIgnoreCase) >= 0)) Thread.Sleep(300);
                    }
                    file.WriteLine(clock.ElapsedMilliseconds + " end");
                }
            Check(heard > 0, heard + " messages, on " + string.Join(", ", last.Keys));
        }
    }
}
