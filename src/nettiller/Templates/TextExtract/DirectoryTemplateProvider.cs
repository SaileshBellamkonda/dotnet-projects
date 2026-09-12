// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract;

/// <summary>
/// An <see cref="ITextExtractTemplateProvider"/> over a directory of template files.
/// </summary>
/// <remarks>
/// <para>
/// The directory holds <c>index.textextract-catalog</c> and one <c>&lt;name&gt;.textextract</c> file per template, all UTF-8. The first lookup reads and parses the catalog and reads the text of every template that an entry names, so the provider
/// serves the collection as it was then, and a file that changes afterwards does not reach it. A template is parsed when a lookup first names it, and the result is cached. A file that no entry names is read when it is first asked for by name,
/// and a named file that could not be read is read again by the lookup that names it. A name outside the template-name syntax of the catalog is answered by the engine without touching the file system, so a name can never reach outside the
/// directory.
/// </para>
/// <para>
/// A changed directory is picked up by <see cref="Reload"/>, which the host calls; the provider watches no file and has no timer.
/// </para>
/// <para>
/// A catalog that is missing surfaces as a <see cref="FileNotFoundException"/>, one that cannot be read as a <see cref="IOException"/> or an <see cref="UnauthorizedAccessException"/>, and a catalog with errors as an <see cref="InvalidOperationException"/> that lists the diagnostic codes and
/// positions, both from the first lookup; neither is cached, so the next lookup reads the file again. The parser reports such a failure as a failed parse.
/// </para>
/// </remarks>
public sealed class DirectoryTemplateProvider : ITextExtractTemplateProvider
{
	private readonly string _directory;
	private readonly TemplateOptions _options;
	private readonly LazyTemplateLibrary _library;

	/// <summary>Initializes a new instance of the <see cref="DirectoryTemplateProvider"/> class.</summary>
	/// <param name="directory">The directory that holds the catalog and the templates.</param>
	/// <param name="options">The limits and the match timeout for reading the templates; <see langword="null"/> means <see cref="TemplateOptions.Default"/>.</param>
	/// <exception cref="ArgumentException"><paramref name="directory"/> is <see langword="null"/>, empty or white space.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="options"/> holds a limit that is not positive or a timeout outside the range of the engine; the exception names the property.</exception>
	/// <exception cref="DirectoryNotFoundException">The directory does not exist.</exception>
	public DirectoryTemplateProvider(string directory, TemplateOptions? options = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(directory);

		TemplateOptions effective = options ?? TemplateOptions.Default;
		TemplateOptionsGuard.ThrowIfInvalid(effective);

		string fullPath = Path.GetFullPath(directory);
		if (!Directory.Exists(fullPath))
		{
			throw new DirectoryNotFoundException($"The template directory '{fullPath}' does not exist.");
		}

		_directory = fullPath;
		_options = effective;
		_library = new LazyTemplateLibrary("the template directory", ReadCatalog, ReadTemplate, effective, captureTemplates: true);
	}

	/// <summary>Gets the options that the provider reads the templates with.</summary>
	/// <value>The options of the constructor, or <see cref="TemplateOptions.Default"/>.</value>
	internal TemplateOptions Options => _options;

	/// <inheritdoc/>
	/// <exception cref="IOException">The catalog file is missing or cannot be read.</exception>
	/// <exception cref="UnauthorizedAccessException">The catalog file cannot be opened.</exception>
	/// <exception cref="InvalidOperationException">The catalog has errors.</exception>
	public LibraryLookup? Find(string platform, string command)
	{
		ArgumentNullException.ThrowIfNull(platform);
		ArgumentNullException.ThrowIfNull(command);

		return _library.Get().Find(platform, command);
	}

	/// <inheritdoc/>
	/// <exception cref="IOException">The catalog file is missing or cannot be read.</exception>
	/// <exception cref="UnauthorizedAccessException">The catalog file cannot be opened.</exception>
	/// <exception cref="InvalidOperationException">The catalog has errors.</exception>
	public TemplateParseResult GetTemplate(string name)
	{
		ArgumentNullException.ThrowIfNull(name);

		return _library.Get().GetTemplate(name);
	}

	/// <summary>Reads the directory again, validates it, and serves what was read from then on.</summary>
	/// <exception cref="InvalidOperationException">
	/// The directory or its catalog is missing or cannot be read, a template that an entry names is missing or cannot be read, or the catalog, such a template or the set of an entry has errors. The message names the files, the diagnostic codes
	/// and the positions, and holds no text of a template. What the provider held before stays.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The catalog and every template that it names are read and parsed first, with the options of the provider, and only then does the new collection take the place of the old one, in one step. A lookup that runs at the same time gets one of
	/// the two, never a mix of them. A call that is made while another one reads waits for it. A file that no entry names is not checked; it is read again when it is next asked for by name.
	/// </para>
	/// <para>
	/// The directory is not locked while it is read, so a collection that is changed during the call can be read partly old and partly new: change the files first, and reload afterwards. The method takes no cancellation token: its work is
	/// bounded by the limits of the catalog and of the template options.
	/// </para>
	/// </remarks>
	public void Reload() => _library.Reload(() => TemplateStartupValidation.Load(ReadCatalog, ReadTemplate, _options));

	private string ReadCatalog() => File.ReadAllText(Path.Combine(_directory, TemplateFileNames.CATALOG), Encoding.UTF8);

	private string? ReadTemplate(string name)
	{
		// The library calls the source only with a name of letters, digits, '_', '-' and '.', which cannot hold a path separator.
		string path = Path.Combine(_directory, name + TemplateFileNames.TEMPLATE_EXTENSION);
		return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : null;
	}
}
