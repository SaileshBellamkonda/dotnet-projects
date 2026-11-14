// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The scenarios of the PortDown simulation matrix that run a complete bounce (restoring the port, a port that stays down, a flap, a recovery of its own, the allow and deny
/// lists), on top of those of <see cref="PortDownSimulatedCoreTests"/>. A SSH session costs a fraction of a second on most platforms, so these run on the fast ones; the platforms whose
/// drivers pause for seconds in every session run the bounce once, in their own class.
/// </summary>
/// <param name="fixture">The host of this class.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public abstract class PortDownSimulatedBounceTests(PortDownFixture fixture) : PortDownSimulatedCoreTests(fixture)
{
	/// <summary>Verifies that a port which is down at the link is bounced and ends as <c>Restored</c>, with the ordered configuration lines of the platform and its commits.</summary>
	/// <param name="key">The platform.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public Task Restored_SendsTheShutdownLinesThenTheNoShutdownLines(string key) => PortDownScenarios.RestoredAsync(Host, PortPlatformCase.For(key), TestContext.Current.CancellationToken);

	/// <summary>Verifies that a port which stays down after the bounce ends as <c>StillDown</c> after the one attempt it was given.</summary>
	/// <param name="key">The platform.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public Task StillDown_EndsAfterTheAttemptItWasGiven(string key) => PortDownScenarios.StillDownAsync(Host, PortPlatformCase.For(key), TestContext.Current.CancellationToken);

	/// <summary>Verifies that a port that drops again while the stabilization period runs ends as <c>Flapping</c> (the test drops it when the history shows that timer).</summary>
	/// <param name="key">The platform.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public Task Flapping_PortDropsAgainDuringTheStabilizationPeriod(string key) => PortDownScenarios.FlappingAsync(Host, PortPlatformCase.For(key), TestContext.Current.CancellationToken);

	/// <summary>Verifies that a port that comes back during the hold-down ends as <c>RecoveredWithoutAction</c> (the test brings it up when the history shows that timer).</summary>
	/// <param name="key">The platform.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public Task RecoveredWithoutAction_PortComesBackDuringTheHoldDown(string key) => PortDownScenarios.RecoveredWithoutActionAsync(Host, PortPlatformCase.For(key), TestContext.Current.CancellationToken);

	/// <summary>Verifies that a deny pattern of the caller keeps a port from being bounced and from being planned.</summary>
	/// <param name="key">The platform.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public Task SkippedByPolicy_DenyPatternOfTheCaller(string key) => PortDownScenarios.SkippedByDenyPatternAsync(Host, PortPlatformCase.For(key), TestContext.Current.CancellationToken);

	/// <summary>Verifies that a port no allow pattern of the caller matches is not bounced.</summary>
	/// <param name="key">The platform.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public Task SkippedByPolicy_AllowListThatDoesNotMatch(string key) => PortDownScenarios.SkippedByAllowListMissAsync(Host, PortPlatformCase.For(key), TestContext.Current.CancellationToken);
}
