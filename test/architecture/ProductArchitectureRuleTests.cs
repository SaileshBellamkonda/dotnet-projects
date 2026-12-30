// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Enforces the product-first dependency rules that replace the onion layers, proven here against the live tree
/// via <see cref="ProjectReferenceGraph"/>'s <c>ProjectTier</c>/product classification.
/// </summary>
/// <remarks>
/// <para>
/// The target rules:
/// </para>
/// <code>
/// Graph acyclic                                          (unchanged — no product/tier distinction changes it)
/// foundation/ is a sink                                   foundation projects reference only foundation/
/// No cross-product edges, direct or transitive, except     -> foundation/, plus the named exceptions below
/// Package-weight budget                                   see the dedicated Fact methods below
/// </code>
/// <para>
/// A handful of cross-product edges are permanent and sanctioned by the target
/// architecture rather than accidents to fix: the engine-facing layers of the ServiceNow, NetTiller and OpsRotaPlus
/// products (their workflow-step contracts, workflows and step implementations) each need the workflow engine's
/// <c>[Step]</c>/<c>[Workflow]</c> attributes, <c>StepResponse&lt;T&gt;</c>, <c>WorkflowRunContext</c>, and
/// worker-builder types, and their Durable Task layers likewise need the Durable Task base library
/// (<c>DTFx.Core</c>) for the activity and orchestration base classes. All point the same way — into an engine
/// product — because the product-specific knowledge belongs to each product while the step/workflow/activity
/// machinery belongs to the engine. The sanction is a predicate on the project, not a list of project names
/// (<c>SanctionedEngineTarget</c>): a project of the nettiller, servicenow or opsrotaplus product whose name has a
/// <c>Workflow</c> segment and which sits below a <c>Workflow</c> folder may reference <c>Workflow</c>, and one of the
/// nettiller or servicenow product with a <c>DTFx</c> segment below a <c>DTFx</c> folder may reference <c>DTFx.Core</c>,
/// so a new pack's engine layers are covered without a list edit. Both the direct-edge rule and the transitive rule
/// consult it.
/// </para>
/// <para>
/// A layer that is sanctioned for <c>Workflow</c> may also run <c>Workflow.Analyzers</c>, as an analyzer-only reference
/// (<c>IsSanctionedAnalyzer</c>). Such a reference is no dependency, so the transitive rule does not follow it.
/// </para>
/// <para>
/// The product-boundary rules are deliberately product-scoped rather than tier-scoped: a Contract-tier project
/// reaching a Library-tier project is completely ordinary WITHIN one product (<c>Workflow.Abstractions</c>
/// referencing nothing, and every implementation project referencing it for the shared base types, are both the
/// workflow product) — what these rules guard against is a reference or a transitive closure crossing into a
/// product it does not belong to, not a Contract project depending on an implementation as such.
/// </para>
/// </remarks>
public partial class ProductArchitectureRuleTests
{
	/// <summary>
	/// The products whose engine-facing layers (a project with a <c>Workflow</c> or <c>DTFx</c> name segment below a folder of that name) may reference the engine of their family. Another product's project that has such
	/// a name (the workflow engine's own projects, a log management or rota project that happens to be called <c>Workflow</c>) is judged like any other project.
	/// </summary>
	private static readonly ImmutableArray<string> _engineLayerProducts = ["nettiller", "servicenow"];

	/// <summary>
	/// The products whose layers may reference the workflow engine only: a project with a <c>Workflow</c> name segment below a <c>Workflow</c> folder. They have no sanctioned edge to <c>DTFx.Core</c>.
	/// </summary>
	private static readonly ImmutableArray<string> _workflowOnlyEngineProducts = ["opsrotaplus"];

	/// <summary>
	/// The references that a library which claims AOT compatibility may have to a project that does not, each with the reason. No entry is needed today.
	/// </summary>
	private static readonly ImmutableArray<(string From, string To, string Reason)> _allowedAotClaimBreaks = [];

