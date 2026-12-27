using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Media;

namespace MoreBetter
{
    public class PadInfo
    {
        public int Slot, Vid, Pid;
        public bool Wireless;
        // In percent, below 0 when the controller does not say.
        public int Battery = -1;
        public bool Charging;
        // A controller of another maker that calls itself a PS4 one, and keeps its paddles to itself.
        public bool Poses;
        // The devices of Windows it is read through, two for a pair of Joy-Con. None when they are not known.
        public string[] Devices = new string[0];
        // The whole controller those belong to, or "".
        public string Unit = "";
        // Made by a program. Null when it is not known.
        public bool? Made;

        // What the device or the list calls it, for one that this tool doesn't know by heart.
        public string Called = "";
        // Nobody knows which of its buttons is which: the tool did as with most controllers.
        public bool Guessed;
        public bool IsJoystick;
        // Its Home button opens the browser of Windows.
        public bool SendsKeys;
        // L4 => the signal of its button, when the list says it.
        public Dictionary<string, string> Paddles = new Dictionary<string, string>();

        public string Id { get { return Vid.ToString("X4") + ":" + Pid.ToString("X4"); } }
        public string Name { get { return IsKeys ? L.T("Keyboard and mouse") : IsPhone ? L.T("Phone") : IsGeneric ? Models.Knows(Vid, Pid) ? Models.Name(Vid, Pid) : Called.Length > 0 ? Called : Models.MakerOf(Vid) : Models.Name(Vid, Pid); } }
        // The keyboard and the mouse, which play as one.
        public bool IsKeys { get { return Slot == KeyPad.Slot; } }
        // A phone that opened the page of this tool. See Phones.cs.
        public bool IsPhone { get { return Slot >= Phones.FirstSlot; } }
        // Games can't read it by themselves: nothing to hide, nothing to unplug, and no stick that wears out.
        public bool IsUnseen { get { return IsKeys || IsPhone; } }
        public bool IsGameSir { get { return Vid == Models.GameSir; } }
        // A wired Xbox 360 controller, or one made by this tool or another one.
        public bool MayBeVirtual { get { return Vid == Models.Microsoft && Pid == Models.Xbox360; } }
        // The ID that Windows gives to any controller in Xbox One mode, while the real one is not known.
        public bool IsVague { get { return Vid == Models.Microsoft && Pid == Models.AnyXboxOne; } }
        public bool IsPlayStation { get { return Models.IsPlayStation(Vid, Pid); } }
        public bool IsNintendo { get { return Models.IsNintendo(Vid, Pid); } }
        // The tool reads it by itself, movements included.
        public bool IsReadHere { get { return Models.IsReadHere(Vid, Pid); } }
        // Neither in XInput nor known by heart: read with a layout. See Generic.cs.
        public bool IsGeneric { get { return Slot >= HidPads.FirstSlot && Slot < KeyPad.Slot && !IsReadHere; } }
        // Drawn and named like a PlayStation one.
        public bool LooksSony { get { return IsPlayStation || IsGeneric && SonyName.IsMatch(Name); } }
        static readonly Regex SonyName = new Regex(@"\bPS ?[1-5]\b|PlayStation|DualShock|DualSense|Sony", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        public bool IsJoyCon { get { return IsNintendo && Pid != Models.SwitchPro; } }
        // One Joy-Con on its own, held sideways.
        internal PadShape Shape { get { return IsJoyCon ? Pid == Models.LeftJoyCon ? PadShape.LeftJoyCon : Pid == Models.RightJoyCon ? PadShape.RightJoyCon : PadShape.JoyCons : LooksSony ? PadShape.PlayStation : PadShape.Xbox; } }
        public bool IsHalf { get { return IsNintendo && (Pid == Models.LeftJoyCon || Pid == Models.RightJoyCon); } }
        public bool IsDualSense { get { return Vid == Models.Sony && Models.IsDualSense(Pid); } }
        public bool IsElite2 { get { return Vid == Models.Microsoft && (Pid == 0x0B00 || Pid == 0x0B05 || Pid == 0x0B22); } }
        // The virtual controllers of this tool copy the ID of these.
        public bool SharesId { get { return MayBeVirtual || Vid == Models.Sony && (Pid == Models.DualShock4 || Pid == Models.DualSense && Viiper.There); } }
        // GameSir controllers change product ID with their mode.
        public bool SameModel(PadInfo o) { return o != null && IsKeys == o.IsKeys && IsPhone == o.IsPhone && (!IsPhone || Unit == o.Unit) && Vid == o.Vid && (Pid == o.Pid || IsGameSir && Models.MayBeSame(Pid, o.Pid) || IsJoyCon && o.IsJoyCon); }
        // One of the devices that this controller is made of.
        public bool Holds(int vid, int pid) { return vid == Vid && (pid == Pid || IsJoyCon && Models.IsNintendo(vid, pid) && pid != Models.SwitchPro); }
        // What the settings remember it by.
        public string Model { get { return IsKeys ? "KEYBOARD" : IsPhone ? "PHONE" : IsGameSir && Models.IsG7Pro(Pid) ? "3537:G7PRO" : Id; } }
        // Its link can be cut from the PC. Windows only does that for the older kind of Bluetooth, not for the newest Xbox controllers.
        public bool CanLeave { get { return Wireless && (!UsesSlot && !IsGeneric || DeviceTree.Radio(Unit) != 0); } }
        // Goes through XInput, which has four places for the real and the virtual Xbox controllers together.
        public bool UsesSlot { get { return Slot < HidPads.FirstSlot; } }
        // The G7 Pro only shows its rear buttons to the PC in advanced mode.
        public bool InStandardMode { get { return IsGameSir && !IsGeneric && !Models.Advanced.Contains(Pid) && (Models.IsG7Pro(Pid) || !Models.Knows(Vid, Pid)); } }
    }

