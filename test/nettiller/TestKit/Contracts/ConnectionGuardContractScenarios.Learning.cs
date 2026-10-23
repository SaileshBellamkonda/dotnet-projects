// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Contracts;

/// <content>The scenarios about what the guard is told: how each attempt ended, a guard that fails while it learns, and the attempts that never ended in a connection.</content>
public static partial class ConnectionGuardContractScenarios
{
	private static async Task ToldHowItEndedAsync(IConnectionGuardContractHarness harness, CancellationToken cancellationToken)
	{
		RequireStatePerDevice(harness);
		string failing = NewDevice("ended-failed");
		string refusing = NewDevice("ended-refused");
		string healthy = NewDevice("ended-connected");
		ConnectionGuardContractProbe probe = new(harness.Guard);
		await using ConnectionGuardContractRig rig = ConnectionGuardContractRig.Create(harness.Clock, [probe]);
		rig.Transports.FailNext(failing, static () => new DeviceConnectionException("The device did not answer."), times: 1);
		rig.Transports.FailNext(refusing, static () => new DeviceAuthenticationException("The device refused the credentials.") { IsDeviceRefusal = true }, times: 1);

		_ = await CallAsync(rig, failing, cancellationToken);
		_ = await CallAsync(rig, refusing, cancellationToken);
		_ = await CallAsync(rig, healthy, cancellationToken);

		ExpectGuardBehaved(probe);
		IReadOnlyList<ConnectionAttempt> attempts = probe.Attempts;
		IReadOnlyList<(ConnectionAttempt Attempt, ConnectionAttemptOutcome Outcome)> outcomes = probe.Outcomes;
		ContractCheck.Equal(3, attempts.Count, "the number of times the guard was asked about three calls to three devices");
		ContractCheck.Equal(3, outcomes.Count, "the number of outcomes the guard was told for three calls it allowed");
		for (int index = 0; index < outcomes.Count; index++)
		{
			ContractCheck.True(ReferenceEquals(attempts[index], outcomes[index].Attempt), $"the guard was told about another attempt than the one it was asked about for call {index + 1}.");
		}

		ConnectionAttemptOutcome failed = outcomes[0].Outcome;
		ContractCheck.Equal(ConnectionAttemptResult.Failed, failed.Result, "how the guard was told that a connect that failed ended");
		ContractCheck.Equal<NetTillerFailureKind?>(NetTillerFailureKind.ConnectFailed, failed.FailureKind, "the failure kind that the guard was told for a connect that failed");
		ContractCheck.False(failed.IsDeviceRefusal, "a connect that failed was reported as a refusal by the device.");

		ConnectionAttemptOutcome refused = outcomes[1].Outcome;
		ContractCheck.Equal(ConnectionAttemptResult.Failed, refused.Result, "how the guard was told that a connect that the device refused ended");
		ContractCheck.Equal<NetTillerFailureKind?>(NetTillerFailureKind.AuthenticationFailed, refused.FailureKind, "the failure kind that the guard was told for a refusal by the device");
		ContractCheck.True(refused.IsDeviceRefusal, "a refusal by the device was not reported as one, so a lockout guard cannot count it.");

		ConnectionAttemptOutcome connected = outcomes[2].Outcome;
		ContractCheck.Equal(ConnectionAttemptResult.Connected, connected.Result, "how the guard was told that a connect that succeeded ended");
		ContractCheck.Null(connected.FailureKind, "the failure kind of a connection");
		ContractCheck.False(connected.IsDeviceRefusal, "a connection was reported as a refusal by the device.");
	}

