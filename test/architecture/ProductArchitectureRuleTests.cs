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
/// A handful of cross-product edges exist in the current tree, all permanent and sanctioned by the target
/// architecture rather than accidents to fix: the engine-facing layers of the ServiceNow and NetTiller products
/// (their workflow-step contracts, workflows and step implementations) each need the workflow engine's
/// <c>[Step]</c>/<c>[Workflow]</c> attributes, <c>StepResponse&lt;T&gt;</c>, <c>WorkflowRunContext</c>, and
/// worker-builder types, and their Durable Task layers likewise need the Durable Task base library
/// (<c>DTFx.Core</c>) for the activity and orchestration base classes. All point the same way — into an engine
/// product — because the product-specific knowledge belongs to each product while the step/workflow/activity
/// machinery belongs to the engine. The sanction is a predicate on the project, not a list of project names
/// (<c>SanctionedEngineTarget</c>): a project of the nettiller or servicenow product whose name has a
/// <c>Workflow</c> segment and which sits below a <c>Workflow</c> folder may reference <c>Workflow</c>, and one with a
/// <c>DTFx</c> segment below a <c>DTFx</c> folder may reference <c>DTFx.Core</c>, so a new pack's engine layers are
/// covered without a list edit. Both the direct-edge rule and the transitive rule consult it.
/// </para>
/// <para>
/// The product-boundary rules are deliberately product-scoped rather than tier-scoped: a Contract-tier project
/// reaching a Library-tier project is completely ordinary WITHIN one product (<c>Workflow.Abstractions</c>
/// referencing nothing, and every implementation project referencing it for the shared base types, are both the
/// workflow product) — what these rules guard against is a reference or a transitive closure crossing into a
/// product it does not belong to, not a Contract project depending on an implementation as such.
/// </para>
/// </remarks>
public class ProductArchitectureRuleTests
{
	/// <summary>
	/// The products whose engine-facing layers (a project with a <c>Workflow</c> or <c>DTFx</c> name segment below a folder of that name) may reference the engine of their family. Another product's project that has such
	/// a name (the workflow engine's own projects, a log management or rota project that happens to be called <c>Workflow</c>) is judged like any other project.
	/// </summary>
	private static readonly ImmutableArray<string> _engineLayerProducts = ["nettiller", "servicenow"];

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
			SyntheticIn("opsrotaplus", "Workflow", "OpsRotaPlus.Workflow", "Workflow"),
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
				"OpsRotaPlus.Workflow (opsrotaplus) -> Workflow (workflow) in src/opsrotaplus/Workflow/OpsRotaPlus.Workflow.csproj",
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
				"OpsRotaPlus.Workflow (opsrotaplus) reaches Workflow (workflow)",
				"OpsRotaPlus.Workflow (opsrotaplus) reaches Workflow.Abstractions (workflow)",
			],
			violations);
		Assert.Empty(accepted);
	}

	/// <summary>
	/// Verifies that the rule by name reproduces what the rule by list allowed: the ten engine-facing layers of the two products that offer them are each sanctioned for their own engine, the layers of the workflow
	/// product and of the products that offer no engine layer are sanctioned for nothing, and the real engine-facing projects of the tree have the folder and the name the rule looks at.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void EngineTarget_ShouldReproduceTheTenSanctionedLayersAndNothingElse()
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
		];
		string[] sanctionedForNothing = ["Workflow", "Workflow.Steps.Data", "DTFx.Core", "DTFx.Activities.Ssh", "OpsRotaPlus.Workflow", "OpsRotaPlus.Workflow.Abstractions", "NetTiller.Core", "Apps.Workflow.Server"];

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
		Assert.True(wrong.Count == 0, ViolationMessage.Describe("Engine-facing projects that the cross-product rule treats differently from the list it replaced", wrong));
	}

	/// <summary>
	/// Verifies that <c>Workflow.Abstractions</c>, <c>TextExtract</c> and
	/// <c>NetTiller.Protocol.Telnet</c> declare no PackageReference at all, keeping each trivially embeddable by any
	/// consumer regardless of that consumer's own package graph.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void DependencyFreeProjects_ShouldDeclareNoPackageReferences()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		List<string> violations = [];

		// Act
		foreach (string name in _dependencyFreeProjects)
		{
			if (graph.Find(name) is not { } project)
			{
				violations.Add($"{name}: not found in the graph");
				continue;
			}

			violations.AddRange(ReadPackageReferences(graph, project).Select(package => $"{name} -> {package}"));
		}

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Workflow.Abstractions/TextExtract/NetTiller.Protocol.Telnet declaring a PackageReference", violations));
	}

	/// <summary>
	/// Verifies that each OpsRotaPlus notification vendor adapter reaches at most one distinguishing vendor SDK
	/// package — guarding against a project accidentally absorbing a second, unrelated vendor integration. A vendor
	/// integrated over generic HTTP/SMTP rather than a dedicated SDK package legitimately reaches zero.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void EachNotificationVendorProject_ShouldReachAtMostOneVendorSdkPackage()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		List<string> violations = [];

		// Act
		foreach (ProjectNode project in graph.Projects.Where(static p =>
			p.Name.StartsWith("OpsRotaPlus.Notifications.", StringComparison.Ordinal)))
		{
			List<string> vendorPackages = [.. ReadPackageReferences(graph, project)
				.Where(static package => !_commonPackagePrefixes.Any(prefix => package.StartsWith(prefix, StringComparison.Ordinal))
					&& !string.Equals(package, "Azure.Identity", StringComparison.Ordinal))];

			if (vendorPackages.Count > 1)
			{
				violations.Add($"{project.Name}: {string.Join(", ", vendorPackages)}");
			}
		}

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Notification vendor adapters reaching more than one vendor SDK package", violations));
	}

	/// <summary>
	/// Verifies that the standalone ServiceNow REST client never reaches an engine product (workflow or dtfx),
	/// keeping it usable without pulling in either engine. This is a client-specific claim, not a product-level
	/// one: the servicenow product's own workflow-step and Durable Task projects (<c>ServiceNow.Workflow*</c>,
	/// <c>ServiceNow.DTFx*</c>) legitimately reach their engine through <see cref="SanctionedEngineTarget"/>.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ServiceNow_ShouldNeverReferenceAnEngineProduct()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;

		// Act
		ProjectNode? serviceNow = graph.Find("ServiceNow.Api.Client");
		List<string> violations = serviceNow is null
			? ["ServiceNow.Api.Client: not found in the graph"]
			: [.. serviceNow.References
				.Where(edge => graph.Find(edge.Name)?.Product is "workflow" or "dtfx")
				.Select(edge => $"ServiceNow.Api.Client -> {edge.Name}")];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("ServiceNow.Api.Client referencing an engine product (workflow or dtfx)", violations));
	}

	/// <summary>
	/// Verifies that the workflow API client declares no <c>ProjectReference</c> at all, keeping it a thin,
	/// independently publishable Refit client.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WorkflowApiClient_ShouldDeclareNoProjectReference()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;

		// Act
		ProjectNode? client = graph.Find("Workflow.Api.Client");
		List<string> violations = client is null
			? ["Workflow.Api.Client: not found in the graph"]
			: [.. client.References.Select(static edge => $"Workflow.Api.Client -> {edge.Name}")];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Workflow.Api.Client declaring a ProjectReference", violations));
	}

	/// <summary>
	/// Verifies that the logging and compliance foundation libraries each declare exactly one <c>PackageReference</c> (the
	/// matching <c>Microsoft.Extensions</c> abstractions package) and no <c>ProjectReference</c>, so the runtime support of the
	/// log-message generator and the redaction taxonomy stay cheap for any project to take.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void LoggingAndComplianceAbstractions_ShouldDeclareExactlyOnePackageAndNoProjectReference()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		Dictionary<string, string> expectedPackages = new(StringComparer.Ordinal)
		{
			["Logging.Abstractions"] = "Microsoft.Extensions.Logging.Abstractions",
			["Compliance.Abstractions"] = "Microsoft.Extensions.Compliance.Abstractions",
		};
		List<string> violations = [];

		// Act
		foreach ((string name, string expectedPackage) in expectedPackages)
		{
			if (graph.Find(name) is not { } project)
			{
				violations.Add($"{name}: not found in the graph");
				continue;
			}

			violations.AddRange(project.References.Select(edge => $"{name} -> {edge.Name} (ProjectReference)"));

			List<string> packages = [.. ReadPackageReferences(graph, project)];

			if (packages.Count != 1 || !string.Equals(packages[0], expectedPackage, StringComparison.Ordinal))
			{
				violations.Add($"{name}: expected exactly the package {expectedPackage}, found [{string.Join(", ", packages)}]");
			}
		}

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Logging.Abstractions/Compliance.Abstractions breaking their package-weight budget", violations));
	}

	/// <summary>
	/// Verifies that every <c>GBLOG</c> diagnostic the log-message generator reports (the rows of its <c>AnalyzerReleases</c>
	/// tables) is described in <c>docs/guide/logging.md</c>, so a rule cannot ship without telling its reader how to fix it.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void LoggingGeneratorDiagnostics_ShouldAllBeDocumented()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		string generatorDirectory = Path.Combine(graph.RepositoryRoot, "src", "foundation", "CodeTools");
		string documentation = File.ReadAllText(Path.Combine(graph.RepositoryRoot, "docs", "guide", "logging.md"));
		List<string> ruleIds =
		[
			.. Directory.EnumerateFiles(generatorDirectory, "AnalyzerReleases.*.md", SearchOption.AllDirectories)
				.SelectMany(File.ReadLines)
				.Where(static line => line.StartsWith("GBLOG", StringComparison.Ordinal))
				.Select(static line => line[..line.IndexOf(' ', StringComparison.Ordinal)]),
		];

		// Act
		List<string> undocumented = [.. ruleIds.Where(id => !documentation.Contains(id, StringComparison.Ordinal))];

		// Assert
		Assert.NotEmpty(ruleIds);
		Assert.True(undocumented.Count == 0, ViolationMessage.Describe("GBLOG diagnostics missing from docs/guide/logging.md", undocumented));
	}

	/// <summary>
	/// Verifies that the Durable Task family and the workflow family never reach each other: no project whose name has a <c>DTFx</c> segment reaches a project whose name has a
	/// <c>Workflow</c> segment, and no project of the workflow family reaches one of the Durable Task family, directly or through any chain of projects. The two engines are
	/// alternatives, so a product that offers both (<c>NetTiller.DTFx</c> next to <c>NetTiller.Workflow</c>, <c>ServiceNow.DTFx</c> next to <c>ServiceNow.Workflow</c>) keeps each layer on its own engine.
	/// Composition roots are exempt, like in the cross-product rules.
	/// </summary>
	/// <remarks>
	/// The references the shared build files inject centrally can only point into <c>foundation/</c>, which <see cref="BuildSystemInvariantTests"/> proves, so they cannot join the two families.
	/// Both families must exist, or the rule would pass on an empty set.
	/// </remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void DTFxAndWorkflow_ShouldNeverReferenceEachOther()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;

		// Act
		List<string> violations = FindEngineFamilyCrossings(graph);

		// Assert
		Assert.True(graph.Projects.Any(static project => IsDTFxFamily(project.Name)), "No Durable Task project was found in the graph.");
		Assert.True(graph.Projects.Any(static project => IsWorkflowFamily(project.Name)), "No workflow project was found in the graph.");
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Durable Task and workflow projects reaching each other", violations));
	}

	/// <summary>
	/// Negative control for <see cref="DTFxAndWorkflow_ShouldNeverReferenceEachOther"/>: a direct and a transitive edge in each direction are flagged, while a layer on its own engine, a
	/// composition root that wires both and a name that only looks like a family member are not.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void EngineFamilyRule_ShouldFlagADirectAndATransitiveEdgeInEachDirection()
	{
		// Arrange
		ProjectReferenceGraph dirty = SyntheticGraph(
			Synthetic("NetTiller.DTFx", "NetTiller.Workflow.Abstractions"),
			Synthetic("NetTiller.Workflow.Abstractions"),
			Synthetic("ServiceNow.DTFx", "ServiceNow.Api.Client"),
			Synthetic("ServiceNow.Api.Client", "Workflow"),
			Synthetic("Workflow"),
			Synthetic("NetTiller.Workflow", "NetTiller.DTFx.Abstractions"),
			Synthetic("NetTiller.DTFx.Abstractions"),
			Synthetic("Workflow.Steps.Ssh", "Shared.Helper"),
			Synthetic("Shared.Helper", "DTFx.Core"),
			Synthetic("DTFx.Core"));
		ProjectReferenceGraph clean = SyntheticGraph(
			Synthetic("NetTiller.DTFx", "DTFx.Core"),
			Synthetic("DTFx.Core"),
			Synthetic("NetTiller.Workflow", "Workflow"),
			Synthetic("Workflow"),
			Synthetic("Apps.Cli", "NetTiller.DTFx", "NetTiller.Workflow") with { Tier = ProjectTier.App },
			Synthetic("Acme.DTFxLike", "Workflow"));

		// Act
		List<string> violations = FindEngineFamilyCrossings(dirty);
		List<string> accepted = FindEngineFamilyCrossings(clean);

		// Assert
		Assert.Equal(
			[
				"NetTiller.DTFx reaches NetTiller.Workflow.Abstractions",
				"NetTiller.Workflow reaches NetTiller.DTFx.Abstractions",
				"ServiceNow.DTFx reaches Workflow",
				"Workflow.Steps.Ssh reaches DTFx.Core",
			],
			[.. violations.Order(StringComparer.Ordinal)]);
		Assert.Empty(accepted);
		Assert.False(IsDTFxFamily("Acme.DTFxLike"));
		Assert.True(IsDTFxFamily("NetTiller.DTFx.Activities"));
		Assert.True(IsWorkflowFamily("ServiceNow.Workflow.Abstractions"));
	}

	/// <summary>
	/// Verifies that no project of the Durable Task family is AOT-compatible: the root build file forces <c>IsAotCompatible=false</c> for every project whose name has a <c>DTFx</c> segment, wherever the project sits (a pack
	/// folder, a product folder, a future product) and without a per-project or per-folder file, and no such project opts back in. The Durable Task stack proxies its activity interfaces at run time and cannot satisfy the
	/// trim and NativeAOT analyzers.
	/// </summary>
	/// <remarks>
	/// The condition is read from the root build file and evaluated for fixed names on both sides, so a condition that the evaluator cannot read (which it treats as true) fails on the names it must not match.
	/// </remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void DTFxFamilyProjects_ShouldNeverBeAotCompatible()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		XDocument rootProps = XDocument.Load(Path.Combine(graph.RepositoryRoot, "Directory.Build.props"));
		List<ProjectNode> family = [.. graph.Projects.Where(static project => IsDTFxFamily(project.Name))];
		string[] forced = ["DTFx", "DTFx.Core", "NetTiller.DTFx", "NetTiller.DTFx.Activities", "NetTiller.Governance.DTFx.Activities", "NetTiller.Management.State.DTFx", "ServiceNow.DTFx.Abstractions"];
		string[] kept = ["Workflow", "NetTiller.Core", "NetTiller.Workflow.Steps", "NetTiller.Governance.Workflow.Steps", "Acme.DTFxLike", "NetTiller.DTFxLike", "DTFxCore", "Apps.Workflow.Server"];

		// Act
		List<string> violations =
		[
			.. FindAotForcingMismatches(rootProps, [.. forced, .. family.Select(static project => project.Name)], kept),
			.. FindAotOptIns(family.Select(project => (project.Name, XDocument.Load(Path.Combine(graph.RepositoryRoot, project.RelativePath))))),
		];

		// Assert
		Assert.NotEmpty(family);
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Durable Task projects that are not forced off AOT compatibility by the root build file", violations));
	}

	/// <summary>
	/// Negative and positive control for the AOT rule: a root build file that forces the property off for every name shape of the family is accepted; a file without the group, a group whose assignment is guarded by the
	/// root default (dead, because the default already ran), a condition that misses the <c>.DTFx</c> ending, a condition that is too wide, and a project file that sets the property back to true are flagged.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AotRule_ShouldFlagAMissingGuardedNarrowOrWideForcingAndAnOptIn()
	{
		// Arrange
		const string CONDITION = "$(MSBuildProjectName) == 'DTFx' Or $(MSBuildProjectName.StartsWith('DTFx.')) Or $(MSBuildProjectName.EndsWith('.DTFx')) Or $(MSBuildProjectName.Contains('.DTFx.'))";
		string[] forced = ["DTFx", "DTFx.Core", "NetTiller.DTFx", "NetTiller.Governance.DTFx.Activities", "ServiceNow.DTFx.Abstractions"];
		string[] kept = ["Workflow", "NetTiller.Core", "Acme.DTFxLike", "NetTiller.DTFxLike", "DTFxCore"];
		XDocument good = XDocument.Parse($"<Project><PropertyGroup><IsAotCompatible Condition=\"'$(IsAotCompatible)' == ''\">true</IsAotCompatible></PropertyGroup><PropertyGroup Condition=\"{CONDITION}\"><IsAotCompatible>false</IsAotCompatible></PropertyGroup></Project>");
		XDocument mixedCase = XDocument.Parse($"<Project><PropertyGroup><IsAotCompatible Condition=\"'$(IsAotCompatible)' == ''\">true</IsAotCompatible></PropertyGroup><PropertyGroup Condition=\"{CONDITION}\"><IsAotCompatible> False </IsAotCompatible></PropertyGroup></Project>");
		XDocument absent = XDocument.Parse("<Project><PropertyGroup><IsAotCompatible Condition=\"'$(IsAotCompatible)' == ''\">true</IsAotCompatible></PropertyGroup></Project>");
		XDocument guarded = XDocument.Parse($"<Project><PropertyGroup Condition=\"{CONDITION}\"><IsAotCompatible Condition=\"'$(IsAotCompatible)' == ''\">false</IsAotCompatible></PropertyGroup></Project>");
		XDocument narrow = XDocument.Parse("<Project><PropertyGroup Condition=\"$(MSBuildProjectName) == 'DTFx' Or $(MSBuildProjectName.StartsWith('DTFx.')) Or $(MSBuildProjectName.Contains('.DTFx.'))\"><IsAotCompatible>false</IsAotCompatible></PropertyGroup></Project>");
		XDocument wide = XDocument.Parse("<Project><PropertyGroup Condition=\"$(MSBuildProjectName.Contains('DTFx'))\"><IsAotCompatible>false</IsAotCompatible></PropertyGroup></Project>");
		XDocument everything = XDocument.Parse("<Project><PropertyGroup><IsAotCompatible>false</IsAotCompatible></PropertyGroup></Project>");
		XDocument optIn = XDocument.Parse("<Project><PropertyGroup><IsAotCompatible>true</IsAotCompatible></PropertyGroup></Project>");
		XDocument optOut = XDocument.Parse("<Project><PropertyGroup><IsAotCompatible>false</IsAotCompatible></PropertyGroup></Project>");
		XDocument optInMixedCase = XDocument.Parse("<Project><PropertyGroup><IsAotCompatible>True</IsAotCompatible></PropertyGroup></Project>");
		XDocument optInPadded = XDocument.Parse("<Project><PropertyGroup><IsAotCompatible> TRUE </IsAotCompatible></PropertyGroup></Project>");

		// Act
		List<string> forGood = FindAotForcingMismatches(good, forced, kept);
		List<string> forMixedCase = FindAotForcingMismatches(mixedCase, forced, kept);
		List<string> forAbsent = FindAotForcingMismatches(absent, forced, kept);
		List<string> forGuarded = FindAotForcingMismatches(guarded, forced, kept);
		List<string> forNarrow = FindAotForcingMismatches(narrow, forced, kept);
		List<string> forWide = FindAotForcingMismatches(wide, forced, kept);
		List<string> forEverything = FindAotForcingMismatches(everything, forced, kept);
		List<string> forOptIn = FindAotOptIns([("NetTiller.DTFx", optIn), ("DTFx.Core", optOut), ("ServiceNow.DTFx", optInMixedCase), ("NetTiller.DTFx.Activities", optInPadded)]);

		// Assert
		Assert.Empty(forGood);
		Assert.Empty(forMixedCase);
		Assert.Equal(forced.Select(static name => $"{name} is not forced to IsAotCompatible=false by the root build file"), forAbsent);
		Assert.Equal(forced.Select(static name => $"{name} is not forced to IsAotCompatible=false by the root build file"), forGuarded);
		Assert.Equal(["NetTiller.DTFx is not forced to IsAotCompatible=false by the root build file"], forNarrow);
		Assert.Equal(["Acme.DTFxLike is forced to IsAotCompatible=false by the root build file", "NetTiller.DTFxLike is forced to IsAotCompatible=false by the root build file", "DTFxCore is forced to IsAotCompatible=false by the root build file"], forWide);
		Assert.Equal(kept.Select(static name => $"{name} is forced to IsAotCompatible=false by the root build file"), forEverything);
		Assert.Equal(["NetTiller.DTFx sets IsAotCompatible=true", "ServiceNow.DTFx sets IsAotCompatible=true", "NetTiller.DTFx.Activities sets IsAotCompatible=true"], forOptIn);
	}

	/// <summary>
	/// Verifies that a library under <c>src/</c> that claims AOT compatibility references only projects that claim it too, so that the claim covers what the package brings along. Apps are exempt, and so is the source
	/// generator, which is referenced as an analyzer only. A reference that must stay is named in the allow list with its reason.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AotCompatibleLibraries_ShouldReferenceOnlyAotCompatibleProjects()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		CentralReferences central = NetTillerStandaloneRules.LoadCentralReferences(graph.RepositoryRoot, graph.Projects.Select(project => Path.Combine(graph.RepositoryRoot, project.RelativePath)));
		HashSet<string> claiming = new(
			graph.Projects.Where(project => ClaimsAotCompatibility(LoadBuildDocuments(graph.RepositoryRoot, project.RelativePath), project.Name)).Select(static project => project.Name),
			StringComparer.Ordinal);

		// Act
		List<string> violations = FindAotClaimBreaks(graph, claiming, central, _allowedAotClaimBreaks);

		// Assert
		Assert.Contains("NetTiller.Core", claiming);
		Assert.DoesNotContain("Workflow", claiming);
		Assert.DoesNotContain("DTFx.Core", claiming);
		Assert.True(violations.Count == 0, ViolationMessage.Describe("AOT-compatible libraries that reference a project without the claim", violations));
	}

	/// <summary>
	/// Negative and positive control for the AOT claim rule: a declared and an injected reference of a claiming library are flagged, as are an allow-list entry that matches nothing or has no reason; an app, a library without
	/// the claim, the analyzer reference and an allowed reference are accepted. The claim is read as MSBuild sets it: the last assignment that applies wins, and a default guarded on an unset value is dead behind one.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AotClaimRule_ShouldFlagAClaimingLibraryThatReferencesAProjectWithoutTheClaim()
	{
		// Arrange
		XDocument rootDefault = XDocument.Parse("<Project><PropertyGroup><IsAotCompatible Condition=\"'$(IsAotCompatible)' == ''\">true</IsAotCompatible></PropertyGroup></Project>");
		XDocument off = XDocument.Parse("<Project><PropertyGroup><IsAotCompatible> False </IsAotCompatible></PropertyGroup></Project>");
		XDocument on = XDocument.Parse("<Project><PropertyGroup><IsAotCompatible>true</IsAotCompatible></PropertyGroup></Project>");
		XDocument deadDefault = XDocument.Parse("<Project><PropertyGroup><IsAotCompatible Condition=\"'$(IsAotCompatible)' == ''\">false</IsAotCompatible></PropertyGroup></Project>");
		XDocument byName = XDocument.Parse("<Project><PropertyGroup Condition=\" '$(MSBuildProjectName)' != 'Lib.Steps' \"><IsAotCompatible>false</IsAotCompatible></PropertyGroup></Project>");
		ProjectReferenceGraph graph = SyntheticGraph(
			Synthetic("Lib", "Engine", "Other"),
			Synthetic("Silent", "Engine"),
			Synthetic("Host", "Engine") with { Tier = ProjectTier.App },
			Synthetic("Engine"),
			Synthetic("Other"),
			Synthetic("Injected"),
			Synthetic("CodeTools"));
		HashSet<string> claiming = new(["Lib", "Host", "Other"], StringComparer.Ordinal);
		CentralReferences central = CentralReferences.Unconditional(["Injected", "CodeTools"], []);

		// Act
		bool[] claims =
		[
			ClaimsAotCompatibility([rootDefault], "Lib"),
			ClaimsAotCompatibility([rootDefault, off], "Lib"),
			ClaimsAotCompatibility([rootDefault, off, on], "Lib"),
			ClaimsAotCompatibility([rootDefault, deadDefault], "Lib"),
			ClaimsAotCompatibility([rootDefault, byName], "Lib"),
			ClaimsAotCompatibility([rootDefault, byName], "Lib.Steps"),
		];
		List<string> violations = FindAotClaimBreaks(graph, claiming, central, []);
		List<string> withAllowList = FindAotClaimBreaks(graph, claiming, central, [("Lib", "Engine", "reason"), ("Lib", "Injected", " "), ("Other", "Engine", "reason")]);

		// Assert
		Assert.Equal([true, false, true, true, false, true], claims);
		AssertLines(
			[
				"Lib claims AOT compatibility and references Engine, which does not",
				"Lib claims AOT compatibility and references Injected, which does not",
				"Other claims AOT compatibility and references Injected, which does not",
			],
			violations);
		AssertLines(
			[
				"Other claims AOT compatibility and references Injected, which does not",
				"the allow-list entry Lib -> Injected has no reason",
				"the allow-list entry Other -> Engine matches no reference",
			],
			withAllowList);
	}

	/// <summary>
	/// Verifies that no project under <c>src/</c> references a project under the top-level <c>samples/</c> folder: the samples show how to use the libraries, so a library that depends on one
	/// would invert that. Test projects are not covered: two of them host a sample web application in process on purpose.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SrcProjects_ShouldNotDependOnSamples()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		List<string> violations = FindReferencesIntoFolder(repositoryRoot, ["src"], "samples");

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("src/ projects referencing a project under samples/", violations));
	}

	/// <summary>
	/// Negative control for <see cref="SrcProjects_ShouldNotDependOnSamples"/>: a reference into the top-level <c>samples/</c> folder is flagged, with either path separator, while a
	/// reference into <c>test/samples/</c>, an ordinary project reference and a project file in a build output folder are not. A test project is flagged only when <c>test/</c> is searched.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SamplesRule_ShouldFlagAReferenceIntoTheTopLevelSamplesFolderOnly()
	{
		// Arrange
		DirectoryInfo root = Directory.CreateTempSubdirectory("arch-samples-");

		try
		{
			WriteProject(root, "src/lib/Lib.csproj", "../../samples/Web/App/App.csproj");
			WriteProject(root, "src/other/Other.csproj", "..\\..\\samples\\Web\\App\\App.csproj");
			WriteProject(root, "test/lib/Lib.Tests.csproj", "../../src/lib/Lib.csproj", "../samples/Agents/Agent.Tests.csproj");
			WriteProject(root, "test/samples/Agents/Agent.Tests.csproj", "../../../src/lib/Lib.csproj");
			WriteProject(root, "src/lib/obj/Phantom.csproj", "../../../samples/Web/App/App.csproj");

			WriteProject(root, "test/host/Host.Tests.csproj", "../../samples/Web/App/App.csproj");

			// Act
			List<string> inSrc = FindReferencesIntoFolder(root.FullName, ["src"], "samples");
			List<string> inSrcAndTest = FindReferencesIntoFolder(root.FullName, ["src", "test"], "samples");

			// Assert
			Assert.Equal(
				[
					"src/lib/Lib.csproj -> samples/Web/App/App.csproj",
					"src/other/Other.csproj -> samples/Web/App/App.csproj",
				],
				[.. inSrc.Order(StringComparer.Ordinal)]);
			Assert.Equal(
				[
					"src/lib/Lib.csproj -> samples/Web/App/App.csproj",
					"src/other/Other.csproj -> samples/Web/App/App.csproj",
					"test/host/Host.Tests.csproj -> samples/Web/App/App.csproj",
				],
				[.. inSrcAndTest.Order(StringComparer.Ordinal)]);
		}
		finally
		{
			root.Delete(true);
		}
	}

	/// <summary>
	/// Determines whether a project belongs to the Durable Task family: its name has a <c>DTFx</c> segment (<c>DTFx.Core</c>, <c>NetTiller.DTFx.Activities</c>, <c>ServiceNow.DTFx</c>).
	/// </summary>
	/// <param name="projectName">The project name without its extension.</param>
	/// <returns><see langword="true"/> for a Durable Task project.</returns>
	private static bool IsDTFxFamily(string projectName) => HasSegment(projectName, "DTFx");

	/// <summary>
	/// Determines whether a project belongs to the workflow family: its name has a <c>Workflow</c> segment (<c>Workflow</c>, <c>Workflow.Steps.Data</c>, <c>NetTiller.Workflow.Abstractions</c>).
	/// </summary>
	/// <param name="projectName">The project name without its extension.</param>
	/// <returns><see langword="true"/> for a workflow project.</returns>
	private static bool IsWorkflowFamily(string projectName) => HasSegment(projectName, "Workflow");

	private static bool HasSegment(string projectName, string segment) => projectName.Split('.').Contains(segment, StringComparer.Ordinal);

	/// <summary>
	/// Compares the projects that the root build file forces to <c>IsAotCompatible=false</c> with the projects that must and must not be forced. Only a group whose assignment carries no condition of its own counts: a
	/// guarded assignment (<c>'$(IsAotCompatible)' == ''</c>) is dead behind the root default that has already set the property.
	/// </summary>
	/// <param name="rootProps">The root <c>Directory.Build.props</c>.</param>
	/// <param name="mustBeForced">The project names that must be forced off.</param>
	/// <param name="mustKeepTheDefault">The project names that must not be forced off.</param>
	/// <returns>One line per name on the wrong side; empty when both lists are right.</returns>
	private static List<string> FindAotForcingMismatches(XDocument rootProps, IEnumerable<string> mustBeForced, IEnumerable<string> mustKeepTheDefault)
	{
		List<string?> conditions =
		[
			.. rootProps.Descendants("PropertyGroup")
				.Where(static group => group.Elements("IsAotCompatible").Any(static element => element.Attribute("Condition") is null
					&& string.Equals(element.Value.Trim(), "false", StringComparison.OrdinalIgnoreCase)))
				.Select(static group => group.Attribute("Condition")?.Value),
		];

		bool IsForced(string name) => conditions.Any(condition => MSBuildConditionEvaluator.AppliesTo(condition, name));

		return
		[
			.. mustBeForced.Distinct(StringComparer.Ordinal).Where(name => !IsForced(name)).Select(static name => $"{name} is not forced to IsAotCompatible=false by the root build file"),
			.. mustKeepTheDefault.Distinct(StringComparer.Ordinal).Where(IsForced).Select(static name => $"{name} is forced to IsAotCompatible=false by the root build file"),
		];
	}

	/// <summary>
	/// Finds the project files that set <c>IsAotCompatible</c> to <c>true</c> themselves, which a project file can do whatever the build files above it say.
	/// </summary>
	/// <param name="projects">The project names with their parsed project files.</param>
	/// <returns>One line per project that opts in.</returns>
	private static List<string> FindAotOptIns(IEnumerable<(string Name, XDocument Document)> projects) =>
	[
		.. projects
			.Where(static project => project.Document.Descendants("IsAotCompatible").Any(static element => string.Equals(element.Value.Trim(), "true", StringComparison.OrdinalIgnoreCase)))
			.Select(static project => $"{project.Name} sets IsAotCompatible=true"),
	];

	/// <summary>
	/// Loads the build files that can set a property of a project: every <c>Directory.Build.props</c> from the repository root down to the project folder, each of which imports its parent first, and then the project file.
	/// </summary>
	/// <param name="repositoryRoot">The absolute repository root.</param>
	/// <param name="relativePath">The project file path relative to the repository root.</param>
	/// <returns>The documents in the order MSBuild reads their assignments.</returns>
	private static List<XDocument> LoadBuildDocuments(string repositoryRoot, string relativePath)
	{
		List<string> folders = [repositoryRoot];

		foreach (string segment in relativePath.Split('/')[..^1])
		{
			folders.Add(Path.Combine(folders[^1], segment));
		}

		return
		[
			.. folders.Select(static folder => Path.Combine(folder, "Directory.Build.props")).Where(File.Exists).Select(static file => XDocument.Load(file)),
			XDocument.Load(Path.Combine(repositoryRoot, relativePath)),
		];
	}

	/// <summary>
	/// Reads the value that <c>IsAotCompatible</c> ends with for a project.
	/// </summary>
	/// <param name="buildDocuments">The build files in the order MSBuild reads them.</param>
	/// <param name="projectName">The project name, which the name conditions are evaluated against.</param>
	/// <returns><see langword="true"/> when the project claims AOT compatibility.</returns>
	private static bool ClaimsAotCompatibility(IEnumerable<XDocument> buildDocuments, string projectName)
	{
		string? value = null;

		foreach (XElement element in buildDocuments.SelectMany(static document => document.Descendants("IsAotCompatible")))
		{
			bool applies = element.AncestorsAndSelf()
				.Select(static node => node.Attribute("Condition")?.Value)
				.All(condition => string.Equals(condition?.Replace(" ", string.Empty, StringComparison.Ordinal), "'$(IsAotCompatible)'==''", StringComparison.Ordinal)
					? value is null
					: MSBuildConditionEvaluator.AppliesTo(condition, projectName));

			if (applies)
			{
				value = element.Value.Trim();
			}
		}

		return string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Finds the declared and injected references from a claiming library to a project without the claim, and the allow-list entries that are stale or unexplained.
	/// </summary>
	/// <param name="graph">The project graph.</param>
	/// <param name="claiming">The names of the projects that claim AOT compatibility.</param>
	/// <param name="central">The references the shared build files inject.</param>
	/// <param name="allowed">The references that may stay, each with its reason.</param>
	/// <returns>One line per finding, in ordinal order.</returns>
	private static List<string> FindAotClaimBreaks(ProjectReferenceGraph graph, HashSet<string> claiming, CentralReferences central, IReadOnlyList<(string From, string To, string Reason)> allowed)
	{
		// CodeTools is the source generator: it runs in the compiler and no package depends on it.
		List<(string From, string To)> breaks =
		[
			.. graph.Projects
				.Where(project => project.Tier != ProjectTier.App && claiming.Contains(project.Name))
				.SelectMany(project => project.References.Select(static edge => edge.Name)
					.Concat(central.ProjectsFor(project.Name))
					.Distinct(StringComparer.Ordinal)
					.Where(name => name != "CodeTools" && name != project.Name && graph.Find(name) is not null && !claiming.Contains(name))
					.Select(name => (project.Name, name))),
		];

		List<string> findings =
		[
			.. breaks
				.Where(edge => !allowed.Any(entry => entry.From == edge.From && entry.To == edge.To))
				.Select(static edge => $"{edge.From} claims AOT compatibility and references {edge.To}, which does not"),
			.. allowed.Where(entry => !breaks.Contains((entry.From, entry.To))).Select(static entry => $"the allow-list entry {entry.From} -> {entry.To} matches no reference"),
			.. allowed.Where(static entry => string.IsNullOrWhiteSpace(entry.Reason)).Select(static entry => $"the allow-list entry {entry.From} -> {entry.To} has no reason"),
		];

		findings.Sort(StringComparer.Ordinal);
		return findings;
	}

	/// <summary>
	/// Asserts that the lines that a rule produced are the expected lines, in the same order and with the same repeats. A failure names every line that is missing and every line that is unexpected and, always, the order the rule produced.
	/// </summary>
	/// <param name="expected">The expected lines, in the order the rule orders them.</param>
	/// <param name="actual">The lines that the rule produced.</param>
	private static void AssertLines(IEnumerable<string> expected, IEnumerable<string> actual)
	{
		List<string> expectedLines = [.. expected];
		List<string> actualLines = [.. actual];
		List<string> missing = [.. expectedLines.Except(actualLines, StringComparer.Ordinal).Order(StringComparer.Ordinal)];
		List<string> unexpected = [.. actualLines.Except(expectedLines, StringComparer.Ordinal).Order(StringComparer.Ordinal)];

		Assert.True(
			expectedLines.SequenceEqual(actualLines, StringComparer.Ordinal),
			$"{ViolationMessage.Describe("Expected lines that are missing", missing)}{Environment.NewLine}{ViolationMessage.Describe("Lines that are not expected", unexpected)}{Environment.NewLine}{ViolationMessage.Describe("Lines the rule produced, in order", actualLines)}");
	}

	private static List<string> FindUnsanctionedCrossProductReferences(ProjectReferenceGraph graph)
	{
		List<string> violations = [];

		foreach (ProjectNode project in graph.Projects.Where(static p => p.Tier != ProjectTier.App))
		{
			string? sanctioned = SanctionedEngineTarget(project);

			foreach (ProjectEdge edge in project.References.OrderBy(static edge => edge.Name, StringComparer.Ordinal))
			{
				if (graph.Find(edge.Name) is not { } reference
					|| reference.Product == project.Product
					|| reference.Product == "foundation"
					|| string.Equals(reference.Name, sanctioned, StringComparison.Ordinal))
				{
					continue;
				}

				violations.Add($"{project.Name} ({project.Product}) -> {reference.Name} ({reference.Product}) in {project.RelativePath}");
			}
		}

		return violations;
	}

	private static List<string> FindUnsanctionedCrossProductReaches(ProjectReferenceGraph graph)
	{
		List<string> violations = [];

		foreach (ProjectNode project in graph.Projects.Where(static p => p.Tier != ProjectTier.App))
		{
			HashSet<string> permittedViaException = new(
				SanctionedEngineTarget(project) is { } sanctioned && graph.Find(sanctioned) is { } target
					? graph.TransitiveDependenciesOf(target).Prepend(target).Select(static p => p.Name)
					: Enumerable.Empty<string>(),
				StringComparer.Ordinal);

			foreach (ProjectNode dependency in graph.TransitiveDependenciesOf(project).OrderBy(static dependency => dependency.Name, StringComparer.Ordinal))
			{
				if (dependency.Product == project.Product || dependency.Product == "foundation" || permittedViaException.Contains(dependency.Name))
				{
					continue;
				}

				violations.Add($"{project.Name} ({project.Product}) reaches {dependency.Name} ({dependency.Product})");
			}
		}

		return violations;
	}

	/// <summary>
	/// Gets the one project that an engine-facing layer may reference across the product boundary.
	/// </summary>
	/// <param name="project">The project.</param>
	/// <returns>
	/// <c>Workflow</c> for a project of an engine-layer product whose name has a <c>Workflow</c> segment and which sits below a <c>Workflow</c> folder, <c>DTFx.Core</c> likewise for the <c>DTFx</c> segment and folder, and
	/// <see langword="null"/> for every other project, including one that has both segments (the two engines are alternatives).
	/// </returns>
	private static string? SanctionedEngineTarget(ProjectNode project)
	{
		if (project.Product is not { } product || !_engineLayerProducts.Contains(product, StringComparer.Ordinal))
		{
			return null;
		}

		string[] folders = project.RelativePath.Split('/')[..^1];
		bool workflow = IsWorkflowFamily(project.Name) && folders.Contains("Workflow", StringComparer.Ordinal);
		bool dtfx = IsDTFxFamily(project.Name) && folders.Contains("DTFx", StringComparer.Ordinal);

		return workflow == dtfx ? null : workflow ? "Workflow" : "DTFx.Core";
	}

	/// <summary>
	/// Finds every non-composition-root project of one engine family that reaches a project of the other, directly or transitively.
	/// </summary>
	/// <param name="graph">The project graph.</param>
	/// <returns>One <c>"A reaches B"</c> line per crossing; empty when the families are isolated.</returns>
	private static List<string> FindEngineFamilyCrossings(ProjectReferenceGraph graph)
	{
		List<string> violations = [];

		foreach (ProjectNode project in graph.Projects.Where(static p => p.Tier != ProjectTier.App))
		{
			bool fromDTFx = IsDTFxFamily(project.Name);
			bool fromWorkflow = IsWorkflowFamily(project.Name);

			if (!fromDTFx && !fromWorkflow)
			{
				continue;
			}

			violations.AddRange(graph.TransitiveDependenciesOf(project)
				.Where(dependency => (fromDTFx && IsWorkflowFamily(dependency.Name)) || (fromWorkflow && IsDTFxFamily(dependency.Name)))
				.Select(dependency => $"{project.Name} reaches {dependency.Name}")
				.Order(StringComparer.Ordinal));
		}

		return violations;
	}

	/// <summary>
	/// Finds every <c>ProjectReference</c> of the project files beneath the search folders that resolves into a folder directly under the repository root.
	/// </summary>
	/// <param name="repositoryRoot">The absolute repository root.</param>
	/// <param name="searchFolders">The folders under the root whose project files are checked.</param>
	/// <param name="forbiddenFolder">The folder under the root that nothing may reference.</param>
	/// <returns>One <c>"project -> target"</c> line per offending reference, relative to the root with forward slashes; empty when the rule holds.</returns>
	private static List<string> FindReferencesIntoFolder(string repositoryRoot, IEnumerable<string> searchFolders, string forbiddenFolder)
	{
		string forbidden = Path.GetFullPath(Path.Combine(repositoryRoot, forbiddenFolder)) + Path.DirectorySeparatorChar;
		List<string> violations = [];

		foreach (string folder in searchFolders)
		{
			string directory = Path.Combine(repositoryRoot, folder);

			if (!Directory.Exists(directory))
			{
				continue;
			}

			foreach (string projectFile in Directory.EnumerateFiles(directory, "*.csproj", SearchOption.AllDirectories).Where(file => !ProjectReferenceGraph.IsInExcludedDirectory(repositoryRoot, file)))
			{
				string projectDirectory = Path.GetDirectoryName(projectFile)!;

				foreach (string include in XDocument.Load(projectFile)
					.Descendants("ProjectReference")
					.Select(static element => element.Attribute("Include")?.Value)
					.Where(static include => !string.IsNullOrWhiteSpace(include) && !include.Contains("$(", StringComparison.Ordinal))
					.Select(static include => include!))
				{
					string target = Path.GetFullPath(Path.Combine(projectDirectory, include.Replace('\\', Path.DirectorySeparatorChar)));

					if (target.StartsWith(forbidden, StringComparison.Ordinal))
					{
						violations.Add($"{RelativeToRoot(repositoryRoot, projectFile)} -> {RelativeToRoot(repositoryRoot, target)}");
					}
				}
			}
		}

		return violations;
	}

	private static string RelativeToRoot(string repositoryRoot, string path) => Path.GetRelativePath(repositoryRoot, path).Replace('\\', '/');

	private static void WriteProject(DirectoryInfo root, string relativePath, params IReadOnlyList<string> references)
	{
		string file = Path.Combine(root.FullName, relativePath);
		Directory.CreateDirectory(Path.GetDirectoryName(file)!);
		XElement project = new("Project", new XAttribute("Sdk", "Microsoft.NET.Sdk"), new XElement("ItemGroup", references.Select(static reference => new XElement("ProjectReference", new XAttribute("Include", reference)))));
		project.Save(file);
	}

	private static ProjectNode SyntheticIn(string product, string relativeFolder, string name, params IReadOnlyList<string> references) =>
		Synthetic(name, references) with { Product = product, RelativePath = $"src/{product}/{relativeFolder}/{name}.csproj" };

	private static ProjectNode Synthetic(string name, params IReadOnlyList<string> references) =>
		new(
			name,
			$"src/synthetic/{name}/{name}.csproj",
			ProjectTier.Library,
			null,
			[.. references.Select(static reference => new ProjectEdge(reference, $"/synthetic/{reference}/{reference}.csproj"))]);

	private static ProjectReferenceGraph SyntheticGraph(params IReadOnlyList<ProjectNode> nodes) => ProjectReferenceGraph.Create("/synthetic", nodes);

	/// <summary>
	/// Reads the <c>PackageReference</c> Include values a project declares directly in its own <c>.csproj</c> file.
	/// </summary>
	/// <param name="graph">The graph the project belongs to, used to resolve its absolute path.</param>
	/// <param name="project">The project to read.</param>
	/// <returns>The declared package names, in declaration order.</returns>
	private static IEnumerable<string> ReadPackageReferences(ProjectReferenceGraph graph, ProjectNode project)
		=> XDocument.Load(Path.Combine(graph.RepositoryRoot, project.RelativePath))
			.Descendants("PackageReference")
			.Select(static element => element.Attribute("Include")?.Value)
			.Where(static include => !string.IsNullOrWhiteSpace(include))
			.Select(static include => include!);
}
