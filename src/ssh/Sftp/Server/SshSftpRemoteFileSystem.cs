// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

using GoldBull.Ssh.Server.Accounts;

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>The files of an operating system account, reached through another process one operation at a time.</summary>
/// <remarks>
/// <para>
/// In the network process it forwards to the monitor, which enforces, so nothing is judged here. In the monitor it asks
/// the process of the account, keeps the advisory locks itself, so that they span the connections, and checks what comes
/// back.
/// </para>
/// <para>Specification: draft-ietf-secsh-filexfer-02 sections 6 and 9; draft-ietf-secsh-filexfer-13 section 8.8.</para>
/// </remarks>
internal sealed class SshSftpRemoteFileSystem : ISshSftpFileSystem, ISshSftpDescribing, ISshSftpDeclaredSupport, ISshSftpPassedFolders
{
	private readonly Func<ReadOnlyMemory<byte>, CancellationToken, ValueTask<ReadOnlyMemory<byte>?>> _send;
	private readonly SshSftpLockTable? _locks;
	private readonly string _user;

	// What is sent for an operation that could follow a last link.
	private uint _final;

	private SshSftpRemoteFileSystem(Func<ReadOnlyMemory<byte>, CancellationToken, ValueTask<ReadOnlyMemory<byte>?>> send, SshSftpLockTable? locks, string user)
	{
		_send = send;
		_locks = locks;
		_user = user;
	}

	/// <summary>Gets whether what is asked is enforced by the other side, as it is where this side is not trusted.</summary>
	public bool Forwards => _locks is null;

	public string HomeDirectory { get; private set; } = "/";

	public string TemporaryDirectory { get; private set; } = "/";

	public SshSftpSupport Support { get; private set; } = new(0, 0, SshSftpOpenOptions.None, 0, 0);

