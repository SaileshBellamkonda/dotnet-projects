// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Connection;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Handlers;
using GoldBull.Ssh.Server.Hosting;

namespace GoldBull.Ssh.Resume.Server;

/// <summary>
/// One session of the server over the connections it is on, one after another. It is connected, held after a lost
/// transport, or over, and it is over for good.
/// </summary>
/// <remarks>
/// The lock of the server's sessions is taken before the lock of one session, never after it.
/// Specification: RFC 4253 section 11.1; RFC 4254 sections 5.3 and 6.10.
/// </remarks>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The timer is disposed when the session ends; the stream holds memory only.")]
internal sealed class SshResumeServerSession : ISshServerDetachableSession
{
	private readonly Lock _gate = new();
	private readonly SshResumeServerOptions _options;
	private readonly TimeProvider _time;
	private readonly ISshServerDetachableSessions _sessions;
	private readonly SshResumeStream _replay;
	private readonly SshResumeSessionChannel _channel;
	private readonly TaskCompletionSource _over = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private readonly DateTimeOffset _started;
	private ISshServerHostedSession? _hosted;
	private Task _run = Task.CompletedTask;

	// The connection the session is on, or the last one it was on; _lost is set while none has it.
	private SshResumeAttachment _attachment;
	private bool _lost;
	private volatile bool _held;
	private ITimer? _timer;
	private byte[] _digest;
	private SshRequest? _exit;
	private bool _closing;
	private bool _ended;

	public SshResumeServerSession(
		SshResumeServerOptions options,
		TimeProvider time,
		ISshServerSessionOpenRequest request,
		int replaySize,
		byte[] digest)
	{
		_options = options;
		_time = time;
		_sessions = request.Sessions;
		User = request.User;
		ReplaySize = replaySize;
		_digest = digest;
		_attachment = new SshResumeAttachment(request);
		_started = time.GetUtcNow();

		// One that cannot be resumed sends nothing again, so it keeps nothing.
		_replay = new SshResumeStream(Resumable ? replaySize : 1);
		_channel = new SshResumeSessionChannel(this, _replay);
	}

	public SshAuthenticatedUser User { get; }

	public int ReplaySize { get; }

	/// <summary>Gets a value indicating whether the login and the client can resume the session.</summary>
	public bool Resumable => _digest.Length > 0;

	public Task Over => _over.Task;

	public ISshServerHostedSession Hosted => _hosted ?? throw new InvalidOperationException("The session is not started.");

	public ISshConnection Connection
	{
		get
		{
			lock (_gate)
			{
				return _attachment.Request.Connection;
			}
		}
	}

	public SshResumeAttachment Attachment
	{
		get
		{
			lock (_gate)
			{
				return _attachment;
			}
		}
	}

	public SshServerConnectionInfo? Held
	{
		get
		{
			lock (_gate)
			{
				return _held && !_ended
					? new SshServerConnectionInfo
					{
						ConnectionId = _attachment.Request.ConnectionId,
						Started = _started,
						RemoteEndPoint = _attachment.Request.User.RemoteEndPoint,
						User = _attachment.Request.User,
						Channels = [SshChannelTypes.SESSION],
						Held = true,
					}
					: null;
			}
		}
	}

	/// <summary>Adds the session unless a limit on sessions is reached.</summary>
	public bool TryAdmit() => _sessions.Use(sessions =>
	{
		int total = 0;
		int ofUser = 0;

		foreach (SshResumeServerSession other in sessions.OfType<SshResumeServerSession>())
		{
			total++;
			ofUser += string.Equals(other.User.UserName, User.UserName, StringComparison.Ordinal) ? 1 : 0;
		}

		if (total >= _options.MaximumSessions || ofUser >= _options.MaximumSessionsPerUser)
		{
			return false;
		}

		sessions.Add(this);

		return true;
	});

	/// <summary>Tells whether an attach offers the secret and authenticated as the session was started.</summary>
	public bool Matches(SshAuthenticatedUser user, SshResumeOffer open)
	{
		lock (_gate)
		{
			return !_ended
				&& Resumable
				&& string.Equals(user.UserName, User.UserName, StringComparison.Ordinal)
				&& open.Offers(_digest)
				&& user.Methods.SequenceEqual(User.Methods, StringComparer.Ordinal)
				&& user.KeyFingerprints.SequenceEqual(User.KeyFingerprints, StringComparer.Ordinal)
				&& user.KeyOptions.SequenceEqual(User.KeyOptions);
		}
	}

	/// <summary>Has the server run the session. It is called once, before the first channel is accepted.</summary>
	public void Start(ISshServerSessionOpenRequest request)
	{
		_hosted = request.HostSession(_channel);
		_run = RunAsync(_hosted);
	}

