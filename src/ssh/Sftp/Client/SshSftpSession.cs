// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Threading.Channels;

namespace GoldBull.Ssh.Sftp.Client;

/// <summary>
/// The requests and replies of one channel: it gives out the identifiers, sends in the order asked and brings each reply
/// to its caller.
/// </summary>
/// <remarks>
/// <para>
/// The server is not trusted. A reply that no request waits for, or that does not answer the one it names, ends the
/// session. A request counts towards the most that are outstanding until its reply arrives or its caller stops waiting.
/// One that was sent and given up is still remembered, so that its reply is known when it comes; when more than four
/// times the most are remembered the session ends, so a server that stops answering cannot make the client hold more.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 sections 3 and 7.
/// </para>
/// </remarks>
internal sealed class SshSftpSession : IAsyncDisposable
{
	// The type and the identifier.
	private const int HEADER_LENGTH = sizeof(byte) + sizeof(uint);

	// Times the most outstanding requests: how many given up ones are remembered before the session ends.
	private const int REMEMBERED = 4;

	// The first of the packet types version 4 and later leave to extensions.
	private const byte FIRST_EXTENSION_TYPE = 210;

	/// <summary>How long a close waits for its reply before the caller is let go.</summary>
	private static readonly TimeSpan CloseWait = TimeSpan.FromSeconds(30);

