// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Model;
using GoldBull.TextExtract.Reading;

namespace GoldBull.TextExtract;

/// <summary>
/// A catalog plus a source of template text: it finds the template set for a platform and a command, reading the
/// templates lazily and caching the results.
/// </summary>
/// <remarks>
/// <para>
/// The template source maps a template name (no extension) to its text, or to <see langword="null"/>. A name outside the
/// template-name syntax of the catalog (a letter, a digit or an underscore, then those and hyphens and full stops, at
/// most 128 characters) is answered with TX2014 and the source is never called with it, so a source that maps names to
/// files is never handed a path separator, a colon or a name made of dots.
/// </para>
/// <para>
/// Templates are read on first use. The result of reading a name, the template or its diagnostics, is cached by name,
/// failures and missing templates included; the template sets are cached per catalog entry. There is no eviction: create
/// one library per trusted source, and a new one to refresh. A name outside the syntax is not cached.
/// </para>
/// <para>
/// A template the source answered with <see langword="null"/> therefore stays missing for the life of the library, also when
/// the source has it later; a source that cannot answer for a passing reason should throw instead, which caches nothing. The
/// cache grows by one result per distinct valid name asked for, missing ones included, and has no bound: do not hand
/// <see cref="GetTemplate"/> names that an untrusted caller can choose.
/// </para>
/// <para>
/// All members are safe for concurrent use. The source is called while the library holds no lock, so it may call back into
/// the library, even for the same name. Two threads that ask for the same uncached name at the same moment may both call
/// the source; the first result published is the one kept, and every caller returns that one. In a sequence of calls the
/// source is called at most once per name, unless it threw: an exception thrown by the source propagates to the caller and
/// caches nothing, so the next call asks the source again.
/// </para>
/// </remarks>
/// <seealso cref="TemplateCatalog"/>
/// <seealso cref="LibraryLookup"/>
public sealed class TemplateLibrary
{
	private readonly TemplateCatalog _catalog;
	private readonly Func<string, string?> _templateSource;
	private readonly TemplateOptions _options;
	private readonly ConcurrentDictionary<string, LoadedTemplate> _templates = new(StringComparer.Ordinal);
	private readonly ConcurrentDictionary<int, LibraryLookup> _lookups = new();

	/// <summary>
	/// Initializes a library.
	/// </summary>
	/// <param name="catalog">The catalog that selects the templates for a platform and a command.</param>
	/// <param name="templateSource">A function that returns the text of the template with a name, or <see langword="null"/> when there is none.</param>
	/// <param name="options">
	/// The limits, the match timeout and the admission options (<see cref="TemplateOptions.RequireScreens"/> and
	/// <see cref="TemplateOptions.RejectBacktrackingRisk"/>) for reading the templates;
	/// <see langword="null"/> means <see cref="TemplateOptions.Default"/>.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// Thrown when <paramref name="catalog"/> or <paramref name="templateSource"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// Thrown, naming the property, when a limit of <paramref name="options"/> is zero or negative or its match timeout is
	/// outside the valid range.
	/// </exception>
	public TemplateLibrary(TemplateCatalog catalog, Func<string, string?> templateSource, TemplateOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(catalog);
		ArgumentNullException.ThrowIfNull(templateSource);

		TemplateOptions effective = options ?? TemplateOptions.Default;
		effective.Validate();

		_catalog = catalog;
		_templateSource = templateSource;
		_options = effective;
	}

	/// <summary>
	/// Gets the catalog of the library.
	/// </summary>
	/// <value>The catalog given to the constructor.</value>
	public TemplateCatalog Catalog => _catalog;

