// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBSSH007 // The hook that says the protocol runs on a connection: the fault of the login stage strikes there, after the server answered the login.

using Microsoft.Extensions.DependencyInjection;

using LibraryChannel = GoldBull.Ssh.Channels.ISshChannel;

namespace GoldBull.NetTiller.TestKit.Fixtures;

internal sealed partial class ScriptedSshServer
{
	private const string OWNER = "NetTiller.TestKit.Scripted";

	private Task<InProcessSshHost> CreateServerAsync(int port, CancellationToken cancellationToken = default) =>
		InProcessSshHost.StartAsync(port, InProcessSshHost.CreateHostKey(_hostKeyParameters.Value), Configure, OnConnectionAccepted, _errors.Enqueue, cancellationToken);

	private void Configure(ISshServerBuilder builder)
	{
		Gate gate = new(this);
		_ = builder.UsePasswordVerifier(OWNER, gate);
		_ = builder.AddAuthorizationPolicy(OWNER, "all", gate);
		_ = builder.ConfigureChannels(channels => channels.AddChannelHandler(OWNER, gate));
		if (_options.Fault is { Stage: ScriptedFaultStage.KeyExchange })
		{
			_ = builder.UseAuthenticationPolicy(OWNER, gate);
		}

		if (_options.Fault is { Stage: ScriptedFaultStage.Login })
		{
			_ = builder.Services.AddSingleton<ISshServerConnectionHook>(gate);
		}
	}

	/// <summary>Tells whether a failure is a client that closed its TCP stream (the reason <see cref="SshDisconnectReason.ConnectionLost"/>), which is not a fault of the server.</summary>
	/// <param name="exception">The failure.</param>
	/// <returns><see langword="true"/> for the loss of the connection by the client; <see langword="false"/> for every other exception.</returns>
	internal static bool IsClientLeaving(Exception exception) => exception is SshDisconnectedException { Disconnect.Reason: SshDisconnectReason.ConnectionLost };

	private Action OnConnectionAccepted(EndPoint? remote)
	{
		int position = Interlocked.Increment(ref _acceptedSessions);
		_ = Interlocked.Increment(ref _activeSessions);
		ScriptedFault? fault = _options.Fault is { } candidate && candidate.AppliesTo(position) ? candidate : null;
		Connection connection = new(position, fault);
		if (remote is not null)
		{
			_connections[remote] = connection;
		}

		_received?.Connected(position);
		return () =>
		{
			if (remote is not null)
			{
				_ = _connections.TryRemove(new KeyValuePair<EndPoint, Connection>(remote, connection));
			}

			_ = Interlocked.Decrement(ref _activeSessions);
			_ = connection.Ended.TrySetResult();
		};
	}

	// A connection that ended for a reason of the server, or because the client's stream ended without a disconnect.
	private void OnConnectionClosed(ISshConnection connection)
	{
		if ((connection as ISshDroppableConnection)?.Disconnection is not { SentByPeer: false } disconnect)
		{
			return;
		}

		if (disconnect.Reason == SshDisconnectReason.ConnectionLost)
		{
			_ = Interlocked.Increment(ref _lostConnections);
		}
		else if (disconnect.Reason != SshDisconnectReason.ByApplication)
		{
			_errors.Enqueue($"SSH server: a connection failed ({disconnect.Reason}).");
		}
	}

	// Records the fault and starts the disconnect. It is not awaited: the caller is a part of the connection that the disconnect waits for.
	private void Disconnect(ISshConnection connection, ScriptedFault fault, int position)
	{
		_faults.Enqueue($"{fault.Stage} on connection {position}");
		Forget(connection.DisconnectAsync(fault.Reason, fault.Text).AsTask());
	}

	// The same for a connection that no channel protocol runs on yet, which is known by the address of its client.
	private void Disconnect(EndPoint? remote, ScriptedFault fault, int position)
	{
		foreach (SshServerConnectionInfo connection in _server.Connections.List().Where(connection => Equals(connection.RemoteEndPoint, remote)))
		{
			_faults.Enqueue($"{fault.Stage} on connection {position}");
			Forget(_server.Connections.DisconnectAsync(connection.ConnectionId, fault.Reason, fault.Text).AsTask());
		}
	}

	// The disconnect is best effort: the client may already be gone. A failed injection shows in a test as a fault that never happened.
	private static void Forget(Task disconnect) =>
		_ = disconnect.ContinueWith(static finished => _ = finished.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);

