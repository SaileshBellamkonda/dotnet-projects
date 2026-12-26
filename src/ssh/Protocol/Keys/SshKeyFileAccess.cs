// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>Reaches key files with the rights of the process.</summary>
/// <remarks>
/// <para>
/// A file or lock file that is a symbolic link is refused, and on Unix one that its group or others can write. On Linux
/// (x64 and Arm64) the file is opened without following a link and without waiting, and anything but a regular file is
/// refused. Elsewhere a link is looked for before the file is opened, so one put there in between is followed, and a
/// named pipe on another Unix blocks the call. Neither the owner of a file nor its folders are checked, links among the
/// folders included: a server that reads the files of its users does that itself, with an
/// <see cref="ISshKeyFileAccess"/> of its own. A file it writes is for its owner only, and so is a folder it makes.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
/// <param name="options">Whether the modes of a file are checked; <see langword="null"/> for the defaults.</param>
public sealed class SshKeyFileAccess(SshKeyStoreOptions? options = null) : ISshKeyFileAccess
{
	private readonly bool _checkPermissions = options?.CheckPermissions ?? true;

	/// <inheritdoc />
	/// <exception cref="SshKeyException">Thrown when the file is refused or cannot be opened.</exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller disposes the stream it is given.")]
	public async ValueTask<Stream?> OpenReadAsync(string path, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(path);
		FileStream stream;

		try
		{
			if (SshKeyFileNative.IsSupported)
			{
				if (SshKeyFileNative.OpenRead(path) is not SafeFileHandle handle)
				{
					return null;
				}

				stream = new FileStream(handle, FileAccess.Read);
			}
			else
			{
				RefuseLink(path);
				stream = await SshOwnerOnlyFile.RetryAsync(
					() => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete),
					cancellationToken).ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
		{
			return null;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			throw new SshKeyException($"'{path}' cannot be read.", exception);
		}

		if (_checkPermissions
			&& !OperatingSystem.IsWindows()
			&& (File.GetUnixFileMode(stream.SafeFileHandle) & (UnixFileMode.GroupWrite | UnixFileMode.OtherWrite)) != 0)
		{
			await stream.DisposeAsync().ConfigureAwait(false);

			throw Unsafe($"'{path}' can be written by its group or by others.");
		}

		return stream;
	}

	/// <inheritdoc />
	/// <exception cref="SshKeyException">Thrown when the lock file is refused or the lock cannot be taken.</exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller disposes the lock it is given.")]
	public async ValueTask<IAsyncDisposable> LockAsync(string path, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(path);

		try
		{
			string folder = Path.GetDirectoryName(Path.GetFullPath(path))!;

			if (OperatingSystem.IsWindows())
			{
				_ = Directory.CreateDirectory(folder);
			}
			else
			{
				_ = Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
			}

			string gate = path + ".lock";

			if (SshKeyFileNative.IsSupported)
			{
				return await LockOnLinuxAsync(gate, cancellationToken).ConfigureAwait(false);
			}

			RefuseLink(gate);

			return await SshOwnerOnlyFile.RetryAsync(
				() => SshOwnerOnlyFile.Open(gate, FileMode.OpenOrCreate, FileShare.None),
				cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			throw new SshKeyException($"'{path}' cannot be changed.", exception);
		}
	}

	/// <inheritdoc />
	/// <exception cref="SshKeyException">Thrown when the file is refused or cannot be written.</exception>
	public async ValueTask ReplaceAsync(string path, ReadOnlyMemory<byte> content, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(path);

		try
		{
			// What appears after the look is replaced by the rename, which follows no link and waits for nothing.
			if (SshKeyFileNative.IsSupported)
			{
				SshKeyFileNative.DemandReplaceable(path);
			}
			else
			{
				RefuseLink(path);
			}

			await SshOwnerOnlyFile.ReplaceAsync(path, content, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			throw new SshKeyException($"'{path}' cannot be changed.", exception);
		}
	}

	[SupportedOSPlatform("linux")]
	private static Task<FileStream> LockOnLinuxAsync(string gate, CancellationToken cancellationToken) =>
		SshOwnerOnlyFile.RetryAsync(() => new FileStream(SshKeyFileNative.Lock(gate), FileAccess.ReadWrite), cancellationToken);

	// A link would be replaced by a file while what it names keeps the key, and may name a file of somebody else.
	private static void RefuseLink(string path)
	{
		if (new FileInfo(path).LinkTarget is not null)
		{
			throw Unsafe($"'{path}' is a symbolic link.");
		}
	}

	private static SshKeyException Unsafe(string message) => new(message) { Failure = SshKeyFailure.UnsafePermissions };
}
