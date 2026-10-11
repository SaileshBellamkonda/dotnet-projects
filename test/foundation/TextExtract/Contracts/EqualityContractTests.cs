// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Shared.CatalogParsing;
using static GoldBull.TextExtract.Shared.TemplateTexts;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Contracts;

/// <summary>
/// Tests of which types of the API have value equality and which have reference equality (section 8.1 of the TextExtract specification): the template, the set, the
/// catalog and the library are classes, never records, and compare by reference; the options and limits are records, and the
/// <c>with</c> expression is how a limit is overridden. The equality of the other classes is not part of the contract and is not tested.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EqualityContractTests
{
	private const string TEMPLATE = "textextract 1\nfield A `x`\nstate S\n  match `{{A}}`\n";

	private static bool OverridesEquality(Type type)
	{
		MethodInfo? equals = type.GetMethod("Equals", BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly, binder: null, types: [typeof(object)], modifiers: null);
		MethodInfo? hash = type.GetMethod("GetHashCode", BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly, binder: null, types: Type.EmptyTypes, modifiers: null);
		return equals is not null || hash is not null;
	}

	/// <summary>The template, the set, the catalog and the library do not override equality: two with the same content are two objects.</summary>
	[Fact]
	public void Classes_CompareByReference()
	{
		// Arrange
		TextExtractTemplate template = Compile(TEMPLATE);
		TextExtractTemplate sameText = Compile(TEMPLATE);
		TemplateSet set = TemplateSet.Create("s", [template]).Set!;
		TemplateSet sameSet = TemplateSet.Create("s", [template]).Set!;
		TemplateCatalog catalog = ParseValid("catalog 1");
		TemplateCatalog sameCatalog = ParseValid("catalog 1");
		TemplateLibrary library = new(catalog, static _ => null);
		TemplateLibrary sameLibrary = new(catalog, static _ => null);

		// Act & Assert
		Assert.False(template.Equals(sameText));
		Assert.False(set.Equals(sameSet));
		Assert.False(catalog.Equals(sameCatalog));
		Assert.False(library.Equals(sameLibrary));
		Assert.True(template.Equals(template));
		Assert.True(set.Equals(set));
		Assert.True(catalog.Equals(catalog));
		Assert.True(library.Equals(library));
		Assert.False(OverridesEquality(typeof(TextExtractTemplate)));
		Assert.False(OverridesEquality(typeof(TemplateSet)));
		Assert.False(OverridesEquality(typeof(TemplateCatalog)));
		Assert.False(OverridesEquality(typeof(TemplateLibrary)));
	}

	/// <summary>The record <see cref="ExtractRecord"/> is a class with value equality of its own, not a record.</summary>
	[Fact]
	public void ExtractRecord_OverridesEqualityByHand()
	{
		// Assert
		Assert.True(OverridesEquality(typeof(ExtractRecord)));
		Assert.Null(typeof(ExtractRecord).GetMethod("<Clone>$", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance));
	}

	/// <summary>The value types of the API have value equality: the diagnostic, the field value and the statistics.</summary>
	[Fact]
	public void ValueTypes_AreStructsWithValueEquality()
	{
		// Assert
		Assert.True(typeof(Diagnostic).IsValueType);
		Assert.True(typeof(FieldValue).IsValueType);
		Assert.True(typeof(ExtractStatistics).IsValueType);
		Assert.True(typeof(IEquatable<Diagnostic>).IsAssignableFrom(typeof(Diagnostic)));
		Assert.True(typeof(IEquatable<FieldValue>).IsAssignableFrom(typeof(FieldValue)));
		Assert.True(typeof(IEquatable<ExtractStatistics>).IsAssignableFrom(typeof(ExtractStatistics)));
	}

	/// <summary>The options and limits are records: equal when all their values are, with a hash code that agrees, and unchanged by a <c>with</c> expression.</summary>
	[Fact]
	public void OptionsAndLimits_AreRecordsWithValueEquality()
	{
		// Arrange
		TemplateLimits limits = TemplateLimits.Default with { MaxFields = 5 };
		ExtractLimits extractLimits = ExtractLimits.Default with { MaxRecords = 5 };

		// Act & Assert
		Assert.Equal(TemplateLimits.Default, new TemplateLimits());
		Assert.Equal(TemplateOptions.Default, new TemplateOptions());
		Assert.Equal(ExtractLimits.Default, new ExtractLimits());
		Assert.Equal(ExtractOptions.Default, new ExtractOptions());
		Assert.Equal(CatalogOptions.Default, new CatalogOptions());
		Assert.Equal(TemplateOptions.Default with { Limits = limits }, TemplateOptions.Default with { Limits = TemplateLimits.Default with { MaxFields = 5 } });
		Assert.Equal(
			(TemplateOptions.Default with { Limits = limits }).GetHashCode(),
			(TemplateOptions.Default with { Limits = TemplateLimits.Default with { MaxFields = 5 } }).GetHashCode());
		Assert.NotEqual(TemplateOptions.Default, TemplateOptions.Default with { Limits = limits });
		Assert.NotEqual(TemplateOptions.Default, TemplateOptions.Default with { MatchTimeout = TimeSpan.FromSeconds(1) });
		Assert.NotEqual(ExtractOptions.Default, ExtractOptions.Default with { Limits = extractLimits });
		Assert.Equal(512, TemplateLimits.Default.MaxFields);
		Assert.Equal(100_000, ExtractLimits.Default.MaxRecords);
		Assert.Equal(TimeSpan.FromSeconds(2), TemplateOptions.Default.MatchTimeout);
	}

	/// <summary>The defaults of section 7.1 and 7.3 and the documented ones of the options.</summary>
	[Fact]
	public void Default_Limits_AreThoseOfTheSpecification()
	{
		// Act
		TemplateLimits template = TemplateLimits.Default;
		ExtractLimits extract = ExtractLimits.Default;

		// Assert
		Assert.Equal(262_144, template.MaxTemplateChars);
		Assert.Equal(512, template.MaxFields);
		Assert.Equal(64, template.MaxStates);
		Assert.Equal(4_096, template.MaxRules);
		Assert.Equal(1_024, template.MaxRulesPerState);
		Assert.Equal(4_096, template.MaxPatternChars);
		Assert.Equal(16_384, template.MaxExpandedPatternChars);
		Assert.Equal(64, template.MaxNameChars);
		Assert.Equal(33_554_432, extract.MaxInputChars);
		Assert.Equal(65_536, extract.MaxLineChars);
		Assert.Equal(100_000, extract.MaxRecords);
		Assert.Equal(TemplateLimits.Default, TemplateOptions.Default.Limits);
		Assert.Equal(ExtractLimits.Default, ExtractOptions.Default.Limits);
	}

	/// <summary>The default instances are not changed by anything a test does with <c>with</c>: the options are immutable.</summary>
	[Fact]
	public void Default_Instances_AreNotChangedByWith()
	{
		// Act
		TemplateOptions changed = TemplateOptions.Default with { MatchTimeout = TimeSpan.FromMilliseconds(5) };
		ExtractOptions extractChanged = ExtractOptions.Default with { Limits = ExtractLimits.Default with { MaxInputChars = 7 } };
		CatalogOptions catalogChanged = CatalogOptions.Default with { MaxEntries = 3 };

		// Assert
		Assert.Equal(TimeSpan.FromMilliseconds(5), changed.MatchTimeout);
		Assert.Equal(TimeSpan.FromSeconds(2), TemplateOptions.Default.MatchTimeout);
		Assert.Equal(7, extractChanged.Limits.MaxInputChars);
		Assert.Equal(33_554_432, ExtractOptions.Default.Limits.MaxInputChars);
		Assert.Equal(3, catalogChanged.MaxEntries);
		Assert.Equal(20_000, CatalogOptions.Default.MaxEntries);
	}
}
