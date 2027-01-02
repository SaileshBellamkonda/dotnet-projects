// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// The dependency rules of the Blazor UI projects: those below <c>src/foundation/Ui</c>, <c>Workflow.Ui</c>,
/// <c>Workflow.Ui.Approvals</c> and <c>OpsRotaPlus.Ui</c>.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><description><c>Ui</c>, <c>Ui.Abstractions</c>, <c>Workflow.Ui</c>, <c>Workflow.Ui.Approvals</c> and <c>OpsRotaPlus.Ui</c> never reach <c>Ui.Shell</c> or a project below it, so any shell can host a UI module.</description></item>
/// <item><description><c>Ui.Shell.Server</c> references <c>Ui.Abstractions</c> and nothing else, so another shell can reuse it.</description></item>
/// <item><description>Of the judged projects only <c>Ui.Shell.Server</c> takes the ASP.NET Core shared framework, which a browser build cannot take. The framework comes with a <c>FrameworkReference</c>, with the web SDK or with a package that declares it, in the project itself or in one it reaches. The workflow API projects are not judged: they are server code and keep theirs.</description></item>
/// <item><description><c>Ui.Abstractions</c> declares no project, package or framework reference.</description></item>
/// <item><description><c>Workflow.Ui</c> references no project besides the contracts, the component kit and the API client.</description></item>
/// <item><description><c>OpsRotaPlus.Ui</c> references exactly the contracts, the component kit and its API client.</description></item>
/// <item><description><c>Workflow.Ui.Approvals</c>, the opt-in inbox, references no project besides those three and <c>Workflow.Ui</c>.</description></item>
/// <item><description>Neither <c>Ui</c>, <c>Ui.Abstractions</c> nor <c>Workflow.Ui</c> reaches <c>Workflow.Ui.Approvals</c> or <c>Workflow.Ui.Dashboards</c>: a host has them only when it adds them.</description></item>
/// </list>
/// <para>
/// The rules read project files, so a package that brings the framework is only seen when it is one of
/// <see cref="PackagesWithTheFramework"/>. The browser-safety tests of the UI test projects catch an unlisted one through the
/// runtime configuration of their test host.
/// </para>
/// </remarks>
internal static class UiLayeringRules
{
	/// <summary>The component kit.</summary>
	public const string KIT = "Ui";

	/// <summary>The contracts shared by UI modules and shells.</summary>
	public const string CONTRACTS = "Ui.Abstractions";

	/// <summary>The default shell.</summary>
	public const string SHELL = "Ui.Shell";

	/// <summary>The server half of the shell.</summary>
	public const string SERVER = "Ui.Shell.Server";

	/// <summary>The screens of the workflow product.</summary>
	public const string WORKFLOW_UI = "Workflow.Ui";

	/// <summary>The REST client of the workflow product.</summary>
	public const string API_CLIENT = "Workflow.Api.Client";

	/// <summary>The opt-in approval inbox of the workflow product.</summary>
	public const string APPROVALS_UI = "Workflow.Ui.Approvals";

	/// <summary>The workflow data source of the dashboards.</summary>
	public const string DATA_SOURCE = "Workflow.Ui.Dashboards";

	/// <summary>The name of the dashboard screens.</summary>
	public const string DASHBOARDS_UI = "Dashboards.Ui";

	/// <summary>The name of the server half of the dashboard screens.</summary>
	public const string DASHBOARDS_SERVER = "Dashboards.Ui.Server";

	/// <summary>The screens of the OpsRotaPlus product.</summary>
	public const string OPSROTAPLUS_UI = "OpsRotaPlus.Ui";

	/// <summary>The REST client of the OpsRotaPlus product.</summary>
	public const string OPSROTAPLUS_API_CLIENT = "OpsRotaPlus.Api.Client";

	/// <summary>
	/// Whether <c>Workflow.Ui</c> must reference every one of the three projects that it may reference.
	/// </summary>
	public const bool WORKFLOW_UI_REFERENCES_ARE_COMPLETE = true;

	private const string FOUNDATION_UI_FOLDER = "src/foundation/Ui/";

	private const string ASPNETCORE_FRAMEWORK = "Microsoft.AspNetCore.App";

	private const string WEB_SDK = "Microsoft.NET.Sdk.Web";

	private static readonly ImmutableArray<string> _shellFreeProjects = [KIT, CONTRACTS, WORKFLOW_UI, APPROVALS_UI, DATA_SOURCE, DASHBOARDS_UI, OPSROTAPLUS_UI];

	private static readonly ImmutableArray<string> _opsRotaPlusUiReferences = [KIT, CONTRACTS, OPSROTAPLUS_API_CLIENT];

