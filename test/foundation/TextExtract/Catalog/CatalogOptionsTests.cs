// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Shared.CatalogParsing;

namespace GoldBull.TextExtract.Catalog;

/// <summary>
/// Tests of <see cref="CatalogOptions"/> (sections 7.2, 7.4 and 8.4): the defaults, the <c>with</c> expression, value equality, and
/// the refusal of a limit of zero or less and of a timeout outside the range of the platform before any work.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CatalogOptionsTests
{
	private const string VALID_CATALOG = "catalog 1\nentry `a` `b` uses t\n";

	/// <summary>The cases that must be refused: the property, and its value (a count, or for the timeout a number of ticks).</summary>
	public static TheoryData<string, long> InvalidValues => new()
	{
		{ "MaxCatalogChars", 0 },
		{ "MaxCatalogChars", -1 },
		{ "MaxCatalogChars", int.MinValue },
		{ "MaxEntries", 0 },
		{ "MaxEntries", -1 },
		{ "MaxEntries", int.MinValue },
		{ "MaxPatternChars", 0 },
		{ "MaxPatternChars", -1 },
		{ "MaxPatternChars", int.MinValue },
		{ "MatchTimeout", 0 },
		{ "MatchTimeout", TimeSpan.FromMilliseconds(-1).Ticks },
		{ "MatchTimeout", -5 },
		{ "MatchTimeout", Timeout.InfiniteTimeSpan.Ticks },
		{ "MatchTimeout", TimeSpan.FromMilliseconds(2_147_483_647).Ticks },
		{ "MatchTimeout", TimeSpan.FromDays(30).Ticks },
		{ "MatchTimeout", TimeSpan.MaxValue.Ticks },
		{ "MatchTimeout", TimeSpan.MinValue.Ticks },
	};

	/// <summary>The cases at the edge of what is valid: the property, and its value (a count, or for the timeout a number of ticks).</summary>
	public static TheoryData<string, long> BoundaryValues => new()
	{
		{ "MaxCatalogChars", 1 },
		{ "MaxCatalogChars", int.MaxValue },
		{ "MaxEntries", 1 },
		{ "MaxEntries", int.MaxValue },
		{ "MaxPatternChars", 1 },
		{ "MaxPatternChars", int.MaxValue },
		{ "MatchTimeout", 5_000 },
		{ "MatchTimeout", TimeSpan.FromMilliseconds(1).Ticks },
		{ "MatchTimeout", TimeSpan.FromMilliseconds(2_147_483_646).Ticks },
	};

	private static CatalogOptions WithValue(string property, long value)
	{
		return property switch
		{
			"MaxCatalogChars" => CatalogOptions.Default with { MaxCatalogChars = (int)value },
			"MaxEntries" => CatalogOptions.Default with { MaxEntries = (int)value },
			"MaxPatternChars" => CatalogOptions.Default with { MaxPatternChars = (int)value },
			"MatchTimeout" => CatalogOptions.Default with { MatchTimeout = TimeSpan.FromTicks(value) },
			_ => throw new ArgumentOutOfRangeException(nameof(property), property, "Unknown property."),
		};
	}

	private static void AssertNamesTheProperty(ArgumentOutOfRangeException exception, string property)
	{
		bool named = (exception.ParamName?.Contains(property, StringComparison.Ordinal) ?? false)
			|| exception.Message.Contains(property, StringComparison.Ordinal);
		Assert.True(named, "The exception does not name '" + property + "': " + exception.Message);
	}

	/// <summary>The default options are those of section 7.4 of the TextExtract specification: limits of 2,097,152 characters, 20,000 entries and 4,096 pattern characters, and a timeout of two seconds.</summary>
	[Fact]
	public void Default_Options_AreThoseOfTheSpecification()
	{
		// Act
		CatalogOptions options = CatalogOptions.Default;

		// Assert
		Assert.Equal(2_097_152, options.MaxCatalogChars);
		Assert.Equal(20_000, options.MaxEntries);
		Assert.Equal(4_096, options.MaxPatternChars);
		Assert.Equal(TimeSpan.FromSeconds(2), options.MatchTimeout);
	}

	/// <summary>A new instance is equal to the default (records compare by value), and so is the default read again.</summary>
	[Fact]
	public void Default_NewInstance_IsEqualToTheDefault()
	{
		// Act & Assert
		Assert.Equal(CatalogOptions.Default, new CatalogOptions());
		Assert.Equal(CatalogOptions.Default, CatalogOptions.Default);
		Assert.Equal(CatalogOptions.Default.GetHashCode(), new CatalogOptions().GetHashCode());
		Assert.True(CatalogOptions.Default == new CatalogOptions());
	}

	/// <summary>A limit is overridden with a <c>with</c> expression, which leaves the others at their defaults and the default instance unchanged.</summary>
	[Fact]
	public void With_OneLimit_OverridesItAlone()
	{
		// Act
		CatalogOptions options = CatalogOptions.Default with { MaxEntries = 7 };

		// Assert
		Assert.Equal(7, options.MaxEntries);
		Assert.Equal(2_097_152, options.MaxCatalogChars);
		Assert.Equal(4_096, options.MaxPatternChars);
		Assert.Equal(TimeSpan.FromSeconds(2), options.MatchTimeout);
		Assert.Equal(20_000, CatalogOptions.Default.MaxEntries);
		Assert.NotEqual(CatalogOptions.Default, options);
	}

	/// <summary>Options that differ in one value are not equal, and options with the same values are.</summary>
	[Fact]
	public void Equals_OptionsThatDifferInOneValue_AreNotEqual()
	{
		// Arrange
		CatalogOptions baseline = CatalogOptions.Default with { MaxEntries = 5 };

		// Assert
		Assert.Equal(baseline, CatalogOptions.Default with { MaxEntries = 5 });
		Assert.NotEqual(baseline, CatalogOptions.Default with { MaxEntries = 6 });
		Assert.NotEqual(baseline, baseline with { MaxCatalogChars = 1 });
		Assert.NotEqual(baseline, baseline with { MaxPatternChars = 1 });
		Assert.NotEqual(baseline, baseline with { MatchTimeout = TimeSpan.FromSeconds(3) });
	}

	/// <summary>A limit of zero or less, or a timeout outside the range, makes <c>Parse</c> throw <see cref="ArgumentOutOfRangeException"/> naming the property.</summary>
	/// <param name="property">The property that is invalid.</param>
	/// <param name="value">Its value: a count, or for the timeout a number of ticks.</param>
	[Theory]
	[MemberData(nameof(InvalidValues))]
	public void Parse_InvalidOptions_ThrowsArgumentOutOfRangeNamingTheProperty(string property, long value)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(property);
		CatalogOptions options = WithValue(property, value);

		// Act
		ArgumentOutOfRangeException exception = Assert.Throws<ArgumentOutOfRangeException>(() => TemplateCatalog.Parse(VALID_CATALOG, options));

		// Assert
		AssertNamesTheProperty(exception, property);
	}

	/// <summary>The options are checked before any work: an invalid option makes even the empty text an exception, not a diagnostic.</summary>
	[Fact]
	public void Parse_InvalidOptionsAndEmptyText_ThrowsBeforeReadingTheText()
	{
		// Act & Assert
		Assert.Throws<ArgumentOutOfRangeException>(() => TemplateCatalog.Parse(string.Empty, CatalogOptions.Default with { MaxEntries = 0 }));
	}

	/// <summary>The null check comes before the check of the options.</summary>
	[Fact]
	public void Parse_NullSourceAndInvalidOptions_ThrowsArgumentNullFirst()
	{
		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => TemplateCatalog.Parse(null!, CatalogOptions.Default with { MaxEntries = 0 }));
	}

	/// <summary>The smallest valid limit is 1, the largest the range of the type, and a timeout may be a fraction of a millisecond up to 2,147,483,646 milliseconds.</summary>
	/// <param name="property">The property.</param>
	/// <param name="value">Its value: a count, or for the timeout a number of ticks.</param>
	[Theory]
	[MemberData(nameof(BoundaryValues))]
	public void Parse_BoundaryOptions_AreValid(string property, long value)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(property);
		CatalogOptions options = WithValue(property, value);
		bool textTooLarge = string.Equals(property, "MaxCatalogChars", StringComparison.Ordinal) && value == 1;

		// Act
		CatalogParseResult result = TemplateCatalog.Parse(VALID_CATALOG, options);

		// Assert
		Assert.Equal(!textTooLarge, result.Succeeded);
	}

	/// <summary>Null options mean the defaults.</summary>
	[Fact]
	public void Parse_NullOptions_MeansTheDefaults()
	{
		// Act
		CatalogParseResult withNull = TemplateCatalog.Parse(VALID_CATALOG, null);
		CatalogParseResult withDefault = TemplateCatalog.Parse(VALID_CATALOG, CatalogOptions.Default);

		// Assert
		Assert.True(withNull.Succeeded);
		Assert.True(withDefault.Succeeded);
		Assert.Equal(withDefault.Catalog!.Entries.Count, withNull.Catalog!.Entries.Count);
	}

	/// <summary>The options passed are not changed by the call.</summary>
	[Fact]
	public void Parse_Options_AreNotChanged()
	{
		// Arrange
		CatalogOptions options = CatalogOptions.Default with { MaxEntries = 3 };
		CatalogOptions copy = options with { };

		// Act
		_ = Parse(VALID_CATALOG, options);

		// Assert
		Assert.Equal(copy, options);
	}

	/// <summary>The timeout of the options is the timeout of the matching: a catalog read with a short timeout stops a pattern that runs for long.</summary>
	[Fact]
	public void Parse_MatchTimeout_IsTheTimeoutOfTheEntries()
	{
		// Arrange
		string catalog = "catalog 1\nentry `(a|aa)+b` `x` uses t\n";
		string platform = new string('a', 60) + "c";

		// Act
		TemplateCatalog quick = ParseValid(catalog, CatalogOptions.Default with { MatchTimeout = TimeSpan.FromMilliseconds(20) });
		TemplateCatalog patient = ParseValid(catalog, CatalogOptions.Default with { MatchTimeout = TimeSpan.FromSeconds(60) });

		// Assert
		Assert.Throws<RegexMatchTimeoutException>(() => quick.Find(platform, "x"));
		Assert.Null(patient.Find("aaaaaaaaaac", "x"));
	}
}
