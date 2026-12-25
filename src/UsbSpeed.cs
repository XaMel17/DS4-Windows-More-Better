using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace MoreBetter
{
    // PS4 and PS5 controllers send 250 messages per second on a cable. hidusbf, a small driver by SweetLow, asks them for 1000.
    // The tool installs it for the chosen controller alone, and puts everything back when it doesn't help.
    public class UsbSpeed
    {
        // Always this exact version: the address contains its number, and the file inside has its own check.
        public static readonly Driver Package = new Driver
        {
            Name = "hidusbf", File = "hidusbf.zip", Bytes = 616769,
            Address = "https://raw.githubusercontent.com/LordOfMice/hidusbf/8bfc7608d9a22e6adeaf35fb125d19da858af83a/hidusbf.zip",
            Sha256 = "F895C5935C6363AFA00B20557B6096CEF2B29DAA97C1B399DCEB85E5AF855229",
            Page = "https://github.com/LordOfMice/hidusbf"
        };
        // The one that changes nothing in the USB drivers of Windows, and that accepts Memory Integrity.
        internal const string Inside = "DRIVER/AMD64_AS/NoPatch/hidusbf.sys", InsideSha256 = "2F82CDEB36BDAA42EA1933A9B11F3B8E1BDB28E6D3E3DA7E65B4631B3375412D";

        public const int NoGain = 20011, NotBack = 20012, NotOurs = 20013;
        public const double Slow = 1.5; // milliseconds between two messages

        // On its cable, one of those that only wait to be asked more often.
        public static bool Suits(PadInfo pad) { return pad != null && !pad.Wireless && Suits(pad.Unit); }

        internal static bool Suits(string device)
        {
            int vid, pid;
            return (device ?? "").StartsWith(@"USB\", StringComparison.OrdinalIgnoreCase) && DeviceTree.TryId(device, out vid, out pid) && vid == Models.Sony && (pid == Models.DualShock4 || pid == 0x09CC || pid == Models.DualSense);
        }

        // Windows on ARM can't load it.
        public virtual bool Possible { get { return !(Read(@"SYSTEM\CurrentControlSet\Control\Session Manager\Environment", "PROCESSOR_ARCHITECTURE") ?? "").StartsWith("ARM", StringComparison.OrdinalIgnoreCase); } }
        public virtual bool IsOn(string device) { return SpeedSetup.Installed && SpeedSetup.Linked(device); }

        // Those that stay off because their driver was not allowed to start.
        public virtual List<string> Stuck() { return SpeedSetup.Installed ? SpeedSetup.AllLinked().Where(d => Suits(d) && SpeedSetup.State(d) == false).ToList() : new List<string>(); }

        static readonly string[,] Guards = { { "vgk", "Vanguard" }, { "FACEIT", "FACEIT" }, { "EasyAntiCheat", "Easy Anti-Cheat" }, { "EasyAntiCheat_EOS", "Easy Anti-Cheat" }, { "BEService", "BattlEye" }, { "EAAntiCheatService", "EA AntiCheat" }, { "atvi-randgrid_sr", "Ricochet" } };

        // Only to warn: nothing is asked of them.
        public virtual List<string> AntiCheats()
        {
            return Enumerable.Range(0, Guards.GetLength(0)).Where(i => Read(@"SYSTEM\CurrentControlSet\Services\" + Guards[i, 0], "ImagePath") != null).Select(i => Guards[i, 1]).Distinct().ToList();
        }

        static string Read(string key, string name) { using (var k = Registry.LocalMachine.OpenSubKey(key)) return k == null ? null : k.GetValue(name) as string; }

        // Returns 0, one of the codes above or an error of Windows. Nothing stays changed unless it is 0.
        public virtual int Turn(string device, bool on)
        {
            if (!on) return MouseSide.AsAdministrator(SpeedSetup.Off + " \"" + device + "\"");
            if (SpeedSetup.Installed) return MouseSide.AsAdministrator(SpeedSetup.On + " \"" + device + "\"");
            var file = Path.Combine(Path.GetTempPath(), "speed-" + Guid.NewGuid().ToString("N") + ".sys");
            try
            {
                using (var zip = new MemoryStream())
                {
                    Installer.Fetch(Package, zip, p => { });
                    File.WriteAllBytes(file, Open(zip, Package.Sha256, InsideSha256));
                }
                return MouseSide.AsAdministrator(SpeedSetup.On + " \"" + device + "\" \"" + file + "\"");
            }
            finally { File.Delete(file); }
        }

        internal static byte[] Open(Stream zip, string sha256, string insideSha256)
        {
            zip.Position = 0;
            if (Installer.Hash(zip) != sha256) throw new InvalidDataException(L.T("the downloaded file is not the official one"));
            zip.Position = 0;
            using (var all = new ZipArchive(zip, ZipArchiveMode.Read, true))
            using (var one = all.GetEntry(Inside).Open())
            using (var bytes = new MemoryStream())
            {
                one.CopyTo(bytes);
                bytes.Position = 0;
                if (Installer.Hash(bytes) != insideSha256) throw new InvalidDataException(L.T("the downloaded file is not the official one"));
                return bytes.ToArray();
            }
        }
    }

    // The part started as administrator, for this alone.
    static class SpeedSetup
    {
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Locate_DevNodeW(out uint node, string id, uint flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_DevNode_Registry_PropertyW(uint node, uint property, IntPtr type, byte[] data, ref int bytes, uint flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Set_DevNode_Registry_PropertyW(uint node, uint property, byte[] data, int bytes, uint flags);
        [DllImport("cfgmgr32.dll")] static extern int CM_Open_DevNode_Key(uint node, uint access, uint profile, uint how, out IntPtr key, uint flags);
        [DllImport("cfgmgr32.dll")] static extern int CM_Get_DevNode_Status(out uint status, out uint problem, uint node, uint flags);

        public const string On = "--usb-1000", Off = "--usb-normal";
        const string Id = "hidusbf", Key = @"SYSTEM\CurrentControlSet\Services\" + Id, Mark = "AddedBy", Value = "bInterval";
        const uint LowerFilters = 0x13, WriteValues = 2, DriverKey = 1, EvenGone = 1;
        const int AlreadyRunning = 1056, NotStarted = 1062, NotAdministrator = 740, BadFile = 13, BackMs = 10000, MeasureMs = 700;
        const double Better = 1.5;

        static string Driver { get { return Path.Combine(Environment.SystemDirectory, "drivers", Id + ".sys"); } }

        public static bool Installed { get { using (var k = Registry.LocalMachine.OpenSubKey(Key)) return k != null; } }
        // False: it was already there, put by someone else. It is used but never removed.
        static bool Ours { get { using (var k = Registry.LocalMachine.OpenSubKey(Key)) return k != null && k.GetValue(Mark) != null; } }

        internal static List<string> Filters(string device)
        {
            uint node;
            int bytes = 0;
            if (CM_Locate_DevNodeW(out node, device, EvenGone) != 0) return new List<string>();
            CM_Get_DevNode_Registry_PropertyW(node, LowerFilters, IntPtr.Zero, null, ref bytes, 0);
            var data = new byte[bytes];
            return bytes == 0 || CM_Get_DevNode_Registry_PropertyW(node, LowerFilters, IntPtr.Zero, data, ref bytes, 0) != 0 ? new List<string>() : Split(data);
        }

        internal static List<string> Split(byte[] data) { return Encoding.Unicode.GetString(data).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries).ToList(); }
        internal static byte[] Join(ICollection<string> names) { return names.Count == 0 ? null : Encoding.Unicode.GetBytes(string.Concat(names.Select(n => n + "\0")) + "\0"); }
        internal static bool Has(IEnumerable<string> names) { return names.Contains(Id, StringComparer.OrdinalIgnoreCase); }
        // Those of other programs stay, in the same order.
        internal static List<string> With(IEnumerable<string> names, bool on) { var rest = names.Where(n => !string.Equals(n, Id, StringComparison.OrdinalIgnoreCase)).ToList(); if (on) rest.Add(Id); return rest; }

        public static bool Linked(string device) { return Has(Filters(device)); }

        internal static List<string> AllUsb()
        {
            var all = new List<string>();
            using (var usb = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\USB"))
                foreach (var model in usb.GetSubKeyNames())
                    using (var k = usb.OpenSubKey(model)) all.AddRange(k.GetSubKeyNames().Select(n => @"USB\" + model + "\\" + n));
            return all;
        }

        public static List<string> AllLinked() { return AllUsb().Where(Linked).ToList(); }

        // Null: not plugged in. False: there, but Windows could not start it.
        public static bool? State(string device)
        {
            const uint started = 8, hasProblem = 0x400;
            uint node, status, problem;
            if (CM_Locate_DevNodeW(out node, device, 0) != 0 || CM_Get_DevNode_Status(out status, out problem, node, 0) != 0) return null;
            return (status & started) != 0 && (status & hasProblem) == 0;
        }

        static int Link(string device, bool on, bool fast)
        {
            uint node;
            IntPtr key;
            int error = CM_Locate_DevNodeW(out node, device, EvenGone);
            if (error == 0) error = CM_Open_DevNode_Key(node, WriteValues, 0, 1, out key, DriverKey); else return error;
            if (error == 0)
                using (var k = RegistryKey.FromHandle(new SafeRegistryHandle(key, true)))
                    if (on) k.SetValue(Value, Asked(fast), RegistryValueKind.DWord); else k.DeleteValue(Value, false);
            else if (on) return error;
            var data = Join(With(Filters(device), on));
            return CM_Set_DevNode_Registry_PropertyW(node, LowerFilters, data, data == null ? 0 : data.Length, 0);
        }

        // One millisecond, as each kind of device writes it.
        internal static int Asked(bool fast) { return fast ? 4 : 1; }

        // Returns 0 or an error.
        internal static int Run(string[] args)
        {
            if (!GyroSetup.IsAdministrator) return NotAdministrator;
            var device = args[1];
            if (!UsbSpeed.Suits(device) || args[0] == On && !DeviceTree.IsReal(device)) return UsbSpeed.NotOurs;
            try { return args[0] == On ? TurnOn(device, args.Length > 2 ? args[2] : null) : TurnOff(device); }
            catch (IOException e) { return GyroSetup.Code(e); }
            catch (UnauthorizedAccessException e) { return GyroSetup.Code(e); }
        }

        static int TurnOn(string device, string file)
        {
            double before = UsbPort.Interval(device);
            var fast = UsbPort.IsFast(device);
            if (fast == null || before <= 0) return UsbSpeed.NotOurs;
            int error = Installed ? 0 : Add(file);
            // Tried before the controller depends on it: with a driver that is refused, it would not work any more.
            if (error == 0) error = GyroSetup.Control("start " + Id);
            if (error == AlreadyRunning) error = 0;
            if (error == 0) error = Link(device, true, fast.Value);
            if (error != 0) { Link(device, false, false); Tidy(); return error; }
            error = UsbPort.Cycle(device);
            if (error == 0 && !IsBack(device)) error = UsbSpeed.NotBack;
            if (error == 0)
            {
                double rate = Measure(device);
                if (rate > 0 && rate < Better * 1000 / before) error = UsbSpeed.NoGain;
            }
            if (error != 0) TurnOff(device);
            return error;
        }

        static int TurnOff(string device)
        {
            int error = Link(device, false, false);
            if (error != 0) return error;
            if (State(device) != null) { error = UsbPort.Cycle(device); IsBack(device); }
            // Also on the ports where it was plugged in before.
            if (Ours) foreach (var gone in AllLinked().Where(d => UsbSpeed.Suits(d) && State(d) == null)) Link(gone, false, false);
            Tidy();
            return error;
        }

        static int Add(string file)
        {
            byte[] bytes = File.ReadAllBytes(file);
            using (var m = new MemoryStream(bytes)) if (Installer.Hash(m) != UsbSpeed.InsideSha256) return BadFile;
            if (!File.Exists(Driver)) File.WriteAllBytes(Driver, bytes);
            else using (var there = File.OpenRead(Driver)) if (Installer.Hash(there) != UsbSpeed.InsideSha256) return BadFile;
            int error = GyroSetup.Control("create " + Id + " type= kernel start= demand error= normal binPath= \"System32\\drivers\\" + Id + ".sys\" DisplayName= \"USB Mouse Rate Adjuster Lower Filter by SweetLow\"");
            if (error == 0) using (var k = Registry.LocalMachine.OpenSubKey(Key, true)) k.SetValue(Mark, MainWindow.AppName);
            return error;
        }

        // Removes the driver when no controller needs it any more. While Windows still holds it, it stays there, unused.
        static void Tidy()
        {
            if (!Installed || !Ours || AllLinked().Count > 0) return;
            int error = GyroSetup.Control("stop " + Id);
            if (error != 0 && error != NotStarted || GyroSetup.Control("delete " + Id) != 0) return;
            for (int i = 0; i < 10 && File.Exists(Driver); i++)
                try { File.Delete(Driver); }
                catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Thread.Sleep(200); }
        }

        static bool IsBack(string device)
        {
            var clock = Stopwatch.StartNew();
            Thread.Sleep(500); // it has to leave first
            while (clock.ElapsedMilliseconds < BackMs)
            {
                if (State(device) == true && Side(device) != null) return true;
                Thread.Sleep(100);
            }
            return false;
        }

        static string Side(string device) { return Hid.Paths().FirstOrDefault(p => string.Equals(DeviceTree.Unit(Hid.DeviceOf(p)), device, StringComparison.OrdinalIgnoreCase)); }

        // Messages per second, 0 when it can't be read. These controllers never stop talking.
        static double Measure(string device)
        {
            var path = Side(device);
            using (var h = path == null ? new SafeFileHandle(IntPtr.Zero, false) : Hid.Open(path, Hid.Read))
            {
                if (h.IsInvalid) return 0;
                var data = new byte[64];
                int read, count = 0;
                bool done = false;
                double ms = 0;
                var reader = Work.Make("speed", () =>
                {
                    var clock = new Stopwatch();
                    for (int skipped = 0; !done && Hid.ReadFile(h, data, data.Length, out read, IntPtr.Zero); )
                        if (skipped < 100) { if (++skipped == 100) clock.Start(); }
                        else { count++; ms = clock.Elapsed.TotalMilliseconds; if (ms >= MeasureMs) return; }
                }, ThreadPriority.Highest);
                reader.Start();
                if (!reader.Join(5000)) { done = true; Hid.CancelIoEx(h, IntPtr.Zero); reader.Join(500); }
                return count < 20 ? 0 : count * 1000 / ms;
            }
        }
    }
}
