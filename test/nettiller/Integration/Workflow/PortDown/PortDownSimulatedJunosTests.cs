// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The PortDown matrix on Juniper Junos, a commit-model platform with a shared candidate configuration (so it needs an explicit opt-in). Junos has no abbreviation for a physical port.
/// </summary>
/// <param name="fixture">The host of this class.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortDownSimulatedJunosTests(PortDownFixture fixture) : PortDownSimulatedBounceTests(fixture)
{
	/// <summary>Gets the platforms of the class.</summary>
	public static new TheoryData<string> Platforms => ["juniper_junos"];

	/// <summary>Gets the alias device types of the platform.</summary>
	public static TheoryData<string> Aliases => ["juniper"];

	/// <summary>Verifies that Junos, whose candidate configuration is shared, is not bounced without the explicit opt-in and that a dry run still plans the commands.</summary>
	/// <param name="key">The platform.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public Task SkippedRequiresOptIn_SharedCandidateNeedsTheOptIn(string key) => PortDownScenarios.SkippedRequiresOptInAsync(Host, PortPlatformCase.For(key), TestContext.Current.CancellationToken);

	/// <summary>Verifies that an alias device type resolves to the same profile and bounces the same way.</summary>
	/// <param name="key">The alias.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Aliases))]
	public Task Restored_OnAnAliasDeviceType(string key) => PortDownScenarios.RestoredAsync(Host, PortPlatformCase.For(key), TestContext.Current.CancellationToken);
}
