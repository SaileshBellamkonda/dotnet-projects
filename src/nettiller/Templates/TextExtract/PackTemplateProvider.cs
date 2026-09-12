// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract;

/// <summary>
/// An <see cref="ITextExtractTemplateProvider"/> over a template pack: the variant of the pack in the format of TextExtract is read through its source like a template directory, for the platforms that the pack declares and that a registered device type lists only.
/// </summary>
/// <remarks>
/// <para>
/// The source of the variant holds <c>index.textextract-catalog</c> and one <c>&lt;name&gt;.textextract</c> resource per template, named as the files of a template directory are. The variant is the first one of the pack whose format is the
/// format of TextExtract, compared ignoring case. The catalog is read and parsed when the first lookup that the pack serves needs it, the templates when a lookup names them, and the results are kept (see <see cref="LazyTemplateLibrary"/>), so
/// the first-match rule of the catalog and the answers of a lookup are those of a single catalog.
/// </para>
/// <para>
/// A pack serves a catalog lookup only for a platform that it declares, compared ignoring case as the registration of the engine and the router compare platforms, and only while some registered device type lists that platform (the
/// predicate that the pack is created with, asked at every lookup that the pack would otherwise serve, so removing a driver stops the packs of its platform without a change to the pack); for any other platform the lookup is answered
/// with <see langword="null"/> before the source is touched, so a pack that nobody asks about, or that no driver reaches, costs no read and no parse. A pack that does not declare the platform is not asked whether it is listed. A template
/// that is asked for by name has no platform and is not filtered: the pack answers it when its source holds the template, found from the names of the source without opening anything, and otherwise does not know it (the result that lets
/// the next source be asked, see <see cref="TemplateResultRules.IsNotKnown"/>), again without reading the catalog.
/// </para>
/// <para>
/// A catalog that the source lacks, or that has errors, is a failure that names the pack and is not kept, as for a directory: <see cref="TemplateCatalogException"/>, which the parser reports as a failed parse.
/// </para>
/// <para>
/// The pack carries the single-template changes of the host (<see cref="PackChanges"/>), by the name of the template, in two sets: its own, for a lookup by platform and command, and those of all the packs that read its source, for a lookup by
/// name, which has no platform. A template whose content was replaced is read from the new content, and only when the source holds a template of that name (a change never introduces a name). A template that was removed is not served: a lookup
/// by platform and command whose matched row lists a name that the pack removed is answered with <see langword="null"/> without opening the template, so the next source, and then the fallback platform of the device type, is asked as if the
/// pack had no row; a row with a removed member is not served in part, because the template set of a row cannot be built from some of its templates, and the rows after it in the catalog are not tried. A template that is asked for by name and
/// was removed is not known (see <see cref="TemplateResultRules.IsNotKnown"/>). The new content of a lookup by name is read and kept apart from what the catalog serves, so a change of another pack never reaches a lookup by platform and
/// command. The changes stand behind the reachability of the platform: a pack still serves only the platforms that a registered device type lists.
/// </para>
/// </remarks>
internal sealed class PackTemplateProvider : ITextExtractTemplateProvider
{
	private const string EMPTY_CATALOG = "catalog 1";

	private readonly string _description;
	private readonly string[] _platforms;
	private readonly Func<string, bool> _isListed;
	private readonly ITemplateSource _source;
	private readonly TemplateOptions _options;
	private readonly LazyTemplateLibrary _library;
	private readonly Lazy<HashSet<string>> _names;
	private readonly Lazy<TemplateLibrary> _unknown;
	private readonly Lazy<TemplateLibrary> _updated;
	private readonly PackChanges _changes;
	private readonly PackChanges _changesByName;

	/// <summary>Initializes a new instance of the <see cref="PackTemplateProvider"/> class.</summary>
	/// <param name="pack">The pack; it must have a variant in the format of TextExtract (<see cref="CanRead"/>).</param>
	/// <param name="options">The limits and the match timeout for reading the templates.</param>
	/// <param name="isListed">Tells whether some registered device type lists a platform; it is asked at the lookups for a platform that the pack declares, and only then.</param>
	/// <param name="changes">The single-template changes of the host for this pack, which a lookup by platform and command sees, or <see langword="null"/> for none.</param>
	/// <param name="changesByName">The changes that a lookup by name sees, those of all the packs over the source of this pack, or <see langword="null"/> for the same as <paramref name="changes"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="pack"/>, <paramref name="options"/> or <paramref name="isListed"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="pack"/> has no variant in the format of TextExtract.</exception>
	internal PackTemplateProvider(TemplatePack pack, TemplateOptions options, Func<string, bool> isListed, PackChanges? changes = null, PackChanges? changesByName = null)
	{
		ArgumentNullException.ThrowIfNull(pack);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(isListed);

		TemplateVariant variant = ReadableVariant(pack) ?? throw new ArgumentException("The pack has no variant in the format of TextExtract.", nameof(pack));

		_description = $"the template pack {pack.Id}";
		_platforms = [.. pack.Platforms];
		_isListed = isListed;
		_changes = changes ?? PackChanges.None;
		_changesByName = changesByName ?? _changes;
		_source = variant.Source;
		_options = options;
		_library = new LazyTemplateLibrary(_description, ReadCatalog, ReadTemplate, options);
		_names = new Lazy<HashSet<string>>(() => new HashSet<string>(_source.Names, StringComparer.Ordinal), LazyThreadSafetyMode.PublicationOnly);
		_unknown = new Lazy<TemplateLibrary>(CreateUnknownLibrary);
		_updated = new Lazy<TemplateLibrary>(CreateUpdatedLibrary);
	}