	private static async Task FailsToLearnAsync(IConnectionGuardContractHarness harness, CancellationToken cancellationToken)
	{
		const string MARKER = "observe-failure-marker-73";
		RequireStatePerDevice(harness);
		string connecting = NewDevice("learning-connected");
		string failing = NewDevice("learning-failed");
		ConnectionGuardContractProbe probe = new(harness.Guard) { ThrowAfterObserving = MARKER };
		await using ConnectionGuardContractRig rig = ConnectionGuardContractRig.Create(harness.Clock, [probe]);
		rig.Transports.FailNext(failing, static () => new DeviceConnectionException("The device did not answer."), times: 1);

		(CommandResult? result, Exception? failure) = await CallAsync(rig, connecting, cancellationToken);

		ExpectGuardBehaved(probe);
		ContractCheck.True(failure is null, $"the call ended with {NameOf(failure)} because the guard failed while it learned that the attempt connected: the failure of a guard that learns must not change the result of the call.");
		ContractCheck.True(result?.Output.Contains(ConnectionGuardContractRig.COMMAND_OUTPUT, StringComparison.Ordinal) == true, "the result of the call was changed because the guard failed while it learned that the attempt connected.");

		(CommandResult? _, Exception? failed) = await CallAsync(rig, failing, cancellationToken);

		ExpectGuardBehaved(probe);
		ContractCheck.True(failed is DeviceConnectionException, $"the call whose connect failed ended with {NameOf(failed)}, but the failure of the connect must reach the caller as it is, also when the guard fails while it learns.");
		ContractCheck.False(Mentions(failed!, MARKER), "the failure of the guard that failed while it learned is part of the failure of the connect.");
		ContractCheck.Equal(2, probe.Outcomes.Count, "the number of outcomes the guard was told for two calls");
	}

	private static async Task NotAttemptedAsync(IConnectionGuardContractHarness harness, CancellationToken cancellationToken)
	{
		string device = NewDevice("not-attempted");
		ConnectionGuardContractProbe probe = new(harness.Guard);
		ConnectionGuardContractStub later = new();
		later.Refuse(LATER_CODE);
		await using ConnectionGuardContractRig rig = ConnectionGuardContractRig.Create(harness.Clock, [probe, later]);

		(CommandResult? _, Exception? refusal) = await CallAsync(rig, device, cancellationToken);

		ExpectGuardBehaved(probe);
		ExpectAllowed(probe, refusal, "the first call");
		ContractCheck.True(refusal is DeviceBusyException busy && busy.Message.Contains(LATER_CODE, StringComparison.Ordinal), $"the call ended with {NameOf(refusal)}, but it had to end with the refusal of the later guard.");
		(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome) = SingleOutcome(probe, "an attempt that a later guard refused");
		ContractCheck.True(ReferenceEquals(SingleAttempt(probe, "the first call"), attempt), "the guard was told about another attempt than the one it was asked about.");
		ContractCheck.Equal(ConnectionAttemptResult.NotAttempted, outcome.Result, "how the guard was told that an attempt that a later guard refused ended");
		ContractCheck.Null(outcome.FailureKind, "the failure kind of an attempt that was never made");
		ContractCheck.False(outcome.IsDeviceRefusal, "an attempt that was never made was reported as a refusal by the device.");
		ContractCheck.Equal(0, rig.Transports.Requests.Count, "the number of connects made for an attempt that a later guard refused");
		ExpectLeaseReleased(rig, 1, "the call that a later guard refused");

		later.Allow();
		(CommandResult? _, Exception? next) = await CallAsync(rig, device, cancellationToken);

		ExpectGuardBehaved(probe);
		ContractCheck.True(next is null, $"the call after an attempt that the guard allowed and that was never made ended with {NameOf(next)}: the guard kept what it held for that attempt.");
	}

	private static async Task CancelledWhileDecidingAsync(IConnectionGuardContractHarness harness, CancellationToken cancellationToken)
	{
		string device = NewDevice("cancelled-deciding");
		ConnectionGuardContractProbe probe = new(harness.Guard);
		ConnectionGuardContractStub later = new();
		TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource never = new(TaskCreationOptions.RunContinuationsAsynchronously);
		later.Decide(async (_, token) =>
		{
			Signal(entered);
			await never.Task.WaitAsync(token).ConfigureAwait(false);
			return ConnectionGuardDecision.Allow();
		});
		await using ConnectionGuardContractRig rig = ConnectionGuardContractRig.Create(harness.Clock, [probe, later]);
		using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

		Task<(CommandResult? Result, Exception? Failure)> call = rig.CallAsync(device, caller.Token);
		await EnteredOrEndedAsync(entered.Task, call, probe, "the later guard being asked", cancellationToken);
		await caller.CancelAsync();
		(CommandResult? _, Exception? cancelled) = await EndOfAsync(call, "the call that the caller cancelled", cancellationToken);

		ExpectGuardBehaved(probe);
		ContractCheck.True(cancelled is OperationCanceledException, $"the call that the caller cancelled ended with {NameOf(cancelled)}, but a cancellation reaches the caller as an OperationCanceledException.");
		(ConnectionAttempt _, ConnectionAttemptOutcome outcome) = SingleOutcome(probe, "an attempt that the caller cancelled");
		ContractCheck.Equal(ConnectionAttemptResult.Cancelled, outcome.Result, "how the guard was told that an attempt that the caller cancelled ended");
		ContractCheck.Equal(0, rig.Transports.Requests.Count, "the number of connects made for an attempt that was cancelled while a later guard decided");
		ExpectLeaseReleased(rig, 1, "the call that the caller cancelled");

		later.Allow();
		(CommandResult? _, Exception? next) = await CallAsync(rig, device, cancellationToken);

		ExpectGuardBehaved(probe);
		ContractCheck.True(next is null, $"the call after an attempt that the caller cancelled ended with {NameOf(next)}: the guard kept what it held for that attempt.");
	}

