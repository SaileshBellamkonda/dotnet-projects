// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

public static partial class EndpointContractScenarios
{
	private static async Task PolicyDeniesAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		harness.Sinks.PolicyVerdict = RecordingVerdict.Deny;

		await RefusedBeforeAnyByteAsync(harness, harness.Runner, harness.WriteSpec, cancellationToken).ConfigureAwait(false);

		ContractCheck.True(
			EventsOf(harness, harness.WriteSpec).Exists(static auditEvent => auditEvent.Outcome == AuditOutcome.Denied && auditEvent.ReasonCode == RecordingSinks.DENIED_CODE),
			"The refusal was not audited as denied with its reason code.");
	}

	private static Task ApprovalWithoutHookAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		harness.Sinks.PolicyVerdict = RecordingVerdict.RequireApproval;

		return RefusedBeforeAnyByteAsync(harness, harness.RunnerWithoutApprovalHook, harness.ControlSpec, cancellationToken);
	}

	private static async Task ApprovalWithHookAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		harness.Sinks.PolicyVerdict = RecordingVerdict.RequireApproval;

		DeviceOperationOutcome<string> outcome = await RunAsync(harness, harness.Runner, harness.ControlSpec, cancellationToken).ConfigureAwait(false);

		ContractCheck.True(outcome.Executed, "The approved operation did not run.");
		ContractCheck.Equal(1, harness.Sinks.ApprovalCalls.Count, "The calls of the approval hook");
	}

	private static Task GateDeniesAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		harness.Sinks.GateVerdict = RecordingVerdict.Deny;

		return RefusedBeforeAnyByteAsync(harness, harness.Runner, harness.WriteSpec, cancellationToken);
	}

	private static async Task GateOnceAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		DeviceWriteIntent first = harness.WriteSpec.Writes[0];
		DeviceOperationSpec spec = harness.WriteSpec with { Writes = [first, first with { Text = $"{first.Text} step=2" }], ItemCount = 2 };

		_ = await RunAsync(harness, harness.Runner, spec, cancellationToken).ConfigureAwait(false);

		IReadOnlyList<WriteGateRequest> asked = harness.Sinks.GateCalls;
		ContractCheck.Equal(1, asked.Count, "The requests of the write gate");
		ContractCheck.Equal(string.Join('|', spec.Writes.Select(static write => write.Text)), string.Join('|', asked[0].Writes.Select(static write => write.Text)), "The texts the gate was asked about");
	}

	private static async Task DryRunAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		DeviceOperationSpec spec = harness.WriteSpec with { DryRun = true, PlannedText = PLANNED };

		DeviceOperationOutcome<string> outcome = await RunAsync(harness, harness.Runner, spec, cancellationToken).ConfigureAwait(false);

		ContractCheck.False(outcome.Executed, "A dry run ran its work.");
		ContractCheck.Equal(PLANNED, outcome.PlannedText, "The planned text");
		ContractCheck.Null(outcome.Value, "The value of a dry run");
		ContractCheck.Equal(0L, harness.Device.BytesReceived, "The bytes sent by a dry run");
		ContractCheck.True(EventsOf(harness, spec).Exists(static auditEvent => auditEvent.IsDryRun), "The dry run was not audited as one.");
	}

	private static async Task ReadPolicyAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		_ = await RunAsync(harness, harness.Runner, harness.ReadSpec, cancellationToken).ConfigureAwait(false);

		ContractCheck.True(harness.Sinks.PolicyCalls.Any(call => call.Texts.Contains(harness.ReadSpec.Summary, StringComparer.Ordinal)), "The command policy was not asked about the summary of the read.");
	}
}