	private static readonly ImmutableArray<string> _workflowUiReferences = [KIT, CONTRACTS, API_CLIENT];

	private static readonly ImmutableArray<string> _approvalsUiReferences = [KIT, CONTRACTS, WORKFLOW_UI, API_CLIENT];

	private static readonly ImmutableArray<string> _dataSourceReferences = [KIT, CONTRACTS, WORKFLOW_UI, API_CLIENT, "DataSources.Abstractions"];

	private static readonly ImmutableArray<string> _dashboardsUiReferences = [KIT, CONTRACTS, "Dashboards", "Dashboards.Abstractions", "DataSources.Abstractions"];

	private static readonly ImmutableArray<string> _dashboardsServerReferences = [CONTRACTS, "Dashboards", "Dashboards.Abstractions"];

	private static readonly ImmutableArray<string> _inboxFreeProjects = [KIT, CONTRACTS, WORKFLOW_UI];

	/// <summary>
	/// Gets the packages of this repository whose package manifest declares the ASP.NET Core shared framework, so that taking
	/// one of them takes the framework.
	/// </summary>
	public static ImmutableArray<string> PackagesWithTheFramework { get; } =
	[
		"Duende.AccessTokenManagement.OpenIdConnect",
		"LLL.DurableTask.Api",
		"LLL.DurableTask.Ui",
		"Microsoft.AspNetCore.Authentication.JwtBearer",
		"Microsoft.AspNetCore.Authentication.OpenIdConnect",
		"Microsoft.AspNetCore.Components.WebAssembly.Server",
		"Microsoft.AspNetCore.Mvc.Testing",
		"Microsoft.AspNetCore.OpenApi",
		"Microsoft.AspNetCore.TestHost",
		"OpenTelemetry.Instrumentation.AspNetCore",
		"Serilog.AspNetCore",
		"Yarp.ReverseProxy",
	];

	/// <summary>
	/// Finds every way in which the component kit, the contracts, the workflow screens or the approval inbox reach a shell,
	/// directly or through other projects.
	/// </summary>
	/// <param name="graph">The project graph.</param>
	/// <returns>One <c>"A reaches B"</c> line per reach; empty when the rule holds.</returns>
	public static List<string> FindShellReaches(ProjectReferenceGraph graph)
	{
		ArgumentNullException.ThrowIfNull(graph);

		return
		[
			.. _shellFreeProjects
				.Select(graph.Find)
				.OfType<ProjectNode>()
				.SelectMany(project => graph.TransitiveDependenciesOf(project)
					.Where(static dependency => IsShell(dependency.Name))
					.Select(dependency => $"{project.Name} reaches {dependency.Name}")
					.Order(StringComparer.Ordinal)),
		];
	}

	/// <summary>
	/// Finds every project that the server half of the shell references besides the contracts.
	/// </summary>
	/// <param name="graph">The project graph.</param>
	/// <returns>One <c>"A -&gt; B"</c> line per reference; empty when the rule holds.</returns>
	public static List<string> FindServerReferenceViolations(ProjectReferenceGraph graph)
	{
		ArgumentNullException.ThrowIfNull(graph);

		return graph.Find(SERVER) is { } server
			? [.. server.References.Where(static edge => edge.Name != CONTRACTS).Select(static edge => $"{SERVER} -> {edge.Name}")]
			: [];
	}

	/// <summary>
	/// Finds every judged project, other than the server half of the shell, that takes the ASP.NET Core shared framework
	/// itself or through a project that it reaches.
	/// </summary>
	/// <param name="graph">The project graph.</param>
	/// <param name="load">Gets the parsed project file of a project of the graph.</param>
	/// <returns>One line per project and source of the framework; empty when the rule holds.</returns>
	public static List<string> FindFrameworkViolations(ProjectReferenceGraph graph, Func<ProjectNode, XDocument> load)
	{
		ArgumentNullException.ThrowIfNull(graph);
		ArgumentNullException.ThrowIfNull(load);

		return
		[
			.. graph.Projects
				.Where(static project => IsJudged(project) && project.Name != SERVER)
				.SelectMany(project => graph.TransitiveDependenciesOf(project)
					.Prepend(project)
					.OrderBy(static reached => reached.Name, StringComparer.Ordinal)
					.SelectMany(reached => FindFrameworkSources(load(reached))
						.Select(source => $"{project.Name} takes {ASPNETCORE_FRAMEWORK} through {reached.Name}: {source}"))),
		];
	}

