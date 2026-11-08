// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// The PortDown matrix on Huawei VRP. The driver needs several real seconds for every SSH session, so the class runs the scenarios that depend on the vendor (wording, error text) once each; the complete bounce of the platform runs in <see cref="PortDownSimulatedSlowPlatformRestoreTests"/>, and the scenarios that only exercise the orchestration (still down, flapping, recovery without action, the policy lists) run on the fast platforms.
/// </summary>
/// <param name="fixture">The host of this class.</param>
[Trait("Category", "Slow")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortDownSimulatedHuaweiTests(PortDownFixture fixture) : PortDownSimulatedCoreTests(fixture)
{
	/// <summary>Gets the platforms of the class.</summary>
	public static new TheoryData<string> Platforms => ["huawei"];

	/// <summary>Gets the alias device types of the platform.</summary>
	public static TheoryData<string> Aliases => ["huawei_vrp"];

	/// <summary>Verifies that a port the platform shut down for a violation ends as <c>ErrDisabled</c> for an operator and is never bounced.</summary>
	/// <param name="key">The platform.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public Task ErrDisabled_IsLeftForAnOperator(string key) => PortDownScenarios.ErrDisabledAsync(Host, PortPlatformCase.For(key), TestContext.Current.CancellationToken);

	/// <summary>Verifies that an alias device type resolves to the same profile.</summary>
	/// <param name="key">The alias.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Aliases))]
	public Task AlreadyUp_OnAnAliasDeviceType(string key) => PortDownScenarios.AlreadyUpAsync(Host, PortPlatformCase.For(key), TestContext.Current.CancellationToken);
}
