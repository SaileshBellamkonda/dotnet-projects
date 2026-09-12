// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Options;

namespace GoldBull.NetTiller.Templates.TextExtract;

/// <summary>
/// The validation of a template directory: what <see cref="DirectoryTemplateProvider.Reload"/> reads and checks, and the check that a host runs at its start when <see cref="TextExtractTemplateOptions.ValidateOnStart"/> asks for it.
/// </summary>
/// <remarks>
/// <para>
/// <b>What is checked.</b> The catalog, then every template that an entry names, once each and in the order of the catalog, read with the options of the provider, and the set that the templates of an entry of several form. Warnings and
/// infos are no problem, and a file that no entry names is not read.
/// </para>
/// <para>
/// <b>The message.</b> Fixed wording, the file names of the directory, diagnostic codes with their names, and positions; never a path and never text of a template or of the catalog. Five problems are listed and the rest are counted.
/// </para>
/// <para>
/// <b>At the start of the host.</b> The check is the validation of an options type that has no member and is validated on start (<c>ValidateOnStart</c>), which a Generic Host runs before it starts its services. The validator reads what the latest
/// call of <c>UseTextExtractTemplates</c> asked for, so a later call that does not ask for the check, or names no directory, switches it off. It reloads the directory provider of the container, so what was checked is what is served. A container
/// that is built and used without being started as a host checks nothing.
/// </para>
/// </remarks>
/// <param name="registry">The registry that says what the latest call of <c>UseTextExtractTemplates</c> asked for.</param>
/// <param name="cache">The providers of the container, whose directory provider is checked.</param>
internal sealed class TemplateStartupValidation(TemplateProviderRegistry registry, TemplateSourceCache cache) : IValidateOptions<TemplateStartupValidation.Check>
{
	private const string DIRECTORY_MISSING = "The template directory does not exist.";

	private const string CATALOG_MISSING = $"The template catalog of the template directory is missing: {TemplateFileNames.CATALOG}.";

	private const string CATALOG_UNREADABLE = $"The template catalog of the template directory cannot be read: {TemplateFileNames.CATALOG}.";

	private const string CATALOG_ERRORS = "The template catalog of the template directory has errors: ";

	private const string TEMPLATE_ERRORS = "The templates of the template directory have errors: ";

	private const string CANNOT_BE_READ = "cannot be read";

	private const int MAX_LISTED = 5;

