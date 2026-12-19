// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Contracts;

/// <summary>
/// The scenarios every <see cref="IConnectionGuard"/> must pass, free of any test framework.
/// </summary>
/// <remarks>
/// <para>
/// They run the guard inside a real client, with a scripted device, and check the guard side of the connection guard seam as <see cref="IConnectionGuard"/> documents it: the guard is asked once for every attempt to connect, with the
/// number of the attempt and the most the connect retry allows, and answers each with a decision; a guard that is driven to a refusal refuses by a decision that names a reason code of its own and the kind of refusal that its harness
/// declares, before anything is opened, and judges every device on its own; the guard is told how each attempt that it allowed ended, a connection, a failure, a cancellation, or an attempt that was never made because a later guard
/// refused it, never throws while it learns, and gives back what it held for an attempt whatever the end; the connection that carries the bytes of a file transfer is an attempt of its own; and attempts that overlap are decided
/// independently. A guard that fails while it decides, or answers nothing, is refused with fixed text, and a guard that fails while it learns changes nothing for the caller.
/// </para>
/// <para>
/// Some of what a scenario checks only the client can break (the fixed text of a refusal, also of the refusal for a guard that fails, the release of the lease, the creation of no transport, the order in which the guards are
/// asked, the values of the outcome that the guard is told, and that a failure while it learns changes nothing for the caller): it is checked with the guard in the loop because that is where a registered guard is held to it, and the
/// client has tests of its own for it. The scenarios do not check what is particular to one guard: its limits, its reason codes and how it counts. The set uses no reflection and no test framework, and no
/// wall clock: calls are made to meet at a handshake, the clock of the harness is advanced by hand, and a bound that is left is only there so that a hang fails with a message; the xunit adapter is <c>ConnectionGuardContractTests</c>.
/// </para>
/// <para>
/// <b>A guard answers; it does not throw.</b> The client turns a guard that throws, or answers <see langword="null"/>, into a refusal with the reason code <c>guard.failed</c>, so that a guard that cannot decide fails closed. That is a safety
/// net for a guard that has failed, and the suite does not accept it as the way a guard decides: the guard under test is driven while everything behind it works, and in that state it answers every question with a decision, refuses by
/// answering with <see cref="ConnectionGuardDecision.Deny"/> (a refusal that is thrown reaches the caller with the code <c>guard.failed</c> and not with the code of the guard), and does not throw while it learns. A scenario fails with
/// the name of the member and the type of the exception when a guard throws.
/// </para>
/// </remarks>
public static partial class ConnectionGuardContractScenarios
{
	private const int DEVICES = 4;

	private const string LATER_CODE = "contract.later-refusal";

	private const string FILE_CHANNEL_CODE = "contract.file-channel";

	// The reason code of a call to a gate or to a guard that did not answer within the time bound: one code for both.
	private const string TIMED_OUT_CODE = "governance.timeout";

	private static readonly TimeSpan _bound = TimeSpan.FromSeconds(30);

	private static readonly TimeSpan _retryStep = TimeSpan.FromMilliseconds(100);

