// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class NetTillerStandaloneRuleTests
{
	/// <summary>
	/// Verifies rule (h): the profiles package references only <c>NetTiller.Core</c> and declares no <c>PackageReference</c>, so it adds nothing to the weight of a consumer that the core does not
	/// already carry. It must reference the core, or the rule would pass on a package that lost its only dependency.
	/// </summary>
	[Fact]
	public void ProfilesPackage_ShouldReferenceOnlyCoreNetTillerAndDeclareNoPackage()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ProjectNode profiles = graph.Find(PROFILES_PROJECT_NAME)!;

		// Act
		List<string> violations =
		[
			.. NetTillerStandaloneRules.FindUnexpectedReferences(profiles, AllowedProfilesReferences),
			.. NetTillerStandaloneRules.FindDeclaredPackageReferences([profiles], NetTillerStandaloneRules.LoadManifests(graph)),
		];

		// Assert
		Assert.Equal(AllowedProfilesReferences.Order(StringComparer.Ordinal), profiles.References.Select(static edge => edge.Name).Order(StringComparer.Ordinal));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("The profiles package references or declares more than the weight budget allows", violations));
	}

	/// <summary>
	/// Verifies that the inventory package references only <c>NetTiller.Core</c> and declares no <c>PackageReference</c>, so it adds nothing to the weight of a consumer that the core does not already carry. It must
	/// reference the core, or the rule would pass on a package that lost its only dependency.
	/// </summary>
	[Fact]
	public void InventoryPackage_ShouldReferenceOnlyCoreNetTillerAndDeclareNoPackage()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ProjectNode? inventory = graph.Find(INVENTORY_PROJECT_NAME);
		Assert.True(inventory is not null, $"{INVENTORY_PROJECT_NAME} does not exist under src/");

		// Act
		List<string> violations =
		[
			.. NetTillerStandaloneRules.FindUnexpectedReferences(inventory, AllowedInventoryReferences),
			.. NetTillerStandaloneRules.FindDeclaredPackageReferences([inventory], NetTillerStandaloneRules.LoadManifests(graph)),
		];

		// Assert
		Assert.Equal(AllowedInventoryReferences.Order(StringComparer.Ordinal), inventory.References.Select(static edge => edge.Name).Order(StringComparer.Ordinal));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("The inventory package references or declares more than the weight budget allows", violations));
	}

	/// <summary>
	/// Verifies that the Nautobot inventory source references only <c>NetTiller.Core</c> and <c>NetTiller.Inventory</c> and declares no <c>PackageReference</c>, so a consumer pays for no client library of the server.
	/// </summary>
	[Fact]
	public void InventoryNautobotPackage_ShouldReferenceOnlyCoreAndInventoryAndDeclareNoPackage()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ProjectNode? nautobot = graph.Find(INVENTORY_NAUTOBOT_PROJECT_NAME);
		Assert.True(nautobot is not null, $"{INVENTORY_NAUTOBOT_PROJECT_NAME} does not exist under src/");

		// Act
		List<string> violations =
		[
			.. NetTillerStandaloneRules.FindUnexpectedReferences(nautobot, AllowedInventoryNautobotReferences),
			.. NetTillerStandaloneRules.FindDeclaredPackageReferences([nautobot], NetTillerStandaloneRules.LoadManifests(graph)),
		];

		// Assert
		Assert.Equal(AllowedInventoryNautobotReferences.Order(StringComparer.Ordinal), nautobot.References.Select(static edge => edge.Name).Order(StringComparer.Ordinal));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("The Nautobot inventory package references or declares more than the weight budget allows", violations));
	}

	/// <summary>
	/// Verifies that the NetBox inventory source references only <c>NetTiller.Core</c> and <c>NetTiller.Inventory</c> and declares no <c>PackageReference</c>, so a consumer pays for no client library of the server.
	/// </summary>
	[Fact]
	public void InventoryNetBoxPackage_ShouldReferenceOnlyCoreAndInventoryAndDeclareNoPackage()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ProjectNode? netBox = graph.Find(INVENTORY_NETBOX_PROJECT_NAME);
		Assert.True(netBox is not null, $"{INVENTORY_NETBOX_PROJECT_NAME} does not exist under src/");

		// Act
		List<string> violations =
		[
			.. NetTillerStandaloneRules.FindUnexpectedReferences(netBox, AllowedInventoryNetBoxReferences),
			.. NetTillerStandaloneRules.FindDeclaredPackageReferences([netBox], NetTillerStandaloneRules.LoadManifests(graph)),
		];

		// Assert
		Assert.Equal(AllowedInventoryNetBoxReferences.Order(StringComparer.Ordinal), netBox.References.Select(static edge => edge.Name).Order(StringComparer.Ordinal));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("The NetBox inventory package references or declares more than the weight budget allows", violations));
	}

	/// <summary>
	/// Verifies that the in-memory lease store package references only <c>NetTiller.Core</c> and declares no <c>PackageReference</c>, so it adds nothing to the weight of a consumer that the core does not already
	/// carry. It must reference the core, or the rule would pass on a package that lost its only dependency.
	/// </summary>
	[Fact]
	public void LeasingInMemoryPackage_ShouldReferenceOnlyCoreNetTillerAndDeclareNoPackage()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ProjectNode leasing = graph.Find(LEASING_IN_MEMORY_PROJECT_NAME)!;

		// Act
		List<string> violations =
		[
			.. NetTillerStandaloneRules.FindUnexpectedReferences(leasing, AllowedLeasingInMemoryReferences),
			.. NetTillerStandaloneRules.FindDeclaredPackageReferences([leasing], NetTillerStandaloneRules.LoadManifests(graph)),
		];

		// Assert
		Assert.Equal(AllowedLeasingInMemoryReferences.Order(StringComparer.Ordinal), leasing.References.Select(static edge => edge.Name).Order(StringComparer.Ordinal));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("The in-memory lease store package references or declares more than the weight budget allows", violations));
	}

	/// <summary>
	/// Verifies that the PostgreSQL lease store package references only <c>NetTiller.Core</c> and the foundation <c>PostgreSQL</c> project, and declares no <c>PackageReference</c>: the database driver reaches it
	/// through that project.
	/// </summary>
	[Fact]
	public void LeasingPostgreSqlPackage_ShouldReferenceOnlyCoreAndPostgreSqlAndDeclareNoPackage()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ProjectNode leasing = graph.Find(LEASING_POSTGRESQL_PROJECT_NAME)!;

		// Act
		List<string> violations =
		[
			.. NetTillerStandaloneRules.FindUnexpectedReferences(leasing, AllowedLeasingPostgreSqlReferences),
			.. NetTillerStandaloneRules.FindDeclaredPackageReferences([leasing], NetTillerStandaloneRules.LoadManifests(graph)),
		];

		// Assert
		Assert.Equal(AllowedLeasingPostgreSqlReferences.Order(StringComparer.Ordinal), leasing.References.Select(static edge => edge.Name).Order(StringComparer.Ordinal));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("The PostgreSQL lease store package references or declares more than the weight budget allows", violations));
	}

	/// <summary>
	/// Verifies that the configuration archive package references only <c>NetTiller.Core</c> and declares no <c>PackageReference</c>, so a consumer can capture and compare configurations without a database, an engine or
	/// another library. It must reference the core, or the rule would pass on a package that lost its only dependency.
	/// </summary>
	[Fact]
	public void ConfigArchivePackage_ShouldReferenceOnlyCoreNetTillerAndDeclareNoPackage()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ProjectNode archive = graph.Find(CONFIG_ARCHIVE_PROJECT_NAME)!;

		// Act
		List<string> violations =
		[
			.. NetTillerStandaloneRules.FindUnexpectedReferences(archive, AllowedConfigArchiveReferences),
			.. NetTillerStandaloneRules.FindDeclaredPackageReferences([archive], NetTillerStandaloneRules.LoadManifests(graph)),
		];

		// Assert
		Assert.Equal(AllowedConfigArchiveReferences.Order(StringComparer.Ordinal), archive.References.Select(static edge => edge.Name).Order(StringComparer.Ordinal));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("The configuration archive package references or declares more than the weight budget allows", violations));
	}

	/// <summary>
	/// Verifies that the PostgreSQL store of the configuration archive references only <c>NetTiller.Core</c>, the archive package and the foundation <c>PostgreSQL</c> project, and declares no
	/// <c>PackageReference</c>: the database driver reaches it through the foundation project.
	/// </summary>
	[Fact]
	public void ConfigArchivePostgreSqlPackage_ShouldReferenceOnlyCoreArchiveAndPostgreSqlAndDeclareNoPackage()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ProjectNode store = graph.Find(CONFIG_ARCHIVE_POSTGRESQL_PROJECT_NAME)!;

		// Act
		List<string> violations =
		[
			.. NetTillerStandaloneRules.FindUnexpectedReferences(store, AllowedConfigArchivePostgreSqlReferences),
			.. NetTillerStandaloneRules.FindDeclaredPackageReferences([store], NetTillerStandaloneRules.LoadManifests(graph)),
		];

		// Assert
		Assert.Equal(AllowedConfigArchivePostgreSqlReferences.Order(StringComparer.Ordinal), store.References.Select(static edge => edge.Name).Order(StringComparer.Ordinal));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("The PostgreSQL store of the configuration archive references or declares more than the weight budget allows", violations));
	}

	/// <summary>
	/// Verifies that the compliance package references only <c>NetTiller.Core</c> and the archive package and declares no <c>PackageReference</c>, so a consumer can check
	/// archived configurations without a database, an engine or a parser library. It must reference both, or the rule would pass on a package that lost a dependency.
	/// </summary>
	[Fact]
	public void CompliancePackage_ShouldReferenceOnlyCoreAndArchiveAndDeclareNoPackage()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ProjectNode compliance = graph.Find(COMPLIANCE_PROJECT_NAME)!;

		// Act
		List<string> violations =
		[
			.. NetTillerStandaloneRules.FindUnexpectedReferences(compliance, AllowedComplianceReferences),
			.. NetTillerStandaloneRules.FindDeclaredPackageReferences([compliance], NetTillerStandaloneRules.LoadManifests(graph)),
		];

		// Assert
		Assert.Equal(AllowedComplianceReferences.Order(StringComparer.Ordinal), compliance.References.Select(static edge => edge.Name).Order(StringComparer.Ordinal));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("The compliance package references or declares more than the weight budget allows", violations));
	}

	/// <summary>
	/// Verifies that the baseline rules package references only the compliance package and declares no <c>PackageReference</c>, so a consumer who takes the rules carries nothing
	/// beyond what checking a configuration needs already. It must reference the compliance package, or the rule would pass on a package that lost its only dependency.
	/// </summary>
	[Fact]
	public void ComplianceBaselinesPackage_ShouldReferenceOnlyComplianceAndDeclareNoPackage()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ProjectNode baselines = graph.Find(COMPLIANCE_BASELINES_PROJECT_NAME)!;

		// Act
		List<string> violations =
		[
			.. NetTillerStandaloneRules.FindUnexpectedReferences(baselines, AllowedComplianceBaselinesReferences),
			.. NetTillerStandaloneRules.FindDeclaredPackageReferences([baselines], NetTillerStandaloneRules.LoadManifests(graph)),
		];

		// Assert
		Assert.Equal(AllowedComplianceBaselinesReferences.Order(StringComparer.Ordinal), baselines.References.Select(static edge => edge.Name).Order(StringComparer.Ordinal));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("The baseline rules package references or declares more than the weight budget allows", violations));
	}

	/// <summary>
	/// Verifies that each workflow layer of the compliance pack references exactly its own list and declares no package.
	/// </summary>
	[Fact]
	public void ComplianceWorkflowLayers_ShouldReferenceExactlyTheirListsAndDeclareNoPackage()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		(string Name, ImmutableArray<string> Allowed)[] layers =
		[
			(COMPLIANCE_WORKFLOW_PROJECT_NAME + ".Abstractions", AllowedComplianceWorkflowAbstractionsReferences),
			(COMPLIANCE_WORKFLOW_PROJECT_NAME, AllowedComplianceWorkflowReferences),
			(COMPLIANCE_WORKFLOW_PROJECT_NAME + ".Steps", AllowedComplianceWorkflowStepsReferences),
		];

		foreach ((string name, ImmutableArray<string> allowed) in layers)
		{
			ProjectNode layer = graph.Find(name)!;

			// Act
			List<string> packages = [.. NetTillerStandaloneRules.FindDeclaredPackageReferences([layer], NetTillerStandaloneRules.LoadManifests(graph))];

			// Assert
			Assert.Equal(allowed.Order(StringComparer.Ordinal), layer.DependencyNames.Order(StringComparer.Ordinal));
			Assert.True(packages.Count == 0, ViolationMessage.Describe("A workflow layer of the compliance pack declares a package", packages));
		}
	}

	/// <summary>
	/// Verifies that each Durable Task layer of the compliance pack references exactly its own list and declares no package.
	/// </summary>
	[Fact]
	public void ComplianceDtfxLayers_ShouldReferenceExactlyTheirListsAndDeclareNoPackage()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		(string Name, ImmutableArray<string> Allowed)[] layers =
		[
			(COMPLIANCE_DTFX_PROJECT_NAME + ".Abstractions", AllowedComplianceDtfxAbstractionsReferences),
			(COMPLIANCE_DTFX_PROJECT_NAME, AllowedComplianceDtfxReferences),
			(COMPLIANCE_DTFX_PROJECT_NAME + ".Activities", AllowedComplianceDtfxActivitiesReferences),
		];

		foreach ((string name, ImmutableArray<string> allowed) in layers)
		{
			ProjectNode layer = graph.Find(name)!;

			// Act
			List<string> packages = [.. NetTillerStandaloneRules.FindDeclaredPackageReferences([layer], NetTillerStandaloneRules.LoadManifests(graph))];

			// Assert
			Assert.Equal(allowed.Order(StringComparer.Ordinal), layer.DependencyNames.Order(StringComparer.Ordinal));
			Assert.True(packages.Count == 0, ViolationMessage.Describe("A Durable Task layer of the compliance pack declares a package", packages));
		}
	}

	/// <summary>
	/// Verifies that the health package references only <c>NetTiller.Core</c> and declares exactly one <c>PackageReference</c>, the abstractions of the health checks, so a consumer that does not add the package does not carry
	/// the health check package. It must reference the core, or the rule would pass on a package that lost its only dependency.
	/// </summary>
	[Fact]
	public void HealthPackage_ShouldReferenceOnlyCoreNetTillerAndDeclareExactlyTheHealthChecksAbstractions()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ProjectNode health = graph.Find(HEALTH_PROJECT_NAME)!;

		// Act
		List<string> unexpected = NetTillerStandaloneRules.FindUnexpectedReferences(health, AllowedHealthReferences);
		List<string> declared = NetTillerStandaloneRules.FindDeclaredPackageReferences([health], NetTillerStandaloneRules.LoadManifests(graph));

		// Assert
		Assert.Equal(AllowedHealthReferences.Order(StringComparer.Ordinal), health.References.Select(static edge => edge.Name).Order(StringComparer.Ordinal));
		Assert.True(unexpected.Count == 0, ViolationMessage.Describe("The health package references more than the weight budget allows", unexpected));
		Assert.Equal([$"{HEALTH_PROJECT_NAME} declares package {HEALTH_CHECKS_PACKAGE}"], declared);
	}

	/// <summary>
	/// Verifies that the resilience package references only <c>NetTiller.Core</c> and declares no <c>PackageReference</c>, so it adds nothing to the weight of a consumer that the core does not already carry (the source generator
	/// of its log message ships with the logging abstractions that the core brings). It must reference the core, or the rule would pass on a package that lost its only dependency.
	/// </summary>
	[Fact]
	public void ResiliencePackage_ShouldReferenceOnlyCoreNetTillerAndDeclareNoPackage()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ProjectNode resilience = graph.Find(RESILIENCE_PROJECT_NAME)!;

		// Act
		List<string> violations =
		[
			.. NetTillerStandaloneRules.FindUnexpectedReferences(resilience, AllowedResilienceReferences),
			.. NetTillerStandaloneRules.FindDeclaredPackageReferences([resilience], NetTillerStandaloneRules.LoadManifests(graph)),
		];

		// Assert
		Assert.Equal(AllowedResilienceReferences.Order(StringComparer.Ordinal), resilience.References.Select(static edge => edge.Name).Order(StringComparer.Ordinal));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("The resilience package references or declares more than the weight budget allows", violations));
	}

	/// <summary>
	/// Verifies that the test-support package references only <c>NetTiller.Core</c>, declares exactly one <c>PackageReference</c>, the abstractions of dependency injection, and no framework reference, so a test project that adds it carries no test framework,
	/// protocol package or wire library. It must reference the core, or the rule would pass on a package that lost its only project dependency.
	/// </summary>
	[Fact]
	public void TestingPackage_ShouldReferenceOnlyCoreNetTillerAndDeclareExactlyTheDependencyInjectionAbstractions()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ProjectNode testing = graph.Find(TESTING_PROJECT_NAME)!;
		ProjectManifest manifest = NetTillerStandaloneRules.LoadManifest(Path.Combine(graph.RepositoryRoot, testing.RelativePath));

		// Act
		List<string> unexpected = NetTillerStandaloneRules.FindUnexpectedReferences(testing, AllowedTestingReferences);

		// Assert
		Assert.Equal(AllowedTestingReferences.Order(StringComparer.Ordinal), testing.References.Select(static edge => edge.Name).Order(StringComparer.Ordinal));
		Assert.True(unexpected.Count == 0, ViolationMessage.Describe("The test-support package references more than the weight budget allows", unexpected));
		Assert.Equal([DEPENDENCY_INJECTION_PACKAGE], manifest.PackageReferences);
		Assert.Empty(manifest.FrameworkReferences);
	}

	/// <summary>
	/// Verifies that the RESTCONF protocol package references only <c>NetTiller.Core</c>, declares no <c>PackageReference</c>, so it sits on the framework and the core alone, and does not withdraw the AOT claim that the root build
	/// file gives every project, so the trim and AOT analyzers run over it. It must reference the core, or the rule would pass on a package that lost its only dependency.
	/// </summary>
	[Fact]
	public void RestConfProtocolPackage_ShouldReferenceOnlyCoreNetTillerDeclareNoPackageAndKeepTheAotClaim()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ProjectNode? restConf = graph.Find(RESTCONF_PROTOCOL_NAME);
		Assert.True(restConf is not null, $"{RESTCONF_PROTOCOL_NAME} does not exist under src/");

		// Act
		List<string> violations =
		[
			.. NetTillerStandaloneRules.FindUnexpectedReferences(restConf, AllowedProtocolReferences),
			.. NetTillerStandaloneRules.FindDeclaredPackageReferences([restConf], NetTillerStandaloneRules.LoadManifests(graph)),
			.. FindWithdrawnAotClaim(restConf.Name, XDocument.Load(Path.Combine(graph.RepositoryRoot, restConf.RelativePath))),
		];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("The RESTCONF package references or declares more than the weight budget allows", violations));
	}

	/// <summary>
	/// Negative control for the RESTCONF budget: a second project, a missing core, a package and a project file that withdraws the AOT claim are each flagged, and the exact set with no package that keeps the claim is not.
	/// </summary>
	[Fact]
	public void RestConfBudgetRule_ShouldFlagAnExtraAMissingReferenceAnyPackageAndAWithdrawnAotClaim()
	{
		// Arrange
		ProjectNode extra = Node(RESTCONF_PROTOCOL_NAME, "NetTiller.Core", SSH_PROTOCOL_NAME);
		ProjectNode missing = Node(RESTCONF_PROTOCOL_NAME);
		ProjectNode exact = Node(RESTCONF_PROTOCOL_NAME, "NetTiller.Core");
		Dictionary<string, ProjectManifest> withPackage = new() { [RESTCONF_PROTOCOL_NAME] = Packages("Microsoft.Extensions.Http") };
		XDocument withdrawn = XDocument.Parse("<Project><PropertyGroup><IsAotCompatible>false</IsAotCompatible></PropertyGroup></Project>");
		XDocument stated = XDocument.Parse("<Project><PropertyGroup><IsAotCompatible>true</IsAotCompatible></PropertyGroup></Project>");
		XDocument silent = XDocument.Parse("<Project />");

		// Act
		List<string> forExtra = NetTillerStandaloneRules.FindUnexpectedReferences(extra, AllowedProtocolReferences);
		List<string> forMissing = NetTillerStandaloneRules.FindUnexpectedReferences(missing, AllowedProtocolReferences);
		List<string> forExact = NetTillerStandaloneRules.FindUnexpectedReferences(exact, AllowedProtocolReferences);
		List<string> forPackage = NetTillerStandaloneRules.FindDeclaredPackageReferences([exact], withPackage);
		List<string> forNoPackage = NetTillerStandaloneRules.FindDeclaredPackageReferences([exact], new Dictionary<string, ProjectManifest>());

		// Assert
		Assert.Equal([$"{RESTCONF_PROTOCOL_NAME} references {SSH_PROTOCOL_NAME}"], forExtra);
		Assert.Equal([$"{RESTCONF_PROTOCOL_NAME} does not reference NetTiller.Core"], forMissing);
		Assert.Empty(forExact);
		Assert.Equal([$"{RESTCONF_PROTOCOL_NAME} declares package Microsoft.Extensions.Http"], forPackage);
		Assert.Empty(forNoPackage);
		Assert.Equal([$"{RESTCONF_PROTOCOL_NAME} sets IsAotCompatible to 'false'"], FindWithdrawnAotClaim(RESTCONF_PROTOCOL_NAME, withdrawn));
		Assert.Empty(FindWithdrawnAotClaim(RESTCONF_PROTOCOL_NAME, stated));
		Assert.Empty(FindWithdrawnAotClaim(RESTCONF_PROTOCOL_NAME, silent));
	}

	/// <summary>
	/// Verifies that the NETCONF protocol package references only <c>NetTiller.Core</c>, declares no <c>PackageReference</c> and does not withdraw the AOT claim that the root build file gives every project, so the trim and AOT
	/// analyzers run over it. It must reference the core, or the rule would pass on a package that lost its only dependency.
	/// </summary>
	[Fact]
	public void NetConfProtocolPackage_ShouldReferenceOnlyCoreNetTillerDeclareNoPackageAndKeepTheAotClaim()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ProjectNode? netConf = graph.Find(NETCONF_PROTOCOL_NAME);
		Assert.True(netConf is not null, $"{NETCONF_PROTOCOL_NAME} does not exist under src/");

		// Act
		List<string> violations =
		[
			.. NetTillerStandaloneRules.FindUnexpectedReferences(netConf, AllowedProtocolReferences),
			.. NetTillerStandaloneRules.FindDeclaredPackageReferences([netConf], NetTillerStandaloneRules.LoadManifests(graph)),
			.. FindWithdrawnAotClaim(netConf.Name, XDocument.Load(Path.Combine(graph.RepositoryRoot, netConf.RelativePath))),
		];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("The NETCONF package references or declares more than the weight budget allows", violations));
	}

	/// <summary>
	/// Negative control for the NETCONF budget: a reference to the SSH protocol package, a missing core, a package and a project file that withdraws the AOT claim are each flagged, and the exact set with no package that keeps
	/// the claim is not. NETCONF over SSH would reach the SSH package through the channel contracts of the core, never through a project reference.
	/// </summary>
	[Fact]
	public void NetConfBudgetRule_ShouldFlagTheSshPackageAMissingCoreAnyPackageAndAWithdrawnAotClaim()
	{
		// Arrange
		ProjectNode extra = Node(NETCONF_PROTOCOL_NAME, "NetTiller.Core", SSH_PROTOCOL_NAME);
		ProjectNode missing = Node(NETCONF_PROTOCOL_NAME);
		ProjectNode exact = Node(NETCONF_PROTOCOL_NAME, "NetTiller.Core");
		Dictionary<string, ProjectManifest> withPackage = new() { [NETCONF_PROTOCOL_NAME] = Packages("Microsoft.Extensions.Http") };
		XDocument withdrawn = XDocument.Parse("<Project><PropertyGroup><IsAotCompatible>false</IsAotCompatible></PropertyGroup></Project>");
		XDocument stated = XDocument.Parse("<Project><PropertyGroup><IsAotCompatible>true</IsAotCompatible></PropertyGroup></Project>");

		// Act
		List<string> forExtra = NetTillerStandaloneRules.FindUnexpectedReferences(extra, AllowedProtocolReferences);
		List<string> forMissing = NetTillerStandaloneRules.FindUnexpectedReferences(missing, AllowedProtocolReferences);
		List<string> forExact = NetTillerStandaloneRules.FindUnexpectedReferences(exact, AllowedProtocolReferences);
		List<string> forPackage = NetTillerStandaloneRules.FindDeclaredPackageReferences([exact], withPackage);
		List<string> forNoPackage = NetTillerStandaloneRules.FindDeclaredPackageReferences([exact], new Dictionary<string, ProjectManifest>());

		// Assert
		Assert.Equal([$"{NETCONF_PROTOCOL_NAME} references {SSH_PROTOCOL_NAME}"], forExtra);
		Assert.Equal([$"{NETCONF_PROTOCOL_NAME} does not reference NetTiller.Core"], forMissing);
		Assert.Empty(forExact);
		Assert.Equal([$"{NETCONF_PROTOCOL_NAME} declares package Microsoft.Extensions.Http"], forPackage);
		Assert.Empty(forNoPackage);
		Assert.Equal([$"{NETCONF_PROTOCOL_NAME} sets IsAotCompatible to 'false'"], FindWithdrawnAotClaim(NETCONF_PROTOCOL_NAME, withdrawn));
		Assert.Empty(FindWithdrawnAotClaim(NETCONF_PROTOCOL_NAME, stated));
	}

	private static IEnumerable<string> FindWithdrawnAotClaim(string projectName, XDocument project) =>
		project.Descendants("IsAotCompatible")
			.Where(static element => !string.Equals(element.Value.Trim(), "true", StringComparison.OrdinalIgnoreCase))
			.Select(element => $"{projectName} sets IsAotCompatible to '{element.Value.Trim()}'");

	/// <summary>
	/// Verifies that the gNMI package references only <c>NetTiller.Core</c>, declares exactly the gRPC channel, the protobuf runtime and the protobuf compiler, keeps the compiler private, declares no framework reference and sets
	/// <c>IsAotCompatible</c> to <c>false</c> in its project file, so it claims no AOT compatibility although the root build file gives every project the claim.
	/// </summary>
	[Fact]
	public void GnmiProtocolPackage_ShouldReferenceOnlyCoreNetTillerAndDeclareExactlyTheGrpcAndProtobufPackages()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ProjectNode? gnmi = graph.Find(GNMI_PROTOCOL_NAME);
		Assert.True(gnmi is not null, $"{GNMI_PROTOCOL_NAME} does not exist under src/");
		string projectFile = Path.Combine(graph.RepositoryRoot, gnmi.RelativePath);

		// Act
		List<string> violations = FindGnmiBudgetViolations(gnmi, NetTillerStandaloneRules.LoadManifest(projectFile), XDocument.Load(projectFile));

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("The gNMI package references or declares other than the weight budget says", violations));
	}

	/// <summary>
	/// Positive and negative control for the gNMI budget: the exact set passes with <c>PrivateAssets</c> as an element or as an attribute, and another project, a missing core, a fourth package, a missing package, a public
	/// compiler, a framework reference and a project file that leaves <c>IsAotCompatible</c> unset or sets it to <c>true</c> are each flagged.
	/// </summary>
	[Fact]
	public void GnmiBudgetRule_ShouldFlagEveryDepartureFromTheBudget()
	{
		// Arrange
		const string RUNTIME = """<PackageReference Include="Google.Protobuf" /><PackageReference Include="Grpc.Net.Client" />""";
		const string TOOLS = """<PackageReference Include="Grpc.Tools"><PrivateAssets>all</PrivateAssets></PackageReference>""";
		ProjectNode exact = Node(GNMI_PROTOCOL_NAME, "NetTiller.Core");
		ProjectNode extra = Node(GNMI_PROTOCOL_NAME, "NetTiller.Core", SSH_PROTOCOL_NAME);
		ProjectNode missing = Node(GNMI_PROTOCOL_NAME);
		List<string> Judge(ProjectNode project, string items, string properties = "<IsAotCompatible>false</IsAotCompatible>")
		{
			XDocument document = XDocument.Parse($"<Project><PropertyGroup>{properties}</PropertyGroup><ItemGroup>{items}</ItemGroup></Project>");
			return FindGnmiBudgetViolations(project, NetTillerStandaloneRules.ParseManifest(document), document);
		}

		// Act
		List<string> forElement = Judge(exact, RUNTIME + TOOLS);
		List<string> forAttribute = Judge(exact, RUNTIME + """<PackageReference Include="Grpc.Tools" PrivateAssets="all" />""");
		List<string> forExtra = Judge(extra, RUNTIME + TOOLS);
		List<string> forMissing = Judge(missing, RUNTIME + TOOLS);
		List<string> forFourth = Judge(exact, RUNTIME + TOOLS + """<PackageReference Include="Grpc.Core.Api" />""");
		List<string> forFewer = Judge(exact, TOOLS);
		List<string> forPublicTools = Judge(exact, RUNTIME + """<PackageReference Include="Grpc.Tools" />""");
		List<string> forFramework = Judge(exact, RUNTIME + TOOLS + """<FrameworkReference Include="Microsoft.AspNetCore.App" />""");
		List<string> forClaim = Judge(exact, RUNTIME + TOOLS, "<IsAotCompatible>true</IsAotCompatible>");
		List<string> forSilent = Judge(exact, RUNTIME + TOOLS, string.Empty);

		// Assert
		Assert.Empty(forElement);
		Assert.Empty(forAttribute);
		Assert.Equal([$"{GNMI_PROTOCOL_NAME} references {SSH_PROTOCOL_NAME}"], forExtra);
		Assert.Equal([$"{GNMI_PROTOCOL_NAME} does not reference NetTiller.Core"], forMissing);
		Assert.Equal([$"{GNMI_PROTOCOL_NAME} declares package Grpc.Core.Api"], forFourth);
		Assert.Equal([$"{GNMI_PROTOCOL_NAME} does not declare package Google.Protobuf", $"{GNMI_PROTOCOL_NAME} does not declare package Grpc.Net.Client"], forFewer);
		Assert.Equal([$"{GNMI_PROTOCOL_NAME} does not keep Grpc.Tools private with PrivateAssets=all"], forPublicTools);
		Assert.Equal([$"{GNMI_PROTOCOL_NAME} declares FrameworkReference Microsoft.AspNetCore.App"], forFramework);
		Assert.Equal([$"{GNMI_PROTOCOL_NAME} sets IsAotCompatible to 'true'"], forClaim);
		Assert.Equal([$"{GNMI_PROTOCOL_NAME} does not set IsAotCompatible to false"], forSilent);
	}

	private static List<string> FindGnmiBudgetViolations(ProjectNode project, ProjectManifest manifest, XDocument document)
	{
		bool toolsArePublic = manifest.PackageReferences.Contains("Grpc.Tools", StringComparer.Ordinal)
			&& !document.Descendants("PackageReference")
				.Where(static element => element.Attribute("Include")?.Value == "Grpc.Tools")
				.Any(static element => (element.Attribute("PrivateAssets")?.Value ?? element.Element("PrivateAssets")?.Value) == "all");

		XElement[] claims = [.. document.Descendants("IsAotCompatible")];

		return
		[
			.. NetTillerStandaloneRules.FindUnexpectedReferences(project, AllowedProtocolReferences),
			.. AllowedGnmiPackages.Except(manifest.PackageReferences, StringComparer.Ordinal).Select(package => $"{project.Name} does not declare package {package}"),
			.. manifest.PackageReferences.Except(AllowedGnmiPackages, StringComparer.Ordinal).Select(package => $"{project.Name} declares package {package}"),
			.. toolsArePublic ? [$"{project.Name} does not keep Grpc.Tools private with PrivateAssets=all"] : Array.Empty<string>(),
			.. manifest.FrameworkReferences.Select(framework => $"{project.Name} declares FrameworkReference {framework}"),
			.. claims.Length == 0 ? [$"{project.Name} does not set IsAotCompatible to false"] : Array.Empty<string>(),
			.. claims
				.Where(static element => !string.Equals(element.Value.Trim(), "false", StringComparison.OrdinalIgnoreCase))
				.Select(element => $"{project.Name} sets IsAotCompatible to '{element.Value.Trim()}'"),
		];
	}

	/// <summary>
	/// Verifies that the SNMP package references only <c>NetTiller.Core</c>, declares no <c>PackageReference</c>, so its codec and its cryptography sit on the framework and the core alone, and does not withdraw the AOT claim that the
	/// root build file gives every project.
	/// </summary>
	[Fact]
	public void SnmpProtocolPackage_ShouldReferenceOnlyCoreNetTillerDeclareNoPackageAndKeepTheAotClaim()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ProjectNode? snmp = graph.Find(SNMP_PROTOCOL_NAME);
		Assert.True(snmp is not null, $"{SNMP_PROTOCOL_NAME} does not exist under src/");

		// Act
		List<string> violations =
		[
			.. NetTillerStandaloneRules.FindUnexpectedReferences(snmp, AllowedProtocolReferences),
			.. NetTillerStandaloneRules.FindDeclaredPackageReferences([snmp], NetTillerStandaloneRules.LoadManifests(graph)),
			.. FindWithdrawnAotClaim(snmp.Name, XDocument.Load(Path.Combine(graph.RepositoryRoot, snmp.RelativePath))),
		];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("The SNMP package references or declares more than the weight budget allows", violations));
	}

	/// <summary>
	/// Positive and negative control for the SNMP budget: a second project, a missing core, a package and a project file that withdraws the AOT claim are each flagged, and the exact set with no package that keeps the claim is not.
	/// </summary>
	[Fact]
	public void SnmpBudgetRule_ShouldFlagAnExtraAMissingReferenceAnyPackageAndAWithdrawnAotClaim()
	{
		// Arrange
		ProjectNode extra = Node(SNMP_PROTOCOL_NAME, "NetTiller.Core", SSH_PROTOCOL_NAME);
		ProjectNode missing = Node(SNMP_PROTOCOL_NAME);
		ProjectNode exact = Node(SNMP_PROTOCOL_NAME, "NetTiller.Core");
		Dictionary<string, ProjectManifest> withPackage = new() { [SNMP_PROTOCOL_NAME] = Packages("GoldBull.Cryptography") };
		XDocument withdrawn = XDocument.Parse("<Project><PropertyGroup><IsAotCompatible>false</IsAotCompatible></PropertyGroup></Project>");
		XDocument stated = XDocument.Parse("<Project><PropertyGroup><IsAotCompatible>true</IsAotCompatible></PropertyGroup></Project>");
		XDocument silent = XDocument.Parse("<Project />");

		// Act
		List<string> forExtra = NetTillerStandaloneRules.FindUnexpectedReferences(extra, AllowedProtocolReferences);
		List<string> forMissing = NetTillerStandaloneRules.FindUnexpectedReferences(missing, AllowedProtocolReferences);
		List<string> forExact = NetTillerStandaloneRules.FindUnexpectedReferences(exact, AllowedProtocolReferences);
		List<string> forPackage = NetTillerStandaloneRules.FindDeclaredPackageReferences([exact], withPackage);
		List<string> forNoPackage = NetTillerStandaloneRules.FindDeclaredPackageReferences([exact], new Dictionary<string, ProjectManifest>());

		// Assert
		Assert.Equal([$"{SNMP_PROTOCOL_NAME} references {SSH_PROTOCOL_NAME}"], forExtra);
		Assert.Equal([$"{SNMP_PROTOCOL_NAME} does not reference NetTiller.Core"], forMissing);
		Assert.Empty(forExact);
		Assert.Equal([$"{SNMP_PROTOCOL_NAME} declares package GoldBull.Cryptography"], forPackage);
		Assert.Empty(forNoPackage);
		Assert.Equal([$"{SNMP_PROTOCOL_NAME} sets IsAotCompatible to 'false'"], FindWithdrawnAotClaim(SNMP_PROTOCOL_NAME, withdrawn));
		Assert.Empty(FindWithdrawnAotClaim(SNMP_PROTOCOL_NAME, stated));
		Assert.Empty(FindWithdrawnAotClaim(SNMP_PROTOCOL_NAME, silent));
	}

	/// <summary>
	/// Verifies that every governance package references only <c>NetTiller.Core</c>, so none reaches another governance package, and declares no <c>PackageReference</c>, so it adds nothing to the weight of a consumer that the core does not
	/// already carry. The packages are found by name and must be exactly the ones written out, so a package that is added or renamed without this rule being told is a finding, and each must reference the core, or the rule would pass on a
	/// package that lost its only dependency.
	/// </summary>
	[Fact]
	public void GovernancePackages_ShouldReferenceOnlyCoreNetTillerAndDeclareNoPackage()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ProjectNode[] governance = [.. graph.Projects.Where(static project => NetTillerStandaloneRules.IsNetTillerProject(project.Name) && project.Name.StartsWith("NetTiller.Governance.", StringComparison.Ordinal))];

		// Act
		List<string> violations =
		[
			.. governance.SelectMany(static project => NetTillerStandaloneRules.FindUnexpectedReferences(project, AllowedGovernanceReferences)),
			.. NetTillerStandaloneRules.FindDeclaredPackageReferences(governance, NetTillerStandaloneRules.LoadManifests(graph)),
		];

		// Assert
		Assert.Equal(GovernanceProjectNames, governance.Select(static project => project.Name).Order(StringComparer.Ordinal));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("A governance package references or declares more than the weight budget allows", violations));
	}

	/// <summary>
	/// Negative control for the governance rule: a governance package that references another governance package or any other project, lacks the core, or declares a package is flagged, and the exact set with no package is not.
	/// </summary>
	[Fact]
	public void GovernanceBudgetRule_ShouldFlagAnotherGovernancePackageAnExtraAMissingReferenceAndAnyPackage()
	{
		// Arrange
		ProjectNode anotherGovernance = Node(POLICY_ENGINE_PROJECT_NAME, "NetTiller.Core", "NetTiller.Governance.Approval");
		ProjectNode approvalReferencingAnotherGovernance = Node(APPROVAL_PROJECT_NAME, "NetTiller.Core", DENY_LISTS_PROJECT_NAME);
		ProjectNode auditChainReferencingAnotherGovernance = Node(AUDIT_CHAIN_PROJECT_NAME, "NetTiller.Core", APPROVAL_PROJECT_NAME);
		ProjectNode denyListsReferencingAnotherGovernance = Node(DENY_LISTS_PROJECT_NAME, "NetTiller.Core", POLICY_ENGINE_PROJECT_NAME);
		ProjectNode extra = Node(POLICY_ENGINE_PROJECT_NAME, "NetTiller.Core", "NetTiller.Resilience");
		ProjectNode missing = Node(POLICY_ENGINE_PROJECT_NAME);
		ProjectNode exact = Node(POLICY_ENGINE_PROJECT_NAME, "NetTiller.Core");
		Dictionary<string, ProjectManifest> withPackage = new() { [POLICY_ENGINE_PROJECT_NAME] = Packages("Microsoft.Extensions.Options") };

		// Act
		List<string> forAnotherGovernance = NetTillerStandaloneRules.FindUnexpectedReferences(anotherGovernance, AllowedGovernanceReferences);
		List<string> forApproval = NetTillerStandaloneRules.FindUnexpectedReferences(approvalReferencingAnotherGovernance, AllowedGovernanceReferences);
		List<string> forAuditChain = NetTillerStandaloneRules.FindUnexpectedReferences(auditChainReferencingAnotherGovernance, AllowedGovernanceReferences);
		List<string> forDenyLists = NetTillerStandaloneRules.FindUnexpectedReferences(denyListsReferencingAnotherGovernance, AllowedGovernanceReferences);
		List<string> forExtra = NetTillerStandaloneRules.FindUnexpectedReferences(extra, AllowedGovernanceReferences);
		List<string> forMissing = NetTillerStandaloneRules.FindUnexpectedReferences(missing, AllowedGovernanceReferences);
		List<string> forExact = NetTillerStandaloneRules.FindUnexpectedReferences(exact, AllowedGovernanceReferences);
		List<string> forPackage = NetTillerStandaloneRules.FindDeclaredPackageReferences([exact], withPackage);
		List<string> forNoPackage = NetTillerStandaloneRules.FindDeclaredPackageReferences([exact], new Dictionary<string, ProjectManifest>());

		// Assert
		Assert.Equal(["NetTiller.Governance.PolicyEngine references NetTiller.Governance.Approval"], forAnotherGovernance);
		Assert.Equal(["NetTiller.Governance.Approval references NetTiller.Governance.DenyLists"], forApproval);
		Assert.Equal(["NetTiller.Governance.AuditChain references NetTiller.Governance.Approval"], forAuditChain);
		Assert.Equal(["NetTiller.Governance.DenyLists references NetTiller.Governance.PolicyEngine"], forDenyLists);
		Assert.Equal(["NetTiller.Governance.PolicyEngine references NetTiller.Resilience"], forExtra);
		Assert.Equal(["NetTiller.Governance.PolicyEngine does not reference NetTiller.Core"], forMissing);
		Assert.Empty(forExact);
		Assert.Equal(["NetTiller.Governance.PolicyEngine declares package Microsoft.Extensions.Options"], forPackage);
		Assert.Empty(forNoPackage);
	}

	/// <summary>
	/// Verifies rule (i): the bodies of the workflow and Durable Task layers, found by name, reach neither <c>NetTiller.Core</c>, nor <c>NetTiller.Profiles</c>, nor the core of a pack, nor a step or activity layer, directly,
	/// through any chain of projects or through a shared build file. The four bodies of the built-in layers must be found, or the rule would pass on an empty set; bodies of a pack, a protocol pack included, are found too.
	/// </summary>
	[Fact]
	public void WorkflowAndDtfxBodies_ShouldReachNeitherTheCoreNorAnyPackNorAStepOrActivityLayer()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ProjectNode[] bodies = [.. graph.Projects.Where(static project => NetTillerStandaloneRules.IsBodyProject(project.Name))];
		CentralReferences central = NetTillerStandaloneRules.LoadCentralReferences(graph.RepositoryRoot, bodies.Select(project => Path.Combine(graph.RepositoryRoot, project.RelativePath)));

		// Act
		List<string> violations = NetTillerStandaloneRules.FindBodyReaches(graph, central);

		// Assert
		Assert.All(BodyProjectNames, name => Assert.Contains(name, bodies.Select(static project => project.Name)));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Workflow or Durable Task bodies reaching the core, the profiles package, a pack or a step or activity layer", violations));
	}

	/// <summary>
	/// Negative control for rule (h): a profiles package that references a second project, lacks the core, or declares a package is flagged, and the exact set with no package is not.
	/// </summary>
	[Fact]
	public void ProfilesBudgetRule_ShouldFlagAnExtraAMissingReferenceAndAnyPackage()
	{
		// Arrange
		ProjectNode extra = Node(PROFILES_PROJECT_NAME, "NetTiller.Core", "NetTiller.Protocol.Ssh");
		ProjectNode missing = Node(PROFILES_PROJECT_NAME);
		ProjectNode exact = Node(PROFILES_PROJECT_NAME, "NetTiller.Core");
		Dictionary<string, ProjectManifest> withPackage = new() { [PROFILES_PROJECT_NAME] = Packages("Microsoft.Extensions.DependencyInjection.Abstractions") };

		// Act
		List<string> forExtra = NetTillerStandaloneRules.FindUnexpectedReferences(extra, AllowedProfilesReferences);
		List<string> forMissing = NetTillerStandaloneRules.FindUnexpectedReferences(missing, AllowedProfilesReferences);
		List<string> forExact = NetTillerStandaloneRules.FindUnexpectedReferences(exact, AllowedProfilesReferences);
		List<string> forPackage = NetTillerStandaloneRules.FindDeclaredPackageReferences([exact], withPackage);
		List<string> forNoPackage = NetTillerStandaloneRules.FindDeclaredPackageReferences([exact], new Dictionary<string, ProjectManifest>());

		// Assert
		Assert.Equal([$"{PROFILES_PROJECT_NAME} references NetTiller.Protocol.Ssh"], forExtra);
		Assert.Equal([$"{PROFILES_PROJECT_NAME} does not reference NetTiller.Core"], forMissing);
		Assert.Empty(forExact);
		Assert.Equal([$"{PROFILES_PROJECT_NAME} declares package Microsoft.Extensions.DependencyInjection.Abstractions"], forPackage);
		Assert.Empty(forNoPackage);
		Assert.True(NetTillerStandaloneRules.IsNetTillerProject(PROFILES_PROJECT_NAME));
	}
}
