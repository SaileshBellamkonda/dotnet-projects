// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Shared;
using static GoldBull.TextExtract.Shared.DiagnosticFormat;
using static GoldBull.TextExtract.Shared.TemplateTexts;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Library;

/// <summary>
/// Tests of <see cref="TemplateLibrary.GetTemplate(string)"/> (sections 6.4 and 8.7): the diagnostics of one template with the name as
/// the source, the failed result for a name the source lacks or a name outside the syntax of template names, and the rules for
/// names; the vector E.LIBRARY-3.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class LibraryGetTemplateTests
{
	private const string PRESENT = """
		textextract 1
		field ID `\d+`
		field UNUSED `\S+`
		state Start
				match `{{ID}}` then emit
		""";

	private const string BROKEN = """
		textextract 1
		field ID `\d+`
		""";

	/// <summary>Names outside the syntax of template names: they are answered with TX2014 and never handed to the source.</summary>
	public static TheoryData<string> InvalidNames => new()
	{
		"a/b",
		"a\\b",
		"..",
		".",
		".hidden",
		"-x",
		"a b",
		" a",
		"a ",
		"a:b",
		"a*",
		"a;b",
		"caf\u00e9",
		"../etc/passwd",
		"C:\\temp",
		"~/x",
		string.Empty,
	};

	/// <summary>Names inside the syntax; the source is asked for them.</summary>
	public static TheoryData<string> ValidNames => new()
	{
		"a",
		"A",
		"9",
		"_",
		"a.b",
		"A-b_c",
		"_x",
		"9lives",
		"x.",
		"x-",
		"1.2.3",
		"a..b",
		new string('n', 128),
	};

	private static TemplateLibrary Library(RecordingSource source)
	{
		return source.CreateLibrary("catalog 1\nentry `p` `c` uses present");
	}

	/// <summary>E.LIBRARY-3: the calls in the order of the vector, with the results the vector gives, and the names the source received.</summary>
	[Fact]
	public void GetTemplate_ELibrary3_TheSequenceOfTheVector()
	{
		// Arrange
		RecordingSource source = new RecordingSource().Add("present", PRESENT).Add("broken", BROKEN);
		TemplateLibrary library = Library(source);

		// Act
		TemplateParseResult absent = library.GetTemplate("absent");
		TemplateParseResult slash = library.GetTemplate("a/b");
		TemplateParseResult present = library.GetTemplate("present");
		TemplateParseResult presentAgain = library.GetTemplate("present");
		TemplateParseResult broken = library.GetTemplate("broken");
		TemplateParseResult dots = library.GetTemplate("..");
		TemplateParseResult empty = library.GetTemplate(string.Empty);

		// Assert
		AssertFailedWith(absent, "TX2014 0:0 (Source absent)");
		AssertFailedWith(slash, "TX2014 0:0 (Source a/b)");
		Assert.True(present.Succeeded);
		Assert.NotNull(present.Template);
		Assert.Equal(["TX0112 3:7 (Source present)"], Render(present.Diagnostics));
		Assert.True(presentAgain.Succeeded);
		Assert.Equal(["TX0112 3:7 (Source present)"], Render(presentAgain.Diagnostics));
		AssertFailedWith(broken, "TX0204 1:1 (Source broken)", "TX0112 2:7 (Source broken)");
		AssertFailedWith(dots, "TX2014 0:0 (Source ..)");
		AssertFailedWith(empty, "TX2014 0:0 (Source \"\")");
		Assert.Equal(["absent", "present", "broken"], source.Calls.ToArray());
	}

	/// <summary>E.LIBRARY-3: the template of the second call for a name that parses is the one of the first: it is read once however often it is asked for.</summary>
	[Fact]
	public void GetTemplate_ELibrary3_ANameThatParsesIsReadOnce()
	{
		// Arrange
		RecordingSource source = new RecordingSource().Add("present", PRESENT);
		TemplateLibrary library = Library(source);

		// Act
		TemplateParseResult first = library.GetTemplate("present");
		TemplateParseResult second = library.GetTemplate("present");

		// Assert
		Assert.Same(first.Template, second.Template);
		Assert.Equal(1, source.CountOf("present"));
	}

	private static void AssertFailedWith(TemplateParseResult result, params IReadOnlyList<string> diagnostics)
	{
		Assert.False(result.Succeeded, Describe(result.Diagnostics));
		Assert.Null(result.Template);
		Assert.Equal(diagnostics, Render(result.Diagnostics));
	}

	/// <summary>A name the source lacks gives a failed result whose only diagnostic is TX2014 at 0:0 with the name as the source, and the message names it.</summary>
	[Fact]
	public void GetTemplate_NameTheSourceLacks_ReportsUnknownTemplateAtZero()
	{
		// Arrange
		RecordingSource source = new();
		TemplateLibrary library = Library(source);

		// Act
		TemplateParseResult result = library.GetTemplate("absent");

		// Assert
		AssertFailedWith(result, "TX2014 0:0 (Source absent)");
		Assert.Equal(DiagnosticSeverity.Error, result.Diagnostics[0].Severity);
		Assert.Equal("Template 'absent' was not found by the template source.", result.Diagnostics[0].Message);
		Assert.Equal("absent: TX2014 Error: Template 'absent' was not found by the template source.", result.Diagnostics[0].ToString());
	}

	/// <summary>A name outside the syntax is TX2014 at 0:0 with the name as the source, and the source is not asked about it.</summary>
	/// <param name="name">The name.</param>
	[Theory]
	[MemberData(nameof(InvalidNames))]
	public void GetTemplate_NameOutsideTheSyntax_ReportsUnknownTemplateWithoutAskingTheSource(string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);
		RecordingSource source = new RecordingSource().Add(name, PRESENT);
		TemplateLibrary library = Library(source);

		// Act
		TemplateParseResult result = library.GetTemplate(name);

		// Assert
		AssertFailedWith(result, "TX2014 0:0 (Source " + (name.Length == 0 ? "\"\"" : name) + ")");
		Assert.Empty(source.Calls);
	}

	/// <summary>A name of more than 128 characters is outside the syntax: the source is not asked, and the diagnostic is TX2014 at 0:0 with a source that starts with the name.</summary>
	[Fact]
	public void GetTemplate_NameOf129Characters_IsOutsideTheSyntax()
	{
		// Arrange
		string name = new('n', 129);
		RecordingSource source = new RecordingSource().Add(name, PRESENT);
		TemplateLibrary library = Library(source);

		// Act
		TemplateParseResult result = library.GetTemplate(name);

		// Assert
		Assert.False(result.Succeeded);
		Assert.Null(result.Template);
		Diagnostic diagnostic = Assert.Single(result.Diagnostics);
		Assert.Equal("TX2014", diagnostic.Code);
		Assert.Equal(0, diagnostic.Line);
		Assert.Equal(0, diagnostic.Column);
		Assert.NotNull(diagnostic.Source);
		Assert.StartsWith(name[..64], diagnostic.Source, StringComparison.Ordinal);
		Assert.Empty(source.Calls);
	}

	/// <summary>A name inside the syntax, up to 128 characters, is handed to the source, as it is, and a template it returns parses.</summary>
	/// <param name="name">The name.</param>
	[Theory]
	[MemberData(nameof(ValidNames))]
	public void GetTemplate_NameInsideTheSyntax_IsHandedToTheSource(string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);
		RecordingSource source = new RecordingSource().Add(name, PRESENT);
		TemplateLibrary library = Library(source);

		// Act
		TemplateParseResult result = library.GetTemplate(name);

		// Assert
		Assert.True(result.Succeeded, Describe(result.Diagnostics));
		Assert.NotNull(result.Template);
		Assert.Equal([name], source.Calls.ToArray());
		Assert.Equal(["TX0112 3:7 (Source " + name + ")"], Render(result.Diagnostics));
	}

	/// <summary>Names are case-sensitive: <c>Present</c> is another name than <c>present</c>, and the source is asked for each.</summary>
	[Fact]
	public void GetTemplate_NamesDifferingInCase_AreDifferentNames()
	{
		// Arrange
		RecordingSource source = new RecordingSource().Add("present", PRESENT);
		TemplateLibrary library = Library(source);

		// Act
		TemplateParseResult lower = library.GetTemplate("present");
		TemplateParseResult upper = library.GetTemplate("Present");

		// Assert
		Assert.True(lower.Succeeded);
		AssertFailedWith(upper, "TX2014 0:0 (Source Present)");
		Assert.Equal(["present", "Present"], source.Calls.ToArray());
	}

	/// <summary>A template that does not parse gives its own diagnostics, each with the name as the source, and no TX2015, which belongs to a lookup.</summary>
	[Fact]
	public void GetTemplate_TemplateThatDoesNotParse_GivesItsOwnDiagnosticsOnly()
	{
		// Arrange
		RecordingSource source = new RecordingSource().Add("broken", BROKEN);
		TemplateLibrary library = Library(source);

		// Act
		TemplateParseResult result = library.GetTemplate("broken");

		// Assert
		AssertFailedWith(result, "TX0204 1:1 (Source broken)", "TX0112 2:7 (Source broken)");
		Assert.DoesNotContain(result.Diagnostics, static diagnostic => diagnostic.Code == "TX2015");
		Assert.Equal("The template declares no states.", result.Diagnostics[0].Message);
	}

	/// <summary>The warnings of a template that parses carry the name as the source and the positions of the template.</summary>
	[Fact]
	public void GetTemplate_TemplateWithWarnings_SucceedsWithThemAndTheName()
	{
		// Arrange
		RecordingSource source = new RecordingSource().Add("present", PRESENT);
		TemplateLibrary library = Library(source);

		// Act
		TemplateParseResult result = library.GetTemplate("present");

		// Assert
		Assert.True(result.Succeeded);
		Diagnostic warning = Assert.Single(result.Diagnostics);
		Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
		Assert.Equal("Field 'UNUSED' is never referenced by a rule; its value is always empty.", warning.Message);
		Assert.Equal("present", warning.Source);
	}

	/// <summary>The template that <c>GetTemplate</c> returns extracts like any other.</summary>
	[Fact]
	public void GetTemplate_Template_Extracts()
	{
		// Arrange
		RecordingSource source = new RecordingSource().Add("hosts", HOSTS);
		TemplateLibrary library = Library(source);

		// Act
		TemplateParseResult result = library.GetTemplate("hosts");
		ExtractResult extracted = result.Template!.Extract(Fence(HOSTS_AND_ADDRESSES_TEXT));

		// Assert
		Assert.True(extracted.Succeeded);
		Assert.Equal(["""{"ID": "1", "NAME": "a"}""", """{"ID": "2", "NAME": "b"}""", """{"ID": "1", "NAME": "c"}"""], Render(extracted));
	}

	/// <summary>A null name is an <see cref="ArgumentNullException"/> naming <c>name</c>, and the empty name is not an exception.</summary>
	[Fact]
	public void GetTemplate_NullName_ThrowsArgumentNullException()
	{
		// Arrange
		TemplateLibrary library = Library(new RecordingSource());

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => library.GetTemplate(null!));

		// Assert
		Assert.Equal("name", exception.ParamName);
		Assert.False(library.GetTemplate(string.Empty).Succeeded);
	}

	/// <summary>The options of the library are the options of its templates: a limit of one field refuses a template with two, fatally, with the name as the source.</summary>
	[Fact]
	public void GetTemplate_LibraryOptions_AreUsedToReadTheTemplates()
	{
		// Arrange
		RecordingSource source = new RecordingSource().Add("two_fields", KEYED_ID_NAME);
		TemplateOptions options = TemplateOptions.Default with { Limits = TemplateLimits.Default with { MaxFields = 1 } };
		TemplateLibrary library = source.CreateLibrary("catalog 1\nentry `p` `c` uses two_fields", options);

		// Act
		TemplateParseResult strict = library.GetTemplate("two_fields");
		TemplateParseResult lenient = Library(new RecordingSource().Add("two_fields", KEYED_ID_NAME)).GetTemplate("two_fields");

		// Assert
		AssertFailedWith(strict, "TX0110 3:1 (Source two_fields)");
		Assert.True(lenient.Succeeded);
	}
}