    static class Models
    {
        public const int GameSir = 0x3537, Microsoft = 0x045E, Sony = 0x054C, Xbox360 = 0x028E, AnyXboxOne = 0x02FF, DualShock4 = 0x05C4, DualShock3 = 0x0268, DualSense = 0x0CE6;
        public const int TarantulaPro = 0x1050; // on its cable
        public const int Nintendo = 0x057E, SwitchPro = 0x2009, LeftJoyCon = 0x2006, RightJoyCon = 0x2007, JoyCons = 0x200E;
        // The driver that lets Windows use PS3 controllers.
        public const int MiniDriver = 0x7331;
        public static readonly int[] Advanced = { 0x6700, 0x6701 };
        static readonly int[] G7Pro = { 0x6700, 0x6701, 0x090B, 0x1003, 0x100A, 0x1022, 0x105D, 0x105E, 0x106A, 0x106B, 0x109B, 0x109C, 0x10A7, 0x10A8, 0x10BA, 0x10BB };

        // Most GameSir product IDs come from the deadband project.
        static readonly Dictionary<int, string> Names = Fill(
            Tuple.Create(GameSir, "GameSir G7 Pro", G7Pro),
            Tuple.Create(GameSir, "GameSir G7 Pro 8K", new[] { 0x0913, 0x0914, 0x1032, 0x1033, 0x1034, 0x1035, 0x10B7, 0x10B9, 0x10C5, 0x10C6, 0x10C7, 0x10C8 }),
            Tuple.Create(GameSir, "GameSir G7 SE", new[] { 0x1010, 0x1069 }),
            Tuple.Create(GameSir, "GameSir Cyclone 2", new[] { 0x0575, 0x100B, 0x1053 }),
            Tuple.Create(GameSir, "GameSir Tarantula Pro", new[] { 0x103C, 0x103D, TarantulaPro, 0x10FF }),
            Tuple.Create(GameSir, "GameSir Kaleid", new[] { 0x1012, 0x1086 }),
            Tuple.Create(GameSir, "GameSir Nova 2 Lite", new[] { 0x100F, 0x1098 }),
            Tuple.Create(GameSir, "GameSir Super Nova", new[] { 0x100E, 0x103E }),
            Tuple.Create(Microsoft, "Xbox 360", new[] { Xbox360, 0x028F, 0x0291, 0x02A0, 0x02A1, 0x0719 }),
            Tuple.Create(Microsoft, "Xbox One", new[] { 0x02D1, 0x02DD, 0x02E6 }),
            Tuple.Create(Microsoft, "Xbox One S", new[] { 0x02E0, 0x02EA, 0x02FD, 0x0B20 }),
            Tuple.Create(Microsoft, "Xbox Elite", new[] { 0x02E3 }),
            Tuple.Create(Microsoft, "Xbox Elite 2", new[] { 0x0B00, 0x0B05, 0x0B22 }),
            Tuple.Create(Microsoft, "Xbox Series X|S", new[] { 0x0B12, 0x0B13 }),
            Tuple.Create(Microsoft, "Xbox Adaptive Controller", new[] { 0x0B0A, 0x0B0C, 0x0B21 }),
            Tuple.Create(Nintendo, "Switch Pro Controller", new[] { SwitchPro }),
            Tuple.Create(Nintendo, "Joy-Con (L + R)", new[] { JoyCons }),
            Tuple.Create(Nintendo, "Joy-Con (L)", new[] { LeftJoyCon }),
            Tuple.Create(Nintendo, "Joy-Con (R)", new[] { RightJoyCon }),
            Tuple.Create(Sony, "DualShock 3 (PS3)", new[] { DualShock3 }),
            Tuple.Create(Sony, "DualShock 4 (PS4)", new[] { DualShock4, 0x09CC, 0x0BA0 }),
            Tuple.Create(Sony, "DualSense (PS5)", new[] { 0x0CE6 }),
            Tuple.Create(Sony, "DualSense Edge (PS5)", new[] { 0x0DF2 }));

