// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

public sealed partial class KernelSimulationTests
{
	#region Lab and rig

	/// <summary>Verifies that every taker gets a link of its own, even when many ask at once, and that the lab names the interface on both nodes.</summary>
	[Fact]
	public void NextLink_GivesEveryTestALinkOfItsOwn()
	{
		// Arrange
		KernelLab lab = FakeIpKernel.Lab(40).AsLab(40);
		ConcurrentBag<string> names = [];

		// Act
		_ = Parallel.For(0, 40, _ => names.Add(lab.NextLink().DeviceInterface));

		// Assert
		Assert.Equal(40, names.Distinct(StringComparer.Ordinal).Count());
		Assert.Equal(40, lab.LinksTaken);
		LinkWithPeer last = new KernelLab(FakeIpKernel.Lab(1).ExecAsync, "n1", "n2", 1).NextLink();
		Assert.Equal(("n1", "eth1", "n2", "eth1"), (last.DeviceNode, last.DeviceInterface, last.PeerNode, last.PeerInterface));
	}

	/// <summary>Verifies that asking for a link when every declared one is taken fails and says how many were declared and what to raise.</summary>
	[Fact]
	public void NextLink_WhenEveryLinkIsTaken_FailsAndSaysWhatToRaise()
	{
		// Arrange
		KernelLab lab = FakeIpKernel.Lab(2).AsLab(2);
		_ = lab.NextLink();
		_ = lab.NextLink();

		// Act
		InvalidOperationException error = Assert.Throws<InvalidOperationException>(lab.NextLink);

		// Assert
		Assert.Contains("declares 2 links", error.Message, StringComparison.Ordinal);
		Assert.Contains("LINK_COUNT", error.Message, StringComparison.Ordinal);
	}

