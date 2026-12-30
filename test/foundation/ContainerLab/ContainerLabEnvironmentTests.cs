// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ContainerRuntimes.Models;

namespace GoldBull.ContainerLab;

/// <summary>
/// Unit tests of <see cref="ContainerLabEnvironment"/>'s pure, Docker-free logic: per-deploy topology resolution
/// (name suffixing, management network defaulting, label injection, port-entry resolution) and inspect-output
/// parsing. The deploy/validate/inspect/destroy lifecycle itself needs a real Docker daemon and is covered by
/// <c>Docker/ContainerLabEnvironmentDockerTests</c> instead.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class ContainerLabEnvironmentTests
{
	/// <summary>Verifies that the resolved topology's name is the caller's name with the resolved lab name substituted.</summary>
	[Fact]
	public void ResolveTopologyForDeploy_SetsResolvedName()
	{
		// Arrange
		ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("my-lab").AddNode("n1").Build();

		// Act
		ContainerLabTopology resolved = ContainerLabEnvironment.ResolveTopologyForDeploy(topology, "my-lab-abcd1234", "abcd1234", out _);

		// Assert
		Assert.Equal("my-lab-abcd1234", resolved.Name);
	}

	/// <summary>Verifies that a topology with no explicit management network gets a per-lab-unique one with an "auto" IPv4 subnet.</summary>
	[Fact]
	public void ResolveTopologyForDeploy_WithNoMgmt_DefaultsToPerLabAutoSubnet()
	{
		// Arrange
		ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("my-lab").AddNode("n1").Build();

		// Act
		ContainerLabTopology resolved = ContainerLabEnvironment.ResolveTopologyForDeploy(topology, "my-lab-abcd1234", "abcd1234", out _);

		// Assert
		Assert.NotNull(resolved.Mgmt);
		Assert.Equal("clab-mgmt-abcd1234", resolved.Mgmt.Network);
		Assert.Equal("auto", resolved.Mgmt.Ipv4Subnet);
	}

	/// <summary>Verifies that a topology with an explicit management network is left unchanged.</summary>
	[Fact]
	public void ResolveTopologyForDeploy_WithExplicitMgmt_LeavesItUnchanged()
	{
		// Arrange
		ContainerLabMgmtNetwork mgmt = new() { Network = "caller-net", Ipv4Subnet = "172.30.30.0/24" };
		ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("my-lab").WithMgmt(mgmt).AddNode("n1").Build();

		// Act
		ContainerLabTopology resolved = ContainerLabEnvironment.ResolveTopologyForDeploy(topology, "my-lab-abcd1234", "abcd1234", out _);

		// Assert
		Assert.Same(mgmt, resolved.Mgmt);
	}

	/// <summary>Verifies that every node gets the ownership label and the run-id label, merged with its own existing labels.</summary>
	[Fact]
	public void ResolveTopologyForDeploy_MergesOwnershipAndRunIdLabelsIntoEveryNode()
	{
		// Arrange
		ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("my-lab")
			.AddNode("n1", labels: new Dictionary<string, string> { ["team"] = "net" })
			.Build();

		// Act
		ContainerLabTopology resolved = ContainerLabEnvironment.ResolveTopologyForDeploy(topology, "my-lab-abcd1234", "abcd1234", out _);

		// Assert
		IReadOnlyDictionary<string, string> labels = resolved.Nodes["n1"].Labels;
		Assert.Equal("net", labels["team"]);
		Assert.Equal("my-lab-abcd1234", labels[ContainerLabEnvironment.OWNERSHIP_LABEL_KEY]);
		Assert.Equal("abcd1234", labels[ContainerLabEnvironment.RUN_ID_LABEL_KEY]);
	}

	/// <summary>Verifies that a bare port-number entry is left bare for the Docker daemon to assign, and recorded in the port map as pending.</summary>
	[Fact]
	public void ResolveTopologyForDeploy_WithBarePortEntry_LeavesItBareAndRecordsItAsPending()
	{
		// Arrange
		ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("my-lab")
			.AddNode("n1", ports: ["2222"])
			.Build();

		// Act
		ContainerLabTopology resolved = ContainerLabEnvironment.ResolveTopologyForDeploy(
			topology, "my-lab-abcd1234", "abcd1234", out IReadOnlyDictionary<(string NodeName, int ContainerPort), int> portMap);

		// Assert
		Assert.Equal("2222", Assert.Single(resolved.Nodes["n1"].Ports));
		Assert.Equal(ContainerLabEnvironment.DOCKER_ASSIGNED_HOST_PORT, portMap[("n1", 2222)]);
	}

	/// <summary>Verifies that the host port is taken from the first usable TCP binding of the container port.</summary>
	[Fact]
	public void ExtractHostPort_WithBoundContainerPort_ReturnsTheFirstUsableHostPort()
	{
		// Arrange
		Dictionary<string, IList<PortBinding>> ports = new()
		{
			["2222/tcp"] = [new PortBinding { HostIP = "0.0.0.0", HostPort = "46321" }, new PortBinding { HostIP = "::", HostPort = "46321" }],
		};

		// Act
		int? hostPort = ContainerLabEnvironment.ExtractHostPort(ports, 2222);

		// Assert
		Assert.Equal(46_321, hostPort);
	}

	/// <summary>Verifies that missing, empty and unparsable bindings all report "not bound yet" instead of a port.</summary>
	[Fact]
	public void ExtractHostPort_WithNoUsableBinding_ReturnsNull()
	{
		// Arrange
		Dictionary<string, IList<PortBinding>> ports = new()
		{
			["2222/tcp"] = [new PortBinding { HostIP = "0.0.0.0", HostPort = string.Empty }, new PortBinding { HostIP = "::", HostPort = "0" }],
			["80/tcp"] = [],
		};

		// Act and Assert
		Assert.Null(ContainerLabEnvironment.ExtractHostPort(ports, 2222));
		Assert.Null(ContainerLabEnvironment.ExtractHostPort(ports, 80));
		Assert.Null(ContainerLabEnvironment.ExtractHostPort(ports, 9999));
		Assert.Null(ContainerLabEnvironment.ExtractHostPort(null, 2222));
	}

	/// <summary>Verifies that a port map with nothing pending is returned as is, without any Docker access.</summary>
	[Fact]
	public async Task ResolveAssignedHostPortsAsync_WithNothingPending_ReturnsTheSameMap()
	{
		// Arrange
		Dictionary<(string NodeName, int ContainerPort), int> portMap = new() { [("n1", 2222)] = 8080 };

		// Act
		IReadOnlyDictionary<(string NodeName, int ContainerPort), int> result = await ContainerLabEnvironment.ResolveAssignedHostPortsAsync(
			portMap, prefix: null, "my-lab-abcd1234", TestContext.Current.CancellationToken);

		// Assert
		Assert.Same(portMap, result);
	}

	/// <summary>Verifies that an explicit "host:container" port entry is left unchanged, and its host port is recorded in the port map as given.</summary>
	[Fact]
	public void ResolveTopologyForDeploy_WithExplicitPortEntry_LeavesItUnchangedAndRecordsGivenHostPort()
	{
		// Arrange
		ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("my-lab")
			.AddNode("n1", ports: ["8080:2222"])
			.Build();

		// Act
		ContainerLabTopology resolved = ContainerLabEnvironment.ResolveTopologyForDeploy(
			topology, "my-lab-abcd1234", "abcd1234", out IReadOnlyDictionary<(string NodeName, int ContainerPort), int> portMap);

		// Assert
		Assert.Equal("8080:2222", Assert.Single(resolved.Nodes["n1"].Ports));
		Assert.Equal(8080, portMap[("n1", 2222)]);
	}

	/// <summary>Verifies that a port entry that is neither a bare number nor "host:container" throws a non-retriable INVALID_TOPOLOGY failure.</summary>
	[Fact]
	public void ResolveTopologyForDeploy_WithUnrecognizedPortEntry_ThrowsInvalidTopology()
	{
		// Arrange
		ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("my-lab")
			.AddNode("n1", ports: ["not-a-port"])
			.Build();

		// Act
		ContainerLabException exception = Assert.Throws<ContainerLabException>(
			() => ContainerLabEnvironment.ResolveTopologyForDeploy(topology, "my-lab-abcd1234", "abcd1234", out _));

		// Assert
		Assert.Equal(ContainerLabErrorCodes.INVALID_TOPOLOGY, exception.Code);
	}

	/// <summary>Verifies that two concurrent resolutions of topologies sharing the same caller-supplied name never collide on their resolved names.</summary>
	[Fact]
	public void ResolveTopologyForDeploy_TwoCallsWithSameCallerName_ProduceDistinctResolvedNamesGivenDistinctIds()
	{
		// Arrange
		ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("shared-name").AddNode("n1").Build();

		// Act
		ContainerLabTopology first = ContainerLabEnvironment.ResolveTopologyForDeploy(topology, "shared-name-aaaaaaaa", "aaaaaaaa", out _);
		ContainerLabTopology second = ContainerLabEnvironment.ResolveTopologyForDeploy(topology, "shared-name-bbbbbbbb", "bbbbbbbb", out _);

		// Assert
		Assert.NotEqual(first.Name, second.Name);
	}

	/// <summary>Verifies that a flat JSON array of nodes parses directly.</summary>
	[Fact]
	public void ParseInspectNodes_WithFlatArray_ReturnsNodes()
	{
		// Arrange
		const string json = """[{"lab_name":"my-lab","name":"n1"},{"lab_name":"my-lab","name":"n2"}]""";

		// Act
		IReadOnlyList<ContainerLabNodeStatus> nodes = ContainerLabEnvironment.ParseInspectNodes(json);

		// Assert
		Assert.Equal(2, nodes.Count);
		Assert.Contains(nodes, static node => node.Name == "n1");
		Assert.Contains(nodes, static node => node.Name == "n2");
	}

	/// <summary>Verifies that a JSON object keyed by lab name, whose values are arrays of nodes, is flattened correctly.</summary>
	[Fact]
	public void ParseInspectNodes_WithKeyedObject_FlattensNodes()
	{
		// Arrange
		const string json = """{"my-lab":[{"lab_name":"my-lab","name":"n1"},{"lab_name":"my-lab","name":"n2"}]}""";

		// Act
		IReadOnlyList<ContainerLabNodeStatus> nodes = ContainerLabEnvironment.ParseInspectNodes(json);

		// Assert
		Assert.Equal(2, nodes.Count);
		Assert.Contains(nodes, static node => node.Name == "n1");
		Assert.Contains(nodes, static node => node.Name == "n2");
	}

	/// <summary>Verifies that output matching neither candidate wire shape throws a non-retriable Unknown-coded failure rather than an unwrapped JSON exception.</summary>
	[Fact]
	public void ParseInspectNodes_WithUnrecognizedShape_ThrowsUnknown()
	{
		// Arrange
		const string json = "not json at all";

		// Act
		ContainerLabException exception = Assert.Throws<ContainerLabException>(() => ContainerLabEnvironment.ParseInspectNodes(json));

		// Assert
		Assert.Equal(ContainerLabErrorCodes.UNKNOWN, exception.Code);
	}
}
