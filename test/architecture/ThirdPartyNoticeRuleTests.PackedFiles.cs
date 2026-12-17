// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class ThirdPartyNoticeRuleTests
{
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
}
