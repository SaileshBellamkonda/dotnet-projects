// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The commit-model rows of the hybrid PortDown suite (IOS XR, Junos), run against a fake kernel: the commit is what runs <c>ip link set</c>, and a commit whose confirmation is lost is found in effect by the read-back. The live twins are <see cref="PortDownKernelXrTests"/> and <see cref="PortDownKernelJunosTests"/>.
/// </summary>
/// <param name="fixture">The host of this class.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortDownKernelFakeCommitModelTests(PortDownFixture fixture) : IClassFixture<PortDownFixture>
{
	private const int TIMEOUT_MILLISECONDS = 180_000;

	/// <summary>Verifies the bounce of a commit-model platform over the fake kernel.</summary>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public Task Restored_OnIosXr_TheCommitWritesTheKernel() =>
		KernelPortScenarios.RestoredAsync(fixture.Host, FakeIpKernel.Lab(1).AsLab(1), PortPlatformCase.For("cisco_xr"), TestContext.Current.CancellationToken);

	/// <summary>Verifies the reconcile path over the fake kernel.</summary>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public Task CommitLostAfterApply_OnIosXr_TheReadBackFindsTheShutdownInEffect() =>
		KernelPortScenarios.CommitLostAfterApplyOnShutdownAsync(fixture.Host, FakeIpKernel.Lab(1).AsLab(1), PortPlatformCase.For("cisco_xr"), TestContext.Current.CancellationToken);

	/// <summary>Verifies the bounce of a shared-candidate platform over the fake kernel.</summary>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public Task Restored_OnJunos_WithTheOptIn() =>
		KernelPortScenarios.RestoredAsync(fixture.Host, FakeIpKernel.Lab(1).AsLab(1), PortPlatformCase.For("juniper_junos"), TestContext.Current.CancellationToken);
}
