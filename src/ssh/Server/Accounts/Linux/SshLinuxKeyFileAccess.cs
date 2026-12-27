// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

using GoldBull.Ssh.Keys;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Server.Accounts.Linux;

/// <summary>Reads the key files of one user, checking every folder on the way and the file as it is opened.</summary>
/// <remarks>
/// <para>
/// The path is walked from <c>/</c> one name at a time with openat(2) and O_NOFOLLOW, which alone covers the last name
/// only. Each folder is held open while the next name is looked up in it, and what was opened is what is examined with
/// statx(2), so that nothing can be put in its place in between. Every folder and the file have to belong to the user or
/// to root and must not be writable by their group or by others, the mask of an access control list included (acl(5)); a
/// symbolic link is refused. The file is opened without waiting (O_NONBLOCK) and has to be a regular file.
/// </para>
/// <para>
/// The calls, flags and errors are those of the manual pages openat(2), statx(2), inode(7), realpath(3) and errno(3). The
/// numbers are those of the headers asm-generic/fcntl.h and linux/fcntl.h (open and AT_ values; on Arm64,
/// arch/arm64/include/uapi/asm/fcntl.h gives O_NOFOLLOW), linux/stat.h (struct statx, its masks and the file types) and
/// asm-generic/errno-base.h and errno.h.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
/// <param name="user">The user whose files are read; root owns folders on the way.</param>
[SupportedOSPlatform("linux")]
internal sealed partial class SshLinuxKeyFileAccess(uint user) : ISshKeyFileAccess
{
	private const int CURRENT_FOLDER = -100;
	internal const int EMPTY_PATH = 0x1000;

	// statx masks and the layout of struct statx: mask at 0, user id at 20, mode at 28.
	private const uint STATX_TYPE = 0x1;
	private const uint STATX_MODE = 0x2;
	internal const uint STATUS_USER = 0x8;
	private const uint WANTED = STATX_TYPE | STATX_MODE | STATUS_USER;
	internal const int STATUS_LENGTH = 256;
	internal const int USER_AT = 20;
	private const int MODE_AT = 28;

	private const int TYPE = 0xF000;
	internal const int FOLDER = 0x4000;
	internal const int REGULAR = 0x8000;
	private const int LINK = 0xA000;
	private const int GROUP_OR_OTHERS_WRITE = 0x12;

	internal const int READ_ONLY = 0;
	internal const int NO_CONTROLLING_TERMINAL = 0x100;
	internal const int NON_BLOCKING = 0x800;
	internal const int CLOSE_ON_EXEC = 0x80000;
	internal const int PATH_ONLY = 0x200000;
	private const int X64_NO_FOLLOW = 0x20000;
	private const int ARM64_NO_FOLLOW = 0x8000;

	internal const int ENOENT = 2;
	private const int ENOTDIR = 20;
	private const int ELOOP = 40;

	internal static int NoFollow => RuntimeInformation.ProcessArchitecture switch
	{
		Architecture.X64 => X64_NO_FOLLOW,
		Architecture.Arm64 => ARM64_NO_FOLLOW,
		_ => throw new PlatformNotSupportedException("Login keys are read on x64 and Arm64 only."),
	};

	/// <summary>Resolves a home folder with realpath(3), so that the walk meets no link on the way to it.</summary>
	/// <param name="homeDirectory">The home folder as the account database holds it.</param>
	/// <returns>The resolved path, or <see langword="null"/> when there is no such folder.</returns>
	/// <exception cref="SshKeyException">Thrown for a path that is not absolute or cannot be resolved.</exception>
	public static string? Resolve(string homeDirectory)
	{
		ArgumentNullException.ThrowIfNull(homeDirectory);

		if (!homeDirectory.StartsWith('/') || homeDirectory.Contains('\0', StringComparison.Ordinal))
		{
			throw Unsafe($"The home folder '{homeDirectory}' is not an absolute path.");
		}

		nint resolved = RealPath(homeDirectory, 0);

		if (resolved == 0)
		{
			int error = Marshal.GetLastPInvokeError();

			return error is ENOENT or ENOTDIR
				? null
				: throw Unsafe($"The home folder '{homeDirectory}' cannot be resolved: {Marshal.GetPInvokeErrorMessage(error)}.");
		}

		try
		{
			return Marshal.PtrToStringUTF8(resolved);
		}
		finally
		{
			Free(resolved);
		}
	}

	/// <inheritdoc />
	/// <exception cref="SshKeyException">Thrown when a folder or the file is refused or cannot be opened.</exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The stream owns the handle and the caller owns the stream.")]
	public ValueTask<Stream?> OpenReadAsync(string path, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(path);
		cancellationToken.ThrowIfCancellationRequested();
		SafeFileHandle? file = Open(path);

		return new ValueTask<Stream?>(file is null ? null : new FileStream(file, FileAccess.Read));
	}

