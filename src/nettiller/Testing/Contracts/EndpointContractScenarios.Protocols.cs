// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

public static partial class EndpointContractScenarios
{
	// More than the failures that the default options of either guard take before it refuses.
	private const int FAILURES_TO_REFUSAL = 20;

	private static async Task BreakerPerProtocolAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		IDeviceOperationRunner runner = harness.RunnerWithResilience ?? throw ContractCheck.NotApplicable("The harness builds no runner with the circuit breaker.");
		string host = NewHost();
		DeviceEndpointRequest first = harness.NewRequest(host);
		DeviceEndpointRequest failing = first with { Connect = static (_, _) => throw new DeviceConnectionException("The device did not answer.") };

		await ExpectRefusedAfterFailuresAsync<DeviceBusyException>(runner, failing, "the circuit to open", cancellationToken).ConfigureAwait(false);
		_ = await ContractCheck.ThrowsAsync<DeviceBusyException>(() => OpenAndCloseAsync(runner, first, cancellationToken), "The protocol whose circuit is open").ConfigureAwait(false);

		await ContractCheck.DoesNotThrowAsync(() => OpenAndCloseAsync(runner, OtherProtocol(first), cancellationToken), "Another protocol of the device").ConfigureAwait(false);
	}

	private static async Task LockoutAcrossProtocolsAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		IDeviceOperationRunner runner = harness.RunnerWithResilience ?? throw ContractCheck.NotApplicable("The harness builds no runner with the lockout guard.");
		DeviceEndpointRequest first = harness.NewRequest(NewHost());
		DeviceEndpointRequest refused = first with { Connect = static (_, _) => throw new DeviceAuthenticationException("The device refused the credentials.") { IsDeviceRefusal = true } };

		bool locked = false;
		for (int attempt = 0; attempt < FAILURES_TO_REFUSAL && !locked; attempt++)
		{
			DeviceAuthenticationException failure = await ContractCheck.ThrowsAsync<DeviceAuthenticationException>(() => OpenAndCloseAsync(runner, refused, cancellationToken), "The open that the device refuses").ConfigureAwait(false);
			locked = failure.FailureKind == NetTillerFailureKind.LockoutGuard;
		}

		ContractCheck.True(locked, $"The credentials were not locked out after {FAILURES_TO_REFUSAL} refusals by the device.");
		int before = harness.Device.ConnectionsOpened;
		DeviceAuthenticationException other = await ContractCheck.ThrowsAsync<DeviceAuthenticationException>(
			() => OpenAndCloseAsync(runner, OtherProtocol(first), cancellationToken), "Another protocol with the locked out credentials").ConfigureAwait(false);
		ContractCheck.True(other.FailureKind == NetTillerFailureKind.LockoutGuard, "The other protocol was not refused by the lockout guard.");
		ContractCheck.Equal(before, harness.Device.ConnectionsOpened, "The connections opened for a locked out credential");
	}

	private static async Task GuardsEveryOperationAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		DeviceEndpointRequest request = harness.NewRequest(NewHost());
		request = request with { Descriptor = DescriptorOf(request.Descriptor, request.Descriptor.PayloadRedaction, guardEveryOperation: true) };

		DeviceEndpointLease lease = await OpenAsync(harness, request, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable closing = lease.ConfigureAwait(false);
		_ = await harness.Runner.RunAsync(lease, harness.ReadSpec, harness.ReadWork, cancellationToken).ConfigureAwait(false);
		_ = await harness.Runner.RunAsync(lease, harness.ReadSpec, harness.ReadWork, cancellationToken).ConfigureAwait(false);

		IReadOnlyList<ConnectionAttempt> asked = harness.Sinks.GuardCalls;
		ContractCheck.Equal(3, asked.Count, "The attempts the guard was asked about for one connect and two operations");
		ContractCheck.True(
			asked.All(attempt => attempt.Purpose == ConnectionPurpose.Endpoint && string.Equals(attempt.Protocol, request.Descriptor.Key, StringComparison.Ordinal)),
			"An attempt did not carry the purpose Endpoint and the protocol of the endpoint.");

		harness.Sinks.GuardVerdict = RecordingVerdict.Deny;
		long sent = harness.Device.BytesReceived;
		_ = await ContractCheck.ThrowsAsync<DeviceBusyException>(
			() => harness.Runner.RunAsync(lease, harness.ReadSpec, harness.ReadWork, cancellationToken).AsTask(), "The operation that a guard refuses").ConfigureAwait(false);
		ContractCheck.Equal(sent, harness.Device.BytesReceived, "The bytes sent for an operation that a guard refuses");
	}

	private static Task UnknownAccessAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		ICommandPolicy policy = harness.PolicyDenyingWrites ?? throw ContractCheck.NotApplicable("The harness builds no policy engine.");
		PolicyContext unknown = new()
		{
			Kind = DeviceOperationKind.Management,
			Host = "unknown.example",
			Port = 443,
			DeviceType = "generic",
			Identity = "UNKNOWN.EXAMPLE",
			Protocol = harness.NewRequest("unknown.example").Descriptor.Key,
			OperationName = harness.ReadSpec.Name,
		};

		ContractCheck.True(policy.Evaluate(unknown with { Access = DeviceOperationAccess.Read }, ["unknown"]).Allowed, "A read was refused by a rule that denies writes.");
		ContractCheck.False(policy.Evaluate(unknown, ["unknown"]).Allowed, "A call without an access was not judged as a write.");
		return Task.CompletedTask;
	}

	private static async Task DangerousOperationAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		IDeviceOperationRunner runner = harness.RunnerWithDenyLists ?? throw ContractCheck.NotApplicable("The harness builds no runner with the deny lists.");

		await RefusedBeforeAnyByteAsync(harness, runner, harness.ControlSpec, cancellationToken).ConfigureAwait(false);

		DeviceOperationOutcome<string> outcome = await RunAsync(harness, runner, harness.WriteSpec, cancellationToken).ConfigureAwait(false);
		ContractCheck.True(outcome.Executed, "An operation that is not dangerous did not run.");
	}

	// The same endpoint under the key of another protocol.
	private static DeviceEndpointRequest OtherProtocol(DeviceEndpointRequest request) =>
		request with { Descriptor = DescriptorOf(request.Descriptor, request.Descriptor.PayloadRedaction, key: $"{request.Descriptor.Key}-other") };

	private static async Task ExpectRefusedAfterFailuresAsync<TRefusal>(IDeviceOperationRunner runner, DeviceEndpointRequest request, string subject, CancellationToken cancellationToken)
		where TRefusal : Exception
	{
		for (int attempt = 0; attempt < FAILURES_TO_REFUSAL; attempt++)
		{
			try
			{
				await OpenAndCloseAsync(runner, request, cancellationToken).ConfigureAwait(false);
			}
			catch (TRefusal)
			{
				return;
			}
			catch (DeviceConnectionException)
			{
				// The failure that the guard counts.
			}
		}

		throw ContractCheck.Fail($"{FAILURES_TO_REFUSAL} failures did not cause {subject}.");
	}
}
