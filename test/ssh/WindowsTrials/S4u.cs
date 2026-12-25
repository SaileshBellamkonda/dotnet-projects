using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace WindowsTrials;

/// <summary>
/// Service-for-user logon through LsaLogonUser with MSV1_0_S4U_LOGON (local accounts) or KERB_S4U_LOGON
/// (domain accounts). Both structures are a message type (12), flags, a user string and a domain or realm string,
/// with the characters in the same buffer as the structure.
/// </summary>
internal static unsafe class S4u
{
    public const string Msv1Package = "MICROSOFT_AUTHENTICATION_PACKAGE_V1_0";
    public const string NegotiatePackage = "Negotiate";
    public const string KerberosPackage = "Kerberos";

    private const int S4uMessageType = 12;

    /// <summary>Tries an S4U logon and prints every step that fails.</summary>
    /// <param name="user">The account name, or the user principal name for a Kerberos logon.</param>
    /// <param name="domain">The computer name for a local account; the realm or empty for a domain account.</param>
    /// <param name="package">The authentication package name.</param>
    /// <param name="logonType">The security logon type.</param>
    /// <param name="trusted">Whether to register as a logon process (needs the TCB privilege).</param>
    /// <returns>The token, or <see langword="null"/>.</returns>
    public static SafeAccessTokenHandle? Logon(string user, string domain, string package, int logonType, bool trusted)
    {
        byte[] originBytes = "gbtrial"u8.ToArray();
        byte[] packageBytes = Encoding.ASCII.GetBytes(package);
        fixed (byte* originPointer = originBytes)
        fixed (byte* packagePointer = packageBytes)
        {
            Native.LsaString origin = Counted(originPointer, originBytes.Length);
            Native.LsaString packageName = Counted(packagePointer, packageBytes.Length);
            nint lsa;
            int status = trusted
                ? Native.LsaRegisterLogonProcess(&origin, out lsa, out _)
                : Native.LsaConnectUntrusted(out lsa);
            if (status != 0)
            {
                Report(trusted ? "LsaRegisterLogonProcess" : "LsaConnectUntrusted", status);
                return null;
            }

            try
            {
                status = Native.LsaLookupAuthenticationPackage(lsa, &packageName, out uint packageId);
                if (status != 0)
                {
                    Report("LsaLookupAuthenticationPackage", status);
                    return null;
                }

                return LogonWith(lsa, &origin, packageId, user, domain, logonType);
            }
            finally
            {
                Native.LsaDeregisterLogonProcess(lsa);
            }
        }
    }

    private static SafeAccessTokenHandle? LogonWith(nint lsa, Native.LsaString* origin, uint packageId, string user, string domain, int logonType)
    {
        int userBytes = user.Length * sizeof(char);
        int domainBytes = domain.Length * sizeof(char);
        int size = sizeof(Native.S4uLogon) + userBytes + domainBytes;
        byte* buffer = (byte*)NativeMemory.AllocZeroed((nuint)size);
        try
        {
            char* userTarget = (char*)(buffer + sizeof(Native.S4uLogon));
            char* domainTarget = userTarget + user.Length;
            user.CopyTo(new Span<char>(userTarget, user.Length));
            domain.CopyTo(new Span<char>(domainTarget, domain.Length));
            *(Native.S4uLogon*)buffer = new Native.S4uLogon
            {
                MessageType = S4uMessageType,
                User = Counted((byte*)userTarget, userBytes),
                Domain = Counted((byte*)domainTarget, domainBytes),
            };

            Native.TokenSource source = default;
            "gbtrial"u8.CopyTo(new Span<byte>(source.SourceName, 8));
            int status = Native.LsaLogonUser(
                lsa, origin, logonType, packageId, buffer, (uint)size, null, &source,
                out nint profile, out _, out _, out nint token, out _, out int subStatus);
            if (profile != 0)
            {
                Native.LsaFreeReturnBuffer(profile);
            }

            if (status != 0)
            {
                Report("LsaLogonUser", status);
                if (subStatus != 0)
                {
                    Report("LsaLogonUser substatus", subStatus);
                }

                return null;
            }

            Log.Line("  LsaLogonUser: ok");
            return new SafeAccessTokenHandle(token);
        }
        finally
        {
            NativeMemory.Free(buffer);
        }
    }

    private static Native.LsaString Counted(byte* text, int bytes) => new()
    {
        Length = (ushort)bytes,
        MaximumLength = (ushort)bytes,
        Buffer = (nint)text,
    };

    private static void Report(string step, int status) =>
        Log.Line($"  {step}: ntstatus=0x{status:X8} {Log.Error(Native.LsaNtStatusToWinError(status))}");
}
