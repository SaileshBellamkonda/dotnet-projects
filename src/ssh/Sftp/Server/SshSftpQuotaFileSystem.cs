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
/// removing a name frees the size it showed. Files, links and folders are entries, and each counts once. A growth is
/// counted before it is made, and given back when it fails. <see cref="SshSftpQuotaGates"/> says which changes of a
/// user wait for each other.
/// </para>
/// <para>
/// The size that a removal or a new size frees is read from the open file where one can be opened. A file that another
/// user of the same folder or another program of the host changes is counted no better than it was seen, and one that is
/// written through two names at once can be counted for more than it holds.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed partial class SshSftpQuotaFileSystem(ISshSftpFileSystem inner, SshSftpQuota quota) : ISshSftpFileSystem
{
	/// <summary>Gets the file system that is counted.</summary>
	public ISshSftpFileSystem Inner => inner;

	/// <summary>Sets the token of the session.</summary>
	public CancellationToken Session
	{
		set => quota.Session = value;
	}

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

		(IDisposable held, SshSftpAttributes? before) = await HoldForSizeAsync(
			path, truncates ? 0 : long.MaxValue, cancellationToken).ConfigureAwait(false);
		using IDisposable scope = held;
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

		long wanted = (long)Math.Min(size, long.MaxValue);
		(IDisposable held, SshSftpAttributes? named) = await HoldForSizeAsync(path, wanted, cancellationToken).ConfigureAwait(false);
		using IDisposable scope = held;
		ISshSftpFile? file = await TryOpenAsync(path, named, SshSftpAccessModes.Write, cancellationToken).ConfigureAwait(false);

		if (file is null)
		{
			await ResizeAsync(
				await inner.GetAttributesAsync(path, cancellationToken).ConfigureAwait(false),
				wanted,
				() => inner.SetAttributesAsync(path, attributes, cancellationToken),
				() => inner.GetAttributesAsync(path, CancellationToken.None),
				cancellationToken).ConfigureAwait(false);

			return;
		}

		await using (file.ConfigureAwait(false))
		{
			await ResizeAsync(
				await file.GetAttributesAsync(cancellationToken).ConfigureAwait(false),
				wanted,
				() => file.SetAttributesAsync(new SshSftpAttributes { Size = size }, cancellationToken),
				() => file.GetAttributesAsync(CancellationToken.None),
				cancellationToken).ConfigureAwait(false);
		}

		// The rest of what was asked, after the size.
		SshSftpAttributes rest = attributes with { Size = null };

		if (rest != new SshSftpAttributes { Type = rest.Type })
		{
			await inner.SetAttributesAsync(path, rest, cancellationToken).ConfigureAwait(false);
		}
	}

	public async ValueTask RemoveFileAsync(string path, CancellationToken cancellationToken = default)
	{
		using IDisposable held = await quota.HoldNamesAsync(cancellationToken, path).ConfigureAwait(false);
		SshSftpAttributes? named = await FindAsync(path, cancellationToken).ConfigureAwait(false);
		await quota.HoldAsync(0, 0, cancellationToken).ConfigureAwait(false);
		ISshSftpFile? file = await TryOpenAsync(path, named, SshSftpAccessModes.Read, cancellationToken).ConfigureAwait(false);
		SshSftpAttributes? gone;

		try
		{
			SshSftpAttributes? before = await HeldByAsync(file, named).ConfigureAwait(false);
			await inner.RemoveFileAsync(path, cancellationToken).ConfigureAwait(false);

			// What it held when it went, where the open file still says.
			gone = await HeldByAsync(file, before).ConfigureAwait(false);
		}
		finally
		{
			if (file is not null)
			{
				await file.DisposeAsync().ConfigureAwait(false);
			}
		}

		if (gone is not null)
		{
			await quota.FreeAsync(BytesOf(gone), 1).ConfigureAwait(false);
		}
	}

	public async ValueTask CreateDirectoryAsync(string path, SshSftpAttributes attributes, CancellationToken cancellationToken = default)
	{
		using IDisposable held = await quota.HoldNamesAsync(cancellationToken, path).ConfigureAwait(false);
		await AddNameAsync(0, () => inner.CreateDirectoryAsync(path, attributes, cancellationToken), cancellationToken).ConfigureAwait(false);
	}

	public async ValueTask RemoveDirectoryAsync(string path, CancellationToken cancellationToken = default)
	{
		using IDisposable held = await quota.HoldNamesAsync(cancellationToken, path).ConfigureAwait(false);
		SshSftpAttributes? before = await FindAsync(path, cancellationToken).ConfigureAwait(false);
		await quota.HoldAsync(0, 0, cancellationToken).ConfigureAwait(false);
		await inner.RemoveDirectoryAsync(path, cancellationToken).ConfigureAwait(false);

		if (before is not null)
		{
			await quota.FreeAsync(0, 1).ConfigureAwait(false);
		}
	}

	// What a rename replaces is freed.
	public async ValueTask RenameAsync(string oldPath, string newPath, SshSftpRenameOptions options, CancellationToken cancellationToken = default)
	{
		using IDisposable held = await quota.HoldNamesAsync(cancellationToken, oldPath, newPath).ConfigureAwait(false);
		SshSftpAttributes? replaced = oldPath == newPath ? null : await FindAsync(newPath, cancellationToken).ConfigureAwait(false);
		await quota.HoldAsync(0, 0, cancellationToken).ConfigureAwait(false);

		try
		{
			await inner.RenameAsync(oldPath, newPath, options, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (replaced is null && oldPath != newPath && MayLeaveBoth(exception))
		{
			await CountLeftNameAsync(oldPath, newPath).ConfigureAwait(false);

			throw;
		}

		// Two names of one file are left as they are by some systems, and then nothing was replaced.
		if (replaced is not null && await FindAsync(oldPath, cancellationToken).ConfigureAwait(false) is null)
		{
			await quota.FreeAsync(BytesOf(replaced), 1).ConfigureAwait(false);
		}
	}

	public ValueTask<string> ReadLinkAsync(string path, CancellationToken cancellationToken = default) => inner.ReadLinkAsync(path, cancellationToken);

	// A symbolic link is a file that holds no bytes.
	public async ValueTask CreateSymbolicLinkAsync(string linkPath, string targetPath, CancellationToken cancellationToken = default)
	{
		using IDisposable held = await quota.HoldNamesAsync(cancellationToken, linkPath).ConfigureAwait(false);
		await AddNameAsync(0, () => inner.CreateSymbolicLinkAsync(linkPath, targetPath, cancellationToken), cancellationToken).ConfigureAwait(false);
	}

	public async ValueTask CreateHardLinkAsync(string newPath, string existingPath, CancellationToken cancellationToken = default)
	{
		// From here a write through either name counts for both.
		using IDisposable alone = await quota.AloneAsync(cancellationToken).ConfigureAwait(false);
		SshSftpAttributes? existing = await FindAsync(existingPath, cancellationToken).ConfigureAwait(false);

		// Without the number of names a file has, a write to it could not be counted for each of them.
		if (existing is { LinkCount: null })
		{
			throw new SshSftpException("A further name cannot be counted.") { Status = SshSftpStatusCode.OperationUnsupported };
		}

		long bytes = existing is null ? 0 : BytesOf(existing);
		await AddNameAsync(bytes, () => inner.CreateHardLinkAsync(newPath, existingPath, cancellationToken), cancellationToken).ConfigureAwait(false);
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

	/// <summary>Refuses a content of a length that the quota has no room for, before any of it is written.</summary>
	/// <exception cref="SshSftpException">
	/// Thrown with <see cref="SshSftpStatusCode.QuotaExceeded"/> when it would pass a limit.
	/// </exception>
	public async ValueTask DemandRoomAsync(ISshSftpFile target, long size, CancellationToken cancellationToken)
	{
		SshSftpAttributes before = await target.GetAttributesAsync(cancellationToken).ConfigureAwait(false);
		long was = BytesOf(before);

		if (size > was)
		{
			// Counted and given back, so that a ledger with limits of its own is asked too.
			long growth = Times(size - was, LinksOf(before));
			await quota.HoldAsync(growth, 0, cancellationToken).ConfigureAwait(false);
			await quota.FreeAsync(growth, 0).ConfigureAwait(false);
		}
	}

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

	// Holds what a change of a size needs: the name where nothing can be taken away, and everything of the user where
	// something can, since a write under way through another name of the file would be freed before it is there.
	private async ValueTask<(IDisposable Held, SshSftpAttributes? Before)> HoldForSizeAsync(
		string path,
		long size,
		CancellationToken cancellationToken)
	{
		IDisposable held = await quota.HoldNamesAsync(cancellationToken, path).ConfigureAwait(false);

		try
		{
			SshSftpAttributes? before = await FindAsync(path, cancellationToken).ConfigureAwait(false);

			if (before is null || BytesOf(before) <= size)
			{
				return (held, before);
			}
		}
		catch
		{
			held.Dispose();

			throw;
		}

		held.Dispose();
		held = await quota.AloneAsync(cancellationToken).ConfigureAwait(false);

		try
		{
			return (held, await FindAsync(path, cancellationToken).ConfigureAwait(false));
		}
		catch
		{
			held.Dispose();

			throw;
		}
	}

	// The same for a file that is open.
	private async ValueTask<IDisposable> HoldForSizeAsync(string path, ISshSftpFile file, long size, CancellationToken cancellationToken)
	{
		IDisposable held = await quota.HoldNamesAsync(cancellationToken, path).ConfigureAwait(false);

		try
		{
			if (BytesOf(await file.GetAttributesAsync(cancellationToken).ConfigureAwait(false)) <= size)
			{
				return held;
			}
		}
		catch
		{
			held.Dispose();

			throw;
		}

		held.Dispose();

		return await quota.AloneAsync(cancellationToken).ConfigureAwait(false);
	}

	// A file to read the size of what is about to change from; null when the name is no regular file or does not open.
	private async ValueTask<ISshSftpFile?> TryOpenAsync(
		string path,
		SshSftpAttributes? named,
		SshSftpAccessModes access,
		CancellationToken cancellationToken)
	{
		if (named?.Type != SshSftpFileType.Regular)
		{
			return null;
		}

		try
		{
			SshSftpOpenRequest request = new() { Disposition = SshSftpOpenDisposition.OpenExisting, Access = access };

			return await inner.OpenFileAsync(path, request, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (IsExpected(exception))
		{
			return null;
		}
	}

	private static async ValueTask<SshSftpAttributes?> HeldByAsync(ISshSftpFile? file, SshSftpAttributes? named)
	{
		if (file is null)
		{
			return named;
		}

		try
		{
			return await file.GetAttributesAsync(CancellationToken.None).ConfigureAwait(false);
		}
		catch (Exception exception) when (IsExpected(exception))
		{
			return named;
		}
	}

	// A rename that found the target there made nothing.
	private static bool MayLeaveBoth(Exception exception) =>
		IsExpected(exception) && exception is not SshSftpException { Status: SshSftpStatusCode.FileAlreadyExists };

	// Where a rename goes by a second name and fails before the first is gone, the file has both. The name is there
	// whether the quota has room for it or not.
	private async ValueTask CountLeftNameAsync(string oldPath, string newPath)
	{
		try
		{
			if (await FindAsync(newPath, CancellationToken.None).ConfigureAwait(false) is { } left
				&& await FindAsync(oldPath, CancellationToken.None).ConfigureAwait(false) is not null)
			{
				await quota.CountAsync(BytesOf(left), 1).ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (IsExpected(exception))
		{
			// What cannot be looked at cannot be counted, and the caller gets the failure of the rename.
		}
	}

	private static bool IsExpected(Exception exception) =>
		exception is SshSftpException or IOException or UnauthorizedAccessException or NotSupportedException;

	// Adds a name, which the caller holds.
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

	// Changes the size of a file whose name the caller holds. When the change fails part way, what the file did not grow to is given back.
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
		catch (Exception exception) when (IsExpected(exception))
		{
			// A file that cannot be looked at keeps what was counted for it, and the caller gets the failure of the change.
		}
	}

	private SshSftpQuota Quota => quota;
}
