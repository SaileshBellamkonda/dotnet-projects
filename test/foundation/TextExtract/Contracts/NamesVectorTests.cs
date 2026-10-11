// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Shared.DiagnosticFormat;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Contracts;

/// <summary>
/// The vector E.NAMES-1 and the rules for names around it (sections 2.3.4 and 7.1): a state name may start with a digit, and a name of
/// exactly 64 characters is accepted; the names of templates in catalogs and libraries have their own rules, tested with the catalog and
/// the library.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class NamesVectorTests
{
	private static readonly string LONG_NAME = new('n', 64);

	/// <summary>E.NAMES-1: a state name that starts with a digit, and a state name of exactly 64 characters, are valid; the template has no diagnostic.</summary>
	[Fact]
	public void Parse_ENames1_StateNameWithADigitFirstAndOf64Characters_IsAccepted()
	{
		// Arrange
		string source = "textextract 1\nfield OK `y`\nstate 80211n\n  match `{{OK}}` then goto " + LONG_NAME + "\nstate " + LONG_NAME + "\n  match `{{OK}}`\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		Assert.True(result.Succeeded, Describe(result.Diagnostics));
		Assert.Empty(result.Diagnostics);
		Assert.Equal(["80211n", LONG_NAME], result.Template!.StateNames.ToArray());
	}

	/// <summary>E.NAMES-1 at run time: the machine goes to the state with the long name, and the state with a digit first is the initial one.</summary>
	[Fact]
	public void Extract_ENames1_GotoTheStateWithTheLongName_Works()
	{
		// Arrange
		string source = "textextract 1\nfield OK `y`\nfield NEXT `z`\nstate 80211n\n  match `{{OK}}` then goto " + LONG_NAME
			+ "\nstate " + LONG_NAME + "\n  match `{{NEXT}}` then emit, goto 80211n\n";
		TextExtractTemplate template = TextExtractTemplate.ParseOrThrow(source);

		// Act
		ExtractResult result = template.Extract("y\nz\ny\nz\n");

		// Assert
		Assert.True(result.Succeeded, Describe(result.Diagnostics));
		Assert.Equal(["""{"OK": "y", "NEXT": "z"}""", """{"OK": "y", "NEXT": "z"}"""], Render(result));
	}

	/// <summary>A state name of 65 characters is one too many, and a field name may not start with a digit.</summary>
	[Fact]
	public void Parse_NamesOverTheRules_AreRefused()
	{
		// Arrange
		string tooLong = "textextract 1\nfield OK `y`\nstate " + new string('n', 65) + "\n  match `{{OK}}`\n";
		string digitField = "textextract 1\nfield 1A `y`\nstate S\n  match `x`\n";

		// Act
		TemplateParseResult longState = TextExtractTemplate.Parse(tooLong);
		TemplateParseResult badField = TextExtractTemplate.Parse(digitField);

		// Assert
		Assert.False(longState.Succeeded);
		Assert.Contains(longState.Diagnostics, static diagnostic => diagnostic.Code == "TX0202");
		Assert.False(badField.Succeeded);
		Assert.Contains(badField.Diagnostics, static diagnostic => diagnostic.Code == "TX0103");
	}

	/// <summary>A field name of exactly 64 characters is accepted as well.</summary>
	[Fact]
	public void Parse_FieldNameOf64Characters_IsAccepted()
	{
		// Arrange
		string source = "textextract 1\nfield " + LONG_NAME + " `y`\nstate S\n  match `{{" + LONG_NAME + "}}`\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		Assert.True(result.Succeeded, Describe(result.Diagnostics));
		Assert.Equal([LONG_NAME], result.Template!.FieldNames.ToArray());
	}
}
