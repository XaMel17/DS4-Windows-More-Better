using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace G7ProTurbo
{
    public class PadInfo
    {
        public int Slot, Vid, Pid;

        public string Id { get { return Vid.ToString("X4") + ":" + Pid.ToString("X4"); } }
        public string Name { get { return Models.Name(Vid, Pid); } }
        public bool IsGameSir { get { return Vid == Models.GameSir; } }
        // A wired Xbox 360 controller, or one made by this tool or another one.
        public bool MayBeVirtual { get { return Vid == Models.Microsoft && Pid == Models.Xbox360; } }
        // GameSir controllers change product ID with their mode.
        public bool SameModel(PadInfo o) { return o != null && Vid == o.Vid && (Pid == o.Pid || IsGameSir); }
        // The G7 Pro only shows its rear buttons to the PC in advanced mode.
        public bool InStandardMode { get { return IsGameSir && !Models.Advanced.Contains(Pid) && (Models.IsG7Pro(Pid) || !Models.Knows(Vid, Pid)); } }
    }

    static class Models
    {
        public const int GameSir = 0x3537, Microsoft = 0x045E, Xbox360 = 0x028E;
        public static readonly int[] Advanced = { 0x6700, 0x6701 };
        static readonly int[] G7Pro = { 0x6700, 0x6701, 0x090B, 0x1003, 0x100A, 0x1022, 0x105D, 0x105E, 0x106A, 0x106B, 0x109B, 0x109C, 0x10A7, 0x10A8, 0x10BA, 0x10BB };

        // Most GameSir product IDs come from the deadband project.
        static readonly Dictionary<int, string> Names = Fill(
            Tuple.Create(GameSir, "GameSir G7 Pro", G7Pro),
            Tuple.Create(GameSir, "GameSir G7 Pro 8K", new[] { 0x0913, 0x0914, 0x1032, 0x1033, 0x1034, 0x1035, 0x10B7, 0x10B9, 0x10C5, 0x10C6, 0x10C7, 0x10C8 }),
            Tuple.Create(GameSir, "GameSir G7 SE", new[] { 0x1010, 0x1069 }),
            Tuple.Create(GameSir, "GameSir Cyclone 2", new[] { 0x0575, 0x100B, 0x1053 }),
            Tuple.Create(GameSir, "GameSir Tarantula Pro", new[] { 0x103C, 0x103D, 0x10FF }),
            Tuple.Create(GameSir, "GameSir Kaleid", new[] { 0x1012, 0x1086 }),
            Tuple.Create(GameSir, "GameSir Nova 2 Lite", new[] { 0x100F, 0x1098 }),
            Tuple.Create(GameSir, "GameSir Super Nova", new[] { 0x103E }),
            Tuple.Create(Microsoft, "Xbox 360", new[] { Xbox360, 0x028F, 0x0291, 0x02A0, 0x02A1, 0x0719 }),
            Tuple.Create(Microsoft, "Xbox One", new[] { 0x02D1, 0x02DD, 0x02E6 }),
            Tuple.Create(Microsoft, "Xbox One S", new[] { 0x02E0, 0x02EA, 0x02FD, 0x0B20 }),
            Tuple.Create(Microsoft, "Xbox Elite", new[] { 0x02E3 }),
            Tuple.Create(Microsoft, "Xbox Elite 2", new[] { 0x0B00, 0x0B05, 0x0B22 }),
            Tuple.Create(Microsoft, "Xbox Series X|S", new[] { 0x0B12, 0x0B13 }),
            Tuple.Create(Microsoft, "Xbox Adaptive Controller", new[] { 0x0B0A, 0x0B0C, 0x0B21 }));

        static readonly Dictionary<int, string> Makers = new Dictionary<int, string>
        {
            { GameSir, "GameSir" }, { Microsoft, "Xbox" }, { 0x2DC8, "8BitDo" }, { 0x20D6, "PowerA" }, { 0x24C6, "PowerA" }, { 0x0E6F, "PDP" }, { 0x1532, "Razer" }, { 0x1689, "Razer" },
            { 0x0F0D, "Hori" }, { 0x046D, "Logitech" }, { 0x044F, "Thrustmaster" }, { 0x1038, "SteelSeries" }, { 0x10F5, "Turtle Beach" }, { 0x146B, "Nacon" }, { 0x3285, "Nacon" },
            { 0x0738, "Mad Catz" }, { 0x1BAD, "Mad Catz" }, { 0x2E24, "Hyperkin" }, { 0x0B05, "Asus" }, { 0x1B1C, "Corsair" }
        };

        static Dictionary<int, string> Fill(params Tuple<int, string, int[]>[] list)
        {
            return list.SelectMany(m => m.Item3.Select(pid => new { Key = m.Item1 << 16 | pid, Name = m.Item2 })).ToDictionary(x => x.Key, x => x.Name);
        }

        public static string NameOf(string id)
        {
            var parts = id.Split(':');
            int vid, pid;
            var hex = System.Globalization.NumberStyles.AllowHexSpecifier;
            return parts.Length == 2 && int.TryParse(parts[0], hex, null, out vid) && int.TryParse(parts[1], hex, null, out pid) ? Name(vid, pid) : id;
        }

        public static bool Knows(int vid, int pid) { return Names.ContainsKey(vid << 16 | pid); }
        public static bool IsG7Pro(int pid) { return G7Pro.Contains(pid); }

        public static string Name(int vid, int pid)
        {
            string name;
            if (Names.TryGetValue(vid << 16 | pid, out name)) return name;
            return Makers.TryGetValue(vid, out name) ? L.T("{0} controller", name) : L.T("Xbox compatible controller");
        }
    }

    public class Pads
    {
        volatile string wanted = "";
        volatile int own = -1;

        // Product ID chosen by the user when several controllers are plugged in, empty for automatic.
        public string Wanted { get { return wanted; } set { wanted = value ?? ""; } }
        // Slot taken by the virtual controller.
        public int Own { get { return own; } set { own = value; } }

        public virtual List<PadInfo> List() { return XInput.List(); }
        public virtual bool TryRead(int slot, out Pad pad) { return XInput.TryRead(slot, out pad); }
        public virtual void Rumble(int slot, byte large, byte small) { XInput.Rumble(slot, large, small); }
        protected virtual bool HasRealXbox360() { return DeviceTree.Known(@"USB\VID_045E&PID_028E", true).Any(id => !DeviceTree.IsVirtual(id)); }

        public PadInfo Find() { return Choose(List()); }

        public List<PadInfo> Real(IEnumerable<PadInfo> from)
        {
            var list = from.Where(p => p.Slot != own).ToList();
            if (list.Any(p => p.MayBeVirtual) && !HasRealXbox360()) list.RemoveAll(p => p.MayBeVirtual);
            return list;
        }

        public PadInfo Choose(IEnumerable<PadInfo> from)
        {
            return Real(from).OrderBy(p => p.Id == wanted ? 0 : p.IsGameSir ? 1 : p.MayBeVirtual ? 3 : 2).ThenBy(p => p.Slot).FirstOrDefault();
        }
    }

    static class DeviceTree
    {
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Locate_DevNodeW(out uint node, string id, uint flags);
        [DllImport("cfgmgr32.dll")] static extern int CM_Get_Parent(out uint parent, uint node, uint flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_IDW(uint node, char[] buffer, int length, uint flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_ID_List_SizeW(out int length, string filter, uint flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_ID_ListW(string filter, char[] buffer, int length, uint flags);

        // USB writes VID_045E&PID_0B12, Bluetooth VID&02045E_PID&0B13.
        static readonly Regex Ids = new Regex(@"VID[_&](?:000[12]|0[12])?([0-9A-F]{4})[_&]PID[_&]([0-9A-F]{4})", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static bool TryId(string path, out int vid, out int pid)
        {
            var m = Ids.Match(path ?? "");
            vid = m.Success ? Convert.ToInt32(m.Groups[1].Value, 16) : 0;
            pid = m.Success ? Convert.ToInt32(m.Groups[2].Value, 16) : 0;
            return m.Success;
        }

        public static string Parent(string id)
        {
            uint node, parent;
            var name = new char[256];
            if (CM_Locate_DevNodeW(out node, id, 0) != 0 || CM_Get_Parent(out parent, node, 0) != 0 || CM_Get_Device_IDW(parent, name, name.Length, 0) != 0) return null;
            return new string(name).TrimEnd('\0');
        }

        // A device made by a program hangs straight from the root. A real one goes through the USB controller of the PC first.
        public static bool IsVirtual(string id)
        {
            for (int depth = 0; id != null && depth < 20; depth++, id = Parent(id))
            {
                if (id.StartsWith(@"ROOT\", StringComparison.OrdinalIgnoreCase)) return true;
                if (id.StartsWith(@"PCI\", StringComparison.OrdinalIgnoreCase) || id.StartsWith("ACPI", StringComparison.OrdinalIgnoreCase)) return false;
            }
            return false;
        }

        // "present" false also returns the ports where the device was plugged in before.
        public static List<string> Known(string deviceId, bool present)
        {
            uint flags = present ? 0x101u : 1u;
            int length;
            if (CM_Get_Device_ID_List_SizeW(out length, deviceId, flags) != 0 || length <= 1) return new List<string>();
            var buffer = new char[length];
            if (CM_Get_Device_ID_ListW(deviceId, buffer, length, flags) != 0) return new List<string>();
            return new string(buffer).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries).ToList();
        }
    }
}
