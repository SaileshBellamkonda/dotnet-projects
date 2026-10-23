// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Contracts;

/// <content>The scenarios about refusals: a guard that is driven to one, the decision it answers with, the devices it judges apart, and a guard that fails while it decides.</content>
public static partial class ConnectionGuardContractScenarios
{
	private static async Task DrivenToRefuseAsync(IConnectionGuardContractHarness harness, CancellationToken cancellationToken)
	{
		RequireRefusal(harness);
		string device = NewDevice("refused");
		ConnectionGuardContractProbe probe = new(harness.Guard);
		await using ConnectionGuardContractRig rig = ConnectionGuardContractRig.Create(harness.Clock, [probe]);
		await DriveAsync(harness, rig, device, cancellationToken);
		int requests = rig.Transports.Requests.Count;
		int leases = rig.Leases.Acquired;
		probe.Clear();

		(CommandResult? result, Exception? failure) = await CallAsync(rig, device, cancellationToken);

		ExpectGuardBehaved(probe);
		ContractCheck.True(failure is not null, $"the call to the device that the guard was driven to refuse was not refused: it {(result is null ? "ended with no result and no exception" : "returned a result")}.");
		ExpectRefusal(harness, failure!, device, probe.Decisions.Count == 1 ? probe.Decisions[0]?.ReasonCode : null);
		ContractCheck.Equal(requests, rig.Transports.Requests.Count, "the number of connects made for a call that the guard refused");
		ContractCheck.Equal(leases + 1, rig.Leases.Acquired, "the number of leases taken for a call that the guard refused");
		ContractCheck.Equal(leases + 1, rig.Leases.Released, "the number of leases released after a call that the guard refused");
		ContractCheck.Equal(0, probe.Outcomes.Count, "the number of outcomes the guard was told for an attempt that it refused");
	}

	private static async Task RefusalNamesItselfAsync(IConnectionGuardContractHarness harness, CancellationToken cancellationToken)
	{
		RequireRefusal(harness);
		string device = NewDevice("refusal-code");
		ConnectionGuardContractProbe probe = new(harness.Guard);
		await using ConnectionGuardContractRig rig = ConnectionGuardContractRig.Create(harness.Clock, [probe]);
		await DriveAsync(harness, rig, device, cancellationToken);
		probe.Clear();

		(CommandResult? result, Exception? failure) = await CallAsync(rig, device, cancellationToken);

		ExpectGuardBehaved(probe);
		ContractCheck.True(failure is not null, $"the call to the device that the guard was driven to refuse was not refused: it {(result is null ? "ended with no result and no exception" : "returned a result")}.");
		ContractCheck.Equal(1, probe.Decisions.Count, "the number of answers the guard gave for the call that it refused");
		ConnectionGuardDecision decision = ContractCheck.NotNull(probe.Decisions[0], "the answer of the guard");
		ContractCheck.False(decision.Allowed, "the guard allowed the attempt of a call that ended with a refusal.");
		ContractCheck.True(
			!string.Equals(decision.ReasonCode, ConnectionGuardDecision.ALLOWED_CODE, StringComparison.Ordinal),
			$"the refusal of the guard carries the reason code '{ConnectionGuardDecision.ALLOWED_CODE}', which is the code of an allowance: a refusal names the reason of its own.");
		ContractCheck.True(
			decision.Refusal == harness.Capabilities.Refusal,
			$"the refusal of the guard is of the kind {decision.Refusal}, but the harness declares {harness.Capabilities.Refusal}.");
	}

	private static async Task TwoDevicesAsync(IConnectionGuardContractHarness harness, CancellationToken cancellationToken)
	{
		RequireRefusal(harness);
		RequireStatePerDevice(harness);
		string refused = NewDevice("refused");
		string other = NewDevice("other");
		ConnectionGuardContractProbe probe = new(harness.Guard);
		await using ConnectionGuardContractRig rig = ConnectionGuardContractRig.Create(harness.Clock, [probe]);
		await DriveAsync(harness, rig, refused, cancellationToken);
		probe.Clear();

		(CommandResult? _, Exception? otherFailure) = await CallAsync(rig, other, cancellationToken);

		ExpectGuardBehaved(probe);
		ContractCheck.True(
			otherFailure is null,
			$"the call to a device that the guard was not driven to refuse ended with {NameOf(otherFailure)}, judged by what the guard learned about another device: a guard judges each device on its own.");

		(CommandResult? _, Exception? againFailure) = await CallAsync(rig, refused, cancellationToken);

		ExpectGuardBehaved(probe);
		ContractCheck.True(againFailure is not null, "the call to the device that the guard was driven to refuse was allowed after a call to another device connected: the guard forgot what it had learned.");
	}

