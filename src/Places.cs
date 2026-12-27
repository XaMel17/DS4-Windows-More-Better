using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace MoreBetter
{
    // Which device of Windows is in each of the four places of XInput. Its light says it: that is how XInput itself knows.
    static class Places
    {
        [DllImport("kernel32.dll", SetLastError = true)] internal static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] input, int inputLength, byte[] output, int outputLength, out int returned, IntPtr ov);

        internal static readonly Guid Kind = new Guid("EC87F1E3-C13B-4100-B5F7-8B84D54260CB");
        const uint LightState = 0x8000E008;

        // Four lights that blink then stay on, then the same four already on. The others say nothing about the place.
        internal static int PlaceOf(byte light) { return light >= 2 && light <= 9 ? (light - 2) % 4 : -1; }

        public static Dictionary<int, string> Now()
        {
            var found = new Dictionary<int, string>();
            foreach (var path in Hid.Paths(Kind))
                using (var h = Hid.Open(path, Hid.Read | Hid.Write))
                {
                    if (h.IsInvalid) continue;
                    var answer = new byte[3];
                    int n;
                    if (!DeviceIoControl(h, LightState, new byte[] { 1, 1, 0 }, 3, answer, answer.Length, out n, IntPtr.Zero) || n < 3) continue;
                    int place = PlaceOf(answer[2]);
                    if (place >= 0) found[place] = Hid.DeviceOf(path);
                }
            return found;
        }
    }

    // The USB port a controller is plugged in.
    static class UsbPort
    {
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Locate_DevNodeW(out uint node, string id, uint flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_DevNode_Registry_PropertyW(uint node, uint property, IntPtr type, byte[] data, ref int bytes, uint flags);

        public const string Again = "--replug";
        const int NotOurs = 20001, NotFound = 1168;
        static readonly Guid Hub = new Guid("F18A0E88-C30C-11D0-8815-00A0C906BED8");
        const uint Connection = 0x220448, CyclePort = 0x220444, Address = 0x1D;
        const int PipesAt = 35, PipeSize = 11, MaxPipes = 30;

        static SafeFileHandle Open(string device, out int port)
        {
            uint node;
            var data = new byte[4];
            int bytes = 4;
            port = 0;
            if (device == null || !device.StartsWith(@"USB\", StringComparison.OrdinalIgnoreCase) || CM_Locate_DevNodeW(out node, device, 0) != 0) return null;
            if (CM_Get_DevNode_Registry_PropertyW(node, Address, IntPtr.Zero, data, ref bytes, 0) != 0) return null;
            port = BitConverter.ToInt32(data, 0);
            var hub = Hid.Paths(Hub, DeviceTree.Parent(device)).FirstOrDefault();
            if (hub == null || port < 1) return null;
            var h = Hid.Open(hub, Hid.Write);
            if (!h.IsInvalid) return h;
            h.Dispose();
            return null;
        }

        // Milliseconds between two messages of this device, as Windows noted it when it was plugged in. 0 when it can't be known.
        public static double Interval(string device)
        {
            int port, n;
            using (var h = Open(device, out port))
            {
                if (h == null) return 0;
                var data = new byte[PipesAt + MaxPipes * PipeSize];
                BitConverter.GetBytes(port).CopyTo(data, 0);
                return Places.DeviceIoControl(h, Connection, data, data.Length, data, data.Length, out n, IntPtr.Zero) ? Interval(data, n) : 0;
            }
        }

        // Whether it is a high speed device, null when it can't be known.
        public static bool? IsFast(string device)
        {
            int port, n;
            using (var h = Open(device, out port))
            {
                if (h == null) return null;
                var data = new byte[PipesAt + MaxPipes * PipeSize];
                BitConverter.GetBytes(port).CopyTo(data, 0);
                return Places.DeviceIoControl(h, Connection, data, data.Length, data, data.Length, out n, IntPtr.Zero) && n >= PipesAt ? data[23] >= 2 : (bool?)null;
            }
        }

        // The quickest of its ways in. A fast device counts in eighths of a millisecond, by powers of two.
        internal static double Interval(byte[] data, int length)
        {
            if (length < PipesAt) return 0;
            bool fast = data[23] >= 2;
            var waits = new List<double>();
            for (int i = 0, at = PipesAt; i < BitConverter.ToInt32(data, 27) && at + PipeSize <= length; i++, at += PipeSize)
                if ((data[at + 2] & 0x80) != 0 && (data[at + 3] & 3) == 3 && data[at + 6] > 0) waits.Add(fast ? Math.Pow(2, Math.Min((int)data[at + 6], 16) - 1) / 8 : data[at + 6]);
            return waits.Count == 0 ? 0 : waits.Min();
        }

        // As if it had been unplugged and plugged back in. Windows only lets an administrator do it.
        internal static int Cycle(string device)
        {
            int port, n;
            using (var h = Open(device, out port))
            {
                if (h == null) return NotFound;
                var data = new byte[8];
                BitConverter.GetBytes(port).CopyTo(data, 0);
                return Places.DeviceIoControl(h, CyclePort, data, data.Length, data, data.Length, out n, IntPtr.Zero) ? 0 : Marshal.GetLastWin32Error();
            }
        }

        public static bool CanCycle(PadInfo pad) { return pad.Unit.StartsWith(@"USB\", StringComparison.OrdinalIgnoreCase); }

        public static int Ask(string[] devices) { return MouseSide.AsAdministrator(Again + " " + string.Join(" ", devices.Select(d => "\"" + d + "\""))); }

        // Started as administrator with the devices to plug back in. Refuses anything that is not a controller.
        internal static int Run(IEnumerable<string> devices)
        {
            var asked = devices.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (asked.Count == 0 || !asked.All(IsController)) return NotOurs;
            return asked.Select(Cycle).ToList().FirstOrDefault(e => e != 0);
        }

        internal static bool IsController(string device)
        {
            int vid, pid;
            var pads = Places.Now().Values.Concat(Hid.Paths().Where(p => DeviceTree.TryId(p, out vid, out pid) && (Models.IsReadHere(vid, pid) || HidShape.SideOf(p) == HidShape.Side.Pad)).Select(Hid.DeviceOf));
            return pads.Where(DeviceTree.IsReal).Any(d => string.Equals(DeviceTree.Unit(d), device, StringComparison.OrdinalIgnoreCase));
        }
    }
}