	/// <summary>Verifies that the rig arranges each condition in the kernel (the down peer is what makes a port operationally down) and that the kernel shows it back.</summary>
	/// <param name="condition">The name of the <see cref="PortCondition"/>.</param>
	/// <param name="adminUp">Whether the device's end is administratively up.</param>
	/// <param name="lowerUp">Whether it has a carrier.</param>
	/// <param name="peerUp">Whether the peer end is administratively up.</param>
	[Theory]
	[InlineData("Up", true, true, true)]
	[InlineData("AdminDown", false, false, true)]
	[InlineData("OperDown", true, false, false)]
	public async Task CreateAsync_ArrangesTheConditionInTheKernel(string condition, bool adminUp, bool lowerUp, bool peerUp)
	{
		// Arrange
		FakeIpKernel kernel = FakeIpKernel.Lab(2);
		KernelLab lab = kernel.AsLab(2);

		// Act
		await using KernelPortRig rig = await KernelPortRig.CreateAsync(lab, PortPlatformCase.For("cisco_ios"), Enum.Parse<PortCondition>(condition), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(new InterfaceStatus(true, adminUp, lowerUp), await rig.ReadDeviceAsync(TestContext.Current.CancellationToken));
		Assert.True((await rig.ReadPeerAsync(TestContext.Current.CancellationToken)).AdminUp == peerUp);
		Assert.Equal("eth1", rig.Link.DeviceInterface);
		Assert.Empty(rig.State.AdminWrites);
	}

	/// <summary>Verifies that a condition the kernel does not have is refused, and that the refusal does not use up a link.</summary>
	[Fact]
	public async Task CreateAsync_ErrDisabled_IsNotSupported()
	{
		// Arrange
		KernelLab lab = FakeIpKernel.Lab(1).AsLab(1);

		// Act & Assert
		_ = await Assert.ThrowsAsync<NotSupportedException>(async () => await KernelPortRig.CreateAsync(lab, PortPlatformCase.For("cisco_ios"), PortCondition.ErrDisabled, cancellationToken: TestContext.Current.CancellationToken));
		Assert.Equal(0, lab.LinksTaken);
	}

	/// <summary>
	/// Verifies how the rig names the port and what its input allows: a vendor that prints its own names uses them (and the abbreviation resolves to the same kernel interface); Linux and VyOS print
	/// the kernel's name; a Linux input allows exactly that port; Junos opts in to the shared candidate.
	/// </summary>
	[Fact]
	public async Task CreateAsync_NamesThePortTheWayThePlatformDoes()
	{
		// Arrange
		KernelLab lab = FakeIpKernel.Lab(4).AsLab(4);
		CancellationToken token = TestContext.Current.CancellationToken;

		// Act
		await using KernelPortRig ios = await KernelPortRig.CreateAsync(lab, PortPlatformCase.For("cisco_ios"), cancellationToken: token);
		await using KernelPortRig linux = await KernelPortRig.CreateAsync(lab, PortPlatformCase.For("linux"), cancellationToken: token);
		await using KernelPortRig vyos = await KernelPortRig.CreateAsync(lab, PortPlatformCase.For("vyos"), cancellationToken: token);
		await using KernelPortRig junos = await KernelPortRig.CreateAsync(lab, PortPlatformCase.For("juniper_junos"), cancellationToken: token);

		// Assert
		Assert.Equal("GigabitEthernet0/1", ios.PortName);
		Assert.True(ios.Names.TryResolve("Gi0/1", out string linuxName, out string canonical));
		Assert.Equal(("eth1", "GigabitEthernet0/1"), (linuxName, canonical));
		Assert.Equal("eth2", linux.PortName);
		Assert.Equal("eth3", vyos.PortName);
		Assert.Equal(["^eth2$"], linux.Input().AllowPatterns);
		Assert.Null(ios.Input().AllowPatterns);
		Assert.True(junos.Input().AllowSharedCandidateCommit);
		Assert.False(ios.Input().AllowSharedCandidateCommit);
		Assert.Equal(["GigabitEthernet0/1"], ios.Input().Interfaces);
	}

	/// <summary>
	/// Verifies the reaction to the no-shutdown: the peer is brought up only after the device wrote the up state to the kernel, and not before; the test waits on the write, not on a clock.
	/// </summary>
	[Fact]
	public async Task BringPeerUpWhenThePortIsEnabledAsync_WaitsForTheNoShutdownThenRaisesThePeer()
	{
		// Arrange
		FakeIpKernel kernel = FakeIpKernel.Lab(1);
		await using KernelPortRig rig = await KernelPortRig.CreateAsync(kernel.AsLab(1), PortPlatformCase.For("cisco_ios"), cancellationToken: TestContext.Current.CancellationToken);
		TaskCompletionSource<WorkflowRun<PortDownResultV2>> never = new();
		Task reaction = rig.BringPeerUpWhenThePortIsEnabledAsync(never.Task, TestContext.Current.CancellationToken);

		// Act & Assert
		rig.State.SetAdmin("eth1", adminUp: false);
		Assert.False(reaction.IsCompleted, "the shutdown is not the event");
		Assert.False((await rig.ReadPeerAsync(TestContext.Current.CancellationToken)).AdminUp);
		rig.State.SetAdmin("eth1", adminUp: true);
		await reaction.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
		Assert.Equal(new InterfaceStatus(true, true, true), await rig.ReadPeerAsync(TestContext.Current.CancellationToken));
		Assert.Equal(new InterfaceStatus(true, true, true), await rig.ReadDeviceAsync(TestContext.Current.CancellationToken));
	}

	/// <summary>Verifies that the reaction gives up and names the run when the workflow ends before the no-shutdown reaches the kernel.</summary>
	[Fact]
	public async Task BringPeerUpWhenThePortIsEnabledAsync_WhenTheRunEndsFirst_FailsNamingTheRun()
	{
		// Arrange
		await using KernelPortRig rig = await KernelPortRig.CreateAsync(FakeIpKernel.Lab(1).AsLab(1), PortPlatformCase.For("cisco_ios"), cancellationToken: TestContext.Current.CancellationToken);
		WorkflowRun<PortDownResultV2> ended = new(new WorkflowSnapshot { Instance = new WorkflowInstanceId { InstanceId = "nt-it-ended" }, Name = "NetTiller/Port/Down", Status = WorkflowStatus.Failed, Output = "\"it broke\"" }, null, WorkflowHistory.Parse([]));

		// Act
		Xunit.Sdk.XunitException error = await Assert.ThrowsAsync<Xunit.Sdk.XunitException>(() => rig.BringPeerUpWhenThePortIsEnabledAsync(Task.FromResult(ended), TestContext.Current.CancellationToken));

		// Assert
		Assert.Contains("cisco_ios", error.Message, StringComparison.Ordinal);
		Assert.Contains("before the no-shutdown reached the kernel", error.Message, StringComparison.Ordinal);
		Assert.Contains("it broke", error.Message, StringComparison.Ordinal);
		Assert.False((await rig.ReadPeerAsync(TestContext.Current.CancellationToken)).AdminUp, "the peer is left down when the run ended before the event");
	}

	/// <summary>
	/// Verifies the Linux host's status text end to end through the simulated device: the answer to the status command is what the kernel printed, with no rendering of ours in between, for a port the
	/// kernel has and for one it does not.
	/// </summary>
	[Fact]
	public async Task LinuxDevice_AnswersTheStatusCommandWithTheKernelsOwnText()
	{
		// Arrange
		FakeIpKernel kernel = FakeIpKernel.Lab(1);
		PortPlatformCase linux = PortPlatformCase.For("linux");
		await using KernelPortRig rig = await KernelPortRig.CreateAsync(kernel.AsLab(1), linux, cancellationToken: TestContext.Current.CancellationToken);
		IReadOnlyList<string> expectedPresent = rig.State.ShowLink("eth1");
		IReadOnlyList<string> expectedMissing = rig.State.ShowLink("eth99");

		// Act
		ScriptedDevice device = SimulatedPortDevices.Ports(linux, rig.State, rig.Names, new PortDeviceLog(), new PortFaults())();
		ScriptedDeviceTransport transport = device.Attach(new ManualTimeProvider());
		_ = transport.ReadAvailable();
		string present = await Ask(transport, "ip link show eth1");
		string missing = await Ask(transport, "ip link show eth99");

		// Assert
		Assert.Equal(expectedPresent, Lines(present));
		Assert.Contains("NO-CARRIER", present, StringComparison.Ordinal);
		Assert.Equal(expectedMissing, Lines(missing));
		Assert.Contains("can't find device 'eth99'", missing, StringComparison.Ordinal);

		static async Task<string> Ask(ScriptedDeviceTransport transport, string command)
		{
			await transport.WriteAsync(command + "\n");
			return transport.ReadAvailable();
		}

		static IReadOnlyList<string> Lines(string answer) => [.. answer.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').Skip(1).TakeWhile(static line => !line.EndsWith("$ ", StringComparison.Ordinal))];
	}

	#endregion
}
