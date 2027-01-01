// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// The contract of the operation runner over an endpoint protocol: leases, pools, guards, governance, audit, telemetry, failures, probes, cancellation and streams. A test project runs the scenarios against the real runner with the client of
/// one protocol.
/// </summary>
[Experimental("GBNP0003", Message = "The endpoint test kit is experimental and may change in a minor release.")]
public static partial class EndpointContractScenarios
{
	private const string PLANNED = "planned-fake";

	// The longest any one call of a scenario may take; the harness waits at most a second for a slot.
	private static readonly TimeSpan _bound = TimeSpan.FromSeconds(10);

	/// <summary>Gets the scenarios.</summary>
	public static IReadOnlyList<ContractScenario<IEndpointContractHarness>> All { get; } =
	[
		new("Open_OnAFreeDevice_TakesOneSlotOfItsGroup", "An open lease holds the one slot of its pool, so a second open of the same device is refused.", OpenTakesASlotAsync),
		new("Open_WhenTheGroupIsFull_WaitsThenFailsWithDeviceBusy", "A call that finds no slot waits for it and then fails as busy, before anything is connected.", FullGroupAsync),
		new("Dispose_ReleasesTheSlot_AndNeverThrows", "Disposing a lease gives the slot back, and disposing it again does nothing.", DisposeReleasesAsync),
		new("LostLease_CancelsInFlightOperations", "An operation on a lease that is lost ends at once with a connection error.", LostLeaseAsync),
		new("TwoProtocolsOfOneDevice_DoNotShareACapacity_UnlessTheGroupSaysSo", "Pools of different groups do not limit each other, and the session group is shared.", GroupsAsync),
		new("Reuse_ReusesTheConnection_ForTheSameCredential", "A request that allows reuse takes the connection that the same credentials left.", ReuseAsync),
		new("Reuse_NeverForAnotherCredential", "A connection is never handed to a call with other credentials.", ReuseOtherCredentialAsync),
		new("ConnectionGuard_Refusal_StopsBeforeAnyByteIsSent", "A guard that refuses keeps the call from connecting.", GuardRefusesAsync),
		new("PolicyDeny_StopsBeforeAnyByteIsSent", "A command policy that denies refuses the operation before anything is sent, and the refusal is audited.", PolicyDeniesAsync),
		new("ApprovalRequired_WithoutAHook_IsRefused", "An operation that needs an approval is refused when nothing can give one.", ApprovalWithoutHookAsync),
		new("ApprovalRequired_WithAHookThatApproves_Proceeds", "An operation that needs an approval runs when a hook approves it.", ApprovalWithHookAsync),
		new("WriteGate_Deny_StopsBeforeAnyByteIsSent", "A write gate that denies refuses the operation before anything is sent.", GateDeniesAsync),
		new("WriteGate_IsAskedOncePerOperation_WithAllIntents", "The write gate is asked once, with every intent of the operation.", GateOnceAsync),
		new("DryRun_ReturnsPlannedText_AndTouchesNothing", "A dry run returns the planned text, runs no work and sends nothing.", DryRunAsync),
		new("ReadOperation_IsPolicyChecked_OnItsSummary", "A read is judged by the command policy on its summary.", ReadPolicyAsync),
		new("Audit_RecordsStartedThenSucceeded_WithProtocolOperationAndAccess", "A fail-closed host records that an operation started and then how it ended, and records a refused one, each with its protocol, operation name and access.", AuditRecordsAsync),
		new("Audit_FailClosed_RefusesWhenTheSinkFails", "A fail-closed host refuses an operation that it cannot record, before anything is sent.", AuditFailClosedAsync),
		new("Audit_NeverContainsPayloadOrSecrets", "No audit event holds a credential or a result.", AuditSecretsAsync),
		new("Span_HasTheCatalogAttributes_AndOnlyTheirClosedValues", "An operation has one span with the attributes of the catalog and no other.", SpanAsync),
		new("Metrics_UseOnlyCatalogTags", "The measurements of an operation carry only the tags of the catalog.", MetricsAsync),
		new("Operation_FeedsHealthCounters", "An operation counts in the health of the host.", HealthAsync),
		new("Failure_Classification_MatchesTheKindsOfTheException", "A failure of the work reaches the caller as it is and is audited with its kind.", FailureKindAsync),
		new("FailureAfterTheFirstWriteByte_HasUnknownImpact", "A failure after a write was sent says that the state of the device is not known.", UnknownImpactAsync),
		new("AuthorizationDenied_DoesNotCountTowardLockout", "A refusal for lack of rights is not reported to the guards as an authentication failure.", AuthorizationAsync),
		new("Probe_FailOpenOnLeaseStoreFailure_ReturnsResult", "A probe connects although the lease store fails.", ProbeAsync),
		new("Cancel_DuringWork_ReturnsWithinTheBound", "A cancelled operation ends at once, is audited and gives its slot back.", CancelAsync),
		new("Secrets_NeverAppearInAnySink", "No audit event, transcript entry, log entry, span attribute or refusal holds a secret of the call or a redacted value of a payload.", SecretsEverywhereAsync),
		new("RedactCommandOutput_RefusesAnEndpointWithoutPayloadRedaction", "A host that redacts command output refuses a protocol that cannot redact its payloads, before anything is connected.", RedactedOutputRefusesAsync),
		new("Transcript_RecordsRpcKindSchema2_WithCorrelation_AndRedactedBodies", "An operation is recorded as typed messages with their correlation and redacted bodies, which the schema of typed messages holds.", TranscriptAsync),
		new("Transcript_WithoutRedaction_RecordsEnvelopeOnly", "A protocol without payload redaction is recorded without a body.", EnvelopeOnlyAsync),
		new("CircuitBreaker_IsPerProtocol", "A circuit that the failures of one protocol opened refuses that protocol and not another one of the same device.", BreakerPerProtocolAsync),
		new("Lockout_IsSharedAcrossProtocolsForTheSameCredential", "A credential that a device refused until it was locked out is locked out for every protocol of the device, and no connection is made for it.", LockoutAcrossProtocolsAsync),
		new("StatelessProtocol_GuardsEveryOperation", "A protocol that guards every operation asks the guards before each of them, with its purpose and protocol, and a refusal stops the operation before anything is sent.", GuardsEveryOperationAsync),
		new("UnknownAccess_IsTreatedAsAWrite_ByTheShippedPolicyEngine", "A call that does not say what access it needs is judged as a write by the shipped policy engine.", UnknownAccessAsync),
		new("DangerousOperation_IsDeniedWhenDenyListsAreInstalled", "An operation that the protocol declares as dangerous is refused before anything is sent when the deny lists are installed.", DangerousOperationAsync),
		new("Stream_IsRefusedAtOpen_ByPolicy", "A stream is judged by the command policy and the approval path when it is opened, and not by the write gate; a refused one reaches the device not at all.", StreamPolicyAsync),
		new("Stream_OverflowFails_ByDefault", "A stream whose consumer does not read fills its buffer and fails with the output limit, and the read of the device stops.", StreamOverflowAsync),
		new("Stream_DisposeEndsAudit", "A stream is audited when it starts and once when it ends, however it ends.", StreamAuditAsync),
		new("LostLease_CancelsInFlightOperationsAndStreams", "An operation and a stream on a lease that is lost both end with a connection error.", StreamLostLeaseAsync),
		new("Stream_UsesItsOwnPoolGroup", "A stream on a lease of its own pool group leaves the pool of the protocol free and holds the slot of its group.", StreamPoolGroupAsync),
		new("Stream_FeedsMetrics", "An open stream is counted once while it is open, and each event it delivers is counted.", StreamMetricsAsync),
		new("Stream_Cancellation_ReturnsWithinTheBound", "A canceled stream ends at once, stops the read of the device and is audited.", StreamCancelAsync),
	];

