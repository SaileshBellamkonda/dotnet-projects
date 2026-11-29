// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// The third-party notices stay consistent: the notices file, the targets that pack its sections and the source code agree, so a
/// notice cannot silently go missing or linger. See <see cref="ThirdPartyNoticeRules"/> for the rules and how the files are read.
/// </summary>
/// <remarks>
/// <para>
/// The first group of tests runs the rules on the real repository, and a guard keeps them from passing on a moved or emptied
/// file. The second group feeds a sample, and mutations of it, to the same rule functions, so a rule that stopped matching turns
/// the suite red: each rule has a negative control that changes one thing in an otherwise clean sample.
/// </para>
/// <para>
/// The family groups follow the same split: the real repository must pass the family rules and the conformance wiring rules, and
/// samples with one change each must fail them. The samples use two invented families, Alpha and Beta,
/// so that the second family of the targets file is exercised before a real one exists.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public partial class ThirdPartyNoticeRuleTests
{
	/// <summary>
	/// The heading of the repository-only section of the sample.
	/// </summary>
	private const string REPOSITORY_ONLY_HEADING = "Gamma fixtures (repository only, not packaged)";

	/// <summary>
	/// The condition of the property group that derives the family property of the vendored templates, as a fixed literal of the
	/// form that the central props file is held to.
	/// </summary>
	private const string VALID_MARKER_CONDITION = " '$(EmbedsVendoredTemplates)' == '' And Exists('$(MSBuildProjectDirectory)/templates/NTC_TEMPLATES_VERSION') ";

	/// <summary>
	/// The condition of the sample target of the family Alpha: its property and the packable gate.
	/// </summary>
	private const string ALPHA_GATE = "'$(EmbedsAlpha)' == 'true' And '$(IsPackable)' == 'true'";

	/// <summary>
	/// The condition of the sample target of the family Beta: its property and the packable gate.
	/// </summary>
	private const string BETA_GATE = "'$(EmbedsBeta)' == 'true' And '$(IsPackable)' == 'true'";

	/// <summary>
	/// The condition of the sample target of a single package, as the real file gates the target of one package: its project name and
	/// the packable gate.
	/// </summary>
	private const string CORE_GATE = "'$(MSBuildProjectName)' == 'Package.Core' And '$(IsPackable)' == 'true'";

	/// <summary>
	/// The condition of the sample target of the package that owns the sample notice: its project name and the packable gate.
	/// </summary>
	private const string OWNER_GATE = "'$(MSBuildProjectName)' == 'Package.Owner' And '$(IsPackable)' == 'true'";

	/// <summary>
	/// The file that a sample target writes, as a fixed literal.
	/// </summary>
	private const string SHARED_OUTPUT = "obj/THIRD-PARTY-NOTICES.md";

	/// <summary>
	/// The place in the package where a sample target packs its file, as a fixed literal.
	/// </summary>
	private const string SHARED_PACKAGE_PATH = "THIRD-PARTY-NOTICES.md";

	/// <summary>
	/// The sample family whose section is Alpha.
	/// </summary>
	private static readonly NoticeFamily _alphaFamily = new("Alpha", "EmbedsAlpha");

	/// <summary>
	/// The sample second family, whose section is Beta.
	/// </summary>
	private static readonly NoticeFamily _betaFamily = new("Beta", "EmbedsBeta");

	/// <summary>
	/// A notices file of the shape the rules expect: an intro, a maintainer comment that holds a line looking like a heading, two
	/// packaged sections one of which has a subsection, and one repository-only section.
	/// </summary>
	private static readonly string[] _noticesLines =
	[
		"# Third-Party Notices",
		"",
		"Intro paragraph.",
		"",
		"<!--",
		"\tMaintainer note: sections below may ship inside a package.",
		"\t## A heading inside a comment is not a section",
		"-->",
		"",
		"## Alpha",
		"",
		"Notice text of alpha.",
		"",
		"### Alpha details",
		"",
		"## Beta",
		"",
		"Notice text of beta.",
		"",
		$"## {REPOSITORY_ONLY_HEADING}",
		"",
		"Notice text of the fixtures.",
	];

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
		Assert.Equal(["DurableTask", "Oxidized", "Fonts", "Scripts"], ThirdPartyNoticeRules.SinglePackageNotices.Select(static owner => owner.Heading));
		Assert.Equal(["DTFx.Core", "NetTiller.Drivers.Huawei", "Ui.Shell", "Ui"], ThirdPartyNoticeRules.SinglePackageNotices.Select(static owner => owner.ProjectName));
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

	/// <summary>
	/// Control: the derivation gives one row for each of two folders, in order, each over everything below its folder and excusing
	/// the three rules that verbatim vendored data would break, with the one reason of vendored data.
	/// </summary>
	[Fact]
	public void ExemptionsFor_TwoFolders_GivesOneRowEachInOrder()
	{
		// Arrange
		string[] folders = ["src/alpha/templates", "src/beta/templates"];
		CommittedReferenceRule[] expectedRules = [CommittedReferenceRule.OutOfRepoPath, CommittedReferenceRule.DanglingLayoutPath, CommittedReferenceRule.PlanIdentifier];

		// Act
		ImmutableArray<CommittedReferenceExemption> rows = CommittedReferenceRules.ExemptionsFor(folders);

		// Assert
		Assert.Equal(["src/alpha/templates/**", "src/beta/templates/**"], rows.Select(static row => row.PathGlob));
		Assert.All(rows, row => Assert.Equal(expectedRules, [.. row.Rules]));
		Assert.All(rows, static row => Assert.Equal("Vendored upstream data is verbatim by design.", row.Reason));
	}

	/// <summary>
	/// Control: no folder gives no row, so a list without a folder cannot leave a stale row behind.
	/// </summary>
	[Fact]
	public void ExemptionsFor_NoFolder_GivesNoRow()
	{
		// Arrange & Act
		ImmutableArray<CommittedReferenceExemption> rows = CommittedReferenceRules.ExemptionsFor([]);

		// Assert
		Assert.Empty(rows);
	}

	/// <summary>
	/// Control (positive): folders that each hold the version file and have no other tracked version file are accepted.
	/// </summary>
	[Fact]
	public void FindVendoredFolderViolations_FoldersWithTheirVersionFile_ReportsNothing()
	{
		// Arrange
		string[] folders = ["src/alpha/templates", "src/beta/templates"];
		string[] tracked = ["src/alpha/templates/NTC_TEMPLATES_VERSION", "src/alpha/templates/one.textextract", "src/beta/templates/NTC_TEMPLATES_VERSION"];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindVendoredFolderViolations(folders, tracked);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control: a folder without the version file is reported, because the central props file would not mark its project as a member
	/// of the family and the package would ship without its notice; a file of a similar name or in another folder is not the marker.
	/// </summary>
	[Fact]
	public void FindVendoredFolderViolations_FolderWithoutTheVersionFile_IsReported()
	{
		// Arrange
		string[] folders = ["src/alpha/templates", "src/beta/templates"];
		string[] tracked = ["src/alpha/templates/NTC_TEMPLATES_VERSION", "src/beta/templates/NTC_TEMPLATES_VERSION.bak", "src/beta/NTC_TEMPLATES_VERSION_OLD"];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindVendoredFolderViolations(folders, tracked);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Contains("Vendored template folder 'src/beta/templates' has no NTC_TEMPLATES_VERSION file", violation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: a tracked version file whose folder is not listed is reported, so a folder cannot ship a notice without its
	/// exemption and conformance wiring.
	/// </summary>
	[Fact]
	public void FindVendoredFolderViolations_VersionFileOfAnUnlistedFolder_IsReported()
	{
		// Arrange
		string[] folders = ["src/alpha/templates"];
		string[] tracked = ["src/alpha/templates/NTC_TEMPLATES_VERSION", "src/gamma/templates/NTC_TEMPLATES_VERSION", "src/delta/NTC_TEMPLATES_VERSION"];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindVendoredFolderViolations(folders, tracked);

		// Assert
		Assert.Equal(2, violations.Count);
		Assert.Contains("'src/delta/NTC_TEMPLATES_VERSION' marks 'src/delta' as a vendored template folder, which the list of vendored template folders does not name", violations[0], StringComparison.Ordinal);
		Assert.Contains("'src/gamma/templates/NTC_TEMPLATES_VERSION' marks 'src/gamma/templates' as a vendored template folder, which the list of vendored template folders does not name", violations[1], StringComparison.Ordinal);
	}

	/// <summary>
	/// Control (positive): the derivation of the family property in the form the central props file writes it is accepted.
	/// </summary>
	[Fact]
	public void FindMarkerDerivationViolations_PropertyDerivedFromTheVersionFile_ReportsNothing()
	{
		// Arrange
		string props = VendoredProps(VALID_MARKER_CONDITION, "true");

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindMarkerDerivationViolations(props);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control (positive): a condition that holds the existence test as one clause of a conjunction is accepted, whatever the blanks between the
	/// clauses, the case of the <c>And</c> and the other clauses.
	/// </summary>
	/// <param name="condition">The condition of the property group.</param>
	[Theory]
	[InlineData("Exists('$(MSBuildProjectDirectory)/templates/NTC_TEMPLATES_VERSION')")]
	[InlineData("   Exists('$(MSBuildProjectDirectory)/templates/NTC_TEMPLATES_VERSION')   ")]
	[InlineData(" '$(EmbedsVendoredTemplates)' == ''   AND   Exists('$(MSBuildProjectDirectory)/templates/NTC_TEMPLATES_VERSION') and '$(Other)' != 'false' ")]
	public void FindMarkerDerivationViolations_ExistsClauseOfAConjunction_ReportsNothing(string condition)
	{
		// Arrange
		string props = VendoredProps(condition, "true");

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindMarkerDerivationViolations(props);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control: a value other than exactly <c>true</c> is reported, whatever its case or blanks.
	/// </summary>
	/// <param name="value">The value of the property.</param>
	[Theory]
	[InlineData("false")]
	[InlineData("True")]
	[InlineData(" true")]
	[InlineData("true ")]
	[InlineData("")]
	public void FindMarkerDerivationViolations_ValueOtherThanTrue_IsReported(string value)
	{
		// Arrange
		string props = VendoredProps(VALID_MARKER_CONDITION, value);

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindMarkerDerivationViolations(props);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Contains($"Property 'EmbedsVendoredTemplates' is set to '{value}' in build/AfterMicrosoftNetSdkProps.props; it must be exactly 'true'", violation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: a condition that is not the existence of the version file in the <c>templates</c> folder of the project directory is
	/// reported: another folder, another file, another base directory, a relative path, or no existence test; and any condition that uses
	/// <c>Or</c>, even one whose <c>And</c> clauses hold the existence test (MSBuild binds <c>And</c> tighter than <c>Or</c>, so such a
	/// clause does not decide membership by itself).
	/// </summary>
	/// <param name="condition">The condition of the property group.</param>
	[Theory]
	[InlineData("")]
	[InlineData(" '$(EmbedsVendoredTemplates)' == '' ")]
	[InlineData(" '$(EmbedsVendoredTemplates)' == '' And Exists('$(MSBuildProjectDirectory)/template/NTC_TEMPLATES_VERSION') ")]
	[InlineData(" '$(EmbedsVendoredTemplates)' == '' And Exists('$(MSBuildProjectDirectory)/NTC_TEMPLATES_VERSION') ")]
	[InlineData(" '$(EmbedsVendoredTemplates)' == '' And Exists('$(MSBuildProjectDirectory)/templates/NTC_TEMPLATES_VERSIONS') ")]
	[InlineData(" '$(EmbedsVendoredTemplates)' == '' And Exists('$(MSBuildThisFileDirectory)/templates/NTC_TEMPLATES_VERSION') ")]
	[InlineData(" '$(EmbedsVendoredTemplates)' == '' And Exists('templates/NTC_TEMPLATES_VERSION') ")]
	[InlineData(" '$(EmbedsVendoredTemplates)' == '' And Exists('$(MSBuildProjectDirectory)\\templates\\NTC_TEMPLATES_VERSION') ")]
	[InlineData(" '$(EmbedsVendoredTemplates)' == '' Or Exists('$(MSBuildProjectDirectory)/templates/NTC_TEMPLATES_VERSION') ")]
	[InlineData(" Exists('$(MSBuildProjectDirectory)/templates/NTC_TEMPLATES_VERSION') Or true ")]
	[InlineData(" '$(EmbedsVendoredTemplates)' == '' Or '$(Other)' == 'x' And Exists('$(MSBuildProjectDirectory)/templates/NTC_TEMPLATES_VERSION') ")]
	[InlineData(" '$(Other)' == 'x' OR Exists('$(MSBuildProjectDirectory)/templates/NTC_TEMPLATES_VERSION') And '$(EmbedsVendoredTemplates)' == '' ")]
	[InlineData(" !Exists('$(MSBuildProjectDirectory)/templates/NTC_TEMPLATES_VERSION') ")]
	[InlineData(" '$(EmbedsVendoredTemplates)' == '' And !Exists('$(MSBuildProjectDirectory)/templates/NTC_TEMPLATES_VERSION') ")]
	public void FindMarkerDerivationViolations_ConditionNotKeyedOnTheVersionFile_IsReported(string condition)
	{
		// Arrange
		string props = VendoredProps(condition, "true");

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindMarkerDerivationViolations(props);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Contains("has no condition Exists('$(MSBuildProjectDirectory)/templates/NTC_TEMPLATES_VERSION')", violation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: a property that the file does not set, sets twice, or names outside a property group is reported with its count.
	/// </summary>
	/// <param name="props">The text of the props file.</param>
	/// <param name="count">The number of settings in a property group.</param>
	[Theory]
	[InlineData("<Project><PropertyGroup><Other>true</Other></PropertyGroup></Project>", 0)]
	[InlineData("<Project><ItemGroup><EmbedsVendoredTemplates Include=\"x\">true</EmbedsVendoredTemplates></ItemGroup></Project>", 0)]
	[InlineData("<Project><PropertyGroup Condition=\" Exists('$(MSBuildProjectDirectory)/templates/NTC_TEMPLATES_VERSION') \"><EmbedsVendoredTemplates>true</EmbedsVendoredTemplates></PropertyGroup><PropertyGroup Condition=\" Exists('$(MSBuildProjectDirectory)/templates/NTC_TEMPLATES_VERSION') \"><EmbedsVendoredTemplates>true</EmbedsVendoredTemplates></PropertyGroup></Project>", 2)]
	public void FindMarkerDerivationViolations_PropertyNotSetExactlyOnce_IsReported(string props, int count)
	{
		// Arrange & Act
		List<string> violations = ThirdPartyNoticeRules.FindMarkerDerivationViolations(props);

		// Assert
		Assert.Contains($"Property 'EmbedsVendoredTemplates' must be set exactly once in build/AfterMicrosoftNetSdkProps.props, found {count}", violations);
	}

	/// <summary>
	/// Control (positive): the listed projects are exactly the projects that bake the key, and a project that does not bake it is not
	/// asked for.
	/// </summary>
	[Fact]
	public void FindConformanceDiscoveryViolations_ListedProjectsThatBake_ReportsNothing()
	{
		// Arrange
		string[] listed = ["test/one/One.Tests.csproj", "test/two/Two.Tests.csproj"];
		(string Path, string Text)[] projects =
		[
			("test/one/One.Tests.csproj", ConformanceProject([@"..\..\src\alpha\templates"])),
			("test/two/Two.Tests.csproj", ConformanceProject([@"..\..\src\alpha\templates"])),
			("test/three/Three.Tests.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />"),
		];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindConformanceDiscoveryViolations(listed, projects);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control: a project that bakes the key, in whatever form, but is not listed is reported.
	/// </summary>
	[Fact]
	public void FindConformanceDiscoveryViolations_BakingProjectNotListed_IsReported()
	{
		// Arrange
		string[] listed = ["test/one/One.Tests.csproj"];
		string handWritten = "<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup><AssemblyAttribute Include=\"System.Reflection.AssemblyMetadataAttribute\"><_Parameter1>TextExtractBundleDirectory</_Parameter1><_Parameter2>/x</_Parameter2></AssemblyAttribute></ItemGroup></Project>";
		(string Path, string Text)[] projects =
		[
			("test/one/One.Tests.csproj", ConformanceProject([@"..\..\src\alpha\templates"])),
			("test/two/Two.Tests.csproj", handWritten),
		];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindConformanceDiscoveryViolations(listed, projects);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Contains("Project 'test/two/Two.Tests.csproj' bakes 'TextExtractBundleDirectory' but is not in the list of conformance projects", violation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: a listed project that does not bake the key, and a listed project that is not a test project of the repository, are
	/// reported each with its own message.
	/// </summary>
	[Fact]
	public void FindConformanceDiscoveryViolations_ListedProjectThatDoesNotBakeOrDoesNotExist_IsReported()
	{
		// Arrange
		string[] listed = ["test/one/One.Tests.csproj", "test/two/Two.Tests.csproj", "test/gone/Gone.Tests.csproj"];
		(string Path, string Text)[] projects =
		[
			("test/one/One.Tests.csproj", ConformanceProject([@"..\..\src\alpha\templates"])),
			("test/two/Two.Tests.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />"),
		];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindConformanceDiscoveryViolations(listed, projects);

		// Assert
		Assert.Equal(2, violations.Count);
		Assert.Contains("The listed conformance project 'test/two/Two.Tests.csproj' does not bake 'TextExtractBundleDirectory'", violations[0], StringComparison.Ordinal);
		Assert.Contains("The listed conformance project 'test/gone/Gone.Tests.csproj' is not a test project of the repository", violations[1], StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: a condition that mixes the family gate with a clause on the project name is reported as gated on the project name,
	/// wherever the clause stands, because the target would still run for one named project only.
	/// </summary>
	/// <param name="condition">The condition of the target.</param>
	[Theory]
	[InlineData("'$(EmbedsAlpha)' == 'true' And '$(MSBuildProjectName)' == 'Package.One' And '$(IsPackable)' == 'true'")]
	[InlineData("'$(EmbedsAlpha)' == 'true' Or '$(MSBuildProjectName)' == 'Package.One'")]
	[InlineData("'$(IsPackable)' == 'true' And '$(MSBuildProjectName)' == 'Package.One' And '$(EmbedsAlpha)' == 'true'")]
	public void FindFamilyViolations_GateMixedWithAProjectNameClause_IsReported(string condition)
	{
		// Arrange
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(TargetXml("GenerateAlpha", "Alpha", condition)));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindFamilyViolations(targets, [_alphaFamily], Props("EmbedsAlpha"));

		// Assert
		string violation = Assert.Single(violations);
		Assert.Contains("Target 'GenerateAlpha' of the family 'Alpha' is gated on the project name (MSBuildProjectName)", violation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Guard: the family data the rules judge is there. An emptied list of families, folders or conformance projects would otherwise
	/// make every family rule above pass with nothing to judge.
	/// </summary>
	[Fact]
	public void FamilyData_OfTheRealRepository_IsNotEmpty()
	{
		// Arrange
		List<string> headings = ThirdPartyNoticeRules.ParseHeadings(ReadRepositoryText(ThirdPartyNoticeRules.NOTICES_FILE));
		IReadOnlyList<string> tracked = RepositoryFiles.Enumerate(ProjectReferenceGraph.Instance.RepositoryRoot, "src");

		// Act
		int familyCount = ThirdPartyNoticeRules.Families.Length;
		int folderCount = ThirdPartyNoticeRules.VendoredTemplateFolders.Length;
		int projectCount = ThirdPartyNoticeRules.ConformanceProjects.Length;

		// Assert
		Assert.True(familyCount >= 1, "No notice family is listed.");
		Assert.True(folderCount >= 1, "No vendored template folder is listed.");
		Assert.True(projectCount >= 1, "No conformance test project is listed.");
		Assert.All(ThirdPartyNoticeRules.Families, family => Assert.Contains(family.Heading, headings));
		Assert.All(ThirdPartyNoticeRules.VendoredTemplateFolders, folder => Assert.Contains(tracked, path => path.StartsWith(folder + "/", StringComparison.Ordinal)));
	}

	/// <summary>
	/// Control (positive): a target of a family that is gated on the family property, with a props file that sets the property,
	/// is accepted.
	/// </summary>
	[Fact]
	public void FindFamilyViolations_TargetGatedOnTheFamilyProperty_ReportsNothing()
	{
		// Arrange
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(TargetXml("GenerateAlpha", "Alpha", ALPHA_GATE)));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindFamilyViolations(targets, [_alphaFamily], Props("EmbedsAlpha"));

		// Assert
		Assert.Equal(ALPHA_GATE, targets[0].Condition);
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control: a target of a family that is gated on a project name is reported, because a further package of the family would
	/// need a further target.
	/// </summary>
	[Fact]
	public void FindFamilyViolations_TargetGatedOnAProjectName_IsReported()
	{
		// Arrange
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(TargetXml("GenerateAlpha", "Alpha", "'$(MSBuildProjectName)' == 'Package.One' And '$(IsPackable)' == 'true'")));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindFamilyViolations(targets, [_alphaFamily], Props("EmbedsAlpha"));

		// Assert
		string violation = Assert.Single(violations);
		Assert.Contains("Target 'GenerateAlpha' of the family 'Alpha' is gated on the project name (MSBuildProjectName)", violation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: a target of a family whose condition lacks the family property being true is reported: no condition, another
	/// condition, another family's property, the property compared with false, and the property negated.
	/// </summary>
	/// <param name="condition">The condition attribute of the target; empty for none.</param>
	[Theory]
	[InlineData("")]
	[InlineData("'$(IsPackable)' == 'true'")]
	[InlineData("'$(EmbedsBeta)' == 'true' And '$(IsPackable)' == 'true'")]
	[InlineData("'$(EmbedsAlpha)' == 'false' And '$(IsPackable)' == 'true'")]
	[InlineData("'$(EmbedsAlpha)' != 'true' And '$(IsPackable)' == 'true'")]
	public void FindFamilyViolations_TargetWithoutTheFamilyPropertyGate_IsReported(string condition)
	{
		// Arrange
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(TargetXml("GenerateAlpha", "Alpha", condition)));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindFamilyViolations(targets, [_alphaFamily], Props("EmbedsAlpha", "EmbedsBeta"));

		// Assert
		string violation = Assert.Single(violations);
		Assert.Contains("Target 'GenerateAlpha' of the family 'Alpha' is not gated on '$(EmbedsAlpha)' == 'true'", violation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: a family property that the central props file does not set is reported, because the target of the family would
	/// never run and every package of the family would ship without its notice.
	/// </summary>
	[Fact]
	public void FindFamilyViolations_PropertyMissingFromTheProps_IsReported()
	{
		// Arrange
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(TargetXml("GenerateAlpha", "Alpha", ALPHA_GATE)));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindFamilyViolations(targets, [_alphaFamily], Props("EmbedsOther"));

		// Assert
		string violation = Assert.Single(violations);
		Assert.Contains("Property 'EmbedsAlpha' of the family 'Alpha' is not set in build/AfterMicrosoftNetSdkProps.props", violation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: a property that only appears outside a property group of the props file, for example as an item, is not a property
	/// that the file sets.
	/// </summary>
	[Fact]
	public void FindFamilyViolations_PropertyNamedOutsideAPropertyGroup_IsReported()
	{
		// Arrange
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(TargetXml("GenerateAlpha", "Alpha", ALPHA_GATE)));
		string props = "<Project><ItemGroup><EmbedsAlpha Include=\"x\" /></ItemGroup></Project>";

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindFamilyViolations(targets, [_alphaFamily], props);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Contains("Property 'EmbedsAlpha' of the family 'Alpha' is not set", violation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: a family that no target extracts is reported, because it names a section that no package ships.
	/// </summary>
	[Fact]
	public void FindFamilyViolations_FamilyWithoutATarget_IsReported()
	{
		// Arrange
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(TargetXml("GenerateBeta", "Beta", "'$(IsPackable)' == 'true'")));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindFamilyViolations(targets, [_alphaFamily], Props("EmbedsAlpha"));

		// Assert
		string violation = Assert.Single(violations);
		Assert.Contains("Notice family 'Alpha' has no target in build/PackageThirdPartyNotices.targets", violation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: a target for a section that belongs to no family stays free to name its project, as the target of a single package
	/// does.
	/// </summary>
	[Fact]
	public void FindFamilyViolations_TargetOfNoFamilyGatedOnAProjectName_IsAccepted()
	{
		// Arrange
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(
			TargetXml("GenerateAlpha", "Alpha", ALPHA_GATE),
			TargetXml("GenerateGamma", "Gamma", "'$(MSBuildProjectName)' == 'Package.Core' And '$(IsPackable)' == 'true'")));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindFamilyViolations(targets, [_alphaFamily], Props("EmbedsAlpha"));

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control: a second family is allowed beside the first, each with its own target gated on its own property and set by the same
	/// props file.
	/// </summary>
	[Fact]
	public void FindFamilyViolations_SecondFamilyBesideTheFirst_IsAllowed()
	{
		// Arrange
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(
			TargetXml("GenerateAlpha", "Alpha", ALPHA_GATE),
			TargetXml("GenerateBeta", "Beta", BETA_GATE)));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindFamilyViolations(targets, [_alphaFamily, _betaFamily], Props("EmbedsAlpha", "EmbedsBeta"));

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control: every family is judged, not only the first: the target of the second family that is gated on a project name is
	/// reported with its own family, and the first family stays clean.
	/// </summary>
	[Fact]
	public void FindFamilyViolations_SecondFamilyGatedOnAProjectName_IsReportedForThatFamilyOnly()
	{
		// Arrange
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(
			TargetXml("GenerateAlpha", "Alpha", ALPHA_GATE),
			TargetXml("GenerateBeta", "Beta", "'$(MSBuildProjectName)' == 'Package.Two' And '$(IsPackable)' == 'true'")));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindFamilyViolations(targets, [_alphaFamily, _betaFamily], Props("EmbedsAlpha", "EmbedsBeta"));

		// Assert
		string violation = Assert.Single(violations);
		Assert.Contains("Target 'GenerateBeta' of the family 'Beta' is gated on the project name", violation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: the old way of adding a package to a family, a second target for the same heading that is gated on the project name,
	/// is reported by both rules: the consistency rule counts two targets for the section, and the family rule refuses the gate.
	/// </summary>
	[Fact]
	public void FindFamilyViolations_SecondTargetForTheFamilyHeadingGatedOnAProjectName_IsReportedWithTheConsistencyRule()
	{
		// Arrange
		List<string> headings = ThirdPartyNoticeRules.ParseHeadings(Notices());
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(
			TargetXml("GenerateAlpha", "Alpha", ALPHA_GATE),
			TargetXml("GenerateAlphaForOnePackage", "Alpha", "'$(MSBuildProjectName)' == 'Package.One' And '$(IsPackable)' == 'true'"),
			TargetXml("GenerateBeta", "Beta", "'$(IsPackable)' == 'true'")));

		// Act
		List<string> family = ThirdPartyNoticeRules.FindFamilyViolations(targets, [_alphaFamily], Props("EmbedsAlpha"));
		List<string> consistency = ThirdPartyNoticeRules.FindConsistencyViolations(headings, targets);

		// Assert
		string familyViolation = Assert.Single(family);
		Assert.Contains("Target 'GenerateAlphaForOnePackage' of the family 'Alpha' is gated on the project name", familyViolation, StringComparison.Ordinal);
		string consistencyViolation = Assert.Single(consistency);
		Assert.Contains("Section 'Alpha' is extracted by 2 targets (GenerateAlpha, GenerateAlphaForOnePackage)", consistencyViolation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: the file that a target writes and the place where it packs it are read as the real file writes them: the output
	/// path is a property that the target sets, the package path is an attribute of its <c>None</c> item.
	/// </summary>
	[Fact]
	public void ParseTargets_OutputAndPackagePath_AreReadWithThePropertiesOfTheTargetSubstituted()
	{
		// Arrange
		string xml = TargetsXml(PackingTargetXml("GenerateAlpha", "Alpha", ALPHA_GATE, "obj/Alpha.md", "Alpha.md"));

		// Act
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(xml);

		// Assert
		NoticeTarget target = Assert.Single(targets);
		Assert.Equal("obj/Alpha.md", target.OutputPath);
		Assert.Equal("Alpha.md", target.PackagePath);
	}

	/// <summary>
	/// Control: a property that the target does not set stays as written, a property that sets itself from another property of the
	/// target is resolved through the chain, and a target that has no output argument or packs nothing has empty paths.
	/// </summary>
	[Fact]
	public void ParseTargets_PropertiesAndMissingParts_AreHandledAsWritten()
	{
		// Arrange
		const string XML = """
			<Project>
				<Target Name="Chained">
					<PropertyGroup><_Inner>x.md</_Inner><_Outer>$(IntermediateOutputPath)$(_Inner)</_Outer></PropertyGroup>
					<Exec Command="pwsh -File &quot;script.ps1&quot; -SectionHeading &quot;Alpha&quot; -OutputPath &quot;$(_Outer)&quot;" />
					<ItemGroup>
						<None Include="$(_Outer)" Pack="false" PackagePath="ignored.md" />
						<None Include="$(_Outer)" Pack="true" PackagePath="packed.md" />
					</ItemGroup>
				</Target>
				<Target Name="Bare"><Exec Command="echo nothing" /></Target>
			</Project>
			""";

		// Act
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(XML);

		// Assert
		Assert.Equal("$(IntermediateOutputPath)x.md", targets[0].OutputPath);
		Assert.Equal("packed.md", targets[0].PackagePath);
		Assert.Equal(string.Empty, targets[1].OutputPath);
		Assert.Equal(string.Empty, targets[1].PackagePath);
	}

	/// <summary>
	/// Control: the file of a target is read from the command that passes <c>-OutputPath</c>, not from the first command of the target.
	/// </summary>
	[Fact]
	public void ParseTargets_TargetWithACommandBeforeTheOneThatPassesTheOutputPath_ReadsTheOutputPathOfThatCommand()
	{
		// Arrange
		const string XML = """
			<Project>
				<Target Name="Many">
					<PropertyGroup><_Out>obj/many.md</_Out></PropertyGroup>
					<Exec Command="echo preparing" />
					<Exec Command="pwsh -File &quot;script.ps1&quot; -SectionHeading &quot;Alpha&quot; -OutputPath &quot;$(_Out)&quot;" />
				</Target>
			</Project>
			""";

		// Act
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(XML);

		// Assert
		Assert.Equal("obj/many.md", Assert.Single(targets).OutputPath);
	}

	/// <summary>
	/// Control: the package path of a target is the one of the first packed item that names a place in the package, so a packed item
	/// without a <c>PackagePath</c> in front of it does not hide the file that the target really packs.
	/// </summary>
	[Fact]
	public void ParseTargets_TargetWithAPackedItemWithoutAPackagePathInFront_ReadsThePackagePathOfTheNextOne()
	{
		// Arrange
		const string XML = """
			<Project>
				<Target Name="Many">
					<ItemGroup>
						<None Include="plain.md" Pack="true" />
						<None Include="obj/many.md" Pack="true" PackagePath="many.md" />
					</ItemGroup>
				</Target>
			</Project>
			""";

		// Act
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(XML);

		// Assert
		Assert.Equal("many.md", Assert.Single(targets).PackagePath);
	}

	/// <summary>
	/// Control: MSBuild property names are not case sensitive, so a reference in another case reaches the property that the target sets.
	/// </summary>
	[Fact]
	public void ParseTargets_PropertyReferenceInAnotherCase_IsSubstituted()
	{
		// Arrange
		const string XML = """
			<Project>
				<Target Name="Cased">
					<PropertyGroup><_Out>obj/cased.md</_Out></PropertyGroup>
					<Exec Command="pwsh -File &quot;script.ps1&quot; -SectionHeading &quot;Alpha&quot; -OutputPath &quot;$(_OUT)&quot;" />
				</Target>
			</Project>
			""";

		// Act
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(XML);

		// Assert
		Assert.Equal("obj/cased.md", Assert.Single(targets).OutputPath);
	}

	/// <summary>
	/// Control: MSBuild trims the value of a property, so an output path written on lines of its own is the same file as the plain
	/// path, and two targets that write it are reported for that file.
	/// </summary>
	[Fact]
	public void FindPackedFileViolations_OutputPathPaddedWithWhiteSpace_IsTheSameFileAsThePlainPath()
	{
		// Arrange
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(
			PackingTargetXml("GenerateAlpha", "Alpha", ALPHA_GATE, SHARED_OUTPUT, SHARED_PACKAGE_PATH),
			PackingTargetXml("GenerateGamma", "Gamma", CORE_GATE, "\n\t\t\t" + SHARED_OUTPUT + "\n\t\t", "THIRD-PARTY-NOTICES.Gamma.md")));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindPackedFileViolations(targets, [new NoticeProject("Package.Core", ["EmbedsAlpha"])]);

		// Assert
		Assert.Equal(SHARED_OUTPUT, targets[1].OutputPath);
		Assert.Contains("which all write 'obj/THIRD-PARTY-NOTICES.md'", Assert.Single(violations), StringComparison.Ordinal);
	}

	/// <summary>
	/// Control (negative): a package that two targets match, one for a family and one for a single package, whose targets write the
	/// same file and pack it to the same place, is reported twice: the later target overwrites the earlier one, so one of the two
	/// sections ships silently. This is the shape of a package that embeds vendored templates and also owns a rule with its own notice.
	/// </summary>
	[Fact]
	public void FindPackedFileViolations_ProjectMatchedByTwoTargetsThatShareTheFileAndThePackagePath_IsReported()
	{
		// Arrange
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(
			PackingTargetXml("GenerateAlpha", "Alpha", ALPHA_GATE, SHARED_OUTPUT, SHARED_PACKAGE_PATH),
			PackingTargetXml("GenerateGamma", "Gamma", CORE_GATE, SHARED_OUTPUT, SHARED_PACKAGE_PATH)));
		NoticeProject both = new("Package.Core", ["EmbedsAlpha"]);

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindPackedFileViolations(targets, [both]);

		// Assert
		Assert.Equal(2, violations.Count);
		Assert.Equal("Project 'Package.Core' is matched by the targets GenerateAlpha, GenerateGamma, which all write 'obj/THIRD-PARTY-NOTICES.md': the later one overwrites the earlier one, so one notice section ships silently; give each target its own output file", violations[0]);
		Assert.Equal("Project 'Package.Core' is matched by the targets GenerateAlpha, GenerateGamma, which all pack to 'THIRD-PARTY-NOTICES.md': only one file reaches the package, so one notice section ships silently; give each target its own PackagePath", violations[1]);
	}

	/// <summary>
	/// Control (positive): the same package with a file of its own for each target packs both sections and is accepted.
	/// </summary>
	[Fact]
	public void FindPackedFileViolations_ProjectMatchedByTwoTargetsWithFilesOfTheirOwn_ReportsNothing()
	{
		// Arrange
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(
			PackingTargetXml("GenerateAlpha", "Alpha", ALPHA_GATE, SHARED_OUTPUT, SHARED_PACKAGE_PATH),
			PackingTargetXml("GenerateGamma", "Gamma", CORE_GATE, "obj/THIRD-PARTY-NOTICES.Gamma.md", "THIRD-PARTY-NOTICES.Gamma.md")));
		NoticeProject both = new("Package.Core", ["EmbedsAlpha"]);

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindPackedFileViolations(targets, [both]);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control: two targets that write the same file but pack it to different places are reported once, for the file, because the
	/// second write replaces the first before either is packed.
	/// </summary>
	[Fact]
	public void FindPackedFileViolations_TargetsThatShareOnlyTheOutputFile_AreReportedForTheFile()
	{
		// Arrange
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(
			PackingTargetXml("GenerateAlpha", "Alpha", ALPHA_GATE, SHARED_OUTPUT, SHARED_PACKAGE_PATH),
			PackingTargetXml("GenerateGamma", "Gamma", CORE_GATE, SHARED_OUTPUT, "THIRD-PARTY-NOTICES.Gamma.md")));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindPackedFileViolations(targets, [new NoticeProject("Package.Core", ["EmbedsAlpha"])]);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Contains("which all write 'obj/THIRD-PARTY-NOTICES.md'", violation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: two targets that write different files but pack them to the same place are reported once, for the package path,
	/// because the package takes one file for the path.
	/// </summary>
	[Fact]
	public void FindPackedFileViolations_TargetsThatShareOnlyThePackagePath_AreReportedForThePath()
	{
		// Arrange
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(
			PackingTargetXml("GenerateAlpha", "Alpha", ALPHA_GATE, SHARED_OUTPUT, SHARED_PACKAGE_PATH),
			PackingTargetXml("GenerateGamma", "Gamma", CORE_GATE, "obj/THIRD-PARTY-NOTICES.Gamma.md", SHARED_PACKAGE_PATH)));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindPackedFileViolations(targets, [new NoticeProject("Package.Core", ["EmbedsAlpha"])]);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Contains("which all pack to 'THIRD-PARTY-NOTICES.md'", violation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: the rule judges the targets that match one project, not every pair of targets: a project that only one of two
	/// file-sharing targets matches is accepted, so is a project that neither matches, and two targets of different project names
	/// never match one project.
	/// </summary>
	[Fact]
	public void FindPackedFileViolations_FileSharingTargetsThatNoProjectMatchesTogether_AreAccepted()
	{
		// Arrange
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(
			PackingTargetXml("GenerateAlpha", "Alpha", ALPHA_GATE, SHARED_OUTPUT, SHARED_PACKAGE_PATH),
			PackingTargetXml("GenerateGamma", "Gamma", CORE_GATE, SHARED_OUTPUT, SHARED_PACKAGE_PATH),
			PackingTargetXml("GenerateDelta", "Delta", "'$(MSBuildProjectName)' == 'Package.Two' And '$(IsPackable)' == 'true'", SHARED_OUTPUT, SHARED_PACKAGE_PATH)));
		List<NoticeProject> projects =
		[
			new("Package.Other", ["EmbedsAlpha"]),
			new("Package.Core", []),
			new("Package.Plain", []),
			new("Package.Two", []),
		];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindPackedFileViolations(targets, projects);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control: every project is judged, not only the first: a second project that two file-sharing targets match is reported on its
	/// own, and the first stays clean.
	/// </summary>
	[Fact]
	public void FindPackedFileViolations_SecondProjectMatchedByFileSharingTargets_IsReportedForThatProjectOnly()
	{
		// Arrange
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(
			PackingTargetXml("GenerateAlpha", "Alpha", ALPHA_GATE, SHARED_OUTPUT, SHARED_PACKAGE_PATH),
			PackingTargetXml("GenerateGamma", "Gamma", CORE_GATE, SHARED_OUTPUT, SHARED_PACKAGE_PATH)));
		List<NoticeProject> projects = [new("Package.Other", ["EmbedsAlpha"]), new("Package.Core", ["EmbedsAlpha"])];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindPackedFileViolations(targets, projects);

		// Assert
		Assert.Equal(2, violations.Count);
		Assert.All(violations, static violation => Assert.StartsWith("Project 'Package.Core' ", violation, StringComparison.Ordinal));
	}

	/// <summary>
	/// Control: paths that differ only in letter case are the same file on a case-insensitive file system, so they are reported.
	/// </summary>
	[Fact]
	public void FindPackedFileViolations_PathsThatDifferOnlyInCase_AreTheSameFile()
	{
		// Arrange
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(
			PackingTargetXml("GenerateAlpha", "Alpha", ALPHA_GATE, SHARED_OUTPUT, SHARED_PACKAGE_PATH),
			PackingTargetXml("GenerateGamma", "Gamma", CORE_GATE, "OBJ/third-party-notices.MD", "Third-Party-Notices.md")));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindPackedFileViolations(targets, [new NoticeProject("Package.Core", ["EmbedsAlpha"])]);

		// Assert
		Assert.Equal(2, violations.Count);
	}

	/// <summary>
	/// Control: a target that writes no file through the packaging script, or packs nothing, is reported whether or not a project
	/// matches it, because the rule cannot judge what it cannot read and the section would not ship.
	/// </summary>
	[Fact]
	public void FindPackedFileViolations_TargetWithoutAnOutputPathOrAPackedFile_IsReported()
	{
		// Arrange
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(
			"\t<Target Name=\"GenerateNothing\"><Exec Command=\"echo nothing\" /></Target>",
			TargetXml("GenerateUnpacked", "Alpha", ALPHA_GATE)));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindPackedFileViolations(targets, []);

		// Assert
		Assert.Equal(
			[
				"Target 'GenerateNothing' passes no -OutputPath to the packaging script, so the rules cannot tell which file it writes",
				"Target 'GenerateNothing' packs no file (no None item with Pack=\"true\" and a PackagePath), so its section never ships",
				"Target 'GenerateUnpacked' packs no file (no None item with Pack=\"true\" and a PackagePath), so its section never ships",
			],
			violations);
	}

	/// <summary>
	/// Control: two targets that match one project and have no paths at all are reported once each for what they lack and not as
	/// sharing the empty path, so a missing path is never read as a shared one.
	/// </summary>
	[Fact]
	public void FindPackedFileViolations_TwoMatchingTargetsWithoutPaths_AreNotReportedAsSharingThem()
	{
		// Arrange
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(
			"\t<Target Name=\"GenerateFirst\" Condition=\"" + ALPHA_GATE + "\"><Exec Command=\"echo nothing\" /></Target>",
			"\t<Target Name=\"GenerateSecond\" Condition=\"" + CORE_GATE + "\"><Exec Command=\"echo nothing\" /></Target>"));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindPackedFileViolations(targets, [new NoticeProject("Package.Core", ["EmbedsAlpha"])]);

		// Assert
		Assert.Equal(4, violations.Count);
		Assert.All(violations, static violation => Assert.StartsWith("Target 'Generate", violation, StringComparison.Ordinal));
	}

	/// <summary>
	/// Control: a clause that the rule does not model never excludes a project: an <c>Or</c> leaves the condition unprovable, and a
	/// function such as <c>Exists</c> says nothing about the project name. A target gated that way is taken to match a project that
	/// another target also matches, so the sharing is reported.
	/// </summary>
	/// <param name="condition">The condition of the single-package target.</param>
	[Theory]
	[InlineData("'$(MSBuildProjectName)' == 'Package.Elsewhere' Or '$(IsPackable)' == 'true'")]
	[InlineData("Exists('$(MSBuildProjectDirectory)/notice.txt')")]
	[InlineData("'$(MSBuildProjectName)'.StartsWith('Package.') And '$(IsPackable)' == 'true'")]
	[InlineData("'$(IsPackable)' == 'true' Or '$(MSBuildProjectName)' == 'X' And '$(MSBuildProjectName)' != 'Package.Core'")]
	public void FindPackedFileViolations_ConditionTheRuleDoesNotModel_DoesNotExcludeTheProject(string condition)
	{
		// Arrange
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(
			PackingTargetXml("GenerateAlpha", "Alpha", ALPHA_GATE, SHARED_OUTPUT, SHARED_PACKAGE_PATH),
			PackingTargetXml("GenerateGamma", "Gamma", condition, SHARED_OUTPUT, SHARED_PACKAGE_PATH)));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindPackedFileViolations(targets, [new NoticeProject("Package.Core", ["EmbedsAlpha"])]);

		// Assert
		Assert.Equal(2, violations.Count);
	}

	/// <summary>
	/// Control: a <c>!=</c> clause excludes the project it names, and a comparison ignores letter case the way MSBuild does, in the
	/// name of the project and in the value of a property.
	/// </summary>
	/// <param name="condition">The condition of the single-package target.</param>
	/// <param name="projectName">The name of the project that also has the family property.</param>
	/// <param name="matched">Whether the target matches the project, so that the two targets are judged together.</param>
	[Theory]
	[InlineData("'$(MSBuildProjectName)' != 'Package.Core' And '$(IsPackable)' == 'true'", "Package.Core", false)]
	[InlineData("'$(MSBuildProjectName)' != 'Package.Core' And '$(IsPackable)' == 'true'", "Package.Other", true)]
	[InlineData("'$(MSBuildProjectName)' == 'package.core' And '$(IsPackable)' == 'true'", "Package.Core", true)]
	[InlineData("'$(EmbedsAlpha)' == 'TRUE' And '$(IsPackable)' == 'true'", "Package.Core", true)]
	[InlineData("'$(embedsalpha)' == 'true' And '$(IsPackable)' == 'true'", "Package.Core", true)]
	[InlineData("'$(msbuildprojectname)' == 'Package.Core' And '$(IsPackable)' == 'true'", "Package.Core", true)]
	[InlineData("'$(EmbedsAlpha)' == 'false' And '$(IsPackable)' == 'true'", "Package.Core", false)]
	[InlineData("'$(IsPackable)' == 'false'", "Package.Core", false)]
	public void FindPackedFileViolations_EqualityClauses_DecideWhichProjectsAreJudgedTogether(string condition, string projectName, bool matched)
	{
		// Arrange
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(
			PackingTargetXml("GenerateAlpha", "Alpha", ALPHA_GATE, SHARED_OUTPUT, SHARED_PACKAGE_PATH),
			PackingTargetXml("GenerateGamma", "Gamma", condition, SHARED_OUTPUT, SHARED_PACKAGE_PATH)));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindPackedFileViolations(targets, [new NoticeProject(projectName, ["EmbedsAlpha"])]);

		// Assert
		Assert.Equal(matched ? 2 : 0, violations.Count);
	}

	/// <summary>
	/// Control: a target without a condition matches every project, so it is judged together with each target that also matches.
	/// </summary>
	[Fact]
	public void FindPackedFileViolations_TargetWithoutACondition_MatchesEveryProject()
	{
		// Arrange
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(
			PackingTargetXml("GenerateAlpha", "Alpha", ALPHA_GATE, SHARED_OUTPUT, SHARED_PACKAGE_PATH),
			PackingTargetXml("GenerateEverywhere", "Gamma", string.Empty, SHARED_OUTPUT, SHARED_PACKAGE_PATH)));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindPackedFileViolations(targets, [new NoticeProject("Package.Any", ["EmbedsAlpha"])]);

		// Assert
		Assert.Equal(2, violations.Count);
	}

	/// <summary>
	/// Control: a project file is read as its name, from the file name, and the properties it sets to true in a property group without
	/// a condition, in any letter case of the value and once each however often it is set; a property set to something else, or inside a
	/// conditional group, is left out.
	/// </summary>
	[Fact]
	public void ReadProjects_ProjectFile_GivesItsNameAndItsPlainTrueProperties()
	{
		// Arrange
		string text = "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><UseAlpha>true</UseAlpha><Other>false</Other><Third>True</Third><Name>Plain</Name></PropertyGroup><PropertyGroup><UseAlpha>true</UseAlpha></PropertyGroup><PropertyGroup Condition=\"'$(Configuration)' == 'Release'\"><Conditional>true</Conditional></PropertyGroup></Project>";

		// Act
		List<NoticeProject> projects = ThirdPartyNoticeRules.ReadProjects([("src/pack/Package.One.csproj", text)], []);

		// Assert
		NoticeProject project = Assert.Single(projects);
		Assert.Equal("Package.One", project.Name);
		Assert.Equal(["UseAlpha", "Third"], project.TrueProperties);
	}

	/// <summary>
	/// Control: a project whose <c>templates</c> folder holds the tracked version file is a member of the vendored templates family,
	/// and a version file of another project does not make it one.
	/// </summary>
	[Fact]
	public void ReadProjects_ProjectWithTheVersionFileBelowItsTemplatesFolder_IsAMemberOfTheVendoredFamily()
	{
		// Arrange
		const string TEXT = "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><Description>x</Description></PropertyGroup></Project>";
		string[] tracked = ["src/one/templates/NTC_TEMPLATES_VERSION", "src/three/templates/other.txt", "src/four/NTC_TEMPLATES_VERSION"];

		// Act
		List<NoticeProject> projects = ThirdPartyNoticeRules.ReadProjects([("src/one/One.csproj", TEXT), ("src/two/Two.csproj", TEXT), ("src/three/Three.csproj", TEXT), ("src/four/Four.csproj", TEXT)], tracked);

		// Assert
		Assert.Equal(["One", "Two", "Three", "Four"], projects.Select(static project => project.Name));
		Assert.Equal(["EmbedsVendoredTemplates"], projects[0].TrueProperties);
		Assert.Empty(projects[1].TrueProperties);
		Assert.Empty(projects[2].TrueProperties);
		Assert.Empty(projects[3].TrueProperties);
	}

	/// <summary>
	/// Control: a project that opts out of packing is left out, because it ships no notice, and a project that sets the property to
	/// true stays.
	/// </summary>
	[Fact]
	public void ReadProjects_ProjectThatIsNotPackable_IsLeftOut()
	{
		// Arrange
		const string OFF = "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><IsPackable>false</IsPackable></PropertyGroup></Project>";
		const string ON = "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><IsPackable>true</IsPackable></PropertyGroup></Project>";

		// Act
		List<NoticeProject> projects = ThirdPartyNoticeRules.ReadProjects([("src/a/Off.csproj", OFF), ("src/b/On.csproj", ON)], []);

		// Assert
		NoticeProject project = Assert.Single(projects);
		Assert.Equal("On", project.Name);
	}

	/// <summary>
	/// Control (positive): a notice that one package owns, whose target is gated on the name of that package alone, is accepted, and
	/// the name is compared without regard to case, as MSBuild compares it.
	/// </summary>
	/// <param name="gate">The condition of the target of the owned notice.</param>
	[Theory]
	[InlineData("'$(MSBuildProjectName)' == 'Package.Owner' And '$(IsPackable)' == 'true'")]
	[InlineData("'$(IsPackable)' == 'true' And '$(MSBuildProjectName)' == 'Package.Owner'")]
	[InlineData("'$(msbuildprojectname)' == 'package.owner'")]
	public void FindOwnerViolations_TargetGatedOnTheOwnerAlone_ReportsNothing(string gate)
	{
		// Arrange
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(TargetXml("GenerateGamma", "Gamma", gate)));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindOwnerViolations(targets, [new NoticeOwner("Gamma", "Package.Owner")]);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control (negative): a notice that stays with the package that held the code before, while another package owns the code now, is
	/// reported: the target is gated on the old package and not on the owner.
	/// </summary>
	[Fact]
	public void FindOwnerViolations_NoticeLeftOnAnotherPackage_IsReported()
	{
		// Arrange
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(TargetXml("GenerateGamma", "Gamma", CORE_GATE)));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindOwnerViolations(targets, [new NoticeOwner("Gamma", "Package.Owner")]);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Equal("Target 'GenerateGamma' packs the notice 'Gamma' and is gated on 'Package.Core', but the package that owns the notice is 'Package.Owner': gate the target on that project name alone, with And clauses only", violation);
	}

	/// <summary>
	/// Control: a notice that the owner ships and the old package still ships through a second target is reported for the second
	/// target only, so the owner's target stays clean.
	/// </summary>
	[Fact]
	public void FindOwnerViolations_NoticeStillShippedByTheOldPackageBesideTheOwner_IsReportedForTheOldPackage()
	{
		// Arrange
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(
			TargetXml("GenerateGammaOwner", "Gamma", OWNER_GATE),
			TargetXml("GenerateGammaOld", "Gamma", CORE_GATE)));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindOwnerViolations(targets, [new NoticeOwner("Gamma", "Package.Owner")]);

		// Assert
		string violation = Assert.Single(violations);
		Assert.StartsWith("Target 'GenerateGammaOld' packs the notice 'Gamma' and is gated on 'Package.Core'", violation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: a notice that a package owns but no target packs is reported, because the owner would ship it to nobody.
	/// </summary>
	[Fact]
	public void FindOwnerViolations_OwnedNoticeWithoutATarget_IsReported()
	{
		// Arrange
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(TargetXml("GenerateAlpha", "Alpha", ALPHA_GATE)));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindOwnerViolations(targets, [new NoticeOwner("Gamma", "Package.Owner")]);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Equal("Notice 'Gamma' has no target in build/PackageThirdPartyNotices.targets, but the package 'Package.Owner' owns it", violation);
	}

	/// <summary>
	/// Control: a target of an owned notice that is gated on a family property and names no project, one that names the owner and another
	/// project, and one that joins its clauses with <c>Or</c> are all reported, because none of them limits the notice to the owner.
	/// </summary>
	/// <param name="gate">The condition of the target of the owned notice.</param>
	/// <param name="gated">What the message says the target is gated on.</param>
	[Theory]
	[InlineData("'$(EmbedsAlpha)' == 'true' And '$(IsPackable)' == 'true'", "on no project name")]
	[InlineData("", "on no project name")]
	[InlineData("'$(MSBuildProjectName)' == 'Package.Owner' And '$(MSBuildProjectName)' == 'Package.Core'", "on 'Package.Owner', 'Package.Core'")]
	[InlineData("'$(MSBuildProjectName)' == 'Package.Owner' Or '$(IsPackable)' == 'true'", "on 'Package.Owner'")]
	public void FindOwnerViolations_TargetThatDoesNotLimitTheNoticeToTheOwner_IsReported(string gate, string gated)
	{
		// Arrange
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(TargetXml("GenerateGamma", "Gamma", gate)));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindOwnerViolations(targets, [new NoticeOwner("Gamma", "Package.Owner")]);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Contains($"and is gated {gated}, but the package that owns the notice is 'Package.Owner'", violation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: every owned notice is judged, not only the first: the second owner's target, gated on another package, is reported on its
	/// own, and the first stays clean.
	/// </summary>
	[Fact]
	public void FindOwnerViolations_SecondOwnedNoticeOnAnotherPackage_IsReportedForThatNoticeOnly()
	{
		// Arrange
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(
			TargetXml("GenerateGamma", "Gamma", OWNER_GATE),
			TargetXml("GenerateDelta", "Delta", CORE_GATE)));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindOwnerViolations(targets, [new NoticeOwner("Gamma", "Package.Owner"), new NoticeOwner("Delta", "Package.Two")]);

		// Assert
		string violation = Assert.Single(violations);
		Assert.StartsWith("Target 'GenerateDelta' packs the notice 'Delta'", violation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: with no owned notice the rule judges nothing, whatever the targets say.
	/// </summary>
	[Fact]
	public void FindOwnerViolations_WithoutOwnedNotices_ReportsNothing()
	{
		// Arrange
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(TargetXml("GenerateGamma", "Gamma", CORE_GATE)));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindOwnerViolations(targets, []);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control: the condition of a target is read as the file writes it, and a target without one has an empty condition.
	/// </summary>
	[Fact]
	public void ParseTargets_Condition_IsReadAndDefaultsToEmpty()
	{
		// Arrange
		string xml = TargetsXml(TargetXml("GenerateAlpha", "Alpha", ALPHA_GATE), TargetXml("GenerateBeta", "Beta"));

		// Act
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(xml);

		// Assert
		Assert.Equal("'$(EmbedsAlpha)' == 'true' And '$(IsPackable)' == 'true'", targets[0].Condition);
		Assert.Equal(string.Empty, targets[1].Condition);
	}

	/// <summary>
	/// Control (positive): a conformance project that lists the folder and bakes the item list is accepted, whichever way the
	/// include path writes its separators and its relative segments, because the path is resolved against the folder of the project.
	/// </summary>
	/// <param name="include">The include path of the item.</param>
	[Theory]
	[InlineData(@"..\..\src\alpha\templates")]
	[InlineData("../../src/alpha/templates")]
	[InlineData("../../src/./alpha/templates")]
	[InlineData("../group/../../src/alpha/templates")]
	public void FindConformanceWiringViolations_ProjectListingTheFolderAndBakingTheList_ReportsNothing(string include)
	{
		// Arrange
		string[] folders = ["src/alpha/templates"];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindConformanceWiringViolations(folders, [("test/group/Alpha.Tests.csproj", ConformanceProject([include]))]);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control: a project that lists none of the folders, or only some, is reported with each folder it misses.
	/// </summary>
	[Fact]
	public void FindConformanceWiringViolations_ProjectMissingAFolder_IsReported()
	{
		// Arrange
		string[] folders = ["src/alpha/templates", "src/beta/templates"];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindConformanceWiringViolations(folders, [("test/group/Alpha.Tests.csproj", ConformanceProject([@"..\..\src\alpha\templates"]))]);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Contains("Project 'test/group/Alpha.Tests.csproj' does not list the vendored template folder 'src/beta/templates' as a VendoredTemplateFolder item", violation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: a project that lists a folder the list of vendored template folders does not name is reported, so a conformance
	/// project cannot read a folder that has no pinned hash.
	/// </summary>
	[Fact]
	public void FindConformanceWiringViolations_ProjectListingAnUnknownFolder_IsReported()
	{
		// Arrange
		string[] folders = ["src/alpha/templates"];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindConformanceWiringViolations(folders, [("test/group/Alpha.Tests.csproj", ConformanceProject([@"..\..\src\alpha\templates", @"..\..\src\zeta\templates"]))]);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Contains("Project 'test/group/Alpha.Tests.csproj' lists the folder 'src/zeta/templates' as a VendoredTemplateFolder item, which the list of vendored template folders does not name", violation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: an include path of the wrong depth names another folder and is reported twice, as the folder it resolves to and as
	/// the listed folder it misses: too shallow, above the repository root (by one folder and by two), and not relative to the project.
	/// </summary>
	/// <param name="include">The include path of the item.</param>
	/// <param name="resolved">The repository-relative folder that the path resolves to from <c>test/group</c>.</param>
	[Theory]
	[InlineData(@"..\src\alpha\templates", "test/src/alpha/templates")]
	[InlineData(@"..\..\..\src\alpha\templates", "../src/alpha/templates")]
	[InlineData(@"..\..\..\..\src\alpha\templates", "../../src/alpha/templates")]
	[InlineData("src/alpha/templates", "test/group/src/alpha/templates")]
	public void FindConformanceWiringViolations_IncludeOfTheWrongDepth_IsReported(string include, string resolved)
	{
		// Arrange
		string[] folders = ["src/alpha/templates"];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindConformanceWiringViolations(folders, [("test/group/Alpha.Tests.csproj", ConformanceProject([include]))]);

		// Assert
		Assert.Equal(2, violations.Count);
		Assert.Contains("Project 'test/group/Alpha.Tests.csproj' does not list the vendored template folder 'src/alpha/templates' as a VendoredTemplateFolder item", violations[0], StringComparison.Ordinal);
		Assert.Contains($"Project 'test/group/Alpha.Tests.csproj' lists the folder '{resolved}' as a VendoredTemplateFolder item", violations[1], StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: a project that bakes the key from a hand-written path instead of its item list, in another form of the item list (another
	/// separator or transform, extra text, another item), that bakes another key, or that does not bake at all is reported, because the
	/// readers split the one form and a second folder added to the item list would otherwise never reach the assembly.
	/// </summary>
	/// <param name="attribute">The text of the assembly attribute item; empty for none.</param>
	[Theory]
	[InlineData("<AssemblyAttribute Include=\"System.Reflection.AssemblyMetadataAttribute\"><_Parameter1>TextExtractBundleDirectory</_Parameter1><_Parameter2>$([System.IO.Path]::GetFullPath('..\\..\\src\\alpha\\templates'))</_Parameter2></AssemblyAttribute>")]
	[InlineData("<AssemblyAttribute Include=\"System.Reflection.AssemblyMetadataAttribute\"><_Parameter1>OtherDirectory</_Parameter1><_Parameter2>@(VendoredTemplateFolder->'%(FullPath)', ';')</_Parameter2></AssemblyAttribute>")]
	[InlineData("<AssemblyAttribute Include=\"System.Reflection.AssemblyMetadataAttribute\"><_Parameter1>TextExtractBundleDirectory</_Parameter1><_Parameter2>@(VendoredTemplateFolder->'%(FullPath)', ',')</_Parameter2></AssemblyAttribute>")]
	[InlineData("<AssemblyAttribute Include=\"System.Reflection.AssemblyMetadataAttribute\"><_Parameter1>TextExtractBundleDirectory</_Parameter1><_Parameter2>@(VendoredTemplateFolder->'%(FullPath)', '; ')</_Parameter2></AssemblyAttribute>")]
	[InlineData("<AssemblyAttribute Include=\"System.Reflection.AssemblyMetadataAttribute\"><_Parameter1>TextExtractBundleDirectory</_Parameter1><_Parameter2>@(VendoredTemplateFolder->'%(Identity)', ';')</_Parameter2></AssemblyAttribute>")]
	[InlineData("<AssemblyAttribute Include=\"System.Reflection.AssemblyMetadataAttribute\"><_Parameter1>TextExtractBundleDirectory</_Parameter1><_Parameter2>@(VendoredTemplateFolder)</_Parameter2></AssemblyAttribute>")]
	[InlineData("<AssemblyAttribute Include=\"System.Reflection.AssemblyMetadataAttribute\"><_Parameter1>TextExtractBundleDirectory</_Parameter1><_Parameter2>@(VendoredTemplateFolder->'%(FullPath)', ';');/extra</_Parameter2></AssemblyAttribute>")]
	[InlineData("<AssemblyAttribute Include=\"System.Reflection.AssemblyMetadataAttribute\"><_Parameter1>TextExtractBundleDirectory</_Parameter1><_Parameter2>@(OtherFolder->'%(FullPath)', ';')</_Parameter2></AssemblyAttribute>")]
	[InlineData("")]
	public void FindConformanceWiringViolations_ProjectNotBakingTheItemList_IsReported(string attribute)
	{
		// Arrange
		string[] folders = ["src/alpha/templates"];
		string project = "<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup><VendoredTemplateFolder Include=\"..\\..\\src\\alpha\\templates\" /></ItemGroup><ItemGroup>" + attribute + "</ItemGroup></Project>";

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindConformanceWiringViolations(folders, [("test/group/Alpha.Tests.csproj", project)]);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Contains("Project 'test/group/Alpha.Tests.csproj' does not bake 'TextExtractBundleDirectory' from its VendoredTemplateFolder items", violation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: every project is judged on its own, and the folders of one project do not excuse another.
	/// </summary>
	[Fact]
	public void FindConformanceWiringViolations_TwoProjects_AreJudgedSeparately()
	{
		// Arrange
		string[] folders = ["src/alpha/templates"];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindConformanceWiringViolations(
			folders,
			[("test/group/One.Tests.csproj", ConformanceProject([@"..\..\src\alpha\templates"])), ("test/group/Two.Tests.csproj", ConformanceProject([]))]);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Contains("Project 'test/group/Two.Tests.csproj' does not list the vendored template folder 'src/alpha/templates'", violation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control (positive): the sample has the headings the sample says it has, and a targets file of the right shape agrees with
	/// it, so the reports below are caused by the one change made to the sample.
	/// </summary>
	[Fact]
	public void FindConsistencyViolations_OfASampleOfTheRightShape_ReportsNothing()
	{
		// Arrange
		List<string> headings = ThirdPartyNoticeRules.ParseHeadings(Notices());
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(TargetXml("GenerateAlpha", "Alpha"), TargetXml("GenerateBeta", "Beta")));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindConsistencyViolations(headings, targets);

		// Assert
		Assert.Equal(["Alpha", "Beta", REPOSITORY_ONLY_HEADING], headings);
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control: a heading inside an HTML comment, which may span lines, is not a heading, the way the packaging script strips
	/// comments before it looks for headings.
	/// </summary>
	[Fact]
	public void ParseHeadings_HeadingInsideAComment_IsNotAHeading()
	{
		// Arrange
		string text = Notices();

		// Act
		List<string> headings = ThirdPartyNoticeRules.ParseHeadings(text);

		// Assert
		Assert.Contains("## A heading inside a comment is not a section", text, StringComparison.Ordinal);
		Assert.DoesNotContain(headings, static heading => heading.Contains("inside a comment", StringComparison.Ordinal));
	}

	/// <summary>
	/// Control: a <c>### </c> line is a subsection of the section above it, not a heading.
	/// </summary>
	[Fact]
	public void ParseHeadings_SubsectionLine_IsNotAHeading()
	{
		// Arrange
		string text = Notices();

		// Act
		List<string> headings = ThirdPartyNoticeRules.ParseHeadings(text);

		// Assert
		Assert.Contains("### Alpha details", text, StringComparison.Ordinal);
		Assert.DoesNotContain(headings, static heading => heading.Contains("details", StringComparison.Ordinal));
		Assert.Equal(3, headings.Count);
	}

	/// <summary>
	/// Control: a file with Windows line endings yields headings without a carriage return, as the real file may have them.
	/// </summary>
	[Fact]
	public void ParseHeadings_TextWithCarriageReturns_YieldsCleanHeadings()
	{
		// Arrange
		string text = string.Join("\r\n", _noticesLines);

		// Act
		List<string> headings = ThirdPartyNoticeRules.ParseHeadings(text);

		// Assert
		Assert.Equal(["Alpha", "Beta", REPOSITORY_ONLY_HEADING], headings);
	}

	/// <summary>
	/// Control: the quotes of the command are XML entities in the file and the parser decodes them, so the heading that a target
	/// extracts is the heading text, with its parentheses and spaces, and not the entity text.
	/// </summary>
	[Fact]
	public void ParseTargets_QuotedHeading_IsDecoded()
	{
		// Arrange
		string xml = TargetsXml(TargetXml("GenerateAlpha", "Alpha"), TargetXml("GenerateFull", "Full name (with parentheses)"));

		// Act
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(xml);

		// Assert
		Assert.Contains("&quot;", xml, StringComparison.Ordinal);
		Assert.Equal(["GenerateAlpha", "GenerateFull"], targets.Select(static target => target.Name));
		Assert.Equal(["Alpha"], targets[0].Headings);
		Assert.Equal(["Full name (with parentheses)"], targets[1].Headings);
	}

	/// <summary>
	/// Control: a packaged section that no target extracts is reported with its heading, because the package would ship without
	/// its notice.
	/// </summary>
	[Fact]
	public void FindConsistencyViolations_PackagedHeadingWithoutTarget_IsReported()
	{
		// Arrange
		List<string> headings = ThirdPartyNoticeRules.ParseHeadings(Notices());
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(TargetXml("GenerateAlpha", "Alpha")));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindConsistencyViolations(headings, targets);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Contains("Packaged section 'Beta' has no target", violation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: a target that extracts a heading the notices file does not have is reported, because the pack build would fail.
	/// </summary>
	[Fact]
	public void FindConsistencyViolations_TargetForMissingHeading_IsReported()
	{
		// Arrange
		List<string> headings = ThirdPartyNoticeRules.ParseHeadings(Notices());
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(TargetXml("GenerateAlpha", "Alpha"), TargetXml("GenerateBeta", "Beta"), TargetXml("GenerateDelta", "Delta")));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindConsistencyViolations(headings, targets);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Contains("Target 'GenerateDelta' extracts 'Delta', which is not a heading", violation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: a target whose heading differs from the heading of the notices file only in case is a target for a missing
	/// heading, because the script matches the heading exactly.
	/// </summary>
	[Fact]
	public void FindConsistencyViolations_TargetWithHeadingInAnotherCase_IsReported()
	{
		// Arrange
		List<string> headings = ThirdPartyNoticeRules.ParseHeadings(Notices());
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(TargetXml("GenerateAlpha", "ALPHA"), TargetXml("GenerateBeta", "Beta")));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindConsistencyViolations(headings, targets);

		// Assert
		Assert.Contains(violations, static violation => violation.Contains("Target 'GenerateAlpha' extracts 'ALPHA', which is not a heading", StringComparison.Ordinal));
		Assert.Contains(violations, static violation => violation.Contains("Packaged section 'Alpha' has no target", StringComparison.Ordinal));
	}

	/// <summary>
	/// Control: a target for a repository-only section is reported, because that section describes files that never ship.
	/// </summary>
	[Fact]
	public void FindConsistencyViolations_TargetForRepositoryOnlyHeading_IsReported()
	{
		// Arrange
		List<string> headings = ThirdPartyNoticeRules.ParseHeadings(Notices());
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(
			TargetsXml(TargetXml("GenerateAlpha", "Alpha"), TargetXml("GenerateBeta", "Beta"), TargetXml("GenerateGamma", REPOSITORY_ONLY_HEADING)));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindConsistencyViolations(headings, targets);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Contains("Target 'GenerateGamma'", violation, StringComparison.Ordinal);
		Assert.Contains("repository-only section", violation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: a repository-only section without a target is correct, so the rule does not demand a target for every section.
	/// </summary>
	[Fact]
	public void FindConsistencyViolations_RepositoryOnlyHeadingWithoutTarget_IsAccepted()
	{
		// Arrange
		List<string> headings = ["Alpha", REPOSITORY_ONLY_HEADING, "Other fixtures (repository only)"];
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(TargetXml("GenerateAlpha", "Alpha")));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindConsistencyViolations(headings, targets);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control: a heading that occurs twice is reported, because the packaging script fails on an ambiguous heading.
	/// </summary>
	[Fact]
	public void FindConsistencyViolations_DuplicatedHeading_IsReported()
	{
		// Arrange
		string text = Notices() + "\n\n## Alpha\n\nA second section with the heading of the first.";
		List<string> headings = ThirdPartyNoticeRules.ParseHeadings(text);
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(TargetXml("GenerateAlpha", "Alpha"), TargetXml("GenerateBeta", "Beta")));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindConsistencyViolations(headings, targets);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Contains("Section 'Alpha' appears 2 times", violation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: two targets that extract the same heading are reported with both names, because a section needs exactly one.
	/// </summary>
	[Fact]
	public void FindConsistencyViolations_TwoTargetsWithTheSameHeading_AreReported()
	{
		// Arrange
		List<string> headings = ThirdPartyNoticeRules.ParseHeadings(Notices());
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(
			TargetsXml(TargetXml("GenerateAlpha", "Alpha"), TargetXml("GenerateAlphaAgain", "Alpha"), TargetXml("GenerateBeta", "Beta")));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindConsistencyViolations(headings, targets);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Contains("Section 'Alpha' is extracted by 2 targets", violation, StringComparison.Ordinal);
		Assert.Contains("GenerateAlpha, GenerateAlphaAgain", violation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: a target whose command has no <c>-SectionHeading</c> argument is reported, because it would pack nothing useful.
	/// </summary>
	[Fact]
	public void FindConsistencyViolations_TargetWithoutSectionHeading_IsReported()
	{
		// Arrange
		string withoutHeading = "<Target Name=\"GenerateNothing\"><Exec Command=\"pwsh -NoProfile -File &quot;script.ps1&quot;\" /></Target>";
		List<string> headings = ThirdPartyNoticeRules.ParseHeadings(Notices());
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(TargetXml("GenerateAlpha", "Alpha"), TargetXml("GenerateBeta", "Beta"), withoutHeading));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindConsistencyViolations(headings, targets);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Contains("Target 'GenerateNothing' extracts no section heading", violation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: a target that extracts two headings is reported, because a package carries the notice of one section.
	/// </summary>
	[Fact]
	public void FindConsistencyViolations_TargetWithTwoSectionHeadings_IsReported()
	{
		// Arrange
		string withTwo = "<Target Name=\"GenerateBoth\"><Exec Command=\"pwsh -File &quot;s.ps1&quot; -SectionHeading &quot;Alpha&quot; -SectionHeading &quot;Beta&quot;\" /></Target>";
		List<string> headings = ThirdPartyNoticeRules.ParseHeadings(Notices());
		List<NoticeTarget> targets = ThirdPartyNoticeRules.ParseTargets(TargetsXml(withTwo));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindConsistencyViolations(headings, targets);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Contains("Target 'GenerateBoth' extracts 2 section headings", violation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: a planted provenance line is reported, with its path, one-based line number and trimmed text, when no heading
	/// mentions the product.
	/// </summary>
	[Fact]
	public void FindSourceViolations_ProvenanceOfAProductWithoutHeading_IsReported()
	{
		// Arrange
		List<string> headings = ["Alpha", "Beta"];
		List<(string Path, string Text)> sources = [("src/Example.cs", "// Ported from napalm.")];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindSourceViolations(headings, sources);

		// Assert
		Assert.Equal(["src/Example.cs:1: // Ported from napalm."], violations);
	}

	/// <summary>
	/// Control: the same line is fine when a heading mentions the product, because the notice exists.
	/// </summary>
	[Fact]
	public void FindSourceViolations_ProvenanceOfAProductWithHeading_IsAccepted()
	{
		// Arrange
		List<string> headings = ["Alpha", "napalm"];
		List<(string Path, string Text)> sources = [("src/Example.cs", "// Ported from napalm.")];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindSourceViolations(headings, sources);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control: a heading that merely contains the product name, in any case, covers the product.
	/// </summary>
	[Fact]
	public void FindSourceViolations_HeadingContainingTheProductInAnotherCase_CoversTheProduct()
	{
		// Arrange
		List<string> headings = ["Notice for NaPalm drivers (version 4)"];
		List<(string Path, string Text)> sources = [("src/Example.cs", "// Reimplemented from napalm.")];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindSourceViolations(headings, sources);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control: a line that names the product without one of the phrases is fine, because it states no provenance.
	/// </summary>
	[Fact]
	public void FindSourceViolations_LineNamingTheProductWithoutAPhrase_IsAccepted()
	{
		// Arrange
		List<string> headings = ["Alpha"];
		List<(string Path, string Text)> sources = [("src/Example.cs", "// Uses the napalm conventions for the prompt.\n// A textfsm style template is parsed here.")];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindSourceViolations(headings, sources);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control: a product that comes before the phrase on the line is fine, because the phrase must be followed by the product.
	/// </summary>
	[Fact]
	public void FindSourceViolations_ProductBeforeThePhrase_IsAccepted()
	{
		// Arrange
		List<string> headings = ["Alpha"];
		List<(string Path, string Text)> sources = [("src/Example.cs", "// napalm is one of the sources; the loop is ported from elsewhere.")];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindSourceViolations(headings, sources);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control: a phrase and a product in another case are still a violation, because the check does not depend on how the comment
	/// is capitalised.
	/// </summary>
	[Fact]
	public void FindSourceViolations_ProvenanceInAnotherCase_IsStillReported()
	{
		// Arrange
		List<string> headings = ["Alpha"];
		List<(string Path, string Text)> sources = [("src/Example.cs", "// TRANSLATED FROM NaPalm 4.8\n// derived FROM TextFSM")];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindSourceViolations(headings, sources);

		// Assert
		Assert.Equal(["src/Example.cs:1: // TRANSLATED FROM NaPalm 4.8", "src/Example.cs:2: // derived FROM TextFSM"], violations);
	}

	/// <summary>
	/// Control: each of the four original phrases is recognised, a violation names the line it is on in a file with Windows line
	/// endings, and a covered product is not reported while an uncovered one in the same file is. The later phrases have their own
	/// controls.
	/// </summary>
	[Fact]
	public void FindSourceViolations_EveryPhrase_IsRecognisedOnItsLine()
	{
		// Arrange
		List<string> headings = ["napalm"];
		string text = string.Join(
			"\r\n",
			"namespace Example;",
			"\t// ported from textfsm",
			"\t// translated from textfsm",
			"\t// derived from napalm, which has a notice",
			"\t// derived from textfsm",
			"\t// reimplemented from textfsm");
		List<(string Path, string Text)> sources = [("src/Example.cs", text)];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindSourceViolations(headings, sources);

		// Assert
		Assert.Equal(
			[
				"src/Example.cs:2: // ported from textfsm",
				"src/Example.cs:3: // translated from textfsm",
				"src/Example.cs:5: // derived from textfsm",
				"src/Example.cs:6: // reimplemented from textfsm",
			],
			violations);
	}

	/// <summary>
	/// Control: the quoted text of a violation is cut to 120 characters, so a long line does not flood the failure message.
	/// </summary>
	[Fact]
	public void FindSourceViolations_LongLine_IsCutTo120Characters()
	{
		// Arrange
		string line = "// ported from napalm " + new string('x', 200);
		List<(string Path, string Text)> sources = [("src/Example.cs", line)];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindSourceViolations([], sources);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Equal("src/Example.cs:1: " + line[..120], violation);
	}

	/// <summary>
	/// Control: the source rule reads the folders and file types it names, in any case of the extension, and no other file.
	/// </summary>
	/// <param name="path">The repository-relative path.</param>
	[Theory]
	[InlineData("src/nettiller/Core/NetTillerClient.cs")]
	[InlineData("src/nettiller/Core/NetTiller.Core.csproj")]
	[InlineData("src/nettiller/Core/appsettings.json")]
	[InlineData("test/nettiller/Core/NetTillerClientTests.cs")]
	[InlineData("test/architecture/OtherRules.cs")]
	[InlineData("docs/nettiller.md")]
	[InlineData("docs/workflow/README.md")]
	[InlineData("samples/Web/Program.cs")]
	[InlineData("samples/Web/appsettings.json")]
	[InlineData("scripts/pwsh/Validate-FileFormat.ps1")]
	[InlineData("scripts/pwsh/Tools.psm1")]
	[InlineData("build/Project.props")]
	[InlineData("build/PackageThirdPartyNotices.targets")]
	[InlineData("build/Example.XML")]
	[InlineData("src/nettiller/Core/pipeline.yaml")]
	[InlineData("test/nettiller/Core/pipeline.yml")]
	[InlineData("src/nettiller/Core/schema.sql")]
	[InlineData("src/nettiller/Core/schema.pgsql")]
	public void IsScannedSource_FileOfAScannedFolderAndType_IsScanned(string path)
	{
		// Arrange
		// Act
		bool isScanned = ThirdPartyNoticeRules.IsScannedSource(path);

		// Assert
		Assert.True(isScanned);
	}

	/// <summary>
	/// Control: a file outside the scanned folders, of another type, below a look-alike folder, or in a checkout nested in another
	/// folder is not scanned.
	/// </summary>
	/// <param name="path">The repository-relative path.</param>
	[Theory]
	[InlineData("README.md")]
	[InlineData("CLAUDE.md")]
	[InlineData("src/nettiller/Core/logo.png")]
	[InlineData("src/nettiller/Drivers/Cisco/templates/cisco_ios_show_version.textextract")]
	[InlineData("docs/images/diagram.svg")]
	[InlineData("srcs/Example.cs")]
	[InlineData("docsold/guide.md")]
	[InlineData("scripts-old/Tool.ps1")]
	[InlineData("worktrees/lane/src/Example.cs")]
	[InlineData("plans/example-plan/README.md")]
	[InlineData("Example.cs")]
	[InlineData("THIRD-PARTY-NOTICES.md")]
	[InlineData("database/postgresql/core/schema.sql")]
	[InlineData("database/postgresql/core/schema.pgsql")]
	[InlineData(".github/workflows/build-and-publish.yml")]
	public void IsScannedSource_FileOutsideTheScannedFoldersAndTypes_IsNotScanned(string path)
	{
		// Arrange
		// Act
		bool isScanned = ThirdPartyNoticeRules.IsScannedSource(path);

		// Assert
		Assert.False(isScanned);
	}

	/// <summary>
	/// Control: the rule scans the six folders and the text file types that the notice policy names, so a dropped folder or type
	/// turns the suite red.
	/// </summary>
	[Fact]
	public void ScannedFoldersAndExtensions_NameTheSixFoldersAndTheTextFileTypes()
	{
		// Arrange
		// Act
		List<string> folders = [.. ThirdPartyNoticeRules.ScannedFolders];
		List<string> extensions = [.. ThirdPartyNoticeRules.ScannedExtensions];

		// Assert
		Assert.Equal(["src", "test", "docs", "samples", "scripts", "build"], folders);
		Assert.Equal([".cs", ".md", ".ps1", ".psm1", ".csproj", ".props", ".targets", ".yml", ".yaml", ".json", ".sql", ".pgsql", ".xml"], extensions);
	}

	/// <summary>
	/// Control: a provenance line is reported in each scanned folder and file type, with the path of the file it is in.
	/// </summary>
	/// <param name="path">The repository-relative path of a scanned file.</param>
	[Theory]
	[InlineData("src/nettiller/Core/Example.cs")]
	[InlineData("test/nettiller/Core/ExampleTests.cs")]
	[InlineData("test/architecture/OtherRules.cs")]
	[InlineData("docs/guide.md")]
	[InlineData("samples/Web/Program.cs")]
	[InlineData("scripts/pwsh/Tool.ps1")]
	[InlineData("scripts/pwsh/Tool.psm1")]
	[InlineData("build/Example.targets")]
	[InlineData("build/Example.props")]
	[InlineData("src/nettiller/Core/Example.csproj")]
	[InlineData("src/nettiller/Core/settings.json")]
	[InlineData("test/nettiller/Core/pipeline.yml")]
	[InlineData("test/nettiller/Core/pipeline.yaml")]
	[InlineData("src/nettiller/Core/schema.sql")]
	[InlineData("src/nettiller/Core/schema.pgsql")]
	[InlineData("build/Example.xml")]
	public void FindSourceViolations_ProvenanceInAScannedFile_IsReportedWithItsPath(string path)
	{
		// Arrange
		List<(string Path, string Text)> sources = [(path, "ported from napalm")];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindSourceViolations(["Alpha"], sources);

		// Assert
		Assert.Equal([$"{path}:1: ported from napalm"], violations);
	}

	/// <summary>
	/// Control: the same provenance line is not reported in the notices file, in the test file of the rule that holds the sample
	/// text, or in a file of another folder or type, and the same line is reported in the neighbours of the exempt files, the source
	/// file of the rule among them.
	/// </summary>
	[Fact]
	public void FindSourceViolations_ProvenanceInAnExemptOrUnscannedFile_IsNotReported()
	{
		// Arrange
		const string TEXT = "ported from napalm";
		List<(string Path, string Text)> sources =
		[
			("THIRD-PARTY-NOTICES.md", TEXT),
			("test/architecture/ThirdPartyNoticeRules.cs", TEXT),
			("test/architecture/ThirdPartyNoticeRuleTests.cs", TEXT),
			("README.md", TEXT),
			("docs/diagram.svg", TEXT),
			("worktrees/lane/docs/guide.md", TEXT),
			("test/architecture/ThirdPartyNoticeRulesExtra.cs", TEXT),
		];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindSourceViolations(["Alpha"], sources);

		// Assert
		Assert.Equal([$"test/architecture/ThirdPartyNoticeRules.cs:1: {TEXT}", $"test/architecture/ThirdPartyNoticeRulesExtra.cs:1: {TEXT}"], violations);
	}

	/// <summary>
	/// Control: the rule recognises each phrase with which a file says where it comes from, in any case, when an uncovered product
	/// follows it on the same line.
	/// </summary>
	/// <param name="text">A line that names its origin.</param>
	[Theory]
	[InlineData("informed by napalm")]
	[InlineData("// Informed By the napalm drivers")]
	[InlineData("based on textfsm")]
	[InlineData("The parser is BASED ON TextFSM 1.1")]
	[InlineData("adapted from napalm")]
	[InlineData("# Adapted from the NAPALM getters")]
	[InlineData("inspired by netconan")]
	[InlineData("<!-- inspired by Netconan -->")]
	[InlineData("ported napalm's prompt handling")]
	[InlineData("Ported (and trimmed) napalm behaviour")]
	[InlineData("derived netconan rules")]
	[InlineData("Derived: the netconan salt")]
	[InlineData("ported from napalm")]
	[InlineData("translated from napalm")]
	[InlineData("derived from napalm")]
	[InlineData("reimplemented from napalm")]
	public void FindSourceViolations_EveryPhrase_IsRecognisedWhenAProductFollows(string text)
	{
		// Arrange
		List<(string Path, string Text)> sources = [("src/Example.cs", text)];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindSourceViolations(["Alpha"], sources);

		// Assert
		Assert.Equal([$"src/Example.cs:1: {text}"], violations);
	}

	/// <summary>
	/// Control: every phrase of the list is recognised, and the list holds the phrases and products the notice policy names, so
	/// a phrase or a product that is dropped from the list turns the suite red.
	/// </summary>
	[Fact]
	public void ProvenancePhrasesAndProducts_NameEveryPhraseAndProductOfThePolicy()
	{
		// Arrange
		List<(string Path, string Text)> sources = [.. ThirdPartyNoticeRules.ProvenancePhrases.Select(static (phrase, index) => ($"src/phrase{index}.cs", $"{phrase} napalm"))];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindSourceViolations([], sources);
		List<string> phrases = [.. ThirdPartyNoticeRules.ProvenancePhrases];
		List<string> products = [.. ThirdPartyNoticeRules.ProvenanceProducts];

		// Assert
		Assert.Equal(["ported from", "translated from", "derived from", "reimplemented from", "informed by", "based on", "adapted from", "inspired by", "ported", "derived"], phrases);
		Assert.Equal(["textfsm", "oxidized", "netconan", "napalm"], products);
		Assert.Equal(phrases.Count, violations.Count);
	}

	/// <summary>
	/// Control: each product is reported when no heading names it, and accepted when a heading contains its name in any case.
	/// </summary>
	/// <param name="product">The product name.</param>
	[Theory]
	[InlineData("textfsm")]
	[InlineData("oxidized")]
	[InlineData("netconan")]
	[InlineData("napalm")]
	public void FindSourceViolations_EachProduct_IsReportedWithoutAHeadingAndAcceptedWithOne(string product)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(product);
		List<(string Path, string Text)> sources = [("src/Example.cs", $"Ported from {product.ToUpperInvariant()}.")];

		// Act
		List<string> withoutHeading = ThirdPartyNoticeRules.FindSourceViolations(["Alpha", "Beta"], sources);
		List<string> withHeading = ThirdPartyNoticeRules.FindSourceViolations(["Alpha", $"Notice for {char.ToUpperInvariant(product[0])}{product[1..]} (version 1)"], sources);

		// Assert
		Assert.Equal([$"src/Example.cs:1: Ported from {product.ToUpperInvariant()}."], withoutHeading);
		Assert.Empty(withHeading);
	}

	/// <summary>
	/// Control: a product that has a heading is not reported while an uncovered product in the same file still is.
	/// </summary>
	[Fact]
	public void FindSourceViolations_CoveredProductNextToAnUncoveredOne_ReportsOnlyTheUncovered()
	{
		// Arrange
		List<string> headings = ["Alpha", "Oxidized"];
		List<(string Path, string Text)> sources = [("src/Example.cs", "// based on Oxidized\n// based on Netconan\n// inspired by oxidized and napalm")];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindSourceViolations(headings, sources);

		// Assert
		Assert.Equal(["src/Example.cs:2: // based on Netconan", "src/Example.cs:3: // inspired by oxidized and napalm"], violations);
	}

	/// <summary>
	/// Control: a word that merely ends in a phrase (<c>imported</c>, <c>exported</c>, <c>transported</c>, <c>supported</c>,
	/// <c>deported</c>, <c>reported</c>) or contains one is not a claim of provenance, even when an uncovered product follows.
	/// </summary>
	/// <param name="text">A line that names a product but no origin.</param>
	[Theory]
	[InlineData("// imported from napalm")]
	[InlineData("// exported from napalm")]
	[InlineData("// transported from napalm")]
	[InlineData("// supported from napalm")]
	[InlineData("// deported from napalm")]
	[InlineData("// reported from napalm")]
	[InlineData("// supported by napalm")]
	[InlineData("// imported napalm")]
	[InlineData("// exported napalm settings")]
	[InlineData("// the unsupported napalm path")]
	[InlineData("// Transported napalm frames")]
	[InlineData("// DerivedTypes use napalm")]
	[InlineData("// the derived_value of napalm")]
	[InlineData("// Imported settings are supported by netconan and NAPALM")]
	public void FindSourceViolations_WordThatContainsAPhrase_IsNotAClaim(string text)
	{
		// Arrange
		List<(string Path, string Text)> sources = [("src/Example.cs", text)];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindSourceViolations(["Alpha"], sources);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control: a word that contains a phrase does not hide a real phrase later on the same line, in either order.
	/// </summary>
	/// <param name="text">A line with a look-alike word and a real claim.</param>
	[Theory]
	[InlineData("// Imported settings, ported from napalm")]
	[InlineData("// supported platforms; based on napalm")]
	[InlineData("// exported rules, derived netconan rules")]
	[InlineData("// ported from napalm, imported from elsewhere")]
	public void FindSourceViolations_LookAlikeWordBesideARealPhrase_IsStillReported(string text)
	{
		// Arrange
		List<(string Path, string Text)> sources = [("src/Example.cs", text)];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindSourceViolations(["Alpha"], sources);

		// Assert
		Assert.Equal([$"src/Example.cs:1: {text}"], violations);
	}

	/// <summary>
	/// Control: the name of the TextFSM template format is not a claim of provenance: the <c>.textfsm</c> file extension, and
	/// TextFSM followed by <c>format</c>, <c>template format</c>, <c>syntax</c> or <c>template syntax</c>, are fine even next to a phrase.
	/// </summary>
	/// <param name="text">A line that reads or converts the format.</param>
	[Theory]
	[InlineData("converts .textfsm files")]
	[InlineData("ported from .textfsm files to the new syntax")]
	[InlineData("// based on the .textfsm template layout")]
	[InlineData("The importer is derived from the *.textfsm reader")]
	[InlineData("derived from the TextFSM template format")]
	[InlineData("adapted from the TextFSM format")]
	[InlineData("based on TextFSM syntax")]
	[InlineData("inspired by the TextFSM template-syntax")]
	[InlineData("ported from the TextFSM-format reader")]
	public void FindSourceViolations_TheTextFsmFormatName_IsNotAClaim(string text)
	{
		// Arrange
		List<(string Path, string Text)> sources = [("src/Example.cs", text)];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindSourceViolations(["Alpha"], sources);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control: the exemption is narrow. The product itself, its templates and its engine are still a claim, and so is a bare mention
	/// after an exempt one on the same line.
	/// </summary>
	/// <param name="text">A line that claims TextFSM as its origin.</param>
	[Theory]
	[InlineData("derived from TextFSM")]
	[InlineData("ported from textfsm 1.1.3")]
	[InlineData("based on the TextFSM template engine")]
	[InlineData("ported from TextFSM templates")]
	[InlineData("adapted from the TextFSM library's format handling")]
	[InlineData("derived from .textfsm files, ported from TextFSM")]
	[InlineData("based on the TextFSM format and on TextFSM itself")]
	public void FindSourceViolations_TextFsmBeyondTheFormatName_IsStillAClaim(string text)
	{
		// Arrange
		List<(string Path, string Text)> sources = [("src/Example.cs", text)];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindSourceViolations(["Alpha"], sources);

		// Assert
		Assert.Equal([$"src/Example.cs:1: {text}"], violations);
	}

	/// <summary>
	/// Control: the format-name exemption is for TextFSM only; a file extension or a format word after another product does not
	/// excuse it.
	/// </summary>
	[Fact]
	public void FindSourceViolations_FormatWordAfterAnotherProduct_IsStillAClaim()
	{
		// Arrange
		List<(string Path, string Text)> sources = [("src/Example.cs", "based on netconan syntax\nderived from the napalm format")];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindSourceViolations(["Alpha"], sources);

		// Assert
		Assert.Equal(["src/Example.cs:1: based on netconan syntax", "src/Example.cs:2: derived from the napalm format"], violations);
	}

	/// <summary>
	/// Control: a probe added to the real file set is reported with its path and line, in a folder that only the wider rule reads,
	/// so the scan of the tree fails for a new claim and not only for the synthetic samples above.
	/// </summary>
	[Fact]
	public void FindSourceViolations_ProbeAddedToTheRealTree_IsReported()
	{
		// Arrange
		List<string> headings = ThirdPartyNoticeRules.ParseHeadings(ReadRepositoryText(ThirdPartyNoticeRules.NOTICES_FILE));
		List<(string Path, string Text)> sources = ReadRepositorySources();
		sources.Add(("docs/probe.md", "Some text.\nThis page is inspired by netconan."));
		sources.Add(("scripts/pwsh/Probe.ps1", "# adapted from napalm"));
		sources.Add(("build/Probe.props", "<!-- based on textfsm -->"));

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindSourceViolations(headings, sources);

		// Assert
		Assert.Equal(
			[
				"docs/probe.md:2: This page is inspired by netconan.",
				"scripts/pwsh/Probe.ps1:1: # adapted from napalm",
				"build/Probe.props:1: <!-- based on textfsm -->",
			],
			violations);
	}

	/// <summary>
	/// Reads the text of a file of the real repository.
	/// </summary>
	/// <param name="relativePath">The repository-relative path.</param>
	/// <returns>The text of the file.</returns>
	private static string ReadRepositoryText(string relativePath)
	{
		string? text = RepositoryFiles.ReadText(ProjectReferenceGraph.Instance.RepositoryRoot, relativePath);
		Assert.True(text is not null, $"{relativePath} is binary or unreadable.");

		return text;
	}

	/// <summary>
	/// Reads the tracked C# files below <c>src/</c> of the real repository.
	/// </summary>
	/// <returns>The repository-relative path and the text of each file; a binary file is skipped.</returns>
	private static List<(string Path, string Text)> ReadRepositorySources()
	{
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;
		List<(string Path, string Text)> sources = [];

		foreach (string folder in ThirdPartyNoticeRules.ScannedFolders)
		{
			foreach (string path in RepositoryFiles.Enumerate(repositoryRoot, folder).Where(ThirdPartyNoticeRules.IsScannedSource))
			{
				if (RepositoryFiles.ReadText(repositoryRoot, path) is { } text)
				{
					sources.Add((path, text));
				}
			}
		}

		return sources;
	}

	/// <summary>
	/// Joins the lines of the sample notices file.
	/// </summary>
	/// <returns>The sample as notices text.</returns>
	private static string Notices() => string.Join('\n', _noticesLines);

	/// <summary>
	/// Builds a sample targets file.
	/// </summary>
	/// <param name="targets">The <c>Target</c> elements, as <see cref="TargetXml"/> builds them.</param>
	/// <returns>The text of an MSBuild file that holds the targets.</returns>
	private static string TargetsXml(params IReadOnlyList<string> targets) =>
		"<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<Project>\n\t<PropertyGroup><Unrelated>true</Unrelated></PropertyGroup>\n" + string.Join('\n', targets) + "\n</Project>";

	/// <summary>
	/// Builds one target the way the real file writes it: the command is an attribute whose quotes are the entity <c>&amp;quot;</c>.
	/// </summary>
	/// <param name="name">The name of the target.</param>
	/// <param name="heading">The heading that the target extracts.</param>
	/// <returns>The text of the <c>Target</c> element.</returns>
	private static string TargetXml(string name, string heading) =>
		$"\t<Target Name=\"{name}\" BeforeTargets=\"_GetPackageFiles\"><Exec Command=\"pwsh -NoProfile -File &quot;script.ps1&quot; -SourcePath &quot;notices.md&quot; -SectionHeading &quot;{heading}&quot; -OutputPath &quot;out.md&quot;\" /></Target>";

	/// <summary>
	/// Builds one target with a <c>Condition</c> attribute, otherwise as <see cref="TargetXml(string, string)"/> builds it.
	/// </summary>
	/// <param name="name">The name of the target.</param>
	/// <param name="heading">The heading that the target extracts.</param>
	/// <param name="condition">The condition of the target; the attribute is left out when it is empty.</param>
	/// <returns>The text of the <c>Target</c> element.</returns>
	private static string TargetXml(string name, string heading, string condition) =>
		string.IsNullOrEmpty(condition)
			? TargetXml(name, heading)
			: $"\t<Target Name=\"{name}\" BeforeTargets=\"_GetPackageFiles\" Condition=\"{condition}\"><Exec Command=\"pwsh -NoProfile -File &quot;script.ps1&quot; -SourcePath &quot;notices.md&quot; -SectionHeading &quot;{heading}&quot; -OutputPath &quot;out.md&quot;\" /></Target>";

	/// <summary>
	/// Builds one target the way the real file writes it, with the file it writes and the place where it packs it: the output path is
	/// a property of the target, the script gets it as <c>-OutputPath</c>, and a <c>None</c> item packs the file.
	/// </summary>
	/// <param name="name">The name of the target.</param>
	/// <param name="heading">The heading that the target extracts.</param>
	/// <param name="condition">The condition of the target; the attribute is left out when it is empty.</param>
	/// <param name="output">The file that the target writes.</param>
	/// <param name="packagePath">The place in the package where the file is packed.</param>
	/// <returns>The text of the <c>Target</c> element.</returns>
	private static string PackingTargetXml(string name, string heading, string condition, string output, string packagePath) =>
		$"\t<Target Name=\"{name}\" BeforeTargets=\"_GetPackageFiles\"" + (string.IsNullOrEmpty(condition) ? string.Empty : $" Condition=\"{condition}\"") + ">"
		+ $"<PropertyGroup><_{name}Output>{output}</_{name}Output></PropertyGroup>"
		+ $"<Exec Command=\"pwsh -NoProfile -File &quot;script.ps1&quot; -SourcePath &quot;notices.md&quot; -SectionHeading &quot;{heading}&quot; -OutputPath &quot;$(_{name}Output)&quot;\" />"
		+ $"<ItemGroup><None Include=\"$(_{name}Output)\" Pack=\"true\" PackagePath=\"{packagePath}\" Visible=\"false\" /></ItemGroup></Target>";

	/// <summary>
	/// Reads the packable projects of the real repository: the tracked project files below <c>src/</c> and the tracked files that mark
	/// a project as a member of the vendored templates family.
	/// </summary>
	/// <returns>One entry per packable project.</returns>
	private static List<NoticeProject> ReadRepositoryProjects()
	{
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;
		IReadOnlyList<string> tracked = RepositoryFiles.Enumerate(repositoryRoot, "src");
		List<(string Path, string Text)> projectFiles = [.. tracked.Where(static path => path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)).Select(path => (path, ReadRepositoryText(path)))];

		return ThirdPartyNoticeRules.ReadProjects(projectFiles, tracked);
	}

	/// <summary>
	/// Matches the project-name clause of a target's condition, as the real file writes it, and captures the name.
	/// </summary>
	/// <returns>The compiled pattern, with the group <c>name</c>.</returns>
	[GeneratedRegex(@"\$\(MSBuildProjectName\)'\s*==\s*'(?<name>[^']+)'", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex NamedProjectGate();

	/// <summary>
	/// Builds a sample central props file that sets properties inside a property group.
	/// </summary>
	/// <param name="properties">The names of the properties to set to <c>true</c>.</param>
	/// <returns>The text of an MSBuild props file.</returns>
	private static string Props(params IReadOnlyList<string> properties) =>
		"<Project><PropertyGroup Condition=\" '$(IsPackable)' == 'true' \">" + string.Concat(properties.Select(static property => $"<{property}>true</{property}>")) + "</PropertyGroup></Project>";

	/// <summary>
	/// Builds a sample props file that sets the family property of the vendored templates in a property group with a condition.
	/// </summary>
	/// <param name="condition">The condition of the property group; the attribute is left out when it is empty.</param>
	/// <param name="value">The value of the property, written as it is.</param>
	/// <returns>The text of an MSBuild props file.</returns>
	private static string VendoredProps(string condition, string value) =>
		"<Project><PropertyGroup" + (string.IsNullOrEmpty(condition) ? string.Empty : " Condition=\"" + condition + "\"") + "><EmbedsVendoredTemplates>" + value + "</EmbedsVendoredTemplates></PropertyGroup></Project>";

	/// <summary>
	/// Builds a sample conformance test project: the folder items and the assembly attribute that bakes them.
	/// </summary>
	/// <param name="includes">The include paths of the folder items.</param>
	/// <returns>The text of the project file.</returns>
	private static string ConformanceProject(IReadOnlyList<string> includes) =>
		"<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup>"
		+ string.Concat(includes.Select(static include => $"<VendoredTemplateFolder Include=\"{include}\" />"))
		+ "</ItemGroup><ItemGroup><AssemblyAttribute Include=\"System.Reflection.AssemblyMetadataAttribute\"><_Parameter1>TextExtractBundleDirectory</_Parameter1><_Parameter2>@(VendoredTemplateFolder->'%(FullPath)', ';')</_Parameter2></AssemblyAttribute></ItemGroup></Project>";
}
