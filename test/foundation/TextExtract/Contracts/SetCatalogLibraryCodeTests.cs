// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Shared;
using static GoldBull.TextExtract.Shared.CatalogParsing;
using static GoldBull.TextExtract.Shared.TemplateTexts;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Contracts;

/// <summary>
/// Tests of the diagnostic codes of template sets, catalogs and libraries (section 6.4 of the TextExtract specification) as the API reports them: the constants of
/// <see cref="DiagnosticCodes"/>, the names <see cref="DiagnosticCodes.GetName(string)"/> returns (unique, and none for the number
/// that is intentionally unassigned), and the severity of each code.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class SetCatalogLibraryCodeTests
{
	/// <summary>The codes of section 6.4 and the catalog reuses of section 6.2, with the names of the tables.</summary>
	public static TheoryData<string, string> Names => new()
	{
		{ "TX2001", "EmptySet" },
		{ "TX2002", "SetMissingKey" },
		{ "TX2003", "SetKeyMismatch" },
		{ "TX2004", "SetDuplicateColumn" },
		{ "TX2010", "CatalogMissingHeader" },
		{ "TX2011", "CatalogUnsupportedVersion" },
		{ "TX2012", "MalformedEntry" },
		{ "TX2013", "InvalidEntryPattern" },
		{ "TX2014", "UnknownTemplate" },
		{ "TX2015", "TemplateFailed" },
		{ "TX2016", "TooManyEntries" },
		{ "TX0001", "TextTooLarge" },
		{ "TX0004", "InvalidCharacter" },
		{ "TX0005", "ControlCharacter" },
		{ "TX0006", "UnterminatedPattern" },
		{ "TX0007", "UnterminatedString" },
		{ "TX0009", "DuplicateHeader" },
		{ "TX0010", "ExpectedKeyword" },
		{ "TX0011", "UnknownKeyword" },
		{ "TX0012", "UnexpectedToken" },
		{ "TX0302", "PatternTooLong" },
		{ "TX1001", "Aborted" },
		{ "TX1002", "InputTooLarge" },
		{ "TX1003", "LineTooLong" },
		{ "TX1004", "TooManyRecords" },
		{ "TX1005", "MatchTimeout" },
		{ "TX1010", "NoRuleMatched" },
	};

	/// <summary>Codes without a name: the number that is intentionally unassigned, the numbers around the assigned ones, and texts that are no code.</summary>
	public static TheoryData<string> UnassignedCodes => new()
	{
		"TX2017",
		"TX2000",
		"TX2005",
		"TX2009",
		"TX2018",
		"TX2099",
		"TX3001",
		"TX3027",
		"TX0000",
		"TX9999",
		"X",
		"2001",
		"TX 2001",
		string.Empty,
		"TX2001 ",
		" TX2001",
	};

	private static IEnumerable<FieldInfo> CodeFields()
	{
		return typeof(DiagnosticCodes).GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly).Where(static field => field.IsLiteral);
	}

	/// <summary>Each code has a constant of its own name that holds its identifier.</summary>
	/// <param name="code">The code.</param>
	/// <param name="name">The name of the code (unused here).</param>
	[Theory]
	[MemberData(nameof(Names))]
	public void Constant_OfACode_HoldsItsOwnIdentifier(string code, string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(code);
		ArgumentNullException.ThrowIfNull(name);

		// Act
		FieldInfo? field = typeof(DiagnosticCodes).GetField(code, BindingFlags.Public | BindingFlags.Static);

		// Assert
		Assert.NotNull(field);
		Assert.True(field.IsLiteral, code + " is not a const.");
		Assert.Equal(typeof(string), field.FieldType);
		Assert.Equal(code, field.GetRawConstantValue());
	}

	/// <summary><c>GetName</c> returns the name of the code that the tables of section 6 give.</summary>
	/// <param name="code">The code.</param>
	/// <param name="name">The name of the code.</param>
	[Theory]
	[MemberData(nameof(Names))]
	public void GetName_OfACode_ReturnsTheNameOfTheSpecification(string code, string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(code);

		// Act & Assert
		Assert.Equal(name, DiagnosticCodes.GetName(code));
	}

	/// <summary>An unknown or unassigned code has no name, and asking is not an error.</summary>
	/// <param name="code">The code.</param>
	[Theory]
	[MemberData(nameof(UnassignedCodes))]
	public void GetName_OfAnUnassignedCode_ReturnsNull(string code)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(code);

		// Act & Assert
		Assert.Null(DiagnosticCodes.GetName(code));
	}

	/// <summary>There is no constant for the number that is intentionally unassigned.</summary>
	[Fact]
	public void Constants_UnassignedNumbers_HaveNoConstant()
	{
		// Act & Assert
		Assert.Null(typeof(DiagnosticCodes).GetField("TX2017", BindingFlags.Public | BindingFlags.Static));
		Assert.Null(typeof(DiagnosticCodes).GetField("TX3001", BindingFlags.Public | BindingFlags.Static));
		Assert.Null(typeof(DiagnosticCodes).GetField("TX3027", BindingFlags.Public | BindingFlags.Static));
	}

	/// <summary>Every constant holds its own name as its value, has a name, and the names are unique among all codes.</summary>
	[Fact]
	public void Constants_AllCodes_HaveUniqueNamesAndTheirOwnIdentifier()
	{
		// Act
		FieldInfo[] fields = [.. CodeFields()];
		string[] names = [.. fields.Select(static field => DiagnosticCodes.GetName((string)field.GetRawConstantValue()!) ?? string.Empty)];

		// Assert
		Assert.NotEmpty(fields);
		Assert.All(fields, static field =>
		{
			Assert.Equal(field.Name, field.GetRawConstantValue());
			Assert.Matches("^TX[0-9]{4}$", field.Name);
		});
		Assert.DoesNotContain(string.Empty, names);
		Assert.Equal(names.Length, names.Distinct(StringComparer.Ordinal).Count());
	}

	/// <summary>The severity of each code of sets, catalogs and libraries is the one of the tables: warnings for TX2004 and TX1010, errors for the rest.</summary>
	[Fact]
	public void Severity_OfSetCatalogAndLibraryCodes_IsAsSpecified()
	{
		// Arrange
		Dictionary<string, DiagnosticSeverity> seen = [];
		void Collect(IEnumerable<Diagnostic> diagnostics)
		{
			foreach (Diagnostic diagnostic in diagnostics)
			{
				seen[diagnostic.Code] = diagnostic.Severity;
			}
		}

		RecordingSource source = new RecordingSource()
			.Add("keyed", KEYED_ID_NAME)
			.Add("again", KEYED_ID_NAME)
			.Add("broken", "textextract 1\nfield A `x`\n");
		TemplateLibrary library = source.CreateLibrary("catalog 1\nentry `p` `warn` uses keyed, again\nentry `p` `gone` uses missing\nentry `p` `fail` uses broken");

		// Act
		Collect(TemplateSet.Create("s", []).Diagnostics);
		Collect(TemplateSet.Create("s", [Compile(KEYED_ID_NAME), Compile(UNKEYED_CODE_IP)]).Diagnostics);
		Collect(TemplateSet.Create("s", [Compile(KEYED_ID_NAME), Compile(KEYED_ID_SLOT)]).Diagnostics);
		Collect(TemplateSet.Create("s", [Compile(KEYED_ID_NAME), Compile(KEYED_ID_NAME)]).Diagnostics);
		Collect(Parse("entry `a` `b` uses t").Diagnostics);
		Collect(Parse("catalog 2").Diagnostics);
		Collect(Parse("catalog 1\nentry `a`").Diagnostics);
		Collect(Parse("catalog 1\nentry `(` `b` uses t").Diagnostics);
		Collect(Parse("catalog 1\nentry `a` `b` uses t\nentry `a` `b` uses t", CatalogOptions.Default with { MaxEntries = 1 }).Diagnostics);
		Collect(library.Find("p", "warn")!.Diagnostics);
		Collect(library.Find("p", "gone")!.Diagnostics);
		Collect(library.Find("p", "fail")!.Diagnostics);

		// Assert
		Assert.Equal(DiagnosticSeverity.Error, seen["TX2001"]);
		Assert.Equal(DiagnosticSeverity.Error, seen["TX2002"]);
		Assert.Equal(DiagnosticSeverity.Error, seen["TX2003"]);
		Assert.Equal(DiagnosticSeverity.Warning, seen["TX2004"]);
		Assert.Equal(DiagnosticSeverity.Error, seen["TX2010"]);
		Assert.Equal(DiagnosticSeverity.Error, seen["TX2011"]);
		Assert.Equal(DiagnosticSeverity.Error, seen["TX2012"]);
		Assert.Equal(DiagnosticSeverity.Error, seen["TX2013"]);
		Assert.Equal(DiagnosticSeverity.Error, seen["TX2014"]);
		Assert.Equal(DiagnosticSeverity.Error, seen["TX2015"]);
		Assert.Equal(DiagnosticSeverity.Error, seen["TX2016"]);
	}

	/// <summary>A set with only a warning is created, and a catalog never has a warning: the failures of a catalog are all errors.</summary>
	[Fact]
	public void Severity_CatalogDiagnostics_AreAllErrors()
	{
		// Act
		CatalogParseResult[] results =
		[
			Parse("catalog 2\nentry `(` `)` uses bad/name\nentry\nentry `a` `b` uses t,\n`x`\nunknown\ncatalog 1 extra"),
			Parse("catalog 1\nentry `a` `b` uses t\nentry `c` `d` uses u", CatalogOptions.Default with { MaxEntries = 1 }),
			Parse("catalog 1\nentry `abcdef` `b` uses t", CatalogOptions.Default with { MaxPatternChars = 5 }),
			Parse("catalog 1\n", CatalogOptions.Default with { MaxCatalogChars = 3 }),
		];

		// Assert
		Assert.All(results, static result =>
		{
			Assert.False(result.Succeeded);
			Assert.NotEmpty(result.Diagnostics);
			Assert.All(result.Diagnostics, static diagnostic => Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity));
		});
	}
}