	private static async Task CancelledWhileConnectingAsync(IConnectionGuardContractHarness harness, CancellationToken cancellationToken)
	{
		string device = NewDevice("cancelled-connecting");
		ConnectionGuardContractProbe probe = new(harness.Guard);
		TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource never = new(TaskCreationOptions.RunContinuationsAsynchronously);
		await using ConnectionGuardContractRig rig = ConnectionGuardContractRig.Create(harness.Clock, [probe]);
		rig.Transports.Hold = async (_, token) =>
		{
			Signal(entered);
			await never.Task.WaitAsync(token).ConfigureAwait(false);
		};
		using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

		Task<(CommandResult? Result, Exception? Failure)> call = rig.CallAsync(device, caller.Token);
		await EnteredOrEndedAsync(entered.Task, call, probe, "the connect being started", cancellationToken);
		await caller.CancelAsync();
		(CommandResult? _, Exception? cancelled) = await EndOfAsync(call, "the call that the caller cancelled", cancellationToken);

		ExpectGuardBehaved(probe);
		ContractCheck.True(cancelled is OperationCanceledException, $"the call that the caller cancelled ended with {NameOf(cancelled)}, but a cancellation reaches the caller as an OperationCanceledException.");
		(ConnectionAttempt _, ConnectionAttemptOutcome outcome) = SingleOutcome(probe, "an attempt that the caller cancelled");
		ContractCheck.Equal(ConnectionAttemptResult.Cancelled, outcome.Result, "how the guard was told that an attempt that the caller cancelled ended");
		ContractCheck.Equal(0, rig.Transports.Transports.Count, "the number of devices opened for a call that was cancelled while it connected");
		ExpectLeaseReleased(rig, 1, "the call that the caller cancelled");

		rig.Transports.Hold = null;
		(CommandResult? _, Exception? next) = await CallAsync(rig, device, cancellationToken);

		ExpectGuardBehaved(probe);
		ContractCheck.True(next is null, $"the call after an attempt that the caller cancelled ended with {NameOf(next)}: the guard kept what it held for that attempt.");
	}

	// Tells the scenario that a call reached the point where it is cancelled.
	private static void Signal(TaskCompletionSource handshake) => _ = handshake.TrySetResult();

	// Waits until a handshake says that a call reached the point where the scenario cancels it, or until the call ended before that: a guard that refused the attempt never lets the call get there, and the scenario
	// says so at once instead of waiting for a signal that cannot come.
	private static async Task EnteredOrEndedAsync(Task entered, Task<(CommandResult? Result, Exception? Failure)> call, ConnectionGuardContractProbe probe, string awaited, CancellationToken cancellationToken)
	{
		Task first = await ContractCheck.CompletesWithinAsync(Task.WhenAny(entered, call), _bound, awaited, cancellationToken);
		if (ReferenceEquals(first, entered))
		{
			return;
		}

		(CommandResult? _, Exception? failure) = await call;
		ExpectGuardBehaved(probe);
		throw ContractCheck.Fail($"the call ended with {NameOf(failure)} before {awaited}, but the guard has no history with the device and has to allow the attempt.");
	}

	// Tells whether a text is in the message of an exception or of one it wraps.
	private static bool Mentions(Exception failure, string text)
	{
		for (Exception? current = failure; current is not null; current = current.InnerException)
		{
			if (current.Message.Contains(text, StringComparison.Ordinal))
			{
				return true;
			}
		}

		return false;
	}
}
