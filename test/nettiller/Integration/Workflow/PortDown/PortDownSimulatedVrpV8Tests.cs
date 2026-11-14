// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The PortDown matrix on Huawei VRPv8, a commit-model platform. Like VRP, its driver needs several real seconds for every SSH session, so the class runs the vendor-dependent scenarios once each; the complete bounce runs in <see cref="PortDownSimulatedSlowPlatformRestoreTests"/>.
/// </summary>
/// <param name="fixture">The host of this class.</param>
[Trait("Category", "Slow")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortDownSimulatedVrpV8Tests(PortDownFixture fixture) : PortDownSimulatedCoreTests(fixture)
{
	/// <summary>Gets the platforms of the class.</summary>
	public static new TheoryData<string> Platforms => ["huawei_vrpv8"];

	/// <summary>Verifies that a port the platform shut down for a violation ends as <c>ErrDisabled</c> for an operator and is never bounced.</summary>
	/// <param name="key">The platform.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public Task ErrDisabled_IsLeftForAnOperator(string key) => PortDownScenarios.ErrDisabledAsync(Host, PortPlatformCase.For(key), TestContext.Current.CancellationToken);
}
