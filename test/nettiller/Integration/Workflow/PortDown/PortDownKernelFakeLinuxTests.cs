// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The rows of the hybrid PortDown suite on a Linux host, run against a fake kernel: the status text is the kernel's own <c>ip link show</c> (here the fake's, pinned to a real node's) passed through the simulated shell. The live twin is <see cref="PortDownKernelLinuxTests"/>.
/// </summary>
/// <param name="fixture">The host of this class.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortDownKernelFakeLinuxTests(PortDownFixture fixture) : IClassFixture<PortDownFixture>
{
	private const int TIMEOUT_MILLISECONDS = 180_000;

	/// <summary>Verifies the bounce over the fake kernel with the kernel's text as the status.</summary>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public Task Restored_TheStatusIsTheKernelsOwnText() =>
		KernelPortScenarios.RestoredAsync(fixture.Host, FakeIpKernel.Lab(1).AsLab(1), PortPlatformCase.For("linux"), TestContext.Current.CancellationToken);

	/// <summary>Verifies the diagnosis row over the fake kernel.</summary>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public Task Diagnosed_TheStatusCommandIsAnsweredByTheKernel() =>
		KernelPortScenarios.DiagnosedAsync(fixture.Host, FakeIpKernel.Lab(1).AsLab(1), PortPlatformCase.For("linux"), TestContext.Current.CancellationToken);

	/// <summary>Verifies that the error line of a missing interface, as the kernel prints it, ends as not found.</summary>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public Task NotFound_TheKernelsOwnErrorLineIsRecognised() =>
		KernelPortScenarios.NotFoundAsync(fixture.Host, FakeIpKernel.Lab(1).AsLab(1), PortPlatformCase.For("linux"), TestContext.Current.CancellationToken);
}
