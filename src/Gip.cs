using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Threading;
using Windows.Gaming.Input;
using Windows.Gaming.Input.Custom;

namespace MoreBetter
{
    [ComImport, Guid("06E58977-7684-4DC5-BAD1-CDA52A4AA06D"), InterfaceType(ComInterfaceType.InterfaceIsIInspectable)]
    interface IAggregation { void SetOuter(IntPtr outer); }

    // The channel that GameSir Nexus uses to talk to the controller, reached through Windows.Gaming.Input.
    // Only two messages are ever sent. Both mean "I am listening" and change nothing in the controller.
    sealed class GipChannel : ICustomGameControllerFactory
    {
        static readonly Guid Vendor = new Guid("082E402C-07DF-45E1-A5AB-A3127AF197B5");
        static readonly byte[] Hello = { 0xF2 }, StillHere = { 0xF2, 0 };
        const byte Ask = 0x0F, Answer = 0x10;

        public event Action<byte[]> Received;
        readonly List<Sink> sinks = new List<Sink>();
        readonly List<object> held = new List<object>(); // Windows only keeps a weak hold on them

        public GipChannel() { GameControllerFactoryManager.RegisterCustomFactoryForGipInterface(this, Vendor); }

        public object CreateGameController(IGameControllerProvider provider)
        {
            var gip = provider as GipGameControllerProvider;
            if (gip == null || provider.HardwareVendorId != Models.GameSir) return null;
            var sink = new Sink(this, gip);
            var shell = new Shell(sink);
            lock (sinks) { sinks.Add(sink); held.Add(shell); }
            return shell;
        }

        public void OnGameControllerAdded(IGameController controller) { }
        public void OnGameControllerRemoved(IGameController controller) { }

        // To be called a few times per second, otherwise the controller goes back to its usual mode.
        public void Beat()
        {
            List<Sink> now;
            lock (sinks)
            {
                for (int i = sinks.Count - 1; i >= 0; i--) if (!sinks[i].Connected) { sinks.RemoveAt(i); held.RemoveAt(i); }
                now = sinks.ToList();
            }
            foreach (var s in now) s.Beat();
        }

        sealed class Sink : IGipGameControllerInputSink
        {
            readonly GipChannel channel;
            readonly GipGameControllerProvider provider;
            bool greeted;

            public Sink(GipChannel channel, GipGameControllerProvider provider) { this.channel = channel; this.provider = provider; }

            public bool Connected { get { try { return provider.IsConnected; } catch (Exception) { return false; } } }

            public void Beat()
            {
                // The controller can leave at any moment, and Windows then answers with any kind of error.
                try { provider.SendMessage(GipMessageClass.Command, Ask, greeted ? StillHere : Hello); greeted = true; }
                catch (Exception) { }
            }

            public void OnMessageReceived(ulong time, GipMessageClass kind, byte id, byte number, byte[] data)
            {
                var h = channel.Received;
                if (h != null && id == Answer && Telemetry.Is(data)) h((byte[])data.Clone());
            }

            public void OnInputResumed(ulong time) { greeted = false; }
            public void OnInputSuspended(ulong time) { }
            public void OnKeyReceived(ulong time, byte key, bool down) { }
        }

        // Windows wants an object that can be wrapped by its own.
        sealed class Shell : IAggregation, ICustomQueryInterface
        {
            static readonly Guid[] Mine = { typeof(IAggregation).GUID, new Guid("00000000-0000-0000-C000-000000000046"), new Guid("AF86E2E0-B12D-4C6A-9C5A-D7AA65101E90") };
            readonly Sink sink;
            IntPtr inner;

            public Shell(Sink sink) { this.sink = sink; }
            public void SetOuter(IntPtr outer) { inner = Marshal.CreateAggregatedObject(outer, sink); }

            public CustomQueryInterfaceResult GetInterface(ref Guid iid, out IntPtr found)
            {
                found = IntPtr.Zero;
                if (inner == IntPtr.Zero || Mine.Contains(iid)) return CustomQueryInterfaceResult.NotHandled;
                return Marshal.QueryInterface(inner, ref iid, out found) == 0 ? CustomQueryInterfaceResult.Handled : CustomQueryInterfaceResult.NotHandled;
            }
        }
    }

    // Windows only gives these messages to the program in front, or to a service of the system.
    // This one reads the movements for the tool while you play. It takes no orders, and stops when the tool is closed.
    sealed class GyroService : ServiceBase
    {
        public const string Id = "DS4WindowsMoreBetterGyro", Argument = "--gyro-service", PipeName = "DS4WindowsMoreBetter-gyro";
        const int AloneMs = 10000, BeatMs = 250, QuietMs = 500, Waiting = 64;

        readonly ManualResetEvent stop = new ManualResetEvent(false);
        Thread work;

        public GyroService() { ServiceName = Id; AutoLog = false; }

        public static int Run()
        {
            Run(new GyroService());
            Environment.Exit(0); // Windows.Gaming.Input keeps threads
            return 0;
        }

        protected override void OnStart(string[] args) { Begin(); }

        internal void Begin()
        {
            work = new Thread(() => { try { Serve(); } finally { if (!stop.WaitOne(0)) Stop(); } }) { IsBackground = true, Name = "gyroscope" };
            work.SetApartmentState(ApartmentState.MTA);
            work.Start();
        }

        protected override void OnStop()
        {
            stop.Set();
            if (Thread.CurrentThread != work) work.Join(2000);
        }

