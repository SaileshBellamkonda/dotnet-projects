// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBSSH010 // The exception is the draft hook's; the server only counts it.

using GoldBull.Ssh.Protocol.Connection;
using GoldBull.Ssh.Protocol.Transport;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Policy;

namespace GoldBull.Ssh.Server.Hosting;

// What a connection records for the audit trail. An operation whose event cannot be taken is not carried out.
// Specification: none (GoldBull design).
internal sealed partial class SshServerConnection
{
	// What a failed attempt before any packet is counted as.
	private const string IDENTIFICATION = "identification";

	/// <summary>
	/// Asks the policies about something the client asks for, and records a denial, and an allowance where what is
	/// allowed leaves no event of its own. What cannot be recorded is not allowed.
	/// </summary>
	public ValueTask<bool> AllowsAsync(SshAuthorizationRequest request, CancellationToken cancellationToken) =>
		AllowsAsync(request, Approvals, cancellationToken);

	/// <summary>Does the same for a request of a channel, which is not left held for a channel that has closed.</summary>
	public ValueTask<bool> AllowsAsync(SshAuthorizationRequest request, ISshChannel channel, CancellationToken cancellationToken) =>
		AllowsAsync(request, Approvals.While(channel.Closed), cancellationToken);

	private async ValueTask<bool> AllowsAsync(SshAuthorizationRequest request, ISshApprover approver, CancellationToken cancellationToken)
	{
		bool allowed = await _settings.Authorization.AllowsAsync(request, approver, cancellationToken).ConfigureAwait(false);

		if (!allowed)
		{
			_ = await Audit.DeniedAsync(request, cancellationToken).ConfigureAwait(false);

			return false;
		}

		return HasEventOfItsOwn(request) || await Audit.AllowedAsync(request, cancellationToken).ConfigureAwait(false);
	}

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

	private async ValueTask<SshTransport> ExchangeKeysAsync(ISshCarrier carrier, IReadOnlyList<ISshSigner> hostKeys)
	{
		try
		{
			return await SshTransport.AcceptAsync(carrier, _settings.TransportOptions(hostKeys), _abort.Token).ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			// A client that an extension turned away at its identification counts against its address.
			if (exception is SshIdentificationRefusedException)
			{
				await RecordFailedAttemptAsync(IDENTIFICATION, _abort.Token).ConfigureAwait(false);
			}

			_ = await Audit.RecordAsync(
				new SshAuditEvent
				{
					Type = SshAuditEventTypes.KEY_EXCHANGE,
					Time = default,
					Outcome = SshAuditOutcome.Failure,
					DisconnectReason = (exception as SshException)?.DisconnectReason,
				},
				CancellationToken.None).ConfigureAwait(false);

			throw;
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

		if (!recorded)
		{
			await transport.DisconnectAsync(SshDisconnectReason.ByApplication).ConfigureAwait(false);
		}

		return recorded;
	}

	// The end is recorded once everything of the connection is gone; a sink that hangs holds it only so long.
	private async ValueTask DisconnectedAsync(SshDisconnectReason? reason)
	{
		Task<bool> recording = Audit.RecordAsync(
			new SshAuditEvent
			{
				Type = SshAuditEventTypes.DISCONNECT,
				Time = default,
				Outcome = SshAuditOutcome.Success,
				DisconnectReason = reason,
			},
			CancellationToken.None).AsTask();
		Task waiting = recording.WaitAsync(Grace, _settings.TimeProvider);
		await waiting.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
	}
}
