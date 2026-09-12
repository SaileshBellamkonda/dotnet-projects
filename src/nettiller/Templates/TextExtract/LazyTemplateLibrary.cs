// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract;

/// <summary>
/// Builds an engine <see cref="TemplateLibrary"/> on first use, once, and keeps it until <see cref="Reload"/> puts another one in its place.
/// </summary>
/// <remarks>
/// <para>
/// The catalog is read and parsed under a lock, so racing callers build one library. A failure (a catalog that cannot be read or has errors) is thrown to the caller and not kept, so the next call
/// tries again; only a library that was built is cached.
/// </para>
/// <para>
/// A caller takes one library from <see cref="Get"/> and works with it, so a reload never changes what a caller already holds. A source that can change under the library captures the text of the templates that the catalog names when the
/// library is built, so that the library that is held stays as it was whatever happens to the source.
/// </para>
/// </remarks>
internal sealed class LazyTemplateLibrary
{
	private readonly Lock _gate = new();
	private readonly Lock _reloadGate = new();
	private readonly bool _captureTemplates;
	private readonly string _description;
	private readonly Func<string> _readCatalog;
	private readonly Func<string, string?> _readTemplate;
	private readonly TemplateOptions _options;
	private volatile TemplateLibrary? _library;

	/// <summary>Initializes a new instance of the <see cref="LazyTemplateLibrary"/> class.</summary>
	/// <param name="description">A description of the template source for the message of a catalog failure; it must not hold a path or any other detail that should stay out of an error text.</param>
	/// <param name="readCatalog">Reads the text of the catalog; it throws when the catalog cannot be read.</param>
	/// <param name="readTemplate">Reads the text of a template by name, or returns <see langword="null"/> for a name it does not have.</param>
	/// <param name="options">The options for reading the templates.</param>
	/// <param name="captureTemplates">
	/// <see langword="true"/> to read the text of every template that the catalog names when the library is built, for a source that can change while the library is held; <see langword="false"/> to read a template when it is first asked for.
	/// </param>
	internal LazyTemplateLibrary(string description, Func<string> readCatalog, Func<string, string?> readTemplate, TemplateOptions options, bool captureTemplates = false)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(description);
		ArgumentNullException.ThrowIfNull(readCatalog);
		ArgumentNullException.ThrowIfNull(readTemplate);
		ArgumentNullException.ThrowIfNull(options);

		_description = description;
		_readCatalog = readCatalog;
		_readTemplate = readTemplate;
		_options = options;
		_captureTemplates = captureTemplates;
	}

	/// <summary>Gets the library, building it on the first call.</summary>
	/// <returns>The library.</returns>
	/// <exception cref="TemplateCatalogException">The catalog has errors; the message lists the diagnostic codes and positions.</exception>
	internal TemplateLibrary Get()
	{
		TemplateLibrary? library = _library;
		if (library is not null)
		{
			return library;
		}

		lock (_gate)
		{
			TemplateLibrary? existing = _library;
			if (existing is not null)
			{
				return existing;
			}

			TemplateLibrary created = Create();
			_library = created;
			return created;
		}
	}

	/// <summary>Builds a library with <paramref name="load"/> and puts it in the place of the one that is held.</summary>
	/// <param name="load">Builds the library; when it throws, nothing changes.</param>
	/// <remarks>
	/// <para>
	/// Calls run one after the other, so an earlier one that is slower never replaces the library of a later one. <see cref="Get"/> is not blocked while <paramref name="load"/> runs once a library is held. A library that a first call of
	/// <see cref="Get"/> is building at the same time is replaced.
	/// </para>
	/// </remarks>
	internal void Reload(Func<TemplateLibrary> load)
	{
		ArgumentNullException.ThrowIfNull(load);

		lock (_reloadGate)
		{
			TemplateLibrary loaded = load();
			lock (_gate)
			{
				_library = loaded;
			}
		}
	}

	private TemplateLibrary Create()
	{
		CatalogParseResult parsed = TemplateCatalog.Parse(_readCatalog());
		if (parsed.Catalog is not { } catalog)
		{
			throw new TemplateCatalogException($"The template catalog of {_description} has errors: {DiagnosticSummary.Describe(parsed.Diagnostics)}.");
		}

		return new TemplateLibrary(catalog, _captureTemplates ? Capture(catalog) : _readTemplate, _options);
	}

	// A name that cannot be read now is not captured: the lookup that names it asks the source again, fails as it did before and can succeed later. Any other name is read from the source when it is asked for.
	private Func<string, string?> Capture(TemplateCatalog catalog)
	{
		Dictionary<string, string?> texts = new(StringComparer.Ordinal);
		foreach (string name in catalog.Entries.SelectMany(static entry => entry.TemplateNames).Distinct(StringComparer.Ordinal))
		{
			try
			{
				texts.Add(name, _readTemplate(name));
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				// Left to the lookup that names it.
			}
		}

		return name => texts.TryGetValue(name, out string? text) ? text : _readTemplate(name);
	}
}
