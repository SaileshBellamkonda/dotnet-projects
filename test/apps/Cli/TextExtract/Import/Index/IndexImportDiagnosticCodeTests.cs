// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Index.IndexImportSupport;

namespace GoldBull.Apps.Cli.TextExtract.Import.Index;

/// <summary>
/// One test per diagnostic code of the index importer (TX3101 to TX3106, section 6.5): the code, its severity, the line it points
/// at, the column (always 1 for the importer's own diagnostics) and the name that <see cref="ImportDiagnosticCodes.GetName(string)"/>
/// gives it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class IndexImportDiagnosticCodeTests
{
	private static void AssertOnlyError(ImportResult result, string code, int line, string name)
	{
		Assert.False(result.Succeeded);
		Assert.Null(result.Text);
		Diagnostic diagnostic = Assert.Single(result.Diagnostics);
		Assert.Equal(code, diagnostic.Code);
		Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
		Assert.Equal(line, diagnostic.Line);
		Assert.Equal(1, diagnostic.Column);
		Assert.Equal(name, ImportDiagnosticCodes.GetName(code));
	}

	/// <summary>TX3101 (IndexHeaderMissing): the first line that is neither blank nor a comment is not the column header; it points at that line.</summary>
	[Fact]
	public void Convert_TX3101_FirstSignificantLineIsNotTheHeader_ReportsIndexHeaderMissing()
	{
		// Arrange
		string legacy = Legacy("""
			# a comment

			x.textfsm, .*, p, c
			""");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertOnlyError(result, "TX3101", 3, "IndexHeaderMissing");
	}

	/// <summary>TX3102 (MalformedIndexEntry): an entry with fewer than four non-empty fields.</summary>
	[Fact]
	public void Convert_TX3102_EntryWithAnEmptyCommand_ReportsMalformedIndexEntry()
	{
		// Arrange
		string legacy = Legacy("""
			Template, Hostname, Platform, Command
			x.textfsm, .*, p, c
			y.textfsm, .*, p,
			""");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertOnlyError(result, "TX3102", 3, "MalformedIndexEntry");
	}

	/// <summary>TX3103 (UnsupportedHostname): a hostname other than <c>.*</c> and <c>.*^</c>.</summary>
	[Fact]
	public void Convert_TX3103_HostnameThatIsNotMatchAll_ReportsUnsupportedHostname()
	{
		// Arrange
		string legacy = Legacy("""
			Template, Hostname, Platform, Command
			x.textfsm, .*, p, c
			y.textfsm, .+, p, c
			""");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertOnlyError(result, "TX3103", 3, "UnsupportedHostname");
	}

	/// <summary>TX3104 (InvalidIndexTemplateName): a template name outside the template-name syntax.</summary>
	[Fact]
	public void Convert_TX3104_TemplateNameWithAnInvalidCharacter_ReportsInvalidIndexTemplateName()
	{
		// Arrange
		string legacy = Legacy("""
			Template, Hostname, Platform, Command
			x.textfsm, .*, p, c
			y/z.textfsm, .*, p, c
			""");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertOnlyError(result, "TX3104", 3, "InvalidIndexTemplateName");
	}

	/// <summary>TX3105 (InvalidCompletion): an empty, nested or unbalanced <c>[[ ]]</c> group.</summary>
	[Fact]
	public void Convert_TX3105_NestedCompletionGroup_ReportsInvalidCompletion()
	{
		// Arrange
		string legacy = Legacy("""
			Template, Hostname, Platform, Command
			x.textfsm, .*, p, sh[[ow]]
			y.textfsm, .*, p, sh[[o[[w]]]]
			""");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertOnlyError(result, "TX3105", 3, "InvalidCompletion");
	}

	/// <summary>TX3106 (UntranslatableIndexPattern): a construct that is not translated in the platform or command pattern.</summary>
	[Fact]
	public void Convert_TX3106_PythonNamedBackReferenceInTheCommand_ReportsUntranslatableIndexPattern()
	{
		// Arrange
		string legacy = Legacy("""
			Template, Hostname, Platform, Command
			x.textfsm, .*, p, show (?P<v>\S+) (?P=v)
			""");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertOnlyError(result, "TX3106", 2, "UntranslatableIndexPattern");
	}

	/// <summary>The codes TX3101 to TX3106 are all errors with a name in the table of section 6.5.</summary>
	/// <param name="code">The code.</param>
	/// <param name="name">Its name.</param>
	[Theory]
	[InlineData("TX3101", "IndexHeaderMissing")]
	[InlineData("TX3102", "MalformedIndexEntry")]
	[InlineData("TX3103", "UnsupportedHostname")]
	[InlineData("TX3104", "InvalidIndexTemplateName")]
	[InlineData("TX3105", "InvalidCompletion")]
	[InlineData("TX3106", "UntranslatableIndexPattern")]
	public void GetName_IndexImporterCode_IsTheNameOfTheTable(string code, string name)
	{
		// Act
		string? actual = ImportDiagnosticCodes.GetName(code);

		// Assert
		Assert.Equal(name, actual);
	}
}
