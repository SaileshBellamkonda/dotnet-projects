// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// Hermetic tests of the mixed lab's plan (the node and link tables every other part is driven from) and of the connection-override switch of a credential domain. No Docker and no device is involved: the
/// override tests run the real <c>Device/WaitUntilReachable</c> workflow against a port nothing listens on and against an address that is not on any network.
/// </summary>
[Collection(ContainerLabCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class MixedLabTests
{
	/// <summary>Verifies that every link end lies in its link's subnet, the two ends of a link differ, and no address is used twice in the lab (links and loopbacks together).</summary>
	[Fact]
	public void Links_GiveEveryEndAnAddressInItsSubnetAndNoAddressIsUsedTwice()
	{
		// Arrange / Act
		List<string> addresses = [];
		foreach (MixedLink link in MixedLab.Links)
		{
			uint a = ToNumber(link.A.Address);
			uint b = ToNumber(link.B.Address);
			uint mask = uint.MaxValue << (32 - link.PrefixLength);

			// Assert
			Assert.Equal(a & mask, b & mask);
			Assert.NotEqual(a, b);
			addresses.AddRange([link.A.Address, link.B.Address]);
		}

		addresses.AddRange(MixedLab.Nodes.Where(static node => node.Loopback is not null).Select(static node => node.Loopback!));

		Assert.Equal(addresses.Count, addresses.Distinct(StringComparer.Ordinal).Count());
	}

	/// <summary>Verifies that the link subnets do not overlap each other, nor the loopbacks, nor the private range containerlab and Docker take their management networks from (172.16.0.0/12).</summary>
	[Fact]
	public void Subnets_DoNotOverlapEachOtherTheLoopbacksOrTheManagementRange()
	{
		// Arrange
		List<(uint Network, uint Mask, string Name)> subnets = [.. MixedLab.Links.Select(static link =>
		{
			uint mask = uint.MaxValue << (32 - link.PrefixLength);
			return (ToNumber(link.A.Address) & mask, mask, link.Name);
		})];
		(uint Network, uint Mask, string Name) management = (ToNumber("172.16.0.0"), uint.MaxValue << (32 - 12), "management");

		// Act / Assert
		for (int first = 0; first < subnets.Count; first++)
		{
			Assert.False(Contains(management, subnets[first].Network), $"{subnets[first].Name} overlaps the management range.");
			for (int second = first + 1; second < subnets.Count; second++)
			{
				Assert.False(Contains(subnets[first], subnets[second].Network) || Contains(subnets[second], subnets[first].Network), $"{subnets[first].Name} overlaps {subnets[second].Name}.");
			}

			foreach (MixedNode node in MixedLab.Nodes.Where(static node => node.Loopback is not null))
			{
				Assert.False(Contains(subnets[first], ToNumber(node.Loopback!)), $"{node.Name}'s loopback is inside {subnets[first].Name}.");
			}
		}
	}

	/// <summary>Verifies the plan's shape: every link end names a node of the table, no node uses an interface twice, only the VyOS link depends on the VyOS node, and the four credential sets have four distinct service keys.</summary>
	[Fact]
	public void Plan_NamesOnlyKnownNodesUsesEachInterfaceOnceAndKeysEachCredentialSet()
	{
		// Arrange
		MixedPort[] ends = [.. MixedLab.Links.SelectMany(static link => (MixedPort[])[link.A, link.B])];

		// Act / Assert
		Assert.All(ends, end => Assert.Contains(MixedLab.Nodes, node => node.Name == end.Node));
		Assert.Equal(ends.Length, ends.Select(static end => end.Endpoint).Distinct(StringComparer.Ordinal).Count());
		Assert.Equal(["LINK4"], MixedLab.Links.Where(static link => link.NeedsVyos).Select(static link => link.Name));
		Assert.All(MixedLab.Links.Where(static link => link.NeedsVyos), static link => Assert.Contains(MixedLab.VYOS, (string[])[link.A.Node, link.B.Node]));
		Assert.Equal(
			[MixedLab.LINUX_KEY, MixedLab.SRL_KEY, MixedLab.FRR_KEY, MixedLab.VYOS_KEY],
			MixedLab.Nodes.Select(static node => node.ServiceKey).Distinct(StringComparer.Ordinal));
		Assert.Equal(["ethernet-1/1", "ethernet-1/2"], ends.Where(static end => end.Node == MixedLab.SRL).Select(static end => end.CliInterface));
		Assert.Equal(["e1-1", "e1-2"], ends.Where(static end => end.Node == MixedLab.SRL).Select(static end => end.TopologyInterface));
		Assert.Throws<ArgumentException>(static () => MixedLab.Node("n4"));
	}

	/// <summary>Verifies the CIDR notation of an end.</summary>
	[Fact]
	public void Cidr_JoinsTheAddressAndThePrefixLengthOfTheLink()
	{
		// Arrange
		MixedLink link = MixedLab.Links.Single(static candidate => candidate.Name == "LINK2");

		// Act / Assert
		Assert.Equal("10.0.23.1/30", link.Cidr(link.A));
		Assert.Equal("10.0.23.2/30", link.Cidr(link.B));
	}

	/// <summary>Verifies that a lab whose VyOS image has not been resolved has no VyOS node and no VyOS link (the skip of a test that needs VyOS is exercised live: xunit's skip is not catchable by an assertion).</summary>
	[Fact]
	public async Task ALabWithoutTheVyosImage_HasNoVyosNodeAndNoVyosLink()
	{
		// Arrange
		await using MixedLab lab = new();

		// Act / Assert
		Assert.False(lab.HasVyos);
		Assert.Equal([MixedLab.H1, MixedLab.SRL, MixedLab.FRR, MixedLab.H2], lab.NodeNames);
		Assert.Equal(["LINK1", "LINK2", "LINK3"], lab.ActiveLinks.Select(static link => link.Name));
	}

	/// <summary>Verifies that a credential domain allows request-level connection overrides unless told otherwise, and that the switch survives copying the domain.</summary>
	[Fact]
	public void NetTillerDomain_AllowsRequestConnectionOverridesByDefault()
	{
		// Arrange
		NetTillerDomain open = new("open", new NetTillerOptions());

		// Act
		NetTillerDomain locked = open with { Key = "locked", AllowRequestConnectionOverride = false };

		// Assert
		Assert.True(open.AllowRequestConnectionOverride);
		Assert.False(locked.AllowRequestConnectionOverride);
		Assert.True((locked with { ScannedSecrets = [] }).AllowRequestConnectionOverride is false);
	}

	/// <summary>
	/// Verifies that the worker host really applies the switch: a domain with overrides off, configured for one host, port and device type, serves a request for exactly that device (the control: it is not refused, it
	/// reaches the connect and fails there, because nothing listens) and refuses a request for another host, another port or another device type as <c>Unsupported</c> after ONE probe and no retry timer. The address of the
	/// first refusal is in TEST-NET-3 (it is on no network): a connection attempt to it could not end as <c>Unsupported</c>.
	/// </summary>
	[Fact]
	public async Task WorkerHost_DomainWithOverridesOff_RefusesAnyOtherHostPortOrDeviceTypeBeforeConnecting()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		int port = ClosedPorts.Reserve();
		NetTillerOptions core = new() { Host = "127.0.0.1", Port = port, DeviceType = "linux", Username = "nt", Password = "unused-S3cret", ConnectionTimeout = TimeSpan.FromSeconds(5) };
		LabSshSettings.For(core).HostKeyVerification = SshHostKeyVerificationMode.AcceptAny;
		NetTillerDomain locked = new("locked", core) { AllowRequestConnectionOverride = false };
		await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync([locked], cancellationToken: cancellationToken);
		DeviceTargetV2 own = new("own", "127.0.0.1", port, "linux", "locked");
		DeviceTargetV2[] refused =
		[
			own with { Name = "other-host", Host = "203.0.113.1" },
			own with { Name = "other-port", Port = port + 1 },
			own with { Name = "other-type", DeviceType = "frr" },
		];

		// Act
		DeviceProbeResultV2 control = await ProbeAsync(host, own, cancellationToken);
		List<(DeviceTargetV2 Target, DeviceProbeResultV2 Probe, WorkflowHistory History)> results = [];
		foreach (DeviceTargetV2 target in refused)
		{
			WorkflowInstanceId instance = await host.StartWorkflowAsync(
				NetTillerWorkflowConstants.WORKFLOW_DEVICE_WAIT_NAME, NetTillerWorkflowConstants.WORKFLOW_DEVICE_WAIT_VERSION, new DeviceWaitInputV2(target) { Timeout = TimeSpan.FromSeconds(30), Interval = TimeSpan.FromSeconds(5) });
			(WorkflowSnapshot _, DeviceProbeResultV2? probe) = await host.WaitAsync<DeviceProbeResultV2>(instance, cancellationToken: cancellationToken);
			results.Add((target, probe!, (await host.GetHistoryAsync(instance.InstanceId))!));
		}

		// Assert
		Assert.False(control.Connected);
		Assert.Equal(DeviceErrorCodes.CONNECT_FAILED, control.ErrorCode);
		foreach ((DeviceTargetV2 target, DeviceProbeResultV2 probe, WorkflowHistory history) in results)
		{
			Assert.Equal(DeviceErrorCodes.UNSUPPORTED, probe.ErrorCode);
			Assert.Contains("AllowRequestConnectionOverride is false", probe.Error, StringComparison.Ordinal);
			Assert.True(probe.Duration < TimeSpan.FromSeconds(5), $"{target.Name} waited {probe.Duration.TotalSeconds:F1} s.");
			Assert.Equal(1, history.Scheduled("NetTiller/Connection/Test"));
			Assert.Equal(0, history.TimerCreatedCount());
		}
	}

	private static async Task<DeviceProbeResultV2> ProbeAsync(NetTillerWorkerHost host, DeviceTargetV2 target, CancellationToken cancellationToken)
	{
		(WorkflowSnapshot _, DeviceProbeResultV2? probe) = await host.RunAsync<DeviceWaitInputV2, DeviceProbeResultV2>(
			NetTillerWorkflowConstants.WORKFLOW_DEVICE_WAIT_NAME,
			NetTillerWorkflowConstants.WORKFLOW_DEVICE_WAIT_VERSION,
			new DeviceWaitInputV2(target) { Timeout = TimeSpan.FromSeconds(1), Interval = TimeSpan.FromSeconds(1) },
			cancellationToken);
		return probe!;
	}

	private static uint ToNumber(string address)
	{
		byte[] octets = IPAddress.Parse(address).GetAddressBytes();
		return ((uint)octets[0] << 24) | ((uint)octets[1] << 16) | ((uint)octets[2] << 8) | octets[3];
	}

	private static bool Contains((uint Network, uint Mask, string Name) subnet, uint address) => (address & subnet.Mask) == subnet.Network;
}
