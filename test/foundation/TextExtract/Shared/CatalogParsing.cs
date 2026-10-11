// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Shared.DiagnosticFormat;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Shared;

/// <summary>Reads catalogs written as raw string literals and asserts the outcome, for the tests of catalogs and libraries.</summary>
internal static class CatalogParsing
{
	/// <summary>Reads a catalog text; a fence: its line endings become LF and it ends with one.</summary>
	/// <param name="catalog">The catalog as written in a raw string literal.</param>
	/// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
	/// <returns>The parse result.</returns>
	internal static CatalogParseResult Parse(string catalog, CatalogOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(catalog);
		return TemplateCatalog.Parse(Fence(catalog), options);
	}

	/// <summary>Reads a catalog that must have no diagnostic at all.</summary>
	/// <param name="catalog">The catalog as written in a raw string literal.</param>
	/// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
	/// <returns>The catalog.</returns>
	internal static TemplateCatalog ParseValid(string catalog, CatalogOptions? options = null)
	{
		CatalogParseResult result = Parse(catalog, options);
		Assert.True(result.Succeeded, "Unexpected diagnostics: " + Describe(result.Diagnostics));
		Assert.Empty(result.Diagnostics);
		Assert.NotNull(result.Catalog);
		return result.Catalog;
	}

	/// <summary>Asserts that a catalog text is rejected with exactly the given diagnostics.</summary>
	/// <param name="result">The parse result.</param>
	/// <param name="diagnostics">The expected diagnostics in the form of Appendix E, in the order returned.</param>
	internal static void AssertRejected(CatalogParseResult result, params IReadOnlyList<string> diagnostics)
	{
		ArgumentNullException.ThrowIfNull(result);
		Assert.False(result.Succeeded, "The catalog was accepted.");
		Assert.Null(result.Catalog);
		Assert.Equal(diagnostics, Render(result.Diagnostics));
		Assert.All(result.Diagnostics, static diagnostic => Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity));
		Assert.All(result.Diagnostics, static diagnostic => Assert.Null(diagnostic.Source));
	}

	/// <summary>Builds the text of a catalog with the given number of identical entries.</summary>
	/// <param name="entries">The number of entries.</param>
	/// <returns>The catalog text.</returns>
	internal static string ManyEntries(int entries)
	{
		StringBuilder builder = new("catalog 1\n");
		for (int i = 0; i < entries; i++)
		{
			builder.Append("entry `p` `c` uses t\n");
		}

		return builder.ToString();
	}
}
