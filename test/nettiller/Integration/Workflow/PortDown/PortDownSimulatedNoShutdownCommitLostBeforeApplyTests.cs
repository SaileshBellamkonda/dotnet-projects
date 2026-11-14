// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The commit of the no-shutdown is lost before the device applied it, on every commit-model platform, each on its own device at the same time: the port has been shut down by then. A commit that never reached the device is read back for the push's whole reconcile window of 60 real seconds, which is why the class is slow.
/// </summary>
/// <param name="fixture">The host of this class.</param>
[Trait("Category", "Slow")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortDownSimulatedNoShutdownCommitLostBeforeApplyTests(PortDownFixture fixture) : IClassFixture<PortDownFixture>
{
	private const int TIMEOUT_MILLISECONDS = 600_000;

	private WorkflowIntegrationHost Host => fixture.Host;

	private static IEnumerable<PortPlatformCase> CommitModelPlatforms => PortPlatformCase.All.Where(static platform => platform.CommitModel && platform.SupportsRemediation && !platform.IsAlias);

	/// <summary>Verifies that a no-shutdown commit lost before the device applied it leaves the port shut down, for an operator.</summary>
	/// <returns>A task that completes when every platform has been asserted.</returns>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public Task PortIsLeftShutDownForAnOperator()
	{
		CancellationToken token = TestContext.Current.CancellationToken;
		return PortDownScenarios.AcrossAsync(CommitModelPlatforms, platform => PortDownScenarios.CommitLostBeforeApplyOnNoShutdownAsync(Host, platform, token));
	}
}
