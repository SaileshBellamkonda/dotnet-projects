// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class ProductArchitectureRuleTests
{
	/// <summary>
	/// The analyzer may run in the workflow layers of the other products, and only there: as an analyzer-only reference, from a
	/// project that is sanctioned for the workflow engine. It is no dependency, so no package gains one.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CrossProductRule_ShouldAcceptTheAnalyzerOnlyInAWorkflowLayerAndOnlyAsAnalyzer()
	{
		// Arrange
		ProjectReferenceGraph dirty = SyntheticGraph(
			WithAnalyzer(SyntheticIn("nettiller", "Governance/DTFx", "NetTiller.Governance.DTFx"), "Workflow.Analyzers"),
			WithAnalyzer(SyntheticIn("nettiller", "Governance", "NetTiller.Governance"), "Workflow.Analyzers"),
			WithAnalyzer(SyntheticIn("logmgmt", "Workflow", "LogMgmt.Workflow"), "Workflow.Analyzers"),
			WithAnalyzer(SyntheticIn("servicenow", "Workflow", "ServiceNow.Workflow"), "Workflow.Testing"),
			SyntheticIn("nettiller", "Workflow", "NetTiller.Workflow", "Workflow.Analyzers"),
			SyntheticIn("workflow", "Analyzers", "Workflow.Analyzers"),
			SyntheticIn("workflow", "Testing", "Workflow.Testing"));
		ProjectReferenceGraph clean = SyntheticGraph(
			WithAnalyzer(SyntheticIn("nettiller", "Workflow", "NetTiller.Workflow"), "Workflow.Analyzers"),
			WithAnalyzer(SyntheticIn("servicenow", "Workflow", "ServiceNow.Workflow"), "Workflow.Analyzers"),
			SyntheticIn("nettiller", "Core", "NetTiller.Core", "NetTiller.Workflow"),
			SyntheticIn("workflow", "Analyzers", "Workflow.Analyzers"));

		// Act
		List<string> violations = FindUnsanctionedCrossProductReferences(dirty);
		List<string> accepted = FindUnsanctionedCrossProductReferences(clean);
		List<string> reaches = FindUnsanctionedCrossProductReaches(clean);

		// Assert
		AssertLines(
			[
				"LogMgmt.Workflow (logmgmt) -> Workflow.Analyzers (workflow) in src/logmgmt/Workflow/LogMgmt.Workflow.csproj",
				"NetTiller.Governance (nettiller) -> Workflow.Analyzers (workflow) in src/nettiller/Governance/NetTiller.Governance.csproj",
				"NetTiller.Governance.DTFx (nettiller) -> Workflow.Analyzers (workflow) in src/nettiller/Governance/DTFx/NetTiller.Governance.DTFx.csproj",
				"NetTiller.Workflow (nettiller) -> Workflow.Analyzers (workflow) in src/nettiller/Workflow/NetTiller.Workflow.csproj",
				"ServiceNow.Workflow (servicenow) -> Workflow.Testing (workflow) in src/servicenow/Workflow/ServiceNow.Workflow.csproj",
			],
			violations);
		Assert.Empty(accepted);
		// The analyzer of a referenced project does not reach whoever references that project.
		Assert.Empty(reaches);
	}

	/// <summary>
	/// The SSH transport of NetTiller may reference the SSH client, so it and whoever references it reach the client and
	/// what the client reaches, and nothing more.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CrossProductRule_ShouldAcceptSshOnlyThroughTheSshTransportOfNetTiller()
	{
		// Arrange
		ProjectNode[] ssh =
		[
			SyntheticIn("ssh", "Client", "Ssh.Client", "Ssh.Protocol"),
			SyntheticIn("ssh", "Protocol", "Ssh.Protocol"),
			SyntheticIn("ssh", "Server", "Ssh.Server"),
			SyntheticIn("ssh", "Algorithms/BouncyCastle", "Ssh.Algorithms.BouncyCastle"),
		];
		ProjectReferenceGraph dirty = SyntheticGraph(
		[
			SyntheticIn("nettiller", "Core", "NetTiller.Core", "Ssh.Client"),
			SyntheticIn("nettiller", "Protocol/Ssh", "NetTiller.Protocol.Ssh", "Ssh.Client", "Ssh.Protocol", "Ssh.Algorithms.BouncyCastle"),
			SyntheticIn("nettiller", "Protocol/Ssh/Workflow/Steps", "NetTiller.Protocol.Ssh.Workflow.Steps", "NetTiller.Protocol.Ssh", "Ssh.Server"),
			.. ssh,
		]);
		ProjectReferenceGraph clean = SyntheticGraph(
		[
			SyntheticIn("nettiller", "Protocol/Ssh", "NetTiller.Protocol.Ssh", "Ssh.Client"),
			SyntheticIn("nettiller", "Protocol/Ssh/Workflow/Steps", "NetTiller.Protocol.Ssh.Workflow.Steps", "NetTiller.Protocol.Ssh"),
			.. ssh,
		]);

		// Act
		List<string> direct = FindUnsanctionedCrossProductReferences(dirty);
		List<string> reaches = FindUnsanctionedCrossProductReaches(dirty);
		List<string> accepted = FindUnsanctionedCrossProductReferences(clean);
		List<string> acceptedReaches = FindUnsanctionedCrossProductReaches(clean);

		// Assert
		Assert.Equal(
			[
				"NetTiller.Core (nettiller) -> Ssh.Client (ssh) in src/nettiller/Core/NetTiller.Core.csproj",
				"NetTiller.Protocol.Ssh (nettiller) -> Ssh.Algorithms.BouncyCastle (ssh) in src/nettiller/Protocol/Ssh/NetTiller.Protocol.Ssh.csproj",
				"NetTiller.Protocol.Ssh (nettiller) -> Ssh.Protocol (ssh) in src/nettiller/Protocol/Ssh/NetTiller.Protocol.Ssh.csproj",
				"NetTiller.Protocol.Ssh.Workflow.Steps (nettiller) -> Ssh.Server (ssh) in src/nettiller/Protocol/Ssh/Workflow/Steps/NetTiller.Protocol.Ssh.Workflow.Steps.csproj",
			],
			direct.Order(StringComparer.Ordinal));
		Assert.Equal(
			[
				"NetTiller.Core (nettiller) reaches Ssh.Client (ssh)",
				"NetTiller.Core (nettiller) reaches Ssh.Protocol (ssh)",
				"NetTiller.Protocol.Ssh (nettiller) reaches Ssh.Algorithms.BouncyCastle (ssh)",
				"NetTiller.Protocol.Ssh.Workflow.Steps (nettiller) reaches Ssh.Algorithms.BouncyCastle (ssh)",
				"NetTiller.Protocol.Ssh.Workflow.Steps (nettiller) reaches Ssh.Server (ssh)",
			],
			reaches.Order(StringComparer.Ordinal));
		Assert.Empty(accepted);
		Assert.Empty(acceptedReaches);
	}

	[Theory]
	[InlineData("""<ProjectReference Include="A" OutputItemType="Analyzer" ReferenceOutputAssembly="false" PrivateAssets="all" />""", true)]
	[InlineData("""<ProjectReference Include="A"><OutputItemType>Analyzer</OutputItemType><ReferenceOutputAssembly>false</ReferenceOutputAssembly><PrivateAssets>all</PrivateAssets></ProjectReference>""", true)]
	[InlineData("""<ProjectReference Include="A" />""", false)]
	[InlineData("""<ProjectReference Include="A" OutputItemType="Analyzer" ReferenceOutputAssembly="false" />""", false)]
	[InlineData("""<ProjectReference Include="A" OutputItemType="Analyzer" PrivateAssets="all" />""", false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnalyzerReference_IsOnlyTheWholeForm(string element, bool expected)
		=> Assert.Equal(expected, ProjectReferenceGraph.IsAnalyzerReference(XElement.Parse(element)));

	private static ProjectNode WithAnalyzer(ProjectNode project, string analyzer)
		=> project with { References = [.. project.References, new ProjectEdge(analyzer, $"/synthetic/{analyzer}/{analyzer}.csproj", AnalyzerOnly: true)] };

	/// <summary>
	/// Says whether an edge is the analyzer of the workflow engine in a workflow layer of another product: the reference is
	/// analyzer-only, to <c>Workflow.Analyzers</c>, from a project that is sanctioned for <c>Workflow</c>.
	/// </summary>
	/// <param name="project">The referencing project.</param>
	/// <param name="edge">The reference.</param>
	/// <returns><see langword="true"/> when the cross-product rule accepts the edge for this reason.</returns>
	private static bool IsSanctionedAnalyzer(ProjectNode project, ProjectEdge edge)
		=> edge is { AnalyzerOnly: true, Name: "Workflow.Analyzers" } && SanctionedEngineTarget(project) == "Workflow";

	/// <summary>
	/// Says whether a project may reference a project of <c>ssh</c>: Berth forwards host ports to its containers over
	/// SSH, and the SSH transport of NetTiller uses the SSH client (<see cref="SshProductRules.MayReference"/>).
	/// </summary>
	/// <param name="project">The referencing project.</param>
	/// <param name="target">The referenced or reached project.</param>
	/// <returns><see langword="true"/> for an ssh target that the project may reference.</returns>
	private static bool IsSanctionedSsh(ProjectNode project, ProjectNode target)
		=> target.Product == "ssh" && SshProductRules.MayReference(project, target.Name);

	/// <summary>
	/// Gets the <c>ssh</c> projects that the SSH transport of NetTiller, and a project that reaches it, may reach: the SSH
	/// client and what the client reaches.
	/// </summary>
	/// <param name="graph">The project graph.</param>
	/// <param name="project">The project.</param>
	/// <returns>The names of the projects; empty when the project neither is nor reaches the transport.</returns>
	private static IEnumerable<string> SshReachedThroughTransport(ProjectReferenceGraph graph, ProjectNode project)
		=> graph.TransitiveDependenciesOf(project).Prepend(project).Any(static dependency => dependency.Name == SshProductRules.NETTILLER_TRANSPORT)
			&& graph.Find(SshProductRules.SSH_CLIENT) is { Product: "ssh" } client
				? graph.TransitiveDependenciesOf(client).Prepend(client).Where(static dependency => dependency.Product == "ssh").Select(static dependency => dependency.Name)
				: [];
}
