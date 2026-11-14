// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The rows of the hybrid PortDown suite on Cisco IOS, run against a fake kernel (<see cref="FakeIpKernel"/>) instead of a containerlab lab: the same rig, state, scenarios and assertions, so the plumbing of the suite (arranging a condition through the peer, the cached snapshot and the synchronous writes, reacting to the no-shutdown and to the timers of the history, the assertions on the final status of both ends) is proven without a containerlab lab (these classes still start the PostgreSQL container of the workflow store, so they need a Docker engine like every test of the project). The live twin is <see cref="PortDownKernelIosTests"/>.
/// </summary>
/// <param name="fixture">The host of this class.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortDownKernelFakeIosTests(PortDownFixture fixture) : IClassFixture<PortDownFixture>
{
	private const int TIMEOUT_MILLISECONDS = 180_000;

	/// <summary>Verifies the already-up row over the fake kernel.</summary>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public Task AlreadyUp_EndsAsAlreadyUpAndTheKernelIsNotWritten() =>
		KernelPortScenarios.AlreadyUpAsync(fixture.Host, FakeIpKernel.Lab(1).AsLab(1), PortPlatformCase.For("cisco_ios"), TestContext.Current.CancellationToken);

	/// <summary>Verifies the shut-down-by-somebody row over the fake kernel.</summary>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public Task SkippedAdminDown_LeavesThePortAsFoundInTheKernel() =>
		KernelPortScenarios.SkippedAdminDownAsync(fixture.Host, FakeIpKernel.Lab(1).AsLab(1), PortPlatformCase.For("cisco_ios"), TestContext.Current.CancellationToken);

	/// <summary>Verifies the diagnosis row over the fake kernel.</summary>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public Task Diagnosed_RunsTheCatalogsDiagnosticCommandsAndLeavesTheKernelAlone() =>
		KernelPortScenarios.DiagnosedAsync(fixture.Host, FakeIpKernel.Lab(1).AsLab(1), PortPlatformCase.For("cisco_ios"), TestContext.Current.CancellationToken);

	/// <summary>Verifies the still-down row over the fake kernel.</summary>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public Task StillDown_WhenThePeerStaysDown_EndsAfterTheAttemptItWasGiven() =>
		KernelPortScenarios.StillDownAsync(fixture.Host, FakeIpKernel.Lab(1).AsLab(1), PortPlatformCase.For("cisco_ios"), TestContext.Current.CancellationToken);

	/// <summary>Verifies the restored row over the fake kernel: the peer comes up when the no-shutdown has reached the kernel.</summary>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public Task Restored_WhenThePeerComesUpDuringRecovery_TheKernelShowsBothEndsUp() =>
		KernelPortScenarios.RestoredAsync(fixture.Host, FakeIpKernel.Lab(1).AsLab(1), PortPlatformCase.For("cisco_ios"), TestContext.Current.CancellationToken);

	/// <summary>Verifies the flapping row over the fake kernel: the peer drops on the stabilization timer.</summary>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public Task Flapping_WhenThePeerDropsDuringTheStabilizationPeriod() =>
		KernelPortScenarios.FlappingAsync(fixture.Host, FakeIpKernel.Lab(1).AsLab(1), PortPlatformCase.For("cisco_ios"), TestContext.Current.CancellationToken);

	/// <summary>Verifies the recovery-of-its-own row over the fake kernel: the peer comes up on the hold-down timer.</summary>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public Task RecoveredWithoutAction_WhenThePeerComesBackDuringTheHoldDown() =>
		KernelPortScenarios.RecoveredWithoutActionAsync(fixture.Host, FakeIpKernel.Lab(1).AsLab(1), PortPlatformCase.For("cisco_ios"), TestContext.Current.CancellationToken);
}
