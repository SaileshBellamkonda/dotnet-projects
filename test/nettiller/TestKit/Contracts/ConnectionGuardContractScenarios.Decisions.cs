// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the endpoint model is experimental

namespace GoldBull.NetTiller.TestKit.Contracts;

/// <content>The scenarios about what the guard is asked and how it answers: the first attempt for a device, and the attempts of the connect retry.</content>
public static partial class ConnectionGuardContractScenarios
{
	private static async Task FirstAttemptAsync(IConnectionGuardContractHarness harness, CancellationToken cancellationToken)
	{
		string device = NewDevice("first");
		ConnectionGuardContractProbe probe = new(harness.Guard);
		await using ConnectionGuardContractRig rig = ConnectionGuardContractRig.Create(harness.Clock, [probe]);

		(CommandResult? result, Exception? failure) = await CallAsync(rig, device, cancellationToken);

		ExpectGuardBehaved(probe);
		ContractCheck.True(failure is null, $"the first call to a device that the guard has no history with ended with {NameOf(failure)}, but the guard has to allow it.");
		ContractCheck.True(result?.Output.Contains(ConnectionGuardContractRig.COMMAND_OUTPUT, StringComparison.Ordinal) == true, "the first call returned a result that is not the answer of the device.");

		ConnectionAttempt attempt = SingleAttempt(probe, "the first call");
		ContractCheck.Equal(DeviceOperationKind.SendCommand, attempt.Operation.Kind, "the kind of call that the attempt is for");
		ContractCheck.Equal(device, attempt.Operation.Host, "the host of the attempt");
		ContractCheck.Equal("linux", attempt.Operation.DeviceType, "the device type of the attempt");
		ContractCheck.Equal<string?>("ssh", attempt.Operation.TransportName, "the transport of the attempt");
		ContractCheck.Equal(1, attempt.Number, "the number of the attempt");
		ContractCheck.Equal(1, attempt.MaxAttempts, "the most attempts of a connect that is not repeated");
		ContractCheck.Equal(ConnectionPurpose.Session, attempt.Purpose, "the purpose of the attempt");
		ContractCheck.Null(attempt.Protocol, "the protocol of an attempt of a command-line session");
		ContractCheck.False(string.IsNullOrEmpty(attempt.CredentialFingerprint), "the attempt carried no fingerprint of the credentials.");

		ContractCheck.Equal(1, probe.Decisions.Count, "the number of answers the guard gave");
		ContractCheck.True(probe.Decisions[0]?.Allowed == true, "the guard did not answer with an allowance for the first call to a device that it has no history with.");

		(ConnectionAttempt told, ConnectionAttemptOutcome outcome) = SingleOutcome(probe, "the first call");
		ContractCheck.True(ReferenceEquals(attempt, told), "the guard was told about another attempt than the one it was asked about.");
		ContractCheck.Equal(ConnectionAttemptResult.Connected, outcome.Result, "how the guard was told that the first call ended");
		ContractCheck.Null(outcome.FailureKind, "the failure kind of a connection");
		ContractCheck.False(outcome.IsDeviceRefusal, "a connection was reported as a refusal by the device.");
		ExpectLeaseReleased(rig, 1, "the first call");
	}

	private static async Task EndpointAttemptAsync(IConnectionGuardContractHarness harness, CancellationToken cancellationToken)
	{
		string device = NewDevice("endpoint");
		ConnectionGuardContractProbe probe = new(harness.Guard);
		PolicyContext operation = new() { Kind = DeviceOperationKind.Open, Host = device, Port = 443, DeviceType = "linux", Identity = device.ToUpperInvariant() };
		ConnectionAttempt attempt = EndpointAttempt(operation, "contract-fingerprint");

		ConnectionGuardDecision? decision = await EvaluateAsync(probe, attempt, cancellationToken);
		if (decision?.Allowed == true)
		{
			await ContractCheck.CompletesWithinAsync(probe.ObserveAsync(attempt, new ConnectionAttemptOutcome { Result = ConnectionAttemptResult.Connected }).AsTask(), _bound, "telling the guard how the attempt ended", cancellationToken);
		}

		ExpectGuardBehaved(probe);
		ContractCheck.True(decision?.Allowed == true, "the guard did not allow the first attempt of an endpoint of a device that it has no history with.");
	}

	private static async Task ProtocolsApartAsync(IConnectionGuardContractHarness harness, CancellationToken cancellationToken)
	{
		RequireRefusal(harness);
		RequireStatePerProtocol(harness);
		string device = NewDevice("protocols");
		ConnectionGuardContractProbe probe = new(harness.Guard);
		await using ConnectionGuardContractRig rig = ConnectionGuardContractRig.Create(harness.Clock, [probe]);
		await DriveAsync(harness, rig, device, cancellationToken);
		ConnectionAttempt line = probe.Attempts[^1];

		ConnectionGuardDecision? refused = await EvaluateAsync(probe, line, cancellationToken);
		ContractCheck.True(refused?.Allowed == false, "the guard did not refuse the command line of the device that it was driven to refuse.");

		ConnectionGuardDecision? other = await EvaluateAsync(probe, EndpointAttempt(line.Operation, line.CredentialFingerprint), cancellationToken);
		ExpectGuardBehaved(probe);
		ContractCheck.True(other?.Allowed == true, "the guard refused another protocol of the device because of what it learned about the command line.");
	}

