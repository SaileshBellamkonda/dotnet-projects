using Microsoft.Win32.SafeHandles;

namespace WindowsTrials;

/// <summary>The token and job of the network process: LocalService, restricted, low integrity.</summary>
internal static unsafe class Restricted
{
    public const string Everyone = "S-1-1-0";
    public const string RestrictedCode = "S-1-5-12";
    public const string Users = "S-1-5-32-545";
    public const string LocalService = "S-1-5-19";

    /// <summary>A made-up SID that stands for "this kind of process" in restricting lists and DACLs.</summary>
    public const string Own = "S-1-5-80-1111111111-2222222222-3333333333-4444444444-555555555";

    public static SafeAccessTokenHandle? ServicePrimary()
    {
        bool loggedOn = Native.LogonUserW("LocalService", "NT AUTHORITY", null, Native.LogonService, 0, out SafeAccessTokenHandle service);
        using (service)
        {
            return Log.Check("LogonUserW LocalService", loggedOn) ? Tokens.ToPrimary(service) : null;
        }
    }

    public static SafeAccessTokenHandle? Token(SafeAccessTokenHandle primary, uint flags, string[] restrict)
    {
        SafeAccessTokenHandle? token = TokenShaping.Restrict(primary, TokenShaping.DisableMaxPrivilege | flags, [], restrict);
        if (token is not null)
        {
            TokenShaping.SetIntegrity(token, TokenShaping.LowIntegrity);
            string dacl = $"D:(A;;GA;;;SY)(A;;GA;;;{LocalService})"
                + string.Concat(restrict.Select(sid => $"(A;;GA;;;{sid})"));
            TokenShaping.SetOwnerAndDefaultDacl(token, LocalService, dacl);
        }

        return token;
    }

    /// <summary>A job that ends its process with the last handle and allows no second process.</summary>
    public static nint Job()
    {
        nint job = Native.CreateJobObjectW(0, null);
        // JOB_OBJECT_LIMIT_ACTIVE_PROCESS | KILL_ON_JOB_CLOSE | DIE_ON_UNHANDLED_EXCEPTION.
        Native.ExtendedJobLimits limits = new() { LimitFlags = 0x0008 | 0x2000 | 0x0400, ActiveProcessLimit = 1 };
        Log.Check("SetInformationJobObject", Native.SetInformationJobObject(job, 9, &limits, (uint)sizeof(Native.ExtendedJobLimits)));
        return job;
    }
}
