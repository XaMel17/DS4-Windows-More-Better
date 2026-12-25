using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32.SafeHandles;

namespace MoreBetter
{
    // Sticks pushed all the way to each side: the lowest number a stick can send has no positive twin.
    static partial class Tests
    {
        static readonly short[] Far = { short.MinValue, -32767, 0, 32767 };

        static IEnumerable<Pad> Corners()
        {
            return from a in Far from b in Far from c in Far from d in Far select new Pad { LX = a, LY = b, RX = c, RY = d };
        }

        static void Edges(string folder)
        {
            foreach (int pid in new[] { 0x09CC, 0x0CE6 })
                foreach (bool wireless in new[] { false, true })
                {
                    var name = (pid == 0x09CC ? "PS4" : "PS5") + (wireless ? " over Bluetooth" : " by cable");
                    var error = Replay(pid, wireless);
                    Check(error == null, name + ": every place of both sticks, through the code that listens to the real one" + (error == null ? "" : ": " + error));
                }

            var wrong = new List<string>();
            foreach (var p in Corners())
            {
                p.HeldWithSticks();
                var sent = DualShock.Report(p);
                if (p.LX < 0 != sent[0] < 128 && p.LX != 0 || p.LY < 0 != sent[1] > 128 && p.LY != 0) wrong.Add("PS4 " + p.LX + " " + p.LY);
            }
            Check(wrong.Count == 0, "seen as a PS4 controller: the right side " + string.Join(", ", wrong.Take(3)));

            wrong.Clear();
            var settings = new List<KeyValuePair<string, Action<StickSettings>>>();
            Action<string, Action<StickSettings>> add = (n, set) => settings.Add(new KeyValuePair<string, Action<StickSettings>>(n, set));
            add("as it is", s => { });
            add("dead zone", s => { s.DeadZone = 10; s.Outer = 90; });
            add("square", s => s.Square = true);
            add("cross", s => { s.Cross = true; s.DeadZone = 10; });
            add("curve", s => { s.Curve = 60; s.AntiDead = 10; });
            add("steady", s => { s.Steady = 5; s.Snap = true; });
            add("off centre", s => { s.CentreX = 10; s.CentreY = -10; });
            add("kick", s => s.Kick = 50);
            Func<short, short, bool> same = (sent, held) => held == 0 || Math.Sign((int)sent) == Math.Sign((int)held);
            foreach (var set in settings)
            {
                var profile = new Profile();
                set.Value(profile.LeftStick); set.Value(profile.RightStick);
                var shaper = new Shaper();
                double now = 0;
                foreach (var p in Corners())
                {
                    Pad o = new Pad();
                    for (int i = 0; i < 12; i++) o = shaper.Shape(p, profile, now += 20);
                    if (!same(o.LX, p.LX) || !same(o.LY, p.LY) || !same(o.RX, p.RX) || !same(o.RY, p.RY)) wrong.Add(set.Key + " " + p.LX + " " + p.LY);
                }
            }
            Check(wrong.Count == 0, "each setting keeps the side " + string.Join(", ", wrong.Take(3)));

            wrong.Clear();
            var turned = new Profile();
            turned.LeftStick.InvertX = turned.LeftStick.InvertY = true;
            foreach (var p in Corners())
            {
                var o = new Shaper().Shape(p, turned, 0);
                if (Math.Sign((int)o.LX) != -Math.Sign((int)p.LX) || Math.Sign((int)o.LY) != -Math.Sign((int)p.LY)) wrong.Add(p.LX + " " + p.LY + " gives " + o.LX + " " + o.LY);
            }
            Check(wrong.Count == 0, "inverted: the other side " + string.Join(", ", wrong.Take(3)));

            foreach (StickUse use in Enum.GetValues(typeof(StickUse)))
            {
                var profile = new Profile();
                profile.LeftStick.Use = profile.RightStick.Use = use;
                var shaper = new Shaper();
                var rules = new Engine(new[] { new Rule { Source = "PAD:LLeft", Target = "A" }, new Rule { Source = "PAD:RDown", Target = "B" } });
                double now = 0;
                foreach (var p in Corners()) for (int i = 0; i < 4; i++) rules.Tick(now += 4, shaper.Shape(p, profile, now, rules), new string[0]);
            }
            Check(true, "sticks as a mouse, keys, arrows or a flick stick, with rules on their sides");

            EdgesInTheWindow(folder);
        }

