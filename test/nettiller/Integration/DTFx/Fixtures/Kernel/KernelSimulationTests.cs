// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// Hermetic tests of the pieces of the kernel-backed PortDown suite, so that a defect in them is found here, without Docker, and not as a puzzling failure of a live row: the <c>ip -o link</c> parser
/// (pinned to text a real node printed), the interface state over a kernel (its snapshot cache, its synchronous writes, its refusal to fake a carrier), the fake kernel (pinned to the same text),
/// the lab's link allocation, and the rig's plumbing (arranging a condition, naming the port, reacting to the no-shutdown).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class KernelSimulationTests
{
	private static ContainerLabInterfaceState NewState(FakeIpKernel kernel, ManualTimeProvider? time = null, TimeSpan? lifetime = null) =>
		new(kernel.ExecAsync, KernelLabFixture.DEVICE_NODE, time, lifetime);

	private static int CountOf(FakeIpKernel kernel, string command) => kernel.Commands.Count(entry => string.Equals(entry, $"{KernelLabFixture.DEVICE_NODE}: {command}", StringComparison.Ordinal));

	#region Parser

	/// <summary>Verifies the parser against a real capture in which one end was taken down: every interface is listed, the down end has neither <c>UP</c> nor <c>LOWER_UP</c>, the others have both.</summary>
	[Fact]
	public void Parse_RealOutputWithAnAdminDownEnd_ReadsTheFlagsOfEveryInterface()
	{
		// Arrange / Act
		IReadOnlyDictionary<string, KernelLinkEntry> links = IpLinkParser.Parse(KernelCaptures.N1_ETH1_ADMIN_DOWN);

		// Assert
		Assert.Equal(["lo", "eth0", "eth1", "eth2", "eth3", "eth4"], links.Keys);
		Assert.Equal(new InterfaceStatus(true, AdminUp: false, LowerUp: false), links["eth1"].Status);
		foreach (string up in (string[])["lo", "eth0", "eth2", "eth3", "eth4"])
		{
			Assert.Equal(new InterfaceStatus(true, AdminUp: true, LowerUp: true), links[up].Status);
		}

		Assert.Equal(3766, links["eth1"].Index);
	}

	/// <summary>Verifies the parser against a real capture in which the peer of one end was taken down: that end is administratively up with no carrier (<c>NO-CARRIER</c>).</summary>
	[Fact]
	public void Parse_RealOutputWithADownPeer_ReadsAnUpEndWithoutCarrier()
	{
		// Arrange / Act
		IReadOnlyDictionary<string, KernelLinkEntry> links = IpLinkParser.Parse(KernelCaptures.N1_ETH2_PEER_DOWN);

		// Assert
		Assert.Equal(new InterfaceStatus(true, AdminUp: true, LowerUp: false), links["eth2"].Status);
		Assert.Contains("NO-CARRIER", links["eth2"].Flags);
		Assert.Equal(new InterfaceStatus(true, AdminUp: true, LowerUp: true), links["eth1"].Status);
	}

	/// <summary>Verifies that the name stops at the <c>@</c> of a veth end and that an interface without one keeps its name.</summary>
	[Fact]
	public void Parse_NamesStopAtTheAtSign()
	{
		// Arrange / Act
		KernelLinkEntry? veth = IpLinkParser.TryParseLine(KernelCaptures.ETH4_UP_ONE_LINE);
		KernelLinkEntry? loopback = IpLinkParser.TryParseLine("1: lo: <LOOPBACK,UP,LOWER_UP> mtu 65536 qdisc noqueue state UNKNOWN qlen 1000\\    link/loopback 00:00:00:00:00:00 brd 00:00:00:00:00:00");

		// Assert
		Assert.Equal("eth4", veth?.Name);
		Assert.Equal("lo", loopback?.Name);
	}

	/// <summary>Verifies that the <c>UP</c> inside <c>LOWER_UP</c> is not the administrative flag: the flag list is compared by whole flags.</summary>
	[Fact]
	public void Parse_TheUpFlagIsNotTheUpInsideLowerUp()
	{
		// Arrange / Act
		KernelLinkEntry entry = IpLinkParser.TryParseLine("7: eth7: <BROADCAST,LOWER_UP> mtu 1500 qdisc noqueue state DOWN") ?? throw new Xunit.Sdk.XunitException("not parsed");

		// Assert
		Assert.False(entry.AdminUp);
		Assert.True(entry.LowerUp);
	}

	/// <summary>Verifies that blank lines, error text and the multi-line form's continuation line are not read as interfaces.</summary>
	[Fact]
	public void Parse_IgnoresLinesThatAreNotInterfaceLines()
	{
		// Arrange
		string output = "\n" + KernelCaptures.ETH4_UP_ONE_LINE + "\r\n    link/ether aa:c1:ab:f5:ba:84 brd ff:ff:ff:ff:ff:ff\nip: can't find device 'x'\n";

		// Act
		IReadOnlyDictionary<string, KernelLinkEntry> links = IpLinkParser.Parse(output);

		// Assert
		Assert.Equal(["eth4"], links.Keys);
	}

	/// <summary>Verifies that the one-line form turns back into exactly the lines the real <c>ip link show</c> printed for the same interface, in three states.</summary>
	/// <param name="oneLine">The line of <c>ip -o link show</c>.</param>
	/// <param name="first">The first line of <c>ip link show</c>, with the space that ends it.</param>
	/// <param name="second">The second line.</param>
	[Theory]
	[InlineData(KernelCaptures.ETH4_UP_ONE_LINE, KernelCaptures.ETH4_UP_LONG_FIRST, KernelCaptures.ETH4_UP_LONG_SECOND)]
	[InlineData(KernelCaptures.ETH4_PEER_NO_CARRIER_ONE_LINE, KernelCaptures.ETH4_PEER_NO_CARRIER_LONG_FIRST, KernelCaptures.ETH4_PEER_NO_CARRIER_LONG_SECOND)]
	[InlineData(KernelCaptures.ETH4_ADMIN_DOWN_ONE_LINE, KernelCaptures.ETH4_ADMIN_DOWN_LONG_FIRST, KernelCaptures.ETH4_UP_LONG_SECOND)]
	public void ToDisplayLines_RealOneLineForm_GivesTheTextOfIpLinkShow(string oneLine, string first, string second) =>
		Assert.Equal([first, second], IpLinkParser.ToDisplayLines(oneLine));

	#endregion

	#region Fake kernel

	/// <summary>
	/// Verifies that the fake kernel prints, for the same situations, the line shape and flags the real node printed (index numbers and MACs differ by nature): an end that is up, a down end, and an end
	/// whose peer is down.
	/// </summary>
	[Fact]
	public async Task FakeKernel_PrintsWhatTheRealNodePrinted()
	{
		// Arrange
		FakeIpKernel kernel = FakeIpKernel.Lab(2);
		KernelExec exec = kernel.ExecAsync;

		// Act
		CancellationToken token = TestContext.Current.CancellationToken;
		string up = (await exec("n1", "ip -o link show eth1", token)).Stdout.Trim();
		_ = await exec("n1", "ip link set dev eth2 down", token);
		string adminDown = (await exec("n1", "ip -o link show eth2", token)).Stdout.Trim();
		string peer = (await exec("n2", "ip -o link show eth2", token)).Stdout.Trim();
		string longForm = (await exec("n2", "ip link show eth2", token)).Stdout;

		// Assert
		Assert.Equal(Shape(KernelCaptures.ETH4_UP_ONE_LINE), Shape(up));
		Assert.Equal(Shape(KernelCaptures.ETH4_ADMIN_DOWN_ONE_LINE), Shape(adminDown));
		Assert.Equal(Shape(KernelCaptures.ETH4_PEER_NO_CARRIER_ONE_LINE), Shape(peer));
		Assert.Equal(Shape(KernelCaptures.ETH4_PEER_NO_CARRIER_LONG_FIRST) + "\n" + Shape(KernelCaptures.ETH4_PEER_NO_CARRIER_LONG_SECOND) + "\n", Shape(longForm));

		static string Shape(string text) => Regex.Replace(Regex.Replace(text, "(?:[0-9a-f]{2}:){5}[0-9a-f]{2}", "MAC", RegexOptions.None, TimeSpan.FromSeconds(2)), @"\d+", "#", RegexOptions.None, TimeSpan.FromSeconds(2));
	}

	/// <summary>Verifies the commands the fake kernel answers like BusyBox does when they fail: a missing device on show (exit 2, message on standard error), on set, and an unknown program.</summary>
	[Fact]
	public async Task FakeKernel_FailsLikeBusyBox()
	{
		// Arrange
		FakeIpKernel kernel = FakeIpKernel.Lab(1);

		// Act
		KernelExecResult show = await kernel.ExecAsync("n1", "ip link show nosuch", CancellationToken.None);
		KernelExecResult set = await kernel.ExecAsync("n1", "ip link set dev nosuch up", CancellationToken.None);
		KernelExecResult ethtool = await kernel.ExecAsync("n1", "ethtool eth1", CancellationToken.None);

		// Assert
		Assert.Equal(2, show.ExitCode);
		Assert.Equal(KernelCaptures.MISSING_DEVICE, show.Stderr);
		Assert.Equal(2, set.ExitCode);
		Assert.Contains("No such device", set.Stderr, StringComparison.Ordinal);
		Assert.Equal(127, ethtool.ExitCode);
	}

	#endregion

	#region Interface state: reads and the snapshot

	/// <summary>Verifies that one command reads every interface of the device node, and that the status of a port follows its flags.</summary>
	[Fact]
	public void Read_TakesEveryInterfaceInOneCommand()
	{
		// Arrange
		FakeIpKernel kernel = FakeIpKernel.Lab(3);
		ContainerLabInterfaceState state = NewState(kernel);

		// Act
		InterfaceStatus eth1 = state.Read("eth1");
		InterfaceStatus eth3 = state.Read("eth3");
		InterfaceStatus missing = state.Read("eth99");

		// Assert
		Assert.Equal(new InterfaceStatus(true, true, true), eth1);
		Assert.Equal(new InterfaceStatus(true, true, true), eth3);
		Assert.Equal(InterfaceStatus.Missing, missing);
		Assert.Equal(["n1: ip -o link show"], kernel.Commands);
		Assert.Equal(1, state.SnapshotReads);
	}

	/// <summary>Verifies the snapshot lifetime: a read inside it is served from memory, and the first read after it goes to the kernel and sees what changed on the peer in the meantime.</summary>
	[Fact]
	public async Task Read_ServesTheSnapshotUntilItsLifetimeEnds()
	{
		// Arrange
		FakeIpKernel kernel = FakeIpKernel.Lab(1);
		ManualTimeProvider time = new();
		ContainerLabInterfaceState state = NewState(kernel, time, TimeSpan.FromMilliseconds(300));
		Assert.True(state.Read("eth1").LowerUp);
		_ = await kernel.ExecAsync("n2", "ip link set dev eth1 down", TestContext.Current.CancellationToken);

		// Act
		time.Advance(TimeSpan.FromMilliseconds(299));
		InterfaceStatus inside = state.Read("eth1");
		time.Advance(TimeSpan.FromMilliseconds(1));
		InterfaceStatus after = state.Read("eth1");

		// Assert
		Assert.True(inside.LowerUp, "inside the lifetime the snapshot is served, so the change on the peer is not yet seen");
		Assert.False(after.LowerUp);
		Assert.Equal(2, state.SnapshotReads);
	}

	/// <summary>Verifies that a zero lifetime reads the kernel every time.</summary>
	[Fact]
	public void Read_WithAZeroLifetime_AlwaysAsksTheKernel()
	{
		// Arrange
		FakeIpKernel kernel = FakeIpKernel.Lab(1);
		ContainerLabInterfaceState state = NewState(kernel, new ManualTimeProvider(), TimeSpan.Zero);

		// Act
		_ = state.Read("eth1");
		_ = state.Read("eth1");

		// Assert
		Assert.Equal(2, state.SnapshotReads);
	}

	/// <summary>Verifies that a failing read is loud, not "the port does not exist": a command that exits non-zero, and one that lists no interface at all, both throw.</summary>
	[Fact]
	public void Read_WhenTheKernelCannotBeRead_ThrowsInsteadOfReportingAMissingPort()
	{
		// Arrange
		FakeIpKernel failing = FakeIpKernel.Lab(1);
		failing.Intercept = (_, _) => new KernelExecResult(1, string.Empty, "boom");
		FakeIpKernel silent = FakeIpKernel.Lab(1);
		silent.Intercept = (_, _) => new KernelExecResult(0, "\n", string.Empty);

		// Act & Assert
		InvalidOperationException exit = Assert.Throws<InvalidOperationException>(() => NewState(failing).Read("eth1"));
		Assert.Contains("boom", exit.Message, StringComparison.Ordinal);
		InvalidOperationException empty = Assert.Throws<InvalidOperationException>(() => NewState(silent).Read("eth1"));
		Assert.Contains("listed no interface", empty.Message, StringComparison.Ordinal);
	}

	/// <summary>Verifies that an exec that throws is wrapped with the command and the node, and that one that never finishes ends with a timeout that says so.</summary>
	[Fact]
	public void Read_WhenTheExecFailsOrHangs_ThrowsWithTheCommandAndTheNode()
	{
		// Arrange
		ContainerLabInterfaceState throwing = new((_, _, _) => throw new IOException("the helper is gone"), "n1");
		ContainerLabInterfaceState hanging = new(async (_, _, token) =>
		{
			await Task.Delay(Timeout.Infinite, token);
			return default;
		}, "n1", execTimeout: TimeSpan.FromMilliseconds(100));

		// Act & Assert
		InvalidOperationException failed = Assert.Throws<InvalidOperationException>(() => throwing.Read("eth1"));
		Assert.Contains("ip -o link show", failed.Message, StringComparison.Ordinal);
		Assert.Contains("n1", failed.Message, StringComparison.Ordinal);
		Assert.Contains("the helper is gone", failed.Message, StringComparison.Ordinal);
		TimeoutException timeout = Assert.Throws<TimeoutException>(() => hanging.Read("eth1"));
		Assert.Contains("did not finish", timeout.Message, StringComparison.Ordinal);
	}

	#endregion

	#region Interface state: writes

	/// <summary>Verifies that a write runs <c>ip link set dev X up|down</c> on the device node and is finished when the call returns: the kernel shows the change at once.</summary>
	[Fact]
	public async Task SetAdmin_RunsTheCommandOnTheDeviceNodeBeforeItReturns()
	{
		// Arrange
		FakeIpKernel kernel = FakeIpKernel.Lab(1);
		ContainerLabInterfaceState state = NewState(kernel);

		// Act
		state.SetAdmin("eth1", adminUp: false);

		// Assert
		Assert.Equal(["n1: ip link set dev eth1 down"], kernel.Commands);
		KernelExecResult shown = await kernel.ExecAsync("n1", "ip -o link show eth1", CancellationToken.None);
		Assert.Equal(new InterfaceStatus(true, AdminUp: false, LowerUp: false), IpLinkParser.Parse(shown.Stdout)["eth1"].Status);
		Assert.Equal(["eth1 down"], state.AdminWrites);
	}

	/// <summary>
	/// Verifies that a write throws the snapshot away before it returns: a read that follows at once, inside the lifetime, sees the change. This is what keeps the next guard or verification of the
	/// orchestration from reading the state from before the shutdown.
	/// </summary>
	[Fact]
	public void SetAdmin_InvalidatesTheSnapshotBeforeItReturns()
	{
		// Arrange
		FakeIpKernel kernel = FakeIpKernel.Lab(1);
		ManualTimeProvider time = new();
		ContainerLabInterfaceState state = NewState(kernel, time, TimeSpan.FromMilliseconds(300));
		Assert.True(state.Read("eth1").AdminUp);

		// Act: no time passes between the write and the read.
		state.SetAdmin("eth1", adminUp: false);
		InterfaceStatus afterShutdown = state.Read("eth1");
		state.SetAdmin("eth1", adminUp: true);
		InterfaceStatus afterNoShutdown = state.Read("eth1");

		// Assert
		Assert.False(afterShutdown.AdminUp);
		Assert.True(afterNoShutdown.AdminUp);
		Assert.Equal(3, state.SnapshotReads);
		Assert.Equal(["eth1 down", "eth1 up"], state.AdminWrites);
	}

	/// <summary>Verifies that a write the node refuses throws, is not recorded as a change, and still throws the snapshot away (what it said is no longer known to be true).</summary>
	[Fact]
	public void SetAdmin_WhenTheNodeRefuses_ThrowsAndForgetsTheSnapshot()
	{
		// Arrange
		FakeIpKernel kernel = FakeIpKernel.Lab(1);
		ContainerLabInterfaceState state = NewState(kernel, new ManualTimeProvider(), TimeSpan.FromMinutes(1));
		_ = state.Read("eth1");

		// Act
		InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => state.SetAdmin("eth9", adminUp: true));
		_ = state.Read("eth1");

		// Assert
		Assert.Contains("No such device", error.Message, StringComparison.Ordinal);
		Assert.Empty(state.AdminWrites);
		Assert.Equal(2, state.SnapshotReads);
	}

	/// <summary>Verifies that the local end cannot be given or denied a carrier, and that the message says what to do instead.</summary>
	[Fact]
	public void SetCarrier_IsNotSupportedOnTheLocalEnd_AndPointsAtThePeer()
	{
		// Arrange
		ContainerLabInterfaceState state = NewState(FakeIpKernel.Lab(1));

		// Act
		NotSupportedException error = Assert.Throws<NotSupportedException>(() => state.SetCarrier("eth1", present: false));

		// Assert
		Assert.Contains("peer", error.Message, StringComparison.Ordinal);
		Assert.Contains("SetPeerAdminAsync", error.Message, StringComparison.Ordinal);
	}

	/// <summary>Verifies that a name that is not an interface name never reaches a command line.</summary>
	/// <param name="name">The name.</param>
	[Theory]
	[InlineData("eth1; reboot")]
	[InlineData("eth1 up")]
	[InlineData("$(id)")]
	[InlineData("")]
	[InlineData("-h")]
	public void SetAdmin_AndShowLink_RefuseANameThatIsNotAnInterfaceName(string name)
	{
		// Arrange
		FakeIpKernel kernel = FakeIpKernel.Lab(1);
		ContainerLabInterfaceState state = NewState(kernel);

		// Act & Assert
		_ = Assert.Throws<ArgumentException>(() => state.SetAdmin(name, adminUp: true));
		_ = Assert.Throws<ArgumentException>(() => state.ShowLink(name));
		Assert.Empty(kernel.Commands);
	}

	/// <summary>Verifies that the status text of a Linux host is the kernel's own: the lines of <c>ip link show</c> for a port (the first ends in a space), and the error line for one it does not have.</summary>
	[Fact]
	public void ShowLink_ReturnsWhatTheKernelPrinted()
	{
		// Arrange
		FakeIpKernel kernel = FakeIpKernel.Lab(1);
		ContainerLabInterfaceState state = NewState(kernel);

		// Act
		IReadOnlyList<string> up = state.ShowLink("eth1");
		IReadOnlyList<string> missing = state.ShowLink("nosuch");

		// Assert
		Assert.Equal(2, up.Count);
		Assert.EndsWith("state UP ", up[0], StringComparison.Ordinal);
		Assert.StartsWith("    link/ether ", up[1], StringComparison.Ordinal);
		Assert.Equal([KernelCaptures.MISSING_DEVICE], missing);
		Assert.Equal(["n1: ip link show eth1", "n1: ip link show nosuch"], kernel.Commands);
	}

	#endregion

	#region Interface state: waiting for a write

	/// <summary>Verifies that a waiter completes when the write it waits for has finished, not before, and that a write that already happened completes it at once.</summary>
	[Fact]
	public async Task WaitForAdminWriteAsync_CompletesWhenTheWriteHasFinished()
	{
		// Arrange
		FakeIpKernel kernel = FakeIpKernel.Lab(1);
		ContainerLabInterfaceState state = NewState(kernel);
		CancellationToken token = TestContext.Current.CancellationToken;
		Task up = state.WaitForAdminWriteAsync("eth1", adminUp: true, cancellationToken: token);
		Task secondDown = state.WaitForAdminWriteAsync("eth1", adminUp: false, occurrence: 2, cancellationToken: token);

		// Act & Assert
		Assert.False(up.IsCompleted);
		state.SetAdmin("eth1", adminUp: false);
		Assert.False(up.IsCompleted, "a write of the other kind does not complete the waiter");
		Assert.False(secondDown.IsCompleted, "the first of two writes does not complete a waiter for the second");
		state.SetAdmin("eth1", adminUp: true);
		await up.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
		state.SetAdmin("eth1", adminUp: false);
		await secondDown.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
		Assert.True(state.WaitForAdminWriteAsync("eth1", adminUp: true, cancellationToken: token).IsCompletedSuccessfully);
	}

	/// <summary>Verifies that a waiter can be abandoned.</summary>
	[Fact]
	public async Task WaitForAdminWriteAsync_CanBeCancelled()
	{
		// Arrange
		ContainerLabInterfaceState state = NewState(FakeIpKernel.Lab(1));
		using CancellationTokenSource cancel = new();
		Task wait = state.WaitForAdminWriteAsync("eth1", adminUp: true, cancellationToken: cancel.Token);

		// Act
		await cancel.CancelAsync();

		// Assert
		_ = await Assert.ThrowsAsync<TaskCanceledException>(() => wait);
	}

	#endregion
}
