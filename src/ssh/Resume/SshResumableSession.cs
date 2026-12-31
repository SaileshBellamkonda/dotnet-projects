// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Client.Sessions;
using GoldBull.Ssh.Protocol.Connection;

namespace GoldBull.Ssh.Resume;

/// <summary>
/// One shell or command and the connection it is on now. Its secrets are held in memory only and cleared when the session
/// is over.
/// </summary>
/// <remarks>Specification: RFC 4254 sections 5 and 6; RFC 4253 section 8.</remarks>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "It is disposed asynchronously; the semaphores have no wait handle.")]
[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "A semaphore may still be released by a call that runs.")]
internal sealed class SshResumableSession : ISshResumableSession
{
	private readonly ISshClient _client;
	private readonly SshConnectionIdentity _identity;
	private readonly int _replay;
	private readonly Lock _gate = new();
	private readonly SemaphoreSlim _resuming = new(1, 1);

	// One window change at a time, each the newest, so that an older size never arrives after a newer one.
	private readonly SemaphoreSlim _sizing = new(1, 1);
	private SshTerminalSize? _size;
	private readonly TaskCompletionSource<SshSessionExit> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private ISshConnection _connection;
	private ISshChannel? _channel;

	// The replayed bytes of a session that can be resumed; an ordinary session has none.
	private SshResumeStream? _replayed;
	private Stream _stream = Stream.Null;

	// The key the server proved first, the last secret it is known to have, and those of the attempts since.
	private SshPublicKey? _serverKey;
	private byte[] _secret = [];
	private readonly List<byte[]> _unanswered = [];
	private SshResumeException? _gaveUp;
	private bool _over;
	private bool _disposed;

	private SshResumableSession(ISshClient client, SshConnectionIdentity identity, int replay, ISshConnection connection)
	{
		_client = client;
		_identity = identity;
		_replay = replay;
		_connection = connection;
	}

	public ISshConnection Connection
	{
		get
		{
			lock (_gate)
			{
				return _connection;
			}
		}
	}

	public Stream Stream => _stream;

	public bool CanResume
	{
		get
		{
			lock (_gate)
			{
				return _replayed is not null && _gaveUp is null && !_over && !_disposed;
			}
		}
	}

	public Task<SshSessionExit> Completion => _completion.Task;

	public static async ValueTask<SshResumableSession> StartAsync(
		ISshClient client,
		SshConnectionIdentity identity,
		int replay,
		IReadOnlyList<SshRequest> preparing,
		IReadOnlyList<SshRequest> variables,
		SshRequest start,
		string refusal,
		CancellationToken cancellationToken)
	{
		ISshConnection connection = await client.ConnectAsync(identity, cancellationToken).ConfigureAwait(false);
		SshResumableSession session = new(client, identity, replay, connection);

		try
		{
			await session.OpenAsync(preparing, variables, start, refusal, cancellationToken).ConfigureAwait(false);

			return session;
		}
		catch
		{
			await session.DisposeAsync().ConfigureAwait(false);

			throw;
		}
	}

	public async ValueTask ResizeAsync(SshTerminalSize size, CancellationToken cancellationToken = default)
	{
		lock (_gate)
		{
			ThrowIfOver();
			_size = size;
		}

		await SendSizeAsync(cancellationToken).ConfigureAwait(false);
	}

	public async ValueTask SignalAsync(string signalName, CancellationToken cancellationToken = default)
	{
		SshRequest signal = SshSessionRequests.Signal(signalName);
		ISshChannel channel;

		lock (_gate)
		{
			ThrowIfOver();

			// Between two connections there is nothing to send it on, and it is not kept for the next one.
			channel = _channel ?? throw new SshDisconnectedException("The connection is lost.");
		}

		await channel.SendRequestAsync(signal, cancellationToken).ConfigureAwait(false);
	}

	public async ValueTask ResumeAsync(CancellationToken cancellationToken = default)
	{
		await _resuming.WaitAsync(cancellationToken).ConfigureAwait(false);

		try
		{
			await AttachAsync(cancellationToken).ConfigureAwait(false);

			// The program learns the size the terminal has now. The attach has happened, so nothing fails it any more.
			try
			{
				await SendSizeAsync(CancellationToken.None).ConfigureAwait(false);
			}
			catch (Exception exception) when (exception is SshException or ObjectDisposedException)
			{
				// The session ended or lost its connection again, which its other members say.
			}
		}
		finally
		{
			_resuming.Release();
		}
	}