	/// <summary>Finds a scenario by its name.</summary>
	/// <param name="name">The name.</param>
	/// <returns>The scenario.</returns>
	/// <exception cref="ArgumentException">There is no scenario of that name.</exception>
	public static ContractScenario<IEndpointContractHarness> Find(string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		return All.FirstOrDefault(scenario => string.Equals(scenario.Name, name, StringComparison.Ordinal))
			?? throw new ArgumentException($"There is no endpoint contract scenario named '{name}'.", nameof(name));
	}

	// A host of its own for every call of a scenario, so that the spans and leases of one run are not mistaken for those of another.
	private static string NewHost() => $"dev-{Guid.NewGuid():N}";

	private static Task<DeviceEndpointLease> OpenAsync(IEndpointContractHarness harness, DeviceEndpointRequest request, CancellationToken cancellationToken) =>
		ContractCheck.CompletesWithinAsync(harness.Runner.OpenEndpointAsync(request, cancellationToken).AsTask(), _bound, "The open", cancellationToken);

	// Opens and closes at once, for a call that is expected to end either way.
	private static async Task OpenAndCloseAsync(IDeviceOperationRunner runner, DeviceEndpointRequest request, CancellationToken cancellationToken)
	{
		DeviceEndpointLease lease = await runner.OpenEndpointAsync(request, cancellationToken).ConfigureAwait(false);
		await lease.DisposeAsync().ConfigureAwait(false);
	}