	private static async Task FailsClosedAsync(IConnectionGuardContractHarness harness, CancellationToken cancellationToken)
	{
		const string MARKER = "guard-secret-marker-41";
		string device = NewDevice("fails-closed");
		ConnectionGuardContractProbe probe = new(harness.Guard);
		ConnectionGuardContractStub later = new();
		await using ConnectionGuardContractRig rig = ConnectionGuardContractRig.Create(harness.Clock, [probe, later]);

		(string How, Func<ConnectionAttempt, CancellationToken, ValueTask<ConnectionGuardDecision>> Decide)[] failures =
		[
			("throws", (attempt, _) => throw new InvalidOperationException($"The later guard failed for {attempt.Operation.Host}: {MARKER}.")),
			("answers nothing", (_, _) => ValueTask.FromResult<ConnectionGuardDecision>(null!)),
		];

		int told = 0;
		foreach ((string how, Func<ConnectionAttempt, CancellationToken, ValueTask<ConnectionGuardDecision>> decide) in failures)
		{
			later.Decide(decide);
			(CommandResult? _, Exception? failure) = await CallAsync(rig, device, cancellationToken);

			ExpectGuardBehaved(probe);
			DeviceBusyException busy = failure as DeviceBusyException
				?? throw ContractCheck.Fail($"a later guard that {how} ended the call with {NameOf(failure)}, but the attempt has to be refused with a DeviceBusyException.");
			ContractCheck.True(busy.Message.Contains("reason code: guard.failed", StringComparison.Ordinal), $"the refusal for a later guard that {how} does not name the reason code guard.failed.");
			ContractCheck.False(busy.Message.Contains(MARKER, StringComparison.Ordinal), $"the refusal for a later guard that {how} repeats what the guard threw.");
			ContractCheck.False(busy.Message.Contains(device, StringComparison.Ordinal), $"the refusal for a later guard that {how} names the host.");
			ContractCheck.False(
				busy.Message.Contains(ConnectionGuardContractRig.USER_NAME, StringComparison.Ordinal) || busy.Message.Contains(ConnectionGuardContractRig.PASSWORD, StringComparison.Ordinal),
				$"the refusal for a later guard that {how} names a credential.");
			ContractCheck.Null(busy.InnerException, $"the exception that is chained to the refusal for a later guard that {how}");
			ContractCheck.True(busy.FailureKind == NetTillerFailureKind.DeviceBusy, $"the failure kind of the refusal for a later guard that {how} is {busy.FailureKind}, but a refusal is a DeviceBusy.");

			told++;
			IReadOnlyList<(ConnectionAttempt Attempt, ConnectionAttemptOutcome Outcome)> outcomes = probe.Outcomes;
			ContractCheck.Equal(told, outcomes.Count, $"the number of outcomes the guard was told after a later guard that {how}");
			ContractCheck.Equal(ConnectionAttemptResult.NotAttempted, outcomes[^1].Outcome.Result, $"how the guard was told that an attempt ended when a later guard {how}");
		}

		ContractCheck.Equal(0, rig.Transports.Requests.Count, "the number of connects made for a call that a failing guard refused");
		ExpectLeaseReleased(rig, failures.Length, "a call that a failing guard refused");
		ContractCheck.Equal(0, later.Observations, "the number of outcomes a guard that failed was told: a guard that did not allow an attempt is never told about it");
	}

	// A later guard whose decision never comes is held to the time bound that the harness sets. The stub behind the guard under test never answers and ignores its token, the clock of the harness is advanced by the bound once the stub was asked
	// (the timer of the bound is armed before the guard is called), and the call is refused as busy with the reason code of the bound; the guard under test, which had allowed the attempt, is told that it was never made and gives back what it held.
	private static async Task HungLaterGuardAsync(IConnectionGuardContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Capabilities.CallBound is not null, "The harness sets no time bound on a decision of a guard, so a guard that never answers is not refused at one.");
		TimeSpan bound = harness.Capabilities.CallBound!.Value;
		string device = NewDevice("hung-later-guard");
		ConnectionGuardContractProbe probe = new(harness.Guard);
		ConnectionGuardContractStub later = new();
		TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource<ConnectionGuardDecision> never = new(TaskCreationOptions.RunContinuationsAsynchronously);
		later.Decide((_, _) =>
		{
			Signal(entered);
			return new ValueTask<ConnectionGuardDecision>(never.Task);
		});
		await using ConnectionGuardContractRig rig = ConnectionGuardContractRig.Create(harness.Clock, [probe, later], options => options.GovernanceCallTimeout = bound);

