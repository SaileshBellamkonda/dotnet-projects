// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Server.Terminal;

/// <summary>The Win32 calls that the Windows handler makes.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SupportedOSPlatform("windows")]
internal static partial class SshWindowsNative
{
	public const uint HANDLE_FLAG_INHERIT = 0x1;
	public const uint CREATE_UNICODE_ENVIRONMENT = 0x400;
	public const uint EXTENDED_STARTUPINFO_PRESENT = 0x00080000;
	public const uint CREATE_NO_WINDOW = 0x08000000;
	public const uint STARTF_USESTDHANDLES = 0x100;
	public const nint ATTRIBUTE_HANDLE_LIST = 0x00020002;
	public const nint ATTRIBUTE_JOB_LIST = 0x0002000D;
	public const nint ATTRIBUTE_PSEUDOCONSOLE = 0x00020016;
	public const int JOB_EXTENDED_LIMIT_INFORMATION = 9;
	public const uint JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE = 0x2000;

	[StructLayout(LayoutKind.Sequential)]
	public struct Coordinates
	{
		public short Columns;
		public short Rows;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct StartupInformation
	{
		public uint Size;
		public nint Reserved;
		public nint Desktop;
		public nint Title;
		public uint X;
		public uint Y;
		public uint Width;
		public uint Height;
		public uint Columns;
		public uint Rows;
		public uint FillAttribute;
		public uint Flags;
		public ushort ShowWindow;
		public ushort ReservedSize;
		public nint ReservedData;
		public nint StandardInput;
		public nint StandardOutput;
		public nint StandardError;
		public nint AttributeList;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct ProcessInformation
	{
		public nint Process;
		public nint Thread;
		public uint ProcessId;
		public uint ThreadId;
	}

	// JOBOBJECT_EXTENDED_LIMIT_INFORMATION: the basic limits, the six I/O counters and four memory figures.
	[StructLayout(LayoutKind.Sequential)]
	public struct ExtendedLimits
	{
		public long ProcessUserTime;
		public long JobUserTime;
		public uint LimitFlags;
		public nuint MinimumWorkingSet;
		public nuint MaximumWorkingSet;
		public uint ActiveProcesses;
		public nuint Affinity;
		public uint PriorityClass;
		public uint SchedulingClass;
		public ulong ReadOperations;
		public ulong WriteOperations;
		public ulong OtherOperations;
		public ulong ReadBytes;
		public ulong WriteBytes;
		public ulong OtherBytes;
		public nuint ProcessMemory;
		public nuint JobMemory;
		public nuint PeakProcessMemory;
		public nuint PeakJobMemory;
	}

	/// <summary>With no routine: sets whether this process ignores the interrupt key, which a program it starts inherits.</summary>
	[LibraryImport("kernel32.dll", EntryPoint = "SetConsoleCtrlHandler", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool SetControlHandler(nint routine, [MarshalAs(UnmanagedType.Bool)] bool ignore);

	[LibraryImport("kernel32.dll", EntryPoint = "CreatePipe", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool CreatePipe(out SafeFileHandle read, out SafeFileHandle write, nint attributes, uint size);

	[LibraryImport("kernel32.dll", EntryPoint = "SetHandleInformation", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool SetHandleInformation(SafeFileHandle handle, uint mask, uint flags);

	[LibraryImport("kernel32.dll", EntryPoint = "CreatePseudoConsole")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	public static partial int CreatePseudoConsole(Coordinates size, SafeFileHandle input, SafeFileHandle output, uint flags, out nint console);

	[LibraryImport("kernel32.dll", EntryPoint = "ResizePseudoConsole")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	public static partial int ResizePseudoConsole(SshWindowsPseudoConsole console, Coordinates size);

	[LibraryImport("kernel32.dll", EntryPoint = "ClosePseudoConsole")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	public static partial void ClosePseudoConsole(nint console);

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

	[LibraryImport("kernel32.dll", EntryPoint = "CreateProcessW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool CreateProcess(
		string application,
		nint commandLine,
		nint processAttributes,
		nint threadAttributes,
		[MarshalAs(UnmanagedType.Bool)] bool inheritHandles,
		uint flags,
		nint environment,
		string directory,
		in StartupInformation startup,
		out ProcessInformation process);

	[LibraryImport("kernel32.dll", EntryPoint = "CreateJobObjectW", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	public static partial SafeFileHandle CreateJob(nint attributes, nint name);

	[LibraryImport("kernel32.dll", EntryPoint = "SetInformationJobObject", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool SetJobLimits(SafeFileHandle job, int kind, in ExtendedLimits limits, uint length);

	[LibraryImport("kernel32.dll", EntryPoint = "TerminateJobObject", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool TerminateJob(SafeFileHandle job, uint exitCode);

	[LibraryImport("kernel32.dll", EntryPoint = "TerminateProcess", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool TerminateProcess(SafeFileHandle process, uint exitCode);

	[LibraryImport("kernel32.dll", EntryPoint = "GetExitCodeProcess", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool GetExitCode(SafeFileHandle process, out uint exitCode);

	[LibraryImport("kernel32.dll", EntryPoint = "ReadFile", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool ReadFile(SafeFileHandle file, Span<byte> buffer, uint length, out uint read, nint overlapped);

	[LibraryImport("kernel32.dll", EntryPoint = "WriteFile", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool WriteFile(SafeFileHandle file, ReadOnlySpan<byte> buffer, uint length, out uint written, nint overlapped);

	[LibraryImport("kernel32.dll", EntryPoint = "CancelIoEx", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool CancelIo(SafeFileHandle file, nint overlapped);
}
