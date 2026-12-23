// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Hosting;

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

		if (server.Draining)
		{
			return SshSessionAttachDecision.Unavailable;
		}

		// Only the user that started the session, authenticated as then, may take it over.
		if (!SameLogin(server.User, hosted.User))
		{
			return SshSessionAttachDecision.Refused;
		}

		// Nothing that does not run yet is attached to.
		if (hosted.Run.StartedWith is not SshRequest started)
		{
			return SshSessionAttachDecision.Unavailable;
		}

		SshSessionAttachDecision decision = await JudgeAsync(Open(), forced: false, cancellationToken).ConfigureAwait(false);

		if (decision == SshSessionAttachDecision.Allowed)
		{
			decision = await JudgeAsync(Asking(started), forced: false, cancellationToken).ConfigureAwait(false);
		}

		// As at the start: the policies are asked about what runs, besides what was asked.
		if (decision == SshSessionAttachDecision.Allowed
			&& started.Name is SshSessionRequestNames.EXEC or SshSessionRequestNames.SHELL
			&& SshKeyRestrictions.ForcedCommand(server.User.KeyOptions) is string command)
		{
			decision = await JudgeAsync(Asking(SshSessionRequests.Command(command)), forced: true, cancellationToken).ConfigureAwait(false);
		}

		if (decision == SshSessionAttachDecision.Allowed)
		{
			_allowed = hosted;
		}

		return decision;
	}

	public IReadOnlyList<ISshChannelRequestHandler> Attach(ISshServerHostedSession session)
	{
		if (_allowed is not { } hosted || !ReferenceEquals(hosted, session) || !SameLogin(server.User, hosted.User))
		{
			throw new InvalidOperationException("No attach of the session was allowed.");
		}

		_attached = true;
		_hosted = true;

		return hosted.Run.Move(server);
	}

	public async ValueTask<ISshChannel> AcceptAsync(SshChannelOptions? options = null, CancellationToken cancellationToken = default)
	{
		if (_allowed is null && !await server.AllowsAsync(Open(), cancellationToken).ConfigureAwait(false))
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

		return await request.AcceptAsync(
			new SshChannelOptions
			{
				Data = options.Data,
				WindowSize = options.WindowSize,
				MaximumPacketSize = options.MaximumPacketSize,
				RequestHandlers = options.RequestHandlers,
				IsSession = true,
				IsProgramRunning = _attached,
			},
			cancellationToken).ConfigureAwait(false);
	}

	// The same login in all that the policies and the key restrictions judge it by.
	private static bool SameLogin(SshAuthenticatedUser one, SshAuthenticatedUser other) =>
		string.Equals(one.UserName, other.UserName, StringComparison.Ordinal)
		&& one.Methods.SequenceEqual(other.Methods, StringComparer.Ordinal)
		&& one.KeyFingerprints.SequenceEqual(other.KeyFingerprints, StringComparer.Ordinal)
		&& one.KeyOptions.SequenceEqual(other.KeyOptions);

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

	private SshAuthorizationRequest Asking(SshRequest asked) => new()
	{
		Kind = SshAuthorizationKind.ChannelRequest,
		User = server.User,
		Connection = request.Connection,
		ChannelType = SshChannelTypes.SESSION,
		RequestName = asked.Name,
		Target = SshAuthorizationTarget.Of(SshChannelTypes.SESSION, asked),
		Data = asked.Data,
	};

	// An approval that waits is given up when the attaching connection ends.
	private async ValueTask<SshSessionAttachDecision> JudgeAsync(SshAuthorizationRequest asked, bool forced, CancellationToken cancellationToken)
	{
		SshSessionAttachDecision decision = await server.Settings.Authorization
			.JudgeAsync(asked, server.Approvals.While(request.Connection.Closed), forced, cancellationToken)
			.ConfigureAwait(false);

		if (decision is SshSessionAttachDecision.Refused or SshSessionAttachDecision.NotApproved)
		{
			_ = await server.Audit.DeniedAsync(asked, cancellationToken).ConfigureAwait(false);
		}

		return decision;
	}

	private sealed class Hosted : ISshServerHostedSession
	{
		private readonly SshServerConnection _origin;
		private readonly ISshChannel _channel;
		private readonly IAsyncDisposable _configuration;

		public Hosted(SshServerConnection origin, ISshChannel channel)
		{
			_origin = origin;
			_channel = channel;
			Run = new SshServerSessionRun(origin, channel);
			User = origin.User;

			// The handlers, the recorder and the audit of the session stay what they were until it is over.
			_configuration = origin.Retain();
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
				await _configuration.DisposeAsync().ConfigureAwait(false);
			}
		}
	}
}
