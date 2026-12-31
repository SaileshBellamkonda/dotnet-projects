// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Tests of the rule that every library of the nettiller product exposes at least one builder verb, so that a host can add it with a call on the builder; the probes prove that the rule fails on a library without a verb and
/// stays quiet on the libraries that are exempt by name or by segment.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class LibraryVerbRuleTests
{
	private const string BUILDERS =
		"namespace Probe; public interface IFeatureBuilder { } public interface INetTillerBuilder : IFeatureBuilder { } public interface IDriversBuilder : IFeatureBuilder { }";

	/// <summary>
	/// Verifies the exemptions as literals: the core and the test-lab helper by exact name, and every project with a <c>Workflow</c> or <c>DTFx</c> segment, and nothing that only looks like one.
	/// </summary>
	[Fact]
	public void IsExempt_OnProjectNames_JudgesTheNamesAndTheSegments()
	{
		// Arrange
		string[] exempt = ["NetTiller.Core", "NetTiller.ContainerLab", "NetTiller.Workflow", "NetTiller.Workflow.Steps", "NetTiller.DTFx", "NetTiller.DTFx.Abstractions", "NetTiller.Governance.Workflow.Steps", "NetTiller.Protocol.Ssh.DTFx.Activities"];
		string[] checkedNames = ["NetTiller.Health", "NetTiller.Profiles", "NetTiller.Protocol.Ssh", "NetTiller.Testing", "NetTiller.Workflowish", "NetTiller.Core.Extra", "nettiller.core", "NetTiller.ContainerLab.Extra"];

		// Act
		string[] missed = [.. exempt.Where(static name => !LibraryVerbRules.IsExempt(name))];
		string[] wrong = [.. checkedNames.Where(static name => LibraryVerbRules.IsExempt(name))];

		// Assert
		Assert.Empty(missed);
		Assert.Empty(wrong);
		Assert.Equal(["NetTiller.Core", "NetTiller.ContainerLab"], LibraryVerbRules.ExemptNames);
	}

	/// <summary>
	/// Verifies that the libraries are the projects of the derived list of the nettiller product with the folder of each: the engine-facing projects are left out, and so is everything that is not a project file below <c>src/nettiller</c>.
	/// </summary>
	[Fact]
	public void FindLibraries_OnTrackedPaths_ListsTheStandaloneProjectsWithTheirFolders()
	{
		// Arrange
		string[] paths =
		[
			"src/nettiller/Protocol/Ssh/NetTiller.Protocol.Ssh.csproj",
			"src/nettiller/Core/NetTiller.Core.csproj",
			"src/nettiller/Core/Features/IDriversBuilder.cs",
			"src/nettiller/Health/NetTiller.Health.csproj",
			"src/nettiller/Workflow/NetTiller.Workflow.csproj",
			"src/nettiller/DTFx/Activities/NetTiller.DTFx.Activities.csproj",
			"src/nettiller/Governance/Workflow/Steps/NetTiller.Governance.Workflow.Steps.csproj",
			"src/nettiller/Governance/NetTiller.Governance.csproj",
			"src/foundation/Http/Http.csproj",
			"samples/NetTiller/ThirdPartyExtension/NetTiller.Sample.csproj",
		];

		// Act
		ImmutableArray<LibraryProject> libraries = LibraryVerbRules.FindLibraries(paths);

		// Assert
		Assert.Equal(
			[
				new LibraryProject("NetTiller.Core", "src/nettiller/Core"),
				new LibraryProject("NetTiller.Governance", "src/nettiller/Governance"),
				new LibraryProject("NetTiller.Health", "src/nettiller/Health"),
				new LibraryProject("NetTiller.Protocol.Ssh", "src/nettiller/Protocol/Ssh"),
			],
			libraries);
	}

	/// <summary>
	/// Verifies that the project folders are those of every project file below <c>src/nettiller</c>, the engine-facing projects included, so that a file is attributed to the project that holds it and not to the pack core above it.
	/// </summary>
	[Fact]
	public void FindProjectFolders_OnTrackedPaths_ListsEveryProjectFolderBelowTheProduct()
	{
		// Arrange
		string[] paths =
		[
			"src/nettiller/Governance/Workflow/Steps/NetTiller.Governance.Workflow.Steps.csproj",
			"src/nettiller/Governance/NetTiller.Governance.csproj",
			"src/nettiller/Governance/Rules.cs",
			"src/nettiller/Governance/NetTiller.Governance.csproj",
			"src/foundation/Http/Http.csproj",
			"samples/NetTiller/ThirdPartyExtension/NetTiller.Sample.csproj",
		];

		// Act
		ImmutableArray<string> folders = LibraryVerbRules.FindProjectFolders(paths);

		// Assert
		Assert.Equal(["src/nettiller/Governance", "src/nettiller/Governance/Workflow/Steps"], folders);
	}

	/// <summary>
	/// Verifies that a file belongs to the project whose folder is the longest prefix of its path, whole segments only, and to no project when none is a prefix.
	/// </summary>
	[Fact]
	public void ProjectFolderOf_OnNestedProjects_TakesTheLongestPrefixOfWholeSegments()
	{
		// Arrange
		string[] folders = ["src/nettiller/Leasing", "src/nettiller/Leasing/InMemory", "src/nettiller/Lease"];

		// Act
		string nested = LibraryVerbRules.ProjectFolderOf(folders, "src/nettiller/Leasing/InMemory/Store.cs");
		string outer = LibraryVerbRules.ProjectFolderOf(folders, "src/nettiller/Leasing/Other/Store.cs");
		string sibling = LibraryVerbRules.ProjectFolderOf(folders, "src/nettiller/LeasingExtra/Store.cs");
		string none = LibraryVerbRules.ProjectFolderOf(folders, "src/nettiller/Other/Store.cs");

		// Assert
		Assert.Equal("src/nettiller/Leasing/InMemory", nested);
		Assert.Equal("src/nettiller/Leasing", outer);
		Assert.Equal("src/nettiller/LeasingExtra/Store.cs", sibling);
		Assert.Equal("src/nettiller/Other/Store.cs", none);
	}

	/// <summary>
	/// Verifies that a library that exposes a verb passes: a verb on the root builder, a verb on a scope builder, and a verb that sits in the folder of a nested project does not count for the project above it.
	/// </summary>
	[Fact]
	public void Check_OnLibrariesThatExposeAVerb_ReportsNothing()
	{
		// Arrange
		CSharpSourceFile[] sources =
		[
			Source("src/nettiller/Probe/Builders.cs", BUILDERS),
			Source("src/nettiller/Acme/AcmeBuilderExtensions.cs", "namespace Probe; public static class AcmeBuilderExtensions { public static INetTillerBuilder AddAcme(this INetTillerBuilder b) => b; }"),
			Source("src/nettiller/Scoped/ScopedExtensions.cs", "namespace Probe; public static class ScopedExtensions { public static IDriversBuilder AddScoped(this IDriversBuilder b) => b; }"),
			Source("src/nettiller/Leasing/InMemory/InMemoryExtensions.cs", "namespace Probe; public static class InMemoryExtensions { public static INetTillerBuilder UseInMemory(this INetTillerBuilder b) => b; }"),
		];
		LibraryProject[] libraries =
		[
			new("NetTiller.Acme", "src/nettiller/Acme"),
			new("NetTiller.Scoped", "src/nettiller/Scoped"),
			new("NetTiller.Leasing.InMemory", "src/nettiller/Leasing/InMemory"),
		];

		// Act
		IReadOnlyList<SourceViolation> violations = Run(libraries, sources);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that a library without a builder verb is reported with its name and folder, whatever else it exposes: nothing at all, only the helper methods that are not verbs, only a verb in a class that is not public, only an
	/// extension of another receiver, only a method that is not an extension, and a verb that lives in a nested project.
	/// </summary>
	/// <param name="source">The only source of the library, or an empty string for a library without one.</param>
	[Theory]
	[InlineData("")]
	[InlineData("namespace Probe; public static class Helpers { public static TBuilder RecordFeature<TBuilder>(this TBuilder b) where TBuilder : IFeatureBuilder => b; public static INetTillerBuilder RecordFinding(this INetTillerBuilder b) => b; public static INetTillerBuilder RequireFeature(this INetTillerBuilder b) => b; }")]
	[InlineData("namespace Probe; internal static class Hidden { public static INetTillerBuilder AddIdle(this INetTillerBuilder b) => b; }")]
	[InlineData("namespace Probe; public static class Other { public static IServiceCollection AddIdle(this IServiceCollection services) => services; }")]
	[InlineData("namespace Probe; public static class Plain { public static INetTillerBuilder AddIdle(INetTillerBuilder b) => b; }")]
	[InlineData("namespace Probe; public sealed class Idle { public INetTillerBuilder AddIdle(INetTillerBuilder b) => b; }")]
	public void Check_OnALibraryWithoutAVerb_ReportsIt(string source)
	{
		// Arrange
		List<CSharpSourceFile> sources = [Source("src/nettiller/Probe/Builders.cs", BUILDERS)];

		if (!string.IsNullOrEmpty(source))
		{
			sources.Add(Source("src/nettiller/Idle/IdleExtensions.cs", source));
		}

		sources.Add(Source("src/nettiller/Idle/Nested/NestedExtensions.cs", "namespace Probe; public static class NestedExtensions { public static INetTillerBuilder AddNested(this INetTillerBuilder b) => b; }"));
		LibraryProject[] libraries = [new("NetTiller.Idle", "src/nettiller/Idle"), new("NetTiller.Idle.Nested", "src/nettiller/Idle/Nested")];

		// Act
		IReadOnlyList<SourceViolation> violations = Run(libraries, sources);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal("library-verb", violation.Rule);
		Assert.Equal("src/nettiller/Idle", violation.File);
		Assert.Equal(0, violation.Line);
		Assert.Contains("NetTiller.Idle exposes no builder verb", violation.Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the exempt projects need no verb: the core, the test-lab helper and a project with an engine segment; and that an exempt project that has no
	/// source at all is still not a finding.
	/// </summary>
	[Fact]
	public void Check_OnExemptLibrariesWithoutAVerb_ReportsNothing()
	{
		// Arrange
		CSharpSourceFile[] sources = [Source("src/nettiller/Probe/Builders.cs", BUILDERS)];
		LibraryProject[] libraries =
		[
			new("NetTiller.Core", "src/nettiller/Core"),
			new("NetTiller.ContainerLab", "src/nettiller/ContainerLab"),
			new("NetTiller.Governance.Workflow.Steps", "src/nettiller/Governance/Workflow/Steps"),
			new("NetTiller.DTFx", "src/nettiller/DTFx"),
		];

		// Act
		IReadOnlyList<SourceViolation> violations = Run(libraries, sources);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies, on the tree, that every library of the derived list that is not exempt exposes a verb, and that the rule reads what it should: the libraries that are known to exist are in the list, and the exempt ones are in it too
	/// and are not reported.
	/// </summary>
	[Fact]
	public void Libraries_OnTheTree_ShouldExposeABuilderVerb()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		IReadOnlyList<string> tracked = RepositoryFiles.Enumerate(root, FeatureVerbRules.SCAN_ROOT);
		List<CSharpSourceFile> files = [.. tracked.Where(static path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)).Select(path => CSharpSourceFile.Load(root, path))];
		ImmutableArray<LibraryProject> libraries = LibraryVerbRules.FindLibraries(tracked);

		// Act
		IReadOnlyList<SourceViolation> violations = Run([.. libraries], files, LibraryVerbRules.FindProjectFolders(tracked));

		// Assert
		string[] names = [.. libraries.Select(static library => library.Name)];
		Assert.All(
			["NetTiller.Health", "NetTiller.Leasing.InMemory", "NetTiller.Leasing.PostgreSQL", "NetTiller.Profiles", "NetTiller.Protocol.Ssh", "NetTiller.Protocol.Telnet", "NetTiller.Templates.TextExtract", "NetTiller.Core", "NetTiller.ContainerLab"],
			name => Assert.Contains(name, names));
		Assert.DoesNotContain(names, static name => name.Contains(".Workflow", StringComparison.Ordinal) || name.Contains(".DTFx", StringComparison.Ordinal));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Libraries of the nettiller product that expose no builder verb", [.. violations.Select(static violation => violation.ToString())]));
	}

	/// <summary>
	/// Verifies that <c>UseRestConfProtocol</c> counts as the builder verb of the RESTCONF package, and that the package is reported without it.
	/// </summary>
	[Fact]
	public void Check_OnTheRestConfLibrary_TakesUseRestConfProtocolAsItsVerb()
	{
		// Arrange
		CSharpSourceFile builders = Source("src/nettiller/Probe/Builders.cs", BUILDERS);
		CSharpSourceFile verb = Source("src/nettiller/Protocol/RestConf/RestConfBuilderExtensions.cs", "namespace Probe; public static class RestConfBuilderExtensions { public static INetTillerBuilder UseRestConfProtocol(this INetTillerBuilder b) => b; }");
		LibraryProject[] libraries = [new("NetTiller.Protocol.RestConf", "src/nettiller/Protocol/RestConf")];

		// Act
		IReadOnlyList<SourceViolation> accepted = Run(libraries, [builders, verb]);
		IReadOnlyList<SourceViolation> reported = Run(libraries, [builders]);

		// Assert
		Assert.Empty(accepted);
		Assert.Single(reported);
	}

	/// <summary>
	/// Verifies, on the tree, that the RESTCONF package exists and that a host adds it with <c>UseRestConfProtocol</c>. The sources are read from disk, so the package is judged before its first commit.
	/// </summary>
	[Fact]
	public void RestConfLibrary_OnTheTree_ShouldExposeUseRestConfProtocol()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ProjectNode? package = graph.Find("NetTiller.Protocol.RestConf");
		Assert.True(package is not null, "NetTiller.Protocol.RestConf does not exist under src/");
		ProjectNode core = graph.Find("NetTiller.Core")!;

		// Act
		CSharpSourceFile[] files =
		[
			.. EndpointRegistrationRuleTests.ReadSources(graph.RepositoryRoot, core.RelativePath),
			.. EndpointRegistrationRuleTests.ReadSources(graph.RepositoryRoot, package.RelativePath),
		];
		IReadOnlyList<FeatureVerb> verbs = FeatureVerbRules.CollectVerbs(files, FeatureVerbRules.FindBuilderInterfaces(files), static path => path[..path.LastIndexOf('/')]);

		// Assert
		Assert.Contains(verbs, static found => found.Name == "UseRestConfProtocol" && found.Project == "src/nettiller/Protocol/RestConf");
	}

	/// <summary>
	/// Verifies that <c>UseNetConfProtocol</c> counts as the builder verb of the NETCONF package, and that the package is reported without it.
	/// </summary>
	[Fact]
	public void Check_OnTheNetConfLibrary_TakesUseNetConfProtocolAsItsVerb()
	{
		// Arrange
		CSharpSourceFile builders = Source("src/nettiller/Probe/Builders.cs", BUILDERS);
		CSharpSourceFile verb = Source("src/nettiller/Protocol/NetConf/NetConfBuilderExtensions.cs", "namespace Probe; public static class NetConfBuilderExtensions { public static INetTillerBuilder UseNetConfProtocol(this INetTillerBuilder b) => b; }");
		LibraryProject[] libraries = [new("NetTiller.Protocol.NetConf", "src/nettiller/Protocol/NetConf")];

		// Act
		IReadOnlyList<SourceViolation> accepted = Run(libraries, [builders, verb]);
		IReadOnlyList<SourceViolation> reported = Run(libraries, [builders]);

		// Assert
		Assert.Empty(accepted);
		Assert.Single(reported);
	}

	/// <summary>
	/// Verifies, on the tree, that the NETCONF package exists and that a host adds it with <c>UseNetConfProtocol</c>. The sources are read from disk, so the package is judged before its first commit.
	/// </summary>
	[Fact]
	public void NetConfLibrary_OnTheTree_ShouldExposeUseNetConfProtocol()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ProjectNode? package = graph.Find("NetTiller.Protocol.NetConf");
		Assert.True(package is not null, "NetTiller.Protocol.NetConf does not exist under src/");
		ProjectNode core = graph.Find("NetTiller.Core")!;

		// Act
		CSharpSourceFile[] files =
		[
			.. EndpointRegistrationRuleTests.ReadSources(graph.RepositoryRoot, core.RelativePath),
			.. EndpointRegistrationRuleTests.ReadSources(graph.RepositoryRoot, package.RelativePath),
		];
		IReadOnlyList<FeatureVerb> verbs = FeatureVerbRules.CollectVerbs(files, FeatureVerbRules.FindBuilderInterfaces(files), static path => path[..path.LastIndexOf('/')]);

		// Assert
		Assert.Contains(verbs, static found => found.Name == "UseNetConfProtocol" && found.Project == "src/nettiller/Protocol/NetConf");
	}

	/// <summary>
	/// Verifies that <c>UseGnmiProtocol</c> counts as the builder verb of the gNMI package, and that the package is reported without it.
	/// </summary>
	[Fact]
	public void Check_OnTheGnmiLibrary_TakesUseGnmiProtocolAsItsVerb()
	{
		// Arrange
		CSharpSourceFile builders = Source("src/nettiller/Probe/Builders.cs", BUILDERS);
		CSharpSourceFile verb = Source("src/nettiller/Protocol/Gnmi/GnmiBuilderExtensions.cs", "namespace Probe; public static class GnmiBuilderExtensions { public static INetTillerBuilder UseGnmiProtocol(this INetTillerBuilder b) => b; }");
		LibraryProject[] libraries = [new("NetTiller.Protocol.Gnmi", "src/nettiller/Protocol/Gnmi")];

		// Act
		IReadOnlyList<SourceViolation> accepted = Run(libraries, [builders, verb]);
		IReadOnlyList<SourceViolation> reported = Run(libraries, [builders]);

		// Assert
		Assert.Empty(accepted);
		Assert.Single(reported);
	}

	/// <summary>
	/// Verifies that <c>UseSnmpProtocol</c> counts as the builder verb of the SNMP package, and that the package is reported without it.
	/// </summary>
	[Fact]
	public void Check_OnTheSnmpLibrary_TakesUseSnmpProtocolAsItsVerb()
	{
		// Arrange
		CSharpSourceFile builders = Source("src/nettiller/Probe/Builders.cs", BUILDERS);
		CSharpSourceFile verb = Source("src/nettiller/Protocol/Snmp/SnmpBuilderExtensions.cs", "namespace Probe; public static class SnmpBuilderExtensions { public static INetTillerBuilder UseSnmpProtocol(this INetTillerBuilder b) => b; }");
		LibraryProject[] libraries = [new("NetTiller.Protocol.Snmp", "src/nettiller/Protocol/Snmp")];

		// Act
		IReadOnlyList<SourceViolation> accepted = Run(libraries, [builders, verb]);
		IReadOnlyList<SourceViolation> reported = Run(libraries, [builders]);

		// Assert
		Assert.Empty(accepted);
		Assert.Single(reported);
	}

	/// <summary>
	/// Verifies, on the tree, that the SNMP package exists and that a host adds it with <c>UseSnmpProtocol</c>. The sources are read from disk, so the package is judged before its first commit.
	/// </summary>
	[Fact]
	public void SnmpLibrary_OnTheTree_ShouldExposeUseSnmpProtocol()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ProjectNode? package = graph.Find("NetTiller.Protocol.Snmp");
		Assert.True(package is not null, "NetTiller.Protocol.Snmp does not exist under src/");
		ProjectNode core = graph.Find("NetTiller.Core")!;

		// Act
		CSharpSourceFile[] files =
		[
			.. EndpointRegistrationRuleTests.ReadSources(graph.RepositoryRoot, core.RelativePath),
			.. EndpointRegistrationRuleTests.ReadSources(graph.RepositoryRoot, package.RelativePath),
		];
		IReadOnlyList<FeatureVerb> verbs = FeatureVerbRules.CollectVerbs(files, FeatureVerbRules.FindBuilderInterfaces(files), static path => path[..path.LastIndexOf('/')]);

		// Assert
		Assert.Contains(verbs, static found => found.Name == "UseSnmpProtocol" && found.Project == "src/nettiller/Protocol/Snmp");
	}

	private static CSharpSourceFile Source(string path, string text) => CSharpSourceFile.Parse(path, text);

	private static IReadOnlyList<SourceViolation> Run(IReadOnlyList<LibraryProject> libraries, IReadOnlyList<CSharpSourceFile> sources, IReadOnlyCollection<string>? projectFolders = null)
	{
		FrozenSet<string> builders = FeatureVerbRules.FindBuilderInterfaces(sources);
		IReadOnlyCollection<string> folders = projectFolders ?? [.. libraries.Select(static library => library.Folder)];
		IReadOnlyList<FeatureVerb> verbs = FeatureVerbRules.CollectVerbs(sources, builders, path => LibraryVerbRules.ProjectFolderOf(folders, path));

		return LibraryVerbRules.Check(libraries, verbs);
	}
}
