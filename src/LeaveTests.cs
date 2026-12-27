using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace MoreBetter
{
    static partial class Tests
    {
        const string OldRadio = @"BTHENUM\{00001124-0000-1000-8000-00805f9b34fb}_VID&0002045e_PID&02fd\7&d022d0&0&0011223344AA_C00000000", NewRadio = @"BTHLEDEVICE\{00001812-0000-1000-8000-00805f9b34fb}_Dev_VID&02045e_PID&0b13_REV&0509_0011223344aa\8&1&0&0014";

        static void Leave(string folder)
        {
            var pad = new PadInfo { Slot = 0, Vid = Models.Microsoft, Pid = 0x02FD, Wireless = true, Unit = OldRadio };
            Check(DeviceTree.Radio(OldRadio) == 0x0011223344AA && DeviceTree.Radio(NewRadio) == 0 && DeviceTree.Radio(@"USB\VID_3537&PID_6700\1") == 0 && DeviceTree.Radio(null) == 0, "address of a controller over Bluetooth");
            Check(pad.CanLeave && !new PadInfo { Slot = 0, Wireless = true, Unit = NewRadio }.CanLeave && !new PadInfo { Slot = 0, Unit = "USB" }.CanLeave
                && new PadInfo { Slot = HidPads.FirstSlot, Vid = Models.Sony, Pid = Models.DualShock4, Wireless = true }.CanLeave && !new PadInfo { Slot = HidPads.FirstSlot, Vid = Models.Sony, Pid = Models.DualShock4 }.CanLeave
                && new PadInfo { Slot = HidPads.FirstSlot, Vid = 0x1234, Wireless = true, Unit = OldRadio }.CanLeave && !new PadInfo { Slot = HidPads.FirstSlot, Vid = 0x1234, Wireless = true, Unit = NewRadio }.CanLeave, "which ones can be sent away");

            var work = Path.Combine(folder, "leave");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Directory.CreateDirectory(work);
            var first = new Config { HideRealController = false };
            first.Save(Path.Combine(work, "config.json"));
            Motion.Force = false;
            Ui.Start().ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var pads = new FakePads { Power = 80 };
            var w = OpenWindow(new SafeServices(work) { Pads = pads, HidHide = new FakeHidHide(), CanHide = () => false, HasBus = () => true, NewPad = kind => new FakeOut { Kind = kind } });
            var root = (FrameworkElement)w.Content;
            var rows = Find<StackPanel>(root, "PadRows");
            var here = Find<Button>(root, "LeaveHere");
            System.Func<int, Button> leave = i => All<Button>((DependencyObject)rows.Children[i]).Single(b => (string)b.Content == "Disconnect");
            Click(Find<RadioButton>(root, "TabControllers"));
            Pump(500);
            Check(!here.IsVisible && !leave(0).IsEnabled && ((string)leave(0).ToolTip).StartsWith("On a cable") && ToolTipService.GetShowOnDisabled(leave(0)), "on a cable: can't be done, and why is said");

            var other = Other(HidPads.FirstSlot, Models.GameSir, Models.TarantulaPro);
            other.Wireless = true;
            other.Unit = OldRadio;
            Plug(pads, other);
            Check(WaitFor(() => rows.Children.Count == 2 && leave(1).IsEnabled) && !leave(0).IsEnabled, "over Bluetooth: a button on its line");
            Shoot(w, Path.Combine(folder, "1-rows.png"));
            var ignored = w.StartAsync();
            Check(WaitFor(() => !w.Busy && w.StatusSummary.StartsWith("Active"), 8000), "started");
            pads.Sends = false;
            Click(leave(1));
            Check(WaitFor(() => w.ToastMessage.StartsWith("Windows didn't cut the link of GameSir Tarantula Pro")) && pads.Offs == 1, "Windows refuses: said");
            pads.Sends = true;
            Click(leave(1));
            Check(WaitFor(() => w.ToastMessage == "GameSir Tarantula Pro is disconnected. Turn it on again to bring it back.") && pads.Offs == 2, "one click: " + w.ToastMessage);
            Unplug(pads, HidPads.FirstSlot);
            Pump(2600);
            Check(w.MessageShown == null || !w.MessageShown.Text.Contains("unplugged"), "no alert over the game for a controller sent away on purpose: " + (w.MessageShown == null ? "" : w.MessageShown.Text));
            Check(!leave(1).IsEnabled, "nothing left to disconnect");
            Plug(pads, other);
            Check(WaitFor(() => w.MessageShown != null && w.MessageShown.Text == "GameSir Tarantula Pro: plugged back in", 5000), "its return is said");
            Pump(200);
            Click(All<RadioButton>(Find<StackPanel>(root, "PadTabs")).Last());
            Check(WaitFor(() => here.IsVisible) && ((string)here.ToolTip).StartsWith("Disconnect GameSir Tarantula Pro"), "also beside its name");
            Shoot(w, Path.Combine(folder, "2-card.png"));
            Click(here);
            Check(WaitFor(() => pads.Offs == 3 && w.ToastMessage.StartsWith("GameSir Tarantula Pro is disconnected")), "which does the same");
            w.Close();
            Pump(200);
        }
    }
}
