// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The hybrid PortDown matrix on Cisco IOS XR, a commit-model platform: the commit is what runs <c>ip link set</c> on the node.
/// </summary>
/// <param name="fixture">The host of this class.</param>
/// <param name="lab">The kernel lab of the assembly.</param>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortDownKernelXrTests(KernelPortDownFixture fixture, KernelLabFixture lab) : PortDownKernelBounceTests(fixture, lab)
{
	/// <summary>Verifies that a shutdown whose commit is applied but not confirmed (the connection drops) is found in effect by the read-back of the real kernel, and the bounce goes on to <c>Restored</c>.</summary>
	/// <param name="key">The platform.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public async Task CommitLostAfterApply_TheReadBackOfTheKernelFindsTheShutdownInEffect(string key) =>
		await KernelPortScenarios.CommitLostAfterApplyOnShutdownAsync(Host, await LabAsync(), PortPlatformCase.For(key), TestContext.Current.CancellationToken);

	/// <summary>Gets the platforms of the class.</summary>
	public static new TheoryData<string> Platforms => ["cisco_xr"];
}
