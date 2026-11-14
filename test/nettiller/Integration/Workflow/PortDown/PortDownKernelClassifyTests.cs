// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The rows of the hybrid PortDown suite for a platform whose sessions are slow (Huawei VRP and VRPv8): the complete bounce of <see cref="PortDownKernelRestoreTests"/>, and a port that is up and left alone.
/// </summary>
/// <param name="fixture">The host of this class.</param>
/// <param name="lab">The kernel lab of the assembly.</param>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public abstract class PortDownKernelClassifyTests(KernelPortDownFixture fixture, KernelLabFixture lab) : PortDownKernelRestoreTests(fixture, lab)
{
	/// <summary>Verifies that a port that is up, with its peer up, ends as <c>AlreadyUp</c> and the device is sent no configuration; the kernel shows both ends up.</summary>
	/// <param name="key">The platform.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public async Task AlreadyUp_EndsAsAlreadyUpAndTheKernelIsNotWritten(string key) =>
		await KernelPortScenarios.AlreadyUpAsync(Host, await LabAsync(), PortPlatformCase.For(key), TestContext.Current.CancellationToken);
}