	/// <summary>Lists the scenarios of the connection guard contract.</summary>
	/// <value>The scenarios, in the order of the contract: decisions, refusals, what the guard is told and what it gives back, the file channel, concurrency.</value>
	public static IReadOnlyList<ContractScenario<IConnectionGuardContractHarness>> All { get; } =
	[
		new("Evaluate_ForADeviceWithoutHistory_AllowsTheFirstAttempt", "A guard allows the first attempt for a device that it has no history with: the call connects, the guard was asked once about it, with the kind of call, the device, attempt 1 of 1, the purpose and a fingerprint of the credentials, and was told that it connected.", FirstAttemptAsync),
		new("Evaluate_WithTheConnectRetry_IsAskedOnceForEveryAttempt", "With the connect retry on, a guard is asked once for each attempt with its number and the most the retry allows, answers each with a decision, and is told how each attempt ended: the category of the failure of the first two and the connection of the third.", RetryAsync),
		new("Evaluate_WhenDrivenToRefuse_RefusesTheCallBeforeAnythingIsOpened", "A guard that was driven to a refusal refuses the next call to the device with the exception of its kind and fixed text that names its reason code and neither the host nor a credential; no transport is created, the lease is released, and the guard is told nothing about an attempt it refused.", DrivenToRefuseAsync),
		new("Evaluate_WhenItRefuses_NamesItsOwnReasonCodeAndTheKindItDeclares", "A refusal is a decision that names a reason code of its own, not the code of an allowance, and is of the kind that the harness declares; a guard refuses by answering, never by throwing.", RefusalNamesItselfAsync),
		new("Evaluate_ForTwoDevices_JudgesEachOnItsOwn", "A guard that was driven to refuse one device still allows a device that it has no history with, and keeps refusing the first one.", TwoDevicesAsync),
		new("Evaluate_ForAnEndpointAttempt_AllowsItAndLearnsHowItEnded", "A guard allows the first attempt of an endpoint of a protocol, which carries the purpose Endpoint and the key of the protocol, and learns how it ended without throwing.", EndpointAttemptAsync),
		new("Evaluate_AfterTheCommandLineIsRefused_AllowsAnotherProtocolOfTheDevice", "A guard that keeps its state by protocol and was driven to refuse the command line of a device still allows another protocol of that device.", ProtocolsApartAsync),
		new("Observe_AfterEveryAttempt_IsToldHowItEnded", "A guard is told exactly once how each attempt that it allowed ended, with the attempt it was asked about: a connection, a failure with its category, or a failure by the device that refused the credentials, and it never throws while it learns.", ToldHowItEndedAsync),
		new("Observe_WhenTheGuardFailsToLearn_DoesNotChangeTheResultOfTheAttempt", "A guard that fails while it is told an outcome changes nothing for the caller: a connection still returns its result, and a failed connect still ends with its own exception, without the failure of the guard in it.", FailsToLearnAsync),
		new("Observe_WhenALaterGuardRefuses_IsToldNotAttemptedAndGivesBackWhatItHeld", "A guard that allowed an attempt that a later guard refused is told that the attempt was never made, and gives back what it held for it, so the next attempt for the device is not refused because of it.", NotAttemptedAsync),
		new("Observe_WhenTheCallerCancelsWhileALaterGuardDecides_IsToldCancelledAndGivesBackWhatItHeld", "A guard that allowed an attempt that the caller cancelled while a later guard was deciding is told that it was cancelled, and gives back what it held, so the next attempt for the device is not refused because of it.", CancelledWhileDecidingAsync),
		new("Observe_WhenTheCallerCancelsWhileConnecting_IsToldCancelledAndGivesBackWhatItHeld", "A guard that allowed an attempt that the caller cancelled while the device was being connected is told that it was cancelled, and gives back what it held, so the next attempt for the device is not refused because of it.", CancelledWhileConnectingAsync),
		new("Evaluate_WhenAGuardThrowsOrAnswersNothing_RefusesWithFixedText", "A guard behind this one that throws or answers nothing refuses the attempt as busy with the reason code guard.failed and fixed text that holds neither what it threw nor the host nor a credential, and this guard is told that the attempt was never made.", FailsClosedAsync),
		new("Evaluate_WhenALaterGuardNeverAnswers_RefusesAtTheBoundAndGivesBackWhatItHeld", "When the harness sets a time bound, a later guard whose decision never comes does not hold the attempt for ever: the attempt is refused as busy at the bound with the reason code governance.timeout and fixed text, no transport is created, the lease is released, this guard is told that the attempt was never made, and the next call for the device is not refused because of it.", HungLaterGuardAsync),
		new("Evaluate_ForTheFileChannelOfATransfer_IsAskedAfterTheShell", "A transfer that needs a connection of its own for the bytes asks the guard for the shell first and for the file channel next, each as attempt 1 of 1 with the same credentials, and tells it that the shell connected and that the file channel was never made when a later guard refused it.", FileChannelAsync),
		new("Evaluate_ForConcurrentAttemptsAtDifferentDevices_DecidesEachOnItsOwn", "Attempts for different devices that are in flight at the same moment are decided independently: every one is allowed and told that it connected, and a device that was driven to a refusal is refused while the others are in flight.", ConcurrentAsync),
	];

	/// <summary>Finds a scenario by its name.</summary>
	/// <param name="name">The name of the scenario.</param>
	/// <returns>The scenario.</returns>
	/// <exception cref="ArgumentException">There is no scenario of that name.</exception>
	public static ContractScenario<IConnectionGuardContractHarness> Find(string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		foreach (ContractScenario<IConnectionGuardContractHarness> scenario in All)
		{
			if (string.Equals(scenario.Name, name, StringComparison.Ordinal))
			{
				return scenario;
			}
		}

		throw new ArgumentException($"There is no connection guard contract scenario named '{name}'.", nameof(name));
	}

	// A new device for every scenario, so that a guard that keeps its state in a shared store does not see what an earlier run left in it.
	private static string NewDevice(string label) => $"{label}-{Guid.NewGuid():N}.contract.example";

	private static string NameOf(Exception? failure) => failure?.GetType().Name ?? "no exception";

	// The connect retry policy of a client that repeats a connect up to three times after a failure of the connection, with a wait that the scenario advances by hand: 100 milliseconds, doubled up to one second, without jitter.
	// It is the policy of the public seam of the core, so the scenarios need no package: only the loop of the client and the guards under test are involved.
	private sealed class ThreeAttemptsPolicy : IConnectRetryPolicy
	{
		/// <inheritdoc/>
		public int MaxAttempts => 3;

		/// <inheritdoc/>
		public bool IsTransient(Exception exception) =>
			exception is NetTillerException { IsRetriable: true, FailureKind: NetTillerFailureKind.ConnectFailed or NetTillerFailureKind.ConnectTimeout };

		/// <inheritdoc/>
		public TimeSpan DelayAfter(int attempt, Exception failure) =>
			TimeSpan.FromMilliseconds(Math.Min(100 * Math.Pow(2, attempt - 1), 1000));
	}

