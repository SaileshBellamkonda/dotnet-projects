// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Templates.TemplateImportSupport;

namespace GoldBull.Apps.Cli.TextExtract.Import.Templates;

public sealed partial class TemplateImportArgumentTests
{
	/// <summary>The out-of-range values of an integer limit.</summary>
	public static TheoryData<int> InvalidLimitValues => new() { 0, -1, -64, int.MinValue };

	/// <summary>The names of the template limits.</summary>
	public static TheoryData<string> TemplateLimitNames => new()
	{
		nameof(TemplateLimits.MaxTemplateChars),
		nameof(TemplateLimits.MaxFields),
		nameof(TemplateLimits.MaxStates),
		nameof(TemplateLimits.MaxRules),
		nameof(TemplateLimits.MaxRulesPerState),
		nameof(TemplateLimits.MaxPatternChars),
		nameof(TemplateLimits.MaxExpandedPatternChars),
		nameof(TemplateLimits.MaxNameChars),
	};

	/// <summary>The names of the catalog limits.</summary>
	public static TheoryData<string> CatalogLimitNames => new()
	{
		nameof(CatalogOptions.MaxCatalogChars),
		nameof(CatalogOptions.MaxEntries),
		nameof(CatalogOptions.MaxPatternChars),
	};

	/// <summary>The limits are checked before the source path and the upstream tag: an invalid limit wins over a null or an empty source path.</summary>
	[Fact]
	public void Convert_InvalidLimitAndInvalidSourcePath_ThrowsForTheLimitFirst()
	{
		// Arrange
		ImportOptions nullPath = Noticed(TemplateLimits.Default with { MaxFields = 0 }) with { SourcePath = null! };
		ImportOptions emptyPath = Noticed(TemplateLimits.Default with { MaxFields = 0 }) with { SourcePath = string.Empty };

		// Act
		ArgumentOutOfRangeException first = Assert.Throws<ArgumentOutOfRangeException>(() => LegacyTemplateImporter.Convert(VALID_LEGACY, nullPath));
		ArgumentOutOfRangeException second = Assert.Throws<ArgumentOutOfRangeException>(() => LegacyTemplateImporter.Convert(VALID_LEGACY, emptyPath));

		// Assert
		Assert.Equal("MaxFields", first.ParamName);
		Assert.Equal("MaxFields", second.ParamName);
	}

	/// <summary>A null <c>Limits</c> is an <see cref="ArgumentNullException"/> naming the property (section 2 of docs/dev/textextract/converter-spec.md).</summary>
	[Fact]
	public void Convert_NullLimits_ThrowsArgumentNullException()
	{
		// Arrange
		ImportOptions options = Plain() with { Limits = null! };

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => LegacyTemplateImporter.Convert(VALID_LEGACY, options));

