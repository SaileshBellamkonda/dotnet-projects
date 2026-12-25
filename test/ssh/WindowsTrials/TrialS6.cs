using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace WindowsTrials;

/// <summary>
/// Which user rights govern each logon type: each deny right is assigned to a job-made account alone, every logon
/// type is tried with a password and with S4U, and the right is removed again.
/// </summary>
internal static unsafe class TrialS6
{
    private const uint PolicyCreateAccount = 0x0010;
    private const uint PolicyLookupNames = 0x0800;

    public static void Run()
    {
        using TestAccount account = TestAccount.Create();
        Native.ObjectAttributes attributes = new() { Length = (uint)sizeof(Native.ObjectAttributes) };
        int status = Native.LsaOpenPolicy(null, &attributes, PolicyCreateAccount | PolicyLookupNames, out nint policy);
        if (status != 0)
        {
            Log.Line($"  LsaOpenPolicy: {Log.Error(Native.LsaNtStatusToWinError(status))}");
            return;
        }

        try
        {
            SecurityIdentifier sid = account.Sid;
            Log.Line("[S6] case: no right assigned (baseline)");
            Matrix(account);
            foreach (string right in (string[])
                ["SeDenyNetworkLogonRight", "SeDenyInteractiveLogonRight", "SeDenyBatchLogonRight", "SeDenyServiceLogonRight", "SeDenyRemoteInteractiveLogonRight"])
            {
                Log.Line($"[S6] case: {right}");
                if (!Change(policy, sid, right, add: true))
                {
                    continue;
                }

                try
                {
                    Matrix(account);
                }
                finally
                {
                    Change(policy, sid, right, add: false);
                }
            }

            foreach (string right in (string[])["SeBatchLogonRight", "SeServiceLogonRight"])
            {
                Log.Line($"[S6] case: {right} granted");
                if (!Change(policy, sid, right, add: true))
                {
                    continue;
                }

                try
                {
                    Matrix(account);
                }
                finally
                {
                    Change(policy, sid, right, add: false);
                }
            }
        }
        finally
        {
            Native.LsaClose(policy);
        }
    }

    private static void Matrix(TestAccount account)
    {
        foreach (int logonType in (int[])
            [Native.LogonInteractive, Native.LogonNetwork, Native.LogonBatch, Native.LogonService, Native.LogonNetworkCleartext])
        {
            using SafeAccessTokenHandle? token = account.Logon(logonType, out int error);
            string outcome = token is null ? Log.Error(error) : "ok";
            Log.Line($"  password type={logonType}: {outcome}");
        }

        foreach (int logonType in (int[])[Native.LogonNetwork, Native.LogonBatch])
        {
            Log.Line($"  S4U type={logonType}:");
            using SafeAccessTokenHandle? token = S4u.Logon(account.Name, Environment.MachineName, S4u.Msv1Package, logonType, trusted: true);
        }
    }

    private static bool Change(nint policy, SecurityIdentifier sid, string right, bool add)
    {
        byte[] sidBytes = new byte[sid.BinaryLength];
        sid.GetBinaryForm(sidBytes, 0);
        fixed (byte* sidPointer = sidBytes)
        fixed (char* text = right)
        {
            Native.LsaString name = new()
            {
                Length = (ushort)(right.Length * sizeof(char)),
                MaximumLength = (ushort)(right.Length * sizeof(char)),
                Buffer = (nint)text,
            };
            int status = add
                ? Native.LsaAddAccountRights(policy, sidPointer, &name, 1)
                : Native.LsaRemoveAccountRights(policy, sidPointer, false, &name, 1);
            if (status != 0)
            {
                string verb = add ? "add" : "remove";
                Log.Line($"  {verb} {right}: {Log.Error(Native.LsaNtStatusToWinError(status))}");
            }

            return status == 0;
        }
    }
}
