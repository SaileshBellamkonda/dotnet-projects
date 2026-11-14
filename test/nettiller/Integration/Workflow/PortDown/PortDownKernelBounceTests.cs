// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The full set of rows of the hybrid PortDown suite, for the platforms with fast sessions: classification of a port that is up, shut down by somebody and genuinely down, diagnosis, a port that stays
/// down, a flap, and a recovery of its own, on top of those of <see cref="PortDownKernelClassifyTests"/>. The remote fault is the peer end of the veth link, on the other node.
/// </summary>
/// <param name="fixture">The host of this class.</param>
/// <param name="lab">The kernel lab of the assembly.</param>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public abstract class PortDownKernelBounceTests(KernelPortDownFixture fixture, KernelLabFixture lab) : PortDownKernelClassifyTests(fixture, lab)
{
	/// <summary>Verifies that a port somebody shut down ends as <c>SkippedAdminDown</c> and is left as found: the kernel still shows it administratively down.</summary>
	/// <param name="key">The platform.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public async Task SkippedAdminDown_LeavesThePortAsFoundInTheKernel(string key) =>
		await KernelPortScenarios.SkippedAdminDownAsync(Host, await LabAsync(), PortPlatformCase.For(key), TestContext.Current.CancellationToken);

	/// <summary>Verifies that diagnosis only ends as <c>Diagnosed</c> for a port that is genuinely down, runs the catalog's diagnostic commands for it, in order, and leaves the kernel as it was.</summary>
	/// <param name="key">The platform.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public async Task Diagnosed_RunsTheCatalogsDiagnosticCommandsAndLeavesTheKernelAlone(string key) =>
		await KernelPortScenarios.DiagnosedAsync(Host, await LabAsync(), PortPlatformCase.For(key), TestContext.Current.CancellationToken);

	/// <summary>Verifies that a port whose peer stays down ends as <c>StillDown</c> after the one attempt it was given; the kernel was told down then up and shows no carrier.</summary>
	/// <param name="key">The platform.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public async Task StillDown_WhenThePeerStaysDown_EndsAfterTheAttemptItWasGiven(string key) =>
		await KernelPortScenarios.StillDownAsync(Host, await LabAsync(), PortPlatformCase.For(key), TestContext.Current.CancellationToken);

	/// <summary>Verifies that a port whose peer drops again while the stabilization period runs ends as <c>Flapping</c> (the test takes the peer down when the history shows that timer).</summary>
	/// <param name="key">The platform.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public async Task Flapping_WhenThePeerDropsDuringTheStabilizationPeriod(string key) =>
		await KernelPortScenarios.FlappingAsync(Host, await LabAsync(), PortPlatformCase.For(key), TestContext.Current.CancellationToken);

	/// <summary>Verifies that a port whose peer comes back during the hold-down ends as <c>RecoveredWithoutAction</c> (the test brings the peer up when the history shows that timer).</summary>
	/// <param name="key">The platform.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public async Task RecoveredWithoutAction_WhenThePeerComesBackDuringTheHoldDown(string key) =>
		await KernelPortScenarios.RecoveredWithoutActionAsync(Host, await LabAsync(), PortPlatformCase.For(key), TestContext.Current.CancellationToken);
}
