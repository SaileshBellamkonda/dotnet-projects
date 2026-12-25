// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Sftp.Server;

// Specification: draft-ietf-secsh-filexfer-02 sections 6 and 9. A name is only ever used relative to the open folder
// that holds it, reached from the root one name at a time without following a link, so that no rename or link made
// meanwhile can lead elsewhere. What an open handle stands for is named by its entry under /proc/self/fd (proc(5)).
[SupportedOSPlatform("linux")]
internal sealed partial class SshSftpLinuxDisk : ISshSftpDisk
{
	// 0600 and 0700: what is made without a mode is for the account of the server alone.
	private const uint FILE_MODE = 0x180;
	private const uint FOLDER_MODE = 0x1C0;
	private const int LONGEST_TARGET = 4096;
	private const string SELF = ".";

	private readonly string _root;
	private readonly SafeFileHandle _folder;

	public SshSftpLinuxDisk(string root)
	{
		_root = root;
		_folder = SshSftpLinux.Require(SshSftpLinux.Open(root, FolderPath | SshSftpLinux.NoFollow, 0));
	}

	private static int FolderPath => SshSftpLinux.PATH_ONLY | SshSftpLinux.Directory | SshSftpLinux.CLOSE_ON_EXEC;

	private static int ListedFolder => SshSftpLinux.READ_ONLY | SshSftpLinux.Directory | SshSftpLinux.NoFollow | SshSftpLinux.CLOSE_ON_EXEC;

	private static int Entry => SshSftpLinux.PATH_ONLY | SshSftpLinux.NoFollow | SshSftpLinux.CLOSE_ON_EXEC;

	/// <summary>Gets the path of an existing folder with every link in it followed.</summary>
	public static string Canonical(string folder)
	{
		using SafeFileHandle held = SshSftpLinux.Require(SshSftpLinux.Open(folder, FolderPath, 0));
		byte[] target = new byte[LONGEST_TARGET];
		nint length = SshSftpLinux.ReadLink(Held(held), target, target.Length);

		return length is > 0 and < LONGEST_TARGET
			? Encoding.UTF8.GetString(target, 0, (int)length)
			: throw SshSftpLinux.LastFailure();
	}

	public void Dispose() => _folder.Dispose();

	// A part of a path holds no "/", and nothing else is read as something other than it says.
	public bool IsNameAllowed(string name) => !name.Contains('/', StringComparison.Ordinal);

	public SshSftpDiskItem? Find(string[] path)
	{
		if (path.Length == 0)
		{
			return new SshSftpDiskItem(string.Empty, Attributes(Stat(_folder)), IsLink: false);
		}

		using SafeFileHandle folder = Parent(path);

		return TryStat(folder, path[^1]) is { } stat
			? new SshSftpDiskItem(path[^1], Attributes(stat), Kind(stat) == SshSftpFileType.SymbolicLink)
			: null;
	}

	public string ReadLink(string[] path)
	{
		using SafeFileHandle folder = Parent(path);
		byte[] target = new byte[LONGEST_TARGET];
		nint length = SshSftpLinux.ReadLinkAt(folder, path[^1], target, target.Length);

		return length switch
		{
			< 0 => throw SshSftpLinux.LastFailure(),
			LONGEST_TARGET => throw SshSftpDiskFailure.Of(SshSftpStatusCode.InvalidFilename),
			_ => Encoding.UTF8.GetString(target, 0, (int)length),
		};
	}

	public bool IsRooted(string target) => target.StartsWith('/');

	public string[]? BelowRoot(string target)
	{
		if (target == _root)
		{
			return [];
		}

		string prefix = _root.TrimEnd('/') + "/";

		return target.StartsWith(prefix, StringComparison.Ordinal)
			? [.. target[prefix.Length..].Split('/', StringSplitOptions.RemoveEmptyEntries).Where(static name => name != SELF)]
			: null;
	}

	public string RootedTarget(string[] path) => path.Length == 0 ? _root : $"{_root.TrimEnd('/')}/{string.Join('/', path)}";

