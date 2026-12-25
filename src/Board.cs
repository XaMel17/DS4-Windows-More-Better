using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Interop;

namespace MoreBetter
{
    // Text on the clipboard. Only one program at a time can touch it, so it is asked many times in a short while.
    static class Board
    {
        [DllImport("user32.dll")] static extern bool OpenClipboard(IntPtr owner);
        [DllImport("user32.dll")] static extern bool CloseClipboard();
        [DllImport("user32.dll")] static extern bool EmptyClipboard();
        [DllImport("user32.dll")] static extern bool IsClipboardFormatAvailable(uint format);
        [DllImport("user32.dll")] static extern IntPtr SetClipboardData(uint format, IntPtr data);
        [DllImport("user32.dll")] static extern IntPtr GetClipboardData(uint format);
        [DllImport("user32.dll")] static extern IntPtr GetOpenClipboardWindow();
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr window, out int process);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalAlloc(uint kind, UIntPtr size);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalFree(IntPtr data);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr data);
        [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr data);
        [DllImport("kernel32.dll")] static extern UIntPtr GlobalSize(IntPtr data);

        const uint UnicodeText = 13, Movable = 2;
        const int Tries = 100, EveryMs = 15;

        // False or null when another program holds it. The tests put their own in place.
        internal static Func<string, bool> TrySet = Set;
        internal static Func<string> TryGet = Get;
        internal static Func<string> Holder = HolderNow;

        public static async Task<bool> Put(string text)
        {
            for (int i = 0; i < Tries; i++) { if (TrySet(text)) return true; await Task.Delay(EveryMs); }
            return false;
        }

        // Null when it stays busy, empty when there is no text.
        public static async Task<string> Take()
        {
            for (int i = 0; i < Tries; i++) { var text = TryGet(); if (text != null) return text; await Task.Delay(EveryMs); }
            return null;
        }

        public static string Busy { get { var name = Holder(); return name.Length > 0 ? L.T("{0} is using the clipboard. Try again.", name) : L.T("The clipboard is busy. Try again."); } }

        static HwndSource Owner() { return new HwndSource(new HwndSourceParameters("clipboard") { ParentWindow = new IntPtr(-3), WindowStyle = 0 }); }

        internal static bool Set(string text)
        {
            using (var owner = Owner())
            {
                if (!OpenClipboard(owner.Handle)) return false;
                try
                {
                    if (!EmptyClipboard()) return false;
                    var bytes = Encoding.Unicode.GetBytes(text + "\0");
                    var data = GlobalAlloc(Movable, new UIntPtr((uint)bytes.Length));
                    if (data == IntPtr.Zero) return false;
                    Marshal.Copy(bytes, 0, GlobalLock(data), bytes.Length);
                    GlobalUnlock(data);
                    if (SetClipboardData(UnicodeText, data) != IntPtr.Zero) return true; // Windows frees it
                    GlobalFree(data);
                    return false;
                }
                finally { CloseClipboard(); }
            }
        }

        internal static string Get()
        {
            using (var owner = Owner())
            {
                if (!OpenClipboard(owner.Handle)) return null;
                try
                {
                    var data = IsClipboardFormatAvailable(UnicodeText) ? GetClipboardData(UnicodeText) : IntPtr.Zero;
                    var at = data == IntPtr.Zero ? IntPtr.Zero : GlobalLock(data);
                    if (at == IntPtr.Zero) return "";
                    try
                    {
                        var text = Marshal.PtrToStringUni(at, (int)(GlobalSize(data).ToUInt64() / 2));
                        int end = text.IndexOf('\0');
                        return end < 0 ? text : text.Substring(0, end);
                    }
                    finally { GlobalUnlock(data); }
                }
                finally { CloseClipboard(); }
            }
        }

        internal static string HolderNow()
        {
            int id;
            GetWindowThreadProcessId(GetOpenClipboardWindow(), out id);
            if (id == 0) return "";
            try { using (var p = Process.GetProcessById(id)) return p.ProcessName; }
            catch (ArgumentException) { return ""; } // gone since
        }
    }
}
