// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Server.Separation.Launch;

/// <summary>The Windows calls of a separated server.</summary>
/// <remarks>
/// <para>
/// Each call, with its constants and structures, is that of its Microsoft Learn page under
/// <c>https://learn.microsoft.com/en-us/windows/win32/api/</c>: <c>winbase/nf-winbase-logonuserw</c>,
/// <c>securitybaseapi/nf-securitybaseapi-duplicatetokenex</c>, <c>securitybaseapi/nf-securitybaseapi-createrestrictedtoken</c>,
/// <c>securitybaseapi/nf-securitybaseapi-settokeninformation</c>, <c>securitybaseapi/nf-securitybaseapi-gettokeninformation</c>,
/// <c>winbase/nf-winbase-lookupprivilegevaluew</c>, <c>securitybaseapi/nf-securitybaseapi-adjusttokenprivileges</c>,
/// <c>processthreadsapi/nf-processthreadsapi-createprocessasuserw</c>, <c>processthreadsapi/nf-processthreadsapi-createprocessw</c>,
/// <c>processthreadsapi/nf-processthreadsapi-updateprocthreadattribute</c>, <c>jobapi2/nf-jobapi2-createjobobjectw</c>,
/// <c>jobapi2/nf-jobapi2-setinformationjobobject</c>, <c>jobapi/nf-jobapi-isprocessinjob</c>, <c>handleapi/nf-handleapi-duplicatehandle</c>,
/// <c>fileapi/nf-fileapi-createfilew</c>, <c>namedpipeapi/nf-namedpipeapi-createnamedpipew</c>,
/// <c>namedpipeapi/nf-namedpipeapi-connectnamedpipe</c>, <c>namedpipeapi/nf-namedpipeapi-peeknamedpipe</c>,
/// <c>ioapiset/nf-ioapiset-cancelioex</c> and <c>ioapiset/nf-ioapiset-getoverlappedresult</c>.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal static partial class SshWindowsSeparationNative
{
	public const int LOGON32_LOGON_SERVICE = 5;
	public const int LOGON32_PROVIDER_DEFAULT = 0;
	public const uint TOKEN_ALL_ACCESS = 0x000F01FF;
	public const uint TOKEN_QUERY = 0x0008;
	public const uint TOKEN_ADJUST_PRIVILEGES = 0x0020;
	public const int SECURITY_IMPERSONATION = 2;
	public const int TOKEN_PRIMARY = 1;
	public const uint DISABLE_MAX_PRIVILEGE = 0x1;
	public const int TOKEN_USER_CLASS = 1;
	public const int TOKEN_GROUPS_CLASS = 2;
	public const int TOKEN_PRIVILEGES_CLASS = 3;
	public const int TOKEN_OWNER_CLASS = 4;
	public const int TOKEN_DEFAULT_DACL_CLASS = 6;
	public const int TOKEN_INTEGRITY_LEVEL_CLASS = 25;
	public const uint SE_GROUP_ENABLED = 0x4;
	public const uint SE_GROUP_INTEGRITY = 0x20;
	// The LUIDs of the built-in privileges are fixed (wdm.h). Asking for one by name needs the security authority, which a
	// network process cannot reach.
	public const long SE_CHANGE_NOTIFY_PRIVILEGE = 23;
	// GetCurrentProcessToken is an inline function of the header (processthreadsapi.h).
	public const nint CURRENT_PROCESS_TOKEN = -4;
	public const uint SE_PRIVILEGE_ENABLED = 0x2;

	public const uint DETACHED_PROCESS = 0x00000008;
	public const uint CREATE_UNICODE_ENVIRONMENT = 0x00000400;
	public const uint EXTENDED_STARTUPINFO_PRESENT = 0x00080000;
	public const nint ATTRIBUTE_HANDLE_LIST = 0x00020002;
	public const nint ATTRIBUTE_JOB_LIST = 0x0002000D;
	public const nint ATTRIBUTE_MITIGATION_POLICY = 0x00020007;

	// EXTENSION_POINT_DISABLE_ALWAYS_ON and IMAGE_LOAD_NO_LOW_LABEL_ALWAYS_ON of WinBase.h.
	public const long MITIGATIONS = (1L << 32) | (1L << 56);

	public const int JOB_EXTENDED_LIMIT_INFORMATION = 9;
	public const uint JOB_OBJECT_LIMIT_ACTIVE_PROCESS = 0x0008;
	public const uint JOB_OBJECT_LIMIT_PROCESS_MEMORY = 0x0100;
	public const int JOB_BASIC_UI_RESTRICTIONS = 4;

	// Every JOB_OBJECT_UILIMIT flag: handles, the clipboard, system parameters, display, atoms, desktops and leaving Windows.
	public const uint JOB_OBJECT_UILIMIT_ALL = 0x00FF;
	public const uint JOB_OBJECT_LIMIT_DIE_ON_UNHANDLED_EXCEPTION = 0x0400;
	public const uint JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE = 0x2000;

	public const uint DUPLICATE_SAME_ACCESS = 0x2;

	public const uint GENERIC_READ = 0x80000000;
	public const uint GENERIC_WRITE = 0x40000000;
	public const uint OPEN_EXISTING = 3;
	public const uint FILE_FLAG_OVERLAPPED = 0x40000000;
	public const uint FILE_FLAG_FIRST_PIPE_INSTANCE = 0x00080000;
	public const uint PIPE_ACCESS_DUPLEX = 0x3;
	public const uint PIPE_REJECT_REMOTE_CLIENTS = 0x8;
	public const uint PIPE_UNLIMITED_INSTANCES = 255;

	// SECURITY_SQOS_PRESENT with SECURITY_IDENTIFICATION: the server may learn who connects and may not act as it.
	public const uint SECURITY_IDENTIFICATION = 0x00100000 | 0x00010000;

	public const int ERROR_IO_PENDING = 997;
	public const int ERROR_PIPE_CONNECTED = 535;
	public const int ERROR_PIPE_BUSY = 231;
	public const int ERROR_BROKEN_PIPE = 109;

	[StructLayout(LayoutKind.Sequential)]
	internal struct SidAndAttributes
	{
		public nint Sid;
		public uint Attributes;
	}

	[StructLayout(LayoutKind.Sequential)]
	internal struct SecurityAttributes
	{
		public uint Length;
		public nint Descriptor;
		public int Inherit;
	}

	[StructLayout(LayoutKind.Sequential)]
	internal struct StartupInformation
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
		public nint AttributeList;
	}

	[StructLayout(LayoutKind.Sequential)]
	internal struct ProcessInformation
	{
		public nint Process;
		public nint Thread;
		public uint ProcessId;
		public uint ThreadId;
	}

	[StructLayout(LayoutKind.Sequential)]
	internal struct ExtendedLimits
	{
		public long PerProcessUserTimeLimit;
		public long PerJobUserTimeLimit;
		public uint LimitFlags;
		public nuint MinimumWorkingSetSize;
		public nuint MaximumWorkingSetSize;
		public uint ActiveProcessLimit;
		public nuint Affinity;
		public uint PriorityClass;
		public uint SchedulingClass;
		public ulong ReadOperationCount;
		public ulong WriteOperationCount;
		public ulong OtherOperationCount;
		public ulong ReadTransferCount;
		public ulong WriteTransferCount;
		public ulong OtherTransferCount;
		public nuint ProcessMemoryLimit;
		public nuint JobMemoryLimit;
		public nuint PeakProcessMemoryUsed;
		public nuint PeakJobMemoryUsed;
	}

	[LibraryImport("advapi32.dll", EntryPoint = "LogonUserW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool LogonUser(string user, string? domain, string? password, int logonType, int logonProvider, out SafeAccessTokenHandle token);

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

	[LibraryImport("advapi32.dll", EntryPoint = "SetTokenInformation", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool SetTokenInformation(SafeAccessTokenHandle token, int informationClass, nint information, uint length);

	[LibraryImport("advapi32.dll", EntryPoint = "GetTokenInformation", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool GetTokenInformation(SafeAccessTokenHandle token, int informationClass, Span<byte> information, int length, out int returnLength);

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

	[LibraryImport("advapi32.dll", EntryPoint = "LookupPrivilegeNameW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool LookupPrivilegeName(string? system, in long luid, ref char name, ref int length);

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

	[LibraryImport("advapi32.dll", EntryPoint = "CreateProcessAsUserW", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool CreateProcessAsUser(
		SafeAccessTokenHandle token,
		nint application,
		nint commandLine,
		nint processAttributes,
		nint threadAttributes,
		[MarshalAs(UnmanagedType.Bool)] bool inheritHandles,
		uint flags,
		nint environment,
		nint directory,
		in StartupInformation startup,
		out ProcessInformation process);

	[LibraryImport("kernel32.dll", EntryPoint = "CreateProcessW", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool CreateProcess(
		nint application,
		nint commandLine,
		nint processAttributes,
		nint threadAttributes,
		[MarshalAs(UnmanagedType.Bool)] bool inheritHandles,
		uint flags,
		nint environment,
		nint directory,
		in StartupInformation startup,
		out ProcessInformation process);

	[LibraryImport("kernel32.dll", EntryPoint = "InitializeProcThreadAttributeList", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool InitializeAttributeList(nint list, int count, uint flags, ref nint size);

	[LibraryImport("kernel32.dll", EntryPoint = "UpdateProcThreadAttribute", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool UpdateAttribute(nint list, uint flags, nint attribute, nint value, nint size, nint previous, nint returned);

	[LibraryImport("kernel32.dll", EntryPoint = "DeleteProcThreadAttributeList")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	public static partial void DeleteAttributeList(nint list);

	[LibraryImport("kernel32.dll", EntryPoint = "CloseHandle", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool CloseHandle(nint handle);

	[LibraryImport("kernel32.dll", EntryPoint = "CreateJobObjectW", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	public static partial SafeFileHandle CreateJob(nint attributes, nint name);

	[LibraryImport("kernel32.dll", EntryPoint = "SetInformationJobObject", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool SetJobLimits(SafeFileHandle job, int kind, in ExtendedLimits limits, uint length);

	[LibraryImport("kernel32.dll", EntryPoint = "SetInformationJobObject", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool SetJobRestrictions(SafeFileHandle job, int kind, in uint restrictions, uint length);

	[LibraryImport("kernel32.dll", EntryPoint = "IsProcessInJob", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool IsProcessInJob(nint process, nint job, [MarshalAs(UnmanagedType.Bool)] out bool result);

	// HANDLE_FLAG_INHERIT is the flag 1 of the mask (WinBase.h).
	[LibraryImport("kernel32.dll", EntryPoint = "SetHandleInformation", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool SetHandleInformation(nint handle, uint mask, uint flags);

	// PT_TEMPORARY of userenv.h.
	public const uint PT_TEMPORARY = 0x1;

	[LibraryImport("userenv.dll", EntryPoint = "GetProfileType", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool GetProfileType(out uint flags);

	// JOBOBJECT_BASIC_ACCOUNTING_INFORMATION, class 1: four times, three counts, then the processes that run.
	[LibraryImport("kernel32.dll", EntryPoint = "QueryInformationJobObject", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool QueryJob(SafeFileHandle job, int kind, Span<byte> information, uint length, nint returned);

	[LibraryImport("kernel32.dll", EntryPoint = "TerminateJobObject", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool TerminateJob(SafeFileHandle job, uint exitCode);

	[LibraryImport("kernel32.dll", EntryPoint = "GetExitCodeProcess", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool GetExitCode(SafeProcessHandle process, out uint exitCode);

	[LibraryImport("kernel32.dll", EntryPoint = "DuplicateHandle", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool DuplicateHandle(
		nint sourceProcess,
		SafeHandle source,
		SafeProcessHandle targetProcess,
		out nint target,
		uint access,
		[MarshalAs(UnmanagedType.Bool)] bool inherit,
		uint options);

	[LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	public static partial SafePipeHandle OpenPipe(
		string name,
		uint access,
		uint share,
		in SecurityAttributes attributes,
		uint disposition,
		uint flags,
		nint template);

	[LibraryImport("kernel32.dll", EntryPoint = "CreateNamedPipeW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	public static partial SafePipeHandle CreateNamedPipe(
		string name,
		uint openMode,
		uint pipeMode,
		uint maximumInstances,
		uint outBuffer,
		uint inBuffer,
		uint timeout,
		in SecurityAttributes attributes);

	[LibraryImport("kernel32.dll", EntryPoint = "ConnectNamedPipe", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool ConnectNamedPipe(SafePipeHandle pipe, nint overlapped);

	[LibraryImport("kernel32.dll", EntryPoint = "CancelIoEx", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool CancelIo(SafePipeHandle handle, nint overlapped);

	[LibraryImport("kernel32.dll", EntryPoint = "GetOverlappedResult", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool GetOverlappedResult(SafePipeHandle handle, nint overlapped, out uint transferred, [MarshalAs(UnmanagedType.Bool)] bool wait);

	[LibraryImport("kernel32.dll", EntryPoint = "PeekNamedPipe", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool PeekPipe(SafePipeHandle pipe, nint buffer, uint size, nint read, nint available, nint left);
}
