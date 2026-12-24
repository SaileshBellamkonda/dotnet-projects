// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Threading.Channels;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>One SFTP session: the version, the requests one after the other, and the handles.</summary>
/// <remarks>
/// <para>
/// Requests are answered in the order they arrive, so those on one file cannot overtake each other. Up to
/// <see cref="SshSftpServerLimits.MaximumOutstandingRequests"/> of them are read ahead of their replies; after that
/// nothing is read until a reply is gone, and the channel fills. A packet that breaks the framing, or has no identifier,
/// ends the session, since nothing after it can be understood or answered.
/// </para>
/// <para>
/// A handle is 16 random bytes that only the session that made it knows. Extensions go through the same resolution and
/// policy checks as the requests of the protocol.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 sections 3, 4, 5, 6.1, 7 and 8; draft-ietf-secsh-filexfer-13 sections 4,
/// 7.14 and 9.
/// </para>
/// </remarks>
internal sealed partial class SshSftpServerSession(
	ISshSftpFileSystem files,
	SshSftpServerAccess access,
	SshSftpServerExtensions extensions,
	SshSftpServerLimits limits,
	ISshSftpBandwidthSession bandwidth,
	ILogger logger) : IAsyncDisposable
{
	private const int OLDEST_VERSION = 3;
	private const int HANDLE_LENGTH = 16;

	// The type and the identifier.
	private const int SHORTEST_REQUEST = 5;

	private readonly Dictionary<UInt128, SshSftpServerHandle> _handles = [];
	private int _version = OLDEST_VERSION;

	[SuppressMessage("Reliability", "CA2025:Ensure tasks using IDisposable instances complete before the instances are disposed", Justification = "The reading is awaited before what it uses is disposed.")]
	public async Task<bool> RunAsync(Stream channel, CancellationToken cancellationToken)
	{
		SshSftpPacketTransport transport = new(channel);

		if (!await NegotiateAsync(transport, cancellationToken).ConfigureAwait(false))
		{
			return false;
		}

		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

		// What is closed after the requests are over must not wait for ever.
		if (files is SshSftpQuotaFileSystem counted)
		{
			counted.Session = stop.Token;
		}

		using SemaphoreSlim room = new(limits.MaximumOutstandingRequests);
		Channel<ReadOnlyMemory<byte>> waiting = System.Threading.Channels.Channel.CreateUnbounded<ReadOnlyMemory<byte>>();
		Task<bool> reading = ReadRequestsAsync(transport, room, waiting.Writer, stop);
		SshSftpServerTelemetry.SessionStarted();
		bool answeredAll = false;

		try
		{
			await foreach (ReadOnlyMemory<byte> packet in waiting.Reader.ReadAllAsync(stop.Token).ConfigureAwait(false))
			{
				await AnswerAsync(transport, packet, stop.Token).ConfigureAwait(false);
				_ = room.Release();
				_answered = true;

				if (_closing)
				{
					break;
				}
			}

			answeredAll = !_closing;
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
		{
			// The channel no longer takes replies, or what arrived cannot be followed.
			SshSftpServerLog.SessionBroken(logger, exception.GetType().Name);
		}
		finally
		{
			await stop.CancelAsync().ConfigureAwait(false);
			await ((Task)reading).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
			SshSftpServerTelemetry.SessionEnded();
		}

		return answeredAll && reading.IsCompletedSuccessfully && await reading.ConfigureAwait(false);
	}

	/// <summary>Closes every handle that is still open, and removes the temporary folders when that is configured.</summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "One handle that does not close must not keep the others open.")]
	public async ValueTask DisposeAsync()
	{
		foreach (SshSftpServerHandle handle in _handles.Values)
		{
			SshSftpServerTransfer? transfer = (handle as SshSftpServerFileHandle)?.Transfer;
			transfer?.Failed(SshSftpServerTransfer.ABANDONED);

			try
			{
				await handle.DisposeAsync().ConfigureAwait(false);
			}
			catch (Exception exception)
			{
				SshSftpServerLog.FileSystemFailed(logger, exception.GetType().Name);
			}
			finally
			{
				transfer?.End();
			}
		}

		_handles.Clear();
		await RemoveTemporaryFoldersAsync().ConfigureAwait(false);
	}

	// The client names the newest version it speaks, and the lower of that and ours is used. A client older than what is
	// served cannot be answered in a version of its own, so the session ends.
	private async Task<bool> NegotiateAsync(SshSftpPacketTransport transport, CancellationToken cancellationToken)
	{
		try
		{
			if (await transport.ReadAsync(cancellationToken).ConfigureAwait(false) is not ReadOnlyMemory<byte> first
				// Gap SFT-G5.
				|| SshSftpCodec.Decode(first, OLDEST_VERSION) is not SshSftpInitMessage init
				|| Math.Min(init.Version, limits.MaximumVersion) < limits.MinimumVersion)
			{
				return false;
			}

			_version = Math.Min(init.Version, limits.MaximumVersion);
		}
		catch (SshSftpException exception)
		{
			SshSftpServerLog.SessionBroken(logger, exception.GetType().Name);

			return false;
		}

		await transport.WriteAsync(SshSftpCodec.Encode(new SshSftpVersionMessage(_version, Announced()), _version), cancellationToken).ConfigureAwait(false);

		return true;
	}

	// Reads ahead while there is room. The end of the stream lets what was read be answered; a packet that cannot be
	// followed stops everything.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever ends the reading ends the session.")]
	private async Task<bool> ReadRequestsAsync(
		SshSftpPacketTransport transport,
		SemaphoreSlim room,
		ChannelWriter<ReadOnlyMemory<byte>> waiting,
		CancellationTokenSource stop)
	{
		bool ended = false;

		try
		{
			while (true)
			{
				await room.WaitAsync(stop.Token).ConfigureAwait(false);

				if (await transport.ReadAsync(stop.Token).ConfigureAwait(false) is not ReadOnlyMemory<byte> packet)
				{
					ended = true;

					break;
				}

				// A second INIT, like a packet too short for an identifier, cannot be answered.
				// Gap SFT-G13.
				if (packet.Length < SHORTEST_REQUEST || packet.Span[0] == SshSftpPacketTypes.INIT)
				{
					throw new SshSftpException("A packet cannot be answered.") { Status = SshSftpStatusCode.BadMessage };
				}

				_ = waiting.TryWrite(packet);
			}
		}
		catch (Exception exception) when (!stop.IsCancellationRequested)
		{
			SshSftpServerLog.SessionBroken(logger, exception.GetType().Name);
			await stop.CancelAsync().ConfigureAwait(false);
		}
		finally
		{
			_ = waiting.TryComplete();
		}

		return ended;
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Every failure of a request is its reply.")]
	private async Task AnswerAsync(SshSftpPacketTransport transport, ReadOnlyMemory<byte> packet, CancellationToken cancellationToken)
	{
		uint id = BinaryPrimitives.ReadUInt32BigEndian(packet.Span[1..]);
		ReadOnlyMemory<byte> reply;

		try
		{
			reply = await ReplyAsync(packet, id, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
		{
			reply = SshSftpCodec.Encode(Status(id, Failure(exception)), _version);
		}

		// Before the reply goes out, so that whoever has the reply finds the request counted.
		SshSftpServerTelemetry.CountRequest(packet.Span[0], reply.Span);
		await transport.WriteAsync(reply, cancellationToken).ConfigureAwait(false);
	}

	// What an added extension answers is passed on as it is; everything else is a message of the protocol.
	private async ValueTask<ReadOnlyMemory<byte>> ReplyAsync(ReadOnlyMemory<byte> packet, uint id, CancellationToken cancellationToken)
	{
		byte type = packet.Span[0];

		if (extensions.OfType(type) is { } own)
		{
			return await AddedAsync(own, type, id, packet[SHORTEST_REQUEST..], cancellationToken).ConfigureAwait(false);
		}

		SshSftpMessage answer;

		switch (SshSftpCodec.Decode(packet, _version))
		{
			case SshSftpExtendedMessage extended when extensions.Named(extended.Name) is { } named:
				return await AddedAsync(named, type, id, extended.Data, cancellationToken).ConfigureAwait(false);

			case SshSftpIdentifiedMessage request:
				answer = await DispatchAsync(request, cancellationToken).ConfigureAwait(false);
				break;

			default:
				answer = Status(id, SshSftpStatusCode.OperationUnsupported);
				break;
		}

		// A name or an attribute of the file system that cannot be written fails the request here.
		return SshSftpCodec.Encode(answer, _version);
	}

	private ValueTask<SshSftpMessage> DispatchAsync(SshSftpIdentifiedMessage request, CancellationToken cancellationToken) => request switch
	{
		// Version 6 has a server refuse an attribute extension it does not know, and none is known (draft 13 section
		// 7.14). Before it they are passed over (draft 02 section 5).
		_ when _version >= 6 && AttributesOf(request) is { ExtendedAttributes.Count: > 0 } =>
			ValueTask.FromResult<SshSftpMessage>(Status(request.RequestId, SshSftpStatusCode.OperationUnsupported)),
		SshSftpOpenMessage open => OpenAsync(open, cancellationToken),
		SshSftpReadMessage read => MeasureReadAsync(read, cancellationToken),
		SshSftpWriteMessage write => MeasureWriteAsync(write, cancellationToken),
		SshSftpHandleMessage { Type: SshSftpPacketTypes.CLOSE } close => CloseAsync(close),
		SshSftpHandleMessage { Type: SshSftpPacketTypes.FSTAT } describe => DescribeAsync(describe, cancellationToken),
		SshSftpHandleMessage { Type: SshSftpPacketTypes.READDIR } list => ListAsync(list, cancellationToken),
		SshSftpHandleAttributesMessage change => ChangeAsync(change, cancellationToken),
		SshSftpPathMessage { Type: SshSftpPacketTypes.STAT or SshSftpPacketTypes.LSTAT } describe => DescribeAsync(describe, cancellationToken),
		SshSftpPathMessage { Type: SshSftpPacketTypes.OPENDIR } open => OpenFolderAsync(open, cancellationToken),
		SshSftpPathMessage { Type: SshSftpPacketTypes.REMOVE or SshSftpPacketTypes.RMDIR } remove => RemoveAsync(remove, cancellationToken),
		SshSftpPathMessage { Type: SshSftpPacketTypes.REALPATH } real => RealPathAsync(real, cancellationToken),
		SshSftpPathMessage { Type: SshSftpPacketTypes.READLINK } link => ReadLinkAsync(link, cancellationToken),
		SshSftpPathAttributesMessage { Type: SshSftpPacketTypes.SETSTAT } change => ChangeAsync(change, cancellationToken),
		SshSftpPathAttributesMessage { Type: SshSftpPacketTypes.MKDIR } make => MakeFolderAsync(make, cancellationToken),
		SshSftpRenameMessage rename => RenameAsync(rename, cancellationToken),
		SshSftpLinkMessage link => LinkAsync(link, cancellationToken),
		SshSftpLockMessage held => LockAsync(held, cancellationToken),
		SshSftpExtendedMessage extended => ExtendedAsync(extended, cancellationToken),

		// What only a server sends.
		// Gap SFT-G14.
		_ => ValueTask.FromResult<SshSftpMessage>(Status(request.RequestId, SshSftpStatusCode.OperationUnsupported)),
	};

	private static SshSftpAttributes? AttributesOf(SshSftpIdentifiedMessage request) => request switch
	{
		SshSftpOpenMessage open => open.Request.Attributes,
		SshSftpPathAttributesMessage change => change.Attributes,
		SshSftpHandleAttributesMessage change => change.Attributes,
		_ => null,
	};

	// The text says what the code says and nothing of what happened, which can name paths of the host.
	private static SshSftpStatusMessage Status(uint id, SshSftpStatusCode code) => new(id, code, code switch
	{
		SshSftpStatusCode.Ok => "Success",
		SshSftpStatusCode.Eof => "End of file",
		SshSftpStatusCode.NoSuchFile => "No such file",
		SshSftpStatusCode.PermissionDenied => "Permission denied",
		SshSftpStatusCode.BadMessage => "Bad message",
		SshSftpStatusCode.OperationUnsupported => "Operation unsupported",
		SshSftpStatusCode.InvalidHandle => "Invalid handle",
		SshSftpStatusCode.QuotaExceeded => "Quota exceeded",
		_ => "Failure",
	});

	private SshSftpStatusCode Failure(Exception exception)
	{
		SshSftpStatusCode code = exception switch
		{
			// Only a client says that there is no connection, and a failure is never a success.
			SshSftpException { Status: SshSftpStatusCode.Ok or SshSftpStatusCode.NoConnection or SshSftpStatusCode.ConnectionLost } => SshSftpStatusCode.Failure,
			SshSftpException known => known.Status,
			UnauthorizedAccessException => SshSftpStatusCode.PermissionDenied,
			FileNotFoundException or DirectoryNotFoundException => SshSftpStatusCode.NoSuchFile,
			NotSupportedException => SshSftpStatusCode.OperationUnsupported,
			_ => SshSftpStatusCode.Failure,
		};

		if (exception is SshSftpException or UnauthorizedAccessException or IOException or NotSupportedException)
		{
			SshSftpServerLog.RequestFailed(logger, exception.GetType().Name);
		}
		else
		{
			SshSftpServerLog.FileSystemFailed(logger, exception.GetType().Name);
		}

		// Version 3 has one code for what is missing, whether it is the file or the way to it.
		return code == SshSftpStatusCode.NoSuchPath && _version == OLDEST_VERSION ? SshSftpStatusCode.NoSuchFile : code;
	}

	private static SshSftpException Invalid(SshSftpStatusCode code) => new("The request cannot be carried out.") { Status = code };

	// Asked before the file system is, so that nothing is opened that cannot be kept.
	private void DemandRoomForAHandle()
	{
		// Gap SFT-G4.
		if (_handles.Count >= limits.MaximumOpenHandles)
		{
			throw Invalid(SshSftpStatusCode.Failure);
		}
	}

	private SshSftpHandleReplyMessage Keep(uint id, SshSftpServerHandle handle)
	{
		byte[] name = RandomNumberGenerator.GetBytes(HANDLE_LENGTH);
		_handles.Add(BinaryPrimitives.ReadUInt128BigEndian(name), handle);

		return new SshSftpHandleReplyMessage(id, name);
	}

	private SshSftpServerHandle Held(ReadOnlyMemory<byte> handle) =>
		handle.Length == HANDLE_LENGTH && _handles.TryGetValue(BinaryPrimitives.ReadUInt128BigEndian(handle.Span), out SshSftpServerHandle? held)
			? held
			: throw Invalid(SshSftpStatusCode.InvalidHandle);
}
