using System.Security.Principal;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace WindowsTrials;

/// <summary>How SYSTEM can give a local administrator a limited token.</summary>
internal static unsafe class TrialS4a
{
    private const string Administrators = "S-1-5-32-544";

    public static void Run()
    {
        object? lua = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "EnableLUA", null);
        Log.Line($"[S4a] EnableLUA on this machine: {lua ?? "(not set)"}");
        Tokens.Enable("SeAssignPrimaryTokenPrivilege");
        Tokens.Enable("SeIncreaseQuotaPrivilege");
        using TestAccount account = TestAccount.Create(administrator: true);
        string user = account.Sid.Value;

        foreach (int logonType in (int[])[Native.LogonNetworkCleartext, Native.LogonInteractive])
        {
            Log.Line($"[S4a] linked token of a password logon type={logonType}");
            using SafeAccessTokenHandle? password = account.Logon(logonType, out int error);
            if (password is null)
            {
                Log.Line($"  LogonUserW: {Log.Error(error)}");
                continue;
            }

            Tokens.Describe($"password type={logonType}", password);
            LinkedToken(password);
        }

        using SafeAccessTokenHandle? s4u = S4u.Logon(account.Name, Environment.MachineName, S4u.Msv1Package, Native.LogonNetwork, trusted: true);
        if (s4u is null)
        {
            return;
        }

        Log.Line("[S4a] linked token of the S4U token");
        LinkedToken(s4u);
        using SafeAccessTokenHandle? full = Tokens.ToPrimary(s4u);
        if (full is null)
        {
            return;
        }

        Tokens.WithProfile(full, account.Name, () =>
        {
            Log.Line("[S4a] case: full S4U token (control)");
            Launch(full);

            Shaped("CreateRestrictedToken LUA_TOKEN", TokenShaping.Restrict(full, TokenShaping.LuaToken, [], []), user);
            Shaped("CreateRestrictedToken deny Administrators", TokenShaping.Restrict(full, 0, [Administrators], []), user);
            Shaped("CreateRestrictedToken deny Administrators + DISABLE_MAX_PRIVILEGE",
                TokenShaping.Restrict(full, TokenShaping.DisableMaxPrivilege, [Administrators], []), user);
            Shaped("CreateRestrictedToken LUA_TOKEN + DISABLE_MAX_PRIVILEGE",
                TokenShaping.Restrict(full, TokenShaping.LuaToken | TokenShaping.DisableMaxPrivilege, [], []), user);

            Log.Line("[S4a] Safer normal-user level");
            // SAFER_SCOPEID_MACHINE, SAFER_LEVELID_NORMALUSER, SAFER_LEVEL_OPEN.
            if (Log.Check("SaferCreateLevel", Native.SaferCreateLevel(1, 0x20000, 1, out nint level, 0)))
            {
                bool computed = Native.SaferComputeTokenFromLevel(level, full, out SafeAccessTokenHandle safer, 0, 0);
                if (Log.Check("SaferComputeTokenFromLevel", computed))
                {
                    Shaped("Safer normal user", safer, user);
                }

                Native.SaferCloseLevel(level);
            }
        });
    }

    private static void Shaped(string label, SafeAccessTokenHandle? token, string user)
    {
        if (token is null)
        {
            return;
        }

        using (token)
        {
            Log.Line($"[S4a] case: {label}, medium integrity");
            TokenShaping.SetIntegrity(token, TokenShaping.MediumIntegrity);
            TokenShaping.SetOwnerAndDefaultDacl(token, user, $"D:(A;;GA;;;SY)(A;;GA;;;{user})");
            Tokens.Describe(label, token);
            Launch(token);
        }
    }

    private static void Launch(SafeAccessTokenHandle token)
    {
        using ChildProcess? child = ChildProcess.Start(token, "admintest");
        child?.Finish();
    }

    private static void LinkedToken(SafeAccessTokenHandle token)
    {
        nint linked;
        // TokenLinkedToken.
        if (!Log.Check("GetTokenInformation TokenLinkedToken", Native.GetTokenInformation(token, 19, &linked, (uint)sizeof(nint), out _)))
        {
            return;
        }

        using SafeAccessTokenHandle other = new(linked);
        Tokens.Describe("linked", other);
    }
}
