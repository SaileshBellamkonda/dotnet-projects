// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBSSH010 // The exception is the draft hook's; the server only counts it.

using System.Collections.ObjectModel;

using GoldBull.Ssh.Protocol.Connection;
using GoldBull.Ssh.Protocol.Transport;
using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Policy;
using GoldBull.Ssh.Server.Separation.Remote;

namespace GoldBull.Ssh.Server.Hosting;

// What a connection records for the audit trail. An operation whose event cannot be taken is not carried out.
// Specification: none (GoldBull design).
internal sealed partial class SshServerConnection
{
	// What a failed attempt before any packet is counted as.
	private const string IDENTIFICATION = "identification";

	// The records of the later key exchanges, one behind the other; guarded like the rest of the connection.
	private Task _reExchanges = Task.CompletedTask;

	// Completes once the first exchange is recorded, which the later records wait for.
	private readonly TaskCompletionSource _firstExchange = new(TaskCreationOptions.RunContinuationsAsynchronously);

	/// <summary>
	/// Asks the policies about something the client asks for, and records a denial, and an allowance where what is
	/// allowed leaves no event of its own. What cannot be recorded is not allowed.
	/// </summary>
	public ValueTask<bool> AllowsAsync(SshAuthorizationRequest request, CancellationToken cancellationToken) =>
		AllowsAsync(request, channel: null, Approvals, cancellationToken);

	/// <summary>Does the same for a request of a channel, which is not left held for a channel that has closed.</summary>
	public ValueTask<bool> AllowsAsync(SshAuthorizationRequest request, ISshChannel channel, CancellationToken cancellationToken) =>
		AllowsAsync(request, channel, Approvals.While(channel.Closed), cancellationToken);

	private async ValueTask<bool> AllowsAsync(
		SshAuthorizationRequest request,
		ISshChannel? channel,
		ISshApprover approver,
		CancellationToken cancellationToken)
	{
		// In a network process the monitor judges, records and denies; a session of the server it judges as it opens it.
		if (_authority is SshRemoteAuthority remote)
		{
			return IsSessionOfTheServer(request) || await remote.AuthorizeAsync(request, channel, cancellationToken).ConfigureAwait(false);
		}

		bool allowed = await _settings.Authorization.AllowsAsync(request, approver, cancellationToken).ConfigureAwait(false);

		if (!allowed)
		{
			_ = await Audit.DeniedAsync(request, cancellationToken).ConfigureAwait(false);

			return false;
		}

		return HasEventOfItsOwn(request) || await Audit.AllowedAsync(request, cancellationToken).ConfigureAwait(false);
	}

	private bool IsSessionOfTheServer(SshAuthorizationRequest request) =>
		request.Kind == SshAuthorizationKind.ChannelOpen && request.ChannelType == SshChannelTypes.SESSION
		&& !_settings.ChannelHandlers.Any(static handler => handler.ChannelType == SshChannelTypes.SESSION);

	// An accepted channel, a command, a shell and a subsystem are recorded as such where they start.
	private static bool HasEventOfItsOwn(SshAuthorizationRequest request) => request.Kind switch
	{
		SshAuthorizationKind.ChannelOpen => true,
		SshAuthorizationKind.ChannelRequest => request.ChannelType == SshChannelTypes.SESSION
			&& request.RequestName is SshSessionRequestNames.EXEC or SshSessionRequestNames.SHELL or SshSessionRequestNames.SUBSYSTEM,
		_ => false,
	};

	// A carrier that is turned away gives this one event.
	private static SshAuditEvent Refused(SshDisconnectReason reason) => new()
	{
		Type = SshAuditEventTypes.CONNECTION,
		Time = default,
		Outcome = SshAuditOutcome.Denied,
		DisconnectReason = reason,
	};

	// Host keys that cannot be used are a failed key exchange; a provider that fails to give them is not one.
	private ValueTask<ISshServerAuthority> CreateAuthorityAsync() => _settings.Authorities.CreateAsync(
		this,
		RemoteEndPoint,
		() => RecordExchangeFailedAsync(reason: null),
		_abort.Token);

	private async ValueTask<SshTransport> ExchangeKeysAsync(ISshCarrier carrier, ISshServerAuthority authority)
	{
		try
		{
			return await SshTransport.AcceptAsync(carrier, AuditedOptions(authority), _abort.Token).ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			// A client that an extension turned away at its identification counts against its address.
			if (exception is SshIdentificationRefusedException)
			{
				await RecordFailedAttemptAsync(IDENTIFICATION, _abort.Token).ConfigureAwait(false);
			}

			await RecordExchangeFailedAsync((exception as SshException)?.DisconnectReason).ConfigureAwait(false);

			throw;
		}
	}