	/// <summary>Registers the check of the start of the host; a second registration adds nothing.</summary>
	/// <param name="services">The service collection that holds the registry and the source cache.</param>
	internal static void Register(IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<Check>, TemplateStartupValidation>(
			static provider => new TemplateStartupValidation(provider.GetRequiredService<TemplateProviderRegistry>(), provider.GetRequiredService<TemplateSourceCache>())));
		_ = services.AddOptions<Check>().ValidateOnStart();
	}

	/// <summary>Reads the catalog and every template that it names, and checks them.</summary>
	/// <param name="readCatalog">Reads the text of the catalog; it throws when the catalog cannot be read.</param>
	/// <param name="readTemplate">Reads the text of a template by name, or returns <see langword="null"/> for a name it does not have.</param>
	/// <param name="options">The options for reading the templates.</param>
	/// <returns>A library that has read and parsed every template that the catalog names; it asks <paramref name="readTemplate"/> only for other names.</returns>
	/// <exception cref="TemplateCatalogException">The catalog or a template that it names is missing, cannot be read or has errors, or the templates of an entry do not form a set.</exception>
	internal static TemplateLibrary Load(Func<string> readCatalog, Func<string, string?> readTemplate, TemplateOptions options)
	{
		ArgumentNullException.ThrowIfNull(readCatalog);
		ArgumentNullException.ThrowIfNull(readTemplate);
		ArgumentNullException.ThrowIfNull(options);

		TemplateCatalog catalog = ParseCatalog(ReadCatalog(readCatalog));

		// A library keeps what it reads by name, so after the check it holds every template that the catalog names and reads none of them again.
		TemplateLibrary library = new(catalog, readTemplate, options);
		List<string> problems = CheckTemplates(library, catalog);
		return problems.Count == 0 ? library : throw new TemplateCatalogException($"{TEMPLATE_ERRORS}{Join(problems)}.");
	}

	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, Check options)
	{
		if (registry.Startup is not { } target)
		{
			return ValidateOptionsResult.Success;
		}

		try
		{
			cache.DirectoryProvider(target.DirectoryPath, target.TemplateOptions).Reload();
			return ValidateOptionsResult.Success;
		}
		catch (DirectoryNotFoundException)
		{
			// The message of this exception holds the path of the directory.
			return ValidateOptionsResult.Fail(DIRECTORY_MISSING);
		}
		catch (TemplateCatalogException exception)
		{
			return ValidateOptionsResult.Fail(exception.Message);
		}
	}

	private static string ReadCatalog(Func<string> readCatalog)
	{
		try
		{
			return readCatalog();
		}
		catch (FileNotFoundException exception)
		{
			throw new TemplateCatalogException(CATALOG_MISSING, exception);
		}
		catch (DirectoryNotFoundException exception)
		{
			throw new TemplateCatalogException(DIRECTORY_MISSING, exception);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			throw new TemplateCatalogException(CATALOG_UNREADABLE, exception);
		}
	}

	private static TemplateCatalog ParseCatalog(string text)
	{
		CatalogParseResult parsed = TemplateCatalog.Parse(text);
		return parsed.Catalog
			?? throw new TemplateCatalogException($"{CATALOG_ERRORS}{Join([.. Errors(parsed.Diagnostics).Select(static diagnostic => Describe(diagnostic, TemplateFileNames.CATALOG))])}.");
	}

	private static List<string> CheckTemplates(TemplateLibrary library, TemplateCatalog catalog)
	{
		List<string> problems = [];
		Dictionary<string, TextExtractTemplate?> read = new(StringComparer.Ordinal);
		foreach (CatalogEntry entry in catalog.Entries)
		{
			foreach (string name in entry.TemplateNames)
			{
				if (!read.ContainsKey(name))
				{
					read.Add(name, CheckTemplate(library, name, problems));
				}
			}

			if (entry.TemplateNames.Count > 1)
			{
				CheckSet(entry, read, problems);
			}
		}

		return problems;
	}

	private static TextExtractTemplate? CheckTemplate(TemplateLibrary library, string name, List<string> problems)
	{
		string file = name + TemplateFileNames.TEMPLATE_EXTENSION;
		try
		{
			TemplateParseResult result = library.GetTemplate(name);
			problems.AddRange(Errors(result.Diagnostics).Select(diagnostic => Describe(diagnostic, file)));
			return result.Template;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			problems.Add($"{file}: {CANNOT_BE_READ}");
			return null;
		}
	}

	// The set is checked as a lookup of the entry builds it. A member that was not read has a problem of its own, which is listed already; two entries of the same templates give the problem once.
	private static void CheckSet(CatalogEntry entry, Dictionary<string, TextExtractTemplate?> read, List<string> problems)
	{
		TextExtractTemplate[] members = [.. entry.TemplateNames.Select(name => read[name]).OfType<TextExtractTemplate>()];
		if (members.Length != entry.TemplateNames.Count)
		{
			return;
		}

		TemplateSetResult set = TemplateSet.Create(string.Join(':', entry.TemplateNames), members, entry.TemplateNames);
		foreach (string problem in Errors(set.Diagnostics).Select(static diagnostic => Describe(diagnostic, diagnostic.Source + TemplateFileNames.TEMPLATE_EXTENSION)))
		{
			if (!problems.Contains(problem))
			{
				problems.Add(problem);
			}
		}
	}

	private static IEnumerable<Diagnostic> Errors(IReadOnlyList<Diagnostic> diagnostics) => diagnostics.Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);

	private static string Describe(Diagnostic diagnostic, string file) => DiagnosticSummary.Describe([diagnostic with { Source = file }]);

	private static string Join(List<string> problems)
	{
		string listed = string.Join("; ", problems.Take(MAX_LISTED));
		return problems.Count > MAX_LISTED ? string.Create(CultureInfo.InvariantCulture, $"{listed}; and {problems.Count - MAX_LISTED} more") : listed;
	}

	/// <summary>What the start of the host checks.</summary>
	/// <param name="DirectoryPath">The template directory.</param>
	/// <param name="TemplateOptions">The options for reading the templates.</param>
	internal sealed record Target(string DirectoryPath, TemplateOptions TemplateOptions);

	/// <summary>The options type that carries the check of the start of the host: it has no member, and the check is its validation.</summary>
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the options factory when the host validates its options on start.")]
	internal sealed class Check
	{
	}
}
