// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Holds the live tree to <see cref="UiLayeringRules"/>, and proves with synthetic projects that each rule fails when broken.
/// </summary>
public class UiLayeringRuleTests
{
	/// <summary>
	/// Verifies that every project the rules name is in the tree, so that a moved or renamed project cannot make a rule pass
	/// on nothing.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void NamedProjects_ShouldAllBeInTheTree()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		string[] named = [UiLayeringRules.KIT, UiLayeringRules.CONTRACTS, UiLayeringRules.SHELL, UiLayeringRules.SERVER, UiLayeringRules.WORKFLOW_UI, UiLayeringRules.API_CLIENT, UiLayeringRules.APPROVALS_UI, UiLayeringRules.DATA_SOURCE, UiLayeringRules.DASHBOARDS_UI, UiLayeringRules.DASHBOARDS_SERVER, UiLayeringRules.OPSROTAPLUS_UI, UiLayeringRules.OPSROTAPLUS_API_CLIENT];

		// Act
		List<string> missing = [.. named.Where(name => graph.Find(name) is null)];

		// Assert
		Assert.True(missing.Count == 0, ViolationMessage.Describe("Projects that the UI layering rules name but the tree lacks", missing));
	}

	/// <summary>
	/// Verifies that the component kit, the contracts and the workflow screens never reach a shell.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void KitContractsAndWorkflowScreens_ShouldNeverReachAShell()
	{
		// Act
		List<string> violations = UiLayeringRules.FindShellReaches(ProjectReferenceGraph.Instance);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("UI projects that must not depend on a shell", violations));
	}

	/// <summary>
	/// Verifies that the server half of the shell references the contracts only.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ServerHalf_ShouldReferenceOnlyTheContracts()
	{
		// Act
		List<string> violations = UiLayeringRules.FindServerReferenceViolations(ProjectReferenceGraph.Instance);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("References of Ui.Shell.Server besides Ui.Abstractions", violations));
	}

	/// <summary>
	/// Verifies that no judged project but the server half of the shell takes the ASP.NET Core shared framework, and that the
	/// rule does see the server half take it.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void OnlyTheServerHalf_ShouldTakeTheAspNetCoreSharedFramework()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ProjectNode? server = graph.Find(UiLayeringRules.SERVER);

		// Act
		List<string> violations = UiLayeringRules.FindFrameworkViolations(graph, project => Load(graph, project));

		// Assert
		Assert.NotNull(server);
		Assert.NotEmpty(UiLayeringRules.FindFrameworkSources(Load(graph, server)));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("UI projects taking the ASP.NET Core shared framework", violations));
	}

	/// <summary>
	/// Verifies that the contracts declare no dependency at all.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Contracts_ShouldDeclareNoDependency()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;

		// Act
		List<string> violations = UiLayeringRules.FindContractDependencies(graph, project => Load(graph, project));

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Dependencies declared by Ui.Abstractions", violations));
	}

	/// <summary>
	/// Verifies the project references of <c>Workflow.Ui</c>.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WorkflowUi_ShouldReferenceOnlyTheKitTheContractsAndTheApiClient()
	{
		// Act
		List<string> violations = UiLayeringRules.FindWorkflowUiReferenceViolations(ProjectReferenceGraph.Instance, UiLayeringRules.WORKFLOW_UI_REFERENCES_ARE_COMPLETE);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Project references of Workflow.Ui", violations));
	}

	/// <summary>
	/// Verifies the project references of the opt-in approval inbox.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ApprovalInbox_ShouldReferenceOnlyTheKitTheContractsTheWorkflowScreensAndTheApiClient()
	{
		// Act
		List<string> violations = UiLayeringRules.FindApprovalsUiReferenceViolations(ProjectReferenceGraph.Instance);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Project references of Workflow.Ui.Approvals", violations));
	}

	/// <summary>
	/// Verifies that the workflow screens, the kit and the contracts never reach the approval inbox.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WorkflowScreens_ShouldNeverReachTheApprovalInbox()
	{
		// Act
		List<string> violations = UiLayeringRules.FindInboxReaches(ProjectReferenceGraph.Instance);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("UI projects that would bring the opt-in approval inbox with them", violations));
	}

	/// <summary>
	/// Control (positive and negative) of the inbox rules: a shell reference, the framework, a foreign reference and a reach
	/// back from the workflow screens are reported; the allowed references are not.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void InboxRules_ShouldReportAViolatingInbox()
	{
		// Arrange
		XDocument plain = XDocument.Parse("<Project Sdk=\"Microsoft.NET.Sdk.Razor\" />");
		XDocument framework = XDocument.Parse("<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup><FrameworkReference Include=\"Microsoft.AspNetCore.App\" /></ItemGroup></Project>");
		ProjectReferenceGraph dirty = Graph(
			Node("Workflow.Ui", "workflow/Ui", "Bridge"),
			Node("Bridge", "workflow/Bridge", "Workflow.Ui.Approvals"),
			Node("Workflow.Ui.Approvals", "workflow/Ui/Approvals", "Ui.Shell", "Workflow.Api"),
			Node("Ui.Shell", "foundation/Ui/Shell"),
			Node("Workflow.Api", "workflow/Api"));
		ProjectReferenceGraph clean = Graph(
			Node("Ui", "foundation/Ui"),
			Node("Ui.Abstractions", "foundation/Ui/Abstractions"),
			Node("Workflow.Api.Client", "workflow/Api/Client"),
			Node("Workflow.Ui", "workflow/Ui", "Ui", "Ui.Abstractions", "Workflow.Api.Client"),
			Node("Workflow.Ui.Approvals", "workflow/Ui/Approvals", "Ui", "Ui.Abstractions", "Workflow.Api.Client", "Workflow.Ui"),
			Node("Apps.Workflow.Server", "apps/Workflow/Server", "Workflow.Ui.Approvals"));

		// Act
		List<string> reaches = UiLayeringRules.FindShellReaches(dirty);
		List<string> frameworks = UiLayeringRules.FindFrameworkViolations(dirty, project => project.Name == "Workflow.Api" ? framework : plain);
		List<string> references = UiLayeringRules.FindApprovalsUiReferenceViolations(dirty);
		List<string> inbox = UiLayeringRules.FindInboxReaches(dirty);
		List<string> accepted =
		[
			.. UiLayeringRules.FindShellReaches(clean),
			.. UiLayeringRules.FindFrameworkViolations(clean, _ => plain),
			.. UiLayeringRules.FindApprovalsUiReferenceViolations(clean),
			.. UiLayeringRules.FindInboxReaches(clean),
		];

		// Assert
		Assert.Contains("Workflow.Ui.Approvals reaches Ui.Shell", reaches);
		Assert.Contains("Workflow.Ui.Approvals takes Microsoft.AspNetCore.App through Workflow.Api: FrameworkReference Microsoft.AspNetCore.App", frameworks);
		Assert.Equal(["Workflow.Ui.Approvals -> Ui.Shell", "Workflow.Ui.Approvals -> Workflow.Api"], references);
		Assert.Equal(["Workflow.Ui reaches Workflow.Ui.Approvals"], inbox);
		Assert.Empty(accepted);
	}

	/// <summary>
	/// Verifies the project references of the dashboard server half, and that a violation of them is reported.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void DashboardServer_ShouldReferenceOnlyTheEngineAndTheContracts()
	{
		ProjectReferenceGraph dirty = Graph(
			Node("Dashboards.Ui.Server", "dashboards/Ui/Server", "Dashboards.Ui", "Dashboards"),
			Node("Dashboards.Ui", "dashboards/Ui"),
			Node("Dashboards", "dashboards/Dashboards"));

		Assert.Equal(["Dashboards.Ui.Server -> Dashboards.Ui"], UiLayeringRules.FindDashboardsServerReferenceViolations(dirty));
		List<string> violations = UiLayeringRules.FindDashboardsServerReferenceViolations(ProjectReferenceGraph.Instance);
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Project references of Dashboards.Ui.Server", violations));
	}

	/// <summary>
	/// Verifies the project references of the dashboard screens.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void DashboardScreens_ShouldReferenceOnlyTheEngineTheContractsAndTheKit()
	{
		List<string> violations = UiLayeringRules.FindDashboardsUiReferenceViolations(ProjectReferenceGraph.Instance);

		Assert.True(violations.Count == 0, ViolationMessage.Describe("Project references of Dashboards.Ui", violations));
	}

	/// <summary>
	/// Control (positive and negative) of the dashboard screen rules: a shell, a workflow project and the framework are
	/// reported; the allowed references are not.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void DashboardScreenRules_ShouldReportAViolatingScreenProject()
	{
		XDocument plain = XDocument.Parse("<Project Sdk=\"Microsoft.NET.Sdk\" />");
		XDocument framework = XDocument.Parse("<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup><FrameworkReference Include=\"Microsoft.AspNetCore.App\" /></ItemGroup></Project>");
		ProjectReferenceGraph dirty = Graph(
			Node("Dashboards.Ui", "dashboards/Ui", "Ui.Shell", "Workflow.Ui"),
			Node("Ui.Shell", "foundation/Ui/Shell"),
			Node("Workflow.Ui", "workflow/Ui"));
		ProjectReferenceGraph clean = Graph(
			Node("Ui", "foundation/Ui"),
			Node("Ui.Abstractions", "foundation/Ui/Abstractions"),
			Node("DataSources.Abstractions", "foundation/DataSources/Abstractions"),
			Node("Dashboards", "dashboards/Dashboards"),
			Node("Dashboards.Abstractions", "dashboards/Abstractions"),
			Node("Dashboards.Ui", "dashboards/Ui", "Dashboards", "Dashboards.Abstractions", "DataSources.Abstractions", "Ui", "Ui.Abstractions"));

		Assert.Contains("Dashboards.Ui reaches Ui.Shell", UiLayeringRules.FindShellReaches(dirty));
		Assert.Contains(
			"Dashboards.Ui takes Microsoft.AspNetCore.App through Workflow.Ui: FrameworkReference Microsoft.AspNetCore.App",
			UiLayeringRules.FindFrameworkViolations(dirty, project => project.Name == "Workflow.Ui" ? framework : plain));
		Assert.Equal(["Dashboards.Ui -> Ui.Shell", "Dashboards.Ui -> Workflow.Ui"], UiLayeringRules.FindDashboardsUiReferenceViolations(dirty));
		Assert.Empty(UiLayeringRules.FindShellReaches(clean));
		Assert.Empty(UiLayeringRules.FindFrameworkViolations(clean, _ => plain));
		Assert.Empty(UiLayeringRules.FindDashboardsUiReferenceViolations(clean));
	}

	/// <summary>
	/// Verifies the project references of the workflow data source.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WorkflowDataSource_ShouldReferenceOnlyTheScreensTheKitTheContractsTheApiClientAndTheDataSourceContract()
	{
		List<string> violations = UiLayeringRules.FindDataSourceReferenceViolations(ProjectReferenceGraph.Instance);

		Assert.True(violations.Count == 0, ViolationMessage.Describe("Project references of Workflow.Ui.Dashboards", violations));
	}

	/// <summary>
	/// Control (positive and negative) of the data source rules: a shell reference, the framework, a foreign reference and a
	/// reach back from the workflow screens are reported; the allowed references are not.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void DataSourceRules_ShouldReportAViolatingDataSource()
	{
		XDocument plain = XDocument.Parse("<Project Sdk=\"Microsoft.NET.Sdk\" />");
		XDocument framework = XDocument.Parse("<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup><FrameworkReference Include=\"Microsoft.AspNetCore.App\" /></ItemGroup></Project>");
		ProjectReferenceGraph dirty = Graph(
			Node("Workflow.Ui", "workflow/Ui", "Workflow.Ui.Dashboards"),
			Node("Workflow.Ui.Dashboards", "workflow/Ui/Dashboards", "Ui.Shell", "Workflow.Api"),
			Node("Ui.Shell", "foundation/Ui/Shell"),
			Node("Workflow.Api", "workflow/Api"));
		ProjectReferenceGraph clean = Graph(
			Node("Ui", "foundation/Ui"),
			Node("Ui.Abstractions", "foundation/Ui/Abstractions"),
			Node("DataSources.Abstractions", "foundation/DataSources/Abstractions"),
			Node("Workflow.Api.Client", "workflow/Api/Client"),
			Node("Workflow.Ui", "workflow/Ui", "Ui", "Ui.Abstractions", "Workflow.Api.Client"),
			Node("Workflow.Ui.Dashboards", "workflow/Ui/Dashboards", "DataSources.Abstractions", "Ui", "Ui.Abstractions", "Workflow.Api.Client", "Workflow.Ui"));

		Assert.Contains("Workflow.Ui.Dashboards reaches Ui.Shell", UiLayeringRules.FindShellReaches(dirty));
		Assert.Contains(
			"Workflow.Ui.Dashboards takes Microsoft.AspNetCore.App through Workflow.Api: FrameworkReference Microsoft.AspNetCore.App",
			UiLayeringRules.FindFrameworkViolations(dirty, project => project.Name == "Workflow.Api" ? framework : plain));
		Assert.Equal(["Workflow.Ui.Dashboards -> Ui.Shell", "Workflow.Ui.Dashboards -> Workflow.Api"], UiLayeringRules.FindDataSourceReferenceViolations(dirty));
		Assert.Equal(["Workflow.Ui reaches Workflow.Ui.Dashboards"], UiLayeringRules.FindInboxReaches(dirty));
		Assert.Empty(UiLayeringRules.FindShellReaches(clean));
		Assert.Empty(UiLayeringRules.FindFrameworkViolations(clean, _ => plain));
		Assert.Empty(UiLayeringRules.FindDataSourceReferenceViolations(clean));
		Assert.Empty(UiLayeringRules.FindInboxReaches(clean));
	}

	/// <summary>
	/// Control (positive and negative) of the shell rule: a direct and a transitive reach from each guarded project are
	/// reported; the shell's own references, a composition root and a name that only starts like the shell are not.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ShellRule_ShouldReportADirectAndATransitiveReach()
	{
		// Arrange
		ProjectReferenceGraph dirty = Graph(
			Node("Ui", "foundation/Ui", "Ui.Shell"),
			Node("Ui.Abstractions", "foundation/Ui/Abstractions", "Ui.Shell.Server"),
			Node("Ui.Shell", "foundation/Ui/Shell"),
			Node("Ui.Shell.Server", "foundation/Ui/Shell/Server"),
			Node("Workflow.Ui", "workflow/Ui", "Bridge"),
			Node("Bridge", "workflow/Bridge", "Ui.Shell"));
		ProjectReferenceGraph clean = Graph(
			Node("Ui", "foundation/Ui", "Ui.Abstractions", "Ui.ShellLike"),
			Node("Ui.Abstractions", "foundation/Ui/Abstractions"),
			Node("Ui.ShellLike", "foundation/Ui/ShellLike"),
			Node("Ui.Shell", "foundation/Ui/Shell", "Ui", "Ui.Abstractions"),
			Node("Workflow.Ui", "workflow/Ui", "Ui"),
			Node("Apps.Workflow.Server", "apps/Workflow/Server", "Ui.Shell", "Workflow.Ui"));

		// Act
		List<string> violations = UiLayeringRules.FindShellReaches(dirty);
		List<string> accepted = UiLayeringRules.FindShellReaches(clean);

		// Assert
		Assert.Equal(["Ui reaches Ui.Shell", "Ui.Abstractions reaches Ui.Shell.Server", "Workflow.Ui reaches Ui.Shell"], violations);
		Assert.Empty(accepted);
	}

	/// <summary>
	/// Control (positive and negative) of the server rule: references to the kit and to the shell are reported, the one to the
	/// contracts is not.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ServerRule_ShouldReportAReferenceToTheKitOrTheShell()
	{
		// Arrange
		ProjectReferenceGraph dirty = Graph(Node("Ui.Shell.Server", "foundation/Ui/Shell/Server", "Ui", "Ui.Abstractions", "Ui.Shell"));
		ProjectReferenceGraph clean = Graph(Node("Ui.Shell.Server", "foundation/Ui/Shell/Server", "Ui.Abstractions"));

		// Act
		List<string> violations = UiLayeringRules.FindServerReferenceViolations(dirty);
		List<string> accepted = UiLayeringRules.FindServerReferenceViolations(clean);

		// Assert
		Assert.Equal(["Ui.Shell.Server -> Ui", "Ui.Shell.Server -> Ui.Shell"], violations);
		Assert.Empty(accepted);
	}

	/// <summary>
	/// Control (positive and negative) of the framework rule: a framework reference, the web SDK, a package that brings the
	/// framework and a reach into a project that has it are reported; the server half itself and an API project are not
	/// judged.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void FrameworkRule_ShouldReportEveryWayOfTakingTheFramework()
	{
		// Arrange
		XDocument plain = XDocument.Parse("""<Project Sdk="Microsoft.NET.Sdk.Razor"><ItemGroup><PackageReference Include="Lumeo" /></ItemGroup></Project>""");
		XDocument framework = XDocument.Parse("""<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><FrameworkReference Include="Microsoft.AspNetCore.App" /></ItemGroup></Project>""");
		XDocument web = XDocument.Parse("""<Project Sdk="Microsoft.NET.Sdk.Web" />""");
		XDocument carrier = XDocument.Parse("""<Project Sdk="Microsoft.NET.Sdk.Razor"><ItemGroup><PackageReference Include="Microsoft.AspNetCore.Authentication.OpenIdConnect" /></ItemGroup></Project>""");
		ProjectReferenceGraph dirty = Graph(
			Node("Ui", "foundation/Ui"),
			Node("Ui.Extra", "foundation/Ui/Extra"),
			Node("Ui.Other", "foundation/Ui/Other"),
			Node("Ui.Shell", "foundation/Ui/Shell", "Ui.Shell.Server"),
			Node("Ui.Shell.Server", "foundation/Ui/Shell/Server"),
			Node("Workflow.Ui", "workflow/Ui", "Workflow.Api"),
			Node("Workflow.Api", "workflow/Api"));
		Dictionary<string, XDocument> dirtyFiles = new(StringComparer.Ordinal)
		{
			["Ui"] = framework,
			["Ui.Extra"] = web,
			["Ui.Other"] = carrier,
			["Ui.Shell.Server"] = framework,
			["Workflow.Api"] = framework,
		};
		ProjectReferenceGraph clean = Graph(
			Node("Ui", "foundation/Ui"),
			Node("Ui.Shell", "foundation/Ui/Shell", "Ui"),
			Node("Ui.Shell.Server", "foundation/Ui/Shell/Server"),
			Node("Workflow.Ui", "workflow/Ui", "Ui"),
			Node("Workflow.Api", "workflow/Api"));
		Dictionary<string, XDocument> cleanFiles = new(StringComparer.Ordinal)
		{
			["Ui.Shell.Server"] = framework,
			["Workflow.Api"] = framework,
		};

		// Act
		List<string> violations = UiLayeringRules.FindFrameworkViolations(dirty, project => dirtyFiles.GetValueOrDefault(project.Name, plain));
		List<string> accepted = UiLayeringRules.FindFrameworkViolations(clean, project => cleanFiles.GetValueOrDefault(project.Name, plain));

		// Assert
		Assert.Equal(
			[
				"Ui takes Microsoft.AspNetCore.App through Ui: FrameworkReference Microsoft.AspNetCore.App",
				"Ui.Extra takes Microsoft.AspNetCore.App through Ui.Extra: Sdk Microsoft.NET.Sdk.Web",
				"Ui.Other takes Microsoft.AspNetCore.App through Ui.Other: PackageReference Microsoft.AspNetCore.Authentication.OpenIdConnect",
				"Ui.Shell takes Microsoft.AspNetCore.App through Ui.Shell.Server: FrameworkReference Microsoft.AspNetCore.App",
				"Workflow.Ui takes Microsoft.AspNetCore.App through Workflow.Api: FrameworkReference Microsoft.AspNetCore.App",
			],
			violations);
		Assert.Empty(accepted);
	}

	/// <summary>
	/// Control (positive and negative) of the contracts rule: each kind of declared dependency is reported.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ContractsRule_ShouldReportEachKindOfDependency()
	{
		// Arrange
		XDocument heavy = XDocument.Parse("""<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><PackageReference Include="Refit" /><FrameworkReference Include="Microsoft.AspNetCore.App" /></ItemGroup></Project>""");
		XDocument bare = XDocument.Parse("""<Project Sdk="Microsoft.NET.Sdk" />""");
		ProjectReferenceGraph dirty = Graph(Node("Ui.Abstractions", "foundation/Ui/Abstractions", "Utils"));
		ProjectReferenceGraph clean = Graph(Node("Ui.Abstractions", "foundation/Ui/Abstractions"));

		// Act
		List<string> violations = UiLayeringRules.FindContractDependencies(dirty, _ => heavy);
		List<string> accepted = UiLayeringRules.FindContractDependencies(clean, _ => bare);

		// Assert
		Assert.Equal(
			[
				"Ui.Abstractions declares ProjectReference Utils",
				"Ui.Abstractions declares PackageReference Refit",
				"Ui.Abstractions declares FrameworkReference Microsoft.AspNetCore.App",
			],
			violations);
		Assert.Empty(accepted);
	}

	/// <summary>
	/// Control (positive and negative) of the <c>Workflow.Ui</c> rule, with and without requiring every allowed reference.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WorkflowUiRule_ShouldReportAForeignReferenceAndWhenAskedAMissingOne()
	{
		// Arrange
		ProjectReferenceGraph foreign = Graph(Node("Workflow.Ui", "workflow/Ui", "Ui", "Ui.Shell", "Workflow.Api.Client"));
		ProjectReferenceGraph partial = Graph(Node("Workflow.Ui", "workflow/Ui", "Ui", "Workflow.Api.Client"));
		ProjectReferenceGraph complete = Graph(Node("Workflow.Ui", "workflow/Ui", "Ui", "Ui.Abstractions", "Workflow.Api.Client"));

		// Act
		List<string> forForeign = UiLayeringRules.FindWorkflowUiReferenceViolations(foreign, requireAll: false);
		List<string> forForeignWhenComplete = UiLayeringRules.FindWorkflowUiReferenceViolations(foreign, requireAll: true);
		List<string> forPartial = UiLayeringRules.FindWorkflowUiReferenceViolations(partial, requireAll: false);
		List<string> forPartialWhenComplete = UiLayeringRules.FindWorkflowUiReferenceViolations(partial, requireAll: true);
		List<string> forComplete = UiLayeringRules.FindWorkflowUiReferenceViolations(complete, requireAll: true);

		// Assert
		Assert.Equal(["Workflow.Ui -> Ui.Shell"], forForeign);
		Assert.Equal(["Workflow.Ui -> Ui.Shell", "Workflow.Ui lacks Ui.Abstractions"], forForeignWhenComplete);
		Assert.Empty(forPartial);
		Assert.Equal(["Workflow.Ui lacks Ui.Abstractions"], forPartialWhenComplete);
		Assert.Empty(forComplete);
	}

	private static XDocument Load(ProjectReferenceGraph graph, ProjectNode project) =>
		XDocument.Load(Path.Combine(graph.RepositoryRoot, project.RelativePath));

	/// <summary>Verifies the project references of <c>OpsRotaPlus.Ui</c>.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void OpsRotaPlusUi_ShouldReferenceExactlyTheKitTheContractsAndItsApiClient()
	{
		// Act
		List<string> violations = UiLayeringRules.FindOpsRotaPlusUiReferenceViolations(ProjectReferenceGraph.Instance);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Project references of OpsRotaPlus.Ui", violations));
	}

	/// <summary>Control: the rules of the OpsRotaPlus screens report a foreign reference, a shell and the server framework.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void OpsRotaPlusUiRules_ShouldReportAViolatingProject()
	{
		// Arrange
		XDocument plain = XDocument.Parse("<Project Sdk=\"Microsoft.NET.Sdk.Razor\" />");
		XDocument framework = XDocument.Parse("<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup><FrameworkReference Include=\"Microsoft.AspNetCore.App\" /></ItemGroup></Project>");
		ProjectReferenceGraph dirty = Graph(
			Node("OpsRotaPlus.Ui", "opsrotaplus/Ui", "Ui", "Ui.Shell", "OpsRotaPlus.Api"),
			Node("Ui", "foundation/Ui"),
			Node("Ui.Shell", "foundation/Ui/Shell"),
			Node("OpsRotaPlus.Api", "opsrotaplus/Api"));

		// Act
		List<string> references = UiLayeringRules.FindOpsRotaPlusUiReferenceViolations(dirty);
		List<string> reaches = UiLayeringRules.FindShellReaches(dirty);
		List<string> frameworks = UiLayeringRules.FindFrameworkViolations(dirty, project => project.Name == "OpsRotaPlus.Api" ? framework : plain);

		// Assert
		Assert.Equal(
			["OpsRotaPlus.Ui -> Ui.Shell", "OpsRotaPlus.Ui -> OpsRotaPlus.Api", "OpsRotaPlus.Ui lacks Ui.Abstractions", "OpsRotaPlus.Ui lacks OpsRotaPlus.Api.Client"],
			references);
		Assert.Contains("OpsRotaPlus.Ui reaches Ui.Shell", reaches);
		Assert.Contains("OpsRotaPlus.Ui takes Microsoft.AspNetCore.App through OpsRotaPlus.Api: FrameworkReference Microsoft.AspNetCore.App", frameworks);
	}

	private static ProjectNode Node(string name, string folder, params IReadOnlyList<string> references) =>
		new(
			name,
			$"src/{folder}/{name}.csproj",
			ProjectTier.Library,
			null,
			[.. references.Select(static reference => new ProjectEdge(reference, $"/synthetic/{reference}.csproj"))]);

	private static ProjectReferenceGraph Graph(params IReadOnlyList<ProjectNode> nodes) => ProjectReferenceGraph.Create("/synthetic", nodes);
}
