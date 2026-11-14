// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The PortDown matrix on FRRouting (<c>vtysh</c>): a line takes effect at once (no commit model, no candidate), and the status text is what a real FRR 10.7.1 printed. <c>eth0</c> is the
/// management interface of a containerlab node (the SSH path), protected by the profile alone: the built-in deny list does not name it. FRR has no abbreviation for an interface name,
/// no err-disabled state, and no detection signature, so those rows do not exist.
/// </summary>
/// <param name="fixture">The host of this class.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortDownSimulatedFrrTests(PortDownFixture fixture) : PortDownSimulatedBounceTests(fixture)
{
	/// <summary>Gets the platforms of the class.</summary>
	public static new TheoryData<string> Platforms => ["frr"];

	/// <summary>Verifies that a subinterface of the management interface (<c>eth0.7</c>) is protected as well: the profile's pattern covers the sub-interfaces of <c>eth0</c>.</summary>
	/// <param name="key">The platform.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public Task SkippedByPolicy_SubinterfaceOfTheManagementInterface(string key) => PortDownScenarios.SkippedByBuiltInDenyListAsync(Host, PortPlatformCase.For(key) with { ProtectedName = "eth0.7" }, TestContext.Current.CancellationToken);
}
