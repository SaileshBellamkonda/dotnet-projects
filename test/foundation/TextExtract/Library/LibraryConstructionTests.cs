// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Shared;
using static GoldBull.TextExtract.Shared.CatalogParsing;
using static GoldBull.TextExtract.Shared.DiagnosticFormat;
using static GoldBull.TextExtract.Shared.TemplateTexts;

namespace GoldBull.TextExtract.Library;

/// <summary>
/// Tests of the construction of a <see cref="TemplateLibrary"/> (sections 7.2, 8.4, 8.7 and 8.9): the arguments, the options that
/// the library reads its templates with, the catalog it exposes, and the promise that nothing is read before it is needed.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LibraryConstructionTests
{
	private const string CATALOG = "catalog 1\nentry `p` `c` uses t\n";

	/// <summary>The cases of template options that must be refused: the property, and its value (a count, or for the timeout a number of ticks).</summary>
	public static TheoryData<string, long> InvalidValues => new()
	{
		{ "MaxTemplateChars", 0 },
		{ "MaxFields", 0 },
		{ "MaxStates", -1 },
		{ "MaxRules", 0 },
		{ "MaxRulesPerState", -1 },
		{ "MaxPatternChars", 0 },
		{ "MaxExpandedPatternChars", -1 },
		{ "MaxNameChars", 0 },
		{ "MatchTimeout", 0 },
		{ "MatchTimeout", -5 },
		{ "MatchTimeout", Timeout.InfiniteTimeSpan.Ticks },
		{ "MatchTimeout", TimeSpan.FromMilliseconds(2_147_483_647).Ticks },
	};

	private static TemplateOptions WithValue(string property, long value)
	{
		TemplateLimits limits = TemplateLimits.Default;
		return property switch
		{
			"MaxTemplateChars" => TemplateOptions.Default with { Limits = limits with { MaxTemplateChars = (int)value } },
			"MaxFields" => TemplateOptions.Default with { Limits = limits with { MaxFields = (int)value } },
			"MaxStates" => TemplateOptions.Default with { Limits = limits with { MaxStates = (int)value } },
			"MaxRules" => TemplateOptions.Default with { Limits = limits with { MaxRules = (int)value } },
			"MaxRulesPerState" => TemplateOptions.Default with { Limits = limits with { MaxRulesPerState = (int)value } },
			"MaxPatternChars" => TemplateOptions.Default with { Limits = limits with { MaxPatternChars = (int)value } },
			"MaxExpandedPatternChars" => TemplateOptions.Default with { Limits = limits with { MaxExpandedPatternChars = (int)value } },
			"MaxNameChars" => TemplateOptions.Default with { Limits = limits with { MaxNameChars = (int)value } },
			"MatchTimeout" => TemplateOptions.Default with { MatchTimeout = TimeSpan.FromTicks(value) },
			_ => throw new ArgumentOutOfRangeException(nameof(property), property, "Unknown property."),
		};
	}

	/// <summary>A null catalog is an <see cref="ArgumentNullException"/> naming <c>catalog</c>.</summary>
	[Fact]
	public void Constructor_NullCatalog_ThrowsArgumentNullException()
	{
		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => new TemplateLibrary(null!, static _ => null));

		// Assert
		Assert.Equal("catalog", exception.ParamName);
	}

	/// <summary>A null source is an <see cref="ArgumentNullException"/> naming <c>templateSource</c>.</summary>
	[Fact]
	public void Constructor_NullSource_ThrowsArgumentNullException()
	{
		// Arrange
		TemplateCatalog catalog = ParseValid(CATALOG);

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => new TemplateLibrary(catalog, null!));

		// Assert
		Assert.Equal("templateSource", exception.ParamName);
	}

	/// <summary>With both arguments null the exception is the null exception, for one of them.</summary>
	[Fact]
	public void Constructor_BothNull_ThrowsArgumentNullException()
	{
		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => new TemplateLibrary(null!, null!));
	}

	/// <summary>A limit of zero or less, or a timeout outside the range, makes the constructor throw <see cref="ArgumentOutOfRangeException"/> naming the property, before any work.</summary>
	/// <param name="property">The property that is invalid.</param>
	/// <param name="value">Its value: a count, or for the timeout a number of ticks.</param>
	[Theory]
	[MemberData(nameof(InvalidValues))]
	public void Constructor_InvalidOptions_ThrowsArgumentOutOfRangeNamingTheProperty(string property, long value)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(property);
		TemplateCatalog catalog = ParseValid(CATALOG);
		RecordingSource source = new();
		TemplateOptions options = WithValue(property, value);

		// Act
		ArgumentOutOfRangeException exception = Assert.Throws<ArgumentOutOfRangeException>(() => new TemplateLibrary(catalog, source.Read, options));

		// Assert
		bool named = (exception.ParamName?.Contains(property, StringComparison.Ordinal) ?? false)
			|| exception.Message.Contains(property, StringComparison.Ordinal);
		Assert.True(named, "The exception does not name '" + property + "': " + exception.Message);
		Assert.Empty(source.Calls);
	}

	/// <summary>The null check comes before the check of the options.</summary>
	[Fact]
	public void Constructor_NullCatalogAndInvalidOptions_ThrowsArgumentNullFirst()
	{
		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => new TemplateLibrary(null!, static _ => null, WithValue("MaxFields", 0)));
	}

	/// <summary>Null options mean the defaults.</summary>
	[Fact]
	public void Constructor_NullOptions_MeansTheDefaults()
	{
		// Arrange
		RecordingSource source = new RecordingSource().Add("t", KEYED_ID_NAME);
		TemplateLibrary withNull = new(ParseValid(CATALOG), source.Read, null);
		TemplateLibrary withDefault = new(ParseValid(CATALOG), source.Read, TemplateOptions.Default);

		// Act
		TemplateParseResult a = withNull.GetTemplate("t");
		TemplateParseResult b = withDefault.GetTemplate("t");

		// Assert
		Assert.True(a.Succeeded);
		Assert.True(b.Succeeded);
		Assert.Equal(a.Template!.FieldNames.ToArray(), b.Template!.FieldNames.ToArray());
	}

	/// <summary>The catalog of the library is the catalog given.</summary>
	[Fact]
	public void Catalog_Property_IsTheCatalogGiven()
	{
		// Arrange
		TemplateCatalog catalog = ParseValid(CATALOG);

		// Act
		TemplateLibrary library = new(catalog, static _ => null);

		// Assert
		Assert.Same(catalog, library.Catalog);
		Assert.Same(catalog, library.Catalog);
	}

	/// <summary>The constructor reads nothing and so does a lookup with no matching entry; the source is called only when a template is needed.</summary>
	[Fact]
	public void Library_Creation_NeverCallsTheSource()
	{
		// Arrange
		RecordingSource source = new RecordingSource().Add("t", KEYED_ID_NAME);

		// Act
		TemplateLibrary library = new(ParseValid(CATALOG), source.Read);
		_ = library.Catalog;
		_ = library.Find("other", "c");

		// Assert
		Assert.Empty(source.Calls);
	}

	/// <summary>The options given to the library are the options of every template it reads: a lookup with a limit of one field fails with the fatal TX0110 behind TX2015.</summary>
	[Fact]
	public void Find_LibraryOptions_AreUsedToReadTheTemplatesOfALookup()
	{
		// Arrange
		RecordingSource source = new RecordingSource().Add("t", KEYED_ID_NAME);
		TemplateOptions options = TemplateOptions.Default with { Limits = TemplateLimits.Default with { MaxFields = 1 } };
		TemplateLibrary library = new(ParseValid(CATALOG), source.Read, options);

		// Act
		LibraryLookup lookup = library.Find("p", "c")!;

		// Assert
		Assert.False(lookup.Succeeded);
		Assert.Equal(["TX2015 2:0 (Source t)", "TX0110 3:1 (Source t)"], Render(lookup.Diagnostics));
	}

	/// <summary>The options object is not changed by the library.</summary>
	[Fact]
	public void Constructor_Options_AreNotChanged()
	{
		// Arrange
		TemplateOptions options = TemplateOptions.Default with { MatchTimeout = TimeSpan.FromSeconds(3) };
		TemplateOptions copy = options with { };

		// Act
		TemplateLibrary library = new(ParseValid(CATALOG), static _ => null, options);
		_ = library.GetTemplate("t");

		// Assert
		Assert.Equal(copy, options);
	}
}
