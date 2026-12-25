using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace WindowsTrials;

/// <summary>Token descriptions, privileges, profiles and DPAPI helpers.</summary>
internal static unsafe class Tokens
{
    private const int TokenPrivileges = 3;
    private const int TokenType = 8;
    private const int TokenImpersonationLevel = 9;
    private const int TokenElevationType = 18;

    /// <summary>Prints what the token is.</summary>
    public static void Describe(string label, SafeAccessTokenHandle token)
    {
        Log.Step($"describe {label}", () =>
        {
            int type = ReadInt(token, TokenType);
            string level = type == 2 ? $" level={(TokenImpersonationLevelName)ReadInt(token, TokenImpersonationLevel)}" : "";
            using WindowsIdentity identity = new(token.DangerousGetHandle());
            List<string> groups = [.. identity.Groups?.Select(g => g.Value) ?? []];
            bool administrator = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
            string kind = type == 1 ? "primary" : "impersonation";
            Log.Line($"  token {label}: {kind}{level} user={identity.Name} elevationType={ReadInt(token, TokenElevationType)} " +
                $"adminEnabled={administrator} network={groups.Contains("S-1-5-2")} batch={groups.Contains("S-1-5-3")} " +
                $"interactive={groups.Contains("S-1-5-4")} ntlmAuthenticated={groups.Contains("S-1-5-64-10")} " +
                $"privileges={string.Join(',', Privileges(token))}");
        });
    }

    /// <summary>Lists the privileges; an asterisk marks an enabled one.</summary>
    public static List<string> Privileges(SafeAccessTokenHandle token)
    {
        Native.GetTokenInformation(token, TokenPrivileges, null, 0, out uint needed);
        byte[] buffer = new byte[needed];
        List<string> names = [];
        fixed (byte* pointer = buffer)
        {
            if (!Native.GetTokenInformation(token, TokenPrivileges, pointer, needed, out _))
            {
                names.Add(Log.LastError());
                return names;
            }

            uint count = *(uint*)pointer;
            char* name = stackalloc char[128];
            for (int i = 0; i < count; i++)
            {
                // LUID_AND_ATTRIBUTES is 12 bytes and follows the 4-byte count.
                byte* entry = pointer + 4 + (i * 12);
                long luid = *(long*)entry;
                uint attributes = *(uint*)(entry + 8);
                uint length = 128;
                if (Native.LookupPrivilegeNameW(null, &luid, name, ref length))
                {
                    names.Add(new string(name, 0, (int)length) + ((attributes & 2) != 0 ? "*" : ""));
                }
            }
        }

        return names;
    }

    /// <summary>Enables a privilege in the process token.</summary>
    public static void Enable(string privilege)
    {
        if (!Native.OpenProcessToken(Native.GetCurrentProcess(), Native.TokenAllAccess, out SafeAccessTokenHandle token))
        {
            Log.Line($"  OpenProcessToken: {Log.LastError()}");
            return;
        }

        using (token)
        {
            if (!Native.LookupPrivilegeValueW(null, privilege, out long luid))
            {
                Log.Line($"  LookupPrivilegeValueW {privilege}: {Log.LastError()}");
                return;
            }

            byte* state = stackalloc byte[16];
            *(uint*)state = 1;
            *(long*)(state + 4) = luid;
            *(uint*)(state + 12) = 2;
            bool adjusted = Native.AdjustTokenPrivileges(token, false, state, 16, 0, 0);
            int error = Marshal.GetLastPInvokeError();
            if (!adjusted || error != 0)
            {
                Log.Line($"  enable {privilege}: {Log.Error(error)}");
            }
        }
    }

    /// <summary>Duplicates a token into a primary token.</summary>
    public static SafeAccessTokenHandle? ToPrimary(SafeAccessTokenHandle token)
    {
        bool succeeded = Native.DuplicateTokenEx(token, Native.TokenAllAccess, 0, 2, 1, out SafeAccessTokenHandle primary);
        Log.Check("DuplicateTokenEx to primary", succeeded);
        if (succeeded)
        {
            return primary;
        }

        primary.Dispose();
        return null;
    }

    /// <summary>Gets the profile folder of the token's account, or prints why there is none.</summary>
    public static string? ProfileDirectory(SafeAccessTokenHandle token)
    {
        char* buffer = stackalloc char[1024];
        uint size = 1024;
        if (!Native.GetUserProfileDirectoryW(token, buffer, ref size))
        {
            Log.Line($"  GetUserProfileDirectoryW: {Log.LastError()}");
            return null;
        }

        string directory = new(buffer);
        Log.Line($"  GetUserProfileDirectoryW: ok {directory}");
        return directory;
    }

    /// <summary>Loads the profile, runs the action, and unloads it.</summary>
    public static void WithProfile(SafeAccessTokenHandle token, string userName, Action action)
    {
        Enable("SeBackupPrivilege");
        Enable("SeRestorePrivilege");
        fixed (char* name = userName)
        {
            Native.ProfileInfo info = new() { Size = (uint)sizeof(Native.ProfileInfo), Flags = 1, UserName = (nint)name };
            if (!Log.Check("LoadUserProfileW", Native.LoadUserProfileW(token, &info)))
            {
                return;
            }

            try
            {
                action();
            }
            finally
            {
                Log.Check("UnloadUserProfile", Native.UnloadUserProfile(token, info.Profile));
            }
        }
    }

    /// <summary>Protects or unprotects bytes with DPAPI as the current thread identity.</summary>
    public static byte[]? Dpapi(string step, byte[] input, bool protect)
    {
        fixed (byte* pointer = input)
        {
            Native.DataBlob source = new() { Size = (uint)input.Length, Data = (nint)pointer };
            Native.DataBlob target = default;
            bool succeeded = protect
                ? Native.CryptProtectData(&source, 0, 0, 0, 0, 1, &target)
                : Native.CryptUnprotectData(&source, 0, 0, 0, 0, 1, &target);
            if (!Log.Check(step, succeeded))
            {
                return null;
            }

            byte[] output = new Span<byte>((void*)target.Data, (int)target.Size).ToArray();
            Native.LocalFree(target.Data);
            return output;
        }
    }

    private static int ReadInt(SafeAccessTokenHandle token, int informationClass)
    {
        int value = 0;
        return Native.GetTokenInformation(token, informationClass, &value, sizeof(int), out _) ? value : -1;
    }

    private enum TokenImpersonationLevelName
    {
        Anonymous,
        Identification,
        Impersonation,
        Delegation,
    }
}
