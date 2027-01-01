// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The deny lists under the PortDown workflow on a Linux host whose interface state is the real kernel of a node of a lab: a bounce that the list of the worker denies is never written to the kernel. PortDown builds its
/// commands at run time from the profile of the platform, so only the gate of the session sees them. The trace is what the kernel shows afterwards, read by an independent command, and what the scripted vendor device
/// recorded: no configuration line, no line that carries the denied command, and no write to the kernel. The control worker, whose list denies something else, runs the complete bounce on a port of its own and the kernel is written down and up.
/// </summary>
/// <param name="denying">The host whose list denies the bounce.</param>
/// <param name="control">The host whose list denies something else.</param>
/// <param name="lab">The kernel lab of the assembly.</param>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortDownGovernanceTests(DenyingKernelPortDownFixture denying, UnrelatedListKernelPortDownFixture control, KernelLabFixture lab) : IClassFixture<DenyingKernelPortDownFixture>, IClassFixture<UnrelatedListKernelPortDownFixture>
{
	private const int TIMEOUT_MILLISECONDS = 360_000;

	/// <summary>
	/// Verifies that a bounce the list denies is refused before the device is reached: the run reports the port as not remediated, the scripted device read the status of the port and was sent no configuration line and no line
	/// that carries the denied command, the kernel was never written, and the kernel shows both ends as the test arranged them (the device end administratively up with no carrier, its peer down). The control host bounces the port of another link and the kernel is written down and up.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Bounce_WhenTheListDeniesTheLinuxBounce_NeverWritesTheKernel()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;
		KernelLab nodes = await lab.RequireAsync();
		PortPlatformCase platform = PortPlatformCase.For("linux");
		await KernelPortScenarios.RestoredAsync(control.Host, nodes, platform, testToken);
		await using KernelPortRig rig = await KernelPortRig.CreateAsync(nodes, platform, cancellationToken: testToken);

		// Act
		WorkflowRun<PortDownResultV2> run = await denying.Host.RunPortDownAsync(rig.Input(), testToken);
		InterfaceStatus device = await rig.ReadDeviceAsync(testToken);
		InterfaceStatus peer = await rig.ReadPeerAsync(testToken);

		// Assert
		PortDownInterfaceResultV2 result = PortDownScenarios.Single(platform, run.Completed);
		Assert.Equal(PortDownOutcome.RemediationFailed, result.Outcome);
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, result.ErrorCode);
		Assert.Equal(PortState.OperDown, result.InitialState);
		// The log holds what the device received: the status read of the port is in it. Both traces of the denied bounce are reported, so that one does not hide the other.
		Assert.Contains(rig.Log.Lines, line => line.Text.Contains($"ip link show {rig.PortName}", StringComparison.Ordinal));
		Assert.Multiple(
			() => Assert.DoesNotContain(rig.Log.Lines, static line => line.Text.Contains("ip link set", StringComparison.Ordinal)),
			() => Assert.Empty(rig.Log.ConfigLines),
			() => Assert.Empty(rig.State.AdminWrites));
		Assert.Empty(rig.Server.Errors);
		Assert.Equal(new InterfaceStatus(Exists: true, AdminUp: true, LowerUp: false), device);
		Assert.Equal(new InterfaceStatus(Exists: true, AdminUp: false, LowerUp: false), peer);
	}
}