	/// <summary>
	/// Finds the template set for a platform and a command.
	/// </summary>
	/// <param name="platform">The platform string; the whole string must match the platform pattern of the entry.</param>
	/// <param name="command">The command string; the command pattern of the entry must match from its start.</param>
	/// <returns>
	/// <see langword="null"/> when no entry of the catalog matches; otherwise a lookup that holds the entry and, when all its
	/// templates parsed and the set was valid, the template set.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// Thrown when <paramref name="platform"/> or <paramref name="command"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="RegexMatchTimeoutException">
	/// Thrown when matching an entry exceeds the match timeout of the catalog; nothing is cached.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The templates of the entry are loaded in the order written; a name the source lacks is TX2014 and a template with
	/// errors is TX2015 followed by its own diagnostics, but loading goes on with the remaining names. A lookup with
	/// errors still returns a <see cref="LibraryLookup"/> with <see cref="LibraryLookup.Succeeded"/> false. The set is named
	/// by the template names of the entry joined with a colon. An exception thrown by the template source propagates and
	/// caches nothing. The method takes no cancellation token: its work is bounded by the limits of the catalog and of the
	/// template options.
	/// </para>
	/// </remarks>
	public LibraryLookup? Find(string platform, string command)
	{
		ArgumentNullException.ThrowIfNull(platform);
		ArgumentNullException.ThrowIfNull(command);

		CatalogEntry? entry = _catalog.Find(platform, command);
		if (entry is null)
		{
			return null;
		}

		// Built only when the entry is not cached; of two threads that both build it, the first result published wins.
		return _lookups.GetOrAdd(entry.Position, static (_, state) => state.Library.BuildLookup(state.Entry), (Library: this, Entry: entry));
	}

	/// <summary>
	/// Reads one template by name.
	/// </summary>
	/// <param name="name">The template name, as the catalog and the template source know it.</param>
	/// <returns>
	/// The cached or freshly read result: the template and its diagnostics, each with the name as source. For a name the
	/// source lacks, or a name outside the template-name syntax (the empty name included), a failed result whose only
	/// diagnostic is TX2014 at 0:0.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="name"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// A template that does not parse gives its own diagnostics and no TX2015, which belongs to a lookup. An exception
	/// thrown by the template source propagates and caches nothing. An empty name is not an exception: it is outside the
	/// syntax.
	/// </para>
	/// </remarks>
	public TemplateParseResult GetTemplate(string name)
	{
		ArgumentNullException.ThrowIfNull(name);

		if (!NameRules.IsValidTemplateName(name))
		{
			return CreateMissing(name).Result;
		}

		return GetOrLoad(name).Result;
	}

	private static LoadedTemplate CreateMissing(string name) =>
		new(new TemplateParseResult(null, Array.AsReadOnly([DiagnosticFactory.UnknownTemplate(0, name)])), true);

	private LoadedTemplate GetOrLoad(string name)
	{
		if (_templates.TryGetValue(name, out LoadedTemplate? cached))
		{
			return cached;
		}

		// The source is called without a lock, so it may call back into the library; the first result published wins.
		string? text = _templateSource(name);
		LoadedTemplate loaded;
		if (text is null)
		{
			loaded = CreateMissing(name);
		}
		else
		{
			TemplateParseResult parsed = TextExtractTemplate.Parse(text, _options);
			loaded = new LoadedTemplate(
				new TemplateParseResult(parsed.Template, DiagnosticSources.Stamp(parsed.Diagnostics, name)),
				false);
		}

		return _templates.GetOrAdd(name, loaded);
	}

	private LibraryLookup BuildLookup(CatalogEntry entry)
	{
		List<Diagnostic> diagnostics = [];
		List<TextExtractTemplate> templates = [];
		bool allParsed = true;
		foreach (string name in entry.TemplateNames)
		{
			LoadedTemplate loaded = GetOrLoad(name);
			if (loaded.IsMissing)
			{
				diagnostics.Add(DiagnosticFactory.UnknownTemplate(entry.Line, name));
				allParsed = false;
			}
			else if (!loaded.Result.Succeeded)
			{
				diagnostics.Add(DiagnosticFactory.TemplateFailed(entry.Line, name));
				diagnostics.AddRange(loaded.Result.Diagnostics);
				allParsed = false;
			}
			else
			{
				diagnostics.AddRange(loaded.Result.Diagnostics);
				templates.Add(loaded.Result.Template);
			}
		}

		if (!allParsed)
		{
			return new LibraryLookup(entry, null, Array.AsReadOnly(diagnostics.ToArray()));
		}

		TemplateSetResult setResult = TemplateSet.Create(string.Join(':', entry.TemplateNames), templates, entry.TemplateNames);
		diagnostics.AddRange(setResult.Diagnostics);
		return new LibraryLookup(entry, setResult.Set, Array.AsReadOnly(diagnostics.ToArray()));
	}
}
