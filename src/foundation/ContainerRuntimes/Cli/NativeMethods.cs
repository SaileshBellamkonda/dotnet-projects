using Microsoft.Win32.SafeHandles;

namespace GoldBull.ContainerRuntimes.Cli;

/// <summary>
/// The Windows functions that start a process with given standard handles.
/// </summary>
[SupportedOSPlatform("windows")]
internal static partial class NativeMethods
{
	internal const int HANDLE_FLAG_INHERIT = 1;

	internal const uint EXTENDED_STARTUP_INFO_PRESENT = 0x00080000;

	internal const uint CREATE_NO_WINDOW = 0x08000000;

	internal const int STARTF_USE_STD_HANDLES = 0x100;

	internal const int PROC_THREAD_ATTRIBUTE_HANDLE_LIST = 0x00020002;

	internal const uint WAIT_OBJECT0 = 0;

	internal const uint INFINITE = 0xFFFFFFFF;

	[StructLayout(LayoutKind.Sequential)]
	internal struct StartupInfoEx
	{
		public int Size;
		public IntPtr Reserved;
		public IntPtr Desktop;
		public IntPtr Title;
		public int X;
		public int Y;
		public int XSize;
		public int YSize;
		public int XCountChars;
		public int YCountChars;
		public int FillAttribute;
		public int Flags;
		public short ShowWindow;
		public short Reserved2Size;
		public IntPtr Reserved2;
		public IntPtr StandardInput;
		public IntPtr StandardOutput;
		public IntPtr StandardError;
		public IntPtr AttributeList;
	}

	[StructLayout(LayoutKind.Sequential)]
	internal struct ProcessInformation
	{
		public IntPtr Process;
		public IntPtr Thread;
		public int ProcessId;
		public int ThreadId;
	}

	[LibraryImport("kernel32.dll", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	internal static partial bool SetHandleInformation(SafeFileHandle handle, int mask, int flags);

	[LibraryImport("kernel32.dll", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	internal static partial bool InitializeProcThreadAttributeList(IntPtr attributeList, int count, int flags, ref IntPtr size);

	[LibraryImport("kernel32.dll", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	internal static partial bool UpdateProcThreadAttribute(IntPtr attributeList, int flags, IntPtr attribute, IntPtr value, IntPtr size, IntPtr previousValue, IntPtr returnSize);

	[LibraryImport("kernel32.dll")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	internal static partial void DeleteProcThreadAttributeList(IntPtr attributeList);

	[LibraryImport("kernel32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	internal static partial bool CreateProcessW(
		string? applicationName,
		char[] commandLine,
		IntPtr processAttributes,
		IntPtr threadAttributes,
		[MarshalAs(UnmanagedType.Bool)] bool inheritHandles,
		uint creationFlags,
		IntPtr environment,
		string? currentDirectory,
		ref StartupInfoEx startupInfo,
		out ProcessInformation processInformation);

	[LibraryImport("kernel32.dll", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	internal static partial uint WaitForSingleObject(SafeProcessHandle handle, uint milliseconds);

	[LibraryImport("kernel32.dll", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	internal static partial bool GetExitCodeProcess(SafeProcessHandle process, out int exitCode);
}
