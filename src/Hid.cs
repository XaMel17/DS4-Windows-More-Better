using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace MoreBetter
{
    static class Hid
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern SafeFileHandle CreateFile(string n, uint access, uint share, IntPtr sa, uint disposition, uint flags, IntPtr t);
        [DllImport("kernel32.dll", SetLastError = true)] public static extern bool ReadFile(SafeFileHandle h, byte[] data, int length, out int read, IntPtr ov);
        [DllImport("kernel32.dll", SetLastError = true)] public static extern bool WriteFile(SafeFileHandle h, byte[] data, int length, out int written, IntPtr ov);
        [DllImport("kernel32.dll")] public static extern bool CancelIoEx(SafeFileHandle h, IntPtr ov);
        [DllImport("hid.dll")] public static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr data);
        [DllImport("hid.dll")] public static extern bool HidD_FreePreparsedData(IntPtr data);
        [DllImport("hid.dll")] public static extern int HidP_GetCaps(IntPtr data, [Out] ushort[] caps);
        [DllImport("hid.dll", CharSet = CharSet.Unicode)] public static extern bool HidD_GetSerialNumberString(SafeFileHandle h, [Out] char[] text, int bytes);
        [DllImport("hid.dll")] public static extern bool HidD_GetFeature(SafeFileHandle h, byte[] data, int length);
        [DllImport("hid.dll", CharSet = CharSet.Unicode)] public static extern bool HidD_GetProductString(SafeFileHandle h, [Out] char[] text, int bytes);
        [DllImport("hid.dll")] public static extern int HidP_GetValueCaps(int type, [Out] byte[] caps, ref ushort count, IntPtr data);
        [DllImport("hid.dll")] public static extern int HidP_GetButtonCaps(int type, [Out] byte[] caps, ref ushort count, IntPtr data);
        [DllImport("hid.dll")] public static extern int HidP_GetSpecificValueCaps(int type, ushort page, ushort link, ushort usage, [Out] byte[] caps, ref ushort count, IntPtr data);
        [DllImport("hid.dll")] public static extern int HidP_GetUsageValue(int type, ushort page, ushort link, ushort usage, out uint value, IntPtr data, byte[] report, uint length);
        [DllImport("hid.dll")] public static extern int HidP_GetUsages(int type, ushort page, ushort link, [Out] ushort[] usages, ref uint count, IntPtr data, byte[] report, uint length);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_Interface_List_SizeW(out int length, ref Guid kind, string device, uint flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_Interface_ListW(ref Guid kind, string device, char[] buffer, int length, uint flags);

        public const int Ok = 0x110000;
        public const uint Read = 0x80000000, Write = 0x40000000;
        static readonly Guid Kind = new Guid("4D1E55B2-F16F-11CF-88CB-001111000030");

        // Without any access, even a device that Windows keeps for itself says what it is.
        public static SafeFileHandle Open(string path, uint access) { return CreateFile(path, access, 3, IntPtr.Zero, 3, 0, IntPtr.Zero); }

        // \\?\HID#VID_054C&PID_05C4#7&1234&0&0000#{...} is the device HID\VID_054C&PID_05C4\7&1234&0&0000
        public static string DeviceOf(string path)
        {
            int end = path.LastIndexOf('#');
            return end < 4 ? path : path.Substring(4, end - 4).Replace('#', '\\');
        }

        public static HashSet<string> Paths() { return Paths(Kind); }

        // Ways in of one kind, of all the devices or of one.
        public static HashSet<string> Paths(Guid kind, string device = null)
        {
            int length;
            var none = new HashSet<string>();
            if (CM_Get_Device_Interface_List_SizeW(out length, ref kind, device, 0) != 0 || length <= 1) return none;
            var buffer = new char[length];
            if (CM_Get_Device_Interface_ListW(ref kind, device, buffer, length, 0) != 0) return none;
            return new HashSet<string>(new string(buffer).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries));
        }
    }
}
