// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class ProductArchitectureRuleTests
{
	/// <summary>
	/// Verifies that <c>Workflow.Abstractions</c>, <c>TextExtract</c>, <c>NetTiller.Protocol.Telnet</c>,
	/// <c>AgentDotNet.Abstractions</c> and <c>AgentDotNet.Annotations</c> declare no PackageReference at all, keeping each
	/// trivially embeddable by any consumer regardless of that consumer's own package graph.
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
		Assert.True(violations.Count == 0, ViolationMessage.Describe("A dependency-free project declaring a PackageReference", violations));
	}

	/// <summary>
	/// Verifies that each OpsRotaPlus notification vendor adapter reaches at most one distinguishing vendor SDK
	/// package. This guards against a project that takes on a second, unrelated vendor integration. A vendor
	/// integrated over generic HTTP/SMTP rather than a dedicated SDK package reaches zero.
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
	/// <c>ServiceNow.DTFx*</c>) do reach their engine through <see cref="SanctionedEngineTarget"/>.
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
	/// Verifies that the OpsRotaPlus API client declares no <c>ProjectReference</c> at all, so a user interface takes it
	/// without the product's other packages.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void OpsRotaPlusApiClient_ShouldDeclareNoProjectReference()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;

		// Act
		ProjectNode? client = graph.Find("OpsRotaPlus.Api.Client");
		List<string> violations = client is null
			? ["OpsRotaPlus.Api.Client: not found in the graph"]
			: [.. client.References.Select(static edge => $"OpsRotaPlus.Api.Client -> {edge.Name}")];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("OpsRotaPlus.Api.Client declaring a ProjectReference", violations));
	}

	/// <summary>
	/// Verifies that the workflow test package declares no <c>PackageReference</c>, so it brings no test framework and no
	/// third-party package into a test project, and references only the engine, its contracts and the in-memory store.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WorkflowTesting_ShouldReferenceOnlyTheEngineItsContractsAndTheInMemoryStore()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		string[] allowed = ["Workflow", "Workflow.Abstractions", "Workflow.Store.InMemory"];

		// Act
		ProjectNode? testing = graph.Find("Workflow.Testing");
		List<string> violations = testing is null
			? ["Workflow.Testing: not found in the graph"]
			: [
				.. ReadPackageReferences(graph, testing).Select(static package => $"Workflow.Testing -> {package} (PackageReference)"),
				.. testing.References.Where(edge => !allowed.Contains(edge.Name, StringComparer.Ordinal)).Select(static edge => $"Workflow.Testing -> {edge.Name} (ProjectReference)"),
			];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Workflow.Testing breaking its package-weight budget", violations));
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
	/// Verifies that every <c>GBWF</c> diagnostic of the workflow analyzer (the rows of its <c>AnalyzerReleases</c> tables) has a row
	/// in the table of <c>docs/guide/workflow/analyzers.md</c>, so a rule cannot ship without saying what to use instead.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WorkflowAnalyzerDiagnostics_ShouldAllHaveARow()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		string analyzerDirectory = Path.Combine(graph.RepositoryRoot, "src", "workflow", "Analyzers");
		string page = Path.Combine(graph.RepositoryRoot, "docs", "guide", "workflow", "analyzers.md");
		string[] documentation = File.Exists(page) ? File.ReadAllLines(page) : [];
		List<string> ruleIds =
		[
			.. Directory.EnumerateFiles(analyzerDirectory, "AnalyzerReleases.*.md", SearchOption.TopDirectoryOnly)
				.SelectMany(File.ReadLines)
				.Where(static line => line.StartsWith("GBWF", StringComparison.Ordinal))
				.Select(static line => line[..line.IndexOf(' ', StringComparison.Ordinal)]),
		];

		// Act
		List<string> undocumented = [.. ruleIds.Where(id => !documentation.Any(line => line.StartsWith($"| {id} |", StringComparison.Ordinal)))];

		// Assert
		Assert.NotEmpty(ruleIds);
		Assert.True(undocumented.Count == 0, ViolationMessage.Describe("GBWF diagnostics without a row in docs/guide/workflow/analyzers.md", undocumented));
	}
}