        // Controllers of other makers that talk like a DualShock 4.
        static readonly Dictionary<int, string> PlayStationLike = Fill(
            Tuple.Create(Sony, "Cronus (PS4)", new[] { 0x05C5 }),
            Tuple.Create(MiniDriver, "DualShock 3 (PS3)", new[] { 0x0001 }),
            Tuple.Create(0x1532, "Razer Raiju (PS4)", new[] { 0x1000, 0x1004, 0x1007, 0x1009, 0x100A }),
            Tuple.Create(0x1532, "Razer Raion (PS4)", new[] { 0x1100 }),
            Tuple.Create(0x146B, "Nacon Revolution (PS4)", new[] { 0x0D01, 0x0D02, 0x0D08, 0x0D10, 0x0D13 }),
            Tuple.Create(0x0F0D, "Hori (PS4)", new[] { 0x0055, 0x0066, 0x0084, 0x00C9, 0x00EE, 0x0101 }),
            Tuple.Create(0x2E95, "Scuf Vantage (PS4)", new[] { 0x7725 }),
            Tuple.Create(0x9886, "Astro C40 (PS4)", new[] { 0x0025 }),
            Tuple.Create(0x044F, "Thrustmaster eSwap Pro (PS4)", new[] { 0xD00E }),
            Tuple.Create(0x20D6, "PowerA Fusion (PS4)", new[] { 0x792A }),
            Tuple.Create(0x7545, "Gioteck VX4 (PS4)", new[] { 0x1122 }),
            Tuple.Create(0x7545, "Armor 3 (PS4)", new[] { 0x0104 }),
            Tuple.Create(0x0C12, "PS4 controller", new[] { 0x0E15, 0x0E16, 0x0E20, 0x1E1C, 0x57AB }),
            Tuple.Create(0x0E8F, "PS4 controller", new[] { 0x1114 }),
            Tuple.Create(0x11C0, "PS4 controller", new[] { 0x4001 }));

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

