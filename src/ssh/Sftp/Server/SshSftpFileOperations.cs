// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Text;

using GoldBull.Ssh.Server.Accounts;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>Carries the operations of a separated server out on a file system, one after the other.</summary>
/// <remarks>
/// <para>
/// In the monitor the file system is the one that enforces; in the process of an account it is the disk. A handle is a
/// number that stands for an open file or folder of this connection only.
/// </para>
/// <para>Specification: draft-ietf-secsh-filexfer-02 sections 6 and 7.</para>
/// </remarks>
/// <param name="files">The file system, which is also <see cref="ISshSftpDescribing"/>. It is disposed of with this.</param>
/// <param name="maximumHandles">The most that may be open.</param>
/// <param name="bandwidth">What the bytes read and written wait for, or <see langword="null"/>.</param>
/// <param name="logger">The logger.</param>
/// <param name="unfollowing">
/// What carries out an operation that asks not to follow a last link, or <see langword="null"/> where
/// <paramref name="files"/> follows none.
/// </param>
/// <param name="quota">In the monitor, the quota that is asked for room before a copy, or <see langword="null"/>.</param>
/// <param name="resolving">
/// In the monitor, what resolves the paths of two open files to compare them, or <see langword="null"/> where
/// <paramref name="files"/> does.
/// </param>
[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "A semaphore holds no handle unless its wait handle is asked for.")]
internal sealed class SshSftpFileOperations(
	ISshSftpFileSystem files,
	int maximumHandles,
	ISshSftpBandwidthSession? bandwidth,
	ILogger logger,
	ISshSftpFileSystem? unfollowing = null,
	SshSftpQuotaFileSystem? quota = null,
	ISshSftpFileSystem? resolving = null) : ISshAccountServiceSession
{
	// Well below what one reply holds, so that names of the longest length fit.
	private const int BATCH = SshAccountServiceLimits.MAXIMUM_REPLY / 4;

	private readonly SemaphoreSlim _turn = new(1, 1);
	private readonly Dictionary<uint, object> _handles = [];
	// Of the open files, as they were asked for.
	private readonly Dictionary<uint, string> _paths = [];
	private uint _issued;
	private bool _disposed;

	public async ValueTask<ReadOnlyMemory<byte>> HandleAsync(ReadOnlyMemory<byte> request, CancellationToken cancellationToken = default)
	{
		await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);

		try
		{
			return _disposed
				? Failed(SshSftpStatusCode.Failure)
				: (await RunAsync(SshSftpAccountRequest.Decode(request), cancellationToken).ConfigureAwait(false)).Encode();
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested && exception is not OutOfMemoryException)
		{
			SshSftpServerLog.RequestFailed(logger, exception.GetType().Name);

			return Failed(StatusOf(exception));
		}
		finally
		{
			_ = _turn.Release();
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "One handle that does not close must not keep the others open.")]
	public async ValueTask DisposeAsync()
	{
		await _turn.WaitAsync().ConfigureAwait(false);

		try
		{
			_disposed = true;

			foreach (object handle in _handles.Values)
			{
				try
				{
					await ((IAsyncDisposable)handle).DisposeAsync().ConfigureAwait(false);
				}
				catch (Exception exception)
				{
					SshSftpServerLog.FileSystemFailed(logger, exception.GetType().Name);
				}
			}

			_handles.Clear();
			await files.DisposeAsync().ConfigureAwait(false);
		}
		finally
		{
			_ = _turn.Release();
		}
	}

	private static SshSftpStatusCode StatusOf(Exception exception) => exception switch
	{
		SshSftpException { Status: SshSftpStatusCode.Ok or SshSftpStatusCode.NoConnection or SshSftpStatusCode.ConnectionLost } => SshSftpStatusCode.Failure,
		SshSftpException known => known.Status,
		UnauthorizedAccessException => SshSftpStatusCode.PermissionDenied,
		FileNotFoundException or DirectoryNotFoundException => SshSftpStatusCode.NoSuchFile,
		NotSupportedException => SshSftpStatusCode.OperationUnsupported,
		_ => SshSftpStatusCode.Failure,
	};

	private ISshSftpFileSystem For(SshSftpAccountRequest asked) =>
		(asked.Flags & SshSftpAccountRequest.NO_FOLLOW) != 0 ? unfollowing ?? files : files;

	private static byte[] Failed(SshSftpStatusCode status) => new SshSftpAccountReply { Status = status }.Encode();

	private static SshSftpAccountReply Entry(string name, SshSftpAttributes attributes) =>
		new() { Entries = [new SshSftpAccountEntry(name, attributes)] };

	private ISshSftpFile OpenFile(uint handle) => _handles.GetValueOrDefault(handle) as ISshSftpFile
		?? throw SshSftpDiskFailure.Of(SshSftpStatusCode.InvalidHandle);

	private uint Keep(object handle)
	{
		uint number = checked(++_issued);
		_handles.Add(number, handle);

		return number;
	}

	private void DemandRoom()
	{
		if (_handles.Count >= maximumHandles)
		{
			throw SshSftpDiskFailure.Of(SshSftpStatusCode.Failure);
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The table keeps the handle and closes it.")]
	private async ValueTask<SshSftpAccountReply> RunAsync(SshSftpAccountRequest asked, CancellationToken cancellationToken)
	{
		SshSftpAccessModes access = (SshSftpAccessModes)asked.Flags;

		switch (asked.Operation)
		{
			case SshSftpAccountOperation.Folders:
				SshSftpSupport support = (files as ISshSftpDeclaredSupport)?.Support ?? new(0, 0, SshSftpOpenOptions.None, 0, 0);

				return new SshSftpAccountReply
				{
					Entries = [new SshSftpAccountEntry(files.HomeDirectory), new SshSftpAccountEntry(files.TemporaryDirectory)],
					Data = SshSftpAccountCoding.Support(support),
				};
			case SshSftpAccountOperation.ResolvePath:
				return await ResolveAsync(asked.Path, asked.Flags != 0, cancellationToken).ConfigureAwait(false);
			case SshSftpAccountOperation.Attributes:
				SshSftpEntry found = await ((ISshSftpDescribing)files).DescribeAsync(asked.Path, asked.Flags != 0, cancellationToken).ConfigureAwait(false);

				return Entry(found.Name, found.Attributes);
			case SshSftpAccountOperation.OpenFile:
				DemandRoom();
				SshSftpOpenDisposition disposition = (SshSftpOpenDisposition)asked.Disposition;

				if (!Enum.IsDefined(disposition))
				{
					throw SshSftpDiskFailure.Of(SshSftpStatusCode.InvalidParameter);
				}

				ISshSftpFile file = await files.OpenFileAsync(
					asked.Path,
					new SshSftpOpenRequest
					{
						Access = access,
						Disposition = disposition,
						Options = (SshSftpOpenOptions)asked.Options,
						Attributes = asked.Attributes,
					},
					cancellationToken).ConfigureAwait(false);

				uint opened = Keep(file);
				_paths.Add(opened, asked.Path);

				return new SshSftpAccountReply { Handle = opened };
			case SshSftpAccountOperation.ReadFile:
				byte[] buffer = new byte[asked.Length];
				int read = await OpenFile(asked.Handle).ReadAsync(asked.Offset, buffer, cancellationToken).ConfigureAwait(false);
				await WaitAsync(read, cancellationToken).ConfigureAwait(false);

				return new SshSftpAccountReply { Data = buffer.AsMemory(0, read) };
			case SshSftpAccountOperation.WriteFile:
				await WaitAsync(asked.Data.Length, cancellationToken).ConfigureAwait(false);

				if (asked.Offset > long.MaxValue - asked.Data.Length)
				{
					throw SshSftpDiskFailure.Of(SshSftpStatusCode.InvalidParameter);
				}

				await OpenFile(asked.Handle).WriteAsync(asked.Offset, asked.Data, cancellationToken).ConfigureAwait(false);

				return new SshSftpAccountReply();
			case SshSftpAccountOperation.FileAttributes:
				return Entry("", await OpenFile(asked.Handle).GetAttributesAsync(cancellationToken).ConfigureAwait(false));
			case SshSftpAccountOperation.SetFileAttributes:
				await OpenFile(asked.Handle).SetAttributesAsync(asked.Attributes, cancellationToken).ConfigureAwait(false);

				return new SshSftpAccountReply();
			case SshSftpAccountOperation.LockFile:
				await OpenFile(asked.Handle)
					.LockAsync(asked.Offset, Math.Min(asked.Length, long.MaxValue - asked.Offset), (SshSftpLockModes)asked.Flags, cancellationToken)
					.ConfigureAwait(false);

				return new SshSftpAccountReply();
			case SshSftpAccountOperation.UnlockFile:
				await OpenFile(asked.Handle)
					.UnlockAsync(asked.Offset, Math.Min(asked.Length, long.MaxValue - asked.Offset), cancellationToken)
					.ConfigureAwait(false);

				return new SshSftpAccountReply();
			case SshSftpAccountOperation.CloseHandle:
				if (!_handles.Remove(asked.Handle, out object? closed))
				{
					throw SshSftpDiskFailure.Of(SshSftpStatusCode.InvalidHandle);
				}

				_ = _paths.Remove(asked.Handle);
				await ((IAsyncDisposable)closed).DisposeAsync().ConfigureAwait(false);

				return new SshSftpAccountReply();
			case SshSftpAccountOperation.OpenDirectory:
				DemandRoom();

				return new SshSftpAccountReply
				{
					Handle = Keep(new Listing(await For(asked).OpenDirectoryAsync(asked.Path, cancellationToken).ConfigureAwait(false))),
				};
			case SshSftpAccountOperation.ReadDirectory:
				return _handles.GetValueOrDefault(asked.Handle) is Listing listing
					? await listing.NextAsync(cancellationToken).ConfigureAwait(false)
					: throw SshSftpDiskFailure.Of(SshSftpStatusCode.InvalidHandle);
			case SshSftpAccountOperation.SetAttributes:
				await For(asked).SetAttributesAsync(asked.Path, asked.Attributes, cancellationToken).ConfigureAwait(false);

				return new SshSftpAccountReply();
			case SshSftpAccountOperation.RemoveFile:
				await files.RemoveFileAsync(asked.Path, cancellationToken).ConfigureAwait(false);

				return new SshSftpAccountReply();
			case SshSftpAccountOperation.CreateDirectory:
				await files.CreateDirectoryAsync(asked.Path, asked.Attributes, cancellationToken).ConfigureAwait(false);

				return new SshSftpAccountReply();
			case SshSftpAccountOperation.RemoveDirectory:
				await files.RemoveDirectoryAsync(asked.Path, cancellationToken).ConfigureAwait(false);

				return new SshSftpAccountReply();
			case SshSftpAccountOperation.Rename:
				await files.RenameAsync(asked.Path, asked.TargetPath, (SshSftpRenameOptions)asked.Flags, cancellationToken).ConfigureAwait(false);

				return new SshSftpAccountReply();
			case SshSftpAccountOperation.ReadLink:
				return Entry(await files.ReadLinkAsync(asked.Path, cancellationToken).ConfigureAwait(false), new SshSftpAttributes());
			case SshSftpAccountOperation.CreateSymbolicLink:
				await files.CreateSymbolicLinkAsync(asked.Path, asked.TargetPath, cancellationToken).ConfigureAwait(false);

				return new SshSftpAccountReply();
			case SshSftpAccountOperation.CreateHardLink:
				await files.CreateHardLinkAsync(asked.Path, asked.TargetPath, cancellationToken).ConfigureAwait(false);

				return new SshSftpAccountReply();
			case SshSftpAccountOperation.Space:
				return new SshSftpAccountReply { Space = await For(asked).GetSpaceAsync(asked.Path, cancellationToken).ConfigureAwait(false) };
			case SshSftpAccountOperation.IdentifyFile when OpenFile(asked.Handle) is SshSftpLocalFile local:
				((ulong volume, ulong number), long size) = local.Identify();
				byte[] data = new byte[24];
				BinaryPrimitives.WriteUInt64BigEndian(data, volume);
				BinaryPrimitives.WriteUInt64BigEndian(data.AsSpan(8), number);
				BinaryPrimitives.WriteInt64BigEndian(data.AsSpan(16), size);

				return new SshSftpAccountReply { Data = data };
			case SshSftpAccountOperation.DemandRoom:
				if (quota is not null)
				{
					await quota.DemandRoomAsync(OpenFile(asked.Handle), asked.Length, cancellationToken).ConfigureAwait(false);
				}

				return new SshSftpAccountReply();
			case SshSftpAccountOperation.SameFile:
				bool same = await IsSameAsync(asked.Handle, checked((uint)asked.Offset), cancellationToken).ConfigureAwait(false);

				return new SshSftpAccountReply { Data = new byte[] { same ? (byte)1 : (byte)0 } };
			default:
				throw SshSftpDiskFailure.Of(SshSftpStatusCode.OperationUnsupported);
		}
	}

	// Resolved without asking the rules: both files were opened, and only whether they are one is said. A path that can no
	// longer be resolved is an error, which refuses the copy.
	private async ValueTask<bool> IsSameAsync(uint first, uint second, CancellationToken cancellationToken)
	{
		if (!_paths.TryGetValue(first, out string? one) || !_paths.TryGetValue(second, out string? other))
		{
			throw SshSftpDiskFailure.Of(SshSftpStatusCode.InvalidHandle);
		}

		ISshSftpFileSystem resolver = resolving ?? files;

		return one == other
			|| await resolver.ResolvePathAsync(one, followFinalLink: true, cancellationToken).ConfigureAwait(false)
				== await resolver.ResolvePathAsync(other, followFinalLink: true, cancellationToken).ConfigureAwait(false);
	}

	// The disk says which folders a ".." backed out of, which the rules are asked about, also of a path that cannot be
	// resolved. All of them go, or the path is denied: what is there must not decide which rules are asked.
	private async ValueTask<SshSftpAccountReply> ResolveAsync(string path, bool followFinalLink, CancellationToken cancellationToken)
	{
		SortedSet<string> passed = new(StringComparer.Ordinal);
		SshSftpStatusCode status = SshSftpStatusCode.Ok;
		string resolved = "";

		try
		{
			resolved = files is ISshSftpPassedFolders telling
				? await telling.ResolvePathAsync(path, followFinalLink, passed, cancellationToken).ConfigureAwait(false)
				: await files.ResolvePathAsync(path, followFinalLink, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested && exception is not OutOfMemoryException)
		{
			SshSftpServerLog.RequestFailed(logger, exception.GetType().Name);
			status = StatusOf(exception);
		}

		return passed.Count < SshSftpAccountReply.ENTRIES
			? new SshSftpAccountReply
			{
				Status = status,
				Entries = [new SshSftpAccountEntry(resolved), .. passed.Select(static folder => new SshSftpAccountEntry(folder))],
			}
			: throw SshSftpServerAccess.Denied();
	}

	private ValueTask WaitAsync(int bytes, CancellationToken cancellationToken) =>
		bandwidth?.WaitAsync(bytes, cancellationToken) ?? ValueTask.CompletedTask;

	// The entries of an open folder, which are read once.
	private sealed class Listing(ISshSftpDirectory folder) : IAsyncDisposable
	{
		private IAsyncEnumerator<SshSftpEntry>? _entries;
		private bool _ended;

		public async ValueTask<SshSftpAccountReply> NextAsync(CancellationToken cancellationToken)
		{
			List<SshSftpAccountEntry> batch = [];

			for (int length = 0; !_ended && batch.Count < SshSftpAccountReply.ENTRIES && length < BATCH;)
			{
				_entries ??= folder.ReadEntriesAsync(CancellationToken.None).GetAsyncEnumerator(CancellationToken.None);
				cancellationToken.ThrowIfCancellationRequested();

				if (!await _entries.MoveNextAsync().ConfigureAwait(false))
				{
					_ended = true;
				}
				else
				{
					SshSftpEntry entry = _entries.Current;
					batch.Add(new SshSftpAccountEntry(entry.Name, entry.Attributes));
					length += Encoding.UTF8.GetByteCount(entry.Name) + 256
						+ entry.Attributes.ExtendedAttributes.Sum(static extended => extended.Name.Length + extended.Value.Length);
				}
			}

			return new SshSftpAccountReply { Entries = [.. batch] };
		}

		public async ValueTask DisposeAsync()
		{
			await using (folder.ConfigureAwait(false))
			{
				if (_entries is not null)
				{
					await _entries.DisposeAsync().ConfigureAwait(false);
				}
			}
		}
	}
}