        // What a real controller sends, through a pipe in place of the device.
        static string Replay(int pid, bool wireless)
        {
            bool newer = pid == 0x0CE6;
            int length = wireless ? SonyReport.BluetoothLength : 64, start = !wireless ? 1 : newer ? 2 : 3;
            using (var pad = new SonyPad(@"\\?\none", Models.Sony, pid, 4) { Bluetooth = wireless })
            using (var sender = new AnonymousPipeServerStream(PipeDirection.Out))
            {
                var sending = Task.Run(() =>
                {
                    try
                    {
                        for (int i = 0; i < 4 * 256; i++)
                        {
                            var r = new byte[length];
                            r[0] = (byte)(!wireless ? 1 : newer ? 0x31 : 0x11);
                            for (int a = 0; a < 4; a++) r[start + a] = 128;
                            r[start + (newer ? 7 : 4)] = 8;
                            r[start + i / 256] = (byte)i;
                            sender.Write(r, 0, r.Length);
                        }
                    }
                    catch (IOException) { } // nobody listens any more
                    sender.Dispose();
                });
                try
                {
                    using (var device = new SafeFileHandle(sender.ClientSafePipeHandle.DangerousGetHandle(), false)) pad.Listen(device, new byte[length]);
                    return null;
                }
                catch (Exception e) { return e.ToString(); }
                finally { sender.ClientSafePipeHandle.Dispose(); sending.Wait(3000); }
            }
        }

        static void EdgesInTheWindow(string folder)
        {
            var work = Path.Combine(folder, "app");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Motion.Force = false;
            var pads = new FakePads { Vid = Models.Sony, Product = 0x0CE6 };
            var outs = new List<FakeOut>();
            var w = OpenWindow(new SafeServices(work) { Pads = pads, HidHide = new FakeHidHide(), CanHide = () => true, HasBus = () => true, FrontProcess = () => 1, ProcessName = id => "other", NewPad = kind => { var o = new FakeOut { Kind = kind }; outs.Add(o); return o; } });
            var root = (FrameworkElement)w.Content;
            Click(Find<Button>(root, "StartButton"));
            Check(WaitFor(() => outs.Count == 1 && !w.Busy), "started with a PS5 controller");
            var sides = new[] { new Pad { LX = short.MinValue, RX = short.MinValue }, new Pad { LY = short.MinValue, RY = short.MinValue }, new Pad { LX = short.MinValue, LY = short.MinValue, RX = short.MinValue, RY = short.MinValue }, new Pad { LX = 32767, LY = 32767, RX = 32767, RY = 32767 } };
            foreach (var tab in new[] { "TabRules", "TabSticks", "TabTriggers", "TabMotion", "TabOptions" })
            {
                Click(Find<RadioButton>(root, tab));
                foreach (var p in sides) { pads.Now = p; Pump(90); }
            }
            Check(outs[0].Last.LX == 32767 && w.IsVisible, "every page open while the sticks are pushed to each side");
            w.NewRule();
            foreach (var p in sides) { pads.Now = p; Pump(60); }
            Click(Find<Button>(w.Editor.Root, "DetectSource"));
            foreach (var p in sides) { pads.Now = p; Pump(60); }
            pads.Now = new Pad(); Pump(60);
            w.Editor.Leave();
            Click(Find<RadioButton>(root, "TabSticks"));
            Click(Find<Button>(root, "FindDrift"));
            foreach (var p in sides) { pads.Now = p; Pump(120); }
            Check(w.DriftOpen, "rules and measurement of the drift open as well");
            pads.Now = new Pad();

            Work.Make("broken", () => { throw new OverflowException("broken on purpose"); }).Start();
            Check(WaitFor(() => w.ToastMessage.StartsWith("Something unexpected")) && w.IsVisible && w.Report().Contains("broken on purpose"), "an error in the background: said, kept for the report, and the tool goes on");
            pads.Now = new Pad { LX = 32767 };
            Click(Find<Button>(w.DriftPage.Root, "Back"));
            Check(WaitFor(() => outs[0].Last.LX == 32767), "the game still receives the controller");
            w.Close();
        }
    }
}
