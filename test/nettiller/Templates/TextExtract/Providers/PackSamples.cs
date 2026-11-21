// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Providers;

/// <summary>
/// Builds the template packs that the tests of the pack provider and of the template sources read: a catalog and templates behind a counting source, declared for some platforms.
/// </summary>
internal static class PackSamples
{
	/// <summary>The command that the packs of the order tests answer, each with a template of its own.</summary>
	internal const string SHARED_COMMAND = "show version";

	/// <summary>The platform that the packs of the order tests answer. The packs are synthetic and the name is only a platform that the default drivers list.</summary>
	internal const string SHARED_PLATFORM = "arista_eos";

	/// <summary>Gets the changes of the packs of a host that made no single-template change.</summary>
	/// <value>An empty set of changes, by the id of the pack.</value>
	internal static IReadOnlyDictionary<string, PackChanges> NoChanges { get; } = new Dictionary<string, PackChanges>();

	/// <summary>Builds a source with the layout of a template directory: <c>index.textextract-catalog</c> and one <c>&lt;name&gt;.textextract</c> for each template.</summary>
	/// <param name="catalog">The text of the catalog.</param>
	/// <param name="templates">The texts of the templates, by name.</param>
	/// <returns>The source; nothing was opened yet.</returns>
	internal static CountingTemplateSource Source(string catalog, IReadOnlyDictionary<string, string> templates)
	{
		ArgumentNullException.ThrowIfNull(catalog);
		ArgumentNullException.ThrowIfNull(templates);

		Dictionary<string, string> files = new(StringComparer.Ordinal) { ["index.textextract-catalog"] = catalog };
		foreach (KeyValuePair<string, string> template in templates)
		{
			files[template.Key + ".textextract"] = template.Value;
		}

		return new CountingTemplateSource(files);
	}

	/// <summary>Builds a pack with one variant in the format of TextExtract.</summary>
	/// <param name="id">The id of the pack.</param>
	/// <param name="source">The source of the variant.</param>
	/// <param name="platforms">The platforms that the pack declares.</param>
	/// <returns>The pack.</returns>
	internal static TemplatePack Pack(string id, ITemplateSource source, params IReadOnlyList<string> platforms) => In("textextract", id, source, platforms);

	/// <summary>Builds a pack with one variant in the given format.</summary>
	/// <param name="format">The format of the variant.</param>
	/// <param name="id">The id of the pack.</param>
	/// <param name="source">The source of the variant.</param>
	/// <param name="platforms">The platforms that the pack declares.</param>
	/// <returns>The pack.</returns>
	internal static TemplatePack In(string format, string id, ITemplateSource source, IReadOnlyList<string> platforms) => new(id, platforms, [new TemplateVariant(format, 1, source)]);

	/// <summary>Builds a pack that answers the shared platform and command with the template of the given name.</summary>
	/// <param name="id">The id of the pack.</param>
	/// <param name="templateName">The name of the template that the catalog of the pack selects.</param>
	/// <returns>The pack, with a counting source.</returns>
	internal static TemplatePack Answering(string id, string templateName) =>
		Pack(id, Source(SampleTemplates.Catalog((SHARED_PLATFORM, SHARED_COMMAND, templateName)), new Dictionary<string, string> { [templateName] = SampleTemplates.Identified("X") }), SHARED_PLATFORM);
}
