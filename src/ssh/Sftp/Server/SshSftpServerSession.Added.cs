// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;

using GoldBull.Ssh.Server.Policy;

namespace GoldBull.Ssh.Sftp.Server;

// Specification: draft-ietf-secsh-filexfer-02 section 8 (extensions and their packet types); draft-ietf-secsh-filexfer-13
// section 4.3. What an added extension reaches the files with resolves and asks the policies on every call, so that
// leaving the check out does not leave it undone.
internal sealed partial class SshSftpServerSession
{
	private async ValueTask<ReadOnlyMemory<byte>> AddedAsync(ISshSftpExtensionHandler handler, byte type, uint id, ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
	{
		// What an added extension takes and gives crosses the connection, whatever it holds.
		await bandwidth.WaitAsync(data.Length, cancellationToken).ConfigureAwait(false);
		SshSftpExtensionReply reply = await handler.HandleAsync(new ExtensionRequest(this, type, data), cancellationToken).ConfigureAwait(false);
		byte answer = reply.PacketType;

		// The responses of the protocol, the extended reply, or a type the handler has for its own.
		if (answer is not ((>= SshSftpPacketTypes.STATUS and <= SshSftpPacketTypes.ATTRS) or SshSftpPacketTypes.EXTENDED_REPLY)
			&& !handler.PacketTypes.Contains(answer))
		{
			SshSftpServerLog.ReplyRefused(logger);

			return SshSftpCodec.Encode(Status(id, SshSftpStatusCode.Failure), _version);
		}

		await bandwidth.WaitAsync(reply.Data.Length, cancellationToken).ConfigureAwait(false);
		byte[] packet = new byte[SHORTEST_REQUEST + reply.Data.Length];
		packet[0] = answer;
		BinaryPrimitives.WriteUInt32BigEndian(packet.AsSpan(1), id);
		reply.Data.CopyTo(packet.AsMemory(SHORTEST_REQUEST));

		return packet;
	}

	private sealed class ExtensionRequest(SshSftpServerSession session, byte packetType, ReadOnlyMemory<byte> data) : ISshSftpExtensionRequest
	{
		public byte PacketType => packetType;

		public ReadOnlyMemory<byte> Data => data;

		public ISshSftpFileSystem FileSystem { get; } = new CheckedFileSystem(session);

		public async ValueTask<string> ResolvePathAsync(string path, bool followFinalLink, SshSftpAccessModes access, CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(path);
			SshPathOperation[] uses = access switch
			{
				SshSftpAccessModes.Read | SshSftpAccessModes.Write => [SshPathOperation.Write, SshPathOperation.Read],
				_ when (access & SshSftpAccessModes.Write) != 0 => [SshPathOperation.Write],
				_ when (access & SshSftpAccessModes.Read) != 0 => [SshPathOperation.Read],
				_ => [SshPathOperation.ReadAttributes],
			};

			return session.Forwarding is { } other
				? await other.ResolvePathAsync(session.Access.Absolute(path), followFinalLink, cancellationToken).ConfigureAwait(false)
				: await session.AllowedAsync(session.Access.Absolute(path), followFinalLink, uses, cancellationToken).ConfigureAwait(false);
		}

		// The file stays the client's: it does what was asked for here, and closing it leaves it open.
		public ISshSftpFile GetFile(ReadOnlySpan<byte> handle, SshSftpAccessModes access)
		{
			SshSftpServerFileHandle file = session.OpenedFile(handle.ToArray(), access);

			return new CheckedFile(session, file.File, file.Path, access, owned: false);
		}
	}

	/// <summary>Gets the file system of the session behind its checks, for the operations a network process forwards.</summary>
	/// <remarks>
	/// Unlike that of an added extension it follows a last link as the requests of the protocol do, unless
	/// <paramref name="follows"/> says otherwise for an operation that asks for that.
	/// </remarks>
	public ISshSftpFileSystem Enforced(bool follows = true) => new CheckedFileSystem(this, follows);

	private SshSftpServerAccess Access => access;

	private ISshSftpFileSystem Files => files;

	// For what must not follow a last link: a file system never does, and where it is forwarded that has to be said.
	private ISshSftpFileSystem Unfollowing => Forwarding is { } other ? other.Unfollowing() : files;

	/// <summary>The file system as an added extension gets it.</summary>
	/// <remarks>
	/// <para>
	/// Specification: draft-ietf-secsh-filexfer-02 section 6.2.
	/// </para>
	/// </remarks>
	private sealed class CheckedFileSystem(SshSftpServerSession session, bool follows = false)
		: ISshSftpFileSystem, ISshSftpDescribing, ISshSftpDeclaredSupport
	{
		public SshSftpSupport Support => session.Support;

		public async ValueTask<SshSftpEntry> DescribeAsync(string path, bool followFinalLink, CancellationToken cancellationToken)
		{
			string resolved = await session.ResolveForAsync(path, followFinalLink, SshPathOperation.ReadAttributes, cancellationToken)
				.ConfigureAwait(false);

			return new SshSftpEntry(resolved, await session.Files.GetAttributesAsync(resolved, cancellationToken).ConfigureAwait(false));
		}

		public string HomeDirectory => session.Files.HomeDirectory;

		public string TemporaryDirectory => session.Files.TemporaryDirectory;

		public ValueTask<string> ResolvePathAsync(string path, bool followFinalLink, CancellationToken cancellationToken = default) =>
			session.Forwarding is { } other
				? other.ResolvePathAsync(session.Access.Absolute(path), followFinalLink, cancellationToken)
				: session.AllowedAsync(session.Access.Absolute(path), followFinalLink, [SshPathOperation.ReadAttributes], cancellationToken);

		public ValueTask<string?> FindHomeDirectoryAsync(string userName, CancellationToken cancellationToken = default) =>
			userName == session.Access.UserName
				? session.Files.FindHomeDirectoryAsync(userName, cancellationToken)
				: throw SshSftpServerAccess.Denied();

		public async ValueTask<ISshSftpFile> OpenFileAsync(string path, SshSftpOpenRequest request, CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(request);
			(string resolved, ISshSftpFile file) = await session.OpenCheckedAsync(path, request, cancellationToken).ConfigureAwait(false);

			return new CheckedFile(session, file, resolved, request.Access, owned: true);
		}

		public async ValueTask<ISshSftpDirectory> OpenDirectoryAsync(string path, CancellationToken cancellationToken = default)
		{
			string resolved = await session.ResolveForAsync(path, follows, SshPathOperation.List, cancellationToken).ConfigureAwait(false);

			return await Final.OpenDirectoryAsync(resolved, cancellationToken).ConfigureAwait(false);
		}

		public async ValueTask<SshSftpAttributes> GetAttributesAsync(string path, CancellationToken cancellationToken = default)
		{
			string resolved = await CheckedAsync(path, SshPathOperation.ReadAttributes, cancellationToken).ConfigureAwait(false);

			return await session.Files.GetAttributesAsync(resolved, cancellationToken).ConfigureAwait(false);
		}

		public async ValueTask SetAttributesAsync(string path, SshSftpAttributes attributes, CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(attributes);
			string resolved = await session.AllowedAsync(
				session.Access.Absolute(path), follows, ChangeUses(attributes), cancellationToken).ConfigureAwait(false);
			await session.Access.RecordAsync("set-attributes", resolved, cancellationToken).ConfigureAwait(false);
			await Final.SetAttributesAsync(resolved, attributes, cancellationToken).ConfigureAwait(false);
		}

		public async ValueTask RemoveFileAsync(string path, CancellationToken cancellationToken = default)
		{
			string resolved = await CheckedAsync(path, SshPathOperation.Delete, cancellationToken).ConfigureAwait(false);
			await session.Access.RecordAsync("remove", resolved, cancellationToken).ConfigureAwait(false);
			await session.Files.RemoveFileAsync(resolved, cancellationToken).ConfigureAwait(false);
		}

		public async ValueTask CreateDirectoryAsync(string path, SshSftpAttributes attributes, CancellationToken cancellationToken = default)
		{
			string resolved = await CheckedAsync(path, SshPathOperation.Create, cancellationToken).ConfigureAwait(false);
			await session.Access.RecordAsync("make-directory", resolved, cancellationToken).ConfigureAwait(false);
			await session.Files.CreateDirectoryAsync(resolved, attributes, cancellationToken).ConfigureAwait(false);
		}

		public async ValueTask RemoveDirectoryAsync(string path, CancellationToken cancellationToken = default)
		{
			string resolved = await CheckedAsync(path, SshPathOperation.Delete, cancellationToken).ConfigureAwait(false);
			await session.Access.RecordAsync("remove-directory", resolved, cancellationToken).ConfigureAwait(false);
			await session.RemoveFolderAsync(resolved, cancellationToken).ConfigureAwait(false);
		}

		public ValueTask RenameAsync(string oldPath, string newPath, SshSftpRenameOptions options, CancellationToken cancellationToken = default) =>
			session.RenameCheckedAsync(oldPath, newPath, options, cancellationToken);

		public async ValueTask<string> ReadLinkAsync(string path, CancellationToken cancellationToken = default)
		{
			string resolved = await CheckedAsync(path, SshPathOperation.Read, cancellationToken).ConfigureAwait(false);

			return await session.Files.ReadLinkAsync(resolved, cancellationToken).ConfigureAwait(false);
		}

		public ValueTask CreateSymbolicLinkAsync(string linkPath, string targetPath, CancellationToken cancellationToken = default) =>
			session.SymbolicLinkCheckedAsync(linkPath, targetPath, cancellationToken);

		public ValueTask CreateHardLinkAsync(string newPath, string existingPath, CancellationToken cancellationToken = default) =>
			session.HardLinkCheckedAsync(newPath, existingPath, cancellationToken);

		public async ValueTask<SshSftpSpace> GetSpaceAsync(string path, CancellationToken cancellationToken = default)
		{
			string resolved = await session.ResolveForAsync(path, follows, SshPathOperation.ReadAttributes, cancellationToken).ConfigureAwait(false);

			return await Final.GetSpaceAsync(resolved, cancellationToken).ConfigureAwait(false);
		}

		// The session closes the file system, not an extension.
		public ValueTask DisposeAsync() => ValueTask.CompletedTask;

		private ISshSftpFileSystem Final => follows ? session.Files : session.Unfollowing;

		// A last link is not followed, as no member of a file system follows one.
		private ValueTask<string> CheckedAsync(string path, SshPathOperation operation, CancellationToken cancellationToken) =>
			session.ResolveForAsync(path, followFinalLink: false, operation, cancellationToken);
	}

	/// <summary>An open file as an added extension gets it.</summary>
	/// <remarks>
	/// <para>
	/// Specification: draft-ietf-secsh-filexfer-02 sections 6.4 and 6.9.
	/// </para>
	/// </remarks>
	private sealed class CheckedFile(SshSftpServerSession session, ISshSftpFile file, string path, SshSftpAccessModes allowed, bool owned) : ISshSftpFile
	{
		public ValueTask<int> ReadAsync(long offset, Memory<byte> buffer, CancellationToken cancellationToken = default)
		{
			Demand(SshSftpAccessModes.Read);

			return file.ReadAsync(offset, buffer, cancellationToken);
		}

		public ValueTask WriteAsync(long offset, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
		{
			Demand(SshSftpAccessModes.Write);

			return file.WriteAsync(offset, data, cancellationToken);
		}

		public async ValueTask<SshSftpAttributes> GetAttributesAsync(CancellationToken cancellationToken = default)
		{
			await session.Access.DemandAsync(path, SshPathOperation.ReadAttributes, cancellationToken).ConfigureAwait(false);

			return await file.GetAttributesAsync(cancellationToken).ConfigureAwait(false);
		}

		public async ValueTask SetAttributesAsync(SshSftpAttributes attributes, CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(attributes);

			if (attributes.Size is not null)
			{
				Demand(SshSftpAccessModes.Write);
			}

			await session.DemandAllAsync(path, ChangeUses(attributes), cancellationToken).ConfigureAwait(false);
			await session.Access.RecordAsync("set-attributes", path, cancellationToken).ConfigureAwait(false);
			await file.SetAttributesAsync(attributes, cancellationToken).ConfigureAwait(false);
		}

		// Whoever locks against writing or removal has to be able to write.
		public ValueTask LockAsync(long offset, long length, SshSftpLockModes modes, CancellationToken cancellationToken = default)
		{
			Demand((modes & (SshSftpLockModes.Write | SshSftpLockModes.Delete)) != 0 ? SshSftpAccessModes.Write : SshSftpAccessModes.Read);

			return file.LockAsync(offset, length, modes, cancellationToken);
		}

		public ValueTask UnlockAsync(long offset, long length, CancellationToken cancellationToken = default) =>
			file.UnlockAsync(offset, length, cancellationToken);

		public ValueTask DisposeAsync() => owned ? file.DisposeAsync() : ValueTask.CompletedTask;

		private void Demand(SshSftpAccessModes needed)
		{
			if ((allowed & needed) != needed)
			{
				throw SshSftpServerAccess.Denied();
			}
		}
	}
}
