// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Templates.TemplateImportSupport;

namespace GoldBull.Apps.Cli.TextExtract.Import.Templates;

/// <summary>
/// Tests of the conversion change notice of section 10 for a template: the four comment lines, word for word, with the source path
/// and the upstream tag inserted verbatim, followed by a blank line, in front of everything else, and absent when
/// <c>IncludeNotice</c> is false.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateImportNoticeTests
{
	private const string VALID_LEGACY = "Value A (\\S+)\n\nStart\n  ^a ${A}\n";

	/// <summary>The notice is exactly the four lines of section 10 (template wording) for the source path and tag of the specification's own example.</summary>
	[Fact]
	public void Convert_WithNotice_StartsWithTheFourLinesOfSectionTen()
	{
		// Arrange
		ImportOptions options = new()
		{
			SourcePath = "ntc_templates/templates/cisco_ios_show_version.textfsm",
			UpstreamTag = "v9.3.0",
			IncludeNotice = true,
		};

		// Act
		string text = ConvertText(VALID_LEGACY, options);

		// Assert
		string[] lines = SplitLines(text);
		Assert.Equal("# Converted from ntc_templates/templates/cisco_ios_show_version.textfsm of the ntc-templates project, release v9.3.0.", lines[0]);
		Assert.Equal("# Changed: converted to the TextExtract template syntax; otherwise unmodified.", lines[1]);
		Assert.Equal("# Original work licensed under the Apache License, Version 2.0; the full text of the licence is at https://www.apache.org/licenses/LICENSE-2.0.", lines[2]);
		Assert.Equal("# The copyright notice of the original work is in the LICENSE file shipped with the converted templates.", lines[3]);
		Assert.Equal(string.Empty, lines[4]);
		Assert.Equal("textextract 1", lines[5]);
		Assert.Equal(string.Empty, lines[6]);
	}

	/// <summary>The source path and the tag are inserted verbatim, each at its own place, and nowhere else.</summary>
	[Fact]
	public void Convert_WithNotice_InsertsSourcePathAndTagVerbatim()
	{
		// Arrange
		ImportOptions options = new() { SourcePath = "SRC", UpstreamTag = "TAG", IncludeNotice = true };

		// Act
		string text = ConvertText(VALID_LEGACY, options);

		// Assert
		string[] lines = SplitLines(text);
		Assert.Equal("# Converted from SRC of the ntc-templates project, release TAG.", lines[0]);
		Assert.Equal(1, text.Split("SRC", StringSplitOptions.None).Length - 1);
		Assert.Equal(1, text.Split("TAG", StringSplitOptions.None).Length - 1);
	}

	/// <summary>The notice does not mention a catalog: a template carries the template wording, never the catalog wording of the index (section 10).</summary>
	[Fact]
	public void Convert_WithNotice_UsesTheTemplateWordingNotTheCatalogWording()
	{
		// Arrange & Act
		string text = ConvertText(VALID_LEGACY, Noticed());

		// Assert
		string[] lines = SplitLines(text);
		Assert.Contains("TextExtract template syntax", lines[1], StringComparison.Ordinal);
		Assert.DoesNotContain("catalog", lines[1], StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>The notice precedes everything: comments, a byte-order mark and Value lines of the source come after it.</summary>
	[Fact]
	public void Convert_WithNotice_PrecedesEverythingIncludingSourceComments()
	{
		// Arrange
		string legacy = WithByteOrderMark(Lines("# first line of the source", @"Value A (\S+)", "", "Start", "  ^a ${A}"));

		// Act
		string text = ConvertText(legacy, Noticed());

		// Assert
		string[] lines = SplitLines(text);
		Assert.StartsWith("# Converted from ", lines[0], StringComparison.Ordinal);
		Assert.Equal("# first line of the source", lines[7]);
		Assert.False(text.Contains(BYTE_ORDER_MARK, StringComparison.Ordinal));
	}

	/// <summary>Without the notice no line of it appears: the text starts with the header, and the comment lines are those of the source.</summary>
	[Fact]
	public void Convert_WithoutNotice_WritesNoNotice()
	{
		// Arrange
		ImportOptions options = Plain();

		// Act
		string text = ConvertText(Lines("# source comment", @"Value A (\S+)", "", "Start", "  ^a ${A}"), options);

		// Assert
		Assert.StartsWith("textextract 1\n\n# source comment\n", text, StringComparison.Ordinal);
		Assert.DoesNotContain("Converted from", text, StringComparison.Ordinal);
		Assert.DoesNotContain("Apache", text, StringComparison.Ordinal);
		Assert.DoesNotContain("LICENSE", text, StringComparison.Ordinal);
	}

	/// <summary>The notice has no trailing whitespace and uses single spaces, every line ending with LF, and the whole text is parsed by the engine without a diagnostic that concerns the comments.</summary>
	[Fact]
	public void Convert_WithNotice_NoticeLinesAreCleanComments()
	{
		// Arrange & Act
		ImportResult result = ConvertLegacy(VALID_LEGACY, Noticed());

		// Assert
		Assert.True(result.Succeeded, Describe(result.Diagnostics));
		string[] lines = SplitLines(result.Text!);
		Assert.All(lines.Take(4), static line => Assert.StartsWith("# ", line, StringComparison.Ordinal));
		Assert.All(lines.Take(4), static line => Assert.Equal(line.TrimEnd(), line));
		Assert.All(lines.Take(4), static line => Assert.DoesNotContain("  ", line, StringComparison.Ordinal));
		Assert.Empty(result.Diagnostics);
	}

	/// <summary>Another source path and tag change the first line and nothing else of the text.</summary>
	[Fact]
	public void Convert_DifferentSourcePathAndTag_ChangeOnlyTheFirstLine()
	{
		// Arrange
		ImportOptions first = new() { SourcePath = "a/one.textfsm", UpstreamTag = "v1", IncludeNotice = true };
		ImportOptions second = new() { SourcePath = "b/two.textfsm", UpstreamTag = "v2", IncludeNotice = true };

		// Act
		string[] one = SplitLines(ConvertText(VALID_LEGACY, first));
		string[] two = SplitLines(ConvertText(VALID_LEGACY, second));

		// Assert
		Assert.Equal(one.Length, two.Length);
		Assert.NotEqual(one[0], two[0]);
		Assert.Equal(one.Skip(1), two.Skip(1));
	}

	/// <summary>A source path with a long text is inserted whole: there is no cut at 64 characters or any other length.</summary>
	[Fact]
	public void Convert_WithNoticeAndALongSourcePath_InsertsItWhole()
	{
		// Arrange
		string path = string.Join('/', Enumerable.Repeat("directory_with_a_long_name", 12)) + "/file.textfsm";
		ImportOptions options = new() { SourcePath = path, UpstreamTag = "v9.3.0", IncludeNotice = true };

		// Act
		string text = ConvertText(VALID_LEGACY, options);

		// Assert
		Assert.Equal("# Converted from " + path + " of the ntc-templates project, release v9.3.0.", SplitLines(text)[0]);
	}
}
