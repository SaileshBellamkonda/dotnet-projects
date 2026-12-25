// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class ThirdPartyNoticeRuleTests
{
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
	/// Control: a project below <c>src/berth/</c> holds the copy of testcontainers-dotnet, so it is a member of that family, as the
	/// central props file decides it from the same folder; a project of another product is not, also when its name starts alike.
	/// </summary>
	[Fact]
	public void ReadProjects_ProjectBelowTheBerthFolder_IsAMemberOfTheTestcontainersFamily()
	{
		// Arrange
		const string TEXT = "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><Description>x</Description></PropertyGroup></Project>";

		// Act
		List<NoticeProject> projects = ThirdPartyNoticeRules.ReadProjects([("src/berth/Core/Berth.csproj", TEXT), ("src/berth/Modules/Sample/Berth.Modules.Sample.csproj", TEXT), ("src/berthing/Other.csproj", TEXT)], []);

		// Assert
		Assert.Equal(["EmbedsTestcontainersSource"], projects[0].TrueProperties);
		Assert.Equal(["EmbedsTestcontainersSource"], projects[1].TrueProperties);
		Assert.Empty(projects[2].TrueProperties);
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
}
