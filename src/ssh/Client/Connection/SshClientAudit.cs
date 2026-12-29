// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Ssh.Protocol.Transport;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Client.Connection;

/// <summary>
/// The audit events of one connect and of the connection it makes. What cannot be recorded is not carried out, and
/// without anything that takes events, each one counts as taken.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshClientAudit(ISshAuditRecorder? recorder, TimeProvider clock, ILogger? logger, ISshCommandRedactor? redactor = null) : ISshAuditRecorder
{
	private bool _opened;
	private bool _exchanged;

	public string ConnectionId { get; } = Guid.NewGuid().ToString("N");

	/// <summary>Gives what may be stored of a command line.</summary>
	public string Stored(string command) => SshStoredCommand.Of(
		redactor,
		command,
		// The type alone: the message of the exception may quote the line.
		exception => SshClientLog.CommandRedactorFailed(logger, SshClientTelemetry.ErrorType(exception)));

	public string? UserName { get; set; }

	/// <summary>Gets or sets the address of the server.</summary>
	public EndPoint? RemoteEndPoint { get; set; }

	public EndPoint? LocalEndPoint { get; private set; }

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A recorder is a plug-in; one that fails asks for a refusal.")]
	public async ValueTask<bool> RecordAsync(SshAuditEvent auditEvent, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(auditEvent);

		if (recorder is null)
		{
			return true;
		}

		SshAuditEvent stamped = auditEvent with
		{
			Time = auditEvent.Time == default ? clock.GetUtcNow() : auditEvent.Time,
			ConnectionId = auditEvent.ConnectionId ?? ConnectionId,
			UserName = auditEvent.UserName ?? UserName,
			RemoteEndPoint = auditEvent.RemoteEndPoint ?? RemoteEndPoint,
			LocalEndPoint = auditEvent.LocalEndPoint ?? LocalEndPoint,
		};

		try
		{
			return await recorder.RecordAsync(stamped, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
		{
			SshClientLog.AuditRecorderFailed(logger, SshClientTelemetry.ErrorType(exception));

			return false;
		}
	}

	/// <summary>Records something that succeeded, or throws.</summary>
	/// <exception cref="SshException">Thrown when the event cannot be taken.</exception>
	public async ValueTask DemandAsync(string type, string? action, string? target, CancellationToken cancellationToken)
	{
		SshAuditEvent done = new() { Type = type, Time = default, Outcome = SshAuditOutcome.Success, Action = action, Target = target };

		if (!await RecordAsync(done, cancellationToken).ConfigureAwait(false))
		{
			throw new SshException("The operation could not be recorded.");
		}
	}

	/// <summary>Records that the server was reached.</summary>
	/// <exception cref="SshException">Thrown when the event cannot be taken.</exception>
	public ValueTask OpenedAsync(ISshCarrier carrier, CancellationToken cancellationToken)
	{
		_opened = true;
		RemoteEndPoint = carrier.RemoteEndPoint ?? RemoteEndPoint;
		LocalEndPoint = carrier.LocalEndPoint;

		return DemandAsync(SshAuditEventTypes.CONNECTION, action: null, target: null, cancellationToken);
	}

	/// <summary>Records what the key exchange came to.</summary>
	/// <exception cref="SshException">Thrown when the event cannot be taken.</exception>
	public async ValueTask ExchangedAsync(SshTransport transport, string? hostKeyFingerprint, CancellationToken cancellationToken)
	{
		_exchanged = true;
		SshAuditEvent done = new()
		{
			Type = SshAuditEventTypes.KEY_EXCHANGE,
			Time = default,
			Outcome = SshAuditOutcome.Success,
			Algorithms = transport.Algorithms,
			KeyFingerprint = hostKeyFingerprint,
		};

		if (!await RecordAsync(done, cancellationToken).ConfigureAwait(false))
		{
			throw new SshException("The key exchange could not be recorded.");
		}
	}

	/// <summary>Records a connect that did not come this far: to the server, or through the key exchange.</summary>
	public async ValueTask FailedAsync(Exception failure)
	{
		// What fails later is told by the authentication itself.
		if (_exchanged)
		{
			return;
		}

		_ = await RecordAsync(
			new SshAuditEvent
			{
				Type = _opened ? SshAuditEventTypes.KEY_EXCHANGE : SshAuditEventTypes.CONNECTION,
				Time = default,
				Outcome = SshAuditOutcome.Failure,
				DisconnectReason = (failure as SshException)?.DisconnectReason,
			},
			CancellationToken.None).ConfigureAwait(false);
	}

	/// <summary>Records the end of a connection when it comes.</summary>
	public void Watch(SshConnection connection)
	{
		if (recorder is not null)
		{
			_ = EndedAsync(connection);
		}
	}

	private async Task EndedAsync(SshConnection connection)
	{
		await connection.Closed.ConfigureAwait(false);
		_ = await RecordAsync(
			new SshAuditEvent
			{
				Type = SshAuditEventTypes.DISCONNECT,
				Time = default,
				Outcome = SshAuditOutcome.Success,
				DisconnectReason = connection.Disconnection?.Reason,
			},
			CancellationToken.None).ConfigureAwait(false);
	}
}
