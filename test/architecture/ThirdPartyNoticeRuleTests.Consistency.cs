// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class ThirdPartyNoticeRuleTests
{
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
}
