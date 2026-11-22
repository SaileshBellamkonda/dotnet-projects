// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Index.IndexImportSupport;
using static GoldBull.Apps.Cli.TextExtract.Harness.DiagnosticFormat;
using static GoldBull.Apps.Cli.TextExtract.Harness.ListContract;

namespace GoldBull.Apps.Cli.TextExtract.Import.Index;

/// <summary>
/// Tests of the contract of <see cref="ImportResult"/> (section 6.5 and sections 2, 3.6 and 3.8 of docs/dev/textextract/converter-spec.md): <c>Succeeded</c> exactly when no error was
/// reported, <c>Text</c> null unless it succeeded, the order of the diagnostics, the diagnostics of the verification parse
/// appended unchanged, and the read-only lists.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class IndexImportResultTests
{
	/// <summary>Legacy indexes of every kind of outcome: converted clean, converted with information, rejected by the importer, rejected up front, rejected by the verification parse.</summary>
	public static TheoryData<string> Indexes => new()
	{
		HEADER_LINE + "\nx.textfsm, .*, p, c\n",
		HEADER_LINE + "\nx.textfsm, .*, p, a{,2}\n",
		HEADER_LINE + "\n",
		string.Empty,
		"# only a comment\n",
		HEADER_LINE + "\nx.textfsm, core, p, c\n",
		HEADER_LINE + "\nx.textfsm, .*, p, c\ny.textfsm, .*, p\nz.textfsm, .*, (p, c\n",
		HEADER_LINE + "\nx.textfsm, .*, (p, c\n",
		HEADER_LINE + "\nx.textfsm, .*, p, show (\n",
	};

	/// <summary><c>Succeeded</c> is true exactly when there is no error diagnostic, and <c>Text</c> is null exactly when it is false.</summary>
	/// <param name="legacy">The legacy index.</param>
	[Theory]
	[MemberData(nameof(Indexes))]
	public void Convert_Result_SucceededTextAndDiagnosticsAgree(string legacy)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(legacy);

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		bool hasError = result.Diagnostics.Any(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		Assert.Equal(!hasError, result.Succeeded);
		Assert.Equal(result.Succeeded, result.Text is not null);
	}

	/// <summary>A result that succeeded may still carry information and warnings, and its text is there.</summary>
	[Fact]
	public void Convert_InformationOnly_StillSucceedsWithTheText()
	{
		// Arrange
		string legacy = HEADER_LINE + "\nx.textfsm, .*, p, a{,2}\n";

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		Assert.True(result.Succeeded);
		Assert.Equal("catalog 1\n\nentry `p` `a{0,2}` uses x\n", result.Text);
		Diagnostic diagnostic = Assert.Single(result.Diagnostics);
		Assert.Equal(("TX3051", DiagnosticSeverity.Info), (diagnostic.Code, diagnostic.Severity));
	}

	/// <summary>A clean conversion has no diagnostic at all.</summary>
	[Fact]
	public void Convert_CleanIndex_HasNoDiagnostic()
	{
		// Act
		ImportResult result = ConvertIndex(HEADER_LINE + "\nx.textfsm, .*, p, c\n");

		// Assert
		Assert.True(result.Succeeded);
		Assert.Empty(result.Diagnostics);
	}

	/// <summary>
	/// The importer's own diagnostics are returned sorted by line, whatever the order in which the checks found them; the information
	/// of a line that passes its checks is reported although other lines of the index fail.
	/// </summary>
	[Fact]
	public void Convert_OwnDiagnostics_AreSortedByLine()
	{
		// Arrange
		string legacy = Legacy("""
			Template, Hostname, Platform, Command
			a.textfsm, core, p, c
			# comment
			b.textfsm, .*, p
			c.textfsm, .*, p, sh[[]]
			d.textfsm, .*, p, c{,2}
			e.textfsm, .*, p, (?P<x>y)
			""");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX3103 2:1", "TX3102 4:1", "TX3105 5:1", "TX3051 6:1", "TX3106 7:1");
		int[] lines = [.. result.Diagnostics.Select(static diagnostic => diagnostic.Line)];
		Assert.Equal([.. lines.Order()], lines);
	}

	/// <summary>The importer's own diagnostics all have column 1.</summary>
	[Fact]
	public void Convert_OwnDiagnostics_HaveColumnOne()
	{
		// Arrange
		string legacy = HEADER_LINE + "\n  a.textfsm , core, p, c{,2}\n\tb.textfsm, .*, p\n  c.textfsm, .*, p, d{,2}\n";

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		Assert.Equal(["TX3103", "TX3102", "TX3051"], result.Diagnostics.Select(static diagnostic => diagnostic.Code).ToArray());
		Assert.All(result.Diagnostics, static diagnostic => Assert.Equal(1, diagnostic.Column));
	}

	/// <summary>The lists of a result are read-only for the caller (section 8.1).</summary>
	[Fact]
	public void Convert_Diagnostics_AreReadOnly()
	{
		// Arrange
		ImportResult failed = ConvertIndex("x");
		ImportResult succeeded = ConvertIndex(HEADER_LINE + "\nx.textfsm, .*, p, a{,2}\n");
		Diagnostic sample = new("TX0000", DiagnosticSeverity.Info, "sample", 0, 0);

		// Act & Assert
		AssertReadOnlyList(failed.Diagnostics, sample);
		AssertReadOnlyList(succeeded.Diagnostics, sample);
	}

	/// <summary>
	/// The diagnostics of the verification parse follow the importer's own, unchanged and in their own order; their positions refer to
	/// the produced text. Here the reader's error (line 3 of the produced text) comes after information of a later legacy line.
	/// </summary>
	[Fact]
	public void Convert_VerificationDiagnostics_AreAppendedAfterTheImportersOwn()
	{
		// Arrange
		string legacy = Legacy("""
			Template, Hostname, Platform, Command
			a.textfsm, .*, (p, c
			# one
			# two
			b.textfsm, .*, p, x{,2}
			""");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX3051 5:1", "TX2013 3:7");
		Assert.Equal(DiagnosticSeverity.Info, result.Diagnostics[0].Severity);
		Assert.Equal(DiagnosticSeverity.Error, result.Diagnostics[1].Severity);
		Assert.StartsWith("The platform pattern cannot be compiled (", result.Diagnostics[1].Message, StringComparison.Ordinal);
	}

	/// <summary>The positions of the verification parse count the notice: with it every produced line is five lines further down.</summary>
	[Fact]
	public void Convert_VerificationDiagnostics_CountTheLinesOfTheNotice()
	{
		// Arrange
		string legacy = HEADER_LINE + "\na.textfsm, .*, (p, c\nb.textfsm, .*, p, show (\n";

		// Act
		ImportResult without = ConvertIndex(legacy, Options(includeNotice: false));
		ImportResult with = ConvertIndex(legacy, Options(includeNotice: true));

		// Assert
		AssertRejected(without, "TX2013 3:7", "TX2013 4:11");
		AssertRejected(with, "TX2013 8:7", "TX2013 9:11");
	}

	/// <summary>An unknown <c>goto</c> target in a converted template surfaces from the verification parse as TX0220, at the produced text.</summary>
	[Fact]
	public void Convert_Template_UnknownTransitionTarget_SurfacesFromTheVerificationParse()
	{
		// Arrange
		string legacy = "Value A (\\S+)\n\nStart\n  ^a ${A} -> Nowhere\n";

		// Act
		ImportResult result = ConvertTemplate(legacy);

		// Assert
		AssertRejected(result, "TX0220 6:29");
	}

	/// <summary>A warning of the verification parse, an unused field, does not fail a conversion and is returned with the text.</summary>
	[Fact]
	public void Convert_Template_UnusedValue_SucceedsWithTheReadersWarning()
	{
		// Arrange
		string legacy = "Value A (\\S+)\nValue B (\\S+)\n\nStart\n  ^a ${A}\n";

		// Act
		ImportResult result = ConvertTemplate(legacy);

		// Assert
		AssertConverted(result, "textextract 1\n\nfield A `\\S+`\nfield B `\\S+`\n\nstate Start\n  match `a {{A}}`\n", "TX0112 4:7");
		Assert.Equal(DiagnosticSeverity.Warning, Assert.Single(result.Diagnostics).Severity);
	}

	/// <summary>A failed template conversion has no text, and a template that fails the importer's checks is not verified.</summary>
	[Fact]
	public void Convert_Template_ImporterError_HasNoTextAndNoVerificationDiagnostics()
	{
		// Arrange
		string legacy = "Value A (\\S+)\n\nStart\n  ^a ${A} -> Nowhere\n  ^b ${B}\n";

		// Act
		ImportResult result = ConvertTemplate(legacy);

		// Assert
		AssertRejected(result, "TX3026 5:1");
	}
}
