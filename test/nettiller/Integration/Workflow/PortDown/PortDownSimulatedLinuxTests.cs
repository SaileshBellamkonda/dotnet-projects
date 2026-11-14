// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The PortDown matrix on a Linux host, configured with <c>ip link set</c>. The driver has no default error pattern and the host is never bounced without an allow pattern.
/// </summary>
/// <param name="fixture">The host of this class.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortDownSimulatedLinuxTests(PortDownFixture fixture) : PortDownSimulatedBounceTests(fixture)
{
	/// <summary>Gets the platforms of the class.</summary>
	public static new TheoryData<string> Platforms => ["linux"];

	/// <summary>Verifies that a Linux host is never bounced unless the caller names the interface in an allow pattern.</summary>
	/// <param name="key">The platform.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public Task SkippedByPolicy_LinuxNeedsAnExplicitAllowPattern(string key) => PortDownScenarios.SkippedWithoutExplicitAllowAsync(Host, PortPlatformCase.For(key), TestContext.Current.CancellationToken);
}