        // Two GameSir product IDs: false when they are known to be two different controllers.
        public static bool MayBeSame(int a, int b)
        {
            string x, y;
            return !Names.TryGetValue(GameSir << 16 | a, out x) || !Names.TryGetValue(GameSir << 16 | b, out y) || x == y;
        }

        // And here true only when they are known to be the same one.
        public static bool AreSame(int a, int b)
        {
            string x, y;
            return a == b || Names.TryGetValue(GameSir << 16 | a, out x) && Names.TryGetValue(GameSir << 16 | b, out y) && x == y;
        }

        static readonly Dictionary<string, string> Paddles = new Dictionary<string, string> { { "L4", "BIT:MI_01&COL04:6:13:0" }, { "R4", "BIT:MI_01&COL04:6:13:1" } }, None = new Dictionary<string, string>();
        static readonly Dictionary<string, string> PhoneButtons = Enumerable.Range(1, Phones.Extras).ToDictionary(i => "B" + i, i => Phones.Signal + i), Known = Paddles.Concat(PhoneButtons).ToDictionary(r => r.Key, r => r.Value);
        // Rear buttons that need no search, because this controller tells about them.
        public static Dictionary<string, string> OwnRear(PadInfo p) { return p.IsPhone ? PhoneButtons : p.IsGeneric ? p.Paddles : p.IsGameSir && p.Pid == TarantulaPro ? Paddles : None; }
        public static Dictionary<string, string> KnownRear { get { return Known; } }
        // Said even when that controller is away.
        public static string OwnRearName(string signal) { return Known.Where(r => r.Value == signal).Select(r => r.Key).FirstOrDefault(); }

        public static bool Knows(int vid, int pid) { return Names.ContainsKey(vid << 16 | pid); }
        public static bool IsPlayStation(int vid, int pid) { return vid == Sony && Knows(vid, pid) || PlayStationLike.ContainsKey(vid << 16 | pid); }
        public static bool IsNintendo(int vid, int pid) { return vid == Nintendo && Knows(vid, pid); }
        public static bool IsReadHere(int vid, int pid) { return IsPlayStation(vid, pid) || IsNintendo(vid, pid); }
        public static bool IsDualSense(int pid) { return pid == DualSense || pid == 0x0DF2; }
        public static bool Is360(int pid) { return pid == Xbox360 || pid == 0x028F || pid == 0x0291 || pid == 0x02A0 || pid == 0x02A1 || pid == 0x0719; }
        public static bool IsG7Pro(int pid) { return G7Pro.Contains(pid); }

        public static string Name(int vid, int pid)
        {
            string name;
            if (Names.TryGetValue(vid << 16 | pid, out name)) return name;
            if (PlayStationLike.TryGetValue(vid << 16 | pid, out name)) return name.StartsWith("PS4") ? L.T(name) : name;
            return Makers.TryGetValue(vid, out name) ? L.T("{0} controller", name) : L.T("Xbox compatible controller");
        }
        // For one that says nothing about itself.
        public static string MakerOf(int vid) { string name; return Makers.TryGetValue(vid, out name) ? L.T("{0} controller", name) : L.T("Controller"); }
    }

    public class Pads : IDisposable
    {
        readonly HidPads sony = new HidPads();
        public readonly Phones Phones = new Phones();
        readonly object gate = new object();
        // Slots of the virtual controllers made here, and slots of the real ones with whoever plays them.
        readonly HashSet<int> own = new HashSet<int>();
        readonly Dictionary<object, int> taken = new Dictionary<object, int>();
        volatile int gyroSlot = -1;

        public bool IsOwn(int slot) { lock (gate) return own.Contains(slot); }
        // False when it was already known.
        public bool AddOwn(int slot) { lock (gate) return own.Add(slot); }
        public void DropOwn(int slot) { lock (gate) own.Remove(slot); }

