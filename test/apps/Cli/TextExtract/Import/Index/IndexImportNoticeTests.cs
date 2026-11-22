// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Index.IndexImportSupport;

namespace GoldBull.Apps.Cli.TextExtract.Import.Index;

/// <summary>
/// Tests of the conversion change notice (section 10) as both importers write it: the four comment lines of the template wording
/// and of the catalog wording, the blank line after them, their omission with <c>IncludeNotice</c> false, and the validation of
/// <c>SourcePath</c> and <c>UpstreamTag</c>, which are written into comment lines (section 2 of docs/dev/textextract/converter-spec.md).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class IndexImportNoticeTests
{
	private const string TEMPLATE_PATH = "ntc_templates/templates/cisco_ios_show_version.textfsm";

	private const string TRIVIAL_TEMPLATE = "Value A (\\S+)\n\nStart\n  ^a ${A}\n";

	private const string TRIVIAL_TEMPLATE_OUT = "textextract 1\n\nfield A `\\S+`\n\nstate Start\n  match `a {{A}}`\n";

	private const string TRIVIAL_INDEX = HEADER_LINE + "\nx.textfsm, .*, p, c\n";

	private const string TRIVIAL_INDEX_OUT = "catalog 1\n\nentry `p` `c` uses x\n";

	/// <summary>The labels of the values that <c>SourcePath</c> and <c>UpstreamTag</c> must refuse; the values themselves are made by <see cref="InvalidValue(string)"/>.</summary>
	public static TheoryData<string> InvalidValueLabels => new()
	{
		"empty",
		"space",
		"tab",
		"leading-space",
		"trailing-space",
		"leading-tab",
		"trailing-tab",
		"line-feed",
		"carriage-return",
		"trailing-line-feed",
		"nul",
		"soh",
		"escape",
		"del",
		"nel",
	};

	private static string TemplateNotice(string sourcePath, string tag)
	{
		return "# Converted from " + sourcePath + " of the ntc-templates project, release " + tag + ".\n"
			+ "# Changed: converted to the TextExtract template syntax; otherwise unmodified.\n"
			+ "# Original work licensed under the Apache License, Version 2.0; the full text of the licence is at https://www.apache.org/licenses/LICENSE-2.0.\n"
			+ "# The copyright notice of the original work is in the LICENSE file shipped with the converted templates.\n";
	}

	private static string CatalogNotice(string sourcePath, string tag)
	{
		return "# Converted from " + sourcePath + " of the ntc-templates project, release " + tag + ".\n"
			+ "# Changed: converted to the TextExtract catalog syntax; otherwise unmodified.\n"
			+ "# Original work licensed under the Apache License, Version 2.0; the full text of the licence is at https://www.apache.org/licenses/LICENSE-2.0.\n"
			+ "# The copyright notice of the original work is in the LICENSE file shipped with the converted templates.\n";
	}

	/// <summary>Makes the value for a label of <see cref="InvalidValueLabels"/>.</summary>
	/// <param name="label">The label.</param>
	/// <returns>The value.</returns>
	private static string InvalidValue(string label)
	{
		return label switch
		{
			"empty" => string.Empty,
			"space" => " ",
			"tab" => "\t",
			"leading-space" => " ntc/x",
			"trailing-space" => "ntc/x ",
			"leading-tab" => "\tntc/x",
			"trailing-tab" => "ntc/x\t",
			"line-feed" => "ntc/x\ny",
			"carriage-return" => "ntc/x\ry",
			"trailing-line-feed" => "ntc/x\n",
			"nul" => "ntc/x\0y",
			"soh" => "ntc/x\u0001y",
			"escape" => "ntc/x\u001By",
			"del" => "ntc/x\u007Fy",
			"nel" => "ntc/x\u0085y",
			_ => throw new ArgumentOutOfRangeException(nameof(label), label, "Unknown label."),
		};
	}

	/// <summary>The catalog notice is the four comment lines of section 10 with the catalog wording, then a blank line, then the catalog.</summary>
	[Fact]
	public void Convert_Index_WithTheNotice_StartsWithTheFourCatalogCommentLinesAndABlankLine()
	{
		// Act
		ImportResult result = ConvertIndex(TRIVIAL_INDEX, Options(includeNotice: true));

		// Assert
		AssertConverted(result, CatalogNotice(SOURCE_PATH, UPSTREAM_TAG) + "\n" + TRIVIAL_INDEX_OUT);
		string[] lines = SplitLines(result.Text!);
		Assert.All(lines.Take(4), static line => Assert.StartsWith("# ", line, StringComparison.Ordinal));
		Assert.Equal(string.Empty, lines[4]);
		Assert.Equal("catalog 1", lines[5]);
	}

	/// <summary>The template notice is the four comment lines of section 10 with the template wording, then a blank line, then the template.</summary>
	[Fact]
	public void Convert_Template_WithTheNotice_StartsWithTheFourTemplateCommentLinesAndABlankLine()
	{
		// Arrange
		ImportOptions options = new() { SourcePath = TEMPLATE_PATH, UpstreamTag = UPSTREAM_TAG, IncludeNotice = true };

		// Act
		ImportResult result = ConvertTemplate(TRIVIAL_TEMPLATE, options);

		// Assert
		AssertConverted(result, TemplateNotice(TEMPLATE_PATH, UPSTREAM_TAG) + "\n" + TRIVIAL_TEMPLATE_OUT);
		string[] lines = SplitLines(result.Text!);
		Assert.Equal(string.Empty, lines[4]);
		Assert.Equal("textextract 1", lines[5]);
	}

	/// <summary>The two wordings differ in one line only: the second line says template syntax or catalog syntax.</summary>
	[Fact]
	public void Convert_BothImporters_NoticeDiffersOnlyInTheSyntaxLine()
	{
		// Arrange
		ImportOptions options = Options(includeNotice: true);

		// Act
		string[] template = SplitLines(ConvertTemplate(TRIVIAL_TEMPLATE, options).Text!).Take(4).ToArray();
		string[] catalog = SplitLines(ConvertIndex(TRIVIAL_INDEX, options).Text!).Take(4).ToArray();

		// Assert
		Assert.Equal(template[0], catalog[0]);
		Assert.Equal("# Changed: converted to the TextExtract template syntax; otherwise unmodified.", template[1]);
		Assert.Equal("# Changed: converted to the TextExtract catalog syntax; otherwise unmodified.", catalog[1]);
		Assert.Equal(template[2], catalog[2]);
		Assert.Equal(template[3], catalog[3]);
	}

	/// <summary><c>IncludeNotice</c> is true when it is not assigned.</summary>
	[Fact]
	public void Convert_OptionsWithoutIncludeNotice_WriteTheNoticeOfBothImporters()
	{
		// Arrange
		ImportOptions options = new() { SourcePath = SOURCE_PATH, UpstreamTag = UPSTREAM_TAG };

		// Act
		ImportResult index = ConvertIndex(TRIVIAL_INDEX, options);
		ImportResult template = ConvertTemplate(TRIVIAL_TEMPLATE, options);

		// Assert
		AssertConverted(index, CatalogNotice(SOURCE_PATH, UPSTREAM_TAG) + "\n" + TRIVIAL_INDEX_OUT);
		AssertConverted(template, TemplateNotice(SOURCE_PATH, UPSTREAM_TAG) + "\n" + TRIVIAL_TEMPLATE_OUT);
	}

	/// <summary>The path and the tag are inserted verbatim: blanks inside them, non-ASCII text and punctuation are not changed.</summary>
	[Fact]
	public void Convert_BothImporters_InsertSourcePathAndTagVerbatim()
	{
		// Arrange
		const string PATH = "dir with blanks/na\u00EFve `q` <T>/{0}.textfsm";
		const string TAG = "v9.3.0-rc.1+build 5";
		ImportOptions options = new() { SourcePath = PATH, UpstreamTag = TAG, IncludeNotice = true };

		// Act
		ImportResult index = ConvertIndex(TRIVIAL_INDEX, options);
		ImportResult template = ConvertTemplate(TRIVIAL_TEMPLATE, options);

		// Assert
		AssertConverted(index, CatalogNotice(PATH, TAG) + "\n" + TRIVIAL_INDEX_OUT);
		AssertConverted(template, TemplateNotice(PATH, TAG) + "\n" + TRIVIAL_TEMPLATE_OUT);
	}

	/// <summary>The notice is written once, and comments of the source that look like it are ordinary comments.</summary>
	[Fact]
	public void Convert_Index_NoticeIsWrittenOnceBeforeTheSourceComments()
	{
		// Arrange
		string legacy = "# Converted from elsewhere\n" + TRIVIAL_INDEX;

		// Act
		ImportResult result = ConvertIndex(legacy, Options(includeNotice: true));

		// Assert
		AssertConverted(result, CatalogNotice(SOURCE_PATH, UPSTREAM_TAG) + "\ncatalog 1\n\n# Converted from elsewhere\nentry `p` `c` uses x\n");
	}

	/// <summary>With the notice or without it the body is the same: the notice, a blank line and the text of the conversion without it.</summary>
	[Fact]
	public void Convert_BothImporters_BodyIsTheSameWithAndWithoutTheNotice()
	{
		// Act
		string indexWith = ConvertIndex(TRIVIAL_INDEX, Options(includeNotice: true)).Text!;
		string indexWithout = ConvertIndex(TRIVIAL_INDEX, Options(includeNotice: false)).Text!;
		string templateWith = ConvertTemplate(TRIVIAL_TEMPLATE, Options(includeNotice: true)).Text!;
		string templateWithout = ConvertTemplate(TRIVIAL_TEMPLATE, Options(includeNotice: false)).Text!;

		// Assert
		Assert.Equal(CatalogNotice(SOURCE_PATH, UPSTREAM_TAG) + "\n" + indexWithout, indexWith);
		Assert.Equal(TemplateNotice(SOURCE_PATH, UPSTREAM_TAG) + "\n" + templateWithout, templateWith);
	}

	/// <summary>With <c>IncludeNotice</c> false the text starts with the header and has no notice.</summary>
	[Fact]
	public void Convert_BothImporters_WithoutTheNotice_StartWithTheHeader()
	{
		// Act
		ImportResult index = ConvertIndex(TRIVIAL_INDEX, Options(includeNotice: false));
		ImportResult template = ConvertTemplate(TRIVIAL_TEMPLATE, Options(includeNotice: false));

		// Assert
		AssertConverted(index, TRIVIAL_INDEX_OUT);
		AssertConverted(template, TRIVIAL_TEMPLATE_OUT);
		Assert.DoesNotContain("Converted from", index.Text!, StringComparison.Ordinal);
		Assert.DoesNotContain("Converted from", template.Text!, StringComparison.Ordinal);
	}

	/// <summary>With <c>IncludeNotice</c> false the two strings are not examined: empty, blank or control-character values are accepted.</summary>
	/// <param name="label">The label of the value.</param>
	[Theory]
	[MemberData(nameof(InvalidValueLabels))]
	public void Convert_WithoutTheNotice_SourcePathAndTagAreNotExamined(string label)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(label);
		string value = InvalidValue(label);
		ImportOptions options = new() { SourcePath = value, UpstreamTag = value, IncludeNotice = false };

		// Act
		ImportResult index = ConvertIndex(TRIVIAL_INDEX, options);
		ImportResult template = ConvertTemplate(TRIVIAL_TEMPLATE, options);

		// Assert
		AssertConverted(index, TRIVIAL_INDEX_OUT);
		AssertConverted(template, TRIVIAL_TEMPLATE_OUT);
	}

	/// <summary>With the notice, a <c>SourcePath</c> that is empty, has leading or trailing blanks or holds a control character is an <see cref="ArgumentException"/> naming it.</summary>
	/// <param name="label">The label of the value.</param>
	[Theory]
	[MemberData(nameof(InvalidValueLabels))]
	public void Convert_Index_InvalidSourcePath_ThrowsArgumentExceptionNamingIt(string label)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(label);
		ImportOptions options = new() { SourcePath = InvalidValue(label), UpstreamTag = UPSTREAM_TAG, IncludeNotice = true };

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => ConvertIndex(TRIVIAL_INDEX, options));

		// Assert
		AssertNamesTheProperty(exception, "SourcePath");
	}

	/// <summary>With the notice, an <c>UpstreamTag</c> that is empty, has leading or trailing blanks or holds a control character is an <see cref="ArgumentException"/> naming it.</summary>
	/// <param name="label">The label of the value.</param>
	[Theory]
	[MemberData(nameof(InvalidValueLabels))]
	public void Convert_Index_InvalidUpstreamTag_ThrowsArgumentExceptionNamingIt(string label)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(label);
		ImportOptions options = new() { SourcePath = SOURCE_PATH, UpstreamTag = InvalidValue(label), IncludeNotice = true };

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => ConvertIndex(TRIVIAL_INDEX, options));

		// Assert
		AssertNamesTheProperty(exception, "UpstreamTag");
	}

	/// <summary>The same for the template importer: an invalid <c>SourcePath</c> is an <see cref="ArgumentException"/> naming it.</summary>
	/// <param name="label">The label of the value.</param>
	[Theory]
	[MemberData(nameof(InvalidValueLabels))]
	public void Convert_Template_InvalidSourcePath_ThrowsArgumentExceptionNamingIt(string label)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(label);
		ImportOptions options = new() { SourcePath = InvalidValue(label), UpstreamTag = UPSTREAM_TAG, IncludeNotice = true };

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => ConvertTemplate(TRIVIAL_TEMPLATE, options));

		// Assert
		AssertNamesTheProperty(exception, "SourcePath");
	}

	/// <summary>The same for the template importer: an invalid <c>UpstreamTag</c> is an <see cref="ArgumentException"/> naming it.</summary>
	/// <param name="label">The label of the value.</param>
	[Theory]
	[MemberData(nameof(InvalidValueLabels))]
	public void Convert_Template_InvalidUpstreamTag_ThrowsArgumentExceptionNamingIt(string label)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(label);
		ImportOptions options = new() { SourcePath = SOURCE_PATH, UpstreamTag = InvalidValue(label), IncludeNotice = true };

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => ConvertTemplate(TRIVIAL_TEMPLATE, options));

		// Assert
		AssertNamesTheProperty(exception, "UpstreamTag");
	}

	/// <summary>With the notice, a null <c>SourcePath</c> is an <see cref="ArgumentNullException"/> (exactly that type) naming the property, from both importers (section 2 of docs/dev/textextract/converter-spec.md and section 8.9).</summary>
	[Fact]
	public void Convert_NullSourcePathWithTheNotice_ThrowsArgumentNullException()
	{
		// Arrange
		ImportOptions options = new() { SourcePath = null!, UpstreamTag = UPSTREAM_TAG, IncludeNotice = true };

		// Act
		ArgumentNullException index = Assert.Throws<ArgumentNullException>(() => ConvertIndex(TRIVIAL_INDEX, options));
		ArgumentNullException template = Assert.Throws<ArgumentNullException>(() => ConvertTemplate(TRIVIAL_TEMPLATE, options));

		// Assert
		Assert.Equal("SourcePath", index.ParamName);
		Assert.Equal("SourcePath", template.ParamName);
	}

	/// <summary>With the notice, a null <c>UpstreamTag</c> is an <see cref="ArgumentNullException"/> (exactly that type) naming the property, from both importers.</summary>
	[Fact]
	public void Convert_NullUpstreamTagWithTheNotice_ThrowsArgumentNullException()
	{
		// Arrange
		ImportOptions options = new() { SourcePath = SOURCE_PATH, UpstreamTag = null!, IncludeNotice = true };

		// Act
		ArgumentNullException index = Assert.Throws<ArgumentNullException>(() => ConvertIndex(TRIVIAL_INDEX, options));
		ArgumentNullException template = Assert.Throws<ArgumentNullException>(() => ConvertTemplate(TRIVIAL_TEMPLATE, options));

		// Assert
		Assert.Equal("UpstreamTag", index.ParamName);
		Assert.Equal("UpstreamTag", template.ParamName);
	}

	/// <summary>The source path is checked before the upstream tag, and a null before any blank text: with both null the exception names the path.</summary>
	[Fact]
	public void Convert_NullSourcePathAndNullUpstreamTag_ThrowsForTheSourcePathFirst()
	{
		// Arrange
		ImportOptions options = new() { SourcePath = null!, UpstreamTag = null!, IncludeNotice = true };

		// Act
		ArgumentNullException index = Assert.Throws<ArgumentNullException>(() => ConvertIndex(TRIVIAL_INDEX, options));
		ArgumentNullException template = Assert.Throws<ArgumentNullException>(() => ConvertTemplate(TRIVIAL_TEMPLATE, options));

		// Assert
		Assert.Equal("SourcePath", index.ParamName);
		Assert.Equal("SourcePath", template.ParamName);
	}

	/// <summary>Without the notice a null <c>SourcePath</c> or <c>UpstreamTag</c> is not examined: both importers convert as with any other value.</summary>
	[Fact]
	public void Convert_NullSourcePathAndUpstreamTagWithoutTheNotice_AreNotExamined()
	{
		// Arrange
		ImportOptions options = new() { SourcePath = null!, UpstreamTag = null!, IncludeNotice = false };

		// Act
		ImportResult index = ConvertIndex(TRIVIAL_INDEX, options);
		ImportResult template = ConvertTemplate(TRIVIAL_TEMPLATE, options);

		// Assert
		AssertConverted(index, TRIVIAL_INDEX_OUT);
		AssertConverted(template, TRIVIAL_TEMPLATE_OUT);
	}

	/// <summary>The values are checked before any work: a defective text does not turn the exception into a diagnostic.</summary>
	[Fact]
	public void Convert_InvalidSourcePathWithDefectiveText_StillThrowsBeforeAnyWork()
	{
		// Arrange
		ImportOptions options = new() { SourcePath = string.Empty, UpstreamTag = UPSTREAM_TAG, IncludeNotice = true };

		// Act & Assert
		Assert.Throws<ArgumentException>(() => ConvertIndex(string.Empty, options));
		Assert.Throws<ArgumentException>(() => ConvertTemplate(string.Empty, options));
	}

	/// <summary>Values with blanks, punctuation and non-ASCII characters inside, and of one character, are valid.</summary>
	/// <param name="value">The value of both properties.</param>
	[Theory]
	[InlineData("x")]
	[InlineData("a b")]
	[InlineData("v1.2.3")]
	[InlineData("na\u00EFve")]
	[InlineData("a,b;c:d")]
	public void Convert_ValidSourcePathAndTag_AreAccepted(string value)
	{
		// Arrange
		ImportOptions options = new() { SourcePath = value, UpstreamTag = value, IncludeNotice = true };

		// Act
		ImportResult index = ConvertIndex(TRIVIAL_INDEX, options);
		ImportResult template = ConvertTemplate(TRIVIAL_TEMPLATE, options);

		// Assert
		AssertConverted(index, CatalogNotice(value, value) + "\n" + TRIVIAL_INDEX_OUT);
		AssertConverted(template, TemplateNotice(value, value) + "\n" + TRIVIAL_TEMPLATE_OUT);
	}
}