		// Assert
		Assert.Equal("Limits", exception.ParamName);
	}

	/// <summary>A null <c>CatalogLimits</c> is an <see cref="ArgumentNullException"/> naming the property, also for the template importer: both importers validate both properties.</summary>
	[Fact]
	public void Convert_NullCatalogLimits_ThrowsArgumentNullException()
	{
		// Arrange
		ImportOptions options = Plain() with { CatalogLimits = null! };

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => LegacyTemplateImporter.Convert(VALID_LEGACY, options));

		// Assert
		Assert.Equal("CatalogLimits", exception.ParamName);
	}

	/// <summary>The null checks come before the range checks: a null property wins over an invalid limit in the other one.</summary>
	[Fact]
	public void Convert_NullLimitsPropertyAndInvalidOtherLimits_ThrowsArgumentNullFirst()
	{
		// Arrange
		ImportOptions nullLimits = Plain() with { Limits = null!, CatalogLimits = CatalogOptions.Default with { MaxEntries = -1 } };
		ImportOptions nullCatalogLimits = Plain(TemplateLimits.Default with { MaxFields = 0 }) with { CatalogLimits = null! };

		// Act
		ArgumentNullException first = Assert.Throws<ArgumentNullException>(() => LegacyTemplateImporter.Convert(VALID_LEGACY, nullLimits));
		ArgumentNullException second = Assert.Throws<ArgumentNullException>(() => LegacyTemplateImporter.Convert(VALID_LEGACY, nullCatalogLimits));

		// Assert
		Assert.Equal("Limits", first.ParamName);
		Assert.Equal("CatalogLimits", second.ParamName);
	}

	/// <summary>The limits are checked in the order of section 2 of docs/dev/textextract/converter-spec.md: <c>Limits</c> before <c>CatalogLimits</c>, so with both invalid the exception names the limit of <c>Limits</c>.</summary>
	[Fact]
	public void Convert_InvalidLimitsAndInvalidCatalogLimits_ThrowsForLimitsFirst()
	{
		// Arrange
		ImportOptions options = Plain(TemplateLimits.Default with { MaxFields = 0 }) with { CatalogLimits = CatalogOptions.Default with { MaxEntries = 0 } };

		// Act
		ArgumentOutOfRangeException exception = Assert.Throws<ArgumentOutOfRangeException>(() => LegacyTemplateImporter.Convert(VALID_LEGACY, options));

		// Assert
		Assert.Equal("MaxFields", exception.ParamName);
	}

	// ---------------------------------------------------------------- limits

	/// <summary>The exception for an invalid limit carries exactly the name of the limit as its parameter name (section 2 of docs/dev/textextract/converter-spec.md).</summary>
	/// <param name="name">The limit.</param>
	[Theory]
	[MemberData(nameof(TemplateLimitNames))]
	public void Convert_InvalidTemplateLimit_ParamNameIsTheNameOfTheLimit(string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);
		ImportOptions options = Plain(WithTemplateLimit(name, 0));

		// Act
		ArgumentOutOfRangeException exception = Assert.Throws<ArgumentOutOfRangeException>(() => LegacyTemplateImporter.Convert(VALID_LEGACY, options));

		// Assert
		Assert.Equal(name, exception.ParamName);
	}

	/// <summary>The same for the limits of <c>CatalogLimits</c>, which the template importer validates too.</summary>
	/// <param name="name">The limit.</param>
	[Theory]
	[MemberData(nameof(CatalogLimitNames))]
	public void Convert_InvalidCatalogLimit_ParamNameIsTheNameOfTheLimit(string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);
		ImportOptions options = Plain() with { CatalogLimits = WithCatalogLimit(name, 0) };

		// Act
		ArgumentOutOfRangeException exception = Assert.Throws<ArgumentOutOfRangeException>(() => LegacyTemplateImporter.Convert(VALID_LEGACY, options));

		// Assert
		Assert.Equal(name, exception.ParamName);
	}

	/// <summary>The parameter name of an out-of-range catalog timeout is <c>MatchTimeout</c>.</summary>
	[Fact]
	public void Convert_InvalidCatalogTimeout_ParamNameIsMatchTimeout()
	{
		// Arrange
		ImportOptions options = Plain() with { CatalogLimits = CatalogOptions.Default with { MatchTimeout = TimeSpan.Zero } };

		// Act
		ArgumentOutOfRangeException exception = Assert.Throws<ArgumentOutOfRangeException>(() => LegacyTemplateImporter.Convert(VALID_LEGACY, options));

		// Assert
		Assert.Equal("MatchTimeout", exception.ParamName);
	}

	/// <summary>A limit of zero or less in <c>Limits</c> throws <see cref="ArgumentOutOfRangeException"/> naming the property, for every limit, before any work.</summary>
	/// <param name="name">The limit.</param>
	[Theory]
	[MemberData(nameof(TemplateLimitNames))]
	public void Convert_NonPositiveTemplateLimit_ThrowsArgumentOutOfRangeNamingTheProperty(string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);

		// Act & Assert
		foreach (int value in (int[])[0, -1, -64, int.MinValue])
		{
			ImportOptions options = Plain(WithTemplateLimit(name, value));
			ArgumentOutOfRangeException exception = Assert.Throws<ArgumentOutOfRangeException>(() => LegacyTemplateImporter.Convert(VALID_LEGACY, options));
			AssertNamesTheProperty(exception, name);
		}
	}

	/// <summary>The validation of the limits comes before any work: it throws for an empty text and for a text that would be over the limit.</summary>
	/// <param name="name">The limit.</param>
	[Theory]
	[MemberData(nameof(TemplateLimitNames))]
	public void Convert_InvalidTemplateLimit_ThrowsBeforeExaminingTheText(string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);
		ImportOptions options = Plain(WithTemplateLimit(name, 0));

		// Act & Assert
		Assert.Throws<ArgumentOutOfRangeException>(() => LegacyTemplateImporter.Convert(string.Empty, options));
		Assert.Throws<ArgumentOutOfRangeException>(() => LegacyTemplateImporter.Convert("not a template at all", options));
		Assert.Throws<ArgumentOutOfRangeException>(() => LegacyTemplateImporter.Convert(VALID_LEGACY, options));
	}

	/// <summary>The smallest valid value of every template limit is 1 and the largest is the range of the type: both are accepted by the argument check.</summary>
	/// <param name="name">The limit.</param>
	[Theory]
	[MemberData(nameof(TemplateLimitNames))]
	public void Convert_TemplateLimitOfOneAndMaxInt_ArePassedTheArgumentCheck(string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);

		// Act & Assert
		foreach (int value in (int[])[1, int.MaxValue])
		{
			ImportOptions options = Plain(WithTemplateLimit(name, value));
			ImportResult result = LegacyTemplateImporter.Convert("# a comment\n", options);
			Assert.NotNull(result);
		}
	}

	/// <summary>
	/// A limit of zero or less in <c>CatalogLimits</c> throws <see cref="ArgumentOutOfRangeException"/> naming the property, also for the
	/// template importer: the options are validated as a whole (section 2 of docs/dev/textextract/converter-spec.md).
	/// </summary>
	/// <param name="name">The limit.</param>
	[Theory]
	[MemberData(nameof(CatalogLimitNames))]
	public void Convert_NonPositiveCatalogLimit_ThrowsArgumentOutOfRangeNamingTheProperty(string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);

		// Act & Assert
		foreach (int value in (int[])[0, -1, int.MinValue])
		{
			ImportOptions options = Plain() with { CatalogLimits = WithCatalogLimit(name, value) };
			ArgumentOutOfRangeException exception = Assert.Throws<ArgumentOutOfRangeException>(() => LegacyTemplateImporter.Convert(VALID_LEGACY, options));
			AssertNamesTheProperty(exception, name);
		}
	}

	/// <summary>A catalog match timeout that is not greater than zero, or is infinite or beyond the maximum of the platform, throws <see cref="ArgumentOutOfRangeException"/> naming the property.</summary>
	/// <param name="ticks">The timeout in ticks.</param>
	[Theory]
	[InlineData(0L)]
	[InlineData(-5L)]
	[InlineData(-10_000L)]
	[InlineData(long.MinValue)]
	[InlineData(long.MaxValue)]
	public void Convert_InvalidCatalogTimeout_ThrowsArgumentOutOfRangeNamingTheProperty(long ticks)
	{
		// Arrange
		ImportOptions options = Plain() with { CatalogLimits = CatalogOptions.Default with { MatchTimeout = TimeSpan.FromTicks(ticks) } };

		// Act
		ArgumentOutOfRangeException exception = Assert.Throws<ArgumentOutOfRangeException>(() => LegacyTemplateImporter.Convert(VALID_LEGACY, options));

		// Assert
		AssertNamesTheProperty(exception, "MatchTimeout");
	}

	/// <summary>The infinite timeout is not a valid catalog timeout either.</summary>
	[Fact]
	public void Convert_InfiniteCatalogTimeout_ThrowsArgumentOutOfRange()
	{
		// Arrange
		ImportOptions options = Plain() with { CatalogLimits = CatalogOptions.Default with { MatchTimeout = Timeout.InfiniteTimeSpan } };

		// Act & Assert
		Assert.Throws<ArgumentOutOfRangeException>(() => LegacyTemplateImporter.Convert(VALID_LEGACY, options));
	}

	private static TemplateLimits WithTemplateLimit(string name, int value)
	{
		return name switch
		{
			nameof(TemplateLimits.MaxTemplateChars) => TemplateLimits.Default with { MaxTemplateChars = value },
			nameof(TemplateLimits.MaxFields) => TemplateLimits.Default with { MaxFields = value },
			nameof(TemplateLimits.MaxStates) => TemplateLimits.Default with { MaxStates = value },
			nameof(TemplateLimits.MaxRules) => TemplateLimits.Default with { MaxRules = value },
			nameof(TemplateLimits.MaxRulesPerState) => TemplateLimits.Default with { MaxRulesPerState = value },
			nameof(TemplateLimits.MaxPatternChars) => TemplateLimits.Default with { MaxPatternChars = value },
			nameof(TemplateLimits.MaxExpandedPatternChars) => TemplateLimits.Default with { MaxExpandedPatternChars = value },
			nameof(TemplateLimits.MaxNameChars) => TemplateLimits.Default with { MaxNameChars = value },
			_ => throw new ArgumentOutOfRangeException(nameof(name), name, "Unknown limit."),
		};
	}

	private static CatalogOptions WithCatalogLimit(string name, int value)
	{
		return name switch
		{
			nameof(CatalogOptions.MaxCatalogChars) => CatalogOptions.Default with { MaxCatalogChars = value },
			nameof(CatalogOptions.MaxEntries) => CatalogOptions.Default with { MaxEntries = value },
			nameof(CatalogOptions.MaxPatternChars) => CatalogOptions.Default with { MaxPatternChars = value },
			_ => throw new ArgumentOutOfRangeException(nameof(name), name, "Unknown limit."),
		};
	}
}
