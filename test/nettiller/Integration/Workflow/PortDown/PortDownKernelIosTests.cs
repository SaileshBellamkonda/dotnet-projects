// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The hybrid PortDown matrix on Cisco IOS (and IOS XE, an alias of the IOS profile): the vendor CLI in process, the interface state the real kernel of a lab node.
/// </summary>
/// <param name="fixture">The host of this class.</param>
/// <param name="lab">The kernel lab of the assembly.</param>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortDownKernelIosTests(KernelPortDownFixture fixture, KernelLabFixture lab) : PortDownKernelBounceTests(fixture, lab)
{
	/// <summary>Gets the alias device types of the platform.</summary>
	public static TheoryData<string> Aliases => ["cisco_xe"];

	/// <summary>Verifies that an alias device type resolves to the same profile and bounces the same way over the kernel.</summary>
	/// <param name="key">The alias.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Aliases))]
	public async Task Restored_OnAnAliasDeviceType(string key) =>
		await KernelPortScenarios.RestoredAsync(Host, await LabAsync(), PortPlatformCase.For(key), TestContext.Current.CancellationToken);

	/// <summary>Gets the platforms of the class.</summary>
	public static new TheoryData<string> Platforms => ["cisco_ios"];
}