	private static async Task RefusedAsBusyAsync(IEndpointContractHarness harness, DeviceEndpointRequest request, string subject, CancellationToken cancellationToken) =>
		_ = await ContractCheck.ThrowsWithinAsync<DeviceBusyException>(() => OpenAndCloseAsync(harness.Runner, request, cancellationToken), _bound, subject, cancellationToken).ConfigureAwait(false);

	private static Task<DeviceOperationOutcome<string>> RunAsync(
		IEndpointContractHarness harness, IDeviceOperationRunner runner, DeviceOperationSpec spec, CancellationToken cancellationToken, DeviceEndpointRequest? request = null) =>
		ContractCheck.CompletesWithinAsync(
			runner.RunAsync(request ?? harness.NewRequest(NewHost()), spec, spec.Access == DeviceOperationAccess.Read ? harness.ReadWork : harness.WriteWork, cancellationToken).AsTask(), _bound, "The operation", cancellationToken);

	// The operation is refused as unsupported and the device saw no byte.
	private static async Task RefusedBeforeAnyByteAsync(IEndpointContractHarness harness, IDeviceOperationRunner runner, DeviceOperationSpec spec, CancellationToken cancellationToken)
	{
		_ = await ContractCheck.ThrowsAsync<DeviceUnsupportedException>(() => RunAsync(harness, runner, spec, cancellationToken), "The refused operation").ConfigureAwait(false);
		ContractCheck.Equal(0L, harness.Device.BytesReceived, "The bytes the device received for a refused operation");
	}

	private static List<AuditEvent> EventsOf(IEndpointContractHarness harness, DeviceOperationSpec spec) =>
		[.. harness.Sinks.AuditEvents.Where(auditEvent => string.Equals(auditEvent.OperationName, spec.Name, StringComparison.Ordinal))];

	private static async Task GuardRefusesAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		harness.Sinks.GuardVerdict = RecordingVerdict.Deny;

		await RefusedAsBusyAsync(harness, harness.NewRequest(NewHost()), "The open that a guard refuses", cancellationToken).ConfigureAwait(false);

		ContractCheck.Equal(0, harness.Device.ConnectionsOpened, "The connections opened after a refusal");
		ContractCheck.Equal(0L, harness.Device.BytesReceived, "The bytes sent after a refusal");
	}

	private static async Task ProbeAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Capabilities.CanFailLeaseStore, "The harness cannot make the lease store fail.");
		harness.FailLeaseStore();
		DeviceEndpointRequest request = harness.NewRequest(NewHost());

		DeviceProbeResult result = await ContractCheck.CompletesWithinAsync(harness.Runner.ProbeAsync(request, cancellationToken).AsTask(), _bound, "The probe", cancellationToken).ConfigureAwait(false);

		ContractCheck.True(result.Connected, "The probe did not connect although it goes on when the lease store fails.");
		ContractCheck.Equal(request.Descriptor.Key, result.Protocol, "The protocol of the probe result");
		ContractCheck.True(harness.Sinks.GuardCalls.Count > 0, "The connection guard was not asked about the probe.");
	}

	private static async Task CancelAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
		DeviceEndpointRequest request = harness.NewRequest(NewHost());
		Task running = harness.Runner.RunAsync<string>(
			request,
			harness.ReadSpec,
			async (_, token) =>
			{
				started.SetResult();
				await Task.Delay(Timeout.InfiniteTimeSpan, token).ConfigureAwait(false);
				return string.Empty;
			},
			cancel.Token).AsTask();
		await ContractCheck.CompletesWithinAsync(started.Task, _bound, "The start of the work", cancellationToken).ConfigureAwait(false);

		await cancel.CancelAsync().ConfigureAwait(false);

		_ = await ContractCheck.ThrowsWithinAsync<OperationCanceledException>(() => running, _bound, "The cancelled operation", cancellationToken).ConfigureAwait(false);
		ContractCheck.True(EventsOf(harness, harness.ReadSpec).Exists(static auditEvent => auditEvent.Outcome == AuditOutcome.Failed), "The cancelled operation was not audited as failed.");
		await OpenAndCloseAsync(harness.Runner, request, cancellationToken).ConfigureAwait(false);
	}
}