	/// <inheritdoc />
	/// <exception cref="NotSupportedException">Always: <see cref="SshLinuxKeyWriter"/> writes.</exception>
	public ValueTask<IAsyncDisposable> LockAsync(string path, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException("The key files are only read.");

	/// <inheritdoc />
	/// <exception cref="NotSupportedException">Always: the files are only read.</exception>
	public ValueTask ReplaceAsync(string path, ReadOnlyMemory<byte> content, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException("The key files are only read.");

	// Null when a name on the way is not there.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The handle is returned.")]
	private SafeFileHandle? Open(string path)
	{
		if (OpenFolder(path, createBelow: null) is not (SafeFileHandle folder, string name))
		{
			return null;
		}

		using (folder)
		{
			int read = READ_ONLY | NoFollow | NON_BLOCKING | NO_CONTROLLING_TERMINAL | CLOSE_ON_EXEC;

			if (Handle(OpenIn(folder, name, read), path) is not { } file)
			{
				return null;
			}

			try
			{
				Check(file, path, REGULAR);
			}
			catch
			{
				file.Dispose();

				throw;
			}

			return file;
		}
	}

	/// <summary>Walks to the folder that holds a file, checking every folder on the way.</summary>
	/// <param name="path">The absolute path of the file.</param>
	/// <param name="createBelow">
	/// The folder below which a missing folder is made, for its owner only, or <see langword="null"/> to make none.
	/// </param>
	/// <returns>The open folder and the name of the file in it, or <see langword="null"/> when a folder is missing.</returns>
	/// <exception cref="SshKeyException">Thrown when a folder is refused or cannot be opened or made.</exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Each handle is disposed of below or returned.")]
	internal (SafeFileHandle Folder, string Name)? OpenFolder(string path, string? createBelow)
	{
		string[] names = path.Split('/', StringSplitOptions.RemoveEmptyEntries);

		if (!path.StartsWith('/') || path.Contains('\0', StringComparison.Ordinal) || names.Length == 0
			|| Array.Exists(names, static name => name is "." or ".."))
		{
			throw Unsafe($"'{path}' is not a path of a key file.");
		}

		int walk = PATH_ONLY | NoFollow | CLOSE_ON_EXEC;
		SafeFileHandle folder = Handle(OpenAt(CURRENT_FOLDER, "/", walk, 0), "/") ?? throw Unsafe("'/' cannot be opened.");

		try
		{
			Check(folder, "/", FOLDER);
			string reached = "";

			foreach (string name in names.AsSpan(0, names.Length - 1))
			{
				string parent = reached;
				reached = $"{reached}/{name}";
				SafeFileHandle? next = Handle(OpenIn(folder, name, walk), reached);

				if (next is null && createBelow is not null && (parent == createBelow || parent.StartsWith(createBelow + "/", StringComparison.Ordinal)))
				{
					SshLinuxKeyWriter.MakeFolder(folder, name, reached);
					next = Handle(OpenIn(folder, name, walk), reached);
				}

				if (next is null)
				{
					folder.Dispose();

					return null;
				}

				folder.Dispose();
				folder = next;
				Check(folder, reached, FOLDER);
			}

			return (folder, names[^1]);
		}
		catch
		{
			folder.Dispose();

			throw;
		}
	}

	/// <summary>Refuses an open file or folder that is not of the kind asked for or that others than the user can change.</summary>
	internal void Check(SafeFileHandle handle, string path, int kind)
	{
		Span<byte> status = stackalloc byte[STATUS_LENGTH];

		if (Status(handle, "", EMPTY_PATH, WANTED, status) != 0 || (BinaryPrimitives.ReadUInt32LittleEndian(status) & WANTED) != WANTED)
		{
			throw Unsafe($"'{path}' cannot be examined.");
		}

		int mode = BinaryPrimitives.ReadUInt16LittleEndian(status[MODE_AT..]);
		uint owner = BinaryPrimitives.ReadUInt32LittleEndian(status[USER_AT..]);

		if ((mode & TYPE) == LINK)
		{
			throw Unsafe($"'{path}' is a symbolic link.");
		}

		if ((mode & TYPE) != kind)
		{
			throw Unsafe(kind == FOLDER ? $"'{path}' is not a folder." : $"'{path}' is not a regular file.");
		}

		if (owner != user && owner != 0)
		{
			throw Unsafe($"'{path}' belongs to another user.");
		}

		if ((mode & GROUP_OR_OTHERS_WRITE) != 0)
		{
			throw Unsafe($"'{path}' can be written by its group or by others.");
		}
	}

	// Null for a name that is not there; every other error refuses.
	internal static SafeFileHandle? Handle(int descriptor, string path)
	{
		if (descriptor >= 0)
		{
			return new SafeFileHandle(descriptor, ownsHandle: true);
		}

		int error = Marshal.GetLastPInvokeError();

		return error switch
		{
			ENOENT => null,
			ELOOP => throw Unsafe($"'{path}' is a symbolic link."),
			_ => throw Unsafe($"'{path}' cannot be opened: {Marshal.GetPInvokeErrorMessage(error)}."),
		};
	}

	internal static int OpenIn(SafeFileHandle folder, string name, int flags, uint mode = 0)
	{
		bool held = false;

		try
		{
			folder.DangerousAddRef(ref held);

			return OpenAt((int)folder.DangerousGetHandle(), name, flags, mode);
		}
		finally
		{
			if (held)
			{
				folder.DangerousRelease();
			}
		}
	}

	internal static SshKeyException Unsafe(string message) => new(message) { Failure = SshKeyFailure.UnsafePermissions };

	[LibraryImport("libc", EntryPoint = "openat", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int OpenAt(int folder, string name, int flags, uint mode);

	[LibraryImport("libc", EntryPoint = "statx", StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	internal static partial int Status(SafeFileHandle file, string path, int flags, uint mask, Span<byte> status);

	[LibraryImport("libc", EntryPoint = "realpath", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial nint RealPath(string path, nint resolved);

	[LibraryImport("libc", EntryPoint = "free")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial void Free(nint memory);
}
