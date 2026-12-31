// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Tests of the rule that every owner a verb records equals the name of the assembly that defines the verb: the owner constants of each project of the nettiller product are read from the sources and compared with the assembly
/// name that the build gives the project. The probes prove that the rule fails on a constant that names another assembly, cannot be read, or is not a constant, and stays quiet on the shapes that are allowed.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class FeatureOwnerRuleTests
{
	/// <summary>
	/// Verifies, with literals, the assembly name that the build gives a project of the product: the name of the project behind the prefix of the product.
	/// </summary>
	[Fact]
	public void ExpectedOwner_OnProjectNames_PutsThePrefixInFront()
	{
		// Arrange

		// Act
		string health = FeatureOwnerRules.ExpectedOwner("NetTiller.Health");
		string ssh = FeatureOwnerRules.ExpectedOwner("NetTiller.Protocol.Ssh");

		// Assert
		Assert.Equal("GoldBull.NetTiller.Health", health);
		Assert.Equal("GoldBull.NetTiller.Protocol.Ssh", ssh);
	}

	/// <summary>
	/// Verifies that a project name that is missing or blank is refused, by the expected-name function and by the check that uses it, because no assembly name can be built from it.
	/// </summary>
	[Fact]
	public void ExpectedOwner_OnAMissingOrBlankProjectName_Throws()
	{
		// Arrange
		CSharpSourceFile file = Source("src/nettiller/Acme/First.cs", "namespace Probe; public sealed class Plain { }");

		// Act
		ArgumentNullException missing = Assert.Throws<ArgumentNullException>(() => FeatureOwnerRules.ExpectedOwner(null!));
		ArgumentException blank = Assert.Throws<ArgumentException>(() => FeatureOwnerRules.ExpectedOwner(" "));
		ArgumentException empty = Assert.Throws<ArgumentException>(() => FeatureOwnerRules.ExpectedOwner(string.Empty));
		ArgumentException checkBlank = Assert.Throws<ArgumentException>(() => FeatureOwnerRules.Check("\t", [file]));

		// Assert
		Assert.Equal("projectName", missing.ParamName);
		Assert.Equal("projectName", blank.ParamName);
		Assert.Equal("projectName", empty.ParamName);
		Assert.Equal("projectName", checkBlank.ParamName);
	}

	/// <summary>
	/// Verifies the shapes of an owner constant that pass: a literal that equals the assembly name, a constant that names another owner constant (resolved by type and name), the constant of the core, and the sources that name an
	/// owner only in a comment or a string, hold other constants, or hold no owner at all.
	/// </summary>
	/// <param name="first">The first source of the probe project.</param>
	/// <param name="second">The second source of the probe project, or an empty string.</param>
	[Theory]
	[InlineData("namespace Probe; internal static class V { internal const string OWNER = \"GoldBull.NetTiller.Acme\"; }", "")]
	[InlineData("namespace Probe; internal static class V { private const string OWNER = \"GoldBull.NetTiller.Acme\"; internal const string NAME = \"other\"; }", "")]
	[InlineData("namespace Probe; internal static class V { internal const string OWNER = \"GoldBull.NetTiller.Acme\"; }", "namespace Probe; internal static class Log { internal const string OWNER = V.OWNER; }")]
	[InlineData("namespace Probe; internal static class V { internal const string OWNER = \"GoldBull.NetTiller.Acme\"; }", "namespace Probe; internal static class Log { internal const string OWNER = Probe.V.OWNER; }")]
	[InlineData("namespace Probe; internal static class V { internal const string OWNER = Probe.W.OWNER; } internal static class W { internal const string OWNER = \"GoldBull.NetTiller.Acme\"; }", "")]
	[InlineData("namespace Probe; internal static class FeatureOwners { internal const string CORE = \"GoldBull.NetTiller.Acme\"; internal const string ALIAS = CORE; }", "")]
	[InlineData("namespace Probe; internal static class V { internal const string NAME = \"anything\"; internal const string Owner = \"anything\"; }", "")]
	[InlineData("namespace Probe;\n/// <remarks>Write <c>private const string OWNER = \"Contoso.Hosting\";</c> in the class.</remarks>\ninternal static class V\n{\n\t// internal const string OWNER = \"Contoso.Hosting\";\n\tinternal const string TEXT = \"private const string OWNER = \\\"Contoso.Hosting\\\";\";\n}\n", "")]
	[InlineData("namespace Probe; internal static class V { internal static void Run() { const string OWNER = \"Contoso.Hosting\"; _ = OWNER; } }", "")]
	[InlineData("namespace Probe; public sealed class Plain { }", "")]
	[InlineData("namespace Probe; internal static class V { internal const int OWNER = 22; }", "")]
	[InlineData("namespace Probe; internal static class V { internal static int OWNER = 22; }", "")]
	[InlineData("namespace Probe; internal static class V { internal static readonly object OWNER = new(); }", "")]
	public void Check_OnAnOwnerThatIsTheAssemblyNameOrNoOwner_ReportsNothing(string first, string second)
	{
		// Arrange
		List<CSharpSourceFile> files = [Source("src/nettiller/Acme/First.cs", first)];

		if (!string.IsNullOrEmpty(second))
		{
			files.Add(Source("src/nettiller/Acme/Second.cs", second));
		}

		// Act
		IReadOnlyList<SourceViolation> violations = FeatureOwnerRules.Check("NetTiller.Acme", files);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that the constant of the core is judged like any other: the class that holds the owner of the core is read whatever the name of its constant, and it must equal the assembly name of the project that holds it.
	/// </summary>
	[Fact]
	public void Check_OnTheOwnersClassOfTheCore_JudgesEveryConstantOfIt()
	{
		// Arrange
		CSharpSourceFile owners = Source("src/nettiller/Core/FeatureOwners.cs", "namespace Probe; internal static class FeatureOwners { internal const string CORE = \"GoldBull.NetTiller.Core\"; }");

		// Act
		IReadOnlyList<SourceViolation> inTheCore = FeatureOwnerRules.Check("NetTiller.Core", [owners]);
		IReadOnlyList<SourceViolation> elsewhere = FeatureOwnerRules.Check("NetTiller.Acme", [owners]);

		// Assert
		Assert.Empty(inTheCore);
		SourceViolation violation = Assert.Single(elsewhere);
		Assert.Contains("FeatureOwners.CORE", violation.Detail, StringComparison.Ordinal);
		Assert.Contains("\"GoldBull.NetTiller.Core\"", violation.Detail, StringComparison.Ordinal);
		Assert.Contains("\"GoldBull.NetTiller.Acme\"", violation.Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an owner constant that is not the assembly name of its project is reported, with the constant, its value and the expected name: another project's name, no prefix, another case, a suffix, and an alias of a
	/// constant that holds a wrong value.
	/// </summary>
	/// <param name="first">The first source of the probe project.</param>
	/// <param name="second">The second source of the probe project, or an empty string.</param>
	/// <param name="value">The wrong value that the finding quotes.</param>
	[Theory]
	[InlineData("namespace Probe; internal static class V { internal const string OWNER = \"GoldBull.NetTiller.Other\"; }", "", "GoldBull.NetTiller.Other")]
	[InlineData("namespace Probe; internal static class V { internal const string OWNER = \"NetTiller.Acme\"; }", "", "NetTiller.Acme")]
	[InlineData("namespace Probe; internal static class V { internal const string OWNER = \"Acme\"; }", "", "Acme")]
	[InlineData("namespace Probe; internal static class V { internal const string OWNER = \"goldbull.nettiller.acme\"; }", "", "goldbull.nettiller.acme")]
	[InlineData("namespace Probe; internal static class V { internal const string OWNER = \"GoldBull.NetTiller.Acme.Tests\"; }", "", "GoldBull.NetTiller.Acme.Tests")]
	[InlineData("namespace Probe; internal static class V { internal const string OWNER = \"GoldBull.NetTiller.Acme \"; }", "", "GoldBull.NetTiller.Acme ")]
	[InlineData("namespace Probe; internal static class V { internal const string OWNER = \"\"; }", "", "")]
	[InlineData("namespace Probe; internal static class V { internal const String OWNER = \"GoldBull.NetTiller.Other\"; }", "", "GoldBull.NetTiller.Other")]
	[InlineData("namespace Probe; internal static class V { internal const string OWNER = \"GoldBull.NetTiller.Wrong\"; }", "namespace Probe; internal static class Log { internal const string OWNER = V.OWNER; }", "GoldBull.NetTiller.Wrong")]
	public void Check_OnAnOwnerThatIsNotTheAssemblyName_ReportsTheConstantAndBothNames(string first, string second, string value)
	{
		// Arrange
		List<CSharpSourceFile> files = [Source("src/nettiller/Acme/First.cs", first)];

		if (!string.IsNullOrEmpty(second))
		{
			files.Add(Source("src/nettiller/Acme/Second.cs", second));
		}

		// Act
		IReadOnlyList<SourceViolation> violations = FeatureOwnerRules.Check("NetTiller.Acme", files);

		// Assert
		SourceViolation violation = violations[0];
		Assert.Equal("feature-owner", violation.Rule);
		Assert.Equal("src/nettiller/Acme/First.cs", violation.File);
		Assert.Contains($"\"{value}\"", violation.Detail, StringComparison.Ordinal);
		Assert.Contains("\"GoldBull.NetTiller.Acme\"", violation.Detail, StringComparison.Ordinal);
		Assert.Equal(string.IsNullOrEmpty(second) ? 1 : 2, violations.Count);
	}

	/// <summary>
	/// Verifies that an owner that the rule cannot read is reported as unreadable and not guessed: a computed value, a constant that names a constant of no source, a constant that names itself and a cycle of constants.
	/// </summary>
	/// <param name="source">The source of the probe project.</param>
	/// <param name="count">The number of findings.</param>
	[Theory]
	[InlineData("namespace Probe; internal static class V { internal const string OWNER = \"GoldBull.\" + \"NetTiller.Acme\"; }", 1)]
	[InlineData("namespace Probe; internal static class V { internal const string OWNER = $\"GoldBull.{Name}\"; }", 1)]
	[InlineData("namespace Probe; internal static class V { internal const string OWNER = Missing.OWNER; }", 1)]
	[InlineData("namespace Probe; internal static class V { internal const string OWNER = OWNER; }", 1)]
	[InlineData("namespace Probe; internal static class V { internal const string OWNER = W.OWNER; } internal static class W { internal const string OWNER = V.OWNER; }", 2)]
	public void Check_OnAnOwnerThatCannotBeRead_ReportsItAsUnreadable(string source, int count)
	{
		// Arrange
		CSharpSourceFile file = Source("src/nettiller/Acme/First.cs", source);

		// Act
		IReadOnlyList<SourceViolation> violations = FeatureOwnerRules.Check("NetTiller.Acme", [file]);

		// Assert
		Assert.Equal(count, violations.Count);
		Assert.All(violations, static violation => Assert.Contains("cannot be read", violation.Detail, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that an owner field that is not a constant is reported, because an owner read from the assembly at run time is not a constant and costs the package its trimming and native-AOT compatibility.
	/// </summary>
	/// <param name="declaration">The declaration of the field.</param>
	[Theory]
	[InlineData("internal static readonly string OWNER = typeof(V).Assembly.GetName().Name!;")]
	[InlineData("internal static string OWNER = \"GoldBull.NetTiller.Acme\";")]
	[InlineData("internal readonly string OWNER = \"GoldBull.NetTiller.Acme\";")]
	[InlineData("internal static String OWNER = \"GoldBull.NetTiller.Acme\";")]
	public void Check_OnAnOwnerFieldThatIsNotAConstant_ReportsIt(string declaration)
	{
		// Arrange
		CSharpSourceFile file = Source("src/nettiller/Acme/First.cs", $"namespace Probe; internal sealed class V {{ {declaration} }}");

		// Act
		IReadOnlyList<SourceViolation> violations = FeatureOwnerRules.Check("NetTiller.Acme", [file]);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Contains("must be a constant", violation.Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies what the constants reader returns: the type, the name, the line and the value of each owner constant, with an alias resolved to the literal that it names and an unreadable value left empty.
	/// </summary>
	[Fact]
	public void ReadOwnerConstants_OnLiteralsAndAliases_ResolvesTheValues()
	{
		// Arrange
		CSharpSourceFile first = Source("src/nettiller/Acme/First.cs", "namespace Probe;\n\ninternal static class V\n{\n\tinternal const string OWNER = \"GoldBull.NetTiller.Acme\";\n}\n");
		CSharpSourceFile second = Source("src/nettiller/Acme/Second.cs", "namespace Probe;\n\ninternal static class Log\n{\n\tinternal const string OWNER = V.OWNER;\n}\n\ninternal static class Bad\n{\n\tinternal const string OWNER = Missing.OWNER;\n}\n");

		// Act
		IReadOnlyList<OwnerConstant> constants = FeatureOwnerRules.ReadOwnerConstants([first, second]);

		// Assert
		Assert.Equal(
			[
				new OwnerConstant("V", "OWNER", "GoldBull.NetTiller.Acme", "src/nettiller/Acme/First.cs", 5),
				new OwnerConstant("Log", "OWNER", "GoldBull.NetTiller.Acme", "src/nettiller/Acme/Second.cs", 5),
				new OwnerConstant("Bad", "OWNER", null, "src/nettiller/Acme/Second.cs", 10),
			],
			constants);
	}

	/// <summary>
	/// Verifies, on the tree, that every owner constant of every project below <c>src/nettiller</c> equals the assembly name of its project, and that the rule reads the owners that are known to exist (the core, the health package, both
	/// protocol packages with their log classes that alias the constant) with the values that they must have.
	/// </summary>
	[Fact]
	public void OwnerConstants_OnTheTree_ShouldEqualTheAssemblyNameOfTheirProject()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		IReadOnlyList<string> tracked = RepositoryFiles.Enumerate(root, FeatureVerbRules.SCAN_ROOT);
		string[] projects = [.. tracked.Where(static path => path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))];
		List<string> violations = [];
		List<OwnerConstant> constants = [];

		// Act
		foreach (string project in projects)
		{
			List<CSharpSourceFile> files = [.. EngineSeamRules.SelectOwnFiles(project, tracked).Where(static path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)).Select(path => CSharpSourceFile.Load(root, path))];
			violations.AddRange(FeatureOwnerRules.Check(Path.GetFileNameWithoutExtension(project), files).Select(static violation => violation.ToString()));
			constants.AddRange(FeatureOwnerRules.ReadOwnerConstants(files));
		}

		// Assert
		Assert.Contains(constants, static constant => constant is { Type: "FeatureOwners", Name: "CORE", Value: "GoldBull.NetTiller.Core" });
		Assert.Contains(constants, static constant => constant is { Type: "NetTillerHealthChecksBuilderExtensions", Name: "OWNER", Value: "GoldBull.NetTiller.Health" });
		Assert.Contains(constants, static constant => constant is { Type: "NetTillerSshBuilderExtensions", Name: "OWNER", Value: "GoldBull.NetTiller.Protocol.Ssh" });
		Assert.Contains(constants, static constant => constant is { Type: "SshLog", Name: "OWNER", Value: "GoldBull.NetTiller.Protocol.Ssh" });
		Assert.Contains(constants, static constant => constant is { Type: "TelnetLog", Name: "OWNER", Value: "GoldBull.NetTiller.Protocol.Telnet" });
		Assert.True(constants.Count >= 8, $"Only {constants.Count} owner constants were found.");
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Owner constants that do not equal the assembly name of their project", violations));
	}

	/// <summary>
	/// Verifies the owner that the RESTCONF package must record, the assembly name of the package: that constant passes and the name of another protocol package is reported.
	/// </summary>
	[Fact]
	public void Check_OnTheOwnerOfTheRestConfPackage_AcceptsItsAssemblyNameOnly()
	{
		// Arrange
		CSharpSourceFile own = Source("src/nettiller/Protocol/RestConf/First.cs", "namespace Probe; internal static class V { internal const string OWNER = \"GoldBull.NetTiller.Protocol.RestConf\"; }");
		CSharpSourceFile other = Source("src/nettiller/Protocol/RestConf/First.cs", "namespace Probe; internal static class V { internal const string OWNER = \"GoldBull.NetTiller.Protocol.Ssh\"; }");

		// Act
		IReadOnlyList<SourceViolation> accepted = FeatureOwnerRules.Check("NetTiller.Protocol.RestConf", [own]);
		IReadOnlyList<SourceViolation> reported = FeatureOwnerRules.Check("NetTiller.Protocol.RestConf", [other]);

		// Assert
		Assert.Equal("GoldBull.NetTiller.Protocol.RestConf", FeatureOwnerRules.ExpectedOwner("NetTiller.Protocol.RestConf"));
		Assert.Empty(accepted);
		Assert.Single(reported);
	}

	/// <summary>
	/// Verifies, with literals, the owner of a layer of a pack: the step layer and the activity layer record their features under the assembly of the core of their pack, because the feature they register is the pack's, and every other
	/// project, the contracts and bodies of a pack and the built-in engine layers included, under its own.
	/// </summary>
	[Fact]
	public void ExpectedOwner_OnTheLayersOfAPack_NamesTheCoreOfThePack()
	{
		// Arrange
		string[] layers = ["NetTiller.Protocol.RestConf.Workflow.Steps", "NetTiller.Protocol.RestConf.DTFx.Activities", "NetTiller.Governance.Workflow.Steps", "NetTiller.Management.State.DTFx.Activities"];
		string[] own = ["NetTiller.Workflow.Steps", "NetTiller.DTFx.Activities", "NetTiller.Protocol.RestConf.Workflow.Abstractions", "NetTiller.Protocol.RestConf.Workflow", "NetTiller.Governance.Workflow", "NetTiller.Protocol.RestConf"];

		// Act
		string[] forLayers = [.. layers.Select(static name => FeatureOwnerRules.ExpectedOwner(name))];
		string[] forOthers = [.. own.Select(static name => FeatureOwnerRules.ExpectedOwner(name))];

		// Assert
		Assert.Equal(["GoldBull.NetTiller.Protocol.RestConf", "GoldBull.NetTiller.Protocol.RestConf", "GoldBull.NetTiller.Governance", "GoldBull.NetTiller.Management.State"], forLayers);
		Assert.Equal([.. own.Select(static name => "GoldBull." + name)], forOthers);
	}

	/// <summary>
	/// Verifies that the owner constant of a layer of a pack is judged against the core of the pack: the name of the core passes, and the name of the layer itself and the name of another pack are reported with the expected name.
	/// </summary>
	/// <param name="value">The value of the constant.</param>
	/// <param name="accepted">Whether the value is the owner of the layer.</param>
	[Theory]
	[InlineData("GoldBull.NetTiller.Protocol.RestConf", true)]
	[InlineData("GoldBull.NetTiller.Protocol.RestConf.Workflow.Steps", false)]
	[InlineData("GoldBull.NetTiller.Protocol.Ssh", false)]
	public void Check_OnTheOwnerOfAStepLayer_AcceptsTheCoreOfThePackOnly(string value, bool accepted)
	{
		// Arrange
		CSharpSourceFile file = Source("src/nettiller/Protocol/RestConf/Workflow/Steps/Names.cs", $"namespace Probe; internal static class Names {{ internal const string OWNER = \"{value}\"; }}");

		// Act
		IReadOnlyList<SourceViolation> violations = FeatureOwnerRules.Check("NetTiller.Protocol.RestConf.Workflow.Steps", [file]);

		// Assert
		Assert.Equal(accepted ? 0 : 1, violations.Count);
		Assert.All(violations, static violation => Assert.Contains("\"GoldBull.NetTiller.Protocol.RestConf\"", violation.Detail, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies, on the tree, that the RESTCONF package records its features under its own assembly name, through the owner constant of its verbs. The sources are read from disk, so the package is judged before its first commit.
	/// </summary>
	[Fact]
	public void OwnerConstants_OfTheRestConfPackageOnTheTree_ShouldHoldItsAssemblyName()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ProjectNode? package = graph.Find("NetTiller.Protocol.RestConf");
		Assert.True(package is not null, "NetTiller.Protocol.RestConf does not exist under src/");

		// Act
		IReadOnlyList<CSharpSourceFile> files = EndpointRegistrationRuleTests.ReadSources(graph.RepositoryRoot, package.RelativePath);
		IReadOnlyList<OwnerConstant> constants = FeatureOwnerRules.ReadOwnerConstants(files);

		// Assert
		Assert.Contains(constants, static constant => constant is { Type: "RestConfBuilderExtensions", Name: "OWNER", Value: "GoldBull.NetTiller.Protocol.RestConf" });
		Assert.Empty(FeatureOwnerRules.Check(package.Name, files));
	}

	/// <summary>
	/// Verifies the owner that the NETCONF package and the layers of its pack must record: the assembly name of the package passes, the name of another protocol package is reported, and the step and activity layers take the
	/// owner of the package while the other projects of the pack take their own.
	/// </summary>
	[Fact]
	public void Check_OnTheOwnerOfTheNetConfPackage_AcceptsItsAssemblyNameOnly()
	{
		// Arrange
		CSharpSourceFile own = Source("src/nettiller/Protocol/NetConf/First.cs", "namespace Probe; internal static class V { internal const string OWNER = \"GoldBull.NetTiller.Protocol.NetConf\"; }");
		CSharpSourceFile other = Source("src/nettiller/Protocol/NetConf/First.cs", "namespace Probe; internal static class V { internal const string OWNER = \"GoldBull.NetTiller.Protocol.Ssh\"; }");

		// Act
		IReadOnlyList<SourceViolation> accepted = FeatureOwnerRules.Check("NetTiller.Protocol.NetConf", [own]);
		IReadOnlyList<SourceViolation> reported = FeatureOwnerRules.Check("NetTiller.Protocol.NetConf", [other]);

		// Assert
		Assert.Empty(accepted);
		Assert.Single(reported);
		Assert.Equal("GoldBull.NetTiller.Protocol.NetConf", FeatureOwnerRules.ExpectedOwner("NetTiller.Protocol.NetConf.Workflow.Steps"));
		Assert.Equal("GoldBull.NetTiller.Protocol.NetConf", FeatureOwnerRules.ExpectedOwner("NetTiller.Protocol.NetConf.DTFx.Activities"));
		Assert.Equal("GoldBull.NetTiller.Protocol.NetConf.DTFx", FeatureOwnerRules.ExpectedOwner("NetTiller.Protocol.NetConf.DTFx"));
	}

	/// <summary>
	/// Verifies, on the tree, that the NETCONF package records its features under its own assembly name, through the owner constant of its verbs. The sources are read from disk, so the package is judged before its first commit.
	/// </summary>
	[Fact]
	public void OwnerConstants_OfTheNetConfPackageOnTheTree_ShouldHoldItsAssemblyName()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ProjectNode? package = graph.Find("NetTiller.Protocol.NetConf");
		Assert.True(package is not null, "NetTiller.Protocol.NetConf does not exist under src/");

		// Act
		IReadOnlyList<CSharpSourceFile> files = EndpointRegistrationRuleTests.ReadSources(graph.RepositoryRoot, package.RelativePath);
		IReadOnlyList<OwnerConstant> constants = FeatureOwnerRules.ReadOwnerConstants(files);

		// Assert
		Assert.Contains(constants, static constant => constant is { Type: "NetConfBuilderExtensions", Name: "OWNER", Value: "GoldBull.NetTiller.Protocol.NetConf" });
		Assert.Empty(FeatureOwnerRules.Check(package.Name, files));
	}

	/// <summary>
	/// Verifies the owner that the gNMI package and the layers of its pack must record: the assembly name of the package passes, the name of another protocol package is reported, and the step and activity layers take the owner of
	/// the package.
	/// </summary>
	[Fact]
	public void Check_OnTheOwnerOfTheGnmiPackage_AcceptsItsAssemblyNameOnly()
	{
		// Arrange
		CSharpSourceFile own = Source("src/nettiller/Protocol/Gnmi/First.cs", "namespace Probe; internal static class V { internal const string OWNER = \"GoldBull.NetTiller.Protocol.Gnmi\"; }");
		CSharpSourceFile other = Source("src/nettiller/Protocol/Gnmi/First.cs", "namespace Probe; internal static class V { internal const string OWNER = \"GoldBull.NetTiller.Protocol.NetConf\"; }");

		// Act
		IReadOnlyList<SourceViolation> accepted = FeatureOwnerRules.Check("NetTiller.Protocol.Gnmi", [own]);
		IReadOnlyList<SourceViolation> reported = FeatureOwnerRules.Check("NetTiller.Protocol.Gnmi", [other]);

		// Assert
		Assert.Empty(accepted);
		Assert.Single(reported);
		Assert.Equal("GoldBull.NetTiller.Protocol.Gnmi", FeatureOwnerRules.ExpectedOwner("NetTiller.Protocol.Gnmi.Workflow.Steps"));
		Assert.Equal("GoldBull.NetTiller.Protocol.Gnmi", FeatureOwnerRules.ExpectedOwner("NetTiller.Protocol.Gnmi.DTFx.Activities"));
	}

	/// <summary>
	/// Verifies the owner that the SNMP package and the layers of its pack must record: the assembly name of the package passes, the name of another protocol package is reported, and the step and activity layers take the owner of
	/// the package.
	/// </summary>
	[Fact]
	public void Check_OnTheOwnerOfTheSnmpPackage_AcceptsItsAssemblyNameOnly()
	{
		// Arrange
		CSharpSourceFile own = Source("src/nettiller/Protocol/Snmp/First.cs", "namespace Probe; internal static class V { internal const string OWNER = \"GoldBull.NetTiller.Protocol.Snmp\"; }");
		CSharpSourceFile other = Source("src/nettiller/Protocol/Snmp/First.cs", "namespace Probe; internal static class V { internal const string OWNER = \"GoldBull.NetTiller.Protocol.NetConf\"; }");

		// Act
		IReadOnlyList<SourceViolation> accepted = FeatureOwnerRules.Check("NetTiller.Protocol.Snmp", [own]);
		IReadOnlyList<SourceViolation> reported = FeatureOwnerRules.Check("NetTiller.Protocol.Snmp", [other]);

		// Assert
		Assert.Empty(accepted);
		Assert.Single(reported);
		Assert.Equal("GoldBull.NetTiller.Protocol.Snmp", FeatureOwnerRules.ExpectedOwner("NetTiller.Protocol.Snmp.Workflow.Steps"));
		Assert.Equal("GoldBull.NetTiller.Protocol.Snmp", FeatureOwnerRules.ExpectedOwner("NetTiller.Protocol.Snmp.DTFx.Activities"));
	}

	/// <summary>
	/// Verifies, on the tree, that the SNMP package records its features under its own assembly name, through the owner constant of its verbs. The sources are read from disk, so the package is judged before its first commit.
	/// </summary>
	[Fact]
	public void OwnerConstants_OfTheSnmpPackageOnTheTree_ShouldHoldItsAssemblyName()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ProjectNode? package = graph.Find("NetTiller.Protocol.Snmp");
		Assert.True(package is not null, "NetTiller.Protocol.Snmp does not exist under src/");

		// Act
		IReadOnlyList<CSharpSourceFile> files = EndpointRegistrationRuleTests.ReadSources(graph.RepositoryRoot, package.RelativePath);
		IReadOnlyList<OwnerConstant> constants = FeatureOwnerRules.ReadOwnerConstants(files);

		// Assert
		Assert.Contains(constants, static constant => constant is { Type: "SnmpBuilderExtensions", Name: "OWNER", Value: "GoldBull.NetTiller.Protocol.Snmp" });
		Assert.Empty(FeatureOwnerRules.Check(package.Name, files));
	}

	private static CSharpSourceFile Source(string path, string text) => CSharpSourceFile.Parse(path, text);
}
