using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace WindowsTrials;

/// <summary>
/// The Win32 calls of the trials. Each is documented on Microsoft Learn under learn.microsoft.com/windows/win32/api/:
/// ntsecapi (Lsa*), winbase (LogonUserW), securitybaseapi (token calls), userenv (profile and environment),
/// lmaccess and lmshare (Net*), processthreadsapi (CreateProcessAsUserW), winuser (window station and desktop),
/// dpapi (CryptProtectData).
/// </summary>
internal static unsafe partial class Native
{
    public const uint TokenAllAccess = 0x000F01FF;
    public const int LogonInteractive = 2;
    public const int LogonNetwork = 3;
    public const int LogonBatch = 4;
    public const int LogonService = 5;
    public const int LogonNetworkCleartext = 8;

    [StructLayout(LayoutKind.Sequential)]
    public struct LsaString
    {
        public ushort Length;
        public ushort MaximumLength;
        public nint Buffer;
    }

    /// <summary>Layout shared by MSV1_0_S4U_LOGON and KERB_S4U_LOGON: a type, flags and two counted strings.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct S4uLogon
    {
        public int MessageType;
        public uint Flags;
        public LsaString User;
        public LsaString Domain;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct TokenSource
    {
        public fixed byte SourceName[8];
        public long SourceIdentifier;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct QuotaLimits
    {
        public nuint PagedPoolLimit;
        public nuint NonPagedPoolLimit;
        public nuint MinimumWorkingSetSize;
        public nuint MaximumWorkingSetSize;
        public nuint PagefileLimit;
        public long TimeLimit;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct UserInfo1
    {
        public nint Name;
        public nint Password;
        public uint PasswordAge;
        public uint Privilege;
        public nint HomeDirectory;
        public nint Comment;
        public uint Flags;
        public nint ScriptPath;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct UserModals3
    {
        public uint LockoutDuration;
        public uint LockoutObservationWindow;
        public uint LockoutThreshold;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct ShareInfo2
    {
        public nint NetName;
        public uint Type;
        public nint Remark;
        public uint Permissions;
        public uint MaxUses;
        public uint CurrentUses;
        public nint Path;
        public nint Password;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct ProfileInfo
    {
        public uint Size;
        public uint Flags;
        public nint UserName;
        public nint ProfilePath;
        public nint DefaultPath;
        public nint ServerName;
        public nint PolicyPath;
        public nint Profile;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct StartupInfo
    {
        public uint Size;
        public nint Reserved;
        public nint Desktop;
        public nint Title;
        public uint X;
        public uint Y;
        public uint XSize;
        public uint YSize;
        public uint XCountChars;
        public uint YCountChars;
        public uint FillAttribute;
        public uint Flags;
        public ushort ShowWindow;
        public ushort Reserved2Size;
        public nint Reserved2;
        public nint StdInput;
        public nint StdOutput;
        public nint StdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct ProcessInformation
    {
        public nint Process;
        public nint Thread;
        public uint ProcessId;
        public uint ThreadId;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct DataBlob
    {
        public uint Size;
        public nint Data;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct ObjectAttributes
    {
        public uint Length;
        public nint RootDirectory;
        public nint ObjectName;
        public uint Attributes;
        public nint SecurityDescriptor;
        public nint SecurityQualityOfService;
    }

    [LibraryImport("secur32.dll")]
    public static partial int LsaConnectUntrusted(out nint lsaHandle);

    [LibraryImport("secur32.dll")]
    public static partial int LsaRegisterLogonProcess(LsaString* logonProcessName, out nint lsaHandle, out uint securityMode);

    [LibraryImport("secur32.dll")]
    public static partial int LsaLookupAuthenticationPackage(nint lsaHandle, LsaString* packageName, out uint package);

    [LibraryImport("secur32.dll")]
    public static partial int LsaLogonUser(
        nint lsaHandle,
        LsaString* originName,
        int logonType,
        uint authenticationPackage,
        void* authenticationInformation,
        uint authenticationInformationLength,
        void* localGroups,
        TokenSource* sourceContext,
        out nint profileBuffer,
        out uint profileBufferLength,
        out long logonId,
        out nint token,
        out QuotaLimits quotas,
        out int subStatus);

    [LibraryImport("secur32.dll")]
    public static partial int LsaFreeReturnBuffer(nint buffer);

    [LibraryImport("secur32.dll")]
    public static partial int LsaDeregisterLogonProcess(nint lsaHandle);

    [LibraryImport("advapi32.dll")]
    public static partial int LsaNtStatusToWinError(int status);

    [LibraryImport("advapi32.dll")]
    public static partial int LsaOpenPolicy(LsaString* systemName, ObjectAttributes* attributes, uint access, out nint policy);

    [LibraryImport("advapi32.dll")]
    public static partial int LsaAddAccountRights(nint policy, byte* sid, LsaString* rights, uint count);

    [LibraryImport("advapi32.dll")]
    public static partial int LsaRemoveAccountRights(nint policy, byte* sid, [MarshalAs(UnmanagedType.U1)] bool allRights, LsaString* rights, uint count);

    [LibraryImport("advapi32.dll")]
    public static partial int LsaClose(nint policy);

    [LibraryImport("advapi32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool LogonUserW(string user, string? domain, string? password, int logonType, int logonProvider, out SafeAccessTokenHandle token);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetTokenInformation(SafeAccessTokenHandle token, int informationClass, void* information, uint length, out uint returnLength);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DuplicateTokenEx(SafeAccessTokenHandle existing, uint access, nint attributes, int impersonationLevel, int tokenType, out SafeAccessTokenHandle token);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool OpenProcessToken(nint process, uint access, out SafeAccessTokenHandle token);

    [LibraryImport("kernel32.dll")]
    public static partial nint GetCurrentProcess();

    [LibraryImport("advapi32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool LookupPrivilegeValueW(string? system, string name, out long luid);

    [LibraryImport("advapi32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool LookupPrivilegeNameW(string? system, long* luid, char* name, ref uint length);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool AdjustTokenPrivileges(SafeAccessTokenHandle token, [MarshalAs(UnmanagedType.Bool)] bool disableAll, void* newState, uint length, nint previousState, nint returnLength);

    [LibraryImport("netapi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int NetUserAdd(string? server, uint level, void* buffer, out uint parameterError);

    [LibraryImport("netapi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int NetUserSetInfo(string? server, string user, uint level, void* buffer, out uint parameterError);

    [LibraryImport("netapi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int NetUserGetInfo(string? server, string user, uint level, out nint buffer);

    [LibraryImport("netapi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int NetUserDel(string? server, string user);

    [LibraryImport("netapi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int NetLocalGroupAddMembers(string? server, string group, uint level, void* buffer, uint totalEntries);

    [LibraryImport("netapi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int NetUserModalsGet(string? server, uint level, out nint buffer);

    [LibraryImport("netapi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int NetUserModalsSet(string? server, uint level, void* buffer, out uint parameterError);

    [LibraryImport("netapi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int NetShareAdd(string? server, uint level, void* buffer, out uint parameterError);

    [LibraryImport("netapi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int NetShareDel(string? server, string share, uint reserved);

    [LibraryImport("netapi32.dll")]
    public static partial int NetApiBufferFree(nint buffer);

    [LibraryImport("userenv.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool LoadUserProfileW(SafeAccessTokenHandle token, ProfileInfo* info);

    [LibraryImport("userenv.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool UnloadUserProfile(SafeAccessTokenHandle token, nint profile);

    [LibraryImport("userenv.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetUserProfileDirectoryW(SafeAccessTokenHandle token, char* directory, ref uint size);

    [LibraryImport("userenv.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DeleteProfileW(string sid, string? profilePath, string? computer);

    [LibraryImport("userenv.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CreateEnvironmentBlock(out nint environment, SafeAccessTokenHandle token, [MarshalAs(UnmanagedType.Bool)] bool inherit);

    [LibraryImport("userenv.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DestroyEnvironmentBlock(nint environment);

    [LibraryImport("advapi32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CreateProcessAsUserW(
        SafeAccessTokenHandle token,
        string? applicationName,
        char* commandLine,
        nint processAttributes,
        nint threadAttributes,
        [MarshalAs(UnmanagedType.Bool)] bool inheritHandles,
        uint creationFlags,
        nint environment,
        string? currentDirectory,
        StartupInfo* startupInfo,
        out ProcessInformation processInformation);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    public static partial uint WaitForSingleObject(nint handle, uint milliseconds);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetExitCodeProcess(nint process, out uint exitCode);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool TerminateProcess(nint process, uint exitCode);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CloseHandle(nint handle);

    [LibraryImport("user32.dll", SetLastError = true)]
    public static partial nint GetProcessWindowStation();

    [LibraryImport("user32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint OpenWindowStationW(string station, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint access);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetProcessWindowStation(nint station);

    [LibraryImport("user32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint OpenDesktopW(string desktop, uint flags, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint access);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetUserObjectSecurity(nint handle, uint* information, byte* descriptor, uint length, out uint needed);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetUserObjectSecurity(nint handle, uint* information, byte* descriptor);

    [LibraryImport("crypt32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CryptProtectData(DataBlob* input, nint description, nint entropy, nint reserved, nint prompt, uint flags, DataBlob* output);

    [LibraryImport("crypt32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CryptUnprotectData(DataBlob* input, nint description, nint entropy, nint reserved, nint prompt, uint flags, DataBlob* output);

    [LibraryImport("kernel32.dll")]
    public static partial nint LocalFree(nint memory);
}