	/// <summary>Makes one and asks for its folders.</summary>
	/// <param name="send">Carries an operation out; <see langword="null"/> from it means refused.</param>
	/// <param name="locks">The locks, where this side keeps them; <see langword="null"/> forwards them.</param>
	/// <param name="user">The user whose locks they are.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	public static async ValueTask<SshSftpRemoteFileSystem> CreateAsync(
		Func<ReadOnlyMemory<byte>, CancellationToken, ValueTask<ReadOnlyMemory<byte>?>> send,
		SshSftpLockTable? locks,
		string user,
		CancellationToken cancellationToken)
	{
		SshSftpRemoteFileSystem files = new(send, locks, user);
		SshSftpAccountReply folders = await files.AskAsync(new SshSftpAccountRequest(), cancellationToken).ConfigureAwait(false);
		files.HomeDirectory = SshSftpAccountCoding.Resolved(Single(folders, 2, 0).Name);
		files.TemporaryDirectory = SshSftpAccountCoding.Resolved(folders.Entries[1].Name);
		files.Support = SshSftpAccountCoding.Support(folders.Data);

		return files;
	}

	public async ValueTask<string> ResolvePathAsync(string path, bool followFinalLink, CancellationToken cancellationToken = default) =>
		await ResolvePathAsync(path, followFinalLink, new HashSet<string>(StringComparer.Ordinal), cancellationToken).ConfigureAwait(false);

	/// <summary>Gets the same files, asking that no operation follows a last link.</summary>
	public SshSftpRemoteFileSystem Unfollowing() => new(_send, _locks, _user)
	{
		_final = SshSftpAccountRequest.NO_FOLLOW,
		HomeDirectory = HomeDirectory,
		TemporaryDirectory = TemporaryDirectory,
		Support = Support,
	};

	public async ValueTask<string> ResolvePathAsync(string path, bool followFinalLink, ISet<string> passed, CancellationToken cancellationToken)
	{
		SshSftpAccountReply result = await SendAsync(
			new SshSftpAccountRequest { Operation = SshSftpAccountOperation.ResolvePath, Path = path, Flags = followFinalLink ? 1u : 0u },
			cancellationToken).ConfigureAwait(false);

		// A path that cannot be resolved tells the folders it backed out of too, which the rules are asked about.
		foreach (SshSftpAccountEntry folder in result.Entries.Skip(1))
		{
			_ = passed.Add(SshSftpAccountCoding.Resolved(folder.Name));
		}

		Require(result);

		return result.Entries is [var resolved, ..]
			? SshSftpAccountCoding.Resolved(resolved.Name)
			: throw SshSftpDiskFailure.Of(SshSftpStatusCode.Failure);
	}

	/// <summary>Refuses a content that the monitor's quota has no room for, before any of it is written.</summary>
	public async ValueTask DemandRoomAsync(ISshSftpFile target, long size, CancellationToken cancellationToken)
	{
		if (target is File file)
		{
			_ = await AskAsync(
				new SshSftpAccountRequest { Operation = SshSftpAccountOperation.DemandRoom, Handle = file.Number, Length = size },
				cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Asks the monitor whether two open files are one; one that is not from here is taken to be.</summary>
	public async ValueTask<bool> IsSameFileAsync(ISshSftpFile first, ISshSftpFile second, CancellationToken cancellationToken)
	{
		if (first is not File one || second is not File other)
		{
			return true;
		}

		SshSftpAccountReply result = await AskAsync(
			new SshSftpAccountRequest { Operation = SshSftpAccountOperation.SameFile, Handle = one.Number, Offset = other.Number },
			cancellationToken).ConfigureAwait(false);

		return result.Data.Span is not [0];
	}

	public async ValueTask<SshSftpEntry> DescribeAsync(string path, bool followFinalLink, CancellationToken cancellationToken)
	{
		SshSftpAccountReply result = await AskAsync(
			new SshSftpAccountRequest { Operation = SshSftpAccountOperation.Attributes, Path = path, Flags = followFinalLink ? 1u : 0u },
			cancellationToken).ConfigureAwait(false);
		SshSftpAccountEntry entry = Single(result, 1, 0);

		return new SshSftpEntry(SshSftpAccountCoding.Resolved(entry.Name), entry.Attributes!);
	}

	public ValueTask<string?> FindHomeDirectoryAsync(string userName, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<string?>(userName == _user ? HomeDirectory : null);

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller disposes the file, which closes the handle.")]
	public async ValueTask<ISshSftpFile> OpenFileAsync(string path, SshSftpOpenRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		SshSftpAccountReply result = await AskAsync(
			new SshSftpAccountRequest
			{
				Operation = SshSftpAccountOperation.OpenFile,
				Path = path,
				Flags = (uint)request.Access,
				Disposition = (uint)request.Disposition,
				Options = (uint)request.Options,
				Attributes = request.Attributes,
			},
			cancellationToken).ConfigureAwait(false);

		return new File(this, result.Handle);
	}

	public async ValueTask<ISshSftpDirectory> OpenDirectoryAsync(string path, CancellationToken cancellationToken = default)
	{
		SshSftpAccountReply result = await AskAsync(
			new SshSftpAccountRequest { Operation = SshSftpAccountOperation.OpenDirectory, Path = path, Flags = _final },
			cancellationToken).ConfigureAwait(false);

		return new Folder(this, result.Handle);
	}

	public async ValueTask<SshSftpAttributes> GetAttributesAsync(string path, CancellationToken cancellationToken = default) =>
		(await DescribeAsync(path, followFinalLink: false, cancellationToken).ConfigureAwait(false)).Attributes;

	public async ValueTask SetAttributesAsync(string path, SshSftpAttributes attributes, CancellationToken cancellationToken = default) =>
		_ = await AskAsync(
			new SshSftpAccountRequest { Operation = SshSftpAccountOperation.SetAttributes, Path = path, Flags = _final, Attributes = attributes },
			cancellationToken).ConfigureAwait(false);

	public async ValueTask RemoveFileAsync(string path, CancellationToken cancellationToken = default) =>
		_ = await PathAsync(SshSftpAccountOperation.RemoveFile, path, cancellationToken).ConfigureAwait(false);

	public async ValueTask CreateDirectoryAsync(string path, SshSftpAttributes attributes, CancellationToken cancellationToken = default) =>
		_ = await AskAsync(
			new SshSftpAccountRequest { Operation = SshSftpAccountOperation.CreateDirectory, Path = path, Attributes = attributes },
			cancellationToken).ConfigureAwait(false);

	public async ValueTask RemoveDirectoryAsync(string path, CancellationToken cancellationToken = default) =>
		_ = await PathAsync(SshSftpAccountOperation.RemoveDirectory, path, cancellationToken).ConfigureAwait(false);

	public async ValueTask RenameAsync(string oldPath, string newPath, SshSftpRenameOptions options, CancellationToken cancellationToken = default) =>
		_ = await AskAsync(
			new SshSftpAccountRequest { Operation = SshSftpAccountOperation.Rename, Path = oldPath, TargetPath = newPath, Flags = (uint)options },
			cancellationToken).ConfigureAwait(false);

	public async ValueTask<string> ReadLinkAsync(string path, CancellationToken cancellationToken = default)
	{
		SshSftpAccountReply result = await PathAsync(SshSftpAccountOperation.ReadLink, path, cancellationToken).ConfigureAwait(false);

		return Single(result, 1, 0).Name;
	}

	public async ValueTask CreateSymbolicLinkAsync(string linkPath, string targetPath, CancellationToken cancellationToken = default) =>
		_ = await AskAsync(
			new SshSftpAccountRequest { Operation = SshSftpAccountOperation.CreateSymbolicLink, Path = linkPath, TargetPath = targetPath },
			cancellationToken).ConfigureAwait(false);

	public async ValueTask CreateHardLinkAsync(string newPath, string existingPath, CancellationToken cancellationToken = default) =>
		_ = await AskAsync(
			new SshSftpAccountRequest { Operation = SshSftpAccountOperation.CreateHardLink, Path = newPath, TargetPath = existingPath },
			cancellationToken).ConfigureAwait(false);

	public async ValueTask<SshSftpSpace> GetSpaceAsync(string path, CancellationToken cancellationToken = default)
	{
		return (await AskAsync(
			new SshSftpAccountRequest { Operation = SshSftpAccountOperation.Space, Path = path, Flags = _final },
			cancellationToken).ConfigureAwait(false)).Space;
	}

	// The process of the account closes what is open when the connection ends.
	public ValueTask DisposeAsync() => ValueTask.CompletedTask;

	private static SshSftpAccountEntry Single(SshSftpAccountReply result, int count, int index) =>
		result.Entries.Length == count ? result.Entries[index] : throw SshSftpDiskFailure.Of(SshSftpStatusCode.Failure);

	private ValueTask<SshSftpAccountReply> PathAsync(SshSftpAccountOperation operation, string path, CancellationToken cancellationToken) =>
		AskAsync(new SshSftpAccountRequest { Operation = operation, Path = path }, cancellationToken);

	private async ValueTask<SshSftpAccountReply> AskAsync(SshSftpAccountRequest operation, CancellationToken cancellationToken)
	{
		SshSftpAccountReply result = await SendAsync(operation, cancellationToken).ConfigureAwait(false);
		Require(result);

		return result;
	}

	private static void Require(SshSftpAccountReply result)
	{
		if (result.Status != SshSftpStatusCode.Ok)
		{
			throw SshSftpDiskFailure.Of(Enum.IsDefined(result.Status) ? result.Status : SshSftpStatusCode.Failure);
		}
	}

	private async ValueTask<SshSftpAccountReply> SendAsync(SshSftpAccountRequest operation, CancellationToken cancellationToken)
	{
		ReadOnlyMemory<byte> answer = await _send(operation.Encode(), cancellationToken).ConfigureAwait(false)
			?? throw SshSftpDiskFailure.Denied();

		// A process of the account that serves no files answers with nothing.
		return answer.IsEmpty
			? throw SshSftpDiskFailure.Of(SshSftpStatusCode.OperationUnsupported)
			: SshSftpAccountReply.Decode(answer);
	}

	private sealed class File(SshSftpRemoteFileSystem files, uint handle) : ISshSftpFile
	{
		// Where the file lies, as said at its first lock. What is said later is not taken: a lock kept under another
		// place would never be released.
		private (ulong Volume, ulong File)? _place;
		private bool _closed;

		/// <summary>Gets the number the other side knows the file by.</summary>
		public uint Number => handle;

		public async ValueTask<int> ReadAsync(long offset, Memory<byte> buffer, CancellationToken cancellationToken = default)
		{
			int total = 0;

			while (total < buffer.Length)
			{
				int wanted = Math.Min(buffer.Length - total, SshSftpAccountRequest.BLOCK);
				SshSftpAccountReply result = await files.AskAsync(
					new SshSftpAccountRequest { Operation = SshSftpAccountOperation.ReadFile, Handle = handle, Offset = offset + total, Length = wanted },
					cancellationToken).ConfigureAwait(false);

				if (result.Data.Length > wanted)
				{
					throw SshSftpDiskFailure.Of(SshSftpStatusCode.Failure);
				}

				if (result.Data.Length == 0)
				{
					break;
				}

				result.Data.CopyTo(buffer[total..]);
				total += result.Data.Length;
			}

			return total;
		}

		public async ValueTask WriteAsync(long offset, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
		{
			int done = 0;

			// Once also for no bytes, which the file is still asked about.
			do
			{
				int length = Math.Min(data.Length - done, SshSftpAccountRequest.BLOCK);
				_ = await files.AskAsync(
					new SshSftpAccountRequest
					{
						Operation = SshSftpAccountOperation.WriteFile,
						Handle = handle,
						Offset = offset + done,
						Data = data.Slice(done, length).ToArray(),
					},
					cancellationToken).ConfigureAwait(false);
				done += length;
			}
			while (done < data.Length);
		}

		public async ValueTask<SshSftpAttributes> GetAttributesAsync(CancellationToken cancellationToken = default)
		{
			SshSftpAccountReply result = await files.AskAsync(
				new SshSftpAccountRequest { Operation = SshSftpAccountOperation.FileAttributes, Handle = handle },
				cancellationToken).ConfigureAwait(false);

			return Single(result, 1, 0).Attributes!;
		}

		public async ValueTask SetAttributesAsync(SshSftpAttributes attributes, CancellationToken cancellationToken = default) =>
			_ = await files.AskAsync(
				new SshSftpAccountRequest { Operation = SshSftpAccountOperation.SetFileAttributes, Handle = handle, Attributes = attributes },
				cancellationToken).ConfigureAwait(false);

		public async ValueTask LockAsync(long offset, long length, SshSftpLockModes modes, CancellationToken cancellationToken = default)
		{
			if (files._locks is not { } locks)
			{
				_ = await files.AskAsync(
					new SshSftpAccountRequest { Operation = SshSftpAccountOperation.LockFile, Handle = handle, Offset = offset, Length = length, Flags = (uint)modes },
					cancellationToken).ConfigureAwait(false);

				return;
			}

			// Only an advisory lock can be kept, as with a local file.
			if ((modes & SshSftpLockModes.Advisory) == 0 || (modes & ~SshSftpLockModes.Advisory) == 0)
			{
				throw SshSftpDiskFailure.Of(SshSftpStatusCode.OperationUnsupported);
			}

			((ulong Volume, ulong File) place, long size) = await IdentifyAsync(cancellationToken).ConfigureAwait(false);
			locks.Add(place, files._user, this, offset, length, size);
		}

		public async ValueTask UnlockAsync(long offset, long length, CancellationToken cancellationToken = default)
		{
			if (files._locks is not { } locks)
			{
				_ = await files.AskAsync(
					new SshSftpAccountRequest { Operation = SshSftpAccountOperation.UnlockFile, Handle = handle, Offset = offset, Length = length },
					cancellationToken).ConfigureAwait(false);

				return;
			}

			((ulong Volume, ulong File) place, _) = await IdentifyAsync(cancellationToken).ConfigureAwait(false);
			locks.Remove(place, this, offset, length);
		}

		public async ValueTask DisposeAsync()
		{
			if (_closed)
			{
				return;
			}

			_closed = true;

			if (_place is { } place)
			{
				files._locks!.Release(place, this);
			}

			_ = await files.AskAsync(new SshSftpAccountRequest { Operation = SshSftpAccountOperation.CloseHandle, Handle = handle }, CancellationToken.None)
				.ConfigureAwait(false);
		}

		private async ValueTask<((ulong Volume, ulong File) Place, long Size)> IdentifyAsync(CancellationToken cancellationToken)
		{
			ReadOnlyMemory<byte> reply = (await files.AskAsync(
				new SshSftpAccountRequest { Operation = SshSftpAccountOperation.IdentifyFile, Handle = handle },
				cancellationToken).ConfigureAwait(false)).Data;
			byte[] data = reply.ToArray();

			if (data.Length != 24)
			{
				throw SshSftpDiskFailure.Of(SshSftpStatusCode.Failure);
			}

			_place ??= (BinaryPrimitives.ReadUInt64BigEndian(data), BinaryPrimitives.ReadUInt64BigEndian(data.AsSpan(8)));

			return (_place.Value, Math.Max(0, BinaryPrimitives.ReadInt64BigEndian(data.AsSpan(16))));
		}
	}

	private sealed class Folder(SshSftpRemoteFileSystem files, uint handle) : ISshSftpDirectory
	{
		private bool _closed;

		public async IAsyncEnumerable<SshSftpEntry> ReadEntriesAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
		{
			while (true)
			{
				SshSftpAccountReply result = await files.AskAsync(
					new SshSftpAccountRequest { Operation = SshSftpAccountOperation.ReadDirectory, Handle = handle },
					cancellationToken).ConfigureAwait(false);

				if (result.Entries.Length == 0)
				{
					yield break;
				}

				foreach (SshSftpAccountEntry entry in result.Entries)
				{
					if (entry.Name.Length == 0 || entry.Name.Contains('/', StringComparison.Ordinal) || entry.Name.Contains('\0', StringComparison.Ordinal))
					{
						throw SshSftpDiskFailure.Of(SshSftpStatusCode.Failure);
					}

					yield return new SshSftpEntry(entry.Name, entry.Attributes!);
				}
			}
		}

		public async ValueTask DisposeAsync()
		{
			if (!_closed)
			{
				_closed = true;
				_ = await files.AskAsync(new SshSftpAccountRequest { Operation = SshSftpAccountOperation.CloseHandle, Handle = handle }, CancellationToken.None)
					.ConfigureAwait(false);
			}
		}
	}
}