	public string RelativeTarget(string target) => target;

	public void RemoveFile(string[] path)
	{
		using SafeFileHandle folder = Parent(path);
		SshSftpLinux.Require(SshSftpLinux.UnlinkAt(folder, path[^1], 0));
	}

	public void RemoveFolder(string[] path)
	{
		using SafeFileHandle folder = Parent(path);
		SshSftpLinux.Require(SshSftpLinux.UnlinkAt(folder, path[^1], SshSftpLinux.REMOVE_FOLDER));
	}

	public void MakeFolder(string[] path, SshSftpAttributes attributes)
	{
		DemandSupported(attributes, folder: true);

		using (SafeFileHandle folder = Parent(path))
		{
			SshSftpLinux.Require(SshSftpLinux.MakeFolderAt(folder, path[^1], attributes.Permissions & ALL_BITS ?? FOLDER_MODE));
		}

		// The system takes no set-id bit when it makes a folder, and no other attribute either.
		SshSftpAttributes rest = attributes with
		{
			Size = null,
			Permissions = (attributes.Permissions & SET_ID_BITS) > 0 ? attributes.Permissions : null,
		};

		if (rest.Permissions is not null || SetsMore(rest))
		{
			Change(path, rest);
		}
	}

	public void Move(string[] from, string[] to, bool replace)
	{
		using SafeFileHandle source = Parent(from);
		using SafeFileHandle target = Parent(to);

		if (replace)
		{
			SshSftpLinux.Require(SshSftpLinux.RenameAt(source, from[^1], target, to[^1]));

			return;
		}

		try
		{
			if (SshSftpLinux.RenameAt2(source, from[^1], target, to[^1], SshSftpLinux.NO_REPLACE) == 0)
			{
				return;
			}

			int error = Marshal.GetLastPInvokeError();

			if (error is not (SshSftpLinux.EINVAL or SshSftpLinux.ENOSYS))
			{
				throw SshSftpLinux.Failure(error);
			}
		}
		catch (EntryPointNotFoundException)
		{
			// A C library without the call; the way below does the same for files.
		}

		MoveWithoutReplacing(source, from[^1], target, to[^1]);
	}

	public void MakeSymbolicLink(string[] path, string target)
	{
		using SafeFileHandle folder = Parent(path);
		SshSftpLinux.Require(SshSftpLinux.SymbolicLinkAt(target, folder, path[^1]));
	}

	public void MakeHardLink(string[] path, string[] existing)
	{
		using SafeFileHandle source = Parent(existing);
		SshSftpFileType kind = Kind(TryStat(source, existing[^1]) ?? throw SshSftpDiskFailure.Of(SshSftpStatusCode.NoSuchFile));

		if (kind != SshSftpFileType.Regular)
		{
			throw SshSftpDiskFailure.Denied();
		}

		using SafeFileHandle target = Parent(path);
		SshSftpLinux.Require(SshSftpLinux.LinkAt(source, existing[^1], target, path[^1], 0));
	}

