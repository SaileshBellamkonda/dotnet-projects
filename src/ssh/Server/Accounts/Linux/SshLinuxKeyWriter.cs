// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;

using GoldBull.Ssh.Keys;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Server.Accounts.Linux;

/// <summary>Writes the key files of one user, below the home folder of that user only.</summary>
/// <remarks>
/// <para>
/// A folder is reached as <see cref="SshLinuxKeyFileAccess"/> reaches it, so no link is followed and nothing outside the
/// home folder is written. A missing folder below the home folder is made with mode 0700. New content is written to a new
/// file of mode 0600, made with O_EXCL in the folder of the target, flushed, and put in place with renameat(2) relative to
/// that folder; then the folder is flushed. Writers of one file wait for each other with a flock(2) lock on a file beside
/// it. The descriptors are those of the walk, so a folder swapped after it was checked changes nothing.
/// </para>
/// <para>
/// The calls, flags and errors are those of the manual pages openat(2), mkdirat(2), rename(2), unlink(2), fsync(2),
/// flock(2), fchmod(2), umask(2) and errno(3). The numbers are those of the headers asm-generic/fcntl.h (the open flags
/// and the lock operations) and asm-generic/errno-base.h.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("linux")]
internal sealed partial class SshLinuxKeyWriter : ISshKeyFileAccess
{
	private const int WRITE_ONLY = 1;
	private const int READ_WRITE = 2;
	private const int CREATE = 0x40;
	private const int EXCLUSIVE = 0x80;

	private const uint FOLDER_MODE = 0x1C0;
	private const uint FILE_MODE = 0x180;
	private const uint OWNER_MASK = 0x3F;

	private const int LOCK_EXCLUSIVE = 2;
	private const int LOCK_NO_WAIT = 4;

	private const int EAGAIN = 11;
	private const int EEXIST = 17;

	private static readonly TimeSpan Retry = TimeSpan.FromMilliseconds(20);

	private readonly SshLinuxKeyFileAccess _read;
	private readonly uint _user;
	private readonly string _home;

	/// <summary>Initializes a new instance of the <see cref="SshLinuxKeyWriter"/> class.</summary>
	/// <param name="user">The user whose files are written; the process runs as that user.</param>
	/// <param name="home">The resolved path of the home folder, which has to be there.</param>
	public SshLinuxKeyWriter(uint user, string home)
	{
		ArgumentException.ThrowIfNullOrEmpty(home);
		_user = user;
		_home = home.TrimEnd('/');
		_read = new SshLinuxKeyFileAccess(user);
	}

	/// <summary>Has what this process makes be for its owner only.</summary>
	public static void RestrictNewFiles() => _ = Umask(OWNER_MASK);

	/// <inheritdoc />
	/// <exception cref="SshKeyException">Thrown when a folder or the file is refused or cannot be opened.</exception>
	public ValueTask<Stream?> OpenReadAsync(string path, CancellationToken cancellationToken = default) =>
		_read.OpenReadAsync(path, cancellationToken);

	/// <inheritdoc />
	/// <exception cref="SshKeyException">Thrown when a folder or the lock file is refused.</exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller disposes the lock it is given.")]
	public async ValueTask<IAsyncDisposable> LockAsync(string path, CancellationToken cancellationToken = default)
	{
		(SafeFileHandle folder, string name) = Folder(path, make: true);
		SafeFileHandle gate;

		using (folder)
		{
			int flags = READ_WRITE | CREATE | SshLinuxKeyFileAccess.NoFollow | SshLinuxKeyFileAccess.NON_BLOCKING
				| SshLinuxKeyFileAccess.NO_CONTROLLING_TERMINAL | SshLinuxKeyFileAccess.CLOSE_ON_EXEC;
			gate = SshLinuxKeyFileAccess.Handle(SshLinuxKeyFileAccess.OpenIn(folder, name + ".lock", flags, FILE_MODE), path)
				?? throw SshLinuxKeyFileAccess.Unsafe($"'{path}' cannot be locked.");
		}

		try
		{
			_read.Check(gate, path + ".lock", SshLinuxKeyFileAccess.REGULAR);

			while (Flock(gate, LOCK_EXCLUSIVE | LOCK_NO_WAIT) != 0)
			{
				int error = Marshal.GetLastPInvokeError();

				if (error != EAGAIN)
				{
					throw Failed($"'{path}' cannot be locked", error);
				}

				await Task.Delay(Retry, cancellationToken).ConfigureAwait(false);
			}

			// Closing the descriptor releases the lock.
			return new FileStream(gate, FileAccess.ReadWrite);
		}
		catch
		{
			gate.Dispose();

			throw;
		}
	}

