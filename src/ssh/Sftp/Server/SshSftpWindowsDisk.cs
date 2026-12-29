// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Frozen;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Sftp.Server;

// Specification: draft-ietf-secsh-filexfer-02 sections 6 and 9. Every folder on the way to a name is held open without
// leave to delete it, so none can be renamed or removed, and one that holds another cannot be turned into a link, while
// the name is used. A folder that is empty can be turned into a junction while it is held, by who may write its
// attributes, which no share mode keeps out. The name itself is opened as what it is, never as what it points to.
[SupportedOSPlatform("windows")]
internal sealed partial class SshSftpWindowsDisk(string root) : ISshSftpDisk
{
	// Names that are devices whatever folder they are asked for in, with or without an extension: those Microsoft Learn
	// reserves ("Naming Files, Paths, and Namespaces"), and CLOCK$, CONIN$ and CONOUT$, which that page does not list and
	// which are refused on purpose.
	private static readonly FrozenSet<string> Devices = FrozenSet.Create(
		StringComparer.OrdinalIgnoreCase,
		"CON", "PRN", "AUX", "NUL", "CLOCK$", "CONIN$", "CONOUT$",
		"COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "COM¹", "COM²", "COM³",
		"LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "LPT¹", "LPT²", "LPT³");

	/// <summary>Gets the path of an existing folder with every link in it followed.</summary>
	public static string Canonical(string folder)
	{
		using SafeFileHandle held = SshSftpWindows.Require(SshSftpWindows.CreateFile(
			folder, SshSftpWindows.READ_ATTRIBUTES, SshSftpWindows.SHARE_ALL, 0, SshSftpWindows.OPEN_EXISTING, SshSftpWindows.BACKUP_SEMANTICS, 0));

		return SshSftpWindows.FinalPath(held);
	}

	public void Dispose()
	{
		// Folders are held for one operation at a time.
	}

	// A colon names a stream or a drive, a back slash a further part, and a final dot or space is dropped by Windows.
	public bool IsNameAllowed(string name) =>
		name.Length > 0
		&& name[^1] is not ('.' or ' ')
		&& !name.Any(static character => character < ' ' || "<>:\"/\\|?*".Contains(character, StringComparison.Ordinal))
		&& !Devices.Contains(name.Split('.')[0].TrimEnd(' '));

	public SshSftpDiskItem? Find(string[] path)
	{
		using Held held = Hold(path, path.Length - 1);
		using SafeFileHandle? entry = TryOpenEntry(Full(path));

		if (entry is null)
		{
			return null;
		}

		SshSftpWindows.HandleInformation information = SshSftpWindows.Information(entry);
		bool link = (information.Attributes & SshSftpWindows.REPARSE_POINT) != 0;

		// Another kind of redirection is not followed and not served.
		if (link && SshSftpWindows.ReparseTag(entry) is not (SshSftpWindows.TAG_SYMBOLIC_LINK or SshSftpWindows.TAG_JUNCTION))
		{
			throw SshSftpDiskFailure.Denied();
		}

		// As the disk spells it, so that a rule about a folder holds for every way to write its name.
		string name = path.Length == 0 ? string.Empty : Path.GetFileName(SshSftpWindows.FinalPath(entry));

		return new SshSftpDiskItem(name, Attributes(information), link);
	}

	public string ReadLink(string[] path)
	{
		using Held held = Hold(path, path.Length - 1);

		try
		{
			return new FileInfo(Full(path)).LinkTarget ?? throw SshSftpDiskFailure.Of(SshSftpStatusCode.InvalidParameter);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			throw SshSftpDiskFailure.Of(SshSftpStatusCode.Failure);
		}
	}

	public bool IsRooted(string target) => Path.IsPathRooted(target);

	public string[]? BelowRoot(string target)
	{
		string plain = Plain(target);
		string folder = Plain(root).TrimEnd('\\');

		if (plain.TrimEnd('\\').Equals(folder, StringComparison.OrdinalIgnoreCase))
		{
			return [];
		}

		return plain.StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase)
			? [.. plain[(folder.Length + 1)..].Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries).Where(static name => name != ".")]
			: null;
	}

	public string RootedTarget(string[] path) => Plain(Full(path));

	public string RelativeTarget(string target)
	{
		string[] names = target.Split('/', StringSplitOptions.RemoveEmptyEntries);

		// Anything that Windows reads as a root or a drive is refused here, not stored.
		return names.Length > 0 && names.All(name => name is "." or ".." || IsNameAllowed(name))
			? string.Join('\\', names)
			: throw SshSftpDiskFailure.Denied();
	}

	public void RemoveFile(string[] path)
	{
		using Held held = Hold(path, path.Length - 1);
		uint attributes = DemandEntry(Full(path));
		bool folder = (attributes & SshSftpWindows.FOLDER) != 0;
		bool link = (attributes & SshSftpWindows.REPARSE_POINT) != 0;

		if (folder && !link)
		{
			throw SshSftpDiskFailure.Of(SshSftpStatusCode.FileIsADirectory);
		}

		// A link to a folder is removed as a folder is, which removes the link alone.
		SshSftpWindows.Require(folder ? SshSftpWindows.RemoveFolder(Full(path)) : SshSftpWindows.DeleteFile(Full(path)));
	}

	public void RemoveFolder(string[] path)
	{
		using Held held = Hold(path, path.Length - 1);
		uint attributes = DemandEntry(Full(path));

		if ((attributes & SshSftpWindows.FOLDER) == 0 || (attributes & SshSftpWindows.REPARSE_POINT) != 0)
		{
			throw SshSftpDiskFailure.Of(SshSftpStatusCode.NotADirectory);
		}

		SshSftpWindows.Require(SshSftpWindows.RemoveFolder(Full(path)));
	}

	public void MakeFolder(string[] path, SshSftpAttributes attributes)
	{
		DemandSupported(attributes);
		using (Held held = Hold(path, path.Length - 1))
		{
			SshSftpWindows.Require(SshSftpWindows.CreateFolder(Full(path), 0));
		}

		if (attributes.AccessTime is not null || attributes.ModifyTime is not null || attributes.CreateTime is not null)
		{
			Change(path, attributes with { Size = null, Permissions = null });
		}
	}

	public void Move(string[] from, string[] to, bool replace)
	{
		using Held source = Hold(from, from.Length - 1);
		using Held target = Hold(to, to.Length - 1);

		// Without leave to copy: a move to another volume would not be one step.
		SshSftpWindows.Require(SshSftpWindows.Move(Full(from), Full(to), replace ? SshSftpWindows.REPLACE_EXISTING : 0));
	}

	public void MakeSymbolicLink(string[] path, string target)
	{
		using Held held = Hold(path, path.Length - 1);
		// Windows wants to know whether a link leads to a folder.
		string[]? names = IsRooted(target) ? BelowRoot(target) : [.. path[..^1], .. target.Split('\\', StringSplitOptions.RemoveEmptyEntries)];
		uint kind = names is not null && LeadsToFolder(names) ? SshSftpWindows.LINK_TO_FOLDER : 0;

		SshSftpWindows.Require(SshSftpWindows.CreateSymbolicLink(Full(path), target, kind | SshSftpWindows.UNPRIVILEGED_LINK));
	}

	public void MakeHardLink(string[] path, string[] existing)
	{
		using Held source = Hold(existing, existing.Length - 1);
		using Held target = Hold(path, path.Length - 1);
		uint attributes = DemandEntry(Full(existing));

		if ((attributes & (SshSftpWindows.FOLDER | SshSftpWindows.REPARSE_POINT)) != 0)
		{
			throw SshSftpDiskFailure.Denied();
		}

		SshSftpWindows.Require(SshSftpWindows.CreateHardLink(Full(path), Full(existing), 0));
	}

	public SshSftpSpace Space(string[] path)
	{
		using Held held = Hold(path, path.Length - 1);

		try
		{
			DriveInfo drive = new(Path.GetPathRoot(Plain(root))!);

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
			// A share of another machine has no drive to ask.
			throw SshSftpDiskFailure.Of(SshSftpStatusCode.OperationUnsupported);
		}
	}

	// The path without the prefix that turns off what Windows does to names.
	private static string Plain(string path) =>
		path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase) ? @"\\" + path[8..]
		: path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\??\", StringComparison.Ordinal) ? path[4..]
		: path;

	// Nothing past a link is looked at, so what lies outside the folder is told to nobody.
	private bool LeadsToFolder(string[] names)
	{
		List<string> done = [];

		foreach (string name in names.Where(static name => name != "."))
		{
			if (name == "..")
			{
				if (done.Count == 0)
				{
					return false;
				}

				done.RemoveAt(done.Count - 1);

				continue;
			}

			done.Add(name);
			using SafeFileHandle? entry = TryOpenEntry(Full([.. done]));

			if (entry is null
				|| (SshSftpWindows.Information(entry).Attributes & (SshSftpWindows.FOLDER | SshSftpWindows.REPARSE_POINT)) != SshSftpWindows.FOLDER)
			{
				return false;
			}
		}

		return true;
	}

	private string Full(string[] path) => path.Length == 0 ? root : Path.Join(root, string.Join('\\', path));

	// The folder itself and then one folder after another, each checked to be what it was taken for.
	private Held Hold(string[] path, int folders)
	{
		Held held = new();

		try
		{
			string full = root;
			held.Add(HoldFolder(full));

			for (int index = 0; index < folders; index++)
			{
				full = Path.Join(full, path[index]);
				held.Add(HoldFolder(full));
			}
		}
		catch
		{
			held.Dispose();

			throw;
		}

		return held;
	}

	private static SafeFileHandle HoldFolder(string full)
	{
		SafeFileHandle folder = SshSftpWindows.Require(SshSftpWindows.CreateFile(
			full,
			SshSftpWindows.LIST_FOLDER | SshSftpWindows.READ_ATTRIBUTES,
			SshSftpWindows.SHARE_READ | SshSftpWindows.SHARE_WRITE,
			0,
			SshSftpWindows.OPEN_EXISTING,
			SshSftpWindows.BACKUP_SEMANTICS | SshSftpWindows.OPEN_REPARSE_POINT,
			0));

		try
		{
			uint attributes = SshSftpWindows.Information(folder).Attributes;

			if ((attributes & SshSftpWindows.REPARSE_POINT) != 0)
			{
				throw SshSftpDiskFailure.Denied();
			}

			if ((attributes & SshSftpWindows.FOLDER) == 0)
			{
				throw SshSftpDiskFailure.Of(SshSftpStatusCode.NotADirectory);
			}
		}
		catch
		{
			folder.Dispose();

			throw;
		}

		return folder;
	}

	// What a name stands for, a link itself, without access to what it holds; null when there is nothing of that name.
	private static SafeFileHandle? TryOpenEntry(string full)
	{
		SafeFileHandle entry = SshSftpWindows.CreateFile(
			full,
			SshSftpWindows.READ_ATTRIBUTES,
			SshSftpWindows.SHARE_ALL,
			0,
			SshSftpWindows.OPEN_EXISTING,
			SshSftpWindows.BACKUP_SEMANTICS | SshSftpWindows.OPEN_REPARSE_POINT,
			0);

		if (!entry.IsInvalid)
		{
			return entry;
		}

		int error = Marshal.GetLastPInvokeError();
		entry.Dispose();

		return error is SshSftpWindows.ERROR_FILE_NOT_FOUND or SshSftpWindows.ERROR_PATH_NOT_FOUND ? null : throw SshSftpWindows.Failure(error);
	}

	private static uint DemandEntry(string full)
	{
		using SafeFileHandle entry = TryOpenEntry(full) ?? throw SshSftpDiskFailure.Of(SshSftpStatusCode.NoSuchFile);

		return SshSftpWindows.Information(entry).Attributes;
	}

	private sealed class Held : IDisposable
	{
		private readonly List<SafeFileHandle> _folders = [];

		/// <summary>Gets the folder that was added last.</summary>
		public SafeFileHandle Last => _folders[^1];

		public void Add(SafeFileHandle folder) => _folders.Add(folder);

		public void Dispose()
		{
			foreach (SafeFileHandle folder in _folders)
			{
				folder.Dispose();
			}
		}
	}
}
