// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract;

/// <summary>
/// The template sources that the last call of <c>UseTextExtractTemplates</c> selected, and the composition of them with the providers that were added with <c>AddTemplateProvider</c>.
/// </summary>
/// <remarks>
/// <para>
/// The order is fixed: the directory, the providers of the host, the providers that were added, then the template packs in the order they were added. A pack is a source only when it has a variant in the
/// format of TextExtract (<see cref="PackTemplateProvider.CanRead"/>); a pack of another format is left to the engine that reads it. The sources belong to the service collection and hold no provider that a container creates: the
/// directory provider and the pack providers are created the first time a composition needs them and are kept by the <see cref="TemplateSourceCache"/> of the container, so every composition of one container
/// (the default domain and the keyed domains) shares them and their caches exist once for the container, while each container built from the collection has providers of its own. A provider that cannot be created (a directory that
/// does not exist) throws every time a composition asks for it; the failure is not remembered.
/// </para>
/// <para>
/// Only the packs are filtered by the drivers of the container: a pack serves a platform only while a registered device type lists it (<see cref="TemplateSourceCache.IsListedByADriver"/>). The directory and the providers
/// answer whatever the drivers are, and the packs stay the last sources.
/// </para>
/// <para>
/// Only the packs carry the single-template changes of the host (<see cref="PackChanges"/>): the changes of a pack are found by the id of the pack, and the changes that a lookup by name sees by the instance of its source, and both are handed
/// to its provider. The directory and the providers are the content of the host, which a change of the engine does not reach.
/// </para>
/// <para>
/// The engine holds no template of its own: sources that are all empty compose to a provider that finds nothing and does not know any name, so a registration with no source at all is valid.
/// </para>
/// </remarks>
/// <param name="directory">The template directory, or <see langword="null"/> for none.</param>
/// <param name="providers">The providers of the host, in the order they were added; the array is not changed.</param>
/// <param name="templateOptions">The limits and the match timeout for the templates that the directory and the packs read.</param>
/// <param name="packs">The template packs of the host, in the order they were added, empty for none; the list is copied, and the members of a pack are not read until a composition needs the pack.</param>
/// <param name="changes">The single-template changes of the host by the id of the pack that holds the templates, empty for none; a pack without an entry has no change; the entries are copied.</param>
/// <param name="changesByName">The changes that a lookup by name sees, by the instance of the source of the packs, or <see langword="null"/> for none beside <paramref name="changes"/>; a pack whose source has no entry answers a name with its own changes; the entries are copied.</param>
internal sealed class TemplateSources(string? directory, ITextExtractTemplateProvider[] providers, TemplateOptions templateOptions, IReadOnlyList<TemplatePack> packs, IReadOnlyDictionary<string, PackChanges> changes, IReadOnlyDictionary<ITemplateSource, PackChanges>? changesByName = null)
{
	// The catalog of a registration that has no source: the header and no entry.
	private const string EMPTY_CATALOG = "catalog 1";

	private readonly TemplatePack[] _packs = [.. packs];

	private readonly Dictionary<string, PackChanges> _changes = new(changes, StringComparer.Ordinal);

	private readonly Dictionary<ITemplateSource, PackChanges> _changesByName = new(changesByName ?? new Dictionary<ITemplateSource, PackChanges>(), ReferenceEqualityComparer.Instance);

	/// <summary>Composes the sources with the providers that were added.</summary>
	/// <param name="added">The providers that were added with <c>AddTemplateProvider</c> and are visible to the credential domain, in the order they were added.</param>
	/// <param name="cache">The providers that the container has created from these sources; the directory provider and the pack providers are taken from it, or created in it.</param>
	/// <returns>The only source when there is exactly one, a <see cref="CompositeTemplateProvider"/> over the sources in order when there are several, and a provider that holds no template when there is none.</returns>
	/// <exception cref="DirectoryNotFoundException">The template directory does not exist.</exception>
	internal ITextExtractTemplateProvider Compose(IReadOnlyList<ITextExtractTemplateProvider> added, TemplateSourceCache cache)
	{
		ArgumentNullException.ThrowIfNull(added);
		ArgumentNullException.ThrowIfNull(cache);

		List<ITextExtractTemplateProvider> sources = [];
		if (directory is not null)
		{
			sources.Add(cache.DirectoryProvider(directory, templateOptions));
		}

		sources.AddRange(providers);
		sources.AddRange(added);
		foreach (TemplatePack pack in _packs.Where(PackTemplateProvider.CanRead))
		{
			PackChanges? byName = _changesByName.GetValueOrDefault(PackTemplateProvider.ReadableVariant(pack)!.Source);
			sources.Add(cache.PackProvider(pack, templateOptions, _changes.GetValueOrDefault(pack.Id, PackChanges.None), byName));
		}

		// No source: the library over an empty catalog finds nothing and gives the result of a name that is not known, the one the engine gives.
		if (sources.Count == 0)
		{
			return new LibraryTemplateProvider(new TemplateLibrary(TemplateCatalog.Parse(EMPTY_CATALOG).Catalog!, static _ => null, templateOptions));
		}

		// One source needs no wrapper.
		return sources.Count == 1 ? sources[0] : new CompositeTemplateProvider(sources);
	}
}
