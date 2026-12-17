// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class ThirdPartyNoticeRuleTests
{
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
}
