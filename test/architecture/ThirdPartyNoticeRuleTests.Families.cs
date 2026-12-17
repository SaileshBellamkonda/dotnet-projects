// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class ThirdPartyNoticeRuleTests
{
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
}
