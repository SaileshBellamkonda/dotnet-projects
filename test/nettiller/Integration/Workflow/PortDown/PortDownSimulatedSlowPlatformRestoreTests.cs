// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The complete bounce on the platforms with slow SSH sessions (Huawei VRP and VRPv8 pause several real seconds in every session, VyOS less: a bounce is nine sessions, about 50
/// seconds on the slowest), each on its own device at the same time so that the class costs the slowest platform and not the sum. A platform with an abbreviation is bounced through it with the full
/// name given too (the second is a duplicate), the others through their name.
/// </summary>
/// <param name="fixture">The host of this class.</param>
[Trait("Category", "Slow")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortDownSimulatedSlowPlatformRestoreTests(PortDownFixture fixture) : IClassFixture<PortDownFixture>
{
	private const int TIMEOUT_MILLISECONDS = 600_000;

	private static readonly string[] _slowPlatforms = ["huawei", "huawei_vrpv8", "vyos"];

	private WorkflowIntegrationHost Host => fixture.Host;

	/// <summary>Verifies that a port which is down at the link is bounced and ends as <c>Restored</c> on the platforms with slow drivers, with their ordered configuration lines and commits.</summary>
	/// <returns>A task that completes when every platform has been asserted.</returns>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public Task Restored_OnThePlatformsWhoseDriversPauseInEverySession()
	{
		CancellationToken token = TestContext.Current.CancellationToken;
		return PortDownScenarios.AcrossAsync(
			_slowPlatforms.Select(PortPlatformCase.For),
			platform => platform.ShortName is null ? PortDownScenarios.RestoredAsync(Host, platform, token) : PortDownScenarios.ShortNameAndDuplicateAsync(Host, platform, token));
	}
}
