// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The PortDown matrix on Cisco NX-OS: configuration lines take effect at once.
/// </summary>
/// <param name="fixture">The host of this class.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortDownSimulatedNxOsTests(PortDownFixture fixture) : PortDownSimulatedBounceTests(fixture)
{
	/// <summary>Gets the platforms of the class.</summary>
	public static new TheoryData<string> Platforms => ["cisco_nxos"];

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
}
