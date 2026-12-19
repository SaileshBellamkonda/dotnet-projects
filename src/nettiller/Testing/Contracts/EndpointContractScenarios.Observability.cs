// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

public static partial class EndpointContractScenarios
{
	private static readonly string[] _spanAttributes =
	[
		NetTillerTelemetryNames.ATTRIBUTE_SERVER_ADDRESS, NetTillerTelemetryNames.ATTRIBUTE_SERVER_PORT, NetTillerTelemetryNames.ATTRIBUTE_NETWORK_TRANSPORT,
		NetTillerTelemetryNames.ATTRIBUTE_NETWORK_PROTOCOL_NAME, NetTillerTelemetryNames.ATTRIBUTE_DEVICE_TYPE, NetTillerTelemetryNames.ATTRIBUTE_OUTCOME,
		NetTillerTelemetryNames.ATTRIBUTE_ERROR_TYPE, NetTillerTelemetryNames.ATTRIBUTE_SESSION_ID, NetTillerTelemetryNames.ATTRIBUTE_OPERATION_NAME, NetTillerTelemetryNames.ATTRIBUTE_OPERATION_ACCESS,
	];

	private static readonly string[] _metricTags =
	[
		NetTillerTelemetryNames.TAG_DEVICE_TYPE, NetTillerTelemetryNames.TAG_OUTCOME, NetTillerTelemetryNames.ATTRIBUTE_NETWORK_PROTOCOL_NAME, NetTillerTelemetryNames.ATTRIBUTE_OPERATION_ACCESS,
	];

	private static async Task AuditRecordsAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		DeviceEndpointRequest request = harness.NewRequest(NewHost());

		_ = await RunAsync(harness, harness.FailClosedRunner, harness.WriteSpec, cancellationToken, request).ConfigureAwait(false);

		List<AuditEvent> events = EventsOf(harness, harness.WriteSpec);
		ContractCheck.Equal("Started,Succeeded", string.Join(',', events.Select(static auditEvent => auditEvent.Outcome)), "The outcomes of the audit events of the operation");
		ContractCheck.True(events[0].Sequence < events[1].Sequence, "The events are not numbered in the order they happened.");
		AssertTyped(events, harness.WriteSpec, request);

		harness.Sinks.PolicyVerdict = RecordingVerdict.Deny;
		DeviceEndpointRequest refused = harness.NewRequest(NewHost());
		_ = await ContractCheck.ThrowsAnyAsync(() => RunAsync(harness, harness.FailClosedRunner, harness.ControlSpec, cancellationToken, refused), "The refused operation").ConfigureAwait(false);

