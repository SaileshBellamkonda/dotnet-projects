// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The smallest set of rows of the hybrid PortDown suite, for a platform whose SSH sessions are slow (VyOS): the complete bounce, once. The vendor CLI is the in-process scripted
/// device; the interface state behind it is the real kernel of a node of a containerlab lab (two Alpine nodes, one veth link per row, nothing published), and the end of the row is asserted on the kernel's
/// own status of both ends of the link, read by an independent command. A derived class names its platforms by hiding <see cref="Platforms"/>. The rows skip when no Docker engine answers and fail when
/// the lab cannot be brought up on one that does.
/// </summary>
/// <param name="fixture">The host of this class.</param>
/// <param name="lab">The kernel lab of the assembly.</param>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public abstract class PortDownKernelRestoreTests(KernelPortDownFixture fixture, KernelLabFixture lab) : IClassFixture<KernelPortDownFixture>
{
	/// <summary>The longest a row may take: a platform with slow sessions needs up to a minute or two for a bounce.</summary>
	protected const int TIMEOUT_MILLISECONDS = 360_000;

	/// <summary>Gets the platforms of the class, as theory data of <see cref="PortPlatformCase.Key"/>; a derived class hides it.</summary>
	public static TheoryData<string> Platforms => [];

	/// <summary>Gets the host of this class.</summary>
	private protected WorkflowIntegrationHost Host => fixture.Host;

	/// <summary>Gets the kernel lab of the assembly, deploying it on the first call (a test is skipped when no Docker engine answers).</summary>
	/// <returns>The lab.</returns>
	private protected Task<KernelLab> LabAsync() => lab.RequireAsync();

	/// <summary>
	/// Verifies that a port which is genuinely down (its peer is) is bounced and, when the remote fault clears while the workflow recovers, ends as <c>Restored</c>: the device received the
	/// platform's shutdown lines then its no-shutdown lines, a commit-model platform committed each (and the commit ran <c>ip link set</c> on the node), and the kernel shows both ends up.
	/// </summary>
	/// <param name="key">The platform.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public async Task Restored_WhenThePeerComesUpDuringRecovery_TheKernelShowsBothEndsUp(string key) =>
		await KernelPortScenarios.RestoredAsync(Host, await LabAsync(), PortPlatformCase.For(key), TestContext.Current.CancellationToken);
}