	/// <summary>Determines whether the engine can read a pack: it has a variant in the format of TextExtract.</summary>
	/// <param name="pack">The pack, or <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when <paramref name="pack"/> has a list of platforms and a variant in the format of TextExtract, compared ignoring case; <see langword="false"/> for any other pack, a pack with a missing list, and <see langword="null"/>.</returns>
	/// <remarks>The members of a pack are not trusted here, as the registration of the engine does not trust them: a missing list is a pack that cannot be read, and the registration refuses such a pack with an exception that names the member.</remarks>
	internal static bool CanRead(TemplatePack? pack) => ReadableVariant(pack) is not null;

	/// <summary>Gets the variant of a pack that the engine reads: the first one in the format of TextExtract, compared ignoring case.</summary>
	/// <param name="pack">The pack, or <see langword="null"/>.</param>
	/// <returns>The variant; <see langword="null"/> for a pack that <see cref="CanRead"/> refuses.</returns>
	internal static TemplateVariant? ReadableVariant(TemplatePack? pack) =>
		pack?.Platforms is not null && pack.Variants is { } variants
			? variants.FirstOrDefault(static variant => variant is not null && string.Equals(variant.Format, TextExtractTemplateBuilder.FORMAT, StringComparison.OrdinalIgnoreCase))
			: null;

	/// <inheritdoc/>
	/// <exception cref="TemplateCatalogException">The pack declares the platform, and its catalog is missing from the source or has errors.</exception>
	public LibraryLookup? Find(string platform, string command)
	{
		ArgumentNullException.ThrowIfNull(platform);
		ArgumentNullException.ThrowIfNull(command);

		// The platform is checked before the library is asked for, so a pack that does not serve the platform never reads its catalog. A platform that the pack declares is served only while a registered device type lists it.
		if (!Array.Exists(_platforms, declared => string.Equals(declared, platform, StringComparison.OrdinalIgnoreCase)) || !_isListed(platform))
		{
			return null;
		}

		TemplateLibrary library = _library.Get();

		// A row that lists a removed template is not served, and the catalog is asked first so that the removed template is never opened and the lookup is not a failed one, which would stop the sources after this one from being asked.
		return _changes.HasRemovals && library.Catalog.Find(platform, command) is { } entry && _changes.RemovesAny(entry.TemplateNames)
			? null
			: library.Find(platform, command);
	}

	/// <inheritdoc/>
	/// <exception cref="TemplateCatalogException">The source holds the template, and its catalog is missing from the source or has errors.</exception>
	public TemplateParseResult GetTemplate(string name)
	{
		ArgumentNullException.ThrowIfNull(name);

		// A name that the source does not hold, and a name that the host removed, are answered without the catalog, so a pack that lacks the template costs no parse when a later source holds it.
		if (_changesByName.IsRemoved(name) || !_names.Value.Contains(name + TemplateFileNames.TEMPLATE_EXTENSION))
		{
			return _unknown.Value.GetTemplate(name);
		}

		// The catalog is asked for first, so a pack without a usable catalog fails for a replaced template as it does for any other.
		TemplateLibrary library = _library.Get();
		return _changesByName.TryGetContent(name, out _) ? _updated.Value.GetTemplate(name) : library.GetTemplate(name);
	}

	private string ReadCatalog() =>
		ReadText(TemplateFileNames.CATALOG) ?? throw new TemplateCatalogException($"The template catalog of {_description} is missing.");

	// The content that the host put in the place of a template of this pack is read instead of the file, for a name that the source holds only.
	private string? ReadTemplate(string name) =>
		_changes.TryGetContent(name, out string? content) && _names.Value.Contains(name + TemplateFileNames.TEMPLATE_EXTENSION)
			? content
			: ReadText(name + TemplateFileNames.TEMPLATE_EXTENSION);

	private string? ReadText(string resourceName)
	{
		if (!_names.Value.Contains(resourceName))
		{
			return null;
		}

		using Stream stream = _source.Open(resourceName);
		using StreamReader reader = new(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
		return reader.ReadToEnd();
	}

	// The library over an empty catalog gives the result of a name that is not known, the one the engine gives, without a read of the pack.
	private TemplateLibrary CreateUnknownLibrary() => new(TemplateCatalog.Parse(EMPTY_CATALOG).Catalog!, static _ => null, _options);

	// The replaced templates that a lookup by name asks for. A library keeps what it read by the name, so the new contents have a library of their own: through the library of the catalog, a change that only the lookup by name sees would
	// stay behind for the lookup by platform and command.
	private TemplateLibrary CreateUpdatedLibrary() =>
		new(TemplateCatalog.Parse(EMPTY_CATALOG).Catalog!, name => _changesByName.TryGetContent(name, out string? content) ? content : null, _options);
}
