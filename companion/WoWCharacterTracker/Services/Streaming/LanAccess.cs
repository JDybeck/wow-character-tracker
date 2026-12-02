using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Principal;

namespace WoWCharacterTracker.Services.Streaming;

// "Allow from LAN" for the stream overlay: a streaming PC with OBS reaching the overlay on the
// gaming PC. Windows (http.sys) only lets a normal user listen on every address after a URL
// reservation for that user, and its firewall blocks the port from other PCs. Both are made once,
// in one elevated netsh run, after the player clicks Allow on this PC and says yes to Windows.
// The firewall rule only lets in the local network (remoteip=localsubnet), on any network profile,
// since many home networks are set to Public.
static class LanAccess
{
    public const string RuleName = "WoW Character Tracker stream overlay";

    // The netsh commands, joined for one elevated cmd. The URL reservation goes last, so cmd's exit
    // code is its own: the one that fails when the address is already reserved (another app, another
    // Windows user). Public for the tests.
    public static string Commands(int port, string userSid) =>
        $"netsh advfirewall firewall delete rule name=\"{RuleName}\""
        + $" & netsh advfirewall firewall add rule name=\"{RuleName}\" dir=in action=allow protocol=TCP localport={port} remoteip=localsubnet profile=any"
        + $" & netsh http add urlacl url=http://+:{port}/ sddl=D:(A;;GX;;;{userSid})";

    // True when netsh made the reservation (the player said yes to Windows). The overlay then starts again.
    public static async Task<bool> AllowAsync(int port)
    {
        var sid = WindowsIdentity.GetCurrent().User?.Value;
        if (sid is null) return false;
        try
        {
            using var p = Process.Start(new ProcessStartInfo("cmd.exe", "/c " + Commands(port, sid))
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            });
            if (p is null) return false;
            await p.WaitForExitAsync();
            if (p.ExitCode == 0) return true;
            Log.Warn($"Allow from LAN: Windows couldn't reserve http://+:{port}/ for you (netsh error {p.ExitCode})."
                + " Another app or Windows user may have reserved it already: check netsh http show urlacl, or pick another port.");
            return false;
        }
        catch (Win32Exception ex)
        {
            // 1223: the player said no to Windows.
            Log.Warn(ex.NativeErrorCode == 1223
                ? "Allow from LAN: Windows wasn't allowed to make the change, so the overlay stays on this PC only."
                : $"Allow from LAN: couldn't ask Windows ({ex.Message}).");
            return false;
        }
    }

    // This PC's address on the local network, for the address OBS on another PC uses: the IPv4
    // address of a network adapter that's up and has a gateway (the one to the router). Null without one.
    public static string? LocalAddress()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up
                            && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
                .Select(n => n.GetIPProperties())
                .Where(p => p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))
                .SelectMany(p => p.UnicastAddresses)
                .Select(a => a.Address)
                .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a))
                ?.ToString();
        }
        catch (NetworkInformationException) { return null; }
    }
}