	/// <summary>Uses the accepted channel of an attachment, and sees it to its end.</summary>
	public async Task ServeAsync(SshResumeAttachment attachment, ISshChannel channel, ulong peerCount)
	{
		SshRequest? exit = null;
		bool closing = false;
		bool current;

		lock (_gate)
		{
			current = !_ended && _attachment == attachment;

			if (current)
			{
				attachment.Channel = channel;
				_replay.Attach(channel, peerCount);
				exit = _exit;
				closing = _closing;
			}
		}

		if (!current)
		{
			// The session ended, or another attach came first.
			await channel.DisposeAsync().ConfigureAwait(false);

			return;
		}

		// A client that lost the report gets it again; it keeps the first one.
		if (exit is SshRequest report)
		{
			_ = await TrySendAsync(channel, report, CancellationToken.None).ConfigureAwait(false);
		}

		if (closing)
		{
			_ = CloseAfterDataAsync(attachment, channel);
		}

		await channel.Closed.ConfigureAwait(false);
		await LeftAsync(attachment).ConfigureAwait(false);
	}

	/// <summary>Acts on the end of the channel of an attachment.</summary>
	public async Task LeftAsync(SshResumeAttachment attachment)
	{
		ISshServerSessionOpenRequest request = attachment.Request;
		bool connectionEnded = request.Connection is ISshDroppableConnection { IsEnded: true };

		if (connectionEnded && request.IsTransportLost)
		{
			await HoldAsync(attachment).ConfigureAwait(false);

			return;
		}

		// The client closed the channel, or the connection ended on purpose.
		await EndSessionAsync(connectionEnded ? "disconnected" : "closed", orderly: !connectionEnded, attachment).ConfigureAwait(false);
	}

	/// <summary>Acts on an attach that was taken but whose channel could not be accepted.</summary>
	public async Task AcceptFailedAsync(SshResumeAttachment attachment)
	{
		ISshServerSessionOpenRequest request = attachment.Request;

		if (request.Connection is ISshDroppableConnection { IsEnded: true } && !request.IsTransportLost)
		{
			await EndSessionAsync("disconnected", orderly: false, attachment).ConfigureAwait(false);
		}
		else
		{
			// The client has the session still: with the next secret where the server took it, which it offers again.
			await HoldAsync(attachment).ConfigureAwait(false);
		}
	}

	/// <summary>Holds the session, or ends it where it cannot be held.</summary>
	private async Task HoldAsync(SshResumeAttachment attachment)
	{
		bool mayHold = Resumable && _hosted?.HasProgram == true && _sessions.MayHold;
		bool? held = _sessions.Use<bool?>(sessions =>
		{
			int total = 0;
			int ofUser = 0;

			foreach (SshResumeServerSession other in sessions.OfType<SshResumeServerSession>().Where(static other => other._held))
			{
				total++;
				ofUser += string.Equals(other.User.UserName, User.UserName, StringComparison.Ordinal) ? 1 : 0;
			}

			lock (_gate)
			{
				if (_ended || _attachment != attachment)
				{
					return null;
				}

				if (!mayHold || total >= _options.MaximumHeldSessions || ofUser >= _options.MaximumHeldSessionsPerUser)
				{
					return false;
				}

				_ = _replay.Detach();
				_lost = true;
				_held = true;
				// A timer that fires late, after an attach, ends nothing.
				_timer = _time.CreateTimer(
					_ => _ = EndSessionAsync("lifetime", orderly: false, attachment),
					state: null,
					_options.HeldSessionLifetime,
					Timeout.InfiniteTimeSpan);

				return true;
			}
		});

		if (held == false)
		{
			await EndSessionAsync("not-held", orderly: false, attachment).ConfigureAwait(false);
		}
		else if (held == true
			&& !await AuditAsync(attachment.Request, SshAuditEventTypes.SESSION_HELD, SshAuditOutcome.Success, CancellationToken.None).ConfigureAwait(false))
		{
			// A session is not held where that cannot be written, unless it was attached meanwhile.
			await EndSessionAsync("audit", orderly: false, attachment).ConfigureAwait(false);
		}
	}

	/// <summary>Moves the session to another connection and takes the next secret, if its secret is still the offered one.</summary>
	/// <returns>
	/// What the session was on, and how much was read from its channels; <see langword="null"/> when the secret serves no
	/// longer. <c>Served</c> says whether what the client asks for is still kept.
	/// </returns>
	public (SshResumeAttachment Previous, SshResumeAttachment Next, ulong Read, bool Served)? Switch(
		ISshServerSessionOpenRequest request,
		SshResumeOffer open)
	{
		lock (_gate)
		{
			if (_ended || !open.Offers(_digest))
			{
				return null;
			}

			SshResumeAttachment previous = _attachment;

			// Nothing more is read from the old channel before the count is said.
			ulong read = _replay.Detach();

			if (!_replay.CanServe(open.ClientRead))
			{
				return (previous, previous, read, false);
			}

			// The next secret is in place before the client is answered, so that the offered one serves once.
			_digest = open.Next;
			_attachment = new SshResumeAttachment(request);
			_lost = false;
			_held = false;
			_timer?.Dispose();
			_timer = null;

			return (previous, _attachment, read, true);
		}
	}

