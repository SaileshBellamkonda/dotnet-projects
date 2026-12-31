// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.Separation.Remote;

namespace GoldBull.Ssh.Server.Handlers;

/// <summary>
/// The open of a session channel as a handler of a consumer sees it. It fails closed: a channel is accepted only once the
/// policies allowed a session or an attach, and the rules of a session apply to it whatever the handler does.
/// </summary>
/// <remarks>Specification: RFC 4254 sections 5.1, 6.4 and 6.5.</remarks>
internal sealed class SshServerSessionOpen(SshServerConnection server, ISshChannelOpenRequest request) : ISshServerSessionOpenRequest
{
	private volatile Hosted? _allowed;
	private volatile bool _hosted;
	private volatile bool _attached;

	public ISshConnection Connection => request.Connection;

	public string ChannelType => request.ChannelType;

	public ReadOnlyMemory<byte> Data => request.Data;

	public SshAuthenticatedUser User => server.User;

	public string ConnectionId => server.Id;

	public ISshAuditRecorder Audit => server.Audit;

	public ISshServerDetachableSessions Sessions => server.Detached;

	public bool IsTransportLost => server.IsTransportLost;

	public ISshServerResumeStore? ResumeStore =>
		server.Authority is SshRemoteAuthority remote ? new SshRemoteResumeStore(remote, server, request) : null;

	public ValueTask RecordFailedAttemptAsync(CancellationToken cancellationToken = default) =>
		server.RecordFailedAttemptAsync("session-attach", cancellationToken);

	public ISshServerHostedSession HostSession(ISshChannel channel)
	{
		ArgumentNullException.ThrowIfNull(channel);
		_hosted = true;

		return new Hosted(server, channel);
	}

	public async ValueTask<SshSessionAttachDecision> AuthorizeAttachAsync(ISshServerHostedSession session, CancellationToken cancellationToken = default)
	{
		Hosted hosted = session as Hosted ?? throw new ArgumentException("The server did not make the session.", nameof(session));
		_allowed = null;

		SshSessionAttachDecision decision = await hosted.Run.AuthorizeAttachAsync(server, request.Connection, cancellationToken)
			.ConfigureAwait(false);

		if (decision == SshSessionAttachDecision.Allowed)
		{
			_allowed = hosted;
		}

		return decision;
	}

	public IReadOnlyList<ISshChannelRequestHandler> Attach(ISshServerHostedSession session)
	{
		if (_allowed is not { } hosted || !ReferenceEquals(hosted, session) || !SshAuthoritySession.SameLogin(server.User, hosted.User))
		{
			throw new InvalidOperationException("No attach of the session was allowed.");
		}

		_attached = true;
		_hosted = true;

		return hosted.Run.Move(server);
	}

	public async ValueTask<ISshChannel> AcceptAsync(SshChannelOptions? options = null, CancellationToken cancellationToken = default)
	{
		// An attach was judged as one. In one process the custom slot comes after every check of this path. A network
		// process asks the monitor once, below, which judges all of them.
		bool judged = _allowed is null;
		bool monitored = server.IsJudgedByMonitor;

		if (judged && !monitored
			&& !await SshServerRequestPipeline.JudgesAsync(server, Open(), server.Approvals, cancellationToken).ConfigureAwait(false))
		{
			throw Refused();
		}

		// A handler of a session of its own is registered under its name, which the monitor judges.
		if (server.Authority is SshRemoteAuthority remote && !await remote.AuthorizeAsync(
			new SshAuthorizationRequest
			{
				Kind = SshAuthorizationKind.ChannelOpen,
				User = server.User,
				ChannelType = ChannelType,
				Data = Data,
			},
			channel: null,
			cancellationToken).ConfigureAwait(false))
		{
			throw Refused();
		}

		// A key that limits sessions is applied by the session of the server, which a handler that runs none goes round.
		if (!_hosted && SshKeyRestrictions.LimitsSessions(server.User.KeyOptions))
		{
			_ = await server.Audit.DeniedAsync(Open(), cancellationToken).ConfigureAwait(false);

			throw Refused();
		}

		options ??= new SshChannelOptions();
		SshChannelOptions accepted = new()
		{
			Data = options.Data,
			WindowSize = options.WindowSize,
			MaximumPacketSize = options.MaximumPacketSize,
			RequestHandlers = options.RequestHandlers,
			IsSession = true,
			IsProgramRunning = _attached,
		};

		if (!judged || monitored)
		{
			return await request.AcceptAsync(accepted, cancellationToken).ConfigureAwait(false);
		}

		ISshChannel? channel = null;

		return await SshServerRequestPipeline.PassAsync(
			server,
			Open(),
			async token =>
			{
				channel = await request.AcceptAsync(accepted, token).ConfigureAwait(false);

				return true;
			},
			cancellationToken).ConfigureAwait(false)
			? channel!
			: throw Refused();
	}

	private static SshChannelOpenException Refused() => new("Authorization refused the channel.")
	{
		FailureReason = SshChannelOpenFailureReason.AdministrativelyProhibited,
	};

	private SshAuthorizationRequest Open() => new()
	{
		Kind = SshAuthorizationKind.ChannelOpen,
		User = server.User,
		Connection = request.Connection,
		ChannelType = SshChannelTypes.SESSION,
		Data = ReadOnlyMemory<byte>.Empty,
	};

	private sealed class Hosted : ISshServerHostedSession
	{
		private readonly SshServerConnection _origin;
		private readonly ISshChannel _channel;
		private readonly IAsyncDisposable _configuration;
		private readonly IAsyncDisposable _account;

		public Hosted(SshServerConnection origin, ISshChannel channel)
		{
			_origin = origin;
			_channel = channel;
			Run = new SshServerSessionRun(origin, channel);
			User = origin.User;

			// The handlers, the recorder and the audit of the session stay what they were until it is over.
			_configuration = origin.Retain();

			// With accounts, the program runs in the process of this login, which therefore stays with it.
			_account = origin.KeepAccount();
		}

		public SshServerSessionRun Run { get; }

		public SshAuthenticatedUser User { get; }

		public IReadOnlyList<ISshChannelRequestHandler> RequestHandlers => Run.Handlers;

		public bool HasProgram => Run.HasProgram;

		public async Task RunAsync(CancellationToken cancellationToken = default)
		{
			try
			{
				await Run.RunAsync(_channel, cancellationToken).ConfigureAwait(false);
				await _channel.Closed.WaitAsync(cancellationToken).ConfigureAwait(false);
			}
			finally
			{
				await _account.DisposeAsync().ConfigureAwait(false);
				await _configuration.DisposeAsync().ConfigureAwait(false);
			}
		}
	}
}
