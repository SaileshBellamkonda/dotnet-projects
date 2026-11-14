// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The hybrid PortDown matrix on a Linux host configured with <c>ip link set</c>: the status text is what the kernel of the node printed (BusyBox <c>ip</c>), not text rendered by the test.
/// </summary>
/// <param name="fixture">The host of this class.</param>
/// <param name="lab">The kernel lab of the assembly.</param>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortDownKernelLinuxTests(KernelPortDownFixture fixture, KernelLabFixture lab) : PortDownKernelBounceTests(fixture, lab)
{
	/// <summary>Verifies that a port the kernel does not have ends as <c>NotFound</c> on the strength of BusyBox's own error line, and nothing is configured.</summary>
	/// <param name="key">The platform.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public async Task NotFound_BusyBoxsOwnErrorLineIsRecognised(string key) =>
		await KernelPortScenarios.NotFoundAsync(Host, await LabAsync(), PortPlatformCase.For(key), TestContext.Current.CancellationToken);

	/// <summary>Gets the platforms of the class.</summary>
	public static new TheoryData<string> Platforms => ["linux"];
}