	/// <inheritdoc />
	/// <exception cref="SshKeyException">Thrown when the file is refused or cannot be written.</exception>
	public async ValueTask ReplaceAsync(string path, ReadOnlyMemory<byte> content, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		(SafeFileHandle folder, string name) = Folder(path, make: false);

		using (folder)
		{
			RefuseTarget(folder, name, path);
			string temporary = $"{name}.{Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8))}.tmp";
			int flags = WRITE_ONLY | CREATE | EXCLUSIVE | SshLinuxKeyFileAccess.NoFollow | SshLinuxKeyFileAccess.CLOSE_ON_EXEC;
			SafeFileHandle file = SshLinuxKeyFileAccess.Handle(SshLinuxKeyFileAccess.OpenIn(folder, temporary, flags, FILE_MODE), path)
				?? throw SshLinuxKeyFileAccess.Unsafe($"'{path}' cannot be written.");
			bool renamed = false;

			try
			{
				using (file)
				{
					if (ChangeMode(file, FILE_MODE) != 0)
					{
						throw Failed($"The mode of '{path}' cannot be set", Marshal.GetLastPInvokeError());
					}

					await RandomAccess.WriteAsync(file, content, 0, cancellationToken).ConfigureAwait(false);
					RandomAccess.FlushToDisk(file);
				}

				if (InFolder(folder, held => RenameAt(held, temporary, held, name)) != 0)
				{
					throw Failed($"'{path}' cannot be replaced", Marshal.GetLastPInvokeError());
				}

				renamed = true;
			}
			catch (IOException exception)
			{
				throw new SshKeyException($"'{path}' cannot be written.", exception);
			}
			finally
			{
				if (!renamed)
				{
					_ = InFolder(folder, held => UnlinkAt(held, temporary, 0));
				}
			}

			Flush(folder, path);
		}
	}

	/// <summary>Makes a folder for its owner only; one that is there already is left as it is.</summary>
	/// <exception cref="SshKeyException">Thrown when the folder cannot be made.</exception>
	internal static void MakeFolder(SafeFileHandle parent, string name, string path)
	{
		if (InFolder(parent, held => MakeDirectoryAt(held, name, FOLDER_MODE)) != 0)
		{
			int error = Marshal.GetLastPInvokeError();

			if (error != EEXIST)
			{
				throw Failed($"'{path}' cannot be made", error);
			}
		}
	}

	private (SafeFileHandle Folder, string Name) Folder(string path, bool make)
	{
		ArgumentException.ThrowIfNullOrEmpty(path);

		return !path.StartsWith(_home + "/", StringComparison.Ordinal)
			? throw SshLinuxKeyFileAccess.Unsafe($"'{path}' is not below the home folder.")
			: _read.OpenFolder(path, make ? _home : null) ?? throw SshLinuxKeyFileAccess.Unsafe($"The folder of '{path}' is not there.");
	}

	// A link, what is not a regular file, and a file of another user are not replaced.
	private void RefuseTarget(SafeFileHandle folder, string name, string path)
	{
		int flags = SshLinuxKeyFileAccess.PATH_ONLY | SshLinuxKeyFileAccess.NoFollow | SshLinuxKeyFileAccess.CLOSE_ON_EXEC;
		using SafeFileHandle? target = SshLinuxKeyFileAccess.Handle(SshLinuxKeyFileAccess.OpenIn(folder, name, flags), path);

		if (target is null)
		{
			return;
		}

		_read.Check(target, path, SshLinuxKeyFileAccess.REGULAR);
		Span<byte> status = stackalloc byte[SshLinuxKeyFileAccess.STATUS_LENGTH];

		if (SshLinuxKeyFileAccess.Status(target, "", SshLinuxKeyFileAccess.EMPTY_PATH, SshLinuxKeyFileAccess.STATUS_USER, status) != 0
			|| BinaryPrimitives.ReadUInt32LittleEndian(status[SshLinuxKeyFileAccess.USER_AT..]) != _user)
		{
			throw SshLinuxKeyFileAccess.Unsafe($"'{path}' belongs to another user.");
		}
	}

	// A descriptor of a walk is for lookups only; the folder is opened again through it to be flushed.
	private static void Flush(SafeFileHandle folder, string path)
	{
		using SafeFileHandle readable = SshLinuxKeyFileAccess.Handle(
			SshLinuxKeyFileAccess.OpenIn(folder, ".", SshLinuxKeyFileAccess.READ_ONLY | SshLinuxKeyFileAccess.CLOSE_ON_EXEC), path)
			?? throw SshLinuxKeyFileAccess.Unsafe($"The folder of '{path}' cannot be opened.");

		if (Synchronize(readable) != 0)
		{
			throw Failed($"The folder of '{path}' cannot be flushed", Marshal.GetLastPInvokeError());
		}
	}

	private static int InFolder(SafeFileHandle folder, Func<int, int> call)
	{
		bool held = false;

		try
		{
			folder.DangerousAddRef(ref held);

			return call((int)folder.DangerousGetHandle());
		}
		finally
		{
			if (held)
			{
				folder.DangerousRelease();
			}
		}
	}

	private static SshKeyException Failed(string what, int error) => new($"{what}: {Marshal.GetPInvokeErrorMessage(error)}.");

	[LibraryImport("libc", EntryPoint = "mkdirat", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int MakeDirectoryAt(int folder, string name, uint mode);

	[LibraryImport("libc", EntryPoint = "renameat", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int RenameAt(int oldFolder, string oldName, int newFolder, string newName);

	[LibraryImport("libc", EntryPoint = "unlinkat", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int UnlinkAt(int folder, string name, int flags);

	[LibraryImport("libc", EntryPoint = "fchmod", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int ChangeMode(SafeFileHandle file, uint mode);

	[LibraryImport("libc", EntryPoint = "fsync", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int Synchronize(SafeFileHandle file);

	[LibraryImport("libc", EntryPoint = "flock", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int Flock(SafeFileHandle file, int operation);

	[LibraryImport("libc", EntryPoint = "umask")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial uint Umask(uint mask);
}
