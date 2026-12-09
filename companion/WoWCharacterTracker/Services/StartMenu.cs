using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace WoWCharacterTracker.Services;

// A shortcut in the current user's Start menu (no admin needed), so Windows search finds the app.
// There's no installer, so the app adds it itself on start and points it at wherever the exe is now.
static class StartMenu
{
    public static string ShortcutPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Programs), "WoW Character Tracker.lnk");

    public static void Apply()
    {
        // Tests and development builds (a folder of dlls) never get one.
        if (ConfigStore.IsTest || !Updater.CanInstall || Environment.ProcessPath is not { } exe) return;
        try
        {
            // The shell's own ShellLink object writes .lnk files (no `dynamic`, so the exe doesn't need Microsoft.CSharp).
            var link = (IShellLinkW)new ShellLink();
            var file = (IPersistFile)link;
            if (File.Exists(ShortcutPath))
            {
                file.Load(ShortcutPath, 0);
                var target = new char[1024];
                link.GetPath(target, target.Length, IntPtr.Zero, 0);
                if (string.Equals(new string(target).TrimEnd('\0'), exe, StringComparison.OrdinalIgnoreCase)) return;
            }
            link.SetPath(exe);
            link.SetWorkingDirectory(Path.GetDirectoryName(exe) ?? "");
            link.SetIconLocation(exe, 0);
            link.SetDescription("Posts your WoW moments to Discord");
            file.Save(ShortcutPath, true);
        }
        catch (Exception ex)
        {
            Log.Warn("Couldn't add the app to the Start menu: " + ex.Message);
        }
    }

    // An update keeps the exe's path, so Windows keeps showing the icon it cached for it (taskbar,
    // Start menu) until it's told the icon changed. Called after an update (--updated).
    public static void RefreshIcon()
    {
        if (ConfigStore.IsTest || Environment.ProcessPath is not { } exe) return;
        SHChangeNotify(SHCNE_UPDATEITEM, SHCNF_PATHW, exe, IntPtr.Zero);
        if (File.Exists(ShortcutPath)) SHChangeNotify(SHCNE_UPDATEITEM, SHCNF_PATHW, ShortcutPath, IntPtr.Zero);
        SHChangeNotify(SHCNE_ASSOCCHANGED, 0, null, IntPtr.Zero);
    }

    const int SHCNE_UPDATEITEM = 0x2000, SHCNE_ASSOCCHANGED = 0x08000000;
    const uint SHCNF_PATHW = 0x0005;

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    class ShellLink { }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPArray)] char[] file, int maxPath, IntPtr findData, uint flags);
        void GetIDList(out IntPtr idList);
        void SetIDList(IntPtr idList);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPArray)] char[] name, int maxName);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPArray)] char[] dir, int maxPath);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPArray)] char[] args, int maxPath);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
        void GetHotkey(out short hotkey);
        void SetHotkey(short hotkey);
        void GetShowCmd(out int showCmd);
        void SetShowCmd(int showCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPArray)] char[] iconPath, int maxPath, out int icon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string iconPath, int icon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string relPath, uint reserved);
        void Resolve(IntPtr hwnd, uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }

    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern void SHChangeNotify(int eventId, uint flags, string? item1, IntPtr item2);
}