	public SshSftpSpace Space(string[] path)
	{
		using SafeFileHandle held = OpenEntry(path);

		try
		{
			DriveInfo drive = new(Held(held));

			return new SshSftpSpace
			{
				BytesOnDevice = (ulong)drive.TotalSize,
				UnusedBytesOnDevice = (ulong)drive.TotalFreeSpace,
				BytesAvailableToUser = (ulong)drive.TotalSize,
				UnusedBytesAvailableToUser = (ulong)drive.AvailableFreeSpace,
			};
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
		{
			throw SshSftpDiskFailure.Of(SshSftpStatusCode.Failure);
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the handle it is given.")]
	public SafeFileHandle OpenFolder(string[] path)
	{
		if (path.Length == 0)
		{
			return SshSftpLinux.Require(SshSftpLinux.OpenAt(_folder, SELF, ListedFolder, 0));
		}

		using SafeFileHandle folder = Parent(path);

		return SshSftpLinux.Require(SshSftpLinux.OpenAt(folder, path[^1], ListedFolder, 0));
	}

	public IEnumerable<SshSftpEntry> List(SafeFileHandle folder, string[] path)
	{
		EnumerationOptions options = new() { AttributesToSkip = 0, IgnoreInaccessible = false };
		using IEnumerator<string> names = System.IO.Directory.EnumerateFileSystemEntries(Held(folder), "*", options).GetEnumerator();

		while (true)
		{
			string name;

			try
			{
				if (!names.MoveNext())
				{
					yield break;
				}

				name = Path.GetFileName(names.Current);
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				throw SshSftpDiskFailure.Of(SshSftpStatusCode.Failure);
			}

			// One that went meanwhile, or whose name is not text, is left out.
			if (TryStat(folder, name) is { } stat)
			{
				yield return new SshSftpEntry(name, Attributes(stat));
			}
		}
	}

	private static string Held(SafeFileHandle handle) => $"/proc/self/fd/{handle.DangerousGetHandle()}";

	private static void MoveWithoutReplacing(SafeFileHandle source, string from, SafeFileHandle target, string to)
	{
		SshSftpFileType kind = Kind(TryStat(source, from) ?? throw SshSftpDiskFailure.Of(SshSftpStatusCode.NoSuchFile));

		// A second name fails on a target that exists, in one step. A folder cannot have one.
		if (kind != SshSftpFileType.Directory)
		{
			SshSftpLinux.Require(SshSftpLinux.LinkAt(source, from, target, to, 0));
			RemoveMovedName(source, from, target, to);

			return;
		}

		// What another program puts at the new name after this look is replaced; only an empty folder can be.
		if (TryStat(target, to) is not null)
		{
			throw SshSftpDiskFailure.Of(SshSftpStatusCode.FileAlreadyExists);
		}

		SshSftpLinux.Require(SshSftpLinux.RenameAt(source, from, target, to));
	}

	/// <summary>Removes the old name of a file that was given its new one.</summary>
	/// <remarks>
	/// Only when both names still stand for one file: another program can have put something else at either. What is put
	/// at the old name between that look and the removal is removed, which without <c>renameat2</c> cannot be helped.
	/// </remarks>
	/// <exception cref="SshSftpException">Thrown when the names stand for different files.</exception>
	internal static void RemoveMovedName(SafeFileHandle source, string from, SafeFileHandle target, string to)
	{
		// Gone by itself: the file has the new name, which is what was asked.
		if (TryStat(source, from) is not { } old)
		{
			return;
		}

		if (TryStat(target, to) is not { } moved || Identity(old) != Identity(moved))
		{
			throw SshSftpDiskFailure.Of(SshSftpStatusCode.Failure);
		}

		SshSftpLinux.Require(SshSftpLinux.UnlinkAt(source, from, 0));
	}

	// The open folder that holds the last name of a path.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Each is disposed by the next step or by the caller.")]
	private SafeFileHandle Parent(string[] path)
	{
		SafeFileHandle current = SshSftpLinux.Require(SshSftpLinux.OpenAt(_folder, SELF, FolderPath, 0));

		foreach (string name in path.AsSpan(..^1))
		{
			using SafeFileHandle previous = current;
			current = SshSftpLinux.Require(SshSftpLinux.OpenAt(previous, name, FolderPath | SshSftpLinux.NoFollow, 0));
		}

		return current;
	}

	// A handle that stands for what is at a path, without access to what it holds.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the handle it is given.")]
	private SafeFileHandle OpenEntry(string[] path)
	{
		if (path.Length == 0)
		{
			return SshSftpLinux.Require(SshSftpLinux.OpenAt(_folder, SELF, FolderPath, 0));
		}

		using SafeFileHandle folder = Parent(path);

		return SshSftpLinux.Require(SshSftpLinux.OpenAt(folder, path[^1], Entry, 0));
	}
}
