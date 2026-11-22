// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Index.IndexImportSupport;

namespace GoldBull.Apps.Cli.TextExtract.Import.Index;

/// <summary>
/// Tests of the contract of <see cref="ImportOptions"/> and of the arguments of both importers (section 2 of docs/dev/textextract/converter-spec.md and section 8.9): the
/// defaults, value equality, the null checks that come first, and the refusal of invalid limits before any work.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class IndexImportOptionsTests
{
	private const string TRIVIAL_TEMPLATE = "Value A (\\S+)\n\nStart\n  ^a ${A}\n";

	private const string TRIVIAL_INDEX = HEADER_LINE + "\nx.textfsm, .*, p, c\n";

	/// <summary>Invalid values of the properties of <c>Limits</c>: the property and its value.</summary>
	public static TheoryData<string, int> InvalidTemplateLimits => new()
	{
		{ "MaxTemplateChars", 0 },
		{ "MaxTemplateChars", -1 },
		{ "MaxFields", 0 },
		{ "MaxFields", -1 },
		{ "MaxStates", 0 },
		{ "MaxStates", -1 },
		{ "MaxRules", 0 },
		{ "MaxRules", -1 },
		{ "MaxRulesPerState", 0 },
		{ "MaxRulesPerState", -1 },
		{ "MaxPatternChars", 0 },
		{ "MaxPatternChars", -1 },
		{ "MaxExpandedPatternChars", 0 },
		{ "MaxExpandedPatternChars", -1 },
		{ "MaxNameChars", 0 },
		{ "MaxNameChars", -1 },
		{ "MaxNameChars", int.MinValue },
	};

	/// <summary>Invalid values of the properties of <c>CatalogLimits</c>: the property and its value (a count, or for the timeout a number of ticks).</summary>
	public static TheoryData<string, long> InvalidCatalogLimits => new()
	{
		{ "MaxCatalogChars", 0 },
		{ "MaxCatalogChars", -1 },
		{ "MaxEntries", 0 },
		{ "MaxEntries", -1 },
		{ "MaxPatternChars", 0 },
		{ "MaxPatternChars", -1 },
		{ "MatchTimeout", 0 },
		{ "MatchTimeout", TimeSpan.FromMilliseconds(-5).Ticks },
		{ "MatchTimeout", Timeout.InfiniteTimeSpan.Ticks },
		{ "MatchTimeout", TimeSpan.FromMilliseconds(2_147_483_647).Ticks },
		{ "MatchTimeout", TimeSpan.MaxValue.Ticks },
	};

	/// <summary>Valid values at the edge of the range: the limits stay in force, but nothing is thrown.</summary>
	public static TheoryData<string, long> BoundaryCatalogLimits => new()
	{
		{ "MaxCatalogChars", 1 },
		{ "MaxEntries", 1 },
		{ "MaxPatternChars", 1 },
		{ "MatchTimeout", TimeSpan.FromMilliseconds(1).Ticks },
		{ "MatchTimeout", TimeSpan.FromMilliseconds(2_147_483_646).Ticks },
		{ "MaxCatalogChars", int.MaxValue },
	};

	private static TemplateLimits WithTemplateLimit(string property, int value)
	{
		TemplateLimits limits = TemplateLimits.Default;
		return property switch
		{
			"MaxTemplateChars" => limits with { MaxTemplateChars = value },
			"MaxFields" => limits with { MaxFields = value },
			"MaxStates" => limits with { MaxStates = value },
			"MaxRules" => limits with { MaxRules = value },
			"MaxRulesPerState" => limits with { MaxRulesPerState = value },
			"MaxPatternChars" => limits with { MaxPatternChars = value },
			"MaxExpandedPatternChars" => limits with { MaxExpandedPatternChars = value },
			"MaxNameChars" => limits with { MaxNameChars = value },
			_ => throw new ArgumentOutOfRangeException(nameof(property), property, "Unknown property."),
		};
	}

	private static CatalogOptions WithCatalogLimit(string property, long value)
	{
		CatalogOptions limits = CatalogOptions.Default;
		return property switch
		{
			"MaxCatalogChars" => limits with { MaxCatalogChars = (int)value },
			"MaxEntries" => limits with { MaxEntries = (int)value },
			"MaxPatternChars" => limits with { MaxPatternChars = (int)value },
			"MatchTimeout" => limits with { MatchTimeout = TimeSpan.FromTicks(value) },
			_ => throw new ArgumentOutOfRangeException(nameof(property), property, "Unknown property."),
		};
	}

	/// <summary>The defaults: the notice is written, the limits are the default limits of the engine.</summary>
	[Fact]
	public void Options_Defaults_NoticeOnAndDefaultLimits()
	{
		// Act
		ImportOptions options = new() { SourcePath = "a", UpstreamTag = "b" };

		// Assert
		Assert.True(options.IncludeNotice);
		Assert.Equal(TemplateLimits.Default, options.Limits);
		Assert.Equal(CatalogOptions.Default, options.CatalogLimits);
		Assert.Equal("a", options.SourcePath);
		Assert.Equal("b", options.UpstreamTag);
	}

	/// <summary>The options are a record: equal when all five values are equal, and a <c>with</c> expression changes one.</summary>
	[Fact]
	public void Options_ValueEquality_ComparesAllFiveProperties()
	{
		// Arrange
		ImportOptions options = new() { SourcePath = "a", UpstreamTag = "b" };
		ImportOptions same = new() { SourcePath = "a", UpstreamTag = "b" };

		// Act & Assert
		Assert.Equal(options, same);
		Assert.Equal(options.GetHashCode(), same.GetHashCode());
		Assert.NotEqual(options, options with { SourcePath = "c" });
		Assert.NotEqual(options, options with { UpstreamTag = "c" });
		Assert.NotEqual(options, options with { IncludeNotice = false });
		Assert.NotEqual(options, options with { Limits = TemplateLimits.Default with { MaxFields = 1 } });
		Assert.NotEqual(options, options with { CatalogLimits = CatalogOptions.Default with { MaxEntries = 1 } });
		Assert.Equal("c", (options with { SourcePath = "c" }).SourcePath);
	}

	/// <summary><c>SourcePath</c> and <c>UpstreamTag</c> are <c>required</c>: the caller must say where the text comes from.</summary>
	/// <param name="property">The name of the property.</param>
	[Theory]
	[InlineData("SourcePath")]
	[InlineData("UpstreamTag")]
	public void Options_SourcePathAndUpstreamTag_AreRequiredMembers(string property)
	{
		// Act
		PropertyInfo? info = typeof(ImportOptions).GetProperty(property, BindingFlags.Instance | BindingFlags.NonPublic);

		// Assert
		Assert.NotNull(info);
		Assert.True(Attribute.IsDefined(info, typeof(RequiredMemberAttribute)));
	}

	/// <summary>The three types are the shapes of section 2 of docs/dev/textextract/converter-spec.md: a sealed record, a sealed class, and two static classes.</summary>
	[Fact]
	public void Types_AreSealedOrStatic()
	{
		// Assert
		Assert.True(typeof(ImportOptions).IsSealed);
		Assert.True(typeof(ImportResult).IsSealed);
		Assert.True(typeof(LegacyTemplateImporter).IsAbstract && typeof(LegacyTemplateImporter).IsSealed);
		Assert.True(typeof(LegacyIndexImporter).IsAbstract && typeof(LegacyIndexImporter).IsSealed);
		Assert.Equal("GoldBull.Apps.Cli.TextExtract.Import", typeof(LegacyIndexImporter).Namespace);
		Assert.Equal("GoldBull.Apps.Cli.TextExtract.Import", typeof(ImportOptions).Namespace);
	}

	/// <summary>A null text is an <see cref="ArgumentNullException"/> naming the parameter of the signature of section 2 of docs/dev/textextract/converter-spec.md.</summary>
	[Fact]
	public void Convert_NullText_ThrowsArgumentNullException()
	{
		// Act
		ArgumentNullException index = Assert.Throws<ArgumentNullException>(() => LegacyIndexImporter.Convert(null!, Options()));
		ArgumentNullException template = Assert.Throws<ArgumentNullException>(() => LegacyTemplateImporter.Convert(null!, Options()));

		// Assert
		Assert.Equal("legacyIndex", index.ParamName);
		Assert.Equal("legacyTemplate", template.ParamName);
	}

	/// <summary>Null options are an <see cref="ArgumentNullException"/> naming <c>options</c>: the options are required, there is no default.</summary>
	[Fact]
	public void Convert_NullOptions_ThrowsArgumentNullException()
	{
		// Act
		ArgumentNullException index = Assert.Throws<ArgumentNullException>(() => LegacyIndexImporter.Convert(TRIVIAL_INDEX, null!));
		ArgumentNullException template = Assert.Throws<ArgumentNullException>(() => LegacyTemplateImporter.Convert(TRIVIAL_TEMPLATE, null!));

		// Assert
		Assert.Equal("options", index.ParamName);
		Assert.Equal("options", template.ParamName);
	}

	/// <summary>The null check comes first: with a null text, options that are invalid in every way still give the null exception.</summary>
	[Fact]
	public void Convert_NullTextAndInvalidOptions_ThrowsArgumentNullFirst()
	{
		// Arrange
		ImportOptions invalid = new()
		{
			SourcePath = string.Empty,
			UpstreamTag = " ",
			IncludeNotice = true,
			Limits = TemplateLimits.Default with { MaxFields = 0 },
			CatalogLimits = CatalogOptions.Default with { MaxEntries = -1 },
		};

		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => LegacyIndexImporter.Convert(null!, invalid));
		Assert.Throws<ArgumentNullException>(() => LegacyTemplateImporter.Convert(null!, invalid));
	}

	/// <summary>With both arguments null the exception is still the null exception.</summary>
	[Fact]
	public void Convert_BothArgumentsNull_ThrowsArgumentNullException()
	{
		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => LegacyIndexImporter.Convert(null!, null!));
		Assert.Throws<ArgumentNullException>(() => LegacyTemplateImporter.Convert(null!, null!));
	}

	/// <summary>A null <c>Limits</c> is an <see cref="ArgumentNullException"/> naming the property, from both importers: both validate both properties (section 2 of docs/dev/textextract/converter-spec.md).</summary>
	[Fact]
	public void Convert_NullLimits_ThrowsArgumentNullExceptionNamingTheProperty()
	{
		// Arrange
		ImportOptions options = Options() with { Limits = null! };

		// Act
		ArgumentNullException index = Assert.Throws<ArgumentNullException>(() => ConvertIndex(TRIVIAL_INDEX, options));
		ArgumentNullException template = Assert.Throws<ArgumentNullException>(() => ConvertTemplate(TRIVIAL_TEMPLATE, options));

		// Assert
		Assert.Equal("Limits", index.ParamName);
		Assert.Equal("Limits", template.ParamName);
	}

	/// <summary>A null <c>CatalogLimits</c> is an <see cref="ArgumentNullException"/> naming the property, from both importers.</summary>
	[Fact]
	public void Convert_NullCatalogLimits_ThrowsArgumentNullExceptionNamingTheProperty()
	{
		// Arrange
		ImportOptions options = Options() with { CatalogLimits = null! };

		// Act
		ArgumentNullException index = Assert.Throws<ArgumentNullException>(() => ConvertIndex(TRIVIAL_INDEX, options));
		ArgumentNullException template = Assert.Throws<ArgumentNullException>(() => ConvertTemplate(TRIVIAL_TEMPLATE, options));

		// Assert
		Assert.Equal("CatalogLimits", index.ParamName);
		Assert.Equal("CatalogLimits", template.ParamName);
	}

	/// <summary>The null checks come first: a null <c>Limits</c> together with an invalid <c>CatalogLimits</c> is the null exception, and so is the reverse.</summary>
	[Fact]
	public void Convert_NullLimitsPropertyTogetherWithInvalidLimits_ThrowsArgumentNullFirst()
	{
		// Arrange
		ImportOptions nullLimits = Options() with { Limits = null!, CatalogLimits = CatalogOptions.Default with { MaxEntries = 0 } };
		ImportOptions nullCatalogLimits = Options() with { Limits = TemplateLimits.Default with { MaxFields = 0 }, CatalogLimits = null! };

		// Act
		ArgumentNullException index = Assert.Throws<ArgumentNullException>(() => ConvertIndex(TRIVIAL_INDEX, nullLimits));
		ArgumentNullException template = Assert.Throws<ArgumentNullException>(() => ConvertTemplate(TRIVIAL_TEMPLATE, nullLimits));
		ArgumentNullException indexReverse = Assert.Throws<ArgumentNullException>(() => ConvertIndex(TRIVIAL_INDEX, nullCatalogLimits));
		ArgumentNullException templateReverse = Assert.Throws<ArgumentNullException>(() => ConvertTemplate(TRIVIAL_TEMPLATE, nullCatalogLimits));

		// Assert
		Assert.Equal("Limits", index.ParamName);
		Assert.Equal("Limits", template.ParamName);
		Assert.Equal("CatalogLimits", indexReverse.ParamName);
		Assert.Equal("CatalogLimits", templateReverse.ParamName);
	}

	/// <summary>
	/// The order of the checks (section 2 of docs/dev/textextract/converter-spec.md): an invalid limit is checked before the source path of the notice, so options with
	/// <c>MaxFields</c> 0 and an empty <c>SourcePath</c> give an <see cref="ArgumentOutOfRangeException"/> naming <c>MaxFields</c>, and not
	/// the <see cref="ArgumentException"/> of the path.
	/// </summary>
	[Fact]
	public void Convert_InvalidLimitAndEmptySourcePathWithTheNotice_ThrowsArgumentOutOfRangeForTheLimit()
	{
		// Arrange
		ImportOptions options = new()
		{
			SourcePath = string.Empty,
			UpstreamTag = UPSTREAM_TAG,
			IncludeNotice = true,
			Limits = TemplateLimits.Default with { MaxFields = 0 },
		};

		// Act
		ArgumentOutOfRangeException index = Assert.Throws<ArgumentOutOfRangeException>(() => ConvertIndex(TRIVIAL_INDEX, options));
		ArgumentOutOfRangeException template = Assert.Throws<ArgumentOutOfRangeException>(() => ConvertTemplate(TRIVIAL_TEMPLATE, options));

		// Assert
		Assert.Equal("MaxFields", index.ParamName);
		Assert.Equal("MaxFields", template.ParamName);
	}

	/// <summary>The parameter name of an out-of-range catalog timeout is <c>MatchTimeout</c>, exactly, from both importers.</summary>
	[Fact]
	public void Convert_InvalidCatalogTimeout_ParamNameIsMatchTimeout()
	{
		// Arrange
		ImportOptions options = Options() with { CatalogLimits = CatalogOptions.Default with { MatchTimeout = TimeSpan.Zero } };

		// Act
		ArgumentOutOfRangeException index = Assert.Throws<ArgumentOutOfRangeException>(() => ConvertIndex(TRIVIAL_INDEX, options));
		ArgumentOutOfRangeException template = Assert.Throws<ArgumentOutOfRangeException>(() => ConvertTemplate(TRIVIAL_TEMPLATE, options));

		// Assert
		Assert.Equal("MatchTimeout", index.ParamName);
		Assert.Equal("MatchTimeout", template.ParamName);
	}

	/// <summary>An empty text is not an exception: it is a diagnostic (TX3101 for an index, TX3016 and TX3014 for a template).</summary>
	[Fact]
	public void Convert_EmptyText_IsADiagnosticAndNotAnException()
	{
		// Act
		ImportResult index = ConvertIndex(string.Empty);
		ImportResult template = ConvertTemplate(string.Empty);

		// Assert
		AssertRejected(index, "TX3101 1:1");
		Assert.Equal(["TX3014", "TX3016"], template.Diagnostics.Select(static diagnostic => diagnostic.Code).Order(StringComparer.Ordinal).ToArray());
		Assert.False(template.Succeeded);
		Assert.Null(template.Text);
	}

	/// <summary>An invalid limit of <c>Limits</c> is an <see cref="ArgumentOutOfRangeException"/> naming the property, from both importers, before any work.</summary>
	/// <param name="property">The property that is invalid.</param>
	/// <param name="value">Its value.</param>
	[Theory]
	[MemberData(nameof(InvalidTemplateLimits))]
	public void Convert_InvalidTemplateLimit_ThrowsArgumentOutOfRangeNamingTheProperty(string property, int value)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(property);
		ImportOptions options = Options() with { Limits = WithTemplateLimit(property, value) };

		// Act
		ArgumentOutOfRangeException index = Assert.Throws<ArgumentOutOfRangeException>(() => ConvertIndex(TRIVIAL_INDEX, options));
		ArgumentOutOfRangeException template = Assert.Throws<ArgumentOutOfRangeException>(() => ConvertTemplate(TRIVIAL_TEMPLATE, options));

		// Assert
		AssertNamesTheProperty(index, property);
		AssertNamesTheProperty(template, property);
	}

	/// <summary>An invalid limit of <c>CatalogLimits</c> is an <see cref="ArgumentOutOfRangeException"/> naming the property, from both importers, before any work.</summary>
	/// <param name="property">The property that is invalid.</param>
	/// <param name="value">Its value: a count, or for the timeout a number of ticks.</param>
	[Theory]
	[MemberData(nameof(InvalidCatalogLimits))]
	public void Convert_InvalidCatalogLimit_ThrowsArgumentOutOfRangeNamingTheProperty(string property, long value)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(property);
		ImportOptions options = Options() with { CatalogLimits = WithCatalogLimit(property, value) };

		// Act
		ArgumentOutOfRangeException index = Assert.Throws<ArgumentOutOfRangeException>(() => ConvertIndex(TRIVIAL_INDEX, options));
		ArgumentOutOfRangeException template = Assert.Throws<ArgumentOutOfRangeException>(() => ConvertTemplate(TRIVIAL_TEMPLATE, options));

		// Assert
		AssertNamesTheProperty(index, property);
		AssertNamesTheProperty(template, property);
	}

	/// <summary>An invalid limit is refused whatever the text is and with the notice off: the check does not depend on the work.</summary>
	[Fact]
	public void Convert_InvalidLimitWithDefectiveTextAndNoNotice_StillThrows()
	{
		// Arrange
		ImportOptions options = Options(includeNotice: false) with { CatalogLimits = CatalogOptions.Default with { MaxCatalogChars = 0 } };

		// Act & Assert
		Assert.Throws<ArgumentOutOfRangeException>(() => ConvertIndex(string.Empty, options));
		Assert.Throws<ArgumentOutOfRangeException>(() => ConvertIndex("not an index at all", options));
		Assert.Throws<ArgumentOutOfRangeException>(() => ConvertTemplate(string.Empty, options));
	}

	/// <summary>Limits at the edge of the valid range are accepted by both importers (the limit then acts as a diagnostic, never as an exception).</summary>
	/// <param name="property">The property.</param>
	/// <param name="value">Its value: a count, or for the timeout a number of ticks.</param>
	[Theory]
	[MemberData(nameof(BoundaryCatalogLimits))]
	public void Convert_LimitAtTheEdgeOfTheRange_DoesNotThrow(string property, long value)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(property);
		ImportOptions options = Options() with { CatalogLimits = WithCatalogLimit(property, value) };

		// Act
		ImportResult index = ConvertIndex(TRIVIAL_INDEX, options);
		ImportResult template = ConvertTemplate(TRIVIAL_TEMPLATE, options);

		// Assert
		Assert.NotNull(index);
		Assert.NotNull(template);
		Assert.Equal(index.Succeeded, index.Text is not null);
		Assert.Equal(template.Succeeded, template.Text is not null);
	}

	/// <summary>The size limit of the template (<c>Limits.MaxTemplateChars</c>) does not apply to an index, and the one of the index does not apply to a template.</summary>
	[Fact]
	public void Convert_SizeLimitOfTheOtherKind_HasNoEffect()
	{
		// Arrange
		ImportOptions smallTemplates = Options() with { Limits = TemplateLimits.Default with { MaxTemplateChars = 1 } };
		ImportOptions smallCatalogs = Options() with { CatalogLimits = CatalogOptions.Default with { MaxCatalogChars = 1 } };

		// Act
		ImportResult index = ConvertIndex(TRIVIAL_INDEX, smallTemplates);
		ImportResult template = ConvertTemplate(TRIVIAL_TEMPLATE, smallCatalogs);

		// Assert
		AssertConverted(index, "catalog 1\n\nentry `p` `c` uses x\n");
		AssertConverted(template, "textextract 1\n\nfield A `\\S+`\n\nstate Start\n  match `a {{A}}`\n");
	}
}
