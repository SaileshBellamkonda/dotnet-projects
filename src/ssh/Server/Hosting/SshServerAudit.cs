// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Authorization;

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>
/// The audit events of one connection. What an event leaves unset about the connection is filled in from it. Without
/// anything that takes events, each one counts as taken.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshServerAudit(SshServerConnection connection, ISshAuditRecorder? recorder) : ISshAuditRecorder
{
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
			Time = auditEvent.Time == default ? connection.Settings.TimeProvider.GetUtcNow() : auditEvent.Time,
			ConnectionId = auditEvent.ConnectionId ?? connection.Id,
			UserName = auditEvent.UserName ?? connection.UserName,
			RemoteEndPoint = auditEvent.RemoteEndPoint ?? connection.RemoteEndPoint,
			LocalEndPoint = auditEvent.LocalEndPoint ?? connection.LocalEndPoint,
		};

		try
		{
			return await recorder.RecordAsync(stamped, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
		{
			SshServerLog.PluginFailed(connection.Settings.Logger, "audit recorder", SshServerTelemetry.ErrorType(exception));

			return false;
		}
	}

	/// <summary>Records an event of a kind, about something the connection did or asked for.</summary>
	public ValueTask<bool> RecordAsync(
		string type,
		SshAuditOutcome outcome,
		string? action = null,
		string? target = null,
		CancellationToken cancellationToken = default) =>
		RecordAsync(
			new SshAuditEvent { Type = type, Time = default, Outcome = outcome, Action = action, Target = target },
			cancellationToken);

	/// <summary>Records that the policies did not allow something.</summary>
	public ValueTask<bool> DeniedAsync(SshAuthorizationRequest request, CancellationToken cancellationToken) =>
		DecidedAsync(request, SshAuditOutcome.Denied, cancellationToken);

	/// <summary>Records that the policies allowed something.</summary>
	public ValueTask<bool> AllowedAsync(SshAuthorizationRequest request, CancellationToken cancellationToken) =>
		DecidedAsync(request, SshAuditOutcome.Success, cancellationToken);

	private ValueTask<bool> DecidedAsync(SshAuthorizationRequest request, SshAuditOutcome outcome, CancellationToken cancellationToken) =>
		RecordAsync(
			SshAuditEventTypes.POLICY_DECISION,
			outcome,
			request.RequestName ?? "channel-open",
			request.RequestName is null ? request.ChannelType : connection.Settings.Redaction.Target(request),
			cancellationToken);
}
