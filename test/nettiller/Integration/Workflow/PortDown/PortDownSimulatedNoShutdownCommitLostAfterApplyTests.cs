// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The commit of the no-shutdown is applied and its confirmation lost, on every commit-model platform, each on its own device at the same time: the read-back finds the port up.
/// </summary>
/// <param name="fixture">The host of this class.</param>
[Trait("Category", "Slow")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortDownSimulatedNoShutdownCommitLostAfterApplyTests(PortDownFixture fixture) : IClassFixture<PortDownFixture>
{
	private const int TIMEOUT_MILLISECONDS = 600_000;

	private WorkflowIntegrationHost Host => fixture.Host;

	private static IEnumerable<PortPlatformCase> CommitModelPlatforms => PortPlatformCase.All.Where(static platform => platform.CommitModel && platform.SupportsRemediation && !platform.IsAlias);

	/// <summary>Verifies that a no-shutdown commit applied but never confirmed is reconciled, and the port ends as Restored.</summary>
	/// <returns>A task that completes when every platform has been asserted.</returns>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public Task NoShutdownIsReconciledAndThePortIsRestored()
	{
		CancellationToken token = TestContext.Current.CancellationToken;
		return PortDownScenarios.AcrossAsync(CommitModelPlatforms, platform => PortDownScenarios.CommitLostAfterApplyOnNoShutdownAsync(Host, platform, token));
	}
}
