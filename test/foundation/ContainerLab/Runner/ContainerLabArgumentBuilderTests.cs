// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Runner;

/// <summary>
/// Docker-free unit tests of <see cref="ContainerLabArgumentBuilder"/>: every subcommand's exact argv shape, with no helper container and no process
/// involved.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContainerLabArgumentBuilderTests
{
	/// <summary>Verifies the argv for <c>validate -t &lt;path&gt;</c>.</summary>
	[Fact]
	public void BuildValidate_WithPath_ReturnsValidateArgv()
	{
		// Arrange
		const string path = "/work/lab.clab.yml";

		// Act
		IReadOnlyList<string> argv = ContainerLabArgumentBuilder.BuildValidate(path);

		// Assert
		Assert.Equal(["validate", "-t", path], argv);
	}

	/// <summary>Verifies that a blank topology path is rejected (a <see langword="null"/> path raises the <see cref="ArgumentNullException"/> subtype).</summary>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	public void BuildValidate_WithBlankPath_Throws(string? path) =>
		// Arrange / Act / Assert
		Assert.ThrowsAny<ArgumentException>(() => ContainerLabArgumentBuilder.BuildValidate(path!));

	/// <summary>Verifies the argv for <c>deploy -t &lt;path&gt;</c>.</summary>
	[Fact]
	public void BuildDeploy_WithTopologyPath_ReturnsDeployArgv()
	{
		// Arrange
		const string path = "/work/lab.clab.yml";

		// Act
		IReadOnlyList<string> argv = ContainerLabArgumentBuilder.BuildDeploy(path);

		// Assert
		Assert.Equal(["deploy", "-t", path], argv);
	}

	/// <summary>Verifies the argv for <c>destroy -t &lt;path&gt; --cleanup</c>.</summary>
	[Fact]
	public void BuildDestroy_WithTopologyPath_ReturnsCleanupArgv()
	{
		// Arrange
		const string path = "/work/lab.clab.yml";

		// Act
		IReadOnlyList<string> argv = ContainerLabArgumentBuilder.BuildDestroy(path);

		// Assert
		Assert.Equal(["destroy", "-t", path, "--cleanup"], argv);
	}

	/// <summary>Verifies the argv for plain <c>inspect -t &lt;path&gt; --format json</c>.</summary>
	[Fact]
	public void BuildInspect_WithTopologyPath_ReturnsInspectArgv()
	{
		// Arrange
		const string path = "/work/lab.clab.yml";

		// Act
		IReadOnlyList<string> argv = ContainerLabArgumentBuilder.BuildInspect(path);

		// Assert
		Assert.Equal(["inspect", "-t", path, "--format", "json"], argv);
	}

	/// <summary>
	/// Verifies the argv for <c>exec</c>, including the required <c>-t</c> topology scope: omitting it would let <c>--label clab-node-name=&lt;node&gt;</c>
	/// match a same-named node in every other lab on the host, not just this one.
	/// </summary>
	[Fact]
	public void BuildExec_WithTopologyPathNodeAndCommand_IncludesRequiredTopologyScope()
	{
		// Arrange
		const string path = "/work/lab.clab.yml";
		const string node = "r1";
		const string command = "ip link show eth1";

		// Act
		IReadOnlyList<string> argv = ContainerLabArgumentBuilder.BuildExec(path, node, command);

		// Assert
		Assert.Equal(["exec", "-t", path, "--label", "clab-node-name=r1", "--cmd", command, "--format", "json"], argv);
	}

	/// <summary>Verifies that the exec command is passed through as a single argv element, never wrapped in literal shell quote characters.</summary>
	[Fact]
	public void BuildExec_DoesNotShellQuoteTheCommand()
	{
		// Arrange
		const string command = "echo \"hello world\"";

		// Act
		IReadOnlyList<string> argv = ContainerLabArgumentBuilder.BuildExec("/work/lab.clab.yml", "r1", command);

		// Assert
		Assert.Equal(command, argv[^3]);
	}

	/// <summary>Verifies that a blank node name or command is rejected.</summary>
	[Theory]
	[InlineData("", "cmd")]
	[InlineData("node", "")]
	[InlineData(" ", "cmd")]
	public void BuildExec_WithBlankNodeOrCommand_Throws(string node, string command) =>
		// Arrange / Act / Assert
		Assert.Throws<ArgumentException>(() => ContainerLabArgumentBuilder.BuildExec("/work/lab.clab.yml", node, command));

	/// <summary>Verifies the minimal argv for <c>tools netem set</c> with no impairment flags, using containerlab's own default prefix.</summary>
	[Fact]
	public void BuildNetemSet_WithNoImpairments_ReturnsMinimalNetemSetArgv()
	{
		// Arrange / Act
		IReadOnlyList<string> argv = ContainerLabArgumentBuilder.BuildNetemSet(prefix: null, "lab1", "r1", "eth1");

		// Assert
		Assert.Equal(["tools", "netem", "set", "-n", "clab-lab1-r1", "-i", "eth1"], argv);
	}

	/// <summary>Verifies that every impairment flag is appended, in the documented order, when supplied.</summary>
	[Fact]
	public void BuildNetemSet_WithEveryImpairment_AppendsEveryFlagInOrder()
	{
		// Arrange / Act
		IReadOnlyList<string> argv = ContainerLabArgumentBuilder.BuildNetemSet(
			prefix: null,
			"lab1",
			"r1",
			"eth1",
			delay: "100ms",
			jitter: "10ms",
			lossPercent: 5.5,
			rate: "1000kbit",
			corruptionPercent: 0.5);

		// Assert
		Assert.Equal(
			["tools", "netem", "set", "-n", "clab-lab1-r1", "-i", "eth1", "--delay", "100ms", "--jitter", "10ms", "--loss", "5.5", "--rate", "1000kbit", "--corruption", "0.5"],
			argv);
	}

	/// <summary>Verifies that a non-default prefix is actually used in the resolved <c>-n</c> value.</summary>
	[Fact]
	public void BuildNetemSet_WithNonDefaultPrefix_UsesPrefixInNodeRef()
	{
		// Arrange / Act
		IReadOnlyList<string> argv = ContainerLabArgumentBuilder.BuildNetemSet("myprefix", "lab1", "r1", "eth1");

		// Assert
		Assert.Equal(["tools", "netem", "set", "-n", "myprefix-lab1-r1", "-i", "eth1"], argv);
	}

	/// <summary>Verifies the argv for <c>tools netem reset</c>, using containerlab's own default prefix.</summary>
	[Fact]
	public void BuildNetemReset_WithNodeAndInterface_ReturnsNetemResetArgv()
	{
		// Arrange / Act
		IReadOnlyList<string> argv = ContainerLabArgumentBuilder.BuildNetemReset(prefix: null, "lab1", "r1", "eth1");

		// Assert
		Assert.Equal(["tools", "netem", "reset", "-n", "clab-lab1-r1", "-i", "eth1"], argv);
	}

	/// <summary>Verifies that a non-default prefix is actually used in the resolved <c>-n</c> value for <c>tools netem reset</c>.</summary>
	[Fact]
	public void BuildNetemReset_WithNonDefaultPrefix_UsesPrefixInNodeRef()
	{
		// Arrange / Act
		IReadOnlyList<string> argv = ContainerLabArgumentBuilder.BuildNetemReset("myprefix", "lab1", "r1", "eth1");

		// Assert
		Assert.Equal(["tools", "netem", "reset", "-n", "myprefix-lab1-r1", "-i", "eth1"], argv);
	}

	/// <summary>
	/// CONFIRMED against the real pinned image, captured twice (independent Docker-gated runs, identical result both times): the bare topology node name
	/// fails (<c>Error response from daemon: No such container: n1.</c>, exit 1); the full <c>clab-&lt;lab&gt;-&lt;node&gt;</c> container name succeeds
	/// (exit 0, impairment table printed). See <see cref="ContainerLabArgumentBuilder.ResolveNetemNodeRef(string, string, string)"/>'s own remarks.
	/// </summary>
	[Fact]
	public void ResolveNetemNodeRef_WithLabAndNodeNameAndNoPrefix_ReturnsDefaultPrefixedContainerName()
	{
		// Arrange
		const string labName = "my-lab";
		const string nodeName = "r1";

		// Act
		string reference = ContainerLabArgumentBuilder.ResolveNetemNodeRef(prefix: null, labName, nodeName);

		// Assert
		Assert.Equal($"clab-{labName}-{nodeName}", reference);
	}

	/// <summary>Verifies that a non-default prefix is used in place of containerlab's own default <c>"clab"</c> prefix.</summary>
	[Fact]
	public void ResolveNetemNodeRef_WithNonDefaultPrefix_ReturnsPrefixedContainerName()
	{
		// Arrange
		const string prefix = "myprefix";
		const string labName = "my-lab";
		const string nodeName = "r1";

		// Act
		string reference = ContainerLabArgumentBuilder.ResolveNetemNodeRef(prefix, labName, nodeName);

		// Assert
		Assert.Equal($"{prefix}-{labName}-{nodeName}", reference);
	}

	/// <summary>Verifies that a blank lab name or node name is rejected when resolving the netem node reference.</summary>
	[Theory]
	[InlineData("", "r1")]
	[InlineData("lab1", "")]
	public void ResolveNetemNodeRef_WithBlankLabOrNodeName_Throws(string labName, string nodeName) =>
		// Arrange / Act / Assert
		Assert.Throws<ArgumentException>(() => ContainerLabArgumentBuilder.ResolveNetemNodeRef(prefix: null, labName, nodeName));
}