	private readonly ISshChannel _channel;
	private readonly SshSftpPacketTransport _transport;
	private readonly TimeProvider _timeProvider;

	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "A caller can give a slot back after the session ended.")]
	private readonly SemaphoreSlim _slots;
	private readonly Lock _gate = new();
	private readonly Dictionary<uint, SshSftpPendingRequest> _pending = [];
	private readonly Channel<SshSftpPendingRequest> _outbox = System.Threading.Channels.Channel.CreateUnbounded<SshSftpPendingRequest>();
	private readonly CancellationTokenSource _stop = new();
	private readonly TaskCompletionSource _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private (SshSftpStatusCode Status, string Reason, Exception? Cause)? _failure;
	private Task _reading = Task.CompletedTask;
	private Task _writing = Task.CompletedTask;
	private readonly long _mostGivenUp;
	private long _givenUp;
	private uint _lastId;
	private bool _disposed;

	public SshSftpSession(ISshChannel channel, SshSftpPacketTransport transport, int version, int maximumOutstandingRequests, TimeProvider timeProvider)
	{
		_channel = channel;
		_transport = transport;
		_timeProvider = timeProvider;
		_slots = new SemaphoreSlim(maximumOutstandingRequests);
		_mostGivenUp = (long)REMEMBERED * maximumOutstandingRequests;
		Version = version;
	}

	public int Version { get; }

	/// <summary>Starts to send and to read, after the versions were exchanged.</summary>
	public void Start()
	{
		_reading = Task.Run(ReadRepliesAsync);
		_writing = Task.Run(SendRequestsAsync);
	}

	/// <summary>Sends a request once fewer than the most are outstanding.</summary>
	/// <param name="request">The request; its identifier is replaced.</param>
	/// <param name="abandoned">What is done with a reply that arrives after the caller stopped waiting.</param>
	/// <param name="admit">Throws when the request may no longer be sent; runs in the order requests are sent.</param>
	/// <param name="cancellationToken">Stops the wait; a request that was not sent yet is then not sent.</param>
	/// <param name="keepReply">
	/// Whether the reply is still wanted after the token is cancelled; it then only stops the wait for a free slot.
	/// </param>
	public async ValueTask<SshSftpPendingRequest> PostAsync(
		SshSftpIdentifiedMessage request,
		Action<SshSftpIdentifiedMessage>? abandoned,
		Action? admit,
		CancellationToken cancellationToken,
		bool keepReply = false)
	{
		ObjectDisposedException.ThrowIf(_disposed, typeof(ISshSftpClient));
		cancellationToken.ThrowIfCancellationRequested();
		await _slots.WaitAsync(cancellationToken).ConfigureAwait(false);

		try
		{
			return Post(request, holdsSlot: true, abandoned, admit, keepReply ? CancellationToken.None : cancellationToken);
		}
		catch
		{
			_ = _slots.Release();
			throw;
		}
	}

	/// <summary>
	/// Sends a <c>CLOSE</c>. It does not wait for a free slot, so that a server that stopped answering cannot keep a
	/// caller from letting go of a handle.
	/// </summary>
	/// <returns>The request, or <see langword="null"/> when the session is over and the handle with it.</returns>
	public SshSftpPendingRequest? PostClose(ReadOnlyMemory<byte> handle)
	{
		try
		{
			return Post(new SshSftpHandleMessage(0, SshSftpPacketTypes.CLOSE, handle), holdsSlot: false, abandoned: null, admit: null, CancellationToken.None);
		}
		catch (SshSftpException)
		{
			return null;
		}
	}

	/// <summary>Waits a while for the reply to a <c>CLOSE</c>.</summary>
	/// <returns>The reply, or <see langword="null"/> when none came.</returns>
	public async ValueTask<SshSftpStatusMessage?> CloseReplyAsync(SshSftpPendingRequest? close)
	{
		if (close is null)
		{
			return null;
		}

		try
		{
			return await close.Reply.WaitAsync(CloseWait, _timeProvider).ConfigureAwait(false) as SshSftpStatusMessage;
		}
		catch (Exception failure) when (failure is TimeoutException or SshSftpException)
		{
			return null;
		}
	}

	/// <summary>Gets a token that is cancelled when what is sent while a file closes has had its time.</summary>
	public CancellationTokenSource CloseDeadline() => new(CloseWait, _timeProvider);

	public async ValueTask DisposeAsync()
	{
		lock (_gate)
		{
			if (_disposed)
			{
				return;
			}

			_disposed = true;
		}

		Fail(SshSftpStatusCode.NoConnection, "The client was disposed.");
		await _ended.Task.ConfigureAwait(false);
		await Task.WhenAll(_reading, _writing).ConfigureAwait(false);
		_stop.Dispose();
	}

	/// <summary>Gets the number of further requests that can be outstanding now.</summary>
	public int FreeRequests => _slots.CurrentCount;

	private SshSftpPendingRequest Post(
		SshSftpIdentifiedMessage request,
		bool holdsSlot,
		Action<SshSftpIdentifiedMessage>? abandoned,
		Action? admit,
		CancellationToken cancellationToken)
	{
		// What the version cannot say fails here, before anything is sent.
		ReadOnlyMemory<byte> packet = SshSftpCodec.Encode(request, Version);

		lock (_gate)
		{
			ThrowIfOver();
			admit?.Invoke();
			cancellationToken.ThrowIfCancellationRequested();

			do
			{
				_lastId = unchecked(_lastId + 1);
			}
			while (_pending.ContainsKey(_lastId));

			// The identifier follows the type. The packet is this request's own copy.
			_ = MemoryMarshal.TryGetArray(packet, out ArraySegment<byte> bytes);
			BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(1), _lastId);

			SshSftpPendingRequest pending = new(_lastId, request, packet) { HoldsSlot = holdsSlot, Abandoned = abandoned };
			_pending.Add(_lastId, pending);
			_ = _outbox.Writer.TryWrite(pending);

			// Last, since a token that is cancelled by now runs this at once.
			pending.CancelWith(GiveUp, cancellationToken);

			return pending;
		}
	}

	// The caller stopped waiting: the place of a request that was sent is free for another one, and its identifier stays
	// known while a reply can still come. One that is still queued keeps its place until the writer passes over it, so
	// that the queue cannot grow while nothing is read.
	private void GiveUp(SshSftpPendingRequest pending)
	{
		lock (_gate)
		{
			if (!pending.Sent || !pending.HoldsSlot || !_pending.TryGetValue(pending.Id, out SshSftpPendingRequest? known) || known != pending)
			{
				return;
			}

			pending.HoldsSlot = false;
			pending.GivenUp = true;
			_ = _slots.Release();

			if (++_givenUp <= _mostGivenUp)
			{
				return;
			}
		}

		Fail(SshSftpStatusCode.ConnectionLost, "The server leaves too many requests without a reply.");
	}

	private void ThrowIfOver()
	{
		if (_failure is { } failure)
		{
			throw new SshSftpException(failure.Reason, failure.Cause) { Status = failure.Status };
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever ends the sending ends the session, and each caller is told.")]
	private async Task SendRequestsAsync()
	{
		try
		{
			await foreach (SshSftpPendingRequest pending in _outbox.Reader.ReadAllAsync(_stop.Token).ConfigureAwait(false))
			{
				lock (_gate)
				{
					if (_failure is not null)
					{
						return;
					}

					// Its caller gave up before it was sent: no reply will come.
					if (pending.Reply.IsCanceled)
					{
						if (_pending.Remove(pending.Id))
						{
							_ = _slots.Release();
						}

						continue;
					}

					pending.Sent = true;
				}

				await _transport.WriteAsync(pending.Packet, _stop.Token).ConfigureAwait(false);
			}
		}
		catch (Exception failure)
		{
			Fail(SshSftpStatusCode.ConnectionLost, "A request could not be sent.", failure);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever ends the reading ends the session, and each caller is told.")]
	private async Task ReadRepliesAsync()
	{
		try
		{
			while (await _transport.ReadAsync(_stop.Token).ConfigureAwait(false) is ReadOnlyMemory<byte> packet)
			{
				if (Read(packet) is not SshSftpIdentifiedMessage reply || !Deliver(reply, packet))
				{
					Fail(SshSftpStatusCode.BadMessage, "The server sent a reply that no request asked for.");

					return;
				}
			}

			Fail(SshSftpStatusCode.ConnectionLost, "The server ended the session.");
		}
		catch (SshSftpException failure)
		{
			Fail(SshSftpStatusCode.BadMessage, "The server sent a packet that breaks the protocol.", failure);
		}
		catch (Exception failure)
		{
			Fail(SshSftpStatusCode.ConnectionLost, "The session was lost.", failure);
		}
	}

	// The reply to a consumer's request is handed over unread: the extension says what it holds. A status is read, since it
	// says whether the request failed.
	private SshSftpMessage Read(ReadOnlyMemory<byte> packet)
	{
		if (packet.Length >= HEADER_LENGTH && IsExtensionReply(packet.Span[0]))
		{
			uint id = BinaryPrimitives.ReadUInt32BigEndian(packet.Span[1..]);

			lock (_gate)
			{
				if (_pending.TryGetValue(id, out SshSftpPendingRequest? pending) && SshSftpKnownExtensions.IsConsumers(pending.Request))
				{
					return new SshSftpExtendedReplyMessage(id, packet[HEADER_LENGTH..]);
				}
			}
		}

		return SshSftpCodec.Decode(packet, Version);
	}

	// What an extension may answer with: a standard reply, an extended one or, from version 4, a type of its own.
	private bool IsExtensionReply(byte type) => type is (>= SshSftpPacketTypes.HANDLE and <= SshSftpPacketTypes.ATTRS) or SshSftpPacketTypes.EXTENDED_REPLY
		|| (type >= FIRST_EXTENSION_TYPE && Version > 3);

	private bool Deliver(SshSftpIdentifiedMessage reply, ReadOnlyMemory<byte> packet)
	{
		SshSftpPendingRequest? pending;

		lock (_gate)
		{
			if (!_pending.TryGetValue(reply.RequestId, out pending) || !pending.Sent || !Answers(pending.Request, reply))
			{
				return false;
			}

			_ = _pending.Remove(reply.RequestId);

			if (pending.GivenUp)
			{
				_givenUp--;
			}
		}

		if (SshSftpKnownExtensions.IsConsumers(pending.Request))
		{
			pending.ReplyPacket = packet;
		}

		if (pending.HoldsSlot)
		{
			_ = _slots.Release();
		}

		pending.Complete(reply);

		return true;
	}

	// A request for a value is answered with that value or with a status that says why not; every other one with a status.
	private static bool Answers(SshSftpIdentifiedMessage request, SshSftpIdentifiedMessage reply)
	{
		// Any status is an answer to a consumer, OK among them.
		if (SshSftpKnownExtensions.IsConsumers(request))
		{
			return reply is SshSftpExtendedReplyMessage or SshSftpStatusMessage;
		}

		bool? value = request switch
		{
			SshSftpExtendedMessage { Name: SshSftpKnownExtensions.HOME_DIRECTORY or SshSftpKnownExtensions.MAKE_TEMPORARY_FOLDER } =>
				reply is SshSftpNameMessage { Entries.Count: 1 },
			SshSftpExtendedMessage
			{
				Name: SshSftpKnownExtensions.SPACE_AVAILABLE or SshSftpKnownExtensions.CHECK_FILE_HANDLE or SshSftpKnownExtensions.CHECK_FILE_NAME
			} => reply is SshSftpExtendedReplyMessage,
			SshSftpOpenMessage or SshSftpPathMessage { Type: SshSftpPacketTypes.OPENDIR } => reply is SshSftpHandleReplyMessage,
			SshSftpReadMessage read => reply is SshSftpDataMessage data && data.Data.Length <= read.Length,
			SshSftpHandleMessage { Type: SshSftpPacketTypes.READDIR } => reply is SshSftpNameMessage,
			SshSftpPathMessage { Type: SshSftpPacketTypes.REALPATH or SshSftpPacketTypes.READLINK } => reply is SshSftpNameMessage { Entries.Count: 1 },
			SshSftpPathMessage { Type: SshSftpPacketTypes.STAT or SshSftpPacketTypes.LSTAT } or SshSftpHandleMessage { Type: SshSftpPacketTypes.FSTAT } =>
				reply is SshSftpAttributesMessage,
			_ => null,
		};

		return reply is SshSftpStatusMessage status ? value is null || status.Code != SshSftpStatusCode.Ok : value == true;
	}

	private void Fail(SshSftpStatusCode status, string reason, Exception? cause = null)
	{
		SshSftpPendingRequest[] waiting;

		lock (_gate)
		{
			if (_failure is not null)
			{
				return;
			}

			_failure = (status, reason, cause);
			waiting = [.. _pending.Values];
			_pending.Clear();
			_ = _outbox.Writer.TryComplete();
		}

		foreach (SshSftpPendingRequest pending in waiting)
		{
			// Each slot that is given back lets one waiting caller learn that the session is over.
			if (pending.HoldsSlot)
			{
				_ = _slots.Release();
			}

			pending.Fail(new SshSftpException(reason, cause) { Status = status });
		}

		_ = EndAsync();
	}

	private async Task EndAsync()
	{
		await Task.Yield();
		await _stop.CancelAsync().ConfigureAwait(false);

		// The session is over; why the channel did not close cleanly changes nothing.
		await _channel.DisposeAsync().AsTask().ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		_ = _ended.TrySetResult();
	}
}
