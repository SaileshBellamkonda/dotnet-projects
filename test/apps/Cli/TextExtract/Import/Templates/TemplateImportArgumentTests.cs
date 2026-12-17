// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Templates.TemplateImportSupport;

namespace GoldBull.Apps.Cli.TextExtract.Import.Templates;

/// <summary>
/// Tests of the argument validation of <see cref="LegacyTemplateImporter.Convert(string, ImportOptions)"/> (section 2 of docs/dev/textextract/converter-spec.md and section 8.9): a
/// null text or null options, the source path and the upstream tag when the notice is written (and what is not examined when it is
/// not), and limits that are out of range. Problems of the legacy text itself are never exceptions.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class TemplateImportArgumentTests
{
	private const string VALID_LEGACY = "Value A (\\S+)\n\nStart\n  ^a ${A}\n";

	/// <summary>Source paths and tags that are refused when the notice is written: empty, blank, leading or trailing blanks, control characters.</summary>
	public static TheoryData<string> InvalidNoticeTexts
	{
		get
		{
			TheoryData<string> data = new()
			{
				string.Empty,
				" ",
				"   ",
				"\t",
				" x",
				"x ",
				"  x",
				"x  ",
				"\tx",
				"x\t",
				" x ",
				"a\nb",
				"a\rb",
				"a\r\nb",
				"x\n",
				"\nx",
				"a\tb",
				"a" + (char)0 + "b",
				"a" + (char)1 + "b",
				"a" + (char)0x1F + "b",
				"a" + (char)0x7F + "b",
				"a" + (char)0x85 + "b",
				"a" + (char)0x9F + "b",
			};
			return data;
		}
	}

	/// <summary>Source paths and tags that are accepted: no leading or trailing blank, no control character, anything else inside.</summary>
	public static TheoryData<string> ValidNoticeTexts => new()
	{
		"ntc_templates/templates/cisco_ios_show_version.textfsm",
		"v9.3.0",
		"x",
		"a b",
		"a  b  c",
		"path with spaces/file name.textfsm",
		"dir\\file",
		"we$ird{1}[2](3)`4`\"5\"#6",
		"# starts like a comment",
		"-> arrow",
	};

	// ---------------------------------------------------------------- null arguments

	/// <summary>A null legacy text throws <see cref="ArgumentNullException"/> naming the parameter.</summary>
	[Fact]
	public void Convert_NullText_ThrowsArgumentNullException()
	{
		// Arrange & Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => LegacyTemplateImporter.Convert(null!, Plain()));

		// Assert
		Assert.Equal("legacyTemplate", exception.ParamName);
	}

	/// <summary>Null options throw <see cref="ArgumentNullException"/> naming the parameter: the options are required, there is no default.</summary>
	[Fact]
	public void Convert_NullOptions_ThrowsArgumentNullException()
	{
		// Arrange & Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => LegacyTemplateImporter.Convert(VALID_LEGACY, null!));

		// Assert
		Assert.Equal("options", exception.ParamName);
	}

	/// <summary>A null text is refused first: it wins over options that are also invalid, and null options over an invalid text size.</summary>
	[Fact]
	public void Convert_NullArgumentWithInvalidOptions_ThrowsArgumentNullFirst()
	{
		// Arrange
		ImportOptions invalid = Noticed(TemplateLimits.Default with { MaxFields = 0 }) with { SourcePath = string.Empty };

		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => LegacyTemplateImporter.Convert(null!, invalid));
		Assert.Throws<ArgumentNullException>(() => LegacyTemplateImporter.Convert(null!, null!));
	}

	// ---------------------------------------------------------------- source path and upstream tag

	/// <summary>With the notice, an empty source path, one with leading or trailing blanks or one with a control character throws <see cref="ArgumentException"/> naming the property.</summary>
	/// <param name="path">The source path.</param>
	[Theory]
	[MemberData(nameof(InvalidNoticeTexts))]
	public void Convert_InvalidSourcePathWithNotice_ThrowsArgumentException(string path)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(path);
		ImportOptions options = Noticed() with { SourcePath = path };

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => LegacyTemplateImporter.Convert(VALID_LEGACY, options));

		// Assert
		AssertNamesTheProperty(exception, "SourcePath");
	}

	/// <summary>With the notice, an invalid upstream tag throws <see cref="ArgumentException"/> naming the property.</summary>
	/// <param name="tag">The upstream tag.</param>
	[Theory]
	[MemberData(nameof(InvalidNoticeTexts))]
	public void Convert_InvalidUpstreamTagWithNotice_ThrowsArgumentException(string tag)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(tag);
		ImportOptions options = Noticed() with { UpstreamTag = tag };

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => LegacyTemplateImporter.Convert(VALID_LEGACY, options));

		// Assert
		AssertNamesTheProperty(exception, "UpstreamTag");
	}

	/// <summary>The exception for a blank source path is exactly <see cref="ArgumentException"/>, not a derived type: the empty case is not a null case.</summary>
	[Fact]
	public void Convert_EmptySourcePathWithNotice_ThrowsExactlyArgumentException()
	{
		// Arrange
		ImportOptions options = Noticed() with { SourcePath = string.Empty };

		// Act
		Exception exception = Assert.ThrowsAny<Exception>(() => LegacyTemplateImporter.Convert(VALID_LEGACY, options));

		// Assert
		Assert.Equal(typeof(ArgumentException), exception.GetType());
	}

	/// <summary>The check is made before any work: an invalid source path throws even when the legacy text is empty or over the size limit.</summary>
	[Fact]
	public void Convert_InvalidSourcePathAndAnyText_ThrowsBeforeExaminingTheText()
	{
		// Arrange
		ImportOptions bad = Noticed(TemplateLimits.Default with { MaxTemplateChars = 1 }) with { SourcePath = " " };

		// Act & Assert
		Assert.Throws<ArgumentException>(() => LegacyTemplateImporter.Convert(string.Empty, bad));
		Assert.Throws<ArgumentException>(() => LegacyTemplateImporter.Convert(VALID_LEGACY, bad));
		Assert.Throws<ArgumentException>(() => LegacyTemplateImporter.Convert("not a template at all", bad));
	}

	/// <summary>With the notice, a source path and a tag without leading or trailing blanks and without control characters are accepted and written verbatim into the first comment line.</summary>
	/// <param name="value">The value, used as source path and as tag.</param>
	[Theory]
	[MemberData(nameof(ValidNoticeTexts))]
	public void Convert_ValidNoticeTexts_AreWrittenVerbatim(string value)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(value);
		ImportOptions options = Noticed() with { SourcePath = value, UpstreamTag = value };

		// Act
		string text = ConvertText(VALID_LEGACY, options);

		// Assert
		Assert.StartsWith(Notice(value, value), text, StringComparison.Ordinal);
		Assert.Equal("# Converted from " + value + " of the ntc-templates project, release " + value + ".", SplitLines(text)[0]);
	}

	/// <summary>Without the notice the two strings are not examined: anything assigned, empty strings, blanks and control characters included, converts normally and writes no notice.</summary>
	/// <param name="value">The value, used as source path and as tag.</param>
	[Theory]
	[MemberData(nameof(InvalidNoticeTexts))]
	public void Convert_WithoutNotice_DoesNotExamineSourcePathAndTag(string value)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(value);
		ImportOptions options = new() { SourcePath = value, UpstreamTag = value, IncludeNotice = false };

		// Act
		ImportResult result = LegacyTemplateImporter.Convert(VALID_LEGACY, options);

		// Assert
		AssertConverted(result, Converted(@"field A `\S+`", "", "state Start", "  match `a {{A}}`"));
	}

	/// <summary>Without the notice the strings may be empty (the caller still assigns them), and the conversion is the same as with any other value.</summary>
	[Fact]
	public void Convert_WithoutNoticeAndEmptyStrings_ConvertsLikeAnyOtherValue()
	{
		// Arrange
		ImportOptions empty = new() { SourcePath = string.Empty, UpstreamTag = string.Empty, IncludeNotice = false };

		// Act
		string withEmpty = ConvertText(VALID_LEGACY, empty);
		string withValues = ConvertText(VALID_LEGACY, Plain());

		// Assert
		Assert.Equal(withValues, withEmpty);
	}

	// ---------------------------------------------------------------- null source path and upstream tag, null limits

	/// <summary>With the notice, a null source path is an <see cref="ArgumentNullException"/> (exactly that type) naming the property (section 2 of docs/dev/textextract/converter-spec.md and section 8.9).</summary>
	[Fact]
	public void Convert_NullSourcePathWithNotice_ThrowsArgumentNullException()
	{
		// Arrange
		ImportOptions options = Noticed() with { SourcePath = null! };

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => LegacyTemplateImporter.Convert(VALID_LEGACY, options));

		// Assert
		Assert.Equal("SourcePath", exception.ParamName);
	}

	/// <summary>With the notice, a null upstream tag is an <see cref="ArgumentNullException"/> (exactly that type) naming the property.</summary>
	[Fact]
	public void Convert_NullUpstreamTagWithNotice_ThrowsArgumentNullException()
	{
		// Arrange
		ImportOptions options = Noticed() with { UpstreamTag = null! };

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => LegacyTemplateImporter.Convert(VALID_LEGACY, options));

		// Assert
		Assert.Equal("UpstreamTag", exception.ParamName);
	}

	/// <summary>Without the notice the two strings are not examined, a null one included: the conversion is the same as with any other value.</summary>
	[Fact]
	public void Convert_NullSourcePathAndUpstreamTagWithoutNotice_AreNotExamined()
	{
		// Arrange
		ImportOptions options = Plain() with { SourcePath = null!, UpstreamTag = null! };

		// Act
		ImportResult result = LegacyTemplateImporter.Convert(VALID_LEGACY, options);

		// Assert
		AssertConverted(result, Converted(@"field A `\S+`", "", "state Start", "  match `a {{A}}`"));
	}

	/// <summary>The source path is checked before the upstream tag: with both null, or with a null tag behind an empty path, the exception is the one of the path.</summary>
	[Fact]
	public void Convert_SourcePathAndUpstreamTagBothInvalid_ThrowsForTheSourcePathFirst()
	{
		// Arrange
		ImportOptions bothNull = Noticed() with { SourcePath = null!, UpstreamTag = null! };
		ImportOptions emptyPathNullTag = Noticed() with { SourcePath = string.Empty, UpstreamTag = null! };
		ImportOptions nullPathEmptyTag = Noticed() with { SourcePath = null!, UpstreamTag = string.Empty };

		// Act
		ArgumentNullException first = Assert.Throws<ArgumentNullException>(() => LegacyTemplateImporter.Convert(VALID_LEGACY, bothNull));
		Exception second = Assert.ThrowsAny<Exception>(() => LegacyTemplateImporter.Convert(VALID_LEGACY, emptyPathNullTag));
		ArgumentNullException third = Assert.Throws<ArgumentNullException>(() => LegacyTemplateImporter.Convert(VALID_LEGACY, nullPathEmptyTag));

		// Assert
		Assert.Equal("SourcePath", first.ParamName);
		Assert.Equal(typeof(ArgumentException), second.GetType());
		Assert.Equal("SourcePath", ((ArgumentException)second).ParamName);
		Assert.Equal("SourcePath", third.ParamName);
	}

	/// <summary>A control character in the legacy text is a diagnostic, never an exception.</summary>
	[Fact]
	public void Convert_ControlCharactersInTheLegacyText_AreDiagnosticsNotExceptions()
	{
		// Arrange
		string legacy = "Value A (\\S+)\n\nStart\n  ^a" + (char)1 + (char)2 + " ${A}\n";

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		Assert.False(result.Succeeded);
		Assert.Null(result.Text);
		Assert.All(result.Diagnostics, static diagnostic => Assert.False(IsImporterCode(diagnostic.Code)));
	}

	/// <summary>Problems of the legacy text are diagnostics and never exceptions: malformed, empty, blank and over-long texts all return a result.</summary>
	/// <param name="legacy">The legacy text.</param>
	[Theory]
	[InlineData("")]
	[InlineData("\n")]
	[InlineData("   ")]
	[InlineData("garbage")]
	[InlineData("\u0001\u0002")]
	[InlineData("Value")]
	[InlineData("  ^")]
	[InlineData("Start\n  ^a ${")]
	public void Convert_ProblemsOfTheLegacyText_AreDiagnosticsNotExceptions(string legacy)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(legacy);

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		Assert.False(result.Succeeded);
		Assert.Null(result.Text);
		Assert.NotEmpty(result.Diagnostics);
		Assert.All(result.Diagnostics, static diagnostic => Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity));
	}
}