	private static ConnectionAttempt EndpointAttempt(PolicyContext operation, string fingerprint) => new()
	{
		Operation = operation with { Kind = DeviceOperationKind.Open, Protocol = "https" },
		Number = 1,
		MaxAttempts = 1,
		Purpose = ConnectionPurpose.Endpoint,
		CredentialFingerprint = fingerprint,
		Protocol = "https",
	};

	// An exception of the guard is kept by the probe, which the scenario reads afterwards.
	private static async Task<ConnectionGuardDecision?> EvaluateAsync(ConnectionGuardContractProbe probe, ConnectionAttempt attempt, CancellationToken cancellationToken)
	{
		try
		{
			return await ContractCheck.CompletesWithinAsync(probe.EvaluateAsync(attempt, cancellationToken).AsTask(), _bound, "asking the guard about an attempt", cancellationToken);
		}
		catch (Exception ex) when (ex is not (ContractViolationException or OperationCanceledException))
		{
			return null;
		}
	}

	private static async Task RetryAsync(IConnectionGuardContractHarness harness, CancellationToken cancellationToken)
	{
		string device = NewDevice("retry");
		ConnectionGuardContractProbe probe = new(harness.Guard);
		await using ConnectionGuardContractRig rig = ConnectionGuardContractRig.Create(harness.Clock, [probe], retryPolicy: new ThreeAttemptsPolicy());
		rig.Transports.FailNext(device, static () => new DeviceConnectionException("The device did not answer."), times: 2);

		Task<(CommandResult? Result, Exception? Failure)> call = rig.CallAsync(device, cancellationToken);
		await harness.Clock.AdvanceUntilCompletedAsync(call, _retryStep);
		(CommandResult? result, Exception? failure) = await EndOfAsync(call, "the call whose first two connects fail", cancellationToken);

		ExpectGuardBehaved(probe);
		IReadOnlyList<ConnectionAttempt> attempts = probe.Attempts;
		ContractCheck.True(failure is null, $"the call with the connect retry ended with {NameOf(failure)} after the guard was asked {attempts.Count} times, but the guard has to allow every attempt of a device that it has no history with.");
		ContractCheck.True(result?.Output.Contains(ConnectionGuardContractRig.COMMAND_OUTPUT, StringComparison.Ordinal) == true, "the call with the connect retry returned a result that is not the answer of the device.");

		ContractCheck.Equal(3, attempts.Count, "the number of times the guard was asked about a call whose first two connects failed");
		for (int index = 0; index < attempts.Count; index++)
		{
			ContractCheck.Equal(index + 1, attempts[index].Number, $"the number of attempt {index + 1}");
			ContractCheck.Equal(3, attempts[index].MaxAttempts, $"the most attempts that attempt {index + 1} carried");
			ContractCheck.Equal(ConnectionPurpose.Session, attempts[index].Purpose, $"the purpose of attempt {index + 1}");
		}

		IReadOnlyList<ConnectionGuardDecision?> decisions = probe.Decisions;
		ContractCheck.Equal(3, decisions.Count, "the number of answers the guard gave");
		ContractCheck.True(decisions.All(static decision => decision?.Allowed == true), "the guard refused an attempt of a call that it had to allow.");

		IReadOnlyList<(ConnectionAttempt Attempt, ConnectionAttemptOutcome Outcome)> outcomes = probe.Outcomes;
		ContractCheck.Equal(3, outcomes.Count, "the number of outcomes the guard was told");
		for (int index = 0; index < outcomes.Count; index++)
		{
			ContractCheck.True(ReferenceEquals(attempts[index], outcomes[index].Attempt), $"the guard was told about another attempt than attempt {index + 1}.");
		}

		for (int index = 0; index < 2; index++)
		{
			ContractCheck.Equal(ConnectionAttemptResult.Failed, outcomes[index].Outcome.Result, $"how the guard was told that attempt {index + 1} ended");
			ContractCheck.Equal<NetTillerFailureKind?>(NetTillerFailureKind.ConnectFailed, outcomes[index].Outcome.FailureKind, $"the failure kind that the guard was told for attempt {index + 1}");
			ContractCheck.False(outcomes[index].Outcome.IsDeviceRefusal, $"attempt {index + 1} was reported as a refusal by the device, but the device did not answer.");
		}

		ContractCheck.Equal(ConnectionAttemptResult.Connected, outcomes[2].Outcome.Result, "how the guard was told that attempt 3 ended");
		ContractCheck.Equal(3, rig.Transports.Requests.Count, "the number of connects the client made");
		ContractCheck.Equal(1, rig.Leases.Acquired, "the number of leases taken for a call that repeats its connect");
	}
}