	/// <summary>
	/// Finds what in one project file takes the ASP.NET Core shared framework.
	/// </summary>
	/// <param name="projectFile">The parsed project file.</param>
	/// <returns>One entry per source; empty when the file takes nothing that brings the framework.</returns>
	public static List<string> FindFrameworkSources(XDocument projectFile)
	{
		ArgumentNullException.ThrowIfNull(projectFile);

		List<string> sources = [];

		if (string.Equals((string?)projectFile.Root?.Attribute("Sdk"), WEB_SDK, StringComparison.OrdinalIgnoreCase))
		{
			sources.Add($"Sdk {WEB_SDK}");
		}

		sources.AddRange(Includes(projectFile, "FrameworkReference")
			.Where(static include => string.Equals(include, ASPNETCORE_FRAMEWORK, StringComparison.OrdinalIgnoreCase))
			.Select(static include => $"FrameworkReference {include}"));
		sources.AddRange(Includes(projectFile, "PackageReference")
			.Where(static include => PackagesWithTheFramework.Contains(include, StringComparer.OrdinalIgnoreCase))
			.Select(static include => $"PackageReference {include}"));

		return sources;
	}

	/// <summary>
	/// Finds every dependency that the contracts declare.
	/// </summary>
	/// <param name="graph">The project graph.</param>
	/// <param name="load">Gets the parsed project file of a project of the graph.</param>
	/// <returns>One line per project, package or framework reference; empty when the contracts declare none.</returns>
	public static List<string> FindContractDependencies(ProjectReferenceGraph graph, Func<ProjectNode, XDocument> load)
	{
		ArgumentNullException.ThrowIfNull(graph);
		ArgumentNullException.ThrowIfNull(load);

		if (graph.Find(CONTRACTS) is not { } contracts)
		{
			return [];
		}

		XDocument projectFile = load(contracts);

		return
		[
			.. contracts.References.Select(static edge => $"{CONTRACTS} declares ProjectReference {edge.Name}"),
			.. Includes(projectFile, "PackageReference").Select(static include => $"{CONTRACTS} declares PackageReference {include}"),
			.. Includes(projectFile, "FrameworkReference").Select(static include => $"{CONTRACTS} declares FrameworkReference {include}"),
		];
	}

	/// <summary>
	/// Finds every project reference of <c>Workflow.Ui</c> that is not allowed and, when asked, every allowed one that is
	/// missing.
	/// </summary>
	/// <param name="graph">The project graph.</param>
	/// <param name="requireAll">Whether every allowed reference must be declared.</param>
	/// <returns>One line per foreign or missing reference; empty when the rule holds.</returns>
	public static List<string> FindWorkflowUiReferenceViolations(ProjectReferenceGraph graph, bool requireAll)
	{
		ArgumentNullException.ThrowIfNull(graph);

		if (graph.Find(WORKFLOW_UI) is not { } workflowUi)
		{
			return [];
		}

		ImmutableArray<string> declared = [.. workflowUi.References.Select(static edge => edge.Name)];

		return
		[
			.. declared
				.Where(static name => !_workflowUiReferences.Contains(name, StringComparer.Ordinal))
				.Select(static name => $"{WORKFLOW_UI} -> {name}"),
			.. _workflowUiReferences
				.Where(name => requireAll && !declared.Contains(name, StringComparer.Ordinal))
				.Select(static name => $"{WORKFLOW_UI} lacks {name}"),
		];
	}

	/// <summary>
	/// Finds every project reference of <c>Workflow.Ui.Approvals</c> that is not allowed.
	/// </summary>
	/// <param name="graph">The project graph.</param>
	/// <returns>One <c>"A -&gt; B"</c> line per foreign reference; empty when the rule holds.</returns>
	public static List<string> FindApprovalsUiReferenceViolations(ProjectReferenceGraph graph)
	{
		ArgumentNullException.ThrowIfNull(graph);

		return graph.Find(APPROVALS_UI) is { } approvals
			? [.. approvals.References.Where(static edge => !_approvalsUiReferences.Contains(edge.Name, StringComparer.Ordinal)).Select(static edge => $"{APPROVALS_UI} -> {edge.Name}")]
			: [];
	}

	/// <summary>
	/// Finds every way in which the component kit, the contracts or the workflow screens reach the approval inbox or the
	/// workflow data source, directly or through other projects.
	/// </summary>
	/// <param name="graph">The project graph.</param>
	/// <returns>One <c>"A reaches B"</c> line per reach; empty when the rule holds.</returns>
	public static List<string> FindInboxReaches(ProjectReferenceGraph graph)
	{
		ArgumentNullException.ThrowIfNull(graph);

		return
		[
			.. _inboxFreeProjects
				.Select(graph.Find)
				.OfType<ProjectNode>()
				.SelectMany(project => graph.TransitiveDependenciesOf(project)
					.Where(static dependency => dependency.Name is APPROVALS_UI or DATA_SOURCE)
					.Select(dependency => $"{project.Name} reaches {dependency.Name}")
					.Order(StringComparer.Ordinal)),
		];
	}

