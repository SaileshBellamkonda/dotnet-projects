// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract;

/// <summary>
/// An <see cref="ITextExtractTemplateProvider"/> over an engine <see cref="TemplateLibrary"/>.
/// </summary>
/// <remarks>
/// <para>
/// This is how a consumer supplies its own templates without a directory: parse a catalog with <see cref="TemplateCatalog.Parse"/>, give the library a function that maps a template name to its text
/// (from memory, a database or a resource), and wrap the library. The library reads templates lazily and caches them, and is safe for concurrent use, so one provider serves every session.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// TemplateCatalog catalog = TemplateCatalog.Parse(catalogText).Catalog!;
/// TemplateLibrary library = new(catalog, name => templates.GetValueOrDefault(name));
/// services.AddNetTiller("NetTiller")
///     .UseTextExtractTemplates(static _ => { }, options => options.Providers.Add(new LibraryTemplateProvider(library)));
/// </code>
/// </example>
public sealed class LibraryTemplateProvider : ITextExtractTemplateProvider
{
	private readonly TemplateLibrary _library;

	/// <summary>Initializes a new instance of the <see cref="LibraryTemplateProvider"/> class.</summary>
	/// <param name="library">The library that answers the lookups.</param>
	/// <exception cref="ArgumentNullException"><paramref name="library"/> is <see langword="null"/>.</exception>
	public LibraryTemplateProvider(TemplateLibrary library)
	{
		ArgumentNullException.ThrowIfNull(library);

		_library = library;
	}

	/// <inheritdoc/>
	public LibraryLookup? Find(string platform, string command)
	{
		ArgumentNullException.ThrowIfNull(platform);
		ArgumentNullException.ThrowIfNull(command);

		return _library.Find(platform, command);
	}

	/// <inheritdoc/>
	public TemplateParseResult GetTemplate(string name)
	{
		ArgumentNullException.ThrowIfNull(name);

		return _library.GetTemplate(name);
	}
}