        public bool Claim(object who, int slot)
        {
            lock (gate)
            {
                if (own.Contains(slot) || taken.Any(t => t.Value == slot && t.Key != who)) return false;
                taken[who] = slot;
                return true;
            }
        }
        public void Release(object who) { lock (gate) taken.Remove(who); }
        public bool IsTaken(int slot, object besides = null) { lock (gate) return taken.Any(t => t.Value == slot && t.Key != besides); }

        // The controller that the gyroscope read outside XInput belongs to. Below 0 when there is only one.
        public int GyroSlot { get { return gyroSlot; } set { gyroSlot = value; } }
        bool HasGyro(int slot) { int g = gyroSlot; return slot < HidPads.FirstSlot && (g < 0 || g == slot); }

        // Codes of the left and right sticks, which are two controllers for a pair of Joy-Con. See DeviceTree.CodeOf.
        public virtual string[] UnitsOf(PadInfo pad, string told)
        {
            if (!pad.UsesSlot) return sony.UnitsOf(pad.Slot);
            var one = DeviceTree.CodeOf(pad.Vid, pad.Pid, told);
            return new[] { one, one };
        }

        // Two Joy-Con for two players.
        public virtual bool Apart { set { sony.Apart = value; } }

        // Light bar of a PS4 or PS5 controller. Null leaves it as it is.
        public virtual void SetLight(int slot, Color? color) { if (slot >= HidPads.FirstSlot) sony.SetLight(slot, color); }

        // The controllers read with a layout: their buttons that a usual one doesn't have, and what they send before any layout.
        public event Action<int, ICollection<string>> Touched { add { sony.Touched += value; } remove { sony.Touched -= value; } }
        public virtual RawState RawOf(int slot) { return sony.RawOf(slot); }
        public virtual PadParts PartsOf(int slot) { return sony.PartsOf(slot); }
        public virtual string LayoutOf(int slot) { return sony.LayoutOf(slot); }
        public virtual void Learn(Dictionary<string, string> layouts) { PadLayouts.Taught = new Dictionary<string, string>(layouts); sony.Learn(); }

        public virtual List<PadInfo> List() { return XInput.List().Concat(sony.List()).Concat(Phones.List()).ToList(); }
        public virtual bool TryRead(int slot, out Pad pad) { return slot < HidPads.FirstSlot ? XInput.TryRead(slot, out pad) : slot >= Phones.FirstSlot ? Phones.TryRead(slot, out pad) : sony.TryRead(slot, out pad); }
        // The messages of a controller that the tool reads by itself, null for the others.
        public virtual Beat BeatOf(int slot) { return slot < HidPads.FirstSlot ? null : slot >= Phones.FirstSlot ? Phones.BeatOf(slot) : sony.BeatOf(slot); }
        // Gyroscope and touchpad, as a PS4 controller sends them.
        public virtual byte[] Motion(int slot) { return HasGyro(slot) ? Direct.Block() ?? FromMouse.Block() : slot < HidPads.FirstSlot ? null : slot >= Phones.FirstSlot ? Phones.Motion(slot) : sony.Motion(slot); }
        // The gyroscope of the GameSir controllers: read from the controller, or sent as a mouse.
        public DirectGyro Direct = new DirectGyro();
        public readonly MouseGyro FromMouse = new MouseGyro();
        // The controller already corrects its mistakes at rest before it moves a mouse.
        public bool Corrected(int slot) { return HasGyro(slot) && !Direct.Live; }
        public bool MovesPointer(int slot) { return Corrected(slot) && FromMouse.MovesPointer; }
        public virtual void Rumble(int slot, byte large, byte small) { if (slot < HidPads.FirstSlot) XInput.Rumble(slot, large, small); else if (slot >= Phones.FirstSlot) Phones.Rumble(slot, large, small); else sony.Shake(slot, large, small); }
        // Resistance of the triggers of a PS5 controller.
        public virtual void Feel(int slot, TriggerSettings left, TriggerSettings right) { if (slot >= HidPads.FirstSlot) sony.Feel(slot, left, right); }
        // The same, asked by a game that sees a PS5 controller. The choice of the user comes first.
        public virtual void Resist(int slot, byte[] left, byte[] right) { if (slot >= HidPads.FirstSlot) sony.Resist(slot, left, right); }
        // Only over Bluetooth, or for a phone.
        public virtual bool TurnOff(int slot)
        {
            if (slot >= Phones.FirstSlot) return Phones.TurnOff(slot);
            if (slot >= HidPads.FirstSlot) return sony.TurnOff(slot);
            var pad = XInput.List().FirstOrDefault(p => p.Slot == slot);
            return pad != null && pad.CanLeave && BluetoothRadio.Disconnect(DeviceTree.Radio(pad.Unit));
        }
        // Time since the last press or movement, for the controllers that can be turned off.
        public virtual int RestingMs(int slot) { return slot < HidPads.FirstSlot || slot >= Phones.FirstSlot ? 0 : sony.RestingMs(slot); }
        public void Dispose() { Phones.Dispose(); Direct.Dispose(); sony.Dispose(); }
        protected virtual bool HasRealXbox360() { return DeviceTree.Known(@"USB\VID_045E&PID_028E", true).Any(id => !DeviceTree.IsVirtual(id)); }

