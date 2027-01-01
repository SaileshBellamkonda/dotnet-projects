// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Globalization;
using System.Net;

namespace GoldBull.Ssh.Broker;

/// <summary>Records what the broker refused and was asked. An event that is not taken refuses what it belongs to.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshBrokerAudit(ISshAuditSink? sink, TimeProvider clock, ISshCommandRedactor? redactor)
{
	private const string PROCESS = "processId";

	/// <summary>Gives what may be stored of a command line.</summary>
	public string Stored(string command) => SshStoredCommand.Of(redactor, command);

	/// <summary>A client that was refused before anything it sent was used.</summary>
	public ValueTask<bool> RefusedAsync(int? processId) =>
		TakeAsync(SshAuditEventTypes.POLICY_DECISION, SshAuditOutcome.Denied, processId, target: null, action: "broker-peer", asked: null, default);

	/// <summary>A CONNECT with its outcome.</summary>
	public ValueTask<bool> ConnectAsync(SshBrokerTarget target, SshAuditOutcome outcome, int? processId) =>
		TakeAsync(
			SshAuditEventTypes.CONNECTION,
			outcome,
			processId,
			target,
			action: "broker-connect",
			asked: string.Create(CultureInfo.InvariantCulture, $"{target.HostName}:{target.Port}"),
			default);

	/// <summary>A command, a shell, a subsystem or a connection the server is asked to open.</summary>
	public ValueTask<bool> AskedAsync(
		SshBrokerTarget target,
		int? processId,
		string type,
		string? action,
		string? asked,
		CancellationToken cancellationToken) =>
		TakeAsync(type, SshAuditOutcome.Success, processId, target, action, asked, cancellationToken);

	/// <summary>Records something a client asked for that was refused after its allowing event.</summary>
	public ValueTask<bool> DeniedAsync(
		SshBrokerTarget target,
		int? processId,
		string type,
		string? action,
		string? asked,
		CancellationToken cancellationToken = default) =>
		TakeAsync(type, SshAuditOutcome.Denied, processId, target, action, asked, cancellationToken);

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever the sink fails with, the event was not taken.")]
	private async ValueTask<bool> TakeAsync(
		string type,
		SshAuditOutcome outcome,
		int? processId,
		SshBrokerTarget? target,
		string? action,
		string? asked,
		CancellationToken cancellationToken)
	{
		if (sink is null)
		{
			return true;
		}

		Dictionary<string, string> properties = new(StringComparer.Ordinal)
		{
			[PROCESS] = processId?.ToString(CultureInfo.InvariantCulture) ?? "unknown",
		};

		if (target is not null)
		{
			properties["credentialProfile"] = target.CredentialProfile;
			properties["hostKeyPolicy"] = target.HostKeyPolicy;
		}

		SshAuditEvent entry = new()
		{
			Type = type,
			Time = clock.GetUtcNow(),
			Outcome = outcome,
			UserName = target?.UserName,
			RemoteEndPoint = target is null || target.Port == 0 || target.HostName.Length == 0 ? null
				: IPAddress.TryParse(target.HostName, out IPAddress? address) ? new IPEndPoint(address, target.Port)
				: new DnsEndPoint(target.HostName, target.Port),
			Action = action,
			Target = asked,
			Properties = new ReadOnlyDictionary<string, string>(properties),
		};

		try
		{
			await sink.WriteAsync(entry, cancellationToken: cancellationToken).AsTask()
				.WaitAsync(SshBrokerProtocol.WriteTime, clock, cancellationToken)
				.ConfigureAwait(false);

			return true;
		}
		catch (Exception)
		{
			return false;
		}
	}
}