	/// <summary>
	/// Finds every project reference of <c>Workflow.Ui.Dashboards</c> that is not allowed.
	/// </summary>
	/// <param name="graph">The project graph.</param>
	/// <returns>One <c>"A -&gt; B"</c> line per foreign reference; empty when the rule holds.</returns>
	public static List<string> FindDataSourceReferenceViolations(ProjectReferenceGraph graph)
	{
		ArgumentNullException.ThrowIfNull(graph);

		return graph.Find(DATA_SOURCE) is { } dataSource
			? [.. dataSource.References.Where(static edge => !_dataSourceReferences.Contains(edge.Name, StringComparer.Ordinal)).Select(static edge => $"{DATA_SOURCE} -> {edge.Name}")]
			: [];
	}

	/// <summary>
	/// Finds the references of the dashboard screens to anything but the dashboard engine and its contracts, the data source
	/// contract, the component kit and its contracts.
	/// </summary>
	/// <param name="graph">The project graph.</param>
	/// <returns>One <c>"A -&gt; B"</c> line per foreign reference; empty when the rule holds.</returns>
	public static List<string> FindDashboardsUiReferenceViolations(ProjectReferenceGraph graph)
	{
		ArgumentNullException.ThrowIfNull(graph);

		return graph.Find(DASHBOARDS_UI) is { } dashboards
			? [.. dashboards.References.Where(static edge => !_dashboardsUiReferences.Contains(edge.Name, StringComparer.Ordinal)).Select(static edge => $"{DASHBOARDS_UI} -> {edge.Name}")]
			: [];
	}

	/// <summary>
	/// Finds the references of the dashboard server half to anything but the dashboard engine, its contracts and the
	/// contracts of the component kit.
	/// </summary>
	/// <param name="graph">The project graph.</param>
	/// <returns>One <c>"A -&gt; B"</c> line per foreign reference; empty when the rule holds.</returns>
	public static List<string> FindDashboardsServerReferenceViolations(ProjectReferenceGraph graph)
	{
		ArgumentNullException.ThrowIfNull(graph);

		return graph.Find(DASHBOARDS_SERVER) is { } server
			? [.. server.References.Where(static edge => !_dashboardsServerReferences.Contains(edge.Name, StringComparer.Ordinal)).Select(static edge => $"{DASHBOARDS_SERVER} -> {edge.Name}")]
			: [];
	}

	/// <summary>
	/// Finds every project reference of <c>OpsRotaPlus.Ui</c> that is not allowed and every allowed one that is missing.
	/// </summary>
	/// <param name="graph">The project graph.</param>
	/// <returns>One line per foreign or missing reference; empty when the rule holds.</returns>
	public static List<string> FindOpsRotaPlusUiReferenceViolations(ProjectReferenceGraph graph)
	{
		ArgumentNullException.ThrowIfNull(graph);

		if (graph.Find(OPSROTAPLUS_UI) is not { } screens)
		{
			return [];
		}

		ImmutableArray<string> declared = [.. screens.References.Select(static edge => edge.Name)];

		return
		[
			.. declared
				.Where(static name => !_opsRotaPlusUiReferences.Contains(name, StringComparer.Ordinal))
				.Select(static name => $"{OPSROTAPLUS_UI} -> {name}"),
			.. _opsRotaPlusUiReferences
				.Where(name => !declared.Contains(name, StringComparer.Ordinal))
				.Select(static name => $"{OPSROTAPLUS_UI} lacks {name}"),
		];
	}

	private static bool IsShell(string projectName) =>
		projectName == SHELL || projectName.StartsWith(SHELL + ".", StringComparison.Ordinal);

	private static bool IsJudged(ProjectNode project) =>
		project.Name is WORKFLOW_UI or APPROVALS_UI or DATA_SOURCE or DASHBOARDS_UI or OPSROTAPLUS_UI || project.RelativePath.StartsWith(FOUNDATION_UI_FOLDER, StringComparison.Ordinal);

	private static IEnumerable<string> Includes(XDocument projectFile, string item) =>
		projectFile.Descendants(item).Select(static element => element.Attribute("Include")?.Value.Trim()).OfType<string>();
}
