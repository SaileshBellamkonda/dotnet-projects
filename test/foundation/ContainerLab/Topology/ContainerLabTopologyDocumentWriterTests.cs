// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Topology;

/// <summary>
/// Unit tests for <see cref="ContainerLabTopologyDocumentWriter"/>: the rendered YAML shape, indentation, the
/// empty-collection edge cases, <c>$</c>-escaping and quote/backslash/control-character escaping of emitted
/// scalars, and template-injection rejection at every validated field position.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class ContainerLabTopologyDocumentWriterTests
{
	/// <summary>Verifies that a null topology is rejected.</summary>
	[Fact]
	public void Write_WithNullTopology_Throws()
	{
		// Arrange & Act
		static void act() => ContainerLabTopologyDocumentWriter.Write(null!);

		// Assert
		Assert.Throws<ArgumentNullException>(act);
	}

	/// <summary>
	/// Regression lock: a minimal two-node, one-link topology (the shape proven against the real containerlab
	/// image in an early spike) renders to an exact, known document with no prefix or mgmt block.
	/// </summary>
	[Fact]
	public void Write_WithMinimalTwoNodeTopology_ProducesExpectedExactDocument()
	{
		// Arrange
		ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("lab1")
			.AddNode("n1", kind: "linux", image: "alpine:3.20")
			.AddNode("n2", kind: "linux", image: "alpine:3.20")
			.AddLink("n1:eth1", "n2:eth1")
			.Build();

		const string expected =
			"name: \"lab1\"\n" +
			"topology:\n" +
			"  nodes:\n" +
			"    \"n1\":\n" +
			"      kind: \"linux\"\n" +
			"      image: \"alpine:3.20\"\n" +
			"    \"n2\":\n" +
			"      kind: \"linux\"\n" +
			"      image: \"alpine:3.20\"\n" +
			"  links:\n" +
			"    - endpoints: [\"n1:eth1\", \"n2:eth1\"]\n";

		// Act
		string document = ContainerLabTopologyDocumentWriter.Write(topology);

		// Assert
		Assert.Equal(expected, document);
	}

	/// <summary>
	/// Verifies that a topology with a prefix, mgmt network, and a node carrying ports/env/labels/cmd renders every
	/// field at its correct nesting level (asserted with leading whitespace, so a wrong indentation level fails the
	/// check, not just a missing substring).
	/// </summary>
	[Fact]
	public void Write_WithMultiFieldTopology_ContainsEveryFieldAtCorrectIndentation()
	{
		// Arrange
		ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("lab1")
			.WithPrefix("myprefix")
			.WithMgmt(new ContainerLabMgmtNetwork { Network = "lab-mgmt", Ipv4Subnet = "auto" })
			.AddNode(
				"n1",
				kind: "linux",
				image: "alpine:3.20",
				ports: ["2222"],
				env: new Dictionary<string, string> { ["KEY"] = "value" },
				labels: new Dictionary<string, string> { ["team"] = "netops" },
				cmd: "/bin/sh -c 'sleep infinity'",
				capAdd: ["NET_ADMIN"])
			.AddNode("n2", kind: "linux", image: "alpine:3.20")
			.AddLink("n1:eth1", "n2:eth1")
			.Build();

		// Act
		string document = ContainerLabTopologyDocumentWriter.Write(topology);

		// Assert
		Assert.Contains("name: \"lab1\"\nprefix: \"myprefix\"\nmgmt:\n  network: \"lab-mgmt\"\n  ipv4-subnet: \"auto\"\ntopology:\n", document, StringComparison.Ordinal);
		Assert.Contains("\n  nodes:\n    \"n1\":\n      kind: \"linux\"\n      image: \"alpine:3.20\"\n      ports:\n        - \"2222\"\n", document, StringComparison.Ordinal);
		Assert.Contains("\n      env:\n        \"KEY\": \"value\"\n", document, StringComparison.Ordinal);
		Assert.Contains("\n      labels:\n        \"team\": \"netops\"\n", document, StringComparison.Ordinal);
		Assert.Contains("\n      cmd: \"/bin/sh -c 'sleep infinity'\"\n", document, StringComparison.Ordinal);
		Assert.Contains("\n      cap-add:\n        - \"NET_ADMIN\"\n", document, StringComparison.Ordinal);
		Assert.Contains("\n  links:\n    - endpoints: [\"n1:eth1\", \"n2:eth1\"]\n", document, StringComparison.Ordinal);
	}

	/// <summary>Verifies that a topology with no nodes and no links emits a valid empty map and empty sequence rather than bare, child-less keys.</summary>
	[Fact]
	public void Write_WithNoNodesOrLinks_EmitsEmptyMapAndEmptySequence()
	{
		// Arrange
		ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("lab1").Build();

		// Act
		string document = ContainerLabTopologyDocumentWriter.Write(topology);

		// Assert
		Assert.Contains("\n  nodes: {}\n", document, StringComparison.Ordinal);
		Assert.Contains("\n  links: []\n", document, StringComparison.Ordinal);
	}

	/// <summary>Verifies that a mgmt object with every field left null emits no mgmt block at all.</summary>
	[Fact]
	public void Write_WithMgmtHavingNoFieldsSet_EmitsNoMgmtBlock()
	{
		// Arrange
		ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("lab1").WithMgmt(new ContainerLabMgmtNetwork()).Build();

		// Act
		string document = ContainerLabTopologyDocumentWriter.Write(topology);

		// Assert
		Assert.DoesNotContain("mgmt:", document, StringComparison.Ordinal);
	}

	/// <summary>Verifies that a literal '$' is escaped to "$$" in the rendered document at each validated field position: node name, kind, image, env value, label value, and cmd.</summary>
	[Fact]
	public void Write_EscapesDollarSignInEveryFieldPosition()
	{
		// Arrange
		ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("lab1")
			.AddNode(
				"n$1",
				kind: "linux$kind",
				image: "alpine:3.20$img",
				env: new Dictionary<string, string> { ["KEY"] = "$value" },
				labels: new Dictionary<string, string> { ["team"] = "$netops" },
				cmd: "echo $PATH")
			.Build();

		// Act
		string document = ContainerLabTopologyDocumentWriter.Write(topology);

		// Assert
		Assert.Contains("\"n$$1\":", document, StringComparison.Ordinal);
		Assert.Contains("kind: \"linux$$kind\"", document, StringComparison.Ordinal);
		Assert.Contains("image: \"alpine:3.20$$img\"", document, StringComparison.Ordinal);
		Assert.Contains("\"KEY\": \"$$value\"", document, StringComparison.Ordinal);
		Assert.Contains("\"team\": \"$$netops\"", document, StringComparison.Ordinal);
		Assert.Contains("cmd: \"echo $$PATH\"", document, StringComparison.Ordinal);
	}

	/// <summary>Verifies template-injection rejection at the node-name field position.</summary>
	[Fact]
	public void Write_WithTemplateInjectionInNodeName_Throws()
	{
		// Arrange
		ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("lab1").AddNode("{{.Name}}").Build();

		// Act
		void act() => ContainerLabTopologyDocumentWriter.Write(topology);

		// Assert
		Assert.Throws<ContainerLabException>(act);
	}

	/// <summary>Verifies template-injection rejection at the image field position.</summary>
	[Fact]
	public void Write_WithTemplateInjectionInImage_Throws()
	{
		// Arrange
		ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("lab1").AddNode("n1", image: "alpine:{{.Tag}}").Build();

		// Act
		void act() => ContainerLabTopologyDocumentWriter.Write(topology);

		// Assert
		Assert.Throws<ContainerLabException>(act);
	}

	/// <summary>Verifies template-injection rejection at the env-value field position.</summary>
	[Fact]
	public void Write_WithTemplateInjectionInEnvValue_Throws()
	{
		// Arrange
		ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("lab1")
			.AddNode("n1", env: new Dictionary<string, string> { ["KEY"] = "{{.Secret}}" })
			.Build();

		// Act
		void act() => ContainerLabTopologyDocumentWriter.Write(topology);

		// Assert
		Assert.Throws<ContainerLabException>(act);
	}

	/// <summary>Verifies template-injection rejection at the label-value field position.</summary>
	[Fact]
	public void Write_WithTemplateInjectionInLabelValue_Throws()
	{
		// Arrange
		ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("lab1")
			.AddNode("n1", labels: new Dictionary<string, string> { ["team"] = "{{.Name}}" })
			.Build();

		// Act
		void act() => ContainerLabTopologyDocumentWriter.Write(topology);

		// Assert
		Assert.Throws<ContainerLabException>(act);
	}

	/// <summary>Verifies template-injection rejection at the cmd field position.</summary>
	[Fact]
	public void Write_WithTemplateInjectionInCmd_Throws()
	{
		// Arrange
		ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("lab1").AddNode("n1", cmd: "echo {{.Value}}").Build();

		// Act
		void act() => ContainerLabTopologyDocumentWriter.Write(topology);

		// Assert
		Assert.Throws<ContainerLabException>(act);
	}

	/// <summary>Verifies template-injection rejection at the link-endpoint field position.</summary>
	[Fact]
	public void Write_WithTemplateInjectionInLinkEndpoint_Throws()
	{
		// Arrange
		ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("lab1")
			.AddNode("n1")
			.AddNode("n2")
			.AddLink("{{.Node}}:eth1", "n2:eth1")
			.Build();

		// Act
		void act() => ContainerLabTopologyDocumentWriter.Write(topology);

		// Assert
		Assert.Throws<ContainerLabException>(act);
	}

	/// <summary>
	/// Verifies that a backslash, a double quote, and an embedded newline in a scalar value are all escaped as YAML
	/// double-quoted-scalar escape sequences rather than corrupting the document's line structure: the rendered
	/// document still has exactly the number of real lines a cmd field with no embedded newline would produce.
	/// </summary>
	[Fact]
	public void Write_EscapesBackslashQuoteAndNewline_WithoutCorruptingDocumentStructure()
	{
		// Arrange
		ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("lab")
			.AddNode("n1", cmd: "echo \"hi\"\nline2\\end")
			.Build();

		// Act
		string document = ContainerLabTopologyDocumentWriter.Write(topology);

		// Assert
		Assert.Contains("\\\"hi\\\"", document, StringComparison.Ordinal);
		Assert.Contains("\\n", document, StringComparison.Ordinal);
		Assert.Contains("\\\\end", document, StringComparison.Ordinal);

		// name / topology: / nodes: / "n1": / cmd: ... / links: [] -> 6 real lines, each terminated by '\n'.
		Assert.Equal(7, document.Split('\n').Length);
	}

	/// <summary>Verifies that a link with only one endpoint is rejected, even when constructed directly rather than through the builder.</summary>
	[Fact]
	public void Write_WithLinkHavingOneEndpoint_Throws()
	{
		// Arrange
		ContainerLabTopology topology = new()
		{
			Name = "lab1",
			Links = [new ContainerLabLink { Endpoints = ["n1:eth1"] }],
		};

		// Act
		void act() => ContainerLabTopologyDocumentWriter.Write(topology);

		// Assert
		Assert.Throws<ArgumentException>(act);
	}

	/// <summary>Verifies that a link with three endpoints is rejected, even when constructed directly rather than through the builder.</summary>
	[Fact]
	public void Write_WithLinkHavingThreeEndpoints_Throws()
	{
		// Arrange
		ContainerLabTopology topology = new()
		{
			Name = "lab1",
			Links = [new ContainerLabLink { Endpoints = ["n1:eth1", "n2:eth1", "n3:eth1"] }],
		};

		// Act
		void act() => ContainerLabTopologyDocumentWriter.Write(topology);

		// Assert
		Assert.Throws<ArgumentException>(act);
	}
}