	private async ValueTask RecordExchangeFailedAsync(SshDisconnectReason? reason) => _ = await Audit.RecordAsync(
		new SshAuditEvent
		{
			Type = SshAuditEventTypes.KEY_EXCHANGE,
			Time = default,
			Outcome = SshAuditOutcome.Failure,
			DisconnectReason = reason,
		},
		CancellationToken.None).ConfigureAwait(false);

	// The options of the transport, told to record each key exchange after the first, which ExchangedAsync records.
	private SshServerTransportOptions AuditedOptions(ISshServerAuthority authority)
	{
		// The transport gets no host key: the authority holds them.
		SshServerTransportOptions options = _settings.TransportOptions([]);
		options.KeyExchangeAuthority = authority;
		Action<SshNegotiatedAlgorithms>? count = options.KeyExchangeListener;
		bool first = true;
		options.KeyExchangeListener = algorithms =>
		{
			count?.Invoke(algorithms);

			if (!first)
			{
				RecordReExchange(SshAuditOutcome.Success, algorithms, reason: null);
			}

			first = false;
		};
		options.ReExchangeFailureListener = failure => RecordReExchange(SshAuditOutcome.Failure, algorithms: null, failure.DisconnectReason);

		return options;
	}

	// Called by the transport, which is not held up: the record is made apart, after those before it.
	private void RecordReExchange(SshAuditOutcome outcome, SshNegotiatedAlgorithms? algorithms, SshDisconnectReason? reason)
	{
		SshAuditEvent exchange = new()
		{
			Type = SshAuditEventTypes.KEY_EXCHANGE,
			Time = _settings.TimeProvider.GetUtcNow(),
			Outcome = outcome,
			Algorithms = algorithms,
			DisconnectReason = reason,
		};

		lock (_gate)
		{
			_reExchanges = RecordAfterAsync(_reExchanges, exchange);
		}
	}

	private async Task RecordAfterAsync(Task previous, SshAuditEvent exchange)
	{
		await previous.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
		await _firstExchange.Task.ConfigureAwait(false);

		// The new keys are in use by now; the connection ends as soon as their record is refused.
		if (!await Audit.RecordAsync(exchange, CancellationToken.None).ConfigureAwait(false) && exchange.Outcome == SshAuditOutcome.Success)
		{
			await DisconnectAsync(SshDisconnectReason.ByApplication, description: null).ConfigureAwait(false);
		}
	}

	// The connection does not go on where the result cannot be recorded.
	private async ValueTask<bool> ExchangedAsync(SshTransport transport)
	{
		bool recorded = await Audit.RecordAsync(
			new SshAuditEvent
			{
				Type = SshAuditEventTypes.KEY_EXCHANGE,
				Time = default,
				Outcome = SshAuditOutcome.Success,
				Algorithms = transport.Algorithms,
			},
			_abort.Token).ConfigureAwait(false);
		_ = _firstExchange.TrySetResult();

		if (!recorded)
		{
			await transport.DisconnectAsync(SshDisconnectReason.ByApplication).ConfigureAwait(false);
		}

		return recorded;
	}

	// The end is recorded once everything of the connection is gone; a sink that hangs holds it only so long.
	private async ValueTask DisconnectedAsync(SshDisconnectReason? reason, bool reported)
	{
		Task exchanges;

		// A connection that ended before its first record was made has nothing more to wait for.
		_ = _firstExchange.TrySetResult();

		lock (_gate)
		{
			exchanges = _reExchanges;
		}

		// The key exchanges of the connection come before its end.
		await exchanges.WaitAsync(Grace, _settings.TimeProvider).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

		Task<bool> recording = Audit.RecordAsync(
			new SshAuditEvent
			{
				Type = SshAuditEventTypes.DISCONNECT,
				Time = default,
				Outcome = SshAuditOutcome.Success,
				DisconnectReason = reason,
				Properties = reported
					? new Dictionary<string, string>(StringComparer.Ordinal) { ["reported"] = "true" }
					: ReadOnlyDictionary<string, string>.Empty,
			},
			CancellationToken.None).AsTask();
		Task waiting = recording.WaitAsync(Grace, _settings.TimeProvider);
		await waiting.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
	}
}
