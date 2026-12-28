// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Server.Accounts.Windows;

/// <summary>The Win32 calls of operating system accounts and the form of their failures.</summary>
/// <remarks>
/// <para>
/// Each call is documented on Microsoft Learn under <c>https://learn.microsoft.com/en-us/windows/win32/api/</c>:
/// <c>winbase/nf-winbase-lookupaccountnamew</c>, <c>winbase/nf-winbase-lookupaccountsidw</c>,
/// <c>winbase/nf-winbase-logonuserexw</c>, <c>ntsecapi/nf-ntsecapi-lsaconnectuntrusted</c>,
/// <c>ntsecapi/nf-ntsecapi-lsalookupauthenticationpackage</c>, <c>ntsecapi/nf-ntsecapi-lsalogonuser</c>,
/// <c>ntsecapi/ns-ntsecapi-msv1_0_s4u_logon</c>, <c>ntsecapi/ns-ntsecapi-kerb_s4u_logon</c>,
/// <c>securitybaseapi/nf-securitybaseapi-createrestrictedtoken</c>,
/// <c>securitybaseapi/nf-securitybaseapi-gettokeninformation</c>,
/// <c>securitybaseapi/nf-securitybaseapi-getkernelobjectsecurity</c>, <c>lmaccess/nf-lmaccess-netusergetinfo</c>,
/// <c>lmaccess/nf-lmaccess-netusergetlocalgroups</c>, <c>lmaccess/nf-lmaccess-netusermodalsget</c>,
/// <c>lmaccess/nf-lmaccess-netgetdcname</c>, <c>userenv/nf-userenv-getuserprofiledirectoryw</c>,
/// <c>userenv/nf-userenv-loaduserprofilew</c>, <c>userenv/nf-userenv-unloaduserprofile</c>,
/// <c>userenv/nf-userenv-createenvironmentblock</c>,
/// <c>winternl/nf-winternl-ntcreatefile</c>, <c>fileapi/nf-fileapi-getfileinformationbyhandle</c> and
/// <c>fileapi/nf-fileapi-getfinalpathnamebyhandlew</c>. A failure names the call and its error code.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal static partial class SshWindowsAccountsNative
{
	public const int ERROR_FILE_NOT_FOUND = 2;
	public const int ERROR_PATH_NOT_FOUND = 3;
	public const int ERROR_ACCESS_DENIED = 5;
	public const int ERROR_SHARING_VIOLATION = 32;
	public const uint MOVEFILE_REPLACE_EXISTING = 0x1;
	public const uint MOVEFILE_WRITE_THROUGH = 0x8;
	public const int ERROR_INSUFFICIENT_BUFFER = 122;
	public const int ERROR_NONE_MAPPED = 1332;
	public const int SID_TYPE_USER = 1;

	public const int LOGON32_LOGON_NETWORK_CLEARTEXT = 8;
	public const int SECURITY_LOGON_NETWORK = 3;
	public const int S4U_LOGON_MESSAGE = 12;

	public const uint TOKEN_ALL_ACCESS = 0x000F01FF;
	public const uint TOKEN_QUERY = 0x0008;
	public const uint TOKEN_ADJUST_PRIVILEGES = 0x0020;
	public const int SECURITY_IMPERSONATION = 2;
	public const int TOKEN_PRIMARY = 1;
	public const int TOKEN_IMPERSONATION = 2;
	public const uint DISABLE_MAX_PRIVILEGE = 0x1;
	public const uint LUA_TOKEN = 0x4;
	public const int TOKEN_USER_CLASS = 1;
	public const int TOKEN_GROUPS_CLASS = 2;
	public const int TOKEN_PRIVILEGES_CLASS = 3;
	public const int TOKEN_OWNER_CLASS = 4;
	public const int TOKEN_DEFAULT_DACL_CLASS = 6;
	public const int TOKEN_TYPE_CLASS = 8;
	public const int TOKEN_IMPERSONATION_LEVEL_CLASS = 9;
	public const int TOKEN_INTEGRITY_LEVEL_CLASS = 25;
	public const uint SE_GROUP_ENABLED = 0x4;
	public const uint SE_GROUP_INTEGRITY = 0x20;
	public const uint SE_PRIVILEGE_ENABLED = 0x2;

	// The LUIDs of the built-in privileges are fixed (wdm.h).
	public const long SE_CHANGE_NOTIFY_PRIVILEGE = 23;

	public const uint UF_ACCOUNTDISABLE = 0x0002;
	public const uint UF_LOCKOUT = 0x0010;
	public const uint UF_PASSWORD_EXPIRED = 0x800000;
	public const uint TIMEQ_FOREVER = 0xFFFFFFFF;
	public const int MAX_PREFERRED_LENGTH = -1;
	public const int LG_INCLUDE_INDIRECT = 1;

	public const uint FILE_TRAVERSE = 0x20;
	public const uint FILE_READ_ATTRIBUTES = 0x80;
	public const uint READ_CONTROL = 0x20000;
	public const uint GENERIC_READ = 0x80000000;
	public const uint FILE_SHARE_READ = 0x1;
	public const uint FILE_SHARE_WRITE = 0x2;
	public const uint SYNCHRONIZE = 0x100000;
	public const uint GENERIC_WRITE = 0x40000000;
	public const uint FILE_OPEN = 1;
	public const uint FILE_CREATE = 2;
	public const uint FILE_OPEN_IF = 3;
	public const uint FILE_NON_DIRECTORY_FILE = 0x40;
	public const uint FILE_ATTRIBUTE_NORMAL = 0x80;
	public const int STATUS_SHARING_VIOLATION = unchecked((int)0xC0000043);
	public const uint FILE_SYNCHRONOUS_IO_NONALERT = 0x20;
	public const uint FILE_COMPLETE_IF_OPLOCKED = 0x100;
	public const uint FILE_OPEN_FOR_BACKUP_INTENT = 0x4000;
	public const uint FILE_OPEN_REPARSE_POINT = 0x200000;
	public const uint OBJ_CASE_INSENSITIVE = 0x40;
	public const int STATUS_OPLOCK_BREAK_IN_PROGRESS = 0x108;
	public const uint FILE_ATTRIBUTE_DIRECTORY = 0x10;
	public const uint FILE_ATTRIBUTE_REPARSE_POINT = 0x400;
	public const uint FILE_TYPE_DISK = 1;
	public const uint OWNER_SECURITY_INFORMATION = 0x1;
	public const uint DACL_SECURITY_INFORMATION = 0x4;

	public const uint PI_NOUI = 0x1;

	/// <summary>Makes the failure of a call, which names the call and its Win32 error.</summary>
	/// <param name="call">The call.</param>
	/// <param name="error">The error.</param>
	/// <returns>The exception, whose <see cref="Exception.HResult"/> is the error.</returns>
	public static IOException Failed(string call, int error) => new(Describe(call, error), error);

	/// <summary>Says which call failed with which error.</summary>
	/// <param name="call">The call.</param>
	/// <param name="error">The Win32 error.</param>
	/// <returns>The text.</returns>
	public static string Describe(string call, int error) => string.Create(
		CultureInfo.InvariantCulture,
		$"{call} failed with error {error}: {Marshal.GetPInvokeErrorMessage(error)}");

	// PROFILEINFOW of profinfo.h.
	[StructLayout(LayoutKind.Sequential)]
	internal struct ProfileInformation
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
	internal struct CountedString
	{
		public ushort Length;
		public ushort MaximumLength;
		public nint Buffer;
	}

	// MSV1_0_S4U_LOGON and KERB_S4U_LOGON have this layout; the characters follow it in the same memory.
	[StructLayout(LayoutKind.Sequential)]
	internal struct ServiceForUserLogon
	{
		public int MessageType;
		public uint Flags;
		public CountedString User;
		public CountedString Domain;
	}

	// TOKEN_SOURCE: eight characters and a LUID.
	[StructLayout(LayoutKind.Sequential)]
	internal struct TokenSource
	{
		public long Name;
		public long Identifier;
	}

	// QUOTA_LIMITS: five SIZE_T and a LARGE_INTEGER.
	[StructLayout(LayoutKind.Sequential)]
	internal struct QuotaLimits
	{
		public nuint PagedPool;
		public nuint NonPagedPool;
		public nuint MinimumWorkingSet;
		public nuint MaximumWorkingSet;
		public nuint PageFile;
		public long Time;
	}

	[StructLayout(LayoutKind.Sequential)]
	internal struct SidAndAttributes
	{
		public nint Sid;
		public uint Attributes;
	}

	// OBJECT_ATTRIBUTES of ntdef.h.
	[StructLayout(LayoutKind.Sequential)]
	internal struct ObjectAttributes
	{
		public int Length;
		public nint RootDirectory;
		public nint ObjectName;
		public uint Attributes;
		public nint SecurityDescriptor;
		public nint SecurityQualityOfService;
	}

	// IO_STATUS_BLOCK.
	[StructLayout(LayoutKind.Sequential)]
	internal struct IoStatus
	{
		public nint Status;
		public nint Information;
	}

	// USER_INFO_3 of lmaccess.h.
	[StructLayout(LayoutKind.Sequential)]
	internal struct UserInformation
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
		public uint NumberOfLogons;
		public nint LogonServer;
		public uint CountryCode;
		public uint CodePage;
		public uint UserId;
		public uint PrimaryGroupId;
		public nint Profile;
		public nint HomeDirectoryDrive;
		public uint PasswordExpired;
	}

	// USER_MODALS_INFO_2.
	[StructLayout(LayoutKind.Sequential)]
	internal struct DomainModals
	{
		public nint Name;
		public nint Sid;
	}

	// BY_HANDLE_FILE_INFORMATION.
	[StructLayout(LayoutKind.Sequential)]
	internal struct FileInformation
	{
		public uint Attributes;
		public long CreationTime;
		public long LastAccessTime;
		public long LastWriteTime;
		public uint VolumeSerialNumber;
		public uint FileSizeHigh;
		public uint FileSizeLow;
		public uint NumberOfLinks;
		public uint FileIndexHigh;
		public uint FileIndexLow;
	}

	// https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-movefileexw
	[LibraryImport("kernel32.dll", EntryPoint = "MoveFileExW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool MoveFile(string existing, string replaced, uint flags);

	[LibraryImport("advapi32.dll", EntryPoint = "LookupAccountNameW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool LookupAccountName(
		string? system,
		string name,
		[Out] byte[]? sid,
		ref int sidLength,
		[Out] char[]? domain,
		ref int domainLength,
		out int use);

	[LibraryImport("advapi32.dll", EntryPoint = "LookupAccountSidW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool LookupAccountSid(
		string? system,
		[In] byte[] sid,
		[Out] char[]? name,
		ref int nameLength,
		[Out] char[]? domain,
		ref int domainLength,
		out int use);

	[LibraryImport("advapi32.dll", EntryPoint = "LogonUserExW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool LogonUser(
		string user,
		string? domain,
		nint password,
		int logonType,
		int provider,
		out SafeAccessTokenHandle token,
		nint logonSid,
		nint profile,
		nint profileLength,
		nint quotas);

	[LibraryImport("secur32.dll", EntryPoint = "LsaConnectUntrusted")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	public static partial int LsaConnect(out nint lsa);

	[LibraryImport("secur32.dll", EntryPoint = "LsaLookupAuthenticationPackage")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	public static partial int LsaLookupPackage(nint lsa, in CountedString name, out uint package);

	[LibraryImport("secur32.dll", EntryPoint = "LsaLogonUser")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	public static partial int LsaLogonUser(
		nint lsa,
		in CountedString origin,
		int logonType,
		uint package,
		nint information,
		uint informationLength,
		nint localGroups,
		in TokenSource source,
		out nint profile,
		out uint profileLength,
		out long logonId,
		out SafeAccessTokenHandle token,
		out QuotaLimits quotas,
		out int subStatus);

	[LibraryImport("secur32.dll", EntryPoint = "LsaFreeReturnBuffer")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	public static partial int LsaFree(nint buffer);

	[LibraryImport("secur32.dll", EntryPoint = "LsaDeregisterLogonProcess")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	public static partial int LsaClose(nint lsa);

	[LibraryImport("advapi32.dll", EntryPoint = "LsaNtStatusToWinError")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	public static partial int ErrorOfStatus(int status);

	[LibraryImport("ntdll.dll", EntryPoint = "RtlNtStatusToDosError")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	public static partial int ErrorOfNtStatus(int status);

	[LibraryImport("advapi32.dll", EntryPoint = "DuplicateTokenEx", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool DuplicateToken(
		SafeAccessTokenHandle existing,
		uint access,
		nint attributes,
		int impersonationLevel,
		int tokenType,
		out SafeAccessTokenHandle token);

	[LibraryImport("advapi32.dll", EntryPoint = "CreateRestrictedToken", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool CreateRestrictedToken(
		SafeAccessTokenHandle existing,
		uint flags,
		uint disableCount,
		nint sidsToDisable,
		uint deletePrivilegeCount,
		nint privilegesToDelete,
		uint restrictCount,
		nint sidsToRestrict,
		out SafeAccessTokenHandle token);

	[LibraryImport("advapi32.dll", EntryPoint = "GetTokenInformation", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool GetTokenInformation(SafeAccessTokenHandle token, int informationClass, nint information, int length, out int returnLength);

	[LibraryImport("advapi32.dll", EntryPoint = "SetTokenInformation", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool SetTokenInformation(SafeAccessTokenHandle token, int informationClass, nint information, uint length);

	[LibraryImport("advapi32.dll", EntryPoint = "OpenProcessToken", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool OpenProcessToken(nint process, uint access, out SafeAccessTokenHandle token);

	[LibraryImport("kernel32.dll", EntryPoint = "GetCurrentProcess")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	public static partial nint GetCurrentProcess();

	[LibraryImport("advapi32.dll", EntryPoint = "LookupPrivilegeValueW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool LookupPrivilegeValue(string? system, string name, out long luid);

	[LibraryImport("advapi32.dll", EntryPoint = "AdjustTokenPrivileges", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool AdjustTokenPrivileges(
		SafeAccessTokenHandle token,
		[MarshalAs(UnmanagedType.Bool)] bool disableAll,
		ReadOnlySpan<byte> state,
		int length,
		nint previous,
		nint returned);

	[LibraryImport("netapi32.dll", EntryPoint = "NetUserGetInfo", StringMarshalling = StringMarshalling.Utf16)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	public static partial int GetUser(string? server, string user, int level, out nint buffer);

	[LibraryImport("netapi32.dll", EntryPoint = "NetUserGetLocalGroups", StringMarshalling = StringMarshalling.Utf16)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	public static partial int GetUserLocalGroups(
		string? server,
		string user,
		int level,
		int flags,
		out nint buffer,
		int preferredLength,
		out int read,
		out int total);

	[LibraryImport("netapi32.dll", EntryPoint = "NetUserModalsGet", StringMarshalling = StringMarshalling.Utf16)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	public static partial int GetModals(string? server, int level, out nint buffer);

	[LibraryImport("netapi32.dll", EntryPoint = "NetGetDCName", StringMarshalling = StringMarshalling.Utf16)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	public static partial int GetDomainController(string? server, string domain, out nint buffer);

	[LibraryImport("netapi32.dll", EntryPoint = "NetApiBufferFree")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	public static partial int Free(nint buffer);

	[LibraryImport("userenv.dll", EntryPoint = "GetUserProfileDirectoryW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool GetUserProfileDirectory(SafeAccessTokenHandle token, ref char directory, ref int length);

	[LibraryImport("userenv.dll", EntryPoint = "LoadUserProfileW", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool LoadUserProfile(SafeAccessTokenHandle token, ref ProfileInformation profile);

	[LibraryImport("userenv.dll", EntryPoint = "UnloadUserProfile", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool UnloadUserProfile(SafeAccessTokenHandle token, nint profile);

	[LibraryImport("userenv.dll", EntryPoint = "CreateEnvironmentBlock", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool CreateEnvironmentBlock(
		out nint environment, SafeAccessTokenHandle token, [MarshalAs(UnmanagedType.Bool)] bool inherit);

	[LibraryImport("userenv.dll", EntryPoint = "DestroyEnvironmentBlock", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool DestroyEnvironmentBlock(nint environment);

	[LibraryImport("ntdll.dll", EntryPoint = "NtCreateFile")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	public static partial int CreateFile(
		out SafeFileHandle file,
		uint access,
		in ObjectAttributes attributes,
		out IoStatus status,
		nint allocationSize,
		uint fileAttributes,
		uint share,
		uint disposition,
		uint options,
		nint extendedAttributes,
		uint extendedAttributesLength);

	[LibraryImport("kernel32.dll", EntryPoint = "GetFileInformationByHandle", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool GetFileInformation(SafeFileHandle file, out FileInformation information);

	[LibraryImport("kernel32.dll", EntryPoint = "GetFileType", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	public static partial uint GetFileType(SafeFileHandle file);

	[LibraryImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	public static partial uint GetFinalPathName(SafeFileHandle file, [Out] char[] path, uint length, uint flags);

	[LibraryImport("advapi32.dll", EntryPoint = "GetKernelObjectSecurity", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool GetObjectSecurity(SafeFileHandle handle, uint information, [Out] byte[]? descriptor, int length, out int needed);
}
