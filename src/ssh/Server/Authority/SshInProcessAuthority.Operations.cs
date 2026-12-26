// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Handlers;
using GoldBull.Ssh.Server.Hosting;

namespace GoldBull.Ssh.Server.Authority;

// What a connection asks for once somebody has logged in: sessions, forwarding and the streams of both.
// Specification: RFC 4254 sections 5 to 7.
internal sealed partial class SshInProcessAuthority
{
	private readonly TaskCompletionSource _violated = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private readonly Dictionary<uint, SshAuthoritySession> _sessions = [];
	private readonly HashSet<SshAuthoritySession> _attachable = [];
	private SshAuthorityStreams? _streams;
	private SshAuthorityListeners? _listeners;
	private SshServerConnection? _host;
	private uint _sessionsIssued;

	/// <summary>Gets a task that completes once the protocol side has asked for what it cannot have.</summary>
	/// <value>The connection then ends.</value>
	public Task Violated => _violated.Task;

	/// <inheritdoc />
	public IAsyncDisposable Listeners => ListenersOfTheConnection();

	/// <summary>Gives the authority what the server runs with, its audit trail and its approvals.</summary>
	/// <param name="host">The connection of the server the authority decides for.</param>
	public void Serve(SshServerConnection host)
	{
		ArgumentNullException.ThrowIfNull(host);
		_host = host;
		_ = Violated.ContinueWith(
			_ => host.DisconnectAsync(SshDisconnectReason.ProtocolError, description: null),
			CancellationToken.None,
			TaskContinuationOptions.ExecuteSynchronously,
			TaskScheduler.Default);
	}

	/// <inheritdoc />
	public SshAuthorityProgramId OpenSession(ISshChannel? io)
	{
		SshServerConnection host = Host();
		SshAuthoritySession session = new(host, io);

		return Add(session);
	}

	/// <inheritdoc />
	public ValueTask<bool> RequestAsync(
		SshAuthorityProgramId program,
		ISshChannel channel,
		SshRequest request,
		CancellationToken cancellationToken = default)
	{
		SshAuthoritySession? session = Find(program);

		// Nothing new is done for a connection that is closing.
		return session is null || State != SshAuthorityState.LoggedIn
			? ValueTask.FromResult(false)
			: session.RequestAsync(channel, request, cancellationToken);
	}

	/// <inheritdoc />
	public bool HasProgram(SshAuthorityProgramId program) => Find(program)?.HasProgram ?? false;

	/// <inheritdoc />
	public bool Seal(SshAuthorityProgramId program) => Find(program)?.Seal() ?? false;

	/// <inheritdoc />
	public ValueTask<SshSessionExit?> WaitForExitAsync(SshAuthorityProgramId program, Task abandoned) =>
		Find(program)?.WaitForExitAsync(abandoned) ?? ValueTask.FromResult<SshSessionExit?>(null);

	/// <inheritdoc />
	public ValueTask EndAsync(SshAuthorityProgramId program) => Find(program)?.EndAsync() ?? ValueTask.CompletedTask;

	/// <inheritdoc />
	public void CloseSession(SshAuthorityProgramId program)
	{
		if (Find(program) is not null)
		{
			_ = Remove(program);
		}
	}

	/// <inheritdoc />
	public async ValueTask<SshSessionAttachDecision> AuthorizeAttachAsync(
		ISshServerProgramAuthority holder,
		SshAuthorityProgramId program,
		ISshConnection connection,
		CancellationToken cancellationToken = default)
	{
		SshServerConnection host = Host();

		if (((SshInProcessAuthority)holder).Find(program) is not { } session)
		{
			return SshSessionAttachDecision.Unavailable;
		}

		lock (_gate)
		{
			_ = _attachable.Remove(session);
		}

		SshSessionAttachDecision decision = await session.AuthorizeAttachAsync(host, connection, cancellationToken).ConfigureAwait(false);

		if (decision == SshSessionAttachDecision.Allowed)
		{
			lock (_gate)
			{
				_ = _attachable.Add(session);
			}
		}

		return decision;
	}

	/// <inheritdoc />
	public SshAuthorityProgramId Attach(ISshServerProgramAuthority holder, SshAuthorityProgramId program)
	{
		SshServerConnection host = Host();
		SshInProcessAuthority other = (SshInProcessAuthority)holder;
		SshAuthoritySession? session = other.Find(program);

		lock (_gate)
		{
			if (session is null || !_attachable.Remove(session) || !SshAuthoritySession.SameLogin(host.User, session.User))
			{
				throw new InvalidOperationException("No attach of the session was allowed.");
			}
		}

		_ = other.Remove(program);
		SshAuthorityProgramId here = Add(session);
		session.MoveTo(host);

		return here;
	}

