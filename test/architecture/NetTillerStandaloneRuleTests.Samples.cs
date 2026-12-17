// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class NetTillerStandaloneRuleTests
{
	/// <summary>
	/// Verifies rule (j), first half: the sample third-party plugin references exactly <c>NetTiller.Core</c>, <c>NetTiller.Profiles</c> and <c>NetTiller.Templates.TextExtract</c> and declares no <c>PackageReference</c>, so
	/// everything it builds on is the public surface of the product, the same surface a plugin written outside this repository has. It must reference all three, or the rule would pass on a sample that stopped using a seam.
	/// </summary>
	[Fact]
	public void SampleProject_ShouldReferenceOnlyTheCoreTheProfilesAndTheTemplatePackageAndDeclareNoPackage()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;
		ProjectNode sample = NetTillerStandaloneRules.LoadProjectNode(repositoryRoot, SAMPLE_PROJECT_PATH);
		Dictionary<string, ProjectManifest> manifests = new() { [sample.Name] = NetTillerStandaloneRules.LoadManifest(Path.Combine(repositoryRoot, SAMPLE_PROJECT_PATH)) };

		// Act
		List<string> violations =
		[
			.. NetTillerStandaloneRules.FindUnexpectedReferences(sample, AllowedSampleReferences),
			.. NetTillerStandaloneRules.FindDeclaredPackageReferences([sample], manifests),
		];

		// Assert
		Assert.Equal(SAMPLE_NAME, sample.Name);
		Assert.Equal(AllowedSampleReferences.Order(StringComparer.Ordinal), sample.References.Select(static edge => edge.Name).Order(StringComparer.Ordinal));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("The sample plugin references or declares more than the weight budget allows", violations));
	}

	/// <summary>
	/// Verifies rule (j), second half: the closure of the sample plugin holds <c>NetTiller.Core</c>, <c>NetTiller.Profiles</c> and <c>NetTiller.Templates.TextExtract</c> as the only NetTiller projects (no protocol plugin), no
	/// workflow or DTFx project and no workflow-engine or Durable Task package, declared or centrally injected, so a plugin built the way the sample is built weighs what those three weigh.
	/// </summary>
	[Fact]
	public void SampleProject_ShouldReachNoNetTillerProjectButTheThreeItReferencesAndNotDurableTaskDomainOrInfrastructure()
	{
		// Arrange
		SampleClosure closure = LoadSampleClosure(SAMPLE_PROJECT_PATH);

		// Act
		HashSet<string> reached = NamesOf(NetTillerStandaloneRules.ClosureOf(closure.Graph, closure.Root, closure.Central));
		List<string> violations =
		[
			.. NetTillerStandaloneRules.FindForbiddenProjectReferences(closure.Graph, [closure.Root], closure.Central),
			.. NetTillerStandaloneRules.FindForbiddenPackageReferences(closure.Graph, [closure.Root], closure.Central, closure.Manifests),
		];

		// Assert
		Assert.Equal(
			AllowedSampleReferences.Order(StringComparer.Ordinal),
			reached.Where(static name => NetTillerStandaloneRules.IsNetTillerProject(name)).Order(StringComparer.Ordinal));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Workflow engine or DTFx reachable from the sample plugin", violations));
	}

	/// <summary>
	/// Verifies rule (j), third half: the test project of the sample references exactly the sample and the shared test library, like the test project of each protocol plugin references its plugin and the test library.
	/// This is a case of its own and not a row of <see cref="ProtocolTestProjects_ShouldReferenceOnlyTheirPluginAndTheTestKit"/>, which picks the allowed references of the two protocol plugins by name.
	/// </summary>
	[Fact]
	public void SampleTestProject_ShouldReferenceOnlyTheSampleAndTheTestKit()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;
		ProjectNode project = NetTillerStandaloneRules.LoadProjectNode(repositoryRoot, SAMPLE_TESTS_PATH);

		// Act
		List<string> violations = NetTillerStandaloneRules.FindUnexpectedReferences(project, AllowedSampleTestsReferences);

		// Assert
		Assert.Equal(SAMPLE_TESTS_PATH.Split('/')[^1], project.Name + ".csproj");
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Sample plugin test project references out of line with the standalone rule", violations));
	}

	/// <summary>
	/// Verifies that the Acme test project, which proves that a package outside the product extends the core through its public surface alone, references exactly <c>NetTiller.Core</c> and the shared test library: no other
	/// NetTiller project, so that what it sees is what a package sees. The core grants it no <c>InternalsVisibleTo</c> (see the core purity rules).
	/// </summary>
	[Fact]
	public void AcmeTestProject_ShouldReferenceExactlyTheCoreAndTheTestKit()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;
		ProjectNode project = NetTillerStandaloneRules.LoadProjectNode(repositoryRoot, ACME_TESTS_PATH);

		// Act
		List<string> violations = NetTillerStandaloneRules.FindUnexpectedReferences(project, AllowedAcmeTestsReferences);

		// Assert
		Assert.Equal(ACME_TESTS_NAME, project.Name);
		Assert.Equal(AllowedAcmeTestsReferences.Order(StringComparer.Ordinal), project.References.Select(static edge => edge.Name).Order(StringComparer.Ordinal));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Acme test project references out of line with the extension-surface rule", violations));
	}

	/// <summary>
	/// Negative control for the Acme rule: a test project that references a driver, a protocol package or the sample next to the two it may use, or that lacks one of the two, is flagged, and the exact pair is not.
	/// </summary>
	[Fact]
	public void AcmeRule_ShouldFlagAnExtraAndAMissingReference()
	{
		// Arrange
		ProjectNode extra = Node(ACME_TESTS_NAME, "NetTiller.Core", TEST_KIT_PROJECT_NAME, "NetTiller.Protocol.Ssh");
		ProjectNode missing = Node(ACME_TESTS_NAME, "NetTiller.Core");
		ProjectNode exact = Node(ACME_TESTS_NAME, "NetTiller.Core", TEST_KIT_PROJECT_NAME);

		// Act
		List<string> forExtra = NetTillerStandaloneRules.FindUnexpectedReferences(extra, AllowedAcmeTestsReferences);
		List<string> forMissing = NetTillerStandaloneRules.FindUnexpectedReferences(missing, AllowedAcmeTestsReferences);
		List<string> forExact = NetTillerStandaloneRules.FindUnexpectedReferences(exact, AllowedAcmeTestsReferences);

		// Assert
		Assert.NotEmpty(forExtra);
		Assert.NotEmpty(forMissing);
		Assert.Empty(forExact);
	}

	/// <summary>
	/// Verifies rule (j), last half: the closure of the sample's test project is clean (no workflow or DTFx project and no workflow-engine or Durable Task package, declared or centrally injected), and the walk really
	/// enters the sample and, through it, the core: an unexamined closure would pass vacuously. The sample lives under <c>samples/</c>, which the loader of the test projects does not follow, so it is loaded next to them.
	/// </summary>
	[Fact]
	public void SampleTestProject_ShouldReachTheSampleAndNotDurableTaskDomainOrInfrastructure()
	{
		// Arrange
		SampleClosure closure = LoadSampleClosure(SAMPLE_TESTS_PATH);

		// Act
		HashSet<string> reached = NamesOf(NetTillerStandaloneRules.ClosureOf(closure.Graph, closure.Root, closure.Central));
		List<string> violations =
		[
			.. NetTillerStandaloneRules.FindForbiddenProjectReferences(closure.Graph, [closure.Root], closure.Central),
			.. NetTillerStandaloneRules.FindForbiddenPackageReferences(closure.Graph, [closure.Root], closure.Central, closure.Manifests),
		];

		// Assert
		Assert.Contains(SAMPLE_NAME, reached);
		Assert.Contains("NetTiller.Core", reached);
		Assert.Contains(TEST_KIT_PROJECT_NAME, reached);
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Workflow engine or DTFx reachable from the sample plugin test project", violations));
	}

	/// <summary>
	/// Negative control for rule (j): a sample that references a project outside the three it may use (here a protocol plugin), lacks any of the three, or declares a package is flagged, and the exact set with no package is
	/// not; a sample test project that reaches for a protocol plugin or lacks the test library is flagged, and the exact set is not. The sample is not one of the standalone NetTiller projects, so it is not subject to the rules of those.
	/// </summary>
	[Fact]
	public void SampleRule_ShouldFlagAnExtraAMissingReferenceAndAnyPackage()
	{
		// Arrange
		ProjectNode extra = Node(SAMPLE_NAME, "NetTiller.Core", PROFILES_PROJECT_NAME, TEMPLATES_PROJECT_NAME, "NetTiller.Protocol.Telnet");
		ProjectNode missing = Node(SAMPLE_NAME);
		ProjectNode coreOnly = Node(SAMPLE_NAME, "NetTiller.Core");
		ProjectNode exact = Node(SAMPLE_NAME, "NetTiller.Core", PROFILES_PROJECT_NAME, TEMPLATES_PROJECT_NAME);
		ProjectNode testsExtra = Node("NetTiller.Sample.Tests", SAMPLE_NAME, TEST_KIT_PROJECT_NAME, "NetTiller.Protocol.Telnet");
		ProjectNode testsMissing = Node("NetTiller.Sample.Tests", SAMPLE_NAME);
		ProjectNode testsExact = Node("NetTiller.Sample.Tests", SAMPLE_NAME, TEST_KIT_PROJECT_NAME);
		Dictionary<string, ProjectManifest> withPackage = new() { [SAMPLE_NAME] = Packages("Microsoft.Extensions.Logging.Abstractions") };

		// Act
		List<string> forExtra = NetTillerStandaloneRules.FindUnexpectedReferences(extra, AllowedSampleReferences);
		List<string> forMissing = NetTillerStandaloneRules.FindUnexpectedReferences(missing, AllowedSampleReferences);
		List<string> forCoreOnly = NetTillerStandaloneRules.FindUnexpectedReferences(coreOnly, AllowedSampleReferences);
		List<string> forExact = NetTillerStandaloneRules.FindUnexpectedReferences(exact, AllowedSampleReferences);
		List<string> forPackage = NetTillerStandaloneRules.FindDeclaredPackageReferences([exact], withPackage);
		List<string> forTestsExtra = NetTillerStandaloneRules.FindUnexpectedReferences(testsExtra, AllowedSampleTestsReferences);
		List<string> forTestsMissing = NetTillerStandaloneRules.FindUnexpectedReferences(testsMissing, AllowedSampleTestsReferences);
		List<string> forTestsExact = NetTillerStandaloneRules.FindUnexpectedReferences(testsExact, AllowedSampleTestsReferences);

		// Assert
		Assert.Equal([$"{SAMPLE_NAME} references NetTiller.Protocol.Telnet"], forExtra);
		Assert.Equal(
			[
				$"{SAMPLE_NAME} does not reference NetTiller.Core",
				$"{SAMPLE_NAME} does not reference {PROFILES_PROJECT_NAME}",
				$"{SAMPLE_NAME} does not reference {TEMPLATES_PROJECT_NAME}",
			],
			forMissing);
		Assert.Equal([$"{SAMPLE_NAME} does not reference {PROFILES_PROJECT_NAME}", $"{SAMPLE_NAME} does not reference {TEMPLATES_PROJECT_NAME}"], forCoreOnly);
		Assert.Empty(forExact);
		Assert.Equal([$"{SAMPLE_NAME} declares package Microsoft.Extensions.Logging.Abstractions"], forPackage);
		Assert.Equal(["NetTiller.Sample.Tests references NetTiller.Protocol.Telnet"], forTestsExtra);
		Assert.Equal(["NetTiller.Sample.Tests does not reference NetTiller.TestKit"], forTestsMissing);
		Assert.Empty(forTestsExact);
		Assert.False(NetTillerStandaloneRules.IsNetTillerProject(SAMPLE_NAME));
	}
}
