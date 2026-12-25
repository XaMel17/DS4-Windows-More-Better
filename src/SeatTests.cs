using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace MoreBetter
{
    static partial class Tests
    {
        static PadInfo Other(int slot, int vid, int pid) { return new PadInfo { Slot = slot, Vid = vid, Pid = pid }; }
        static void Plug(FakePads pads, PadInfo p) { lock (pads.Others) pads.Others.Add(p); }
        static void Unplug(FakePads pads, int slot) { lock (pads.Others) pads.Others.RemoveAll(o => o.Slot == slot); }
        static void Press(FakePads pads, int slot, params Btn[] buttons) { lock (pads.Held) pads.Held[slot] = With(buttons); }

        static void SeveralPads(string folder)
        {
            SeveralSignals();
            SeveralPorts();
            SeveralSettings();
            SeveralWindows(folder);
        }

        static void SeveralSignals()
        {
            var raw = new RawInput();
            raw.Follow(Other(0, 0x3537, 0x6700), Other(1, 0x3537, 0x1050));
            var said = new List<string>();
            raw.Pressed += (s, slot) => said.Add(s + "@" + slot);
            raw.Hold(-10, new[] { "KEY:97" }, 0);
            raw.Hold(-11, new[] { "KEY:98" }, 1);
            Check(raw.DownAt(0).Single() == "KEY:97" && raw.DownAt(1).Single() == "KEY:98" && raw.Down.Count == 2 && raw.DownAt(2).Count == 0, "the rear buttons of one controller are not those of the other");
            Check(said.SequenceEqual(new[] { "KEY:97@0", "KEY:98@1" }), "each press comes with its controller");
            raw.Hold(-10, None, 0);
            Check(raw.DownAt(0).Count == 0 && raw.DownAt(1).Count == 1, "released on one, still held on the other");

            // Windows never says which of two twins is in which slot.
            int moving = 1;
            raw = new RawInput { IsHeld = slot => slot == moving };
            raw.Follow(Other(0, 0x3537, 0x1050), Other(1, 0x3537, 0x1050), Other(2, 0x3537, 0x6700));
            raw.Place(1, 0x3537, 0x1050, "left", true); raw.Place(2, 0x3537, 0x1050, "left", false);
            raw.Place(3, 0x3537, 0x1050, "right", true); raw.Place(4, 0x3537, 0x1050, "right", false);
            raw.Place(5, 0x3537, 0x6700, "other", false);
            raw.Play(5, "KEY:99");
            Check(raw.DownAt(2).Single() == "KEY:99" && raw.UnitOf(0) == null, "twins: not told apart yet, the third one is known");
            raw.Play(1, "any");
            raw.Play(2, "KEY:97"); raw.Play(4, "KEY:98");
            Check(raw.UnitOf(1) == "left" && raw.DownAt(1).Single() == "KEY:97" && raw.DownAt(0).Single() == "KEY:98", "twins: one press is enough to tell them apart, rear buttons included");
        }

        static void SeveralPorts()
        {
            using (var server = new MotionServer(0))
            using (var client = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
            {
                client.Client.ReceiveTimeout = 500;
                var to = new IPEndPoint(IPAddress.Loopback, server.LocalPort);
                Action<uint, byte[]> ask = (type, body) =>
                {
                    var all = System.Text.Encoding.ASCII.GetBytes("DSUC").Concat(BitConverter.GetBytes((ushort)1001)).Concat(BitConverter.GetBytes((ushort)(4 + body.Length))).Concat(new byte[8]).Concat(BitConverter.GetBytes(type)).Concat(body).ToArray();
                    BitConverter.GetBytes(MotionServer.Checksum(all)).CopyTo(all, 8);
                    client.Send(all, all.Length, to);
                };
                var senses = new Senses();
                server.Publish(0, true, Other(0, 0x3537, 0x6700), new Pad(), senses, null, 0);
                server.Publish(0, true, Other(4, 0x054C, 0x0CE6), new Pad(), senses, null, 1);
                ask(0x100001, BitConverter.GetBytes(4).Concat(new byte[] { 0, 1, 2, 3 }).ToArray());
                var from = new IPEndPoint(IPAddress.Any, 0);
                var ports = Enumerable.Range(0, 4).Select(i => client.Receive(ref from)).Select(b => b[20] + ":" + b[21]).ToList();
                Check(ports.SequenceEqual(new[] { "0:2", "1:2", "2:0", "3:0" }), "motion server: two controllers offered: " + string.Join(" ", ports));
                ask(0x100002, new byte[] { 1, 1, 0, 0, 0, 0, 0, 0 });
                Thread.Sleep(100);
                server.Publish(100, true, Other(0, 0x3537, 0x6700), new Pad(), senses, null, 0);
                server.Publish(100, true, Other(4, 0x054C, 0x0CE6), With(Btn.A), senses, null, 1);
                var data = client.Receive(ref from);
                bool alone = false;
                try { client.Receive(ref from); } catch (SocketException) { alone = true; }
                Check(data[20] == 1 && alone, "a program that asks for the second one only receives that one");
                server.Leave(1);
            }
        }

        static void SeveralSettings()
        {
            var old = Config.Parse("{\"HideRealController\":true,\"PlayStation\":true,\"Rear\":{\"L4\":\"KEY:97\"},\"Controller\":\"3537:6700\",\"Profiles\":[{\"Name\":\"One\"},{\"Name\":\"Two\"}],\"Current\":1}");
            Check(old.Pads.Count == 0 && old.Profile.Name == "Two" && old.Rear["L4"] == "KEY:97", "settings of the last version still read");
            old.Pads.Add(new PadSetup { Id = "3537:1050", Profile = "One", Off = true, PlayStation = true, Rear = { { "R4", "KEY:98" } } });
            old.Pads.Add(new PadSetup { Id = "3537:1050" });
            old.Pads.Add(null);
            var back = Config.Parse(old.ToText());
            Check(back.Pads.Count == 1 && back.Pads[0].Off && back.Pads[0].PlayStation && back.Pads[0].Profile == "One" && back.Pads[0].Rear["R4"] == "KEY:98", "what is remembered of each controller is saved and read again");
        }

        static void SeveralWindows(string folder)
        {
            var work = Path.Combine(folder, "several");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Directory.CreateDirectory(work);
            var path = Path.Combine(work, "config.json");
            var first = new Config { HideRealController = true };
            first.Profile.Name = "One";
            first.Profile.Rules.Add(new Rule { Source = "PAD:A", Mode = RuleMode.Remap, Target = "X" });
            first.Profiles.Add(new Profile { Name = "Two", Vibration = 50, Rules = { new Rule { Source = "PAD:A", Mode = RuleMode.Remap, Target = "Y" }, new Rule { Source = "KEY:97", Mode = RuleMode.Remap, Target = "RB" } } });
            first.Pads.Add(new PadSetup { Id = "3537:1050", Profile = "Two", PlayStation = true });
            first.Save(path);

            Motion.Force = false;
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var pads = new FakePads();
            Plug(pads, Other(1, 0x3537, 0x1050));
            var hid = new FakeHidHide();
            var outs = new List<FakeOut>();
            string game = "other";
            int front = 1;
            var w = OpenWindow(new SafeServices(work) { Pads = pads, HidHide = hid, CanHide = () => true, HasBus = () => true, FrontProcess = () => front, ProcessName = id => game, NewPad = kind => { var o = new FakeOut { Kind = kind }; lock (outs) outs.Add(o); return o; } });
            var root = (FrameworkElement)w.Content;
            Func<string> title = () => Find<TextBlock>(root, "StatusTitle").Text;
            Check(WaitFor(() => w.SeatCount == 2) && Find<FrameworkElement>(root, "PadStrip").IsVisible && Find<StackPanel>(root, "PadTabs").Children.Count == 2 && w.Config.Profile.Name == "One", "two controllers: a choice at the top, the first one shown with its profile");
            Shoot(w, Path.Combine(folder, "1-strip.png"));
            var tabs = Find<StackPanel>(root, "PadTabs").Children.Cast<RadioButton>().ToList();
            Click(tabs[1]);
            Pump(50);
            Check(w.ChosenSlot == 1 && w.Config.Profile.Name == "Two" && Find<TextBlock>(root, "PadText").Text == "GameSir Tarantula Pro" && Find<TextBlock>(root, "KindTitle").Text.StartsWith("GameSir Tarantula Pro") && Find<RadioButton>(root, "KindPlayStation").IsChecked == true, "the other one chosen: its profile, its name, its output");

            var ignored = w.StartAsync();
            Check(WaitFor(() => !w.Busy && title() != "One moment", 8000) && outs.Count == 2 && outs[0].Kind == PadKind.Xbox && outs[1].Kind == PadKind.PlayStation, "started: one virtual controller for each, an Xbox one and a PS4 one: " + outs.Count);
            Check(hid.All.Select(p => p.Pid).Distinct().OrderBy(p => p).SequenceEqual(new[] { 0x1050, 0x6700 }), "both real ones are hidden");
            Check(title().Contains("GameSir Tarantula Pro: ") && title().Contains("nplug"), "says which one to unplug: " + title());
            Click(Find<Button>(root, "SkipReplug"));
            Pump(50);
            Check(title() == "Active", "then active");

            FakeOut one = outs[0], two = outs[1];
            pads.Now = With(Btn.A);
            Check(WaitFor(() => one.Last.SameAs(With(Btn.X))) && two.Last.SameAs(new Pad()), "a press on the first one only reaches its own virtual controller, with its rules");
            pads.Now = new Pad();
            Press(pads, 1, Btn.A);
            Check(WaitFor(() => two.Last.SameAs(With(Btn.Y)) && one.Last.SameAs(new Pad())), "and the other way round");
            Press(pads, 1);
            w.Raw.Hold(-10, new[] { "KEY:97" }, 1);
            Check(WaitFor(() => two.Last.SameAs(With(Btn.RB))) && one.Last.SameAs(new Pad()), "rear button of the second one");
            w.Raw.Hold(-10, None, 1);
            w.Raw.Hold(-10, new[] { "KEY:97" }, 0);
            Pump(60);
            Check(two.Last.SameAs(new Pad()), "the same key on the first one does nothing to it");
            w.Raw.Hold(-10, None, 0);
            two.Shake(200);
            Check(pads.ShakeOf(1) == 100 && pads.ShakeOf(0) == 0, "the vibration goes to the right one, with its strength: " + pads.ShakeOf(1));
            two.Shake(0);

            Unplug(pads, 1);
            Check(WaitFor(() => title() == "Controller not found", 2000), "one unplugged: said");
            pads.Now = With(Btn.A);
            Check(WaitFor(() => one.Last.SameAs(With(Btn.X))), "the other one keeps playing");
            pads.Now = new Pad();
            Plug(pads, Other(2, 0x3537, 0x1050));
            Check(WaitFor(() => w.ChosenSlot == 2 && title() == "Active", 3000) && outs.Count == 2, "plugged back in on another slot: same virtual controller");
            Press(pads, 2, Btn.A);
            Check(WaitFor(() => two.Last.SameAs(With(Btn.Y))), "and it plays again");
            Press(pads, 2);

            Unplug(pads, 2);
            WaitFor(() => title() == "Controller not found", 2000);
            Pump(1300);
            Plug(pads, Other(3, 0x045E, 0x0B12));
            Check(WaitFor(() => w.ChosenSlot == 3, 4000) && outs.Count == 2, "another model in its place: the game keeps the same virtual controller");
            Check(Find<TextBlock>(root, "PadText").Text == "Xbox Series X|S" && WaitFor(() => hid.Last.Pid == 0x0B12, 2000), "its name is shown and it is hidden");

            Plug(pads, Other(4, 0x054C, 0x0CE6));
            Check(WaitFor(() => w.SeatCount == 3 && outs.Count == 3 && !w.Busy, 5000), "a third one while running: a third virtual controller");
            w.ChooseSlot(4);
            Pump(50);
            Check(Labels.HeldPlayStation && Find<GamepadView>(root, "PadView").PlayStation, "a PS5 one chosen: its drawing");
            Click(Find<RadioButton>(root, "TabOptions"));
            Pump(50);
            Check(Find<StackPanel>(root, "PadRows").Children.Count == 3 && Find<FrameworkElement>(root, "PadPlaces").IsVisible, "options: one line for each");
            Shoot(w, Path.Combine(folder, "2-options.png"));

            var p1 = w.Config.Profiles.First(p => p.Name == "One");
            w.RenameTo(p1, "First");
            Check(w.Config.Pads.First(p => p.Id == "3537:G7PRO").Profile == "First", "a profile renamed: the controllers that use it follow");
            w.ChooseSlot(0);
            p1.Game = "fortress"; game = "fortress"; front = 2;
            w.SwitchProfile(w.Config.Profiles.First(p => p.Name == "Two"), null);
            Check(WaitFor(() => { front++; return w.Config.Profile.Name == "First"; }, 2000), "a game in front brings its profile");

            w.SetUsed(4, false).Wait(1);
            Check(WaitFor(() => !w.Busy && outs.Count(o => !o.Disposed) == 2 && hid.All.All(p => p.Pid != 0x0CE6), 8000), "one left alone: its virtual controller goes away, and it isn't hidden any more");
            var saved = Config.Load(path);
            Check(saved.Pads.First(p => p.Id == "054C:0CE6").Off, "and it is remembered");
            w.StopAsync().Wait(1);
            Check(WaitFor(() => !w.Busy && outs.All(o => o.Disposed), 5000), "stopped: no virtual controller stays");
            Check(!pads.IsTaken(0) && !pads.IsTaken(3), "and every controller is free again");

            pads.Present = false;
            Unplug(pads, 3); Unplug(pads, 4);
            Check(WaitFor(() => w.SeatCount == 0, 2000) && !Find<FrameworkElement>(root, "PadStrip").IsVisible && title() == "Controller not found", "everything unplugged");
            Plug(pads, Other(1, 0x1234, 0x0001)); Plug(pads, Other(2, 0x1234, 0x0001));
            Check(WaitFor(() => w.SeatCount == 2, 2000) && ((StackPanel)((RadioButton)Find<StackPanel>(root, "PadTabs").Children[1]).Content).Children.OfType<TextBlock>().First().Text.EndsWith(" 2"), "the same model twice: numbered");
            Press(pads, 2, Btn.B);
            Pump(80);
            Shoot(w, Path.Combine(folder, "3-twins.png"));
            w.SetLanguage(L.French);
            Pump(50);
            Shoot(w, Path.Combine(folder, "4-fr.png"));
            Check(L.Missing.Count == 0, "no missing translation " + string.Join(" / ", L.Missing));
            w.SetLanguage(L.English);
            w.Close();
            Pump(50);
            Labels.PlayStation = Labels.HeldPlayStation = Labels.HeldDualSense = false;
        }
    }
}
