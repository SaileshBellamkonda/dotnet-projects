// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Conformance;

/// <summary>
/// Lists the templates of the converted bundle the way a consumer reaches them: through the catalog of the bundle and the source that its library reads the files with, never by listing a folder.
/// </summary>
/// <remarks>
/// The catalog says which templates exist; the folders that the sources read their text from are the one place that names a location, <see cref="ConformanceBundle.BundleDirectories"/>, which are the folders that the shipped bundles
/// embed. The engine tests cannot reach the shipped provider (the engine does not reference the product that holds it), so the check that goes through that provider is made by the tests of the adapter, which hold the shipped
/// bundles to the same golden files as far as the public surface shows. The templates of every folder are listed together, so a template name that two folders hold is an error.
/// </remarks>
internal static class BundledTemplates
{
	/// <summary>Lists every template that an entry of a catalog of the bundle uses, once, in ordinal order of the name, with its text.</summary>
	/// <param name="bundle">The converted bundles.</param>
	/// <returns>The templates of all folders, so that a test can read each of them again, for example under another header.</returns>
	/// <exception cref="InvalidDataException">An entry names a template that its folder has no file for, or two folders hold a template of the same name.</exception>
	internal static IReadOnlyList<BundledTemplate> Enumerate(ConformanceBundle bundle)
	{
		ArgumentNullException.ThrowIfNull(bundle);

		SortedDictionary<string, string> templates = new(StringComparer.Ordinal);
		foreach (BundleFolder folder in bundle.Folders)
		{
			SortedSet<string> names = new(StringComparer.Ordinal);
			foreach (CatalogEntry entry in folder.Catalog.Entries)
			{
				names.UnionWith(entry.TemplateNames);
			}

			foreach (string name in names)
			{
				string text = folder.Source(name) ?? throw new InvalidDataException("The catalog of '" + folder.Directory + "' names the template '" + name + "', but the bundle has no file for it.");
				if (!templates.TryAdd(name, text))
				{
					throw new InvalidDataException("The template '" + name + "' is in more than one bundle folder.");
				}
			}
		}

		return [.. templates.Select(static pair => new BundledTemplate(pair.Key, pair.Value))];
	}
}
