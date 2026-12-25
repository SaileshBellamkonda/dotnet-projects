using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace WindowsTrials;

/// <summary>
/// The smallest access on winsta0 and its default desktop with which a child started on winsta0\default comes up.
/// Each right is taken away in turn and stays away when the child still starts.
/// </summary>
internal static class TrialS4b
{
    // WINSTA_ALL_ACCESS and DESKTOP rights, plus READ_CONTROL.
    private const uint AllStation = 0x0002037F;
    private const uint AllDesktop = 0x000201FF;

    public static void Run()
    {
        Tokens.Enable("SeAssignPrimaryTokenPrivilege");
        Tokens.Enable("SeIncreaseQuotaPrivilege");
        using TestAccount account = TestAccount.Create();
        using SafeAccessTokenHandle? s4u = S4u.Logon(account.Name, Environment.MachineName, S4u.Msv1Package, Native.LogonNetwork, trusted: true);
        using SafeAccessTokenHandle? token = s4u is null ? null : Tokens.ToPrimary(s4u);
        if (token is null)
        {
            return;
        }

        using Desktop? desktop = Desktop.Open();
        if (desktop is null)
        {
            return;
        }

        SecurityIdentifier sid = account.Sid;
        bool Starts(uint station, uint desk)
        {
            desktop.Grant(sid, station, desk);
            using ChildProcess? child = ChildProcess.Start(token, "identity",
                new ChildOptions { Desktop = @"winsta0\default", Flags = ChildProcess.Detached });
            uint code = child?.Finish(print: false) ?? uint.MaxValue;
            Log.Line($"  station=0x{station:X} desktop=0x{desk:X}: exit 0x{code:X8}");
            return code == 0;
        }

        Log.Line("[S4b] baseline and one side only");
        Starts(0, 0);
        Starts(AllStation, 0);
        Starts(0, AllDesktop);
        if (!Starts(AllStation, AllDesktop))
        {
            Log.Line("  full grant does not start; no minimum to find");
            return;
        }

        uint stationMask = AllStation;
        uint desktopMask = AllDesktop;
        Log.Line("[S4b] removing window station rights");
        for (uint bit = 1; bit <= 0x20000; bit <<= 1)
        {
            if ((stationMask & bit) != 0 && Starts(stationMask & ~bit, desktopMask))
            {
                stationMask &= ~bit;
            }
        }

        Log.Line("[S4b] removing desktop rights");
        for (uint bit = 1; bit <= 0x20000; bit <<= 1)
        {
            if ((desktopMask & bit) != 0 && Starts(stationMask, desktopMask & ~bit))
            {
                desktopMask &= ~bit;
            }
        }

        Log.Line($"[S4b] smallest grant: station=0x{stationMask:X} desktop=0x{desktopMask:X}");
        desktop.Grant(sid, stationMask, desktopMask);
        foreach (string command in (string[])
            ["cmd.exe /c ver", "powershell.exe -NoProfile -NonInteractive -Command \"'ps-ok'\"", "whoami.exe"])
        {
            Log.Line($"[S4b] with the smallest grant: {command}");
            using ChildProcess? child = ChildProcess.Start(token, "",
                new ChildOptions { Desktop = @"winsta0\default", CommandLine = command });
            child?.Finish();
        }
    }
}