		List<AuditEvent> denials = [.. EventsOf(harness, harness.ControlSpec).Where(static auditEvent => auditEvent.Outcome == AuditOutcome.Denied)];
		ContractCheck.Equal(1, denials.Count, "The Denied events of the refused operation");
		ContractCheck.Equal(RecordingSinks.DENIED_CODE, denials[0].ReasonCode, "The reason code of the denial");
		AssertTyped(denials, harness.ControlSpec, refused);
	}

	// Every event names the operation: its protocol, its name and the access it asks for.
	private static void AssertTyped(List<AuditEvent> events, DeviceOperationSpec spec, DeviceEndpointRequest request) =>
		ContractCheck.True(
			events.Select(static auditEvent => (auditEvent.Kind, auditEvent.Protocol, auditEvent.OperationName, auditEvent.Access))
				.SequenceEqual(Enumerable.Repeat<(DeviceOperationKind, string?, string?, DeviceOperationAccess?)>((DeviceOperationKind.Management, request.Descriptor.Key, spec.Name, spec.Access), events.Count)),
			"An audit event does not carry the kind, protocol, operation name and access of the operation.");

	private static async Task AuditFailClosedAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		harness.Sinks.AuditFails = true;

		Exception refusal = await ContractCheck.ThrowsAnyAsync(() => RunAsync(harness, harness.FailClosedRunner, harness.WriteSpec, cancellationToken), "The operation that cannot be audited").ConfigureAwait(false);

		ContractCheck.True(refusal is NetTillerException, "The refusal is not an error of the library.");
		ContractCheck.Equal(0L, harness.Device.BytesReceived, "The bytes sent although the operation could not be audited");
	}

	private static async Task AuditSecretsAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		DeviceEndpointRequest request = harness.NewRequest(NewHost());
		request = request with { Target = request.Target with { Credentials = harness.OtherCredentials } };

		DeviceOperationOutcome<string> outcome = await RunAsync(harness, harness.FailClosedRunner, harness.WriteSpec, cancellationToken, request).ConfigureAwait(false);

		DeviceCredentials credentials = harness.OtherCredentials;
		string?[] hidden = [credentials.Password, credentials.PrivilegedModeSecret, credentials.PrivateKey, credentials.PrivateKeyPassphrase, credentials.Token, credentials.ClientCertificateKeyPem, outcome.Value];
		IReadOnlyList<AuditEvent> events = harness.Sinks.AuditEvents;
		ContractCheck.True(events.Count > 0, "Nothing was audited.");
		foreach (AuditEvent auditEvent in events)
		{
			string?[] fields =
			[
				auditEvent.Host, auditEvent.DeviceType, auditEvent.Identity, auditEvent.CredentialDomain, auditEvent.TransportName, auditEvent.Protocol, auditEvent.OperationName, auditEvent.Actor, auditEvent.ReasonCode,
			];
			ContractCheck.False(
				hidden.Any(secret => !string.IsNullOrEmpty(secret) && fields.Any(field => field?.Contains(secret, StringComparison.Ordinal) == true)),
				"An audit event holds a secret or a result.");
		}
	}

	private static async Task SpanAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		string host = NewHost();
		DeviceEndpointRequest request = harness.NewRequest(host);

		_ = await RunAsync(harness, harness.Runner, harness.ReadSpec, cancellationToken, request).ConfigureAwait(false);

		RecordedActivity[] spans =
		[
			.. harness.Sinks.Activities.Where(activity => activity.Name == NetTillerTelemetryNames.SPAN_OPERATION
				&& activity.Tags.TryGetValue(NetTillerTelemetryNames.ATTRIBUTE_SERVER_ADDRESS, out object? address) && Equals(address, host)),
		];
		ContractCheck.Equal(1, spans.Length, "The operation spans of the device");
		IReadOnlyDictionary<string, object?> tags = spans[0].Tags;
		foreach (string required in _spanAttributes.Take(6))
		{
			ContractCheck.True(tags.ContainsKey(required), $"The span has no attribute {required}.");
		}

		ContractCheck.Equal(
			request.Descriptor.NetworkTransport == EndpointNetworkTransport.Udp ? "udp" : "tcp",
			tags[NetTillerTelemetryNames.ATTRIBUTE_NETWORK_TRANSPORT] as string,
			"The network transport of the span");
		ContractCheck.True(tags.Keys.All(static key => _spanAttributes.Contains(key, StringComparer.Ordinal)), "The span has an attribute that the catalog does not list.");
	}

	private static async Task MetricsAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		_ = await RunAsync(harness, harness.Runner, harness.ReadSpec, cancellationToken).ConfigureAwait(false);

		IReadOnlyList<RecordedMeasurement> measurements = harness.Sinks.Measurements;
		ContractCheck.True(measurements.Count > 0, "Nothing was measured.");
		ContractCheck.True(
			measurements.All(static measurement => measurement.Tags.Keys.All(static key => _metricTags.Contains(key, StringComparer.Ordinal))),
			"A measurement has a tag that the catalog does not list.");
	}

	private static async Task HealthAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		DeviceEndpointRequest request = harness.NewRequest(NewHost());
		long before = harness.Health.GetSnapshot().ByProtocol.TryGetValue(request.Descriptor.Key, out ProtocolHealth? counted) ? counted.Operations : 0;

		_ = await RunAsync(harness, harness.Runner, harness.ReadSpec, cancellationToken, request).ConfigureAwait(false);

		ContractCheck.True(harness.Health.GetSnapshot().ByProtocol.TryGetValue(request.Descriptor.Key, out ProtocolHealth? after), "The health of the host has no counts of the protocol.");
		ContractCheck.True(after!.Operations > before, "The operation did not count for its protocol.");
		ContractCheck.True(after.LastSuccess is not null, "The operation did not count as a success of its protocol.");
	}

	private static async Task FailureKindAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		DeviceReadException thrown = new("failure-fake");

		DeviceReadException seen = await ContractCheck.ThrowsAsync<DeviceReadException>(
			() => harness.Runner.RunAsync<string>(harness.NewRequest(NewHost()), harness.ReadSpec, (_, _) => throw thrown, cancellationToken).AsTask(),
			"The failing operation").ConfigureAwait(false);

		ContractCheck.True(ReferenceEquals(thrown, seen), "The failure of the work did not reach the caller as it is.");
		ContractCheck.True(
			EventsOf(harness, harness.ReadSpec).Exists(auditEvent => auditEvent.Outcome == AuditOutcome.Failed && auditEvent.FailureKind == thrown.FailureKind),
			"The failure was not audited with its kind.");
	}

	private static async Task UnknownImpactAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		NetTillerException failure = await ContractCheck.ThrowsAsync<NetTillerException>(
			() => harness.Runner.RunAsync<string>(
				harness.NewRequest(NewHost()),
				harness.WriteSpec,
				(scope, _) =>
				{
					scope.NoteWriteSent();
					throw new IOException("failure-fake");
				},
				cancellationToken).AsTask(),
			"The operation that fails after a write").ConfigureAwait(false);

		ContractCheck.Equal(DeviceStateImpact.Unknown, failure.DeviceStateImpact, "The impact on the state of the device");
	}

	private static async Task AuthorizationAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		_ = await ContractCheck.ThrowsAsync<DeviceAuthorizationException>(
			() => harness.Runner.RunAsync<string>(harness.NewRequest(NewHost()), harness.ReadSpec, static (_, _) => throw new DeviceAuthorizationException("refused-fake"), cancellationToken).AsTask(),
			"The operation that is not allowed to the user").ConfigureAwait(false);

		ContractCheck.True(
			EventsOf(harness, harness.ReadSpec).Exists(static auditEvent => auditEvent.FailureKind == NetTillerFailureKind.AuthorizationDenied),
			"The refusal was not audited as an authorization failure.");
		ContractCheck.True(harness.Sinks.GuardOutcomes.Count > 0, "The connection guard was not told how the attempt ended.");
		ContractCheck.False(
			harness.Sinks.GuardOutcomes.Any(static outcome => outcome.FailureKind == NetTillerFailureKind.AuthenticationFailed),
			"The refusal was reported to the guard as an authentication failure.");
	}
}
