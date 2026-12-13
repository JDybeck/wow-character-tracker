using System.Runtime.InteropServices;

namespace WoWCharacterTracker.Services;

// Windows' efficiency mode (the green leaf in Task Manager) while the app has nothing to do: no WoW
// client runs and the window isn't in use (in the tray, minimized, or behind another window).
// Windows then runs the app on its power-saving cores at low priority (EcoQoS + idle priority, the
// same pair Task Manager sets). It's turned off again the moment a game starts or the window is
// clicked, so posting, screenshots and the window's own work run at full speed.
static partial class EfficiencyMode
{
    static bool? applied; // what was last set (null: nothing yet)

    public static bool On => applied == true;

    // The rule, on its own for the tests.
    public static bool Wanted(bool gameRunning, bool windowInUse) => !gameRunning && !windowInUse;

    public static void Update(bool gameRunning, bool windowInUse) => Set(Wanted(gameRunning, windowInUse));

    static void Set(bool on)
    {
        if (applied == on) return;
        applied = on;
        if (!OperatingSystem.IsWindows()) return; // the tests also run on Linux
        try
        {
            var state = new PowerThrottlingState
            {
                Version = PowerThrottlingCurrentVersion,
                ControlMask = PowerThrottlingExecutionSpeed,
                StateMask = on ? PowerThrottlingExecutionSpeed : 0, // 0 with the bit in ControlMask: never throttle
            };
            if (!SetProcessInformation(CurrentProcess, ProcessPowerThrottling, ref state, (uint)Marshal.SizeOf<PowerThrottlingState>()))
                Log.Info("Efficiency mode: Windows said no (" + Marshal.GetLastPInvokeError() + ")");
            // Windows 10 before 1709 has no power throttling; the priority alone still helps there.
            SetPriorityClass(CurrentProcess, on ? IdlePriorityClass : NormalPriorityClass);
        }
        catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException)
        {
            // Too old a Windows for any of it: the app just runs as before.
        }
    }

    static readonly nint CurrentProcess = -1; // GetCurrentProcess()'s pseudo handle: nothing to open or close
    const int ProcessPowerThrottling = 4; // PROCESS_INFORMATION_CLASS.ProcessPowerThrottling
    const uint PowerThrottlingCurrentVersion = 1;
    const uint PowerThrottlingExecutionSpeed = 0x1;
    const uint IdlePriorityClass = 0x40;
    const uint NormalPriorityClass = 0x20;

    [StructLayout(LayoutKind.Sequential)]
    struct PowerThrottlingState
    {
        public uint Version;
        public uint ControlMask;
        public uint StateMask;
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetProcessInformation(nint process, int informationClass, ref PowerThrottlingState information, uint size);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetPriorityClass(nint process, uint priorityClass);
}