	public async ValueTask DisposeAsync()
	{
		ISshChannel? channel;
		ISshConnection connection;

		lock (_gate)
		{
			if (_disposed)
			{
				return;
			}

			_disposed = true;
			channel = _channel;
			connection = _connection;
			_channel = null;
		}

		_completion.TrySetCanceled();

		// Over a connection that is gone, nothing reaches the server, which holds the session until its time is over.
		if (channel is not null)
		{
			await channel.DisposeAsync().ConfigureAwait(false);
		}

		await connection.DisposeAsync().ConfigureAwait(false);

		if (_replayed is not null)
		{
			await _replayed.DisposeAsync().ConfigureAwait(false);
		}

		await _stream.DisposeAsync().ConfigureAwait(false);
		Forget();
	}

	// A connection can resume when both sides said so, windows bound what is sent, and the server proved a host key.
	private static bool Offers(ISshConnection connection, out SshPublicKey? serverKey)
	{
		serverKey = (connection as ISshServerKeySource)?.HostKey;

		return serverKey is not null
			&& connection is ISshDroppableConnection { IsFlowControlled: true }
			&& connection.PeerExtensions.TryGetValue(SshResumeNames.EXTENSION, out ReadOnlyMemory<byte> value)
			&& value.Span.SequenceEqual("1"u8);
	}

	private static SshResumeException Failed(SshResumeFailure failure, string message, Exception? cause = null) =>
		new(message, cause) { Failure = failure };

	private async ValueTask OpenAsync(
		IReadOnlyList<SshRequest> preparing,
		IReadOnlyList<SshRequest> variables,
		SshRequest start,
		string refusal,
		CancellationToken cancellationToken)
	{
		ISshChannel channel;
		bool resumable = Offers(_connection, out SshPublicKey? serverKey);

		if (resumable)
		{
			channel = await _connection.OpenChannelAsync(
				SshResumeNames.EXTENSION,
				new SshChannelOptions { Data = SshResumeWire.New(_replay), WindowSize = (uint)_replay, IsSession = true },
				cancellationToken).ConfigureAwait(false);
			_secret = SshResumeWire.Secret(channel.PeerData.Span);
			_serverKey = serverKey;
		}
		else
		{
			channel = await _connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: cancellationToken).ConfigureAwait(false);
		}

		_channel = channel;

		// Asked for before the start: what arrives for a stream nobody asked for is discarded.
		Stream errors = channel.GetExtendedDataStream(SshExtendedDataTypes.STANDARD_ERROR);

		foreach (SshRequest prepared in preparing)
		{
			if (!await channel.SendRequestAsync(prepared, cancellationToken).ConfigureAwait(false))
			{
				throw new SshException("The server refused the terminal.");
			}
		}

		foreach (SshRequest variable in variables)
		{
			// A refusal stops nothing.
			await channel.SendRequestAsync(variable, cancellationToken).ConfigureAwait(false);
		}

		if (!await channel.SendRequestAsync(start, cancellationToken).ConfigureAwait(false))
		{
			throw new SshException(refusal);
		}

		// An empty secret says that the server keeps nothing for this login; a resumable session is one with a secret.
		if (_secret.Length > 0)
		{
			_replayed = new SshResumeStream(_replay);
			_replayed.Attach(channel, 0);
			_stream = _replayed;
		}
		else if (resumable)
		{
			_stream = channel.Stream;
		}
		else
		{
			_stream = Merged(channel.Stream, errors);
		}

		Watch(_connection, channel);
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session disposes its stream.")]
	private static SshMergedStream Merged(Stream output, Stream errors) => new SshMergedStream(output, errors);

	private void Watch(ISshConnection connection, ISshChannel channel) =>
		_ = channel.Closed.ContinueWith(
			_ => Closed(connection, channel),
			CancellationToken.None,
			TaskContinuationOptions.None,
			TaskScheduler.Default);

