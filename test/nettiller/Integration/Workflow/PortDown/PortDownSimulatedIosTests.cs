// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The PortDown matrix on Cisco IOS (and IOS XE, an alias of the IOS profile): configuration lines take effect at once.
/// </summary>
/// <param name="fixture">The host of this class.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortDownSimulatedIosTests(PortDownFixture fixture) : PortDownSimulatedBounceTests(fixture)
{
	/// <summary>Gets the platforms of the class.</summary>
	public static new TheoryData<string> Platforms => ["cisco_ios"];

	/// <summary>Gets the alias device types of the platform.</summary>
	public static TheoryData<string> Aliases => ["cisco_xe"];

	/// <summary>Verifies that a port the platform shut down for a violation ends as <c>ErrDisabled</c> for an operator and is never bounced.</summary>
	/// <param name="key">The platform.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public Task ErrDisabled_IsLeftForAnOperator(string key) => PortDownScenarios.ErrDisabledAsync(Host, PortPlatformCase.For(key), TestContext.Current.CancellationToken);

	/// <summary>Verifies that the abbreviation of a port name is accepted, that the commands carry the name as supplied, and that the full name given too is reported as <c>Duplicate</c>.</summary>
	/// <param name="key">The platform.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public Task ShortNameAndDuplicate_SecondNameOfThePortIsNotProcessed(string key) => PortDownScenarios.ShortNameAndDuplicateAsync(Host, PortPlatformCase.For(key), TestContext.Current.CancellationToken);

	/// <summary>Verifies that an alias device type resolves to the same profile and bounces the same way.</summary>
	/// <param name="key">The alias.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Aliases))]
	public Task Restored_OnAnAliasDeviceType(string key) => PortDownScenarios.RestoredAsync(Host, PortPlatformCase.For(key), TestContext.Current.CancellationToken);
}
