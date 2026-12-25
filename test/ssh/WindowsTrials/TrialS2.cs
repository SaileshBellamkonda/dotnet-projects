using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace WindowsTrials;

/// <summary>What S4U and a password logon answer for disabled, locked, expired and password-expired accounts.</summary>
internal static unsafe class TrialS2
{
    private const uint Disabled = 0x0002;
    private const uint ScriptNormal = 0x0201;

    public static void Run()
    {
        Probe("normal (control)", _ => { });
        Probe("disabled", account => SetDword(account, 1008, ScriptNormal | Disabled));
        Probe("account expired", account =>
            SetDword(account, 1017, (uint)DateTimeOffset.UtcNow.AddDays(-2).ToUnixTimeSeconds()));
        Probe("password expired (change at next logon)", account => NetUser(account.Name, "/logonpasswordchg:yes"));
        Locked();
    }

    private static void Probe(string state, Action<TestAccount> restrict)
    {
        Log.Line($"[S2] case: {state}");
        using TestAccount account = TestAccount.Create();
        restrict(account);
        Observe(account);
    }

    private static void Locked()
    {
        Log.Line("[S2] case: locked out");
        int status = Native.NetUserModalsGet(null, 3, out nint buffer);
        if (status != 0)
        {
            Log.Line($"  NetUserModalsGet: {Log.Error(status)}");
            return;
        }

        Native.UserModals3 original = *(Native.UserModals3*)buffer;
        Native.NetApiBufferFree(buffer);
        Native.UserModals3 strict = new() { LockoutDuration = 1800, LockoutObservationWindow = 1800, LockoutThreshold = 3 };
        status = Native.NetUserModalsSet(null, 3, &strict, out _);
        if (status != 0)
        {
            Log.Line($"  NetUserModalsSet: {Log.Error(status)}");
            return;
        }

        try
        {
            using TestAccount account = TestAccount.Create();
            for (int i = 0; i < 5; i++)
            {
                bool succeeded = Native.LogonUserW(account.Name, ".", "wrong-" + Guid.NewGuid(), Native.LogonNetwork, 0, out SafeAccessTokenHandle bad);
                int error = Marshal.GetLastPInvokeError();
                bad.Dispose();
                string outcome = succeeded ? "succeeded" : Log.Error(error);
                Log.Line($"  bad password attempt {i + 1}: {outcome}");
            }

            Observe(account);
        }
        finally
        {
            status = Native.NetUserModalsSet(null, 3, &original, out _);
            Log.Line($"  restore lockout policy: {status}");
        }
    }

    private static void Observe(TestAccount account)
    {
        int status = Native.NetUserGetInfo(null, account.Name, 3, out nint buffer);
        if (status == 0)
        {
            UserInfo3 info = Marshal.PtrToStructure<UserInfo3>(buffer);
            Native.NetApiBufferFree(buffer);
            Log.Line($"  NetUserGetInfo: flags=0x{info.Flags:X} disabled={(info.Flags & Disabled) != 0} " +
                $"lockout={(info.Flags & 0x10) != 0} passwordExpiredFlag={(info.Flags & 0x800000) != 0} " +
                $"password_expired={info.PasswordExpired} acct_expires=0x{info.AccountExpires:X} bad_pw_count={info.BadPasswordCount}");
        }
        else
        {
            Log.Line($"  NetUserGetInfo: {Log.Error(status)}");
        }

        using (SafeAccessTokenHandle? password = account.Logon(Native.LogonNetwork, out int error))
        {
            string outcome = password is null ? Log.Error(error) : "ok";
            Log.Line($"  password logon (network): {outcome}");
        }

        foreach (int logonType in (int[])[Native.LogonNetwork, Native.LogonBatch])
        {
            Log.Line($" - S4U type={logonType}");
            using SafeAccessTokenHandle? token = S4u.Logon(account.Name, Environment.MachineName, S4u.Msv1Package, logonType, trusted: true);
            if (token is not null)
            {
                Tokens.Describe($"S4U type={logonType}", token);
            }
        }
    }

    private static void SetDword(TestAccount account, uint level, uint value)
    {
        int status = Native.NetUserSetInfo(null, account.Name, level, &value, out uint parameter);
        string outcome = status == 0 ? "ok" : $"{Log.Error(status)} parameter={parameter}";
        Log.Line($"  NetUserSetInfo level {level}: {outcome}");
    }

    private static void NetUser(string name, string option)
    {
        using Process process = Process.Start(new ProcessStartInfo("net.exe", ["user", name, option])
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
        })!;
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Log.Line($"  net user {option}: exit {process.ExitCode}");
    }

    /// <summary>USER_INFO_3.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct UserInfo3
    {
        public nint Name;
        public nint Password;
        public uint PasswordAge;
        public uint Privilege;
        public nint HomeDirectory;
        public nint Comment;
        public uint Flags;
        public nint ScriptPath;
        public uint AuthFlags;
        public nint FullName;
        public nint UserComment;
        public nint Parameters;
        public nint Workstations;
        public uint LastLogon;
        public uint LastLogoff;
        public uint AccountExpires;
        public uint MaximumStorage;
        public uint UnitsPerWeek;
        public nint LogonHours;
        public uint BadPasswordCount;
        public uint LogonCount;
        public nint LogonServer;
        public uint CountryCode;
        public uint CodePage;
        public uint UserId;
        public uint PrimaryGroupId;
        public nint Profile;
        public nint HomeDirectoryDrive;
        public uint PasswordExpired;
    }
}
