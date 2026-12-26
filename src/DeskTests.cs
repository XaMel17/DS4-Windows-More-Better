using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Windows;
using System.Windows.Controls;

namespace MoreBetter
{
    // A phone as the mouse and the keyboard of the PC. The hands are pretend ones.
    static partial class Tests
    {
        static void Desks(string folder)
        {
            var hands = new FakeHands();
            var desk = new PhoneDesk(hands);
            foreach (var t in new[] { "p,15,-4", "p,4,-4", "p,1,-2" }) desk.Hear(1, t);
            Check(hands.X == 2 && hands.Y == -1, "tenths of a pixel add up: " + hands.X + " " + hands.Y);
            desk.Hear(1, "w,-240"); desk.Hear(1, "w,99999999");
            Check(hands.Turned == 6000 - 240, "the wheel, within reason");
            foreach (var t in new[] { "b,1,1", "b,1,0", "b,1,0", "b,4,1", "b,0,1", "k,37,1", "k,37,1", "k,37,0", "k,91,1", "k,91,0", "k,65,1", "k,300,1", "k,-5,1", "k,,", "p,1", "z,1,1", "k,37,1,1", "b,1" }) desk.Hear(1, t);
            Check(hands.Take() == "+M1 -M1 +K37 +K37 -K37 +K91 -K91", "only what the page has, a key held repeats, one never pressed is not released");
            desk.Hear(1, "x,a%C3%A9%20%2C%0A%09%08%07" + Uri.EscapeDataString("\U0001F3AE"));
            Check(hands.Take() == "'a 'é '  ', +K13 -K13 +K9 -K9 +K8 -K8 '\uD83C '\uDFAE", "text: letters, Enter, Tab, erase, nothing else");
            desk.Hear(1, "x,%E0%A4%A"); desk.Hear(1, "x,");
            Check(!hands.Take().Contains("K"), "broken text does no harm");
            hands.Take();
            desk.Hear(1, "k,17,1"); desk.Hear(1, "x,c"); desk.Hear(1, "x,C"); desk.Hear(1, "k,17,0");
            Check(hands.Take() == "+K17 +K67 -K67 +K16 +K67 -K67 -K16 -K17", "Ctrl + C is a key, with Shift when the letter wants it");
            desk.Hear(1, "k,16,1"); desk.Hear(1, "b,1,1"); desk.Hear(2, "b,2,1"); desk.Release(1); desk.Release(1);
            Check(hands.Take() == "+K16 +M1 +M2 -M1 -K16", "one phone leaves: only what it held is released, the keys that go with others last");
            desk.Release(2);
            Check(hands.Take() == "-M2", "then the other");

            // Over the network.
            var phones = new Phones();
            const string key = "ABCDEFGH23";
            var heard = new List<string>();
            int asked = 0;
            phones.Typed += (slot, text) => { lock (heard) heard.Add(text ?? "off"); };
            phones.DeskAsked += slot => asked++;
            Func<string> took = () => { lock (heard) { var s = string.Join(" ", heard); heard.Clear(); return s; } };
            Check(phones.Start(IPAddress.Loopback, key), "listens on this PC only");
            using (var one = new FakePhone(phones.Port, key, "one", hello: false))
            {
                one.Say("hello " + key + " one desk");
                Check(Await(() => phones.Desks().Count == 1 && asked == 1) && phones.List().Count == 0, "opened on its mouse: no controller is made, the PC asks");
                one.Say("p,10,10"); one.Say("x,abc"); one.Say("t1");
                Check(Await(() => one.Heard(s => s == "t1")) && took() == "off", "without the yes, nothing goes through");
                phones.MayType = true;
                one.Say("p,10,10\nx,abc\nb,1,1"); one.Say("t2");
                Check(Await(() => one.Heard(s => s == "t2")) && took() == "p,10,10 x,abc b,1,1", "with it: everything, in order");
                Check(Await(() => { phones.Rest(); lock (heard) return heard.Count > 0; }, 4000) && took().StartsWith("off"), "silent for a moment: nothing stays held");
                one.Say("q,0"); one.Say("p,10,10"); one.Hold(Btn.A);
                Pad pad;
                Check(Await(() => phones.List().Count == 1 && phones.TryRead(phones.List()[0].Slot, out pad) && pad.Held().Contains(Btn.A)) && phones.Desks().Count == 0 && took() == "off", "then the controller: it is one, and its mouse stops");
                one.Say("q,1"); one.Say("b,1,1"); one.Say("t3");
                Check(Await(() => one.Heard(s => s == "t3")) && phones.List().Count == 1 && took() == "off b,1,1" && asked == 1, "back to the mouse: its controller stays in the game");
                phones.MayType = false;
                Check(Await(() => took() == "off"), "no longer allowed: let go");
                phones.MayType = true;
            }
            Check(Await(() => phones.List().Count == 0) && took().EndsWith("off"), "gone: let go");
            using (var bad = new FakePhone(phones.Port, key, "two", hello: false)) { bad.Say("hello " + key + " two other"); Check(Await(() => bad.Closed == 4001), "an unknown greeting is refused"); }
            phones.Stop();

            // In the window.
            var work = Path.Combine(folder, "desk");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Directory.CreateDirectory(work);
            var c = new Config { HideRealController = false, Phone = new PhoneSetup { On = true, Key = key } };
            c.Save(Path.Combine(work, "config.json"));
            Motion.Force = false;
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var pads = new FakePads();
            var services = new SafeServices(work) { Pads = pads, HidHide = new FakeHidHide(), CanHide = () => false, HasBus = () => true, NewPad = kind => new FakeOut { Kind = kind }, PhonesMayEnter = () => true, PhoneAddresses = () => new List<string> { "192.168.1.23" } };
            var w = OpenWindow(services);
            var root = (FrameworkElement)w.Content;
            Click(Find<RadioButton>(root, "TabControllers"));
            Check(Find<CheckBox>(root, "UseDesk").IsChecked == false && !pads.Phones.MayType, "off until the user says yes");
            using (var one = new FakePhone(pads.Phones.Port, key, "one", hello: false))
            {
                one.Say("hello " + key + " one desk");
                Check(WaitFor(() => { one.Say("t1"); return w.ToastMessage.StartsWith("A phone wants"); }) && WaitFor(() => { one.Say("t1"); return one.Last("{").Contains("\"desk\":false"); }), "asked on the PC: " + w.ToastMessage);
                Shoot(w, Path.Combine(folder, "1-asked.png"));
                Check(WaitFor(() => { one.Say("t1"); return Find<TextBlock>(root, "PhoneHere").Text == "1 phone connected"; }), "counted among the phones");
                Click(Find<Button>(root, "ToastAction"));
                Check(WaitFor(() => { one.Say("t1"); return one.Last("{").Contains("\"desk\":true"); }) && Find<CheckBox>(root, "UseDesk").IsChecked == true && Config.Load(Path.Combine(work, "config.json")).Phone.Desk, "allowed in one click, and remembered");
                one.Say("p,50,0"); one.Say("x,ok"); one.Say("b,1,1");
                Check(WaitFor(() => services.Hands.X == 5) && WaitFor(() => services.Hands.Take() == "'o 'k +M1"), "it moves, types and clicks");
                Click(Find<CheckBox>(root, "UseDesk"));
                Check(WaitFor(() => services.Hands.Take() == "-M1") && !pads.Phones.MayType, "turned off: released at once");
            }
            Find<FrameworkElement>(root, "UseDesk").BringIntoView();
            Pump(200);
            Shoot(w, Path.Combine(folder, "2-switch.png"));
            var cut = "";
            w.Width = w.MinWidth; w.Height = w.MinHeight;
            foreach (var l in L.All) { w.SetLanguage(l.Key); Pump(700); var x = Cut(root); if (x.Length > 0) cut += l.Key + ": " + x + " "; L.T("A phone wants to be the mouse and the keyboard of this PC."); }
            Check(cut == "", "nothing cut in the smallest window " + cut);
            Check(L.Missing.Count == 0, "every text translated " + string.Join(" / ", L.Missing));
            w.Close();
            Pump(200);
        }
    }
}
