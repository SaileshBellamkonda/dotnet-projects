// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Topology;

/// <summary>
/// Unit tests for <see cref="ContainerLabTopologyBuilder"/>: argument validation, node/link accumulation, and the
/// independence of a built <see cref="ContainerLabTopology"/> from later builder calls or caller-owned collections.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class ContainerLabTopologyBuilderTests
{
	/// <summary>Verifies that <see cref="ContainerLabTopologyBuilder.Create(string)"/> rejects a blank lab name.</summary>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	public void Create_WithNullOrWhiteSpaceName_Throws(string? name)
	{
		// Arrange & Act
		void act() => ContainerLabTopologyBuilder.Create(name!);

		// Assert
		Assert.ThrowsAny<ArgumentException>(act);
	}

	/// <summary>Verifies that a freshly created builder produces a topology with the given name and no nodes, links, prefix, or mgmt.</summary>
	[Fact]
	public void Create_WithValidName_BuildsEmptyTopology()
	{
		// Arrange & Act
		ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("lab1").Build();

		// Assert
		Assert.Equal("lab1", topology.Name);
		Assert.Null(topology.Prefix);
		Assert.Null(topology.Mgmt);
		Assert.Empty(topology.Nodes);
		Assert.Empty(topology.Links);
	}

	/// <summary>Verifies that omitted <see cref="ContainerLabTopologyBuilder.AddNode"/> arguments produce null fields and empty collections.</summary>
	[Fact]
	public void AddNode_WithMinimalArguments_AddsNodeWithNullsAndEmptyCollections()
	{
		// Arrange
		ContainerLabTopologyBuilder builder = ContainerLabTopologyBuilder.Create("lab1");

		// Act
		ContainerLabTopology topology = builder.AddNode("n1").Build();

		// Assert
		ContainerLabNode node = topology.Nodes["n1"];
		Assert.Null(node.Kind);
		Assert.Null(node.Image);
		Assert.Null(node.Cmd);
		Assert.Empty(node.Ports);
		Assert.Empty(node.Env);
		Assert.Empty(node.Labels);
		Assert.Empty(node.CapAdd);
	}

	/// <summary>Verifies that every <see cref="ContainerLabTopologyBuilder.AddNode"/> argument is reflected on the built node.</summary>
	[Fact]
	public void AddNode_WithAllArguments_AddsNodeWithAllFieldsSet()
	{
		// Arrange
		ContainerLabTopologyBuilder builder = ContainerLabTopologyBuilder.Create("lab1");
		Dictionary<string, string> env = new() { ["KEY"] = "value" };
		Dictionary<string, string> labels = new() { ["team"] = "netops" };

		// Act
		ContainerLabTopology topology = builder
			.AddNode("n1", kind: "linux", image: "alpine:3.20", ports: ["2222"], env: env, labels: labels, cmd: "/bin/sh", capAdd: ["NET_ADMIN"])
			.Build();

		// Assert
		ContainerLabNode node = topology.Nodes["n1"];
		Assert.Equal("linux", node.Kind);
		Assert.Equal("alpine:3.20", node.Image);
		Assert.Equal("/bin/sh", node.Cmd);
		Assert.Equal(["2222"], node.Ports);
		Assert.Equal(new Dictionary<string, string> { ["KEY"] = "value" }, node.Env);
		Assert.Equal(new Dictionary<string, string> { ["team"] = "netops" }, node.Labels);
		Assert.Equal(["NET_ADMIN"], node.CapAdd);
	}

	/// <summary>Verifies that adding a second node under the same name throws rather than silently overwriting it.</summary>
	[Fact]
	public void AddNode_WithDuplicateName_Throws()
	{
		// Arrange
		ContainerLabTopologyBuilder builder = ContainerLabTopologyBuilder.Create("lab1").AddNode("n1");

		// Act
		void act() => builder.AddNode("n1");

		// Assert
		Assert.Throws<ArgumentException>(act);
	}

	/// <summary>Verifies that <see cref="ContainerLabTopologyBuilder.AddNode"/> rejects a blank node name.</summary>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	public void AddNode_WithNullOrWhiteSpaceName_Throws(string? name)
	{
		// Arrange
		ContainerLabTopologyBuilder builder = ContainerLabTopologyBuilder.Create("lab1");

		// Act
		void act() => builder.AddNode(name!);

		// Assert
		Assert.ThrowsAny<ArgumentException>(act);
	}

	/// <summary>
	/// Verifies that <see cref="ContainerLabTopologyBuilder.AddNode"/> copies the caller's env/labels/ports
	/// collections at call time, so mutating them afterward does not affect an already-built topology.
	/// </summary>
	[Fact]
	public void AddNode_CopiesSuppliedCollections_SoLaterMutationDoesNotAffectBuiltTopology()
	{
		// Arrange
		List<string> ports = ["2222"];
		Dictionary<string, string> env = new() { ["KEY"] = "original" };
		List<string> capAdd = ["NET_ADMIN"];
		ContainerLabTopologyBuilder builder = ContainerLabTopologyBuilder.Create("lab1").AddNode("n1", ports: ports, env: env, capAdd: capAdd);
		ContainerLabTopology topology = builder.Build();

		// Act
		ports.Add("3333");
		env["KEY"] = "mutated";
		env["NEW"] = "added";
		capAdd.Add("NET_RAW");

		// Assert
		ContainerLabNode node = topology.Nodes["n1"];
		Assert.Equal(["2222"], node.Ports);
		Assert.Equal(new Dictionary<string, string> { ["KEY"] = "original" }, node.Env);
		Assert.Equal(["NET_ADMIN"], node.CapAdd);
	}

	/// <summary>Verifies that a link is added with exactly the two given endpoints, in order.</summary>
	[Fact]
	public void AddLink_AddsLinkWithTwoEndpointsInOrder()
	{
		// Arrange
		ContainerLabTopologyBuilder builder = ContainerLabTopologyBuilder.Create("lab1").AddNode("n1").AddNode("n2");

		// Act
		ContainerLabTopology topology = builder.AddLink("n1:eth1", "n2:eth1").Build();

		// Assert
		ContainerLabLink link = Assert.Single(topology.Links);
		Assert.Equal(["n1:eth1", "n2:eth1"], link.Endpoints);
	}

	/// <summary>Verifies that <see cref="ContainerLabTopologyBuilder.AddLink"/> rejects a blank endpoint in either position.</summary>
	[Theory]
	[InlineData(null, "n2:eth1")]
	[InlineData("", "n2:eth1")]
	[InlineData("n1:eth1", null)]
	[InlineData("n1:eth1", "   ")]
	public void AddLink_WithNullOrWhiteSpaceEndpoint_Throws(string? endpointA, string? endpointB)
	{
		// Arrange
		ContainerLabTopologyBuilder builder = ContainerLabTopologyBuilder.Create("lab1");

		// Act
		void act() => builder.AddLink(endpointA!, endpointB!);

		// Assert
		Assert.ThrowsAny<ArgumentException>(act);
	}

	/// <summary>Verifies that <see cref="ContainerLabTopologyBuilder.WithPrefix(string)"/> sets the topology's prefix.</summary>
	[Fact]
	public void WithPrefix_SetsPrefix()
	{
		// Arrange & Act
		ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("lab1").WithPrefix("myprefix").Build();

		// Assert
		Assert.Equal("myprefix", topology.Prefix);
	}

	/// <summary>Verifies that <see cref="ContainerLabTopologyBuilder.WithPrefix(string)"/> rejects a blank prefix.</summary>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	public void WithPrefix_WithNullOrWhiteSpace_Throws(string? prefix)
	{
		// Arrange
		ContainerLabTopologyBuilder builder = ContainerLabTopologyBuilder.Create("lab1");

		// Act
		void act() => builder.WithPrefix(prefix!);

		// Assert
		Assert.ThrowsAny<ArgumentException>(act);
	}

	/// <summary>Verifies that <see cref="ContainerLabTopologyBuilder.WithMgmt(ContainerLabMgmtNetwork)"/> sets the topology's mgmt network.</summary>
	[Fact]
	public void WithMgmt_SetsMgmt()
	{
		// Arrange
		ContainerLabMgmtNetwork mgmt = new() { Network = "lab-mgmt", Ipv4Subnet = "auto" };

		// Act
		ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("lab1").WithMgmt(mgmt).Build();

		// Assert
		Assert.Same(mgmt, topology.Mgmt);
	}

	/// <summary>Verifies that <see cref="ContainerLabTopologyBuilder.WithMgmt(ContainerLabMgmtNetwork)"/> rejects a null argument.</summary>
	[Fact]
	public void WithMgmt_WithNull_Throws()
	{
		// Arrange
		ContainerLabTopologyBuilder builder = ContainerLabTopologyBuilder.Create("lab1");

		// Act
		void act() => builder.WithMgmt(null!);

		// Assert
		Assert.Throws<ArgumentNullException>(act);
	}

	/// <summary>Verifies that a topology returned by <see cref="ContainerLabTopologyBuilder.Build"/> is unaffected by further calls on the same builder.</summary>
	[Fact]
	public void Build_ReturnsSnapshot_FurtherBuilderCallsDoNotAffectPreviousBuild()
	{
		// Arrange
		ContainerLabTopologyBuilder builder = ContainerLabTopologyBuilder.Create("lab1").AddNode("n1");

		// Act
		ContainerLabTopology first = builder.Build();
		builder.AddNode("n2").AddLink("n1:eth1", "n2:eth1");
		ContainerLabTopology second = builder.Build();

		// Assert
		Assert.Single(first.Nodes);
		Assert.Empty(first.Links);
		Assert.Equal(2, second.Nodes.Count);
		Assert.Single(second.Links);
	}
}
