// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>The calls of Windows that open what a name stands for without following it, which .NET does not give.</summary>
/// <remarks>
/// <para>
/// The numbers are those Microsoft Learn gives: "Access Mask" ([MS-DTYP] 2.4.3), "File Access Rights Constants",
/// "CreateFileW" for sharing, disposition and flags, "File Attribute Constants", "Reparse Tags" ([MS-FSCC] 2.1.2.1),
/// "MoveFileExW", "CreateSymbolicLinkW", "FILE_INFO_BY_HANDLE_CLASS" and "System Error Codes".
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal static partial class SshSftpWindows
{
	public const uint GENERIC_READ = 0x8000_0000;
	public const uint GENERIC_WRITE = 0x4000_0000;
	public const uint DELETE = 0x0001_0000;
	public const uint READ_CONTROL = 0x0002_0000;
	public const uint SYNCHRONIZE = 0x0010_0000;
	public const uint LIST_FOLDER = 0x1;
	public const uint APPEND_DATA = 0x4;
	public const uint WRITE_EXTENDED = 0x10;
	public const uint READ_ATTRIBUTES = 0x80;
	public const uint WRITE_ATTRIBUTES = 0x100;

	public const uint SHARE_READ = 0x1;
	public const uint SHARE_WRITE = 0x2;
	public const uint SHARE_ALL = 0x7;

	public const uint CREATE_NEW = 1;
	public const uint OPEN_EXISTING = 3;
	public const uint OPEN_ALWAYS = 4;

	public const uint NORMAL = 0x80;
	public const uint BACKUP_SEMANTICS = 0x0200_0000;
	public const uint OPEN_REPARSE_POINT = 0x0020_0000;
	public const uint DELETE_ON_CLOSE = 0x0400_0000;

	public const uint READ_ONLY = 0x1;
	public const uint FOLDER = 0x10;
	public const uint REPARSE_POINT = 0x400;

	public const uint TAG_SYMBOLIC_LINK = 0xA000_000C;
	public const uint TAG_JUNCTION = 0xA000_0003;

	public const uint REPLACE_EXISTING = 0x1;
	public const uint LINK_TO_FOLDER = 0x1;
	public const uint UNPRIVILEGED_LINK = 0x2;

	public const int ERROR_FILE_NOT_FOUND = 2;
	public const int ERROR_PATH_NOT_FOUND = 3;
	public const int ERROR_ALREADY_EXISTS = 183;

	// The class of GetFileInformationByHandleEx that gives the attributes and the reparse tag.
	private const int ATTRIBUTE_TAG = 9;

	public static SshSftpException LastFailure() => Failure(Marshal.GetLastPInvokeError());

	public static SshSftpException Failure(int error) => SshSftpDiskFailure.Of(error switch
	{
		ERROR_FILE_NOT_FOUND or ERROR_PATH_NOT_FOUND => SshSftpStatusCode.NoSuchFile,
		// Access denied and a privilege that is not held.
		5 or 1314 => SshSftpStatusCode.PermissionDenied,
		// The file exists.
		80 or ERROR_ALREADY_EXISTS => SshSftpStatusCode.FileAlreadyExists,
		// The folder is not empty.
		145 => SshSftpStatusCode.DirectoryNotEmpty,
		// The directory name is invalid.
		267 => SshSftpStatusCode.NotADirectory,
		// An invalid name, or one too long.
		123 or 206 => SshSftpStatusCode.InvalidFilename,
		// The disk is full.
		112 => SshSftpStatusCode.NoSpaceOnFilesystem,
		// The disk quota is used up.
		1295 => SshSftpStatusCode.QuotaExceeded,
		// The medium is write protected.
		19 => SshSftpStatusCode.WriteProtect,
		// Not the same device, and not supported.
		17 or 50 => SshSftpStatusCode.OperationUnsupported,
		// An incorrect parameter.
		87 => SshSftpStatusCode.InvalidParameter,
		_ => SshSftpStatusCode.Failure,
	});

	public static SafeFileHandle Require(SafeFileHandle handle)
	{
		if (!handle.IsInvalid)
		{
			return handle;
		}

		int error = Marshal.GetLastPInvokeError();
		handle.Dispose();

		throw Failure(error);
	}

	public static void Require(bool succeeded)
	{
		if (!succeeded)
		{
			throw LastFailure();
		}
	}

	public static HandleInformation Information(SafeFileHandle file)
	{
		Require(GetFileInformationByHandle(file, out HandleInformation information));

		return information;
	}

	public static uint ReparseTag(SafeFileHandle file)
	{
		Require(GetFileInformationByHandleEx(file, ATTRIBUTE_TAG, out TagInformation information, (uint)Marshal.SizeOf<TagInformation>()));

		return information.ReparseTag;
	}

	/// <summary>Gets the full path of what is open, every link on the way followed and every name as the disk spells it.</summary>
	public static string FinalPath(SafeFileHandle file)
	{
		char[] path = new char[32768];
		uint length = GetFinalPathNameByHandle(file, path, (uint)path.Length, 0);

		return length > 0 && length < path.Length ? new string(path, 0, (int)length) : throw LastFailure();
	}

	[LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	public static partial SafeFileHandle CreateFile(string path, uint access, uint share, nint security, uint disposition, uint flags, nint template);

	[LibraryImport("kernel32.dll", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	public static partial SafeFileHandle ReOpenFile(SafeFileHandle file, uint access, uint share, uint flags);

	[LibraryImport("kernel32.dll", EntryPoint = "CreateDirectoryW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool CreateFolder(string path, nint security);

	[LibraryImport("kernel32.dll", EntryPoint = "MoveFileExW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool Move(string from, string to, uint flags);

	[LibraryImport("kernel32.dll", EntryPoint = "CreateHardLinkW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool CreateHardLink(string path, string existing, nint security);

	[LibraryImport("kernel32.dll", EntryPoint = "CreateSymbolicLinkW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.U1)]
	public static partial bool CreateSymbolicLink(string path, string target, uint flags);

	[LibraryImport("kernel32.dll", EntryPoint = "DeleteFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool DeleteFile(string path);

	[LibraryImport("kernel32.dll", EntryPoint = "RemoveDirectoryW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool RemoveFolder(string path);

	[LibraryImport("kernel32.dll", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool GetFileInformationByHandle(SafeFileHandle file, out HandleInformation information);

	[LibraryImport("kernel32.dll", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool GetFileInformationByHandleEx(SafeFileHandle file, int kind, out TagInformation information, uint size);

	[LibraryImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	private static partial uint GetFinalPathNameByHandle(SafeFileHandle file, [Out] char[] path, uint length, uint flags);

	/// <summary>BY_HANDLE_FILE_INFORMATION; every field is 32 bits wide.</summary>
	[StructLayout(LayoutKind.Sequential)]
	public struct HandleInformation
	{
		public uint Attributes;
		public uint CreationLow;
		public uint CreationHigh;
		public uint AccessLow;
		public uint AccessHigh;
		public uint WriteLow;
		public uint WriteHigh;
		public uint Volume;
		public uint SizeHigh;
		public uint SizeLow;
		public uint Links;
		public uint IndexHigh;
		public uint IndexLow;
	}

	/// <summary>FILE_ATTRIBUTE_TAG_INFO.</summary>
	[StructLayout(LayoutKind.Sequential)]
	public struct TagInformation
	{
		public uint Attributes;
		public uint ReparseTag;
	}
}