	// The channel of the session closed: the server ended the session, or the connection is gone.
	private void Closed(ISshConnection connection, ISshChannel channel)
	{
		lock (_gate)
		{
			if (_channel != channel || _disposed)
			{
				return;
			}
		}

		if (connection is ISshDroppableConnection { IsEnded: true } ended)
		{
			// The server ends every session with its disconnect message. Without one, the transport was lost: an ordinary
			// session ends with it, and a resumable one waits for a resume.
			if (ended.Disconnection is { SentByPeer: true } disconnect)
			{
				Disconnected(channel, disconnect);
			}
			else if (_replayed is null)
			{
				_completion.TrySetException(new SshDisconnectedException("The connection was lost."));
			}

			return;
		}

		lock (_gate)
		{
			_over = true;
		}

		_replayed?.Finish();
		_completion.TrySetResult((channel as ISshSessionExitSource)?.ProgramExit ?? new SshSessionExit());
		Forget();
	}

	// The server ended the connection on purpose, and with it the session.
	private void Disconnected(ISshChannel channel, SshDisconnect disconnect)
	{
		SshDisconnectedException ended = new("The server ended the connection.")
		{
			DisconnectReason = disconnect.Reason,
			Disconnect = disconnect,
		};

		lock (_gate)
		{
			_over = true;
		}

		_replayed?.Finish(ended);

		// How the program ended is kept where the server still said it.
		if ((channel as ISshSessionExitSource)?.ProgramExit is SshSessionExit exit)
		{
			_completion.TrySetResult(exit);
		}
		else
		{
			_completion.TrySetException(ended);
		}

		Forget();
	}

	// The caller holds the lock.
	private void ThrowIfOver()
	{
		ObjectDisposedException.ThrowIf(_disposed, this);

		if (_over || _gaveUp is not null)
		{
			throw new SshException("The session has ended.");
		}
	}

	private async ValueTask SendSizeAsync(CancellationToken cancellationToken)
	{
		await _sizing.WaitAsync(cancellationToken).ConfigureAwait(false);

		try
		{
			ISshChannel? channel;
			SshTerminalSize? size;

			lock (_gate)
			{
				channel = _channel;
				size = _size;
			}

			// Between two connections the resume sends it.
			if (channel is null || size is not SshTerminalSize newest)
			{
				return;
			}

			try
			{
				await channel.SendRequestAsync(SshSessionRequests.WindowChange(newest), cancellationToken).ConfigureAwait(false);
			}
			catch (SshDisconnectedException) when (_replayed is not null)
			{
				// Kept for the resume.
			}
		}
		finally
		{
			_sizing.Release();
		}
	}

	private async ValueTask AttachAsync(CancellationToken cancellationToken)
	{
		ISshConnection current;
		ISshChannel? channel;

		lock (_gate)
		{
			ObjectDisposedException.ThrowIf(_disposed, this);
			current = _connection;
			channel = _channel;
		}

		// A disconnect of the server that the watching of the channel has not yet seen ends the session here.
		if (channel is not null && current is ISshDroppableConnection { Disconnection: { SentByPeer: true } disconnect })
		{
			Disconnected(channel, disconnect);
		}

		if (_gaveUp is not null)
		{
			throw Failed(_gaveUp.Failure, _gaveUp.Message);
		}

		if (_replayed is null)
		{
			throw Failed(SshResumeFailure.NotAvailable, "The session cannot be resumed.");
		}

		if (_over)
		{
			throw Failed(SshResumeFailure.Refused, "The session has ended.");
		}

		ISshConnection connection = await ConnectAgainAsync(cancellationToken).ConfigureAwait(false);
		bool attached = false;

		try
		{
			if (!Offers(connection, out _))
			{
				throw Failed(SshResumeFailure.NotAvailable, "The server does not support resume now.");
			}

			await AttachAsync(connection, _replayed, cancellationToken).ConfigureAwait(false);
			attached = true;
		}
		finally
		{
			// Without a disconnect message: one that arrived at a server that had taken the attach would end the session.
			if (!attached)
			{
				if (connection is ISshDroppableConnection given)
				{
					await given.DropAsync().ConfigureAwait(false);
				}

				await connection.DisposeAsync().ConfigureAwait(false);
			}
		}
	}

	private async ValueTask<ISshConnection> ConnectAgainAsync(CancellationToken cancellationToken)
	{
		try
		{
			// The same key, checked during the key exchange: nothing of this session goes to another server.
			return await _client.ConnectAsync(_identity with { ExpectedHostKey = _serverKey }, cancellationToken).ConfigureAwait(false);
		}
		catch (SshHostKeyException exception)
		{
			throw Failed(SshResumeFailure.HostKeyChanged, "The server showed another host key.", exception);
		}
		catch (SshClientMiddlewareRefusedException exception)
		{
			// Final: the session ends here, so that no later call tries again.
			GiveUp(SshResumeFailure.Refused, "A middleware of the client refused the connection.", exception);

			throw;
		}
	}