        public PadInfo Find() { return Choose(List()); }

        public List<PadInfo> Real(IEnumerable<PadInfo> from)
        {
            var list = from.Where(p => !IsOwn(p.Slot) && p.Made != true).ToList();
            if (list.Any(p => p.MayBeVirtual && !p.Made.HasValue) && !HasRealXbox360()) list.RemoveAll(p => p.MayBeVirtual && !p.Made.HasValue);
            return list;
        }

        // GameSir first, then the others, in the order of their slots.
        public static IEnumerable<PadInfo> Sort(IEnumerable<PadInfo> from) { return from.OrderBy(p => p.IsGameSir ? 0 : p.MayBeVirtual ? 3 : p.IsGeneric ? 2 : 1).ThenBy(p => p.Slot); }

        public PadInfo Choose(IEnumerable<PadInfo> from, object who = null) { return Sort(Real(from).Where(p => !IsTaken(p.Slot, who))).FirstOrDefault(); }
    }

    static class DeviceTree
    {
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Locate_DevNodeW(out uint node, string id, uint flags);
        [DllImport("cfgmgr32.dll")] static extern int CM_Get_Parent(out uint parent, uint node, uint flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_IDW(uint node, char[] buffer, int length, uint flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_ID_List_SizeW(out int length, string filter, uint flags);
        [StructLayout(LayoutKind.Sequential)] struct PropertyKey { public Guid Kind; public uint Id; }
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_DevNode_PropertyW(uint node, ref PropertyKey key, out uint type, [Out] char[] text, ref int bytes, uint flags);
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

        // The same, also for a device that is no longer there: Windows remembers where it was.
        public static string LastParent(string id)
        {
            uint node, type;
            var key = new PropertyKey { Kind = new Guid("4340A6C5-93FA-4706-972C-7B648008A5A7"), Id = 8 };
            var text = new char[256];
            int bytes = text.Length * 2;
            if (CM_Locate_DevNodeW(out node, id, 1) != 0 || CM_Get_DevNode_PropertyW(node, ref key, out type, text, ref bytes, 0) != 0) return null;
            return new string(text).TrimEnd('\0');
        }

        // The highest device of the same maker: all the sides of one controller share it.
        public static string Unit(string id)
        {
            int vid, pid, v, p;
            if (!TryId(id, out vid, out pid)) return id;
            for (var up = Parent(id); up != null && TryId(up, out v, out p) && (v == vid || vid == Models.Microsoft && pid == Models.AnyXboxOne); up = Parent(up)) { id = up; vid = v; pid = p; }
            return id;
        }

        static readonly Regex Address = new Regex(@"^BTHENUM\\.*&([0-9A-F]{12})_C[0-9A-F]{8}$|^BTHLEDEVICE\\[^\\]*_([0-9A-F]{12})\\", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // The number that a device gives as its own. Windows makes one up from its place, with "&" in it, when there is none.
        internal static string OwnNumber(string id)
        {
            if (id == null) return "";
            var m = Address.Match(id);
            if (m.Success) return (m.Groups[1].Value + m.Groups[2].Value).ToUpperInvariant();
            var last = id.Substring(id.LastIndexOf('\\') + 1);
            return !id.StartsWith(@"USB\", StringComparison.OrdinalIgnoreCase) || last.Contains('&') || last.Length < 6 ? "" : last;
        }

        // Its address when it uses the older kind of Bluetooth, or 0.
        internal static long Radio(string id)
        {
            var m = Address.Match(id ?? "");
            return m.Success && m.Groups[1].Success ? Convert.ToInt64(m.Groups[1].Value, 16) : 0;
        }

        // Enough to know it again, without writing its address down.
        internal static string Code(string number)
        {
            if (string.IsNullOrEmpty(number)) return "";
            using (var hash = System.Security.Cryptography.SHA256.Create()) return BitConverter.ToString(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes("stick " + number)), 0, 4).Replace("-", "").ToLowerInvariant();
        }

        // The controllers of this product that are plugged in or connected over Bluetooth.
        static List<string> Present(int vid, int pid)
        {
            int v, p;
            var usb = Known(@"USB\VID_" + vid.ToString("X4") + "&PID_" + pid.ToString("X4"), true);
            return usb.Count > 0 ? usb : Known("BTHLEDEVICE", true).Where(d => TryId(d, out v, out p) && v == vid && p == pid).GroupBy(OwnNumber).Select(g => g.First()).ToList();
        }

        // "told" is the device that raw input found for this controller, when there are two alike. Null while nobody knows which one it is.
        public static string CodeOf(int vid, int pid, string told)
        {
            var all = Present(vid, pid);
            if (all.Count > 1 && told == null) return all.All(d => OwnNumber(d).Length == 0) ? "" : null;
            return Code(OwnNumber(all.Count > 1 ? told : all.FirstOrDefault()));
        }

        // A device made by a program hangs straight from the root. A real one goes through the USB controller of the PC first.
        public static bool IsVirtual(string id) { return Origin(id) == true; }
        // Not the opposite: a device that has just appeared may not be placed yet.
        public static bool IsReal(string id) { return Origin(id) == false; }

        static bool? Origin(string id)
        {
            for (int depth = 0; id != null && depth < 20; depth++, id = Parent(id))
            {
                if (id.StartsWith(@"ROOT\", StringComparison.OrdinalIgnoreCase)) return true;
                if (id.StartsWith(@"PCI\", StringComparison.OrdinalIgnoreCase) || id.StartsWith("ACPI", StringComparison.OrdinalIgnoreCase)) return false;
            }
            return null;
        }

        // The controller that Windows shows as "any Xbox One controller", when there is only one. Vendor and product, or 0.
        public static int BehindXboxOne()
        {
            var nodes = Enumerable.Range(0, 8).SelectMany(n => Known(@"HID\VID_045E&PID_02FF&IG_" + n.ToString("00"), true));
            return Only(nodes.Where(n => !IsVirtual(n)).Select(n => Above(n, Parent)));
        }

        // Windows can put one more device with the shared ID between the gamepad and the controller.
        internal static string Above(string id, Func<string, string> parent)
        {
            int v, p;
            do id = parent(id);
            while (id != null && TryId(id, out v, out p) && v == Models.Microsoft && p == Models.AnyXboxOne);
            return id;
        }

        internal static int Only(IEnumerable<string> devices)
        {
            int v, p;
            var ids = devices.Select(d => TryId(d, out v, out p) ? v << 16 | p : 0).Distinct().ToList();
            return ids.Count == 1 ? ids[0] : 0;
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
