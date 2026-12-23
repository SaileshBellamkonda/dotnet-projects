// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>A file system that counts what changes in it against the quota of the user.</summary>
/// <remarks>
/// <para>
/// A session with a quota reaches its files through this only, so that requests, copies and what an added extension does
/// are counted alike. The bytes of a user are those of each file name: a write to a file with two names adds twice, and
/// removing a name frees the size it showed. A growth is counted before it is made, and given back when it fails.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class SshSftpQuotaFileSystem(ISshSftpFileSystem inner, SshSftpQuota quota) : ISshSftpFileSystem
{
	/// <summary>Gets the file system that is counted.</summary>
	public ISshSftpFileSystem Inner => inner;

	public string HomeDirectory => inner.HomeDirectory;

	public string TemporaryDirectory => inner.TemporaryDirectory;

	/// <summary>Gets the bytes a file name holds: the size of a regular file, or of one whose type is not known.</summary>
	public static long BytesOf(SshSftpAttributes found) =>
		found.Type is null or SshSftpFileType.Regular or SshSftpFileType.Unknown ? (long)Math.Min(found.Size ?? 0, long.MaxValue) : 0;

	public ValueTask<string> ResolvePathAsync(string path, bool followFinalLink, CancellationToken cancellationToken = default) =>
		inner.ResolvePathAsync(path, followFinalLink, cancellationToken);

	public ValueTask<string?> FindHomeDirectoryAsync(string userName, CancellationToken cancellationToken = default) =>
		inner.FindHomeDirectoryAsync(userName, cancellationToken);

	public async ValueTask<ISshSftpFile> OpenFileAsync(string path, SshSftpOpenRequest request, CancellationToken cancellationToken = default)
	{
		bool mayCreate = request.Disposition is SshSftpOpenDisposition.CreateNew or SshSftpOpenDisposition.CreateOrTruncate
			or SshSftpOpenDisposition.OpenOrCreate;
		bool truncates = request.Disposition is SshSftpOpenDisposition.CreateOrTruncate or SshSftpOpenDisposition.TruncateExisting;

		if (!mayCreate && !truncates)
		{
			return new CountedFile(this, await inner.OpenFileAsync(path, request, cancellationToken).ConfigureAwait(false), path, request.Options);
		}

		await quota.EnterAsync(cancellationToken).ConfigureAwait(false);

		try
		{
			SshSftpAttributes? before = await FindAsync(path, cancellationToken).ConfigureAwait(false);
			long created = before is null && mayCreate ? 1 : 0;
			await quota.HoldAsync(0, created, cancellationToken).ConfigureAwait(false);
			ISshSftpFile file;

			try
			{
				file = await inner.OpenFileAsync(path, request, cancellationToken).ConfigureAwait(false);
			}
			catch
			{
				await quota.FreeAsync(0, created).ConfigureAwait(false);

				throw;
			}

			if (before is not null && truncates)
			{
				await quota.FreeAsync(Times(BytesOf(before), LinksOf(before)), 0).ConfigureAwait(false);
			}

			return new CountedFile(this, file, path, request.Options);
		}
		finally
		{
			quota.Leave();
		}
	}

	public ValueTask<ISshSftpDirectory> OpenDirectoryAsync(string path, CancellationToken cancellationToken = default) =>
		inner.OpenDirectoryAsync(path, cancellationToken);

	public ValueTask<SshSftpAttributes> GetAttributesAsync(string path, CancellationToken cancellationToken = default) =>
		inner.GetAttributesAsync(path, cancellationToken);

	public async ValueTask SetAttributesAsync(string path, SshSftpAttributes attributes, CancellationToken cancellationToken = default)
	{
		if (attributes.Size is not ulong size)
		{
			await inner.SetAttributesAsync(path, attributes, cancellationToken).ConfigureAwait(false);

			return;
		}

		await quota.EnterAsync(cancellationToken).ConfigureAwait(false);

		try
		{
			SshSftpAttributes before = await inner.GetAttributesAsync(path, cancellationToken).ConfigureAwait(false);
			await ResizeAsync(
				before,
				(long)Math.Min(size, long.MaxValue),
				() => inner.SetAttributesAsync(path, attributes, cancellationToken),
				() => inner.GetAttributesAsync(path, CancellationToken.None),
				cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			quota.Leave();
		}
	}

	public async ValueTask RemoveFileAsync(string path, CancellationToken cancellationToken = default)
	{
		await quota.EnterAsync(cancellationToken).ConfigureAwait(false);

		try
		{
			SshSftpAttributes? before = await FindAsync(path, cancellationToken).ConfigureAwait(false);
			await quota.HoldAsync(0, 0, cancellationToken).ConfigureAwait(false);
			await inner.RemoveFileAsync(path, cancellationToken).ConfigureAwait(false);

			if (before is not null)
			{
				await quota.FreeAsync(BytesOf(before), 1).ConfigureAwait(false);
			}
		}
		finally
		{
			quota.Leave();
		}
	}

	public ValueTask CreateDirectoryAsync(string path, SshSftpAttributes attributes, CancellationToken cancellationToken = default) =>
		inner.CreateDirectoryAsync(path, attributes, cancellationToken);

	public ValueTask RemoveDirectoryAsync(string path, CancellationToken cancellationToken = default) =>
		inner.RemoveDirectoryAsync(path, cancellationToken);

	// What a rename replaces is freed.
	public async ValueTask RenameAsync(string oldPath, string newPath, SshSftpRenameOptions options, CancellationToken cancellationToken = default)
	{
		await quota.EnterAsync(cancellationToken).ConfigureAwait(false);

		try
		{
			SshSftpAttributes? replaced = oldPath == newPath ? null : await FindAsync(newPath, cancellationToken).ConfigureAwait(false);
			await quota.HoldAsync(0, 0, cancellationToken).ConfigureAwait(false);
			await inner.RenameAsync(oldPath, newPath, options, cancellationToken).ConfigureAwait(false);

			// Two names of one file are left as they are by some systems, and then nothing was replaced.
			if (replaced is not null && replaced.Type != SshSftpFileType.Directory
				&& await FindAsync(oldPath, cancellationToken).ConfigureAwait(false) is null)
			{
				await quota.FreeAsync(BytesOf(replaced), 1).ConfigureAwait(false);
			}
		}
		finally
		{
			quota.Leave();
		}
	}

	public ValueTask<string> ReadLinkAsync(string path, CancellationToken cancellationToken = default) => inner.ReadLinkAsync(path, cancellationToken);

	// A symbolic link is a file that holds no bytes.
	public async ValueTask CreateSymbolicLinkAsync(string linkPath, string targetPath, CancellationToken cancellationToken = default)
	{
		await quota.EnterAsync(cancellationToken).ConfigureAwait(false);

		try
		{
			await AddNameAsync(0, () => inner.CreateSymbolicLinkAsync(linkPath, targetPath, cancellationToken), cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			quota.Leave();
		}
	}

	public async ValueTask CreateHardLinkAsync(string newPath, string existingPath, CancellationToken cancellationToken = default)
	{
		await quota.EnterAsync(cancellationToken).ConfigureAwait(false);

		try
		{
			SshSftpAttributes? existing = await FindAsync(existingPath, cancellationToken).ConfigureAwait(false);

			// Without the number of names a file has, a write to it could not be counted for each of them.
			if (existing is { LinkCount: null })
			{
				throw new SshSftpException("A further name cannot be counted.") { Status = SshSftpStatusCode.OperationUnsupported };
			}

			long bytes = existing is null ? 0 : BytesOf(existing);
			await AddNameAsync(bytes, () => inner.CreateHardLinkAsync(newPath, existingPath, cancellationToken), cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			quota.Leave();
		}
	}

	// The room is no more than the quota leaves.
	public async ValueTask<SshSftpSpace> GetSpaceAsync(string path, CancellationToken cancellationToken = default)
	{
		SshSftpSpace space = await inner.GetSpaceAsync(path, cancellationToken).ConfigureAwait(false);

		if (quota.Limit.Bytes == long.MaxValue)
		{
			return space;
		}

		SshSftpUsage held = await quota.UsageAsync(cancellationToken).ConfigureAwait(false);
		ulong all = (ulong)quota.Limit.Bytes;
		ulong left = (ulong)Math.Max(0, quota.Limit.Bytes - held.Bytes);

		return new SshSftpSpace
		{
			BytesOnDevice = space.BytesOnDevice,
			UnusedBytesOnDevice = space.UnusedBytesOnDevice,
			BytesAvailableToUser = Math.Min(space.BytesAvailableToUser ?? all, all),
			UnusedBytesAvailableToUser = Math.Min(space.UnusedBytesAvailableToUser ?? left, left),
			BytesPerAllocationUnit = space.BytesPerAllocationUnit,
		};
	}

	// The session closes the file system it opened.
	public ValueTask DisposeAsync() => ValueTask.CompletedTask;

	private static long LinksOf(SshSftpAttributes found) => Math.Max(1, found.LinkCount ?? 1);

	private static long Times(long bytes, long links) => bytes > long.MaxValue / links ? long.MaxValue : bytes * links;

	private async ValueTask<SshSftpAttributes?> FindAsync(string path, CancellationToken cancellationToken)
	{
		try
		{
			return await inner.GetAttributesAsync(path, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (IsMissing(exception))
		{
			return null;
		}
	}

	private static bool IsMissing(Exception exception) => exception switch
	{
		FileNotFoundException or DirectoryNotFoundException => true,
		SshSftpException failure => failure.Status is SshSftpStatusCode.NoSuchFile or SshSftpStatusCode.NoSuchPath,
		_ => false,
	};

	// Adds a file name inside the gate.
	private async ValueTask AddNameAsync(long bytes, Func<ValueTask> add, CancellationToken cancellationToken)
	{
		await quota.HoldAsync(bytes, 1, cancellationToken).ConfigureAwait(false);

		try
		{
			await add().ConfigureAwait(false);
		}
		catch
		{
			await quota.FreeAsync(bytes, 1).ConfigureAwait(false);

			throw;
		}
	}

	// Changes the size of a file inside the gate. When the change fails part way, what the file did not grow to is given back.
	private async ValueTask ResizeAsync(
		SshSftpAttributes before,
		long size,
		Func<ValueTask> change,
		Func<ValueTask<SshSftpAttributes>> look,
		CancellationToken cancellationToken)
	{
		long links = LinksOf(before);
		long was = BytesOf(before);
		long growth = size > was ? Times(size - was, links) : 0;
		await quota.HoldAsync(growth, 0, cancellationToken).ConfigureAwait(false);

		try
		{
			await change().ConfigureAwait(false);
		}
		catch
		{
			await GiveBackAsync(look, was, links, growth).ConfigureAwait(false);

			throw;
		}

		if (size < was)
		{
			await quota.FreeAsync(Times(was - size, links), 0).ConfigureAwait(false);
		}
	}

	private async ValueTask GiveBackAsync(Func<ValueTask<SshSftpAttributes>> look, long was, long links, long growth)
	{
		try
		{
			long reached = BytesOf(await look().ConfigureAwait(false));
			await quota.FreeAsync(growth - Times(Math.Max(0, reached - was), links), 0).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is SshSftpException or IOException or UnauthorizedAccessException or NotSupportedException)
		{
			// A file that cannot be looked at keeps what was counted for it, and the caller gets the failure of the change.
		}
	}

	/// <summary>An open file whose growth is counted.</summary>
	/// <remarks>
	/// <para>
	/// Specification: draft-ietf-secsh-filexfer-02 sections 6.3 and 6.4; draft-ietf-secsh-filexfer-13 section 8.1.1
	/// (delete on close).
	/// </para>
	/// </remarks>
	private sealed class CountedFile(SshSftpQuotaFileSystem files, ISshSftpFile file, string path, SshSftpOpenOptions options) : ISshSftpFile
	{
		public ValueTask<int> ReadAsync(long offset, Memory<byte> buffer, CancellationToken cancellationToken = default) =>
			file.ReadAsync(offset, buffer, cancellationToken);

		public async ValueTask WriteAsync(long offset, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
		{
			await files.Quota.EnterAsync(cancellationToken).ConfigureAwait(false);

			try
			{
				SshSftpAttributes before = await file.GetAttributesAsync(cancellationToken).ConfigureAwait(false);
				long was = BytesOf(before);
				bool appends = (options & (SshSftpOpenOptions.Append | SshSftpOpenOptions.AtomicAppend)) != 0;
				long from = appends ? was : offset;
				long end = from > long.MaxValue - data.Length ? long.MaxValue : from + data.Length;

				await files.ResizeAsync(
					before,
					Math.Max(was, end),
					() => file.WriteAsync(offset, data, cancellationToken),
					() => file.GetAttributesAsync(CancellationToken.None),
					cancellationToken).ConfigureAwait(false);
			}
			finally
			{
				files.Quota.Leave();
			}
		}

		public ValueTask<SshSftpAttributes> GetAttributesAsync(CancellationToken cancellationToken = default) =>
			file.GetAttributesAsync(cancellationToken);

		public async ValueTask SetAttributesAsync(SshSftpAttributes attributes, CancellationToken cancellationToken = default)
		{
			if (attributes.Size is not ulong size)
			{
				await file.SetAttributesAsync(attributes, cancellationToken).ConfigureAwait(false);

				return;
			}

			await files.Quota.EnterAsync(cancellationToken).ConfigureAwait(false);

			try
			{
				SshSftpAttributes before = await file.GetAttributesAsync(cancellationToken).ConfigureAwait(false);
				await files.ResizeAsync(
					before,
					(long)Math.Min(size, long.MaxValue),
					() => file.SetAttributesAsync(attributes, cancellationToken),
					() => file.GetAttributesAsync(CancellationToken.None),
					cancellationToken).ConfigureAwait(false);
			}
			finally
			{
				files.Quota.Leave();
			}
		}

		public ValueTask LockAsync(long offset, long length, SshSftpLockModes modes, CancellationToken cancellationToken = default) =>
			file.LockAsync(offset, length, modes, cancellationToken);

		public ValueTask UnlockAsync(long offset, long length, CancellationToken cancellationToken = default) =>
			file.UnlockAsync(offset, length, cancellationToken);

		// A file that goes when it is closed is freed once its name is seen to be gone.
		public async ValueTask DisposeAsync()
		{
			if ((options & SshSftpOpenOptions.DeleteOnClose) == 0)
			{
				await file.DisposeAsync().ConfigureAwait(false);

				return;
			}

			await files.Quota.EnterAsync(CancellationToken.None).ConfigureAwait(false);

			try
			{
				SshSftpAttributes? before = await files.FindAsync(path, CancellationToken.None).ConfigureAwait(false);
				await files.Quota.HoldAsync(0, 0, CancellationToken.None).ConfigureAwait(false);
				await file.DisposeAsync().ConfigureAwait(false);

				if (before is not null && await files.FindAsync(path, CancellationToken.None).ConfigureAwait(false) is null)
				{
					await files.Quota.FreeAsync(BytesOf(before), 1).ConfigureAwait(false);
				}
			}
			finally
			{
				files.Quota.Leave();
			}
		}
	}

	private SshSftpQuota Quota => quota;
}
