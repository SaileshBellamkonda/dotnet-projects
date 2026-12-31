// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class ThirdPartyNoticeRuleTests
{
	/// <summary>
	/// Verifies that the notices file and the targets file of the real repository agree: the headings are unique, every target
	/// extracts exactly one heading and no two targets extract the same one, every packaged heading has a target, and no target
	/// extracts a missing or repository-only heading.
	/// </summary>
	[Fact]
	public void FindConsistencyViolations_OfTheRealRepository_ReportsNothing()
	{
		// Arrange
		List<string> headings = ThirdPartyNoticeRules.ParseHeadings(ReadRepositoryText(ThirdPartyNoticeRules.NOTICES_FILE));
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(ReadRepositoryText(ThirdPartyNoticeRules.TARGETS_FILE));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindConsistencyViolations(headings, targets);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Third-party notices and their targets disagree", violations));
	}

	/// <summary>
	/// Verifies that no tracked text file under <c>src/</c>, <c>test/</c>, <c>docs/</c>, <c>samples/</c>, <c>scripts/</c> or
	/// <c>build/</c> claims to be ported, derived, based on, adapted from, informed by or inspired by a product that the notices file
	/// has no section for.
	/// </summary>
	[Fact]
	public void FindSourceViolations_OfTheRealRepository_ReportsNothing()
	{
		// Arrange
		List<string> headings = ThirdPartyNoticeRules.ParseHeadings(ReadRepositoryText(ThirdPartyNoticeRules.NOTICES_FILE));
		List<(string Path, string Text)> sources = ReadRepositorySources();

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindSourceViolations(headings, sources);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Source lines claim a provenance that has no third-party notice", violations));
	}

	/// <summary>
	/// Guard: the real data the rules judge is there. A moved notices file, a moved targets file or a source folder that lists
	/// nothing would otherwise make every rule above pass with nothing to judge.
	/// </summary>
	[Fact]
	public void RealRepositoryData_IsNotEmpty()
	{
		// Arrange
		List<string> headings = ThirdPartyNoticeRules.ParseHeadings(ReadRepositoryText(ThirdPartyNoticeRules.NOTICES_FILE));
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(ReadRepositoryText(ThirdPartyNoticeRules.TARGETS_FILE));

		// Act
		List<string> packaged = [.. headings.Where(static heading => !ThirdPartyNoticeRules.IsRepositoryOnly(heading))];
		List<string> repositoryOnly = [.. headings.Where(ThirdPartyNoticeRules.IsRepositoryOnly)];
		List<(string Path, string Text)> sources = ReadRepositorySources();
		int sourceCount = sources.Count;

		// Assert
		Assert.True(packaged.Count >= 2, $"The notices file has only {packaged.Count} packaged headings.");
		Assert.True(targets.Count >= 2, $"The targets file has only {targets.Count} targets.");
		Assert.True(repositoryOnly.Count >= 1, "The notices file has no repository-only heading.");
		Assert.True(sourceCount > 0, "The source rule found no scanned file.");
		Assert.All(ThirdPartyNoticeRules.ScannedFolders, folder => Assert.True(sources.Exists(source => source.Path.StartsWith(folder + "/", StringComparison.Ordinal)), $"The source rule found no scanned file below {folder}/."));
		Assert.All(ThirdPartyNoticeRules.ExemptFiles, file => Assert.False(string.IsNullOrEmpty(ReadRepositoryText(file)), $"The exempt file {file} is missing or empty, so its exemption is stale."));
		Assert.DoesNotContain(sources, source => ThirdPartyNoticeRules.ExemptFiles.Contains(source.Path, StringComparer.Ordinal));
		Assert.All(targets, static target => Assert.Single(target.Headings));
	}

	/// <summary>
	/// Verifies that every target of a notice family in the real repository is gated on its family property and not on a project
	/// name, that the central props file sets each family property, and that no family is without a target.
	/// </summary>
	[Fact]
	public void FindFamilyViolations_OfTheRealRepository_ReportsNothing()
	{
		// Arrange
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(ReadRepositoryText(ThirdPartyNoticeRules.TARGETS_FILE));
		string props = ReadRepositoryText(ThirdPartyNoticeRules.PROPS_FILE);

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindFamilyViolations(targets, ThirdPartyNoticeRules.Families, props);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Notice family targets and the central props file disagree", violations));
	}

	/// <summary>
	/// Verifies that no packable project of the real repository is matched by two notice targets that write or pack the same file: a
	/// package that two targets match ships both sections.
	/// </summary>
	[Fact]
	public void FindPackedFileViolations_OfTheRealRepository_ReportsNothing()
	{
		// Arrange
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(ReadRepositoryText(ThirdPartyNoticeRules.TARGETS_FILE));
		List<NoticeProject> projects = ReadRepositoryProjects();

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindPackedFileViolations(targets, projects);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Notice targets that match one project share a file", violations));
	}

	/// <summary>
	/// Verifies that a package that a target of a single package names and that also embeds vendored templates packs both notices: for
	/// each target of the real file that is gated on a project name, the project of that name with every family property set is
	/// matched by that target and the family target, and each writes and packs a file of its own.
	/// </summary>
	[Fact]
	public void FindPackedFileViolations_OfAPackageThatANamedTargetAndTheFamilyTargetBothMatch_ReportsNothing()
	{
		// Arrange
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(ReadRepositoryText(ThirdPartyNoticeRules.TARGETS_FILE));
		ImmutableArray<string> familyProperties = [.. ThirdPartyNoticeRules.Families.Select(static family => family.Property)];
		List<NoticeProject> shaped = [.. targets.SelectMany(static target => NamedProjectGate().Matches(target.Condition).Select(static match => match.Groups["name"].Value)).Distinct(StringComparer.Ordinal).Select(name => new NoticeProject(name, familyProperties))];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindPackedFileViolations(targets, shaped);

		// Assert
		Assert.NotEmpty(shaped);
		Assert.All(shaped, project => Assert.True(targets.Count(target => ThirdPartyNoticeRules.TargetMatches(target, project)) >= 2, $"The sample project '{project.Name}' is matched by fewer than two targets, so it does not exercise the rule."));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("A package that a named target and the family target both match does not pack both notices", violations));
	}

	/// <summary>
	/// Guard: the data the packed-file rule judges is there. A moved targets file or a project list that found nothing would otherwise
	/// make the rules above pass with nothing to judge.
	/// </summary>
	[Fact]
	public void PackedFileData_OfTheRealRepository_IsNotEmpty()
	{
		// Arrange
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(ReadRepositoryText(ThirdPartyNoticeRules.TARGETS_FILE));
		List<NoticeProject> projects = ReadRepositoryProjects();

		// Act
		int vendoredProjects = projects.Count(static project => project.TrueProperties.Contains(ThirdPartyNoticeRules.VENDORED_TEMPLATES_PROPERTY));

		// Assert
		Assert.Equal(ThirdPartyNoticeRules.VendoredTemplateFolders.Length, vendoredProjects);
		Assert.Contains(projects, static project => project.TrueProperties.Contains("UseSAPDotNetConnector"));
		Assert.All(targets, target => Assert.True(projects.Exists(project => ThirdPartyNoticeRules.TargetMatches(target, project)), $"No project of the repository matches the target '{target.Name}', so it packs a notice for nobody."));
		Assert.All(targets, static target => Assert.NotEqual(string.Empty, target.OutputPath));
		Assert.All(targets, static target => Assert.NotEqual(string.Empty, target.PackagePath));
	}

	/// <summary>
	/// Verifies that every notice that one package owns is shipped by that package and by no other: its targets are gated on the name
	/// of the owning project alone, and the owning project is a project of the repository. A notice that stays with a package whose code
	/// no longer needs it is reported.
	/// </summary>
	[Fact]
	public void FindOwnerViolations_OfTheRealRepository_ReportsNothing()
	{
		// Arrange
		List<string> headings = ThirdPartyNoticeRules.ParseHeadings(ReadRepositoryText(ThirdPartyNoticeRules.NOTICES_FILE));
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(ReadRepositoryText(ThirdPartyNoticeRules.TARGETS_FILE));
		List<NoticeProject> projects = ReadRepositoryProjects();

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindOwnerViolations(targets, ThirdPartyNoticeRules.SinglePackageNotices);

		// Assert
		Assert.Equal(["DurableTask", "Oxidized", "Fonts", "Scripts", "DatabaseTool", "distribution-reference", "OpenConfig gNMI and gNOI protocol definitions"], ThirdPartyNoticeRules.SinglePackageNotices.Select(static owner => owner.Heading));
		Assert.Equal(["DTFx.Core", "NetTiller.Drivers.Huawei", "Ui.Shell", "Ui", "Apps.Cli.Database", "Berth", "NetTiller.Protocol.Gnmi"], ThirdPartyNoticeRules.SinglePackageNotices.Select(static owner => owner.ProjectName));
		Assert.All(ThirdPartyNoticeRules.SinglePackageNotices, owner => Assert.Contains(owner.Heading, headings));
		Assert.All(ThirdPartyNoticeRules.SinglePackageNotices, owner => Assert.Contains(projects, project => string.Equals(project.Name, owner.ProjectName, StringComparison.Ordinal)));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("A notice that one package owns is shipped by another package, or by none", violations));
	}

	/// <summary>
	/// Verifies that every conformance test project of the real repository lists each vendored template folder and bakes the list
	/// from its item list.
	/// </summary>
	[Fact]
	public void FindConformanceWiringViolations_OfTheRealRepository_ReportsNothing()
	{
		// Arrange
		List<(string Path, string Text)> projects = [.. ThirdPartyNoticeRules.ConformanceProjects.Select(static path => (path, ReadRepositoryText(path)))];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindConformanceWiringViolations(ThirdPartyNoticeRules.VendoredTemplateFolders, projects);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Conformance test projects and the vendored template folders disagree", violations));
	}

	/// <summary>
	/// Verifies that every vendored template folder of the real repository holds the version file that the central props file keys
	/// the family property on, and that no tracked version file belongs to an unlisted folder.
	/// </summary>
	[Fact]
	public void FindVendoredFolderViolations_OfTheRealRepository_ReportsNothing()
	{
		// Arrange
		IReadOnlyList<string> tracked = RepositoryFiles.Enumerate(ProjectReferenceGraph.Instance.RepositoryRoot, "src");

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindVendoredFolderViolations(ThirdPartyNoticeRules.VendoredTemplateFolders, tracked);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Vendored template folders and the tracked version files disagree", violations));
	}

	/// <summary>
	/// Verifies that the central props file of the real repository derives the family property of the vendored templates from the
	/// version file in the <c>templates</c> folder of the project, and sets it to true.
	/// </summary>
	[Fact]
	public void FindMarkerDerivationViolations_OfTheRealRepository_ReportsNothing()
	{
		// Arrange
		string props = ReadRepositoryText(ThirdPartyNoticeRules.PROPS_FILE);

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindMarkerDerivationViolations(props);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("The family property of the vendored templates is not derived as the rules expect", violations));
	}

	/// <summary>
	/// Verifies that the conformance projects that the rules list are exactly the tracked test projects that bake the vendored
	/// template folders: dropping or unlisting an entry, or baking the folders in a new project, is a finding.
	/// </summary>
	[Fact]
	public void FindConformanceDiscoveryViolations_OfTheRealRepository_ReportsNothing()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		List<(string Path, string Text)> projects = [.. RepositoryFiles.Enumerate(root, "test").Where(static path => path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)).Select(path => (path, ReadRepositoryText(path)))];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindConformanceDiscoveryViolations(ThirdPartyNoticeRules.ConformanceProjects, projects);

		// Assert
		Assert.NotEmpty(projects);
		Assert.True(violations.Count == 0, ViolationMessage.Describe("The conformance projects and the test projects that bake the folders disagree", violations));
	}

	/// <summary>
	/// Verifies the exemption rows that the real repository derives from the list of vendored template folders: the row of the one
	/// folder is in the exemption table of the committed-reference rule, and the derivation gives exactly that row.
	/// </summary>
	[Fact]
	public void CommittedReferenceExemptions_OfTheRealRepository_HoldTheRowOfEveryVendoredTemplateFolder()
	{
		// Arrange
		ImmutableArray<CommittedReferenceExemption> derived = CommittedReferenceRules.ExemptionsFor(ThirdPartyNoticeRules.VendoredTemplateFolders);

		// Act
		bool allInTable = derived.All(row => CommittedReferenceRules.Exemptions.Any(exemption => string.Equals(exemption.PathGlob, row.PathGlob, StringComparison.Ordinal) && exemption.Rules.SequenceEqual(row.Rules) && string.Equals(exemption.Reason, row.Reason, StringComparison.Ordinal)));

		// Assert
		Assert.Equal(["src/nettiller/Drivers/MikroTik/templates/**", "src/nettiller/Drivers/PaloAlto/templates/**", "src/nettiller/Drivers/Juniper/templates/**", "src/nettiller/Drivers/Fortinet/templates/**", "src/nettiller/Drivers/Huawei/templates/**", "src/nettiller/Drivers/Linux/templates/**", "src/nettiller/Drivers/Vyos/templates/**", "src/nettiller/Drivers/Arista/templates/**", "src/nettiller/Drivers/Cisco/templates/**"], derived.Select(static row => row.PathGlob));
		Assert.True(allInTable, "The exemption table does not hold every row derived from the list of vendored template folders.");
	}
}
