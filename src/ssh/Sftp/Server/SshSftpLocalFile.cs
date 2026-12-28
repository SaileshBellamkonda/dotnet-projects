// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Sftp.Server;

// Specification: draft-ietf-secsh-filexfer-02 sections 6.4 and 6.8; draft-ietf-secsh-filexfer-13 sections 8.2 and 8.8.
// A file opened to append writes at its end whatever the offset, which the system sees to.
internal sealed class SshSftpLocalFile(
	ISshSftpDisk disk,
	SshSftpLockTable locks,
	string user,
	string[] path,
	SafeFileHandle file,
	SshSftpOpenRequest request) : ISshSftpFile
{
	// Where the file is on the disk, once it holds a lock.
	private (ulong Volume, ulong File)? _locked;

	public async ValueTask<int> ReadAsync(long offset, Memory<byte> buffer, CancellationToken cancellationToken = default)
	{
		int total = 0;

		try
		{
			while (total < buffer.Length)
			{
				int read = await RandomAccess.ReadAsync(file, buffer[total..], offset + total, cancellationToken).ConfigureAwait(false);

				if (read == 0)
				{
					break;
				}

				total += read;
			}
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
		{
			throw SshSftpDiskFailure.Of(SshSftpStatusCode.Failure);
		}

		return total;
	}

	public async ValueTask WriteAsync(long offset, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
	{
		try
		{
			await RandomAccess.WriteAsync(file, data, offset, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
		{
			throw SshSftpDiskFailure.Of(SshSftpStatusCode.Failure);
		}
	}

	public ValueTask<SshSftpAttributes> GetAttributesAsync(CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(disk.Describe(file));

	public ValueTask SetAttributesAsync(SshSftpAttributes attributes, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(attributes);
		disk.Change(file, attributes);

		return ValueTask.CompletedTask;
	}

	/// <summary>Gets where the file lies on the disk and its size, which a lock kept elsewhere needs.</summary>
	public ((ulong Volume, ulong File) Place, long Size) Identify() => (disk.Identify(file), (long)(disk.Describe(file).Size ?? 0));

	// Only an advisory lock can be kept: nothing here holds the programs of the host to one.
	public ValueTask LockAsync(long offset, long length, SshSftpLockModes modes, CancellationToken cancellationToken = default)
	{
		if ((modes & SshSftpLockModes.Advisory) == 0 || (modes & ~SshSftpLockModes.Advisory) == 0)
		{
			throw SshSftpDiskFailure.Of(SshSftpStatusCode.OperationUnsupported);
		}

		(ulong Volume, ulong File) place = disk.Identify(file);
		locks.Add(place, user, this, offset, length, (long)(disk.Describe(file).Size ?? 0));
		_locked = place;

		return ValueTask.CompletedTask;
	}

	public ValueTask UnlockAsync(long offset, long length, CancellationToken cancellationToken = default)
	{
		locks.Remove(disk.Identify(file), this, offset, length);

		return ValueTask.CompletedTask;
	}

	public ValueTask DisposeAsync()
	{
		if (_locked is { } place)
		{
			locks.Release(place, this);
			_locked = null;
		}

		if (!file.IsClosed)
		{
			disk.Close(path, file, request);
		}

		return ValueTask.CompletedTask;
	}
}
