using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace WindowsTrials;

/// <summary>
/// CreateProcessAsUserW for a password token and an S4U token: privileges, window station and desktop variants,
/// with and without the profile loaded.
/// </summary>
internal static unsafe class TrialS4
{
    private const uint ReadControlWriteDac = 0x00060000;

    public static void Run()
    {
        using TestAccount account = TestAccount.Create();
        using SafeAccessTokenHandle? password = account.Logon(Native.LogonNetworkCleartext, out int error);
        if (password is null)
        {
            Log.Line($"  LogonUserW: {Log.Error(error)}");
        }

        using SafeAccessTokenHandle? s4u = S4u.Logon(account.Name, Environment.MachineName, S4u.Msv1Package, Native.LogonNetwork, trusted: true);
        using SafeAccessTokenHandle? passwordPrimary = password is null ? null : Tokens.ToPrimary(password);
        using SafeAccessTokenHandle? s4uPrimary = s4u is null ? null : Tokens.ToPrimary(s4u);

        if (passwordPrimary is not null)
        {
            Log.Line("[S4] case: before enabling any privilege (password token)");
            Launch(passwordPrimary, null, ChildProcess.NoWindow);
        }

        Tokens.Enable("SeAssignPrimaryTokenPrivilege");
        Tokens.Enable("SeIncreaseQuotaPrivilege");
        Variants("password", passwordPrimary, account, granted: false);
        Variants("S4U", s4uPrimary, account, granted: false);

        Log.Line("[S4] granting the account access to winsta0 and its default desktop");
        Log.Step("grant", () => Grant(account.Sid));
        Variants("password", passwordPrimary, account, granted: true);
        Variants("S4U", s4uPrimary, account, granted: true);
    }

    private static void Variants(string kind, SafeAccessTokenHandle? token, TestAccount account, bool granted)
    {
        if (token is null)
        {
            return;
        }

        foreach (string? desktop in (string?[])[null, @"winsta0\default"])
        {
            foreach (uint flags in (uint[])[ChildProcess.NoWindow, ChildProcess.Detached])
            {
                Log.Line($"[S4] case: {kind} token, desktop={desktop ?? "(inherited)"} flags=0x{flags:X} granted={granted}");
                Launch(token, desktop, flags);
            }
        }

        Log.Line($"[S4] case: {kind} token with the profile loaded, granted={granted}");
        Tokens.WithProfile(token, account.Name, () =>
        {
            foreach (string? desktop in (string?[])[null, @"winsta0\default"])
            {
                Log.Line($"[S4] profile loaded, desktop={desktop ?? "(inherited)"}");
                Launch(token, desktop, ChildProcess.NoWindow);
            }
        });
    }

    private static void Launch(SafeAccessTokenHandle token, string? desktop, uint flags)
    {
        using ChildProcess? child = ChildProcess.Start(token, "identity", new ChildOptions { Desktop = desktop, Flags = flags });
        child?.Finish();
    }

    private static void Grant(SecurityIdentifier sid)
    {
        nint station = Native.OpenWindowStationW("winsta0", false, ReadControlWriteDac);
        if (station == 0)
        {
            Log.Line($"  OpenWindowStationW: {Log.LastError()}");
            return;
        }

        AddAccess(station, sid, "winsta0");
        nint previous = Native.GetProcessWindowStation();
        if (!Log.Check("SetProcessWindowStation(winsta0)", Native.SetProcessWindowStation(station)))
        {
            return;
        }

        nint desktop = Native.OpenDesktopW("default", 0, false, ReadControlWriteDac);
        if (desktop == 0)
        {
            Log.Line($"  OpenDesktopW: {Log.LastError()}");
        }
        else
        {
            AddAccess(desktop, sid, "default desktop");
        }

        Native.SetProcessWindowStation(previous);
    }

    private static void AddAccess(nint handle, SecurityIdentifier sid, string name)
    {
        uint information = 4; // DACL_SECURITY_INFORMATION
        Native.GetUserObjectSecurity(handle, &information, null, 0, out uint needed);
        byte[] current = new byte[needed];
        fixed (byte* pointer = current)
        {
            if (!Log.Check($"GetUserObjectSecurity {name}", Native.GetUserObjectSecurity(handle, &information, pointer, needed, out _)))
            {
                return;
            }
        }

        RawSecurityDescriptor descriptor = new(current, 0);
        RawAcl acl = descriptor.DiscretionaryAcl ?? new RawAcl(2, 1);
        // Generic all: enough for the trial; the product would grant the specific rights only.
        acl.InsertAce(acl.Count, new CommonAce(AceFlags.None, AceQualifier.AccessAllowed, 0x10000000, sid, false, null));
        descriptor.DiscretionaryAcl = acl;
        byte[] updated = new byte[descriptor.BinaryLength];
        descriptor.GetBinaryForm(updated, 0);
        fixed (byte* pointer = updated)
        {
            Log.Check($"SetUserObjectSecurity {name}", Native.SetUserObjectSecurity(handle, &information, pointer));
        }
    }
}
