// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Templates;

/// <summary>
/// The check that the packs which a verb leaves on a templates scope really parse the output of a command: the pack that serves the platform is found, its catalog and templates are read from the source of the pack, and the output is parsed with the TextExtract library.
/// </summary>
internal static class DefaultTemplatesParsing
{
	private const string CATALOG_NAME = "index.textextract-catalog";

	private const string TEMPLATE_EXTENSION = ".textextract";

	/// <summary>Parses the output of a command through the pack that a verb leaves on a scope for a platform.</summary>
	/// <param name="verb">The verb, applied to a templates scope that keeps its packs by id.</param>
	/// <param name="platform">The platform of the device that printed the output.</param>
	/// <param name="command">The command that printed the output.</param>
	/// <param name="output">The text that the device printed.</param>
	/// <returns>The records of the parse as text, one line for each record, each line the fields in the order of the template as <c>NAME=value</c> joined with semicolons; <see langword="null"/> when no pack on the scope serves the platform.</returns>
	/// <exception cref="Xunit.Sdk.XunitException">The pack of the platform holds no catalog that parses, no entry for the command, or a template that does not load.</exception>
	internal static string[]? Parse(Func<ITemplatesBuilder, ITemplatesBuilder> verb, string platform, string command, string output)
	{
		ArgumentNullException.ThrowIfNull(verb);
		ArgumentNullException.ThrowIfNull(platform);
		ArgumentNullException.ThrowIfNull(command);
		ArgumentNullException.ThrowIfNull(output);

		StoringTemplatesBuilder builder = new();
		_ = verb(builder);
		TemplatePack? pack = builder.Packs.FirstOrDefault(held => held.Platforms.Contains(platform, StringComparer.Ordinal));
		if (pack is null)
		{
			return null;
		}

		ITemplateSource source = Assert.Single(pack.Variants).Source;
		CatalogParseResult catalog = TemplateCatalog.Parse(ReadText(source, CATALOG_NAME));
		Assert.True(catalog.Succeeded, "The catalog of the pack '" + pack.Id + "' does not parse: " + string.Join("; ", catalog.Diagnostics));
		TemplateLibrary library = new(catalog.Catalog, name => source.Names.Contains(name + TEMPLATE_EXTENSION, StringComparer.Ordinal) ? ReadText(source, name + TEMPLATE_EXTENSION) : null);
		LibraryLookup? lookup = library.Find(platform, command);
		Assert.NotNull(lookup);
		Assert.True(lookup.Succeeded, "The templates of '" + command + "' for '" + platform + "' do not load: " + string.Join("; ", lookup.Diagnostics));

		ExtractResult result = lookup.Set.Extract(output);
		Assert.True(result.Succeeded, "The parse of the output of '" + command + "' failed: " + string.Join("; ", result.Diagnostics));
		return [.. result.Records.Select(static record => string.Join(';', record.FieldNames.Select(name => name + "=" + record[name].Text)))];
	}

	private static string ReadText(ITemplateSource source, string name)
	{
		using StreamReader reader = new(source.Open(name), Encoding.UTF8);
		return reader.ReadToEnd();
	}
}
