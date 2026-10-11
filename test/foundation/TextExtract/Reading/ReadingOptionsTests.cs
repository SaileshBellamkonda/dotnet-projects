// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Reading.ReadingTestSupport;

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// Tests of the options and limits that govern reading a template (sections 7.1, 7.2 and 8.4): the documented defaults, the
/// <c>with</c> expression, the meaning of <see langword="null"/> options and the validation of out-of-range values.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ReadingOptionsTests
{
	/// <summary>The names of the template limits.</summary>
	public static TheoryData<string> TemplateLimitNames =>
		new()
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

	/// <summary>The values that no limit accepts.</summary>
	public static TheoryData<int> InvalidLimitValues => new() { 0, -1, -64, int.MinValue };

	// ---------------------------------------------------------------- defaults

	/// <summary>The default template limits are the values of section 7.1 of the TextExtract specification.</summary>
	[Fact]
	public void TemplateLimits_Default_HasTheDocumentedValues()
	{
		// Arrange & Act
		TemplateLimits limits = TemplateLimits.Default;

		// Assert
		Assert.Equal(262_144, limits.MaxTemplateChars);
		Assert.Equal(512, limits.MaxFields);
		Assert.Equal(64, limits.MaxStates);
		Assert.Equal(4_096, limits.MaxRules);
		Assert.Equal(1_024, limits.MaxRulesPerState);
		Assert.Equal(4_096, limits.MaxPatternChars);
		Assert.Equal(16_384, limits.MaxExpandedPatternChars);
		Assert.Equal(64, limits.MaxNameChars);
	}

	/// <summary>A new instance of the limits holds the documented defaults and equals <see cref="TemplateLimits.Default"/> (section 8.4).</summary>
	[Fact]
	public void TemplateLimits_New_EqualsDefault()
	{
		// Arrange & Act
		TemplateLimits created = new();

		// Assert
		Assert.Equal(TemplateLimits.Default, created);
		Assert.Equal(TemplateLimits.Default.GetHashCode(), created.GetHashCode());
	}

	/// <summary>The default template options carry the default limits and a timeout of two seconds (sections 7.2 and 8.4), and neither strict option.</summary>
	[Fact]
	public void TemplateOptions_Default_HasTheDocumentedValues()
	{
		// Arrange & Act
		TemplateOptions options = TemplateOptions.Default;

		// Assert
		Assert.Equal(TemplateLimits.Default, options.Limits);
		Assert.Equal(TimeSpan.FromSeconds(2), options.MatchTimeout);
		Assert.False(options.RequireScreens);
		Assert.False(options.RejectBacktrackingRisk);
		Assert.Equal(options, new TemplateOptions());
	}

	/// <summary>The default extraction limits are the values of section 7.3.</summary>
	[Fact]
	public void ExtractLimits_Default_HasTheDocumentedValues()
	{
		// Arrange & Act
		ExtractLimits limits = ExtractLimits.Default;

		// Assert
		Assert.Equal(33_554_432, limits.MaxInputChars);
		Assert.Equal(65_536, limits.MaxLineChars);
		Assert.Equal(100_000, limits.MaxRecords);
		Assert.Equal(limits, new ExtractLimits());
		Assert.Equal(limits, ExtractOptions.Default.Limits);
	}

	/// <summary>The default catalog options are the values of section 7.4.</summary>
	[Fact]
	public void CatalogOptions_Default_HasTheDocumentedValues()
	{
		// Arrange & Act
		CatalogOptions options = CatalogOptions.Default;

		// Assert
		Assert.Equal(2_097_152, options.MaxCatalogChars);
		Assert.Equal(20_000, options.MaxEntries);
		Assert.Equal(4_096, options.MaxPatternChars);
		Assert.Equal(TimeSpan.FromSeconds(2), options.MatchTimeout);
		Assert.Equal(options, new CatalogOptions());
	}

	/// <summary>A limit is overridden with a <c>with</c> expression, which leaves the original untouched (section 7).</summary>
	[Fact]
	public void TemplateLimits_With_OverridesOneLimitAndLeavesTheOriginal()
	{
		// Arrange
		TemplateLimits original = TemplateLimits.Default;

		// Act
		TemplateLimits changed = original with { MaxFields = 3 };

		// Assert
		Assert.Equal(3, changed.MaxFields);
		Assert.Equal(512, original.MaxFields);
		Assert.NotEqual(original, changed);
		Assert.Equal(original.MaxStates, changed.MaxStates);
		Assert.Equal(512, TemplateLimits.Default.MaxFields);
	}

	/// <summary>Two limit objects with the same values are equal (they are records, section 8.1).</summary>
	[Fact]
	public void TemplateLimits_SameValues_AreEqual()
	{
		// Arrange
		TemplateLimits first = TemplateLimits.Default with { MaxRules = 7, MaxNameChars = 9 };
		TemplateLimits second = TemplateLimits.Default with { MaxNameChars = 9, MaxRules = 7 };

		// Act & Assert
		Assert.Equal(first, second);
		Assert.Equal(first.GetHashCode(), second.GetHashCode());
		Assert.True(first == second);
	}

	// ---------------------------------------------------------------- null and default options

	/// <summary>Passing <see langword="null"/> options means the defaults (section 8.4).</summary>
	[Fact]
	public void Parse_NullOptions_BehavesAsTheDefaultOptions()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A `x`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult withNull = TextExtractTemplate.Parse(source, null);
		TemplateParseResult withDefault = TextExtractTemplate.Parse(source, TemplateOptions.Default);
		TemplateParseResult withoutArgument = TextExtractTemplate.Parse(source);

		// Assert
		Assert.Equal(withDefault.Diagnostics.ToArray(), withNull.Diagnostics.ToArray());
		Assert.Equal(withDefault.Diagnostics.ToArray(), withoutArgument.Diagnostics.ToArray());
		Assert.Equal(withDefault.Succeeded, withNull.Succeeded);
		AssertDiagnostics(withNull, "TX0112 3:7");
	}

	// ---------------------------------------------------------------- limits out of range

	/// <summary>A template limit of zero or less makes <c>Parse</c> throw before any work, naming the property (sections 7 and 8.4).</summary>
	/// <param name="name">The limit name.</param>
	[Theory]
	[MemberData(nameof(TemplateLimitNames))]
	public void Parse_LimitOfZero_ThrowsArgumentOutOfRange(string name)
	{
		// Arrange & Act
		ArgumentOutOfRangeException exception = Assert.Throws<ArgumentOutOfRangeException>(
			() => TextExtractTemplate.Parse(BASE_TEMPLATE, Limited(WithLimit(name, 0))));

		// Assert
		AssertNamesTheProperty(exception, name);
	}

	/// <summary>Every kind of non-positive value is refused for every template limit (sections 7 and 8.4).</summary>
	/// <param name="value">The value.</param>
	[Theory]
	[MemberData(nameof(InvalidLimitValues))]
	public void Parse_NonPositiveLimit_ThrowsArgumentOutOfRangeForEveryLimit(int value)
	{
		// Arrange
		string[] names =
		[
			nameof(TemplateLimits.MaxTemplateChars),
			nameof(TemplateLimits.MaxFields),
			nameof(TemplateLimits.MaxStates),
			nameof(TemplateLimits.MaxRules),
			nameof(TemplateLimits.MaxRulesPerState),
			nameof(TemplateLimits.MaxPatternChars),
			nameof(TemplateLimits.MaxExpandedPatternChars),
			nameof(TemplateLimits.MaxNameChars),
		];

		foreach (string name in names)
		{
			// Act
			ArgumentOutOfRangeException exception = Assert.Throws<ArgumentOutOfRangeException>(
				() => TextExtractTemplate.Parse(BASE_TEMPLATE, Limited(WithLimit(name, value))));

			// Assert
			AssertNamesTheProperty(exception, name);
		}
	}

	/// <summary>The invalid limit is refused even when the text would be rejected anyway: validation comes before any work (section 8.4).</summary>
	/// <param name="name">The limit name.</param>
	[Theory]
	[MemberData(nameof(TemplateLimitNames))]
	public void Parse_LimitOfZeroWithAnInvalidTemplate_StillThrows(string name)
	{
		// Arrange
		const string source = "this is not a template\n";

		// Act & Assert
		Assert.Throws<ArgumentOutOfRangeException>(() => TextExtractTemplate.Parse(source, Limited(WithLimit(name, 0))));
	}

	/// <summary>A limit of one is valid for every limit: a limit of zero is never valid, so the examples use one (section 7).</summary>
	/// <param name="name">The limit name.</param>
	[Theory]
	[MemberData(nameof(TemplateLimitNames))]
	public void Parse_LimitOfOne_IsValid(string name)
	{
		// Arrange
		TemplateOptions options = Limited(WithLimit(name, 1));

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(BASE_TEMPLATE, options);

		// Assert
		AssertOutcome(result);
	}

	/// <summary>The largest limit is valid for every limit, and does not change the result of a small template (section 7).</summary>
	/// <param name="name">The limit name.</param>
	[Theory]
	[MemberData(nameof(TemplateLimitNames))]
	public void Parse_LimitOfIntMaxValue_IsValid(string name)
	{
		// Arrange
		TemplateOptions options = Limited(WithLimit(name, int.MaxValue));

		// Act
		TextExtractTemplate template = ParseClean(BASE_TEMPLATE, options);

		// Assert
		AssertNames(template.FieldNames, "OK");
	}

	// ---------------------------------------------------------------- match timeout (7.2)

	/// <summary>A timeout of zero or less, the infinite timeout and one above the platform maximum make <c>Parse</c> throw (section 7.2).</summary>
	[Fact]
	public void Parse_InvalidMatchTimeout_ThrowsArgumentOutOfRange()
	{
		// Arrange
		TimeSpan[] invalid =
		[
			TimeSpan.Zero,
			TimeSpan.FromMilliseconds(-1),
			Timeout.InfiniteTimeSpan,
			TimeSpan.FromTicks(-1),
			TimeSpan.FromMilliseconds(2_147_483_647),
			TimeSpan.FromMilliseconds(2_147_483_646) + TimeSpan.FromTicks(1),
			TimeSpan.FromDays(30),
			TimeSpan.MinValue,
			TimeSpan.MaxValue,
		];

		foreach (TimeSpan timeout in invalid)
		{
			// Act
			TemplateOptions options = TemplateOptions.Default with { MatchTimeout = timeout };
			ArgumentOutOfRangeException exception = Assert.Throws<ArgumentOutOfRangeException>(() => TextExtractTemplate.Parse(BASE_TEMPLATE, options));

			// Assert
			AssertNamesTheProperty(exception, nameof(TemplateOptions.MatchTimeout));
		}
	}

	/// <summary>The platform maximum, whole milliseconds and fractions of a millisecond are valid timeouts (section 7.2).</summary>
	/// <param name="milliseconds">The timeout in milliseconds.</param>
	[Theory]
	[InlineData(1.0)]
	[InlineData(1.5)]
	[InlineData(0.5)]
	[InlineData(250.0)]
	[InlineData(2000.0)]
	[InlineData(86_400_000.0)]
	[InlineData(2_147_483_646.0)]
	public void Parse_ValidMatchTimeout_IsAccepted(double milliseconds)
	{
		// Arrange
		TemplateOptions options = TemplateOptions.Default with { MatchTimeout = TimeSpan.FromMilliseconds(milliseconds) };

		// Act
		TextExtractTemplate template = ParseClean(BASE_TEMPLATE, options);

		// Assert
		AssertNames(template.FieldNames, "OK");
	}

	/// <summary>The timeout is validated before the text is examined, so an invalid template does not hide the refusal (section 8.4).</summary>
	[Fact]
	public void Parse_InvalidMatchTimeoutWithAnInvalidTemplate_StillThrows()
	{
		// Arrange
		TemplateOptions options = TemplateOptions.Default with { MatchTimeout = TimeSpan.Zero };

		// Act & Assert
		Assert.Throws<ArgumentOutOfRangeException>(() => TextExtractTemplate.Parse(string.Empty, options));
	}

	/// <summary>A null source is refused first, also when the options are invalid (section 8.9: null arguments are checked first).</summary>
	[Fact]
	public void Parse_NullSourceWithInvalidOptions_ThrowsArgumentNullFirst()
	{
		// Arrange
		TemplateOptions options = TemplateOptions.Default with { MatchTimeout = TimeSpan.Zero };

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => TextExtractTemplate.Parse(null!, options));

		// Assert
		Assert.Equal("source", exception.ParamName);
	}

	private static TemplateLimits WithLimit(string name, int value)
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

	private static void AssertNamesTheProperty(ArgumentOutOfRangeException exception, string property)
	{
		bool named = (exception.ParamName?.Contains(property, StringComparison.Ordinal) ?? false)
			|| exception.Message.Contains(property, StringComparison.Ordinal);
		Assert.True(named, "The exception does not name the property '" + property + "': " + exception.Message);
	}
}
