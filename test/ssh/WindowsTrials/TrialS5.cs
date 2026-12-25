using Microsoft.Win32.SafeHandles;

namespace WindowsTrials;

/// <summary>A pseudo-console created inside the user's process, with and without window station access.</summary>
internal static class TrialS5
{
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

        Tokens.WithProfile(token, account.Name, () =>
        {
            Log.Line("[S5] case: inherited desktop, no grant");
            Launch(token, new ChildOptions());

            using Desktop? desktop = Desktop.Open();
            if (desktop is null)
            {
                return;
            }

            desktop.Grant(account.Sid, 0x0002037F, 0x000201FF);
            Log.Line(@"[S5] case: winsta0\default, full grant");
            Launch(token, new ChildOptions { Desktop = @"winsta0\default" });
        });
    }

    private static void Launch(SafeAccessTokenHandle token, ChildOptions options)
    {
        using ChildProcess? child = ChildProcess.Start(token, "pty", options);
        child?.Finish();
    }
}
