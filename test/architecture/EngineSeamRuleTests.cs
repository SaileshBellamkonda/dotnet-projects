// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Enforces the shape of the engine seam that the packs build on, by naming convention and without a list of the packs: what the engine layers of a pack (<c>NetTiller.&lt;Pack&gt;.Workflow.Steps</c>,
/// <c>NetTiller.&lt;Pack&gt;.DTFx.Activities</c>) may reference, who may see the internals of the façade projects, and the public surface of the façade projects and of the contribution types of the core.
/// </summary>
/// <remarks>
/// <para>
/// The satellite rule is a closed set per layer, derived from the name: the core of the pack, the contracts of the pack for the engine, the bodies of the pack for the engine, the façade project of the engine, the engine
/// contracts of the nettiller product, the engine itself and <c>NetTiller.Core</c>. A pack reaches a protocol package only as the core of the pack (<c>NetTiller.Protocol.&lt;X&gt;.Workflow.Steps</c> for <c>NetTiller.Protocol.&lt;X&gt;</c>), a second
/// pack never, and neither does a layer of one engine reach the other engine. The tree holds no satellite yet, so the rule runs on fixtures that hold each violation, and on the tree, where it must stay silent.
/// </para>
/// <para>
/// The surface rules read C# text with the syntax parser the other source rules use: the exported surface is what the declarations say (a type is exported when it is public, or protected inside an exported type that can be derived from;
/// a member is exported when it is public, or protected under the same condition, or implicit in an exported interface). The members that the compiler generates for a record are not part of the pin, and neither is the arity of a method.
/// A C# 14 extension block is not read at all, so a pinned assembly that declares one fails a rule of its own until the reading covers it.
/// Type information is not available, so a name in a public signature is matched by its simple name against the types that the project declares in an <c>Internal</c> namespace; a public type that shares a name with an internal
/// one is a finding too, which is the safe side.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public partial class EngineSeamRuleTests
{
	private const string STEPS_PROJECT_PATH = "src/nettiller/Workflow/Steps";

	private const string ACTIVITIES_PROJECT_PATH = "src/nettiller/DTFx/Activities";

	private const string FEATURES_FOLDER = "src/nettiller/Core/Features";

	private static readonly string[] ContributionFiles = [$"{FEATURES_FOLDER}/ContributedNames.cs", $"{FEATURES_FOLDER}/ContributionKind.cs", $"{FEATURES_FOLDER}/Contributions.cs"];

	#region Public surface

	#endregion

	#region Protocol references of the layers

	/// <summary>
	/// Verifies that the step layers and the activity layers are recognized by name alone, the built-in ones, those of a pack and those of a protocol pack, and nothing else: not the contracts or bodies of a pack, a test project, a
	/// project of another product, a layer of the wrong engine or a name in another case.
	/// </summary>
	[Fact]
	public void IsEngineLayer_ShouldRecognizeEveryStepLayerAndActivityLayerByName()
	{
		// Arrange
		string[] layers = ["NetTiller.Workflow.Steps", "NetTiller.DTFx.Activities", "NetTiller.Governance.Workflow.Steps", "NetTiller.Governance.DTFx.Activities", "NetTiller.Sample.Workflow.Steps", "NetTiller.Protocol.Ssh.Workflow.Steps", "NetTiller.Protocol.Ssh.DTFx.Activities"];
		string[] others =
		[
			"NetTiller.Workflow", "NetTiller.Workflow.Abstractions", "NetTiller.Governance.Workflow", "NetTiller.Governance.Workflow.Steps.Tests", "NetTiller.Core", "NetTiller.Protocol.Ssh", "ServiceNow.Workflow.Steps", "Workflow.Steps",
			"NetTiller.Workflow.Activities", "NetTiller.DTFx.Steps", "nettiller.workflow.steps", "NetTiller.Workflow.steps", "Acme.NetTiller.Workflow.Steps",
		];

		// Act
		string[] missed = [.. layers.Where(static name => !EngineSeamRules.IsEngineLayer(name))];
		string[] wrong = [.. others.Where(static name => EngineSeamRules.IsEngineLayer(name))];

		// Assert
		Assert.Empty(missed);
		Assert.Empty(wrong);
	}

	/// <summary>
	/// Verifies the protocol rule on synthetic graphs: a layer that references a protocol package, a layer that reaches one through the profiles package, the core of a pack or a shared build file, and the layer of a protocol pack
	/// that reaches a protocol package other than its own are all reported; the layer of a protocol pack that reaches its own package, a layer that reaches no protocol package, and a project that is no layer are not.
	/// </summary>
	[Fact]
	public void FindProtocolReaches_ShouldFlagEveryProtocolPackageThatALayerReachesExceptThePairedOne()
	{
		// Arrange
		ProjectNode ssh = Layer("NetTiller.Protocol.Ssh", "NetTiller.Core");
		ProjectNode telnet = Layer("NetTiller.Protocol.Telnet", "NetTiller.Core");
		ProjectNode viaProfiles = Layer("NetTiller.Profiles", "NetTiller.Protocol.Telnet");
		ProjectNode core = Layer("NetTiller.Core");
		ProjectNode packCore = Layer("NetTiller.Acme", "NetTiller.Protocol.Ssh");
		ProjectNode clean = Layer("NetTiller.Governance.Workflow.Steps", "NetTiller.Governance", "NetTiller.Core", "Workflow");
		ProjectNode governance = Layer("NetTiller.Governance", "NetTiller.Core");
		ProjectNode direct = Layer("NetTiller.Dirty.Workflow.Steps", "NetTiller.Protocol.Ssh");
		ProjectNode facade = Layer("NetTiller.Workflow.Steps", "NetTiller.Core", "NetTiller.Profiles");
		ProjectNode viaPack = Layer("NetTiller.Acme.DTFx.Activities", "NetTiller.Acme");
		ProjectNode paired = Layer("NetTiller.Protocol.Ssh.Workflow.Steps", "NetTiller.Protocol.Ssh");
		ProjectNode pairedAndOther = Layer("NetTiller.Protocol.Ssh.DTFx.Activities", "NetTiller.Protocol.Ssh", "NetTiller.Protocol.Telnet");
		ProjectNode body = Layer("NetTiller.Workflow", "NetTiller.Protocol.Ssh");
		ProjectNode injected = Layer("NetTiller.Plain.Workflow.Steps", "NetTiller.Core");
		ProjectReferenceGraph graph = GraphOf(ssh, telnet, viaProfiles, core, packCore, clean, governance, direct, facade, viaPack, paired, pairedAndOther, body, injected);
		CentralReferences central = CentralReferences.Unconditional(["NetTiller.Protocol.Telnet"], []);

		// Act
		List<string> flagged = EngineSeamRules.FindProtocolReaches(graph, graph.Projects, CentralReferences.None);
		List<string> injectedFlag = EngineSeamRules.FindProtocolReaches(graph, [injected], central);
		List<string> quiet = EngineSeamRules.FindProtocolReaches(graph, [clean, paired], CentralReferences.None);

		// Assert
		Assert.Equal(
			[
				"NetTiller.Acme.DTFx.Activities reaches NetTiller.Protocol.Ssh",
				"NetTiller.Dirty.Workflow.Steps reaches NetTiller.Protocol.Ssh",
				"NetTiller.Protocol.Ssh.DTFx.Activities reaches NetTiller.Protocol.Telnet",
				"NetTiller.Workflow.Steps reaches NetTiller.Protocol.Telnet",
			],
			flagged);
		Assert.Equal(["NetTiller.Plain.Workflow.Steps reaches NetTiller.Protocol.Telnet"], injectedFlag);
		Assert.Empty(quiet);
	}

	/// <summary>
	/// Verifies the order of the lines for one layer that reaches two protocol packages that it lists in reverse order (and for two layers, in the order of the roots): the packages come in ordinal order, whatever the order of the
	/// references, so that a failure message is the same on every machine.
	/// </summary>
	[Fact]
	public void FindProtocolReaches_OnLayersThatReachSeveralPackages_ListsThePackagesInOrdinalOrder()
	{
		// Arrange
		ProjectNode ssh = Layer("NetTiller.Protocol.Ssh", "NetTiller.Core");
		ProjectNode telnet = Layer("NetTiller.Protocol.Telnet", "NetTiller.Core");
		ProjectNode both = Layer("NetTiller.Both.Workflow.Steps", "NetTiller.Protocol.Telnet", "NetTiller.Protocol.Ssh");
		ProjectNode viaPack = Layer("NetTiller.Zeta.DTFx.Activities", "NetTiller.Pack");
		ProjectNode pack = Layer("NetTiller.Pack", "NetTiller.Protocol.Telnet", "NetTiller.Protocol.Ssh");
		ProjectReferenceGraph graph = GraphOf(ssh, telnet, both, viaPack, pack);

		// Act
		List<string> flagged = EngineSeamRules.FindProtocolReaches(graph, [viaPack, both], CentralReferences.None);

		// Assert
		Assert.Equal(
			[
				"NetTiller.Zeta.DTFx.Activities reaches NetTiller.Protocol.Ssh",
				"NetTiller.Zeta.DTFx.Activities reaches NetTiller.Protocol.Telnet",
				"NetTiller.Both.Workflow.Steps reaches NetTiller.Protocol.Ssh",
				"NetTiller.Both.Workflow.Steps reaches NetTiller.Protocol.Telnet",
			],
			flagged);
	}

	/// <summary>
	/// Verifies, on the tree, that no step layer or activity layer reaches a protocol package, through a project reference or a shared build file, except the one of its own pack: the built-in layers and the sample satellites
	/// (which sit outside the graph of <c>src</c> and are added to it here with the sample core they build on) must all be found, or the rule would pass on an empty set.
	/// </summary>
	[Fact]
	public void EngineLayers_OnTheTree_ShouldReachNoProtocolPackage()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		ProjectNode[] samples =
		[
			.. RepositoryFiles.Enumerate(root, "samples")
				.Where(static path => path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) && Path.GetFileName(path).StartsWith("NetTiller.Sample", StringComparison.Ordinal))
				.Select(path => NetTillerStandaloneRules.LoadProjectNode(root, path)),
		];
		ProjectReferenceGraph graph = ProjectReferenceGraph.Create(root, [.. ProjectReferenceGraph.Instance.Projects, .. samples]);
		ProjectNode[] roots = [.. graph.Projects.Where(static project => EngineSeamRules.IsEngineLayer(project.Name))];
		CentralReferences central = NetTillerStandaloneRules.LoadCentralReferences(root, roots.Select(project => Path.Combine(root, project.RelativePath)));

		// Act
		List<string> violations = EngineSeamRules.FindProtocolReaches(graph, roots, central);

		// Assert
		string[] names = [.. roots.Select(static project => project.Name)];
		Assert.All(["NetTiller.Workflow.Steps", "NetTiller.DTFx.Activities", "NetTiller.Sample.Workflow.Steps", "NetTiller.Sample.DTFx.Activities"], name => Assert.Contains(name, names));
		Assert.NotNull(graph.Find("NetTiller.Sample"));
		Assert.NotNull(graph.Find("NetTiller.Protocol.Ssh"));
		Assert.NotNull(graph.Find("NetTiller.Protocol.Telnet"));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Step layers and activity layers that reach a protocol package", violations));
	}

	#endregion

	private static IReadOnlyList<CSharpSourceFile> Sources(string root, string projectFolder) =>
	[
		.. RepositoryFiles.Enumerate(root, projectFolder)
			.Where(static path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
			.Select(path => CSharpSourceFile.Load(root, path)),
	];

	private static ProjectEdge Foundation(string name) => new(name, $"/synthetic/src/foundation/{name}/{name}.csproj");

	private static ProjectEdge At(string name, string folder) => new(name, $"/synthetic/{folder}/{name}/{name}.csproj");

	private static ProjectNode WithEdges(ProjectNode node, params IEnumerable<ProjectEdge> edges) => node with { References = [.. node.References, .. edges] };

	private static ProjectNode Layer(string name, params IEnumerable<string> references) =>
		new(
			name,
			$"src/nettiller/{name}/{name}.csproj",
			ProjectTier.Library,
			null,
			[.. references.Select(static reference => new ProjectEdge(reference, $"/synthetic/{reference}/{reference}.csproj"))]);

	private static ProjectReferenceGraph GraphOf(params IEnumerable<ProjectNode> nodes) => ProjectReferenceGraph.Create("/synthetic", [.. nodes]);

	private static void Write(DirectoryInfo root, string relativePath, string grant)
	{
		string file = Path.Combine(root.FullName, relativePath.Replace('/', Path.DirectorySeparatorChar));
		Directory.CreateDirectory(Path.GetDirectoryName(file)!);
		File.WriteAllText(file, $"<Project><ItemGroup><InternalsVisibleTo Include=\"{grant}\" /></ItemGroup></Project>");
	}
}