		Task<(CommandResult? Result, Exception? Failure)> call = rig.CallAsync(device, cancellationToken);
		await EnteredOrEndedAsync(entered.Task, call, probe, "the later guard being asked", cancellationToken);
		harness.Clock.Advance(bound);
		(CommandResult? _, Exception? refused) = await EndOfAsync(call, "the call whose later guard never answers", cancellationToken);

		ExpectGuardBehaved(probe);
		DeviceBusyException busy = refused as DeviceBusyException
			?? throw ContractCheck.Fail($"the call whose later guard never answers ended with {NameOf(refused)} at the bound, but the attempt has to be refused with a DeviceBusyException.");
		ContractCheck.True(busy.Message.Contains($"reason code: {TIMED_OUT_CODE}", StringComparison.Ordinal), $"the refusal at the bound does not name the reason code {TIMED_OUT_CODE}.");
		ContractCheck.False(busy.Message.Contains(device, StringComparison.Ordinal), "the refusal at the bound names the host.");
		ContractCheck.False(
			busy.Message.Contains(ConnectionGuardContractRig.USER_NAME, StringComparison.Ordinal) || busy.Message.Contains(ConnectionGuardContractRig.PASSWORD, StringComparison.Ordinal),
			"the refusal at the bound names a credential.");
		ContractCheck.True(busy.FailureKind == NetTillerFailureKind.DeviceBusy, $"the failure kind of the refusal at the bound is {busy.FailureKind}, but a refusal is a DeviceBusy.");
		(ConnectionAttempt _, ConnectionAttemptOutcome outcome) = SingleOutcome(probe, "an attempt that a later guard that never answers refused at the bound");
		ContractCheck.Equal(ConnectionAttemptResult.NotAttempted, outcome.Result, "how the guard was told that an attempt ended when a later guard never answered");
		ContractCheck.Equal(0, rig.Transports.Requests.Count, "the number of connects made for a call whose later guard never answered");
		ExpectLeaseReleased(rig, 1, "a call whose later guard never answered");

		later.Allow();
		(CommandResult? _, Exception? next) = await CallAsync(rig, device, cancellationToken);

		ExpectGuardBehaved(probe);
		ContractCheck.True(next is null, $"the call after an attempt that was refused at the bound ended with {NameOf(next)}: the guard kept what it held for that attempt.");
	}

	// Asserts that a call ended with the refusal of the kind the harness declares, with fixed text that names the reason code the guard answered with and neither the host nor a credential.
	private static void ExpectRefusal(IConnectionGuardContractHarness harness, Exception failure, string device, string? reasonCode)
	{
		string message;
		if (harness.Capabilities.Refusal == ConnectionRefusal.LockedOut)
		{
			DeviceAuthenticationException locked = failure as DeviceAuthenticationException
				?? throw ContractCheck.Fail($"the call to the device that the guard was driven to refuse ended with {NameOf(failure)}, but a refusal as locked out ends a call with a DeviceAuthenticationException.");
			ContractCheck.True(locked.FailureKind == NetTillerFailureKind.LockoutGuard, $"the failure kind of a refusal as locked out is {locked.FailureKind}, but it is a LockoutGuard.");
			ContractCheck.False(locked.IsDeviceRefusal, "a refusal as locked out claims that the device refused the credentials, but the device was not contacted.");
			message = locked.Message;
		}
		else
		{
			DeviceBusyException busy = failure as DeviceBusyException
				?? throw ContractCheck.Fail($"the call to the device that the guard was driven to refuse ended with {NameOf(failure)}, but a refusal as busy ends a call with a DeviceBusyException.");
			ContractCheck.True(busy.FailureKind == NetTillerFailureKind.DeviceBusy, $"the failure kind of a refusal as busy is {busy.FailureKind}, but it is a DeviceBusy.");
			message = busy.Message;
		}

		ContractCheck.True(
			reasonCode is not null && message.Contains($"reason code: {reasonCode}", StringComparison.Ordinal),
			$"the refusal does not name the reason code that the guard answered with ({reasonCode ?? "no answer"}).");
		ContractCheck.False(message.Contains(device, StringComparison.Ordinal), "the refusal names the host of the device.");
		ContractCheck.False(
			message.Contains(ConnectionGuardContractRig.USER_NAME, StringComparison.Ordinal) || message.Contains(ConnectionGuardContractRig.PASSWORD, StringComparison.Ordinal),
			"the refusal names a credential.");
	}
}
