// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

/// <summary>
/// Pins the shape of the native-AOT smoke host (<c>test/nettiller/Integration/AotSmoke</c>): it is published native and run, so it may reach only the libraries that are trim and
/// AOT clean, and it must be built so that the warnings of the trimming and AOT analysis stay countable and fatal.
/// </summary>
/// <remarks>
/// <para>
/// The workflow engine, the Durable Task product and the template-parsing projects (<c>NetTiller.Templates.TextExtract</c>, <c>TextExtract</c>) are outside the host by design: a reference to one of them
/// would put code into the native publish that is not meant to be AOT clean, and the host would stop proving what it exists to prove.
/// </para>
/// <para>
/// The vendor driver projects (<c>NetTiller.Drivers.&lt;Vendor&gt;</c>) reach the host through the umbrella package (<c>NetTiller.Drivers</c>) alone: the host references the umbrella and never a vendor project, the closure of the umbrella is
/// what puts every vendor project into the native publish, and the sources of the host call no verb of a vendor project, only the verbs of the umbrella (a vendor project is in the closure, so such a call would compile).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class NetTillerAotSmokeRuleTests
{
	private const string SMOKE_PROJECT_DIRECTORY = "test/nettiller/Integration/AotSmoke";

	private const string SMOKE_PROJECT_PATH = SMOKE_PROJECT_DIRECTORY + "/NetTiller.Integration.AotSmoke.csproj";

	private const string SMOKE_PROJECT_NAME = "NetTiller.Integration.AotSmoke";

	private static readonly ImmutableArray<string> AllowedSmokeReferences = ["NetTiller.Core", "NetTiller.Health", "NetTiller.Leasing.InMemory", "NetTiller.Protocol.Ssh", "NetTiller.Protocol.Telnet", "NetTiller.Resilience", "NetTiller.Drivers", "NetTiller.Governance.Approval", "NetTiller.Governance.AuditChain", "NetTiller.Governance.DenyLists", "NetTiller.Governance.PolicyEngine"];

	private static readonly ImmutableArray<string> OutsideTheHost = ["NetTiller.Templates.TextExtract", "TextExtract"];

	private static readonly ImmutableArray<(string Name, string Value)> RequiredPublishProperties = [("OutputType", "Exe"), ("PublishAot", "true"), ("IlcTreatWarningsAsErrors", "true"), ("TrimmerSingleWarn", "false"), ("InvariantGlobalization", "true")];

	// The add verbs of the experimental packages: the umbrella leaves those packages out, so a host that wants them calls these.
	private static readonly string[] _experimentalVerbs = ["AddHuaweiDrivers", "AddHuaweiTemplates", "AddPaloAltoDriver", "AddPaloAltoTemplates"];

	/// <summary>
	/// Verifies that the smoke host references exactly the NetTiller projects of the allowed list: <c>NetTiller.Core</c>, the drivers, the health checks, the in-memory lease store, the two transport projects,
	/// the resilience guards and the four governance projects: the plugin set of a client-only deployment.
	/// </summary>
	[Fact]
	public void SmokeHost_ShouldReferenceExactlyTheAllowedNetTillerProjects()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;
		ProjectNode project = NetTillerStandaloneRules.LoadProjectNode(repositoryRoot, SMOKE_PROJECT_PATH);

		// Act
		List<string> violations = NetTillerStandaloneRules.FindUnexpectedReferences(project, AllowedSmokeReferences);

		// Assert
		Assert.Equal(SMOKE_PROJECT_NAME, project.Name);
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Smoke host references out of line with the allowed NetTiller projects", violations));
	}

	/// <summary>
	/// Verifies that nothing the smoke host reaches, directly or through a project it references, is a workflow, Durable Task or template-parsing project, and that no workflow or Durable Task
	/// package is declared or injected on the way.
	/// </summary>
	[Fact]
	public void SmokeHost_ShouldNotReachTheWorkflowDurableTaskOrTemplateProducts()
	{
		// Arrange
		ProjectReferenceGraph srcGraph = ProjectReferenceGraph.Instance;
		string repositoryRoot = srcGraph.RepositoryRoot;
		ProjectNode root = NetTillerStandaloneRules.LoadProjectNode(repositoryRoot, SMOKE_PROJECT_PATH);
		ProjectReferenceGraph graph = ProjectReferenceGraph.Create(repositoryRoot, [.. srcGraph.Projects, root]);
		Dictionary<string, ProjectManifest> manifests = new(NetTillerStandaloneRules.LoadManifests(srcGraph), StringComparer.Ordinal)
		{
			[root.Name] = NetTillerStandaloneRules.LoadManifest(Path.Combine(repositoryRoot, SMOKE_PROJECT_PATH)),
		};
		CentralReferences central = NetTillerStandaloneRules.LoadCentralReferences(repositoryRoot, [Path.Combine(repositoryRoot, SMOKE_PROJECT_PATH)]);

		// Act
		HashSet<string> reached = new(NetTillerStandaloneRules.ClosureOf(graph, root, central).Select(static project => project.Name), StringComparer.Ordinal);
		List<string> violations =
		[
			.. NetTillerStandaloneRules.FindForbiddenProjectReferences(graph, [root], central),
			.. NetTillerStandaloneRules.FindForbiddenPackageReferences(graph, [root], central, manifests),
			.. FindOutsideTheHostViolations(graph, root, central),
		];

		// Assert
		Assert.Contains("NetTiller.Core", reached);
		Assert.Contains("NetTiller.Protocol.Ssh", reached);
		Assert.Contains("NetTiller.Protocol.Telnet", reached);
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Workflow, Durable Task or template-parsing projects reachable from the smoke host", violations));
	}

	/// <summary>
	/// Verifies that the vendor driver projects reach the smoke host through the umbrella package alone: every vendor project that the tree holds (the vendors are found by name, and their number, eleven, is pinned) is in the closure of the host, and the host references none of them itself.
	/// </summary>
	[Fact]
	public void SmokeHost_ShouldReachEveryVendorDriverProjectOnlyThroughTheUmbrella()
	{
		// Arrange
		ProjectReferenceGraph srcGraph = ProjectReferenceGraph.Instance;
		string repositoryRoot = srcGraph.RepositoryRoot;
		ProjectNode root = NetTillerStandaloneRules.LoadProjectNode(repositoryRoot, SMOKE_PROJECT_PATH);
		ProjectReferenceGraph graph = ProjectReferenceGraph.Create(repositoryRoot, [.. srcGraph.Projects, root]);
		CentralReferences central = NetTillerStandaloneRules.LoadCentralReferences(repositoryRoot, [Path.Combine(repositoryRoot, SMOKE_PROJECT_PATH)]);

		// Act
		string[] vendors = [.. VendorDriverRules.FindVendors(srcGraph).Select(static vendor => vendor.Name)];
		List<string> violations = FindVendorReachViolations(graph, root, central, vendors);

		// Assert
		Assert.Equal(11, vendors.Length);
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Vendor driver projects that do not reach the smoke host through the umbrella alone", violations));
	}

	/// <summary>
	/// Verifies that the sources of the smoke host call no verb of a vendor driver project. The vendor verbs are read from the sources of the vendor projects (the public extension methods of their public static classes), not listed, and the host may call
	/// the verbs of the umbrella package only, and those of the experimental packages that no verb of the umbrella calls (<see cref="_experimentalVerbs"/>): the vendor projects are in its closure, so a call of one of their verbs compiles, and the reference rule reads project files, not code.
	/// </summary>
	[Fact]
	public void SmokeHost_ShouldCallNoVerbOfAVendorDriverProject()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;
		List<CSharpSourceFile> vendorSources = LoadSources(repositoryRoot, "src/nettiller/Drivers");
		List<CSharpSourceFile> hostSources = LoadSources(repositoryRoot, SMOKE_PROJECT_DIRECTORY);

		// Act
		IReadOnlyList<string> verbs = FindVendorVerbNames(vendorSources);
		IReadOnlyList<SourceViolation> calls = FindVendorVerbCalls(hostSources, [.. verbs.Except(_experimentalVerbs, StringComparer.Ordinal)]);

		// Assert
		Assert.All(_experimentalVerbs, verb => Assert.Contains(verb, verbs));
		Assert.Contains("AddCiscoDrivers", verbs);
		Assert.Contains("AddMikroTikDriver", verbs);
		Assert.Contains("AddMikroTikTemplates", verbs);
		Assert.DoesNotContain("AddDefaultDrivers", verbs);
		Assert.Contains(hostSources, static file => string.Equals(file.RelativePath, SMOKE_PROJECT_DIRECTORY + "/SmokeHost.cs", StringComparison.Ordinal));
		Assert.True(calls.Count == 0, ViolationMessage.Describe("Calls of a vendor driver verb in the smoke host", [.. calls.Select(static call => call.ToString())]));
	}

	/// <summary>
	/// Verifies that the smoke host project is what the publish step expects: an executable that is not a test project, published native, whose trimming and AOT warnings are fatal and are
	/// listed one by one so that each package's share can be counted.
	/// </summary>
	[Fact]
	public void SmokeHost_ShouldBeAnExecutablePublishedNativeWithFatalAndCountableWarnings()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;
		XDocument project = XDocument.Load(Path.Combine(repositoryRoot, SMOKE_PROJECT_PATH));
		bool hasExpectedOutput = File.Exists(Path.Combine(repositoryRoot, SMOKE_PROJECT_DIRECTORY, "expected-output.txt"));

		// Act
		List<string> violations = FindPublishShapeViolations(SMOKE_PROJECT_NAME, project, hasExpectedOutput);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Smoke host not shaped for the native publish", violations));
	}

	/// <summary>
	/// Negative and positive control for the reference rule: a smoke host that also references a template-parsing project, a Durable Task project or no transport package is flagged,
	/// and the allowed set is accepted.
	/// </summary>
	[Fact]
	public void ReferenceRule_ShouldFlagAnExtraAndAMissingReferenceAndAcceptTheAllowedSet()
	{
		// Arrange
		ProjectNode extra = Node("NetTiller.Core", "NetTiller.Health", "NetTiller.Leasing.InMemory", "NetTiller.Protocol.Ssh", "NetTiller.Protocol.Telnet", "NetTiller.Resilience", "NetTiller.Drivers", "NetTiller.Governance.Approval", "NetTiller.Governance.AuditChain", "NetTiller.Governance.DenyLists", "NetTiller.Governance.PolicyEngine", "NetTiller.Templates.TextExtract", "DTFx.Core");
		ProjectNode missing = Node("NetTiller.Core", "NetTiller.Health", "NetTiller.Leasing.InMemory", "NetTiller.Protocol.Telnet", "NetTiller.Resilience", "NetTiller.Drivers", "NetTiller.Governance.Approval", "NetTiller.Governance.AuditChain", "NetTiller.Governance.DenyLists", "NetTiller.Governance.PolicyEngine");
		ProjectNode missingGovernance = Node("NetTiller.Core", "NetTiller.Health", "NetTiller.Leasing.InMemory", "NetTiller.Protocol.Ssh", "NetTiller.Protocol.Telnet", "NetTiller.Resilience", "NetTiller.Drivers", "NetTiller.Governance.Approval", "NetTiller.Governance.DenyLists", "NetTiller.Governance.PolicyEngine");
		ProjectNode exact = Node("NetTiller.Core", "NetTiller.Health", "NetTiller.Leasing.InMemory", "NetTiller.Protocol.Ssh", "NetTiller.Protocol.Telnet", "NetTiller.Resilience", "NetTiller.Drivers", "NetTiller.Governance.Approval", "NetTiller.Governance.AuditChain", "NetTiller.Governance.DenyLists", "NetTiller.Governance.PolicyEngine");

		// Act
		List<string> forExtra = NetTillerStandaloneRules.FindUnexpectedReferences(extra, AllowedSmokeReferences);
		List<string> forMissing = NetTillerStandaloneRules.FindUnexpectedReferences(missing, AllowedSmokeReferences);
		List<string> forMissingGovernance = NetTillerStandaloneRules.FindUnexpectedReferences(missingGovernance, AllowedSmokeReferences);
		List<string> forExact = NetTillerStandaloneRules.FindUnexpectedReferences(exact, AllowedSmokeReferences);

		// Assert
		Assert.Equal(2, forExtra.Count);
		Assert.Single(forMissing);
		Assert.Equal(["NetTiller.Integration.AotSmoke does not reference NetTiller.Governance.AuditChain"], forMissingGovernance);
		Assert.Empty(forExact);
	}

	/// <summary>
	/// Negative control for the reference rule on the drivers: a host that references a vendor driver project itself is flagged, so the vendors reach the host through the umbrella package alone, and a host without the umbrella is flagged whatever
	/// vendor projects it references instead.
	/// </summary>
	[Fact]
	public void ReferenceRule_ShouldFlagAVendorProjectReferencedDirectlyAndAHostWithoutTheUmbrella()
	{
		// Arrange
		ProjectNode withVendor = Node("NetTiller.Core", "NetTiller.Health", "NetTiller.Leasing.InMemory", "NetTiller.Protocol.Ssh", "NetTiller.Protocol.Telnet", "NetTiller.Resilience", "NetTiller.Drivers", "NetTiller.Governance.Approval", "NetTiller.Governance.AuditChain", "NetTiller.Governance.DenyLists", "NetTiller.Governance.PolicyEngine", "NetTiller.Drivers.Acme");
		ProjectNode vendorsOnly = Node("NetTiller.Core", "NetTiller.Health", "NetTiller.Leasing.InMemory", "NetTiller.Protocol.Ssh", "NetTiller.Protocol.Telnet", "NetTiller.Resilience", "NetTiller.Governance.Approval", "NetTiller.Governance.AuditChain", "NetTiller.Governance.DenyLists", "NetTiller.Governance.PolicyEngine", "NetTiller.Drivers.Acme", "NetTiller.Drivers.Cisco");

		// Act
		List<string> forVendor = NetTillerStandaloneRules.FindUnexpectedReferences(withVendor, AllowedSmokeReferences);
		List<string> forVendorsOnly = NetTillerStandaloneRules.FindUnexpectedReferences(vendorsOnly, AllowedSmokeReferences);

		// Assert
		Assert.Equal(["NetTiller.Integration.AotSmoke references NetTiller.Drivers.Acme"], forVendor);
		Assert.Equal(
			[
				"NetTiller.Integration.AotSmoke references NetTiller.Drivers.Acme",
				"NetTiller.Integration.AotSmoke references NetTiller.Drivers.Cisco",
				"NetTiller.Integration.AotSmoke does not reference NetTiller.Drivers",
			],
			forVendorsOnly);
	}

	/// <summary>
	/// Control for the reach rule on the drivers: a vendor project that the umbrella dropped (it is in the graph but not in the closure of the host) is flagged, so is a host that references a vendor project itself and a host that references the vendor
	/// projects instead of the umbrella, and a host that reaches every vendor through the umbrella is not flagged.
	/// </summary>
	[Fact]
	public void VendorReachRule_ShouldFlagADroppedVendorADirectVendorReferenceAndAHostWithoutTheUmbrella()
	{
		// Arrange
		ProjectNode[] libraries =
		[
			Library("NetTiller.Core"),
			Library("NetTiller.Drivers.Acme", "NetTiller.Core"),
			Library("NetTiller.Drivers.Beta", "NetTiller.Core"),
			Library("NetTiller.Drivers", "NetTiller.Core", "NetTiller.Drivers.Acme", "NetTiller.Drivers.Beta"),
		];
		ProjectNode[] withoutBeta = [.. libraries.Where(static project => !string.Equals(project.Name, "NetTiller.Drivers", StringComparison.Ordinal)), Library("NetTiller.Drivers", "NetTiller.Core", "NetTiller.Drivers.Acme")];
		string[] vendors = ["NetTiller.Drivers.Acme", "NetTiller.Drivers.Beta"];

		// Act
		List<string> forClean = FindReach(Node("NetTiller.Core", "NetTiller.Drivers"), libraries, vendors);
		List<string> forDropped = FindReach(Node("NetTiller.Core", "NetTiller.Drivers"), withoutBeta, vendors);
		List<string> forDirect = FindReach(Node("NetTiller.Core", "NetTiller.Drivers", "NetTiller.Drivers.Acme"), libraries, vendors);
		List<string> forInstead = FindReach(Node("NetTiller.Core", "NetTiller.Drivers.Acme", "NetTiller.Drivers.Beta"), libraries, vendors);

		// Assert
		Assert.Multiple(
			() => Assert.Empty(forClean),
			() => Assert.Equal(["NetTiller.Integration.AotSmoke does not reach NetTiller.Drivers.Beta through NetTiller.Drivers"], forDropped),
			() => Assert.Equal(["NetTiller.Integration.AotSmoke references the vendor project NetTiller.Drivers.Acme itself"], forDirect),
			() => Assert.Equal(
				[
					"NetTiller.Integration.AotSmoke references the vendor project NetTiller.Drivers.Acme itself",
					"NetTiller.Integration.AotSmoke references the vendor project NetTiller.Drivers.Beta itself",
					"NetTiller.Integration.AotSmoke does not reference NetTiller.Drivers",
				],
				forInstead));
	}

	/// <summary>
	/// Control for the vendor verb rule: the verbs are the public extension methods of the public static classes that lie below a vendor folder, and no other method (not an extension, not public, in a class that is not public, in a file of the umbrella itself); a
	/// call of one of them in code is a finding with its file and line, whether it is chained, called alone or called with a type argument, while the same name in a comment, in a string or inside a longer identifier is not.
	/// </summary>
	[Fact]
	public void VendorVerbRule_ShouldFlagACallOfAVendorVerbAndNoOtherMethodOrMention()
	{
		// Arrange
		CSharpSourceFile[] vendorSources =
		[
			CSharpSourceFile.Parse("src/nettiller/Drivers/Acme/AcmeDriverExtensions.cs", "namespace X;\r\n\r\npublic static class AcmeDriverExtensions\r\n{\r\n\tpublic static IDriversBuilder AddAcmeDriver(this IDriversBuilder drivers) => drivers;\r\n\r\n\tpublic static IDriversBuilder RemoveAcmeDriver(this IDriversBuilder drivers) => drivers;\r\n\r\n\tpublic static IDriversBuilder Helper(IDriversBuilder drivers) => drivers;\r\n\r\n\tinternal static IDriversBuilder AddHiddenDriver(this IDriversBuilder drivers) => drivers;\r\n}\r\n\r\ninternal static class HiddenExtensions\r\n{\r\n\tpublic static IDriversBuilder AddSecretDriver(this IDriversBuilder drivers) => drivers;\r\n}\r\n"),
			CSharpSourceFile.Parse("src/nettiller/Drivers/Acme/Internal/AcmeTemplates.cs", "namespace X;\r\n\r\npublic static class AcmeTemplateExtensions\r\n{\r\n\tpublic static ITemplatesBuilder AddAcmeTemplates(this ITemplatesBuilder templates) => templates;\r\n}\r\n"),
			CSharpSourceFile.Parse("src/nettiller/Drivers/UmbrellaDriverExtensions.cs", "namespace X;\r\n\r\npublic static class UmbrellaDriverExtensions\r\n{\r\n\tpublic static IDriversBuilder AddDefaultDrivers(this IDriversBuilder drivers) => drivers;\r\n}\r\n"),
		];
		CSharpSourceFile violating = CSharpSourceFile.Parse("test/nettiller/Integration/AotSmoke/SmokeHost.cs", "namespace Y;\r\n\r\ninternal static class Host\r\n{\r\n\tinternal static void Wire(IDriversBuilder drivers)\r\n\t{\r\n\t\t_ = drivers.AddDefaultDrivers().AddAcmeDriver();\r\n\t\t_ = drivers.RemoveAcmeDriver ();\r\n\t\t_ = drivers.AddAcmeTemplates<int>();\r\n\t}\r\n}\r\n");
		CSharpSourceFile clean = CSharpSourceFile.Parse("test/nettiller/Integration/AotSmoke/Clean.cs", "namespace Y;\r\n\r\ninternal static class Clean\r\n{\r\n\t// AddAcmeDriver( is not called here.\r\n\tinternal static void Wire(IDriversBuilder drivers)\r\n\t{\r\n\t\t_ = drivers.AddDefaultDrivers();\r\n\t\t_ = \"AddAcmeDriver(\";\r\n\t\t_ = drivers.MyAddAcmeDriver();\r\n\t\t_ = drivers.AddHiddenDriver;\r\n\t}\r\n}\r\n");

		// Act
		IReadOnlyList<string> verbs = FindVendorVerbNames(vendorSources);
		IReadOnlyList<SourceViolation> forViolating = FindVendorVerbCalls([violating], verbs);
		IReadOnlyList<SourceViolation> forClean = FindVendorVerbCalls([clean], verbs);
		IReadOnlyList<SourceViolation> forNoVerbs = FindVendorVerbCalls([violating], []);

		// Assert
		Assert.Multiple(
			() => Assert.Equal(["AddAcmeDriver", "AddAcmeTemplates", "RemoveAcmeDriver"], verbs),
			() => Assert.Equal(
				[
					("test/nettiller/Integration/AotSmoke/SmokeHost.cs", 7, "smoke host vendor-verb"),
					("test/nettiller/Integration/AotSmoke/SmokeHost.cs", 8, "smoke host vendor-verb"),
					("test/nettiller/Integration/AotSmoke/SmokeHost.cs", 9, "smoke host vendor-verb"),
				],
				forViolating.Select(static violation => (violation.File, violation.Line, violation.Rule))),
			() => Assert.Contains("'AddAcmeDriver(' is forbidden", forViolating[0].Detail, StringComparison.Ordinal),
			() => Assert.Empty(forClean),
			() => Assert.Empty(forNoVerbs));
	}

	/// <summary>
	/// Control for the reach rule on the projects outside the host: a host that reaches the template-parsing projects through a project it references, and one that references the engine itself, are flagged, and a host that reaches
	/// neither is not, although both projects are in its graph.
	/// </summary>
	[Fact]
	public void OutsideTheHostRule_ShouldFlagAProjectOutsideTheHostReachedDirectlyOrThroughAnotherProject()
	{
		// Arrange
		ProjectNode[] libraries =
		[
			Library("NetTiller.Core"),
			Library("NetTiller.Health", "NetTiller.Core"),
			Library("NetTiller.Drivers", "NetTiller.Core", "NetTiller.Templates.TextExtract"),
			Library("NetTiller.Templates.TextExtract", "NetTiller.Core", "TextExtract"),
			Library("TextExtract"),
		];

		// Act
		List<string> forClean = FindOutside(Node("NetTiller.Core", "NetTiller.Health"), libraries);
		List<string> forThroughAnother = FindOutside(Node("NetTiller.Core", "NetTiller.Drivers"), libraries);
		List<string> forDirect = FindOutside(Node("NetTiller.Core", "TextExtract"), libraries);

		// Assert
		Assert.Multiple(
			() => Assert.Empty(forClean),
			() => Assert.Equal(
				[
					"NetTiller.Integration.AotSmoke reaches NetTiller.Templates.TextExtract, which is outside the host",
					"NetTiller.Integration.AotSmoke reaches TextExtract, which is outside the host",
				],
				forThroughAnother),
			() => Assert.Equal(["NetTiller.Integration.AotSmoke reaches TextExtract, which is outside the host"], forDirect));
	}

	/// <summary>
	/// Control for the publish shape rule: a project that is named as a test project, sets a property wrongly, leaves one out or sets it only under a condition, references an xunit package and has no expected output gets one finding for each
	/// fault, and a project with none of these gets none.
	/// </summary>
	[Fact]
	public void PublishShapeRule_ShouldFlagEveryFaultOfAProjectAndAcceptAWellShapedOne()
	{
		// Arrange
		XDocument violating = XDocument.Parse(
			"""
			<Project Sdk="Microsoft.NET.Sdk">
				<PropertyGroup>
					<OutputType>Library</OutputType>
					<PublishAot>false</PublishAot>
					<TrimmerSingleWarn>true</TrimmerSingleWarn>
				</PropertyGroup>
				<PropertyGroup Condition="'$(Configuration)' == 'Release'">
					<IlcTreatWarningsAsErrors>true</IlcTreatWarningsAsErrors>
				</PropertyGroup>
				<ItemGroup>
					<PackageReference Include="Microsoft.Extensions.Configuration" />
					<PackageReference Include="XUnit.v3" />
				</ItemGroup>
			</Project>
			""");
		XDocument clean = XDocument.Parse(
			"""
			<Project Sdk="Microsoft.NET.Sdk">
				<PropertyGroup>
					<OutputType>Exe</OutputType>
					<PublishAot>true</PublishAot>
					<IlcTreatWarningsAsErrors>true</IlcTreatWarningsAsErrors>
					<TrimmerSingleWarn>false</TrimmerSingleWarn>
					<InvariantGlobalization>true</InvariantGlobalization>
				</PropertyGroup>
				<ItemGroup>
					<PackageReference Include="Microsoft.Extensions.Configuration" />
				</ItemGroup>
			</Project>
			""");

		// Act
		List<string> forViolating = FindPublishShapeViolations("Synthetic.Tests", violating, hasExpectedOutput: false);
		List<string> forClean = FindPublishShapeViolations("Synthetic", clean, hasExpectedOutput: true);

		// Assert
		Assert.Multiple(
			() => Assert.Equal(
				[
					"Synthetic.Tests is named as a test project",
					"Synthetic.Tests does not set OutputType to Exe outside a condition",
					"Synthetic.Tests does not set PublishAot to true outside a condition",
					"Synthetic.Tests does not set IlcTreatWarningsAsErrors to true outside a condition",
					"Synthetic.Tests does not set TrimmerSingleWarn to false outside a condition",
					"Synthetic.Tests does not set InvariantGlobalization to true outside a condition",
					"Synthetic.Tests references the test package XUnit.v3",
					"Synthetic.Tests has no expected-output.txt",
				],
				forViolating),
			() => Assert.Empty(forClean));
	}

	/// <summary>
	/// Finds the projects that are outside the smoke host by design and that a host reaches all the same, directly or through a project it references.
	/// </summary>
	/// <param name="graph">The project graph that holds the host.</param>
	/// <param name="host">The host project.</param>
	/// <param name="central">The centrally injected items.</param>
	/// <returns>One line for every project outside the host that the host reaches; empty when it reaches none.</returns>
	private static List<string> FindOutsideTheHostViolations(ProjectReferenceGraph graph, ProjectNode host, CentralReferences central)
	{
		HashSet<string> reached = new(NetTillerStandaloneRules.ClosureOf(graph, host, central).Select(static project => project.Name), StringComparer.Ordinal);
		return [.. OutsideTheHost.Where(reached.Contains).Select(name => $"{host.Name} reaches {name}, which is outside the host")];
	}

	/// <summary>
	/// Finds what keeps a project from being what the publish step expects: an executable that is not a test project, published native with fatal and countable warnings, with an expected output.
	/// </summary>
	/// <param name="projectName">The name of the project.</param>
	/// <param name="project">The project file.</param>
	/// <param name="hasExpectedOutput">Whether the expected output file lies in the folder of the project.</param>
	/// <returns>One line per fault; empty when the project is what the publish step expects. A property that is set only in a group with a condition does not count.</returns>
	private static List<string> FindPublishShapeViolations(string projectName, XDocument project, bool hasExpectedOutput)
	{
		Dictionary<string, string> properties = PropertiesOf(project);
		List<string> violations = [];

		if (projectName.EndsWith(".Tests", StringComparison.Ordinal))
		{
			violations.Add($"{projectName} is named as a test project");
		}

		violations.AddRange(RequiredPublishProperties
			.Where(required => !string.Equals(properties.GetValueOrDefault(required.Name), required.Value, StringComparison.Ordinal))
			.Select(required => $"{projectName} does not set {required.Name} to {required.Value} outside a condition"));

		violations.AddRange(NetTillerStandaloneRules.ParseManifest(project).PackageReferences
			.Where(static package => package.StartsWith("xunit", StringComparison.OrdinalIgnoreCase))
			.Select(package => $"{projectName} references the test package {package}"));

		if (!hasExpectedOutput)
		{
			violations.Add($"{projectName} has no expected-output.txt");
		}

		return violations;
	}

	/// <summary>
	/// Finds what keeps the vendor driver projects from reaching a host through the umbrella package alone.
	/// </summary>
	/// <param name="graph">The project graph that holds the host.</param>
	/// <param name="host">The host project.</param>
	/// <param name="central">The centrally injected items.</param>
	/// <param name="vendors">The names of the vendor driver projects.</param>
	/// <returns>One line for every vendor project the host references itself, one when the host does not reference the umbrella and one for every vendor project outside the closure of the host; empty when the vendors reach the host through the umbrella alone.</returns>
	private static List<string> FindVendorReachViolations(ProjectReferenceGraph graph, ProjectNode host, CentralReferences central, IReadOnlyCollection<string> vendors)
	{
		HashSet<string> reached = new(NetTillerStandaloneRules.ClosureOf(graph, host, central).Select(static project => project.Name), StringComparer.Ordinal);
		string[] direct = [.. host.References.Select(static edge => edge.Name)];

		List<string> violations = [.. direct.Where(name => vendors.Contains(name, StringComparer.Ordinal)).Select(name => $"{host.Name} references the vendor project {name} itself")];

		if (!direct.Contains(VendorDriverRules.UMBRELLA_NAME, StringComparer.Ordinal))
		{
			violations.Add($"{host.Name} does not reference {VendorDriverRules.UMBRELLA_NAME}");
		}

		violations.AddRange(vendors.Where(vendor => !reached.Contains(vendor)).Select(vendor => $"{host.Name} does not reach {vendor} through {VendorDriverRules.UMBRELLA_NAME}"));
		return violations;
	}

	/// <summary>
	/// Names the verbs of the vendor driver projects: the public extension methods of the public static classes in the files below a vendor folder (<c>src/nettiller/Drivers/&lt;Vendor&gt;</c>); the files that lie directly in the folder of the drivers are the umbrella's.
	/// </summary>
	/// <param name="driverSources">The parsed sources of the folder of the drivers.</param>
	/// <returns>The method names in ordinal order, each once.</returns>
	private static IReadOnlyList<string> FindVendorVerbNames(IEnumerable<CSharpSourceFile> driverSources) =>
	[
		.. driverSources
			.Where(static file => file.RelativePath.StartsWith("src/nettiller/Drivers/", StringComparison.Ordinal) && file.RelativePath.IndexOf('/', "src/nettiller/Drivers/".Length) >= 0)
			.SelectMany(static file => file.Tree.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>())
			.Where(static type => Has(type.Modifiers, SyntaxKind.PublicKeyword) && Has(type.Modifiers, SyntaxKind.StaticKeyword))
			.SelectMany(static type => type.Members.OfType<MethodDeclarationSyntax>())
			.Where(static method => Has(method.Modifiers, SyntaxKind.PublicKeyword) && method.ParameterList.Parameters.Count > 0 && Has(method.ParameterList.Parameters[0].Modifiers, SyntaxKind.ThisKeyword))
			.Select(static method => method.Identifier.ValueText)
			.Distinct(StringComparer.Ordinal)
			.Order(StringComparer.Ordinal),
	];

	/// <summary>
	/// Finds the calls of the vendor verbs in the sources of the host. A name counts when it stands alone as an identifier and is followed by an argument list or a type argument list, in code only (not in a comment or a string).
	/// </summary>
	/// <param name="hostSources">The parsed sources of the host.</param>
	/// <param name="vendorVerbs">The names of the vendor verbs, from <see cref="FindVendorVerbNames"/>.</param>
	/// <returns>One finding per call, with its file and line; empty when there is none or when no verb is given.</returns>
	private static IReadOnlyList<SourceViolation> FindVendorVerbCalls(IEnumerable<CSharpSourceFile> hostSources, IReadOnlyCollection<string> vendorVerbs)
	{
		if (vendorVerbs.Count == 0)
		{
			return [];
		}

		BannedPattern call = new(
			"vendor-verb",
			new Regex($@"\b(?:{string.Join('|', vendorVerbs.Select(Regex.Escape))})\s*[(<]", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2)),
			"the host reaches the vendor drivers through the verbs of the umbrella package alone");

		return [.. hostSources.SelectMany(file => SourcePatternRules.Scan(file, [call], "smoke host"))];
	}

	private static bool Has(SyntaxTokenList modifiers, SyntaxKind kind) => modifiers.Any(modifier => modifier.IsKind(kind));

	private static List<CSharpSourceFile> LoadSources(string repositoryRoot, string folder) =>
	[
		.. RepositoryFiles.Enumerate(repositoryRoot, folder)
			.Where(static path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
			.Select(path => CSharpSourceFile.Load(repositoryRoot, path)),
	];

	private static List<string> FindReach(ProjectNode host, IEnumerable<ProjectNode> libraries, string[] vendors) =>
		FindVendorReachViolations(ProjectReferenceGraph.Create("/synthetic", [host, .. libraries]), host, CentralReferences.None, vendors);

	private static List<string> FindOutside(ProjectNode host, IEnumerable<ProjectNode> libraries) =>
		FindOutsideTheHostViolations(ProjectReferenceGraph.Create("/synthetic", [host, .. libraries]), host, CentralReferences.None);

	private static ProjectNode Library(string name, params IEnumerable<string> references) =>
		new(
			name,
			$"src/synthetic/{name}/{name}.csproj",
			ProjectTier.Library,
			null,
			[.. references.Select(static reference => new ProjectEdge(reference, $"/synthetic/{reference}/{reference}.csproj"))]);

	private static Dictionary<string, string> PropertiesOf(XDocument project) =>
		project.Descendants("PropertyGroup")
			.Where(static group => group.Attribute("Condition") is null)
			.SelectMany(static group => group.Elements())
			.GroupBy(static element => element.Name.LocalName, StringComparer.Ordinal)
			.ToDictionary(static group => group.Key, static group => group.Last().Value.Trim(), StringComparer.Ordinal);

	private static ProjectNode Node(params string[] references) =>
		new(
			SMOKE_PROJECT_NAME,
			"test/synthetic/AotSmoke.csproj",
			ProjectTier.Library,
			null,
			[.. references.Select(static reference => new ProjectEdge(reference, $"/synthetic/{reference}/{reference}.csproj"))]);
}
