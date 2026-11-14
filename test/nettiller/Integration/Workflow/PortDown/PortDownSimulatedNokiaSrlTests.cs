// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The PortDown matrix on Nokia SR Linux, a commit-model platform whose candidate is private: a change is a <c>set</c> in the private candidate that <c>commit stay</c> activates. The
/// status text is what a real SR Linux 26.7.2 printed. SR Linux has no abbreviation for an interface name, no err-disabled state, and no detection signature, so those rows do not exist;
/// the commit-lost rows run in the classes that take every commit-model platform.
/// </summary>
/// <param name="fixture">The host of this class.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortDownSimulatedNokiaSrlTests(PortDownFixture fixture) : PortDownSimulatedBounceTests(fixture)
{
	/// <summary>Gets the platforms of the class.</summary>
	public static new TheoryData<string> Platforms => ["nokia_srl"];

	/// <summary>
	/// Verifies that <c>system0</c>, the system loopback of the node, is protected by the profile's own pattern (the built-in deny list names <c>mgmt0</c> but not <c>system0</c>), even where an allow
	/// pattern would let it.
	/// </summary>
	/// <param name="key">The platform.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public Task SkippedByPolicy_ProfilePatternProtectsTheSystemLoopback(string key) => PortDownScenarios.SkippedByBuiltInDenyListAsync(Host, PortPlatformCase.For(key) with { ProtectedName = "system0" }, TestContext.Current.CancellationToken);
}