	/// <inheritdoc />
	public async ValueTask<SshAuthorityStreamId> ConnectAsync(
		ISshConnection connection,
		string channelType,
		SshForwardingOpen open,
		CancellationToken cancellationToken = default)
	{
		ISshForwardedConnection target = await SshAuthorityForwarding
			.ConnectAsync(Host(), connection, channelType, open, cancellationToken)
			.ConfigureAwait(false);

		return Streams().Issue(target);
	}

	/// <inheritdoc />
	public ValueTask<SshAuthorityListener?> ListenAsync(
		ISshConnection connection,
		string protocolName,
		SshForwardingEndpoint requested,
		CancellationToken cancellationToken = default) =>
		ListenersOfTheConnection().ListenAsync(connection, protocolName, requested, cancellationToken);

	/// <inheritdoc />
	public void StartAccepting(
		SshAuthorityListener listener,
		Func<SshForwardingOpen, SshAuthorityStreamId, CancellationToken, Task> carry) =>
		ListenersOfTheConnection().StartAccepting(listener, carry);

	/// <inheritdoc />
	public ValueTask<bool> CancelListenAsync(string protocolName, SshForwardingEndpoint binding) =>
		ListenersOfTheConnection().CancelAsync(protocolName, binding);

	/// <inheritdoc />
	public ValueTask<int> ReadAsync(SshAuthorityStreamId stream, Memory<byte> buffer, CancellationToken cancellationToken = default) =>
		Streams().ReadAsync(stream, buffer, cancellationToken);

	/// <inheritdoc />
	public ValueTask WriteAsync(SshAuthorityStreamId stream, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default) =>
		Streams().WriteAsync(stream, data, cancellationToken);

	/// <inheritdoc />
	public ValueTask FlushAsync(SshAuthorityStreamId stream, CancellationToken cancellationToken = default) =>
		Streams().FlushAsync(stream, cancellationToken);

	/// <inheritdoc />
	public ValueTask CompleteWritesAsync(SshAuthorityStreamId stream, CancellationToken cancellationToken = default) =>
		Streams().CompleteWritesAsync(stream, cancellationToken);

	/// <inheritdoc />
	public ValueTask CloseAsync(SshAuthorityStreamId stream) => Streams().CloseAsync(stream);

	/// <summary>Takes a stream the authority opened and names it.</summary>
	/// <param name="stream">The stream, which the authority owns from now on.</param>
	/// <returns>The identifier of the stream.</returns>
	public SshAuthorityStreamId Issue(ISshForwardedConnection stream) => Streams().Issue(stream);

	// Ends the connection: what asks for this is not the protocol side of this server as it should be.
	private void Violate()
	{
		Close();
		_ = _violated.TrySetResult();
	}

	private SshAuthorityStreams Streams()
	{
		lock (_gate)
		{
			return _streams ??= new SshAuthorityStreams(Violate);
		}
	}

	private SshAuthorityListeners ListenersOfTheConnection()
	{
		SshServerConnection host = Host();
		SshAuthorityStreams streams = Streams();

		lock (_gate)
		{
			return _listeners ??= new SshAuthorityListeners(host, streams);
		}
	}

	// The connection of the server, once somebody has logged in.
	private SshServerConnection Host() =>
		_host is { } host && User is not null ? host : throw new InvalidOperationException("Nobody has logged in.");

	private SshAuthorityProgramId Add(SshAuthoritySession session)
	{
		lock (_gate)
		{
			if (_state != SshAuthorityState.LoggedIn)
			{
				throw Closing();
			}

			_sessionsIssued = checked(_sessionsIssued + 1);
			_sessions.Add(_sessionsIssued, session);

			return new SshAuthorityProgramId(_sessionsIssued);
		}
	}

	private bool Remove(SshAuthorityProgramId program)
	{
		lock (_gate)
		{
			return _sessions.Remove(program.Value);
		}
	}

	// A session that is over is not there; an identifier never issued ends the connection.
	private SshAuthoritySession? Find(SshAuthorityProgramId program)
	{
		lock (_gate)
		{
			if (_sessions.TryGetValue(program.Value, out SshAuthoritySession? session))
			{
				return session;
			}

			if (program.Value != 0 && program.Value <= _sessionsIssued)
			{
				return null;
			}
		}

		Violate();

		throw new SshDisconnectedException("The session is not one of the connection.") { DisconnectReason = SshDisconnectReason.ProtocolError };
	}
}