        // Anyone at this PC can read it, nobody can write to it.
        static NamedPipeServerStream Open()
        {
            var rights = new PipeSecurity();
            Action<WellKnownSidType, PipeAccessRights, AccessControlType> add = (who, what, how) => rights.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(who, null), what, how));
            add(WellKnownSidType.NetworkSid, PipeAccessRights.FullControl, AccessControlType.Deny);
            add(WellKnownSidType.LocalSystemSid, PipeAccessRights.FullControl, AccessControlType.Allow);
            add(WellKnownSidType.InteractiveSid, PipeAccessRights.Read, AccessControlType.Allow);
            return new NamedPipeServerStream(PipeName, PipeDirection.Out, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, Telemetry.Length * Waiting, rights);
        }

        void Serve()
        {
            var frames = new BlockingCollection<byte[]>(Waiting);
            GipChannel channel = null;
            using (var pipe = Open())
                while (true)
                {
                    var call = pipe.BeginWaitForConnection(null, null);
                    if (WaitHandle.WaitAny(new[] { stop, call.AsyncWaitHandle }, AloneMs) != 1) return;
                    try
                    {
                        pipe.EndWaitForConnection(call);
                        if (channel == null) { channel = new GipChannel(); channel.Received += f => frames.TryAdd(f); }
                        Feed(pipe, channel, frames);
                    }
                    catch (IOException) { } // the tool was closed
                    if (stop.WaitOne(0)) return;
                    try { pipe.Disconnect(); }
                    catch (InvalidOperationException) { return; } // the tool will start it again
                }
        }

        void Feed(Stream pipe, GipChannel channel, BlockingCollection<byte[]> frames)
        {
            var clock = Stopwatch.StartNew();
            long beat = 0, said = 0;
            byte[] frame;
            while (frames.TryTake(out frame)) { }
            while (!stop.WaitOne(0))
            {
                if (clock.ElapsedMilliseconds >= beat) { beat = clock.ElapsedMilliseconds + BeatMs; channel.Beat(); }
                if (!frames.TryTake(out frame, 50))
                {
                    if (clock.ElapsedMilliseconds < said + QuietMs) continue;
                    frame = new byte[Telemetry.Length]; // nothing to tell, but still there
                }
                pipe.Write(frame, 0, frame.Length);
                said = clock.ElapsedMilliseconds;
            }
        }
    }

    // Adding and removing the service takes an administrator: this program is started again for that alone.
    static class GyroSetup
    {
        public const string Add = "--add-gyro", Remove = "--remove-gyro";
        const int StopMs = 8000, Missing = 1060, NotAdministrator = 740;
        // Everyone at this PC may see and start it. Only administrators and Windows can stop, change or remove it.
        const string Rights = "D:(A;;CCLCSWRPWPDTLOCRRC;;;SY)(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)(A;;CCLCSWRPLOCRRC;;;IU)";

        // Only administrators can write there, so nobody else can change what the service runs.
        static string Folder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "DS4 Windows More Better"); } }
        public static string Exe { get { return Path.Combine(Folder, "gyro-service.exe"); } }

        public static bool Installed
        {
            get { using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + GyroService.Id)) return k != null; }
        }

        internal static bool IsAdministrator { get { using (var me = WindowsIdentity.GetCurrent()) return new WindowsPrincipal(me).IsInRole(WindowsBuiltInRole.Administrator); } }

        // Returns 0 or a Windows error.
        internal static int Run(bool add)
        {
            if (!IsAdministrator) return NotAdministrator;
            try
            {
                int error = Clear();
                if (error != 0 || !add) return error;
                Directory.CreateDirectory(Folder);
                File.Copy(System.Windows.Forms.Application.ExecutablePath, Exe, true);
                error = Control("create " + GyroService.Id + " type= own start= demand obj= LocalSystem binPath= \"\\\"" + Exe + "\\\" " + GyroService.Argument + "\" DisplayName= \"DS4 Windows More Better (gyroscope)\"");
                if (error == 0) error = Control("sdset " + GyroService.Id + " " + Rights);
                if (error == 0) Control("description " + GyroService.Id + " \"Reads the movements of a GameSir controller for DS4 Windows More Better. Only runs while the tool asks for them.\"");
                if (error != 0) Clear();
                return error;
            }
            catch (IOException e) { return Code(e); }
            catch (UnauthorizedAccessException e) { return Code(e); }
        }

        internal static int Code(Exception e) { int code = Marshal.GetHRForException(e) & 0xFFFF; return code == 0 ? 1 : code; }

        static int Clear()
        {
            if (Installed)
            {
                using (var s = new ServiceController(GyroService.Id))
                    try { if (s.Status != ServiceControllerStatus.Stopped) { s.Stop(); s.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromMilliseconds(StopMs)); } }
                    catch (InvalidOperationException) { } // already stopping by itself
                    catch (System.ServiceProcess.TimeoutException) { }
                int error = Control("delete " + GyroService.Id);
                if (error != 0 && error != Missing) return error;
            }
            for (int i = 0; File.Exists(Exe); i++)
                try { File.Delete(Exe); }
                catch (Exception e) { if (i == 20 || !(e is IOException || e is UnauthorizedAccessException)) throw; Thread.Sleep(200); } // its process may still be closing
            if (Directory.Exists(Folder) && !Directory.EnumerateFileSystemEntries(Folder).Any()) Directory.Delete(Folder);
            return 0;
        }

        internal static int Control(string args)
        {
            var sc = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "sc.exe"), args) { UseShellExecute = false, CreateNoWindow = true };
            using (var p = Process.Start(sc)) { p.WaitForExit(); return p.ExitCode; }
        }
    }
}