	// Ends the scenario as not applicable when the harness cannot bring its guard to a refusal.
	private static void RequireRefusal(IConnectionGuardContractHarness harness) =>
		ContractCheck.Requires(harness.Capabilities.CanBeDrivenToRefusal, "The harness says that its guard cannot be driven to a refusal.");

	private static void RequireStatePerProtocol(IConnectionGuardContractHarness harness) =>
		ContractCheck.Requires(harness.Capabilities.KeepsStatePerProtocol, "The harness says that its guard keeps one state for every protocol of a device.");

	// Ends the scenario as not applicable when the guard keeps one state for the whole client and so cannot be held to a judgement of devices apart.
	private static void RequireStatePerDevice(IConnectionGuardContractHarness harness) =>
		ContractCheck.Requires(harness.Capabilities.KeepsStatePerDevice, "The harness says that its guard keeps one state for every device.");

	// Makes a call that connects, within the bound.
	private static Task<(CommandResult? Result, Exception? Failure)> CallAsync(ConnectionGuardContractRig rig, string device, CancellationToken cancellationToken) =>
		ContractCheck.CompletesWithinAsync(rig.CallAsync(device, cancellationToken), _bound, "a call that connects to a device", cancellationToken);

	// Lets the harness bring the guard to a refusal for a device, through the client of the scenario.
	private static Task DriveAsync(IConnectionGuardContractHarness harness, ConnectionGuardContractRig rig, string device, CancellationToken cancellationToken) =>
		ContractCheck.CompletesWithinAsync(harness.DriveToRefusalAsync(new ConnectionGuardContractDriver(rig), device, cancellationToken).AsTask(), _bound, "driving the guard to a refusal", cancellationToken);

	// Fails the scenario when the guard broke a rule that every scenario depends on: it threw, or it answered nothing. The message names the member and the type of the exception, so a guard that refuses by throwing, or fails while
	// it learns, is told what it did.
	private static void ExpectGuardBehaved(ConnectionGuardContractProbe probe)
	{
		IReadOnlyList<(string Member, Exception Failure)> failures = probe.Failures;
		if (failures.Count > 0)
		{
			(string member, Exception failure) = failures[0];
			throw ContractCheck.Fail(string.Equals(member, nameof(IConnectionGuard.EvaluateAsync), StringComparison.Ordinal)
				? $"The guard threw {failure.GetType().Name} from EvaluateAsync: a guard answers with a decision, and refuses with ConnectionGuardDecision.Deny; it never throws."
				: $"The guard threw {failure.GetType().Name} from ObserveAsync, which must not throw: the client logs the failure and goes on, and the guard has not learned the outcome.");
		}

		ContractCheck.False(probe.Decisions.Any(static decision => decision is null), "The guard answered nothing from EvaluateAsync: a guard answers with a decision, never with null.");
	}

	// Asserts that the guard was asked exactly once and returns the attempt.
	private static ConnectionAttempt SingleAttempt(ConnectionGuardContractProbe probe, string subject)
	{
		IReadOnlyList<ConnectionAttempt> attempts = probe.Attempts;
		ContractCheck.Equal(1, attempts.Count, $"the number of times the guard was asked about {subject}");
		return attempts[0];
	}

	// Asserts that the guard was told exactly one outcome and returns it with the attempt that came with it.
	private static (ConnectionAttempt Attempt, ConnectionAttemptOutcome Outcome) SingleOutcome(ConnectionGuardContractProbe probe, string subject)
	{
		IReadOnlyList<(ConnectionAttempt Attempt, ConnectionAttemptOutcome Outcome)> outcomes = probe.Outcomes;
		ContractCheck.Equal(1, outcomes.Count, $"the number of outcomes the guard was told for {subject}");
		return outcomes[0];
	}

	// Asserts that the guard allowed the attempt of a call: a scenario that ends an attempt with a later guard or a cancellation needs the attempt to have got that far.
	private static void ExpectAllowed(ConnectionGuardContractProbe probe, Exception? failure, string subject)
	{
		bool allowed = probe.Decisions.Count > 0 && probe.Decisions[0]?.Allowed == true;
		ContractCheck.True(allowed, $"the guard did not allow the attempt of {subject} (the call ended with {NameOf(failure)}), but it has no history with the device and has to allow it.");
	}

	// Asserts that a call that ended an attempt did not leave the lease behind, and made no connect when it is said to have made none.
	private static void ExpectLeaseReleased(ConnectionGuardContractRig rig, int leases, string subject)
	{
		ContractCheck.Equal(leases, rig.Leases.Acquired, $"the number of leases taken for {subject}");
		ContractCheck.Equal(leases, rig.Leases.Released, $"the number of leases released after {subject}");
	}

	// Waits for the end of a task that was started with a cancelled-by-hand token and returns how the call ended.
	private static Task<(CommandResult? Result, Exception? Failure)> EndOfAsync(Task<(CommandResult? Result, Exception? Failure)> call, string subject, CancellationToken cancellationToken) =>
		ContractCheck.CompletesWithinAsync(call, _bound, subject, cancellationToken);
}