	private async ValueTask AttachAsync(ISshConnection connection, SshResumeStream stream, CancellationToken cancellationToken)
	{
		ISshConnection old;

		lock (_gate)
		{
			old = _connection;
			_channel = null;
		}

		// Stops reading the old channel before the count is said, and gives the old connection up without a word.
		ulong read = stream.Detach();

		if (old is ISshDroppableConnection lost)
		{
			await lost.DropAsync().ConfigureAwait(false);
		}

		List<byte[]> candidates = [_secret, .. _unanswered];

		if (candidates.Count > SshResumeWire.MAXIMUM_CANDIDATES)
		{
			GiveUp(SshResumeFailure.Refused, "Too many attempts went unanswered.");
		}

		byte[] next = RandomNumberGenerator.GetBytes(SshResumeWire.SECRET_LENGTH);
		_unanswered.Add(next);
		ISshChannel channel;

		try
		{
			SshChannelOptions options = new() { Data = SshResumeWire.Attach(candidates, next, read), WindowSize = (uint)_replay, IsSession = true };
			channel = connection is ISshReattachingConnection reattaching
				? await reattaching.ReattachSessionAsync(SshResumeNames.EXTENSION, options, cancellationToken).ConfigureAwait(false)
				: await connection.OpenChannelAsync(SshResumeNames.EXTENSION, options, cancellationToken).ConfigureAwait(false);
		}
		catch (SshChannelOpenException refused)
		{
			// An answered attempt changed nothing on the server.
			_unanswered.Remove(next);
			Refused(refused);

			throw;
		}
		catch
		{
			// No answer: the server may have taken the next secret. A message that arrived would end the session.
			if (connection is ISshDroppableConnection unanswered)
			{
				await unanswered.DropAsync().ConfigureAwait(false);
			}

			throw;
		}

		ulong serverRead = SshResumeWire.ServerRead(channel.PeerData.Span);

		// The older ones serve no longer.
		_ = _unanswered.Remove(next);
		Forget();
		_secret = next;
		_unanswered.Clear();

		if (!stream.CanServe(serverRead))
		{
			await channel.DisposeAsync().ConfigureAwait(false);
			GiveUp(SshResumeFailure.ReplayLost, "The server asks for data that is no longer kept.");
		}

		bool disposed;

		lock (_gate)
		{
			disposed = _disposed;

			if (!disposed)
			{
				_connection = connection;
				_channel = channel;
			}
		}

		if (disposed)
		{
			// The session was disposed of meanwhile, so it ends on the server.
			await channel.DisposeAsync().ConfigureAwait(false);
			await connection.DisposeAsync().ConfigureAwait(false);
			ObjectDisposedException.ThrowIf(disposed, this);
		}

		// Data of standard error comes as ordinary data; what arrives of another kind is dropped.
		stream.Attach(channel, serverRead);
		Watch(connection, channel);
	}

	// A refusal that is final ends the session here, so that its secret is never shown again.
	private void Refused(SshChannelOpenException refused)
	{
		switch (refused.FailureReason)
		{
			case SshChannelOpenFailureReason.AdministrativelyProhibited:
				GiveUp(SshResumeFailure.Refused, "The server refused the resume.", refused);
				break;
			case SshChannelOpenFailureReason.ConnectFailed:
				GiveUp(SshResumeFailure.ReplayLost, "Data that was not received can no longer be sent again.", refused);
				break;
			case SshChannelOpenFailureReason.ResourceShortage:
				throw Failed(SshResumeFailure.TryLater, "The server cannot resume the session now.", refused);
			default:
				throw Failed(SshResumeFailure.NotAvailable, "The server does not take a resume.", refused);
		}
	}

	[DoesNotReturn]
	private void GiveUp(SshResumeFailure failure, string message, Exception? cause = null)
	{
		SshResumeException given = Failed(failure, message, cause);

		lock (_gate)
		{
			_gaveUp = given;
		}

		_replayed?.Fail(given);
		_completion.TrySetException(given);
		Forget();

		throw given;
	}

	private void Forget()
	{
		CryptographicOperations.ZeroMemory(_secret);
		_unanswered.ForEach(static secret => CryptographicOperations.ZeroMemory(secret));
	}
}
