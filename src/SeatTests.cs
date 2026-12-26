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
            FirstPlace();
            SeveralSignals();
            SeveralPorts();
            SeveralSettings();
            SeveralWindows(folder);
            HiddenTogether(folder);
        }

        // HidHide sees a controller late, or never: the others play as if nothing happened.
        static void HiddenTogether(string folder)
        {
            var work = Path.Combine(folder, "hidden");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Directory.CreateDirectory(work);
            var config = new Config { HideRealController = true };
            config.Profile.Rules.Add(new Rule { Source = "PAD:A", Mode = RuleMode.Remap, Target = "X" });
            config.Save(Path.Combine(work, "config.json"));
            var pads = new FakePads();
            Func<PadInfo> tarantula = () => { var p = Other(1, 0x3537, 0x1050); p.Unit = @"USB\VID_3537&PID_1050\1"; return p; };
            Plug(pads, tarantula());
            var hid = new FakeHidHide { Blind = 0x1050 };
            var outs = new List<FakeOut>();
            var asked = new List<string>();
            int answer = 1223;
            var w = OpenWindow(new SafeServices(work) { Pads = pads, HidHide = hid, CanHide = () => true, HasBus = () => true, FrontProcess = () => 1, ProcessName = id => "other", Replug = units => { asked.AddRange(units); return answer; }, NewPad = kind => { var o = new FakeOut { Kind = kind }; lock (outs) outs.Add(o); return o; } });
            var root = (FrameworkElement)w.Content;
            Func<string> title = () => Find<TextBlock>(root, "StatusTitle").Text;
            var auto = Find<Button>(root, "AutoReplug");
            var ignored = w.StartAsync();
            Check(WaitFor(() => !w.Busy && outs.Count == 1, 9000) && w.ToastMessage.StartsWith("HidHide can't find this controller: GameSir Tarantula Pro.") && title() == "GameSir G7 Pro: Unplug the controller, then plug it back in", "one that HidHide never sees: said, and the other one starts without it: " + title());
            Check(!auto.IsVisible, "nothing offered for a controller whose device isn't known");
            Click(Find<Button>(root, "SkipReplug"));

            hid.Blind = 0;
            Unplug(pads, 1);
            WaitFor(() => w.SeatCount == 1);
            Plug(pads, tarantula());
            Check(WaitFor(() => outs.Count == 2 && title() == "GameSir Tarantula Pro: Unplug the controller, then plug it back in" && auto.IsVisible, 5000), "plugged back in, it joins: " + title());
            Click(auto);
            Check(WaitFor(() => w.ToastMessage.StartsWith("Windows needs your permission")) && asked.Single() == @"USB\VID_3537&PID_1050\1" && title().Contains("Unplug"), "done for me, but refused in Windows: still to do by hand");
            answer = 0;
            Click(auto);
            Pump(60);
            Unplug(pads, 1); Pump(300); Plug(pads, tarantula());
            Check(WaitFor(() => title() == "Active", 4000) && asked.Count == 2 && !auto.IsVisible, "done for me: active without touching the cable");

            // As the G7 Pro does when its gyroscope wakes up.
            pads.Present = false;
            hid.Blind = 0x090B;
            WaitFor(() => title() == "Controller not found", 2000);
            pads.Product = 0x090B;
            pads.Present = true;
            Pump(1500);
            var one = outs[0]; var two = outs[1];
            Press(pads, 1, Btn.A);
            Check(WaitFor(() => two.Last.SameAs(With(Btn.X))) && !one.Disposed && hid.Hidden, "one that HidHide doesn't see yet: the tool waits for it, the other one keeps playing: " + title());
            pads.Now = With(Btn.A);
            Check(WaitFor(() => one.Last.SameAs(With(Btn.X))), "and it plays too meanwhile");
            pads.Now = new Pad();
            Press(pads, 1);
            hid.Blind = 0;
            Check(WaitFor(() => title() == "Active", 3000), "seen at last: active");

            MainWindow.Checks = 3;
            hid.Blind = 0x090B;
            pads.Present = false; WaitFor(() => title() == "Controller not found", 2000); pads.Present = true;
            Check(WaitFor(() => w.ToastMessage.StartsWith("HidHide can't find this controller: GameSir G7 Pro."), 6000) && !one.Disposed && !two.Disposed && title().Contains("nplug the controller"), "never seen: said, but nothing stops: " + title());
            hid.Blind = 0;
            pads.Present = false; WaitFor(() => title() == "Controller not found", 2000); pads.Present = true;
            Check(WaitFor(() => title() == "Active", 3000), "replugged: active again");
            MainWindow.Checks = 20;

            int hides = hid.Hides, restores = hid.Restores;
            w.SetUsed(1, false).Wait(1);
            Check(WaitFor(() => !w.Busy && two.Disposed && hid.All.All(p => p.Pid != 0x1050), 4000) && !one.Disposed && hid.Restores == restores && title() == "Active", "one left alone: visible again, the other one doesn't even notice");
            w.SetUsed(1, true).Wait(1);
            Check(WaitFor(() => !w.Busy && outs.Count == 3 && title().Contains("nplug the controller"), 4000), "used again: hidden again, and to replug");
            Check(L.Missing.Count == 0, "no missing translation " + string.Join(" / ", L.Missing));
            w.Close();
            Pump(50);
            Check(!hid.Hidden && outs.All(o => o.Disposed), "closed: everything is put back");
        }

        // Two of the same model, and one that changes mode: which devices are hidden.
        static void Together()
        {
            Func<string, string[], PadInfo> on = (unit, devices) => { int v, p; DeviceTree.TryId(unit, out v, out p); return new PadInfo { Vid = v, Pid = p, Unit = unit, Devices = devices }; };
            const string left = @"USB\VID_045E&PID_0B12\LEFT", right = @"USB\VID_045E&PID_0B12\RIGHT";
            var chains = new List<List<string>>
            {
                new List<string> { @"HID\VID_045E&PID_02FF&IG_00\1", @"USB\VID_045E&PID_02FF&IG_00\1", left },
                new List<string> { @"HID\VID_045E&PID_02FF&IG_00\2", @"USB\VID_045E&PID_02FF&IG_00\2", right },
                new List<string> { @"HID\VID_054C&PID_05C4\3" }
            };
            Func<string, string> unitOf = id => id.EndsWith("1") ? left : id.EndsWith("2") ? right : id;
            Check(HidHide.Pick(chains, on(right, new[] { @"USB\VID_045E&PID_02FF&IG_00\2" }), unitOf).Single() == chains[1] && HidHide.Pick(chains, on(left, new[] { left }), unitOf).Single() == chains[0], "hiding: of two that are the same model, the one asked for");
            Check(HidHide.Pick(chains, on(@"USB\VID_045E&PID_0B12\GONE", new[] { @"USB\VID_045E&PID_02FF&IG_00\9" }), unitOf).Count == 0, "hiding: nothing while the one asked for is away");

            var above = new Dictionary<string, string>
            {
                { @"HID\VID_3537&PID_6700&MI_00&IG_00\1", @"USB\VID_3537&PID_6700&MI_00\1" }, { @"USB\VID_3537&PID_6700&MI_00\1", @"USB\VID_3537&PID_6700\G7" }, { @"USB\VID_3537&PID_6700\G7", @"USB\ROOT_HUB30\1" },
                { @"HID\VID_045E&PID_02FF&IG_00\2", @"USB\VID_045E&PID_02FF&IG_00\2" }, { @"USB\VID_045E&PID_02FF&IG_00\2", @"USB\VID_3537&PID_090B\G7" }, { @"USB\VID_3537&PID_090B\G7", @"USB\ROOT_HUB30\1" },
                { @"HID\VID_045E&PID_02FF&IG_00\3", @"USB\VID_045E&PID_0B12\XBOX" }, { @"USB\VID_045E&PID_0B12\XBOX", @"USB\ROOT_HUB30\1" },
                { @"HID\VID_3537&PID_1050&IG_00\4", @"USB\VID_3537&PID_1050\TARANTULA" }, { @"USB\VID_3537&PID_1050\TARANTULA", @"USB\ROOT_HUB30\1" }
            };
            Func<string, string> up = id => above.ContainsKey(id) ? above[id] : null;
            Func<PadInfo, List<string>> modes = pad => above.Keys.Where(k => k.StartsWith("HID")).SelectMany(k => HidHide.Before(k, pad, up)).ToList();
            var g7 = modes(new PadInfo { Slot = 0, Vid = 0x3537, Pid = 0x090B });
            Check(g7.SequenceEqual(new[] { @"HID\VID_3537&PID_6700&MI_00&IG_00\1", @"USB\VID_3537&PID_6700&MI_00\1", @"HID\VID_045E&PID_02FF&IG_00\2", @"USB\VID_045E&PID_02FF&IG_00\2", @"USB\VID_3537&PID_090B\G7" }), "hiding: the two modes of the G7 Pro at once, not its keyboard side: " + g7.Count);
            Check(modes(new PadInfo { Slot = 0, Vid = 0x045E, Pid = 0x0B12 }).SequenceEqual(new[] { @"HID\VID_045E&PID_02FF&IG_00\3", @"USB\VID_045E&PID_0B12\XBOX" }) && modes(new PadInfo { Slot = 0, Vid = 0x3537, Pid = 0x1050 }).Count == 2, "hiding: nothing of the others, even with the ID that they share");

            Check(new byte[] { 2, 5, 6, 9, 0, 1, 10, 13 }.Select(Places.PlaceOf).SequenceEqual(new[] { 0, 3, 0, 3, -1, -1, -1, -1 }), "the light of an Xbox controller says its place");
            var usb = new byte[35 + 3 * 11];
            usb[23] = 1; usb[27] = 3;
            usb[35 + 2] = 0x02; usb[35 + 3] = 3; usb[35 + 6] = 1;
            usb[46 + 2] = 0x82; usb[46 + 3] = 3; usb[46 + 6] = 2;
            usb[57 + 2] = 0x83; usb[57 + 3] = 3; usb[57 + 6] = 8;
            double full = UsbPort.Interval(usb, usb.Length);
            usb[23] = 2; usb[46 + 6] = 4; usb[57 + 6] = 6;
            Check(full == 2 && UsbPort.Interval(usb, usb.Length) == 1 && UsbPort.Interval(usb, 20) == 0, "time between two messages on USB: the quickest way in, never a way out");
            Check(UsbPort.Run(new string[0]) != 0 && UsbPort.Run(new[] { @"USB\VID_046D&PID_C52B\MOUSE" }) != 0, "asked to replug something else than a controller: refused");
        }

        // Many games only listen to the first controller.
        static void FirstPlace()
        {
            var pads = new FakePads { Real360 = true };
            var made = new List<FakeOut>();
            Func<IVirtualPad> create = () =>
            {
                lock (pads.Others) { int free = pads.Present ? 1 : 0; pads.Others.Add(Other(free, 0x045E, 0x028E)); }
                var o = new FakeOut(); lock (made) made.Add(o); return o;
            };
            using (var host = new Host(new Profile(), pads, () => None, create, tiedTo: new PadInfo { Slot = 0, Vid = 0x3537, Pid = 0x6700 }) { TakesPlace = true })
            {
                Check(WaitFor(() => host.Settled) && made.Count == 1, "first place: the virtual controller starts behind the real one");
                pads.Present = false;
                Check(WaitFor(() => made.Count == 2 && made[0].Disposed) && !made[1].Disposed && !host.TakesPlace && host.Failure == null, "first place: taken as soon as the real one is unplugged");
                Pump(300);
                Check(made.Count == 2 && host.Slot < 0, "and only once, without taking the virtual one for the real one");
            }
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
            var known = new RawInput();
            PadInfo l = Other(0, 0x3537, 0x1050), r = Other(1, 0x3537, 0x1050);
            l.Unit = "left"; r.Unit = "right";
            known.Follow(l, r);
            known.Place(2, 0x3537, 0x1050, "left", false); known.Place(4, 0x3537, 0x1050, "right", false);
            known.Play(4, "KEY:98");
            Check(known.DownAt(1).Single() == "KEY:98" && known.DownAt(0).Count == 0 && known.UnitOf(1) == "right", "twins whose devices are known: told apart from the first press");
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
            Check(title() == "Unplug the controllers, then plug them back in" && Find<TextBlock>(root, "StatusText").Text.StartsWith("GameSir Tarantula Pro, GameSir G7 Pro. "), "says which ones to unplug: " + Find<TextBlock>(root, "StatusText").Text);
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
            Click(Find<RadioButton>(root, "TabControllers"));
            Pump(50);
            Check(Find<StackPanel>(root, "PadRows").Children.Count == 3 && Find<FrameworkElement>(root, "PadPlaces").IsVisible, "options: one line for each");
            Func<string, string> icons = name => string.Join(" ", All<PadIcon>(Find<FrameworkElement>(root, name)).Select(i => i.Kind));
            Check(icons("PadTabs") == "Xbox Xbox PlayStation" && icons("PadRows") == icons("PadTabs") && Find<PadIcon>(root, "PadIcon").Kind == "PlayStation", "each with its own small drawing: " + icons("PadTabs"));
            Func<int, int, int, string> iconOf = (slot, vid, pid) => PadIcon.KindOf(new PadInfo { Slot = slot, Vid = vid, Pid = pid });
            Check(iconOf(4, Models.Nintendo, Models.SwitchPro) == "Pair" && iconOf(4, Models.Nintendo, Models.LeftJoyCon) == "Left" && iconOf(4, Models.Nintendo, Models.RightJoyCon) == "Right" && iconOf(KeyPad.Slot, 0, 0) == "Keys" && iconOf(Phones.FirstSlot, 0, 0) == "Phone", "the others too");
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
