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
}
