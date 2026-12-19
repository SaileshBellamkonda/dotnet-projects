// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Testing.Contracts;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.TestKit.Adapters;

/// <summary>
/// The xunit entry point of <see cref="ConnectionGuardContractScenarios"/>: derive a test class in the test project of an <see cref="IConnectionGuard"/> implementation, supply its harness, and every scenario of the
/// connection guard contract runs against that guard as a test of the same name.
/// </summary>
/// <remarks>
/// A scenario that does not apply to the guard (the harness says it cannot be driven to a refusal, or keeps one state for every device) is reported as skipped with the reason. Every test has a time limit, because a scenario
/// that makes calls on several threads is bounded only to turn a hang into a message.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public abstract class ConnectionGuardContractTests
{
	/// <summary>Creates the harness of the implementation under test for one scenario.</summary>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the harness; it is disposed after the scenario.</returns>
	protected abstract ValueTask<IConnectionGuardContractHarness> CreateHarnessAsync();

	/// <summary>A guard allows the first attempt for a device that it has no history with: the call connects, the guard was asked once about it, with the kind of call, the device, attempt 1 of 1, the purpose and a fingerprint of the credentials, and was told that it connected.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact(Timeout = 120_000)]
	public Task Evaluate_ForADeviceWithoutHistory_AllowsTheFirstAttempt() => RunAsync(nameof(Evaluate_ForADeviceWithoutHistory_AllowsTheFirstAttempt), TestContext.Current.CancellationToken);

	/// <summary>With the connect retry on, a guard is asked once for each attempt with its number and the most the retry allows, answers each with a decision, and is told how each attempt ended: the category of the failure of the first two and the connection of the third.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact(Timeout = 120_000)]
	public Task Evaluate_WithTheConnectRetry_IsAskedOnceForEveryAttempt() => RunAsync(nameof(Evaluate_WithTheConnectRetry_IsAskedOnceForEveryAttempt), TestContext.Current.CancellationToken);

	/// <summary>A guard that was driven to a refusal refuses the next call to the device with the exception of its kind and fixed text that names its reason code and neither the host nor a credential; no transport is created, the lease is released, and the guard is told nothing about an attempt it refused.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact(Timeout = 120_000)]
	public Task Evaluate_WhenDrivenToRefuse_RefusesTheCallBeforeAnythingIsOpened() => RunAsync(nameof(Evaluate_WhenDrivenToRefuse_RefusesTheCallBeforeAnythingIsOpened), TestContext.Current.CancellationToken);

	/// <summary>A refusal is a decision that names a reason code of its own, not the code of an allowance, and is of the kind that the harness declares; a guard refuses by answering, never by throwing.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact(Timeout = 120_000)]
	public Task Evaluate_WhenItRefuses_NamesItsOwnReasonCodeAndTheKindItDeclares() => RunAsync(nameof(Evaluate_WhenItRefuses_NamesItsOwnReasonCodeAndTheKindItDeclares), TestContext.Current.CancellationToken);

	/// <summary>A guard that was driven to refuse one device still allows a device that it has no history with, and keeps refusing the first one.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact(Timeout = 120_000)]
	public Task Evaluate_ForTwoDevices_JudgesEachOnItsOwn() => RunAsync(nameof(Evaluate_ForTwoDevices_JudgesEachOnItsOwn), TestContext.Current.CancellationToken);

	/// <summary>A guard allows the first attempt of an endpoint of a protocol and learns how it ended.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact(Timeout = 120_000)]
	public Task Evaluate_ForAnEndpointAttempt_AllowsItAndLearnsHowItEnded() => RunAsync(nameof(Evaluate_ForAnEndpointAttempt_AllowsItAndLearnsHowItEnded), TestContext.Current.CancellationToken);

	/// <summary>A guard that keeps its state by protocol refuses one protocol of a device without refusing another.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact(Timeout = 120_000)]
	public Task Evaluate_AfterTheCommandLineIsRefused_AllowsAnotherProtocolOfTheDevice() => RunAsync(nameof(Evaluate_AfterTheCommandLineIsRefused_AllowsAnotherProtocolOfTheDevice), TestContext.Current.CancellationToken);

	/// <summary>A guard is told exactly once how each attempt that it allowed ended, with the attempt it was asked about: a connection, a failure with its category, or a failure by the device that refused the credentials, and it never throws while it learns.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact(Timeout = 120_000)]
	public Task Observe_AfterEveryAttempt_IsToldHowItEnded() => RunAsync(nameof(Observe_AfterEveryAttempt_IsToldHowItEnded), TestContext.Current.CancellationToken);

	/// <summary>A guard that fails while it is told an outcome changes nothing for the caller: a connection still returns its result, and a failed connect still ends with its own exception, without the failure of the guard in it.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact(Timeout = 120_000)]
	public Task Observe_WhenTheGuardFailsToLearn_DoesNotChangeTheResultOfTheAttempt() => RunAsync(nameof(Observe_WhenTheGuardFailsToLearn_DoesNotChangeTheResultOfTheAttempt), TestContext.Current.CancellationToken);

	/// <summary>A guard that allowed an attempt that a later guard refused is told that the attempt was never made, and gives back what it held for it, so the next attempt for the device is not refused because of it.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact(Timeout = 120_000)]
	public Task Observe_WhenALaterGuardRefuses_IsToldNotAttemptedAndGivesBackWhatItHeld() => RunAsync(nameof(Observe_WhenALaterGuardRefuses_IsToldNotAttemptedAndGivesBackWhatItHeld), TestContext.Current.CancellationToken);

	/// <summary>A guard that allowed an attempt that the caller cancelled while a later guard was deciding is told that it was cancelled, and gives back what it held, so the next attempt for the device is not refused because of it.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact(Timeout = 120_000)]
	public Task Observe_WhenTheCallerCancelsWhileALaterGuardDecides_IsToldCancelledAndGivesBackWhatItHeld() => RunAsync(nameof(Observe_WhenTheCallerCancelsWhileALaterGuardDecides_IsToldCancelledAndGivesBackWhatItHeld), TestContext.Current.CancellationToken);

	/// <summary>A guard that allowed an attempt that the caller cancelled while the device was being connected is told that it was cancelled, and gives back what it held, so the next attempt for the device is not refused because of it.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact(Timeout = 120_000)]
	public Task Observe_WhenTheCallerCancelsWhileConnecting_IsToldCancelledAndGivesBackWhatItHeld() => RunAsync(nameof(Observe_WhenTheCallerCancelsWhileConnecting_IsToldCancelledAndGivesBackWhatItHeld), TestContext.Current.CancellationToken);

	/// <summary>A guard behind this one that throws or answers nothing refuses the attempt as busy with the reason code guard.failed and fixed text that holds neither what it threw nor the host nor a credential, and this guard is told that the attempt was never made.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact(Timeout = 120_000)]
	public Task Evaluate_WhenAGuardThrowsOrAnswersNothing_RefusesWithFixedText() => RunAsync(nameof(Evaluate_WhenAGuardThrowsOrAnswersNothing_RefusesWithFixedText), TestContext.Current.CancellationToken);

	/// <summary>When the harness sets a time bound, a later guard whose decision never comes does not hold the attempt for ever: the attempt is refused as busy at the bound with the reason code governance.timeout and fixed text, no transport is created, the lease is released, this guard is told that the attempt was never made, and the next call for the device is not refused because of it.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact(Timeout = 120_000)]
	public Task Evaluate_WhenALaterGuardNeverAnswers_RefusesAtTheBoundAndGivesBackWhatItHeld() => RunAsync(nameof(Evaluate_WhenALaterGuardNeverAnswers_RefusesAtTheBoundAndGivesBackWhatItHeld), TestContext.Current.CancellationToken);

	/// <summary>A transfer that needs a connection of its own for the bytes asks the guard for the shell first and for the file channel next, each as attempt 1 of 1 with the same credentials, and tells it that the shell connected and that the file channel was never made when a later guard refused it.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact(Timeout = 120_000)]
	public Task Evaluate_ForTheFileChannelOfATransfer_IsAskedAfterTheShell() => RunAsync(nameof(Evaluate_ForTheFileChannelOfATransfer_IsAskedAfterTheShell), TestContext.Current.CancellationToken);

	/// <summary>Attempts for different devices that are in flight at the same moment are decided independently: every one is allowed and told that it connected, and a device that was driven to a refusal is refused while the others are in flight.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact(Timeout = 120_000)]
	public Task Evaluate_ForConcurrentAttemptsAtDifferentDevices_DecidesEachOnItsOwn() => RunAsync(nameof(Evaluate_ForConcurrentAttemptsAtDifferentDevices_DecidesEachOnItsOwn), TestContext.Current.CancellationToken);

	private async Task RunAsync(string name, CancellationToken cancellationToken)
	{
		ContractScenario<IConnectionGuardContractHarness> scenario = ConnectionGuardContractScenarios.Find(name);
		await using IConnectionGuardContractHarness harness = await CreateHarnessAsync();

		try
		{
			await scenario.RunAsync(harness, cancellationToken);
		}
		catch (ContractNotApplicableException notApplicable)
		{
			Assert.Skip(notApplicable.Message);
		}
	}
}