	/// <summary>
	/// The projects checked by <see cref="DependencyFreeProjects_ShouldDeclareNoPackageReferences"/>.
	/// </summary>
	private static readonly ImmutableArray<string> _dependencyFreeProjects = ["Workflow.Abstractions", "TextExtract", "NetTiller.Protocol.Telnet"];

	/// <summary>
	/// Package name prefixes/exact names common enough across products that they never count as the one
	/// distinguishing vendor SDK a notification adapter reaches — shared HTTP/DI plumbing and auth helpers, not the
	/// vendor integration itself.
	/// </summary>
	private static readonly ImmutableArray<string> _commonPackagePrefixes = ["Microsoft.Extensions.", "Refit", "System."];

	/// <summary>
	/// Verifies that every project resolves to a known product. An unresolved product would silently escape the
	/// cross-product and foundation-sink rules below.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void EveryProject_ShouldResolveToAKnownProduct()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;

		// Act
		List<string> violations = [.. graph.Projects
			.Where(static project => project.Product is null)
			.Select(static project => $"{project.RelativePath} ({project.Name})")];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Projects that resolve to no product", violations));
	}

	/// <summary>
	/// Verifies that a foundation/ project depends on nothing outside foundation/ — it is the dependency sink every
	/// other product may reach, so it cannot itself reach back into any of them.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void FoundationProjects_ShouldOnlyReferenceFoundationProjects()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		List<string> violations = [];

		// Act
		foreach (ProjectNode project in graph.Projects.Where(static p => p.Product == "foundation"))
		{
			foreach (ProjectEdge edge in project.References)
			{
				if (graph.Find(edge.Name) is not { } reference || reference.Product == "foundation")
				{
					continue;
				}

				violations.Add($"{project.Name} (foundation) -> {reference.Name} ({reference.Product ?? "?"}) in {project.RelativePath}");
			}
		}

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("foundation/ projects declaring a reference outside foundation/", violations));
	}

	/// <summary>
	/// Verifies that no project declares a direct reference crossing into a different product, unless the target is
	/// in foundation/ or the edge is the engine edge of an engine-facing layer (<see cref="SanctionedEngineTarget"/>). Apps.* hosts are exempt: wiring DI across
	/// products is exactly what a composition root is for.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void NonAppProjects_ShouldNotDeclareAnUnsanctionedCrossProductReference()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;

		// Act
		List<string> violations = FindUnsanctionedCrossProductReferences(graph);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Projects declaring an unsanctioned cross-product reference", violations));
	}

	/// <summary>
	/// Verifies that no project transitively reaches a project in a different product, however many hops away,
	/// unless the target's product is <c>foundation</c> or the edge is reachable only through the engine edge of an engine-facing
	/// layer and that engine's own transitive closure. Apps.* hosts are exempt, matching
	/// <see cref="NonAppProjects_ShouldNotDeclareAnUnsanctionedCrossProductReference"/>.
	/// </summary>
	/// <remarks>
	/// This is deliberately a product check, not a tier check: a Contract-tier project reaching a Library-tier
	/// project is completely ordinary WITHIN one product — for example <c>Workflow.Abstractions</c> referenced by
	/// <c>Workflow</c> for the storage SPI, and both are the workflow product. What
	/// this rule actually guards is a Contract project's transitive closure leaking into a product it does not
	/// belong to, which <see cref="NonAppProjects_ShouldNotDeclareAnUnsanctionedCrossProductReference"/> already
	/// catches for a direct edge; this is that same rule applied to the whole reachable closure, catching a
	/// crossing smuggled in through an intermediate project.
	/// </remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void NonAppProjects_ShouldNotTransitivelyReachAnUnsanctionedCrossProductProject()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;

		// Act
		List<string> violations = FindUnsanctionedCrossProductReaches(graph);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Projects transitively reaching an unsanctioned cross-product project", violations));
	}

	/// <summary>
	/// Negative and positive control for the direct cross-product rule: an engine-facing layer of a product that offers one is accepted when it references the engine of its family, and nothing else is: another
	/// product's layer, a project that has only the name or only the folder of an engine layer, a layer that references the wrong engine or an engine-internal project, and a pack core are flagged.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CrossProductRule_ShouldAcceptOnlyTheEngineEdgeOfAnEngineLayerOfAProductThatOffersOne()
	{
		// Arrange
		ProjectReferenceGraph dirty = SyntheticGraph(
			SyntheticIn("logmgmt", "Workflow", "LogMgmt.Workflow", "Workflow"),
			SyntheticIn("opsrotaplus", "DTFx", "OpsRotaPlus.DTFx", "DTFx.Core"),
			SyntheticIn("nettiller", "Governance/Workflow/Steps", "NetTiller.Governance.Workflow.Steps", "Workflow.Abstractions"),
			SyntheticIn("nettiller", "Governance/DTFx/Activities", "NetTiller.Governance.DTFx.Activities", "Workflow"),
			SyntheticIn("nettiller", "Odd", "NetTiller.Odd.Workflow", "Workflow"),
			SyntheticIn("nettiller", "Odd2/Workflow", "NetTiller.Odd2", "Workflow"),
			SyntheticIn("nettiller", "Odd3/DTFx", "NetTiller.Odd3", "DTFx.Core"),
			SyntheticIn("nettiller", "Odd4", "NetTiller.Odd4.DTFx", "DTFx.Core"),
			SyntheticIn("nettiller", "Odd5/WorkflowLike", "NetTiller.Odd5.Workflow", "Workflow"),
			SyntheticIn("nettiller", "Odd6/Workflows", "NetTiller.Odd6.Workflow", "Workflow"),
			SyntheticIn("nettiller", "Odd7/DTFxLike", "NetTiller.Odd7.DTFx", "DTFx.Core"),
			SyntheticIn("nettiller", "Odd8/workflow", "NetTiller.Odd8.Workflow", "Workflow"),
			SyntheticIn("nettiller", "Odd9/Workflow", "NetTiller.Odd9.workflow", "Workflow"),
			SyntheticIn("nettiller", "Governance", "NetTiller.Governance", "DTFx.Core"),
			SyntheticIn("nettiller", "Mixed/Workflow/DTFx", "NetTiller.Mixed.Workflow.DTFx", "Workflow", "DTFx.Core"),
			SyntheticIn("workflow", "Workflow", "Workflow"),
			SyntheticIn("workflow", "Abstractions", "Workflow.Abstractions"),
			SyntheticIn("dtfx", "Core", "DTFx.Core"));
		ProjectReferenceGraph clean = SyntheticGraph(
			SyntheticIn("nettiller", "Governance/Workflow/Steps", "NetTiller.Governance.Workflow.Steps", "Workflow", "NetTiller.Governance", "NetTiller.Workflow.Abstractions"),
			SyntheticIn("nettiller", "Management/State/DTFx/Activities", "NetTiller.Management.State.DTFx.Activities", "DTFx.Core", "NetTiller.Governance"),
			SyntheticIn("nettiller", "Governance/Workflow/Abstractions", "NetTiller.Governance.Workflow.Abstractions", "Workflow"),
			SyntheticIn("nettiller", "Governance", "NetTiller.Governance", "Utils", "NetTiller.Core"),
			SyntheticIn("nettiller", "Workflow/Abstractions", "NetTiller.Workflow.Abstractions", "Workflow"),
			SyntheticIn("nettiller", "Core", "NetTiller.Core"),
			SyntheticIn("servicenow", "Workflow", "ServiceNow.Workflow", "Workflow"),
			SyntheticIn("servicenow", "DTFx/Abstractions", "ServiceNow.DTFx.Abstractions", "DTFx.Core"),
			SyntheticIn("opsrotaplus", "Workflow", "OpsRotaPlus.Workflow", "Workflow", "OpsRotaPlus.Workflow.Abstractions"),
			SyntheticIn("opsrotaplus", "Workflow/Abstractions", "OpsRotaPlus.Workflow.Abstractions", "Workflow"),
			SyntheticIn("apps", "Cli", "Apps.Cli", "Workflow", "DTFx.Core", "Workflow.Abstractions", "NetTiller.Core") with { Tier = ProjectTier.App },
			SyntheticIn("foundation", "Utils", "Utils"),
			SyntheticIn("workflow", "Workflow", "Workflow", "Workflow.Abstractions"),
			SyntheticIn("workflow", "Abstractions", "Workflow.Abstractions"),
			SyntheticIn("dtfx", "Core", "DTFx.Core"));

		// Act
		List<string> violations = FindUnsanctionedCrossProductReferences(dirty);
		List<string> accepted = FindUnsanctionedCrossProductReferences(clean);

		// Assert
		AssertLines(
			[
				"LogMgmt.Workflow (logmgmt) -> Workflow (workflow) in src/logmgmt/Workflow/LogMgmt.Workflow.csproj",
				"NetTiller.Governance (nettiller) -> DTFx.Core (dtfx) in src/nettiller/Governance/NetTiller.Governance.csproj",
				"NetTiller.Governance.DTFx.Activities (nettiller) -> Workflow (workflow) in src/nettiller/Governance/DTFx/Activities/NetTiller.Governance.DTFx.Activities.csproj",
				"NetTiller.Governance.Workflow.Steps (nettiller) -> Workflow.Abstractions (workflow) in src/nettiller/Governance/Workflow/Steps/NetTiller.Governance.Workflow.Steps.csproj",
				"NetTiller.Mixed.Workflow.DTFx (nettiller) -> DTFx.Core (dtfx) in src/nettiller/Mixed/Workflow/DTFx/NetTiller.Mixed.Workflow.DTFx.csproj",
				"NetTiller.Mixed.Workflow.DTFx (nettiller) -> Workflow (workflow) in src/nettiller/Mixed/Workflow/DTFx/NetTiller.Mixed.Workflow.DTFx.csproj",
				"NetTiller.Odd.Workflow (nettiller) -> Workflow (workflow) in src/nettiller/Odd/NetTiller.Odd.Workflow.csproj",
				"NetTiller.Odd2 (nettiller) -> Workflow (workflow) in src/nettiller/Odd2/Workflow/NetTiller.Odd2.csproj",
				"NetTiller.Odd3 (nettiller) -> DTFx.Core (dtfx) in src/nettiller/Odd3/DTFx/NetTiller.Odd3.csproj",
				"NetTiller.Odd4.DTFx (nettiller) -> DTFx.Core (dtfx) in src/nettiller/Odd4/NetTiller.Odd4.DTFx.csproj",
				"NetTiller.Odd5.Workflow (nettiller) -> Workflow (workflow) in src/nettiller/Odd5/WorkflowLike/NetTiller.Odd5.Workflow.csproj",
				"NetTiller.Odd6.Workflow (nettiller) -> Workflow (workflow) in src/nettiller/Odd6/Workflows/NetTiller.Odd6.Workflow.csproj",
				"NetTiller.Odd7.DTFx (nettiller) -> DTFx.Core (dtfx) in src/nettiller/Odd7/DTFxLike/NetTiller.Odd7.DTFx.csproj",
				"NetTiller.Odd8.Workflow (nettiller) -> Workflow (workflow) in src/nettiller/Odd8/workflow/NetTiller.Odd8.Workflow.csproj",
				"NetTiller.Odd9.workflow (nettiller) -> Workflow (workflow) in src/nettiller/Odd9/Workflow/NetTiller.Odd9.workflow.csproj",
				"OpsRotaPlus.DTFx (opsrotaplus) -> DTFx.Core (dtfx) in src/opsrotaplus/DTFx/OpsRotaPlus.DTFx.csproj",
			],
			violations);
		Assert.Empty(accepted);
	}

	/// <summary>
	/// Negative and positive control for the transitive cross-product rule: an engine-facing layer that is sanctioned for its engine reaches that engine and everything the engine reaches, and nothing else of another product
	/// (not even through its own pack core); a layer of a product that does not offer one, and a layer that references the engine of the other family, reach the engine unsanctioned.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TransitiveCrossProductRule_ShouldPermitTheEngineAndItsClosureOnly()
	{
		// Arrange
		ProjectReferenceGraph dirty = SyntheticGraph(
			SyntheticIn("logmgmt", "Workflow", "LogMgmt.Workflow", "Workflow"),
			SyntheticIn("opsrotaplus", "Workflow", "OpsRotaPlus.Workflow", "Workflow", "LogMgmt.Abstractions"),
			SyntheticIn("nettiller", "Governance/Workflow/Steps", "NetTiller.Governance.Workflow.Steps", "Workflow", "NetTiller.Governance"),
			SyntheticIn("nettiller", "Governance/DTFx/Activities", "NetTiller.Governance.DTFx.Activities", "Workflow"),
			SyntheticIn("nettiller", "Governance", "NetTiller.Governance", "LogMgmt.Abstractions"),
			SyntheticIn("logmgmt", "Abstractions", "LogMgmt.Abstractions"),
			SyntheticIn("workflow", "Workflow", "Workflow", "Workflow.Abstractions"),
			SyntheticIn("workflow", "Abstractions", "Workflow.Abstractions"));
		ProjectReferenceGraph clean = SyntheticGraph(
			SyntheticIn("nettiller", "Governance/Workflow/Steps", "NetTiller.Governance.Workflow.Steps", "Workflow", "NetTiller.Governance", "NetTiller.Workflow.Abstractions"),
			SyntheticIn("nettiller", "Governance/DTFx/Activities", "NetTiller.Governance.DTFx.Activities", "DTFx.Core", "NetTiller.Governance"),
			SyntheticIn("nettiller", "Governance", "NetTiller.Governance", "Utils"),
			SyntheticIn("nettiller", "Workflow/Abstractions", "NetTiller.Workflow.Abstractions", "Workflow"),
			SyntheticIn("servicenow", "Workflow", "ServiceNow.Workflow", "Workflow"),
			SyntheticIn("apps", "Cli", "Apps.Cli", "NetTiller.Governance.Workflow.Steps", "LogMgmt.Abstractions") with { Tier = ProjectTier.App },
			SyntheticIn("logmgmt", "Abstractions", "LogMgmt.Abstractions"),
			SyntheticIn("foundation", "Utils", "Utils"),
			SyntheticIn("foundation", "Http", "Http"),
			SyntheticIn("workflow", "Workflow", "Workflow", "Workflow.Abstractions", "Http"),
			SyntheticIn("workflow", "Abstractions", "Workflow.Abstractions"),
			SyntheticIn("dtfx", "Core", "DTFx.Core", "Http"));

		// Act
		List<string> violations = FindUnsanctionedCrossProductReaches(dirty);
		List<string> accepted = FindUnsanctionedCrossProductReaches(clean);

		// Assert
		AssertLines(
			[
				"LogMgmt.Workflow (logmgmt) reaches Workflow (workflow)",
				"LogMgmt.Workflow (logmgmt) reaches Workflow.Abstractions (workflow)",
				"NetTiller.Governance (nettiller) reaches LogMgmt.Abstractions (logmgmt)",
				"NetTiller.Governance.DTFx.Activities (nettiller) reaches Workflow (workflow)",
				"NetTiller.Governance.DTFx.Activities (nettiller) reaches Workflow.Abstractions (workflow)",
				"NetTiller.Governance.Workflow.Steps (nettiller) reaches LogMgmt.Abstractions (logmgmt)",
				"OpsRotaPlus.Workflow (opsrotaplus) reaches LogMgmt.Abstractions (logmgmt)",
			],
			violations);
		Assert.Empty(accepted);
	}

	/// <summary>
	/// Verifies that the twelve engine-facing layers of the tree are each sanctioned for their own engine (ten of the NetTiller and ServiceNow products, two of OpsRotaPlus for the workflow engine), that the layers of the workflow
	/// product and of the products that offer no engine layer are sanctioned for nothing, and that the real engine-facing projects of the tree have the folder and the name the rule looks at.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void EngineTarget_ShouldSanctionTheTwelveEngineLayersAndNothingElse()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		(string From, string To)[] sanctioned =
		[
			("ServiceNow.Workflow.Abstractions", "Workflow"),
			("ServiceNow.Workflow", "Workflow"),
			("NetTiller.Workflow.Abstractions", "Workflow"),
			("NetTiller.Workflow", "Workflow"),
			("NetTiller.Workflow.Steps", "Workflow"),
			("ServiceNow.DTFx.Abstractions", "DTFx.Core"),
			("ServiceNow.DTFx", "DTFx.Core"),
			("NetTiller.DTFx.Abstractions", "DTFx.Core"),
			("NetTiller.DTFx", "DTFx.Core"),
			("NetTiller.DTFx.Activities", "DTFx.Core"),
			("OpsRotaPlus.Workflow.Abstractions", "Workflow"),
			("OpsRotaPlus.Workflow", "Workflow"),
		];
		string[] sanctionedForNothing = ["Workflow", "Workflow.Steps.Data", "DTFx.Core", "DTFx.Activities.Ssh", "OpsRotaPlus.Abstractions", "NetTiller.Core", "Apps.Workflow.Server"];

		// Act
		List<string> wrong =
		[
			.. sanctioned
				.Where(pair => graph.Find(pair.From) is not { } project || SanctionedEngineTarget(project) != pair.To)
				.Select(static pair => $"{pair.From} is not sanctioned for {pair.To}"),
			.. sanctionedForNothing
				.Where(name => graph.Find(name) is not { } project || SanctionedEngineTarget(project) is not null)
				.Select(static name => $"{name} is missing or sanctioned for an engine"),
		];

		// Assert
		Assert.True(wrong.Count == 0, ViolationMessage.Describe("Engine-facing projects that the cross-product rule treats differently than expected", wrong));
	}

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

	/// <summary>
	/// Gets the one project that an engine-facing layer may reference across the product boundary.
	/// </summary>
	/// <param name="project">The project.</param>
	/// <returns>
	/// <c>Workflow</c> for a project of an engine-layer or workflow-only product whose name has a <c>Workflow</c> segment and which sits below a <c>Workflow</c> folder, <c>DTFx.Core</c> for a project of an engine-layer
	/// product with the <c>DTFx</c> segment and folder, and <see langword="null"/> for every other project, including one that has both segments (the two engines are alternatives).
	/// </returns>
	private static string? SanctionedEngineTarget(ProjectNode project)
	{
		if (project.Product is not { } product)
		{
			return null;
		}

		bool offersBoth = _engineLayerProducts.Contains(product, StringComparer.Ordinal);

		if (!offersBoth && !_workflowOnlyEngineProducts.Contains(product, StringComparer.Ordinal))
		{
			return null;
		}

		string[] folders = project.RelativePath.Split('/')[..^1];
		bool workflow = IsWorkflowFamily(project.Name) && folders.Contains("Workflow", StringComparer.Ordinal);
		bool dtfx = IsDTFxFamily(project.Name) && folders.Contains("DTFx", StringComparer.Ordinal);

		if (workflow == dtfx)
		{
			return null;
		}

		return workflow ? "Workflow" : offersBoth ? "DTFx.Core" : null;
	}
}
