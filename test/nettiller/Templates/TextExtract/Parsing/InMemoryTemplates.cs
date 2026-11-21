// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Parsing;

/// <summary>
/// Builds template providers and parsers over the catalog and the templates of <see cref="ParsingTemplates"/>, or over others given by a test.
/// </summary>
internal static class InMemoryTemplates
{
	/// <summary>Creates a provider over the catalog and the templates of <see cref="ParsingTemplates"/>.</summary>
	/// <param name="options">The options for reading the templates, or <see langword="null"/> for the defaults.</param>
	/// <returns>The provider.</returns>
	internal static LibraryTemplateProvider Provider(TemplateOptions? options = null) => Provider(ParsingTemplates.CATALOG, ParsingTemplates.TEMPLATES, options);

	/// <summary>Creates a provider over a catalog and templates.</summary>
	/// <param name="catalog">The text of the catalog.</param>
	/// <param name="templates">The text of each template by name.</param>
	/// <param name="options">The options for reading the templates, or <see langword="null"/> for the defaults.</param>
	/// <returns>The provider.</returns>
	/// <exception cref="InvalidOperationException">The catalog does not parse, which is a defect of the test.</exception>
	internal static LibraryTemplateProvider Provider(string catalog, IReadOnlyDictionary<string, string> templates, TemplateOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(catalog);
		ArgumentNullException.ThrowIfNull(templates);

		CatalogParseResult parsed = TemplateCatalog.Parse(catalog);
		if (parsed.Catalog is not { } parsedCatalog)
		{
			throw new InvalidOperationException("The catalog of the test does not parse.");
		}

		return new LibraryTemplateProvider(new TemplateLibrary(parsedCatalog, name => templates.GetValueOrDefault(name), options));
	}

	/// <summary>Creates a parser over the catalog and the templates of <see cref="ParsingTemplates"/>.</summary>
	/// <param name="options">The options for reading the templates, or <see langword="null"/> for the defaults.</param>
	/// <returns>The parser.</returns>
	internal static TextExtractCliOutputParser Parser(TemplateOptions? options = null) => new(Provider(options));
}