	public ValueTask EndAsync() => new(EndSessionAsync("server", orderly: false));

	/// <summary>Ends the session for good: its program ends and its secret serves no more.</summary>
	/// <param name="cause">What is written where a held session ends.</param>
	/// <param name="orderly">Whether what the connection still brings is read to its end.</param>
	/// <param name="of">The attachment the reason is about: once the session is on another one, nothing ends.</param>
	/// <returns>A task that completes when the program is disposed.</returns>
	public Task EndSessionAsync(string cause, bool orderly, SshResumeAttachment? of = null)
	{
		SshResumeAttachment attachment;
		bool held;

		lock (_gate)
		{
			if (_ended || (of is not null && of != _attachment))
			{
				return _run;
			}

			_ended = true;
			attachment = _attachment;
			held = _held;
			_held = false;
			_timer?.Dispose();
			_timer = null;
		}

		_ = _sessions.Use(sessions => sessions.Remove(this));

		if (orderly)
		{
			_replay.Finish();
		}
		else
		{
			_replay.Fail(new SshException("The session has ended."));
		}

		_over.TrySetResult();

		if (attachment.Channel is { } channel && !channel.Closed.IsCompleted)
		{
			_ = channel.DisposeAsync().AsTask();
		}

		if (held)
		{
			_ = AuditAsync(attachment.Request, SshAuditEventTypes.SESSION_ENDED, SshAuditOutcome.Success, CancellationToken.None, cause).AsTask();
		}

		return _run;
	}

	/// <summary>Takes a request the server sends about the program.</summary>
	public async ValueTask<bool> SendAsync(SshRequest request, CancellationToken cancellationToken)
	{
		bool exit = request.Name is SshSessionRequestNames.EXIT_STATUS or SshSessionRequestNames.EXIT_SIGNAL;
		ISshChannel? channel;

		lock (_gate)
		{
			if (exit)
			{
				_exit ??= request;
			}

			channel = _lost ? null : _attachment.Channel;
		}

		bool sent = channel is not null && await TrySendAsync(channel, request, cancellationToken).ConfigureAwait(false);

		// How the program ended is kept, and reaches the client with the next attach at the latest.
		return exit || sent;
	}

	/// <summary>The server closes the session: its program ended, or the server ends it on purpose.</summary>
	public void Close()
	{
		SshResumeAttachment attachment;
		ISshChannel? channel;
		bool closing;

		lock (_gate)
		{
			if (_ended)
			{
				return;
			}

			_closing = _exit is not null;
			closing = _closing;
			attachment = _attachment;
			channel = _lost ? null : attachment.Channel;
		}

		if (!closing)
		{
			_ = EndSessionAsync("program", orderly: false);
		}
		else if (channel is not null)
		{
			_ = CloseAfterDataAsync(attachment, channel);
		}
	}

	private static async ValueTask<bool> TrySendAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken)
	{
		try
		{
			return await channel.SendRequestAsync(request, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is SshException or ObjectDisposedException)
		{
			return false;
		}
	}

	// The output of an ended program reaches the client before the channel closes.
	private async Task CloseAfterDataAsync(SshResumeAttachment attachment, ISshChannel channel)
	{
		await _replay.WaitSentAsync(channel).ConfigureAwait(false);

		lock (_gate)
		{
			if (_attachment != attachment || _lost)
			{
				return;
			}
		}

		await channel.DisposeAsync().ConfigureAwait(false);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A program's failure ends its session only.")]
	private async Task RunAsync(ISshServerHostedSession hosted)
	{
		try
		{
			await hosted.RunAsync().ConfigureAwait(false);
		}
		catch (Exception)
		{
			_ = EndSessionAsync("failed", orderly: false);
		}
	}

	// Under the connection the request came on, whose identifier and user the recorder fills in.
	public async ValueTask<bool> AuditAsync(
		ISshServerSessionOpenRequest request,
		string type,
		SshAuditOutcome outcome,
		CancellationToken cancellationToken,
		string? cause = null) =>
		await request.Audit
			.RecordAsync(new SshAuditEvent { Type = type, Time = _time.GetUtcNow(), Outcome = outcome, Action = cause }, cancellationToken)
			.ConfigureAwait(false);
}