	private bool Accepts(string userName, ReadOnlySpan<char> password)
	{
		string account = userName;
		if (_options.AcceptsLoginOptions && account.IndexOf('+', StringComparison.Ordinal) is > 0 and int plus)
		{
			account = account[..plus];
		}

		if (!_options.Accounts.TryGetValue(account, out string? expected) || !password.SequenceEqual(expected))
		{
			return false;
		}

		_logins.Enqueue(account);
		_loginNames.Enqueue(userName);
		return true;
	}

	/// <summary>One accepted connection: its position, the fault that strikes it and the channels it carries.</summary>
	internal sealed class Connection(int position, ScriptedFault? fault)
	{
		internal int Position { get; } = position;

		internal ScriptedFault? Fault { get; } = fault;

		internal ChannelCount Channels { get; } = new();

		internal TaskCompletionSource Ended { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
	}

	/// <summary>Everything GoldBull.Ssh.Server asks: who may log in, what is allowed, and who serves a session channel.</summary>
	private sealed class Gate(ScriptedSshServer server) : ISshPasswordVerifier, ISshAuthorizationPolicy, ISshAuthenticationPolicy, ISshServerConnectionHook, ISshConnectionHookSession, ISshChannelHandler
	{
		public string ChannelType => SshChannelTypes.SESSION;

		public IReadOnlyList<ISshGlobalRequestHandler> GlobalRequestHandlers => [];

		public ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification { Status = server.Accepts(attempt.UserName, attempt.Password.Span) ? SshPasswordStatus.Accepted : SshPasswordStatus.Rejected });

		public ValueTask<SshPasswordVerification> ChangeAsync(SshPasswordAttempt attempt, ReadOnlyMemory<char> newPassword, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Rejected });

		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default)
		{
			if (request.User.RemoteEndPoint is { } remote && server._connections.TryGetValue(remote, out Connection? connection))
			{
				if (request.Kind == SshAuthorizationKind.Login)
				{
					server._loggedIn.Enqueue(connection);
				}
				else if (request.Kind == SshAuthorizationKind.ChannelOpen && request.Connection is { } opened && server._opened.TryAdd(opened, connection))
				{
					_ = opened.Closed.ContinueWith(_ => server.OnConnectionClosed(opened), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
				}
			}

			return ValueTask.FromResult(SshAuthorizationDecision.Allow);
		}

		// Asked at the first request to log in, after the keys were exchanged: where the fault of that stage strikes.
		public async ValueTask<SshAuthenticationRequirement> GetRequirementAsync(string userName, EndPoint? remoteEndPoint, CancellationToken cancellationToken = default)
		{
			if (remoteEndPoint is not null && server._connections.TryGetValue(remoteEndPoint, out Connection? connection) && connection.Fault is { } fault)
			{
				server.Disconnect(remoteEndPoint, fault, connection.Position);

				// The login is not answered: the disconnect ends the wait.
				await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
			}

			return new SshAuthenticationRequirement { Sequences = [["password"]] };
		}

		public ISshConnectionHookSession? Attach(SshServerConnectionSetup setup) => this;

		// Connections of a test log in one after another, so the oldest login that is not yet taken is this one.
		public ValueTask StartedAsync(ISshConnection connection, CancellationToken cancellationToken)
		{
			if (server._loggedIn.TryDequeue(out Connection? login) && login.Fault is { } fault)
			{
				server.Disconnect(connection, fault, login.Position);
			}

			return ValueTask.CompletedTask;
		}

		public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
		{
			if (!server._opened.TryGetValue(request.Connection, out Connection? connection))
			{
				throw new SshChannelOpenException("The connection of the channel is not known to the test server.");
			}

			// A connection that the fault of the login stage strikes gets no channel, so that none is opened before the disconnect arrives.
			if (connection.Fault is { Stage: ScriptedFaultStage.Login })
			{
				await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
			}

			Session session = new(server, connection, Interlocked.Increment(ref server._channelOrder));
			LibraryChannel channel = await request.AcceptAsync(new GoldBull.Ssh.Channels.SshChannelOptions { RequestHandlers = session.Handlers }, cancellationToken).ConfigureAwait(false);

			// Returning closes the channel and discards what is not read, so wait for both ends to close and for the reader.
			await channel.Closed.ConfigureAwait(false);
			await session.Reading.ConfigureAwait(false);
		}
	}
}
