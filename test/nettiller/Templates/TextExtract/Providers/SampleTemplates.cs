// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Providers;

/// <summary>
/// The catalogs, templates and device output that the provider, registration and extension tests share, and the builders that turn them into engine libraries and providers.
/// </summary>
internal static class SampleTemplates
{
	/// <summary>The platform of the sample consumer collection.</summary>
	internal const string WIDGET_PLATFORM = "acme_os";

	/// <summary>The command of the sample consumer collection.</summary>
	internal const string WIDGET_COMMAND = "show widgets";

	/// <summary>The name of the sample consumer template.</summary>
	internal const string WIDGET_TEMPLATE_NAME = "acme_show_widgets";

	/// <summary>A catalog with one entry for the sample consumer template.</summary>
	internal const string WIDGET_CATALOG = """
		catalog 1
		entry `acme_os` `show widgets` uses acme_show_widgets
		""";

	/// <summary>A template with two scalar fields and one list field; every record is emitted explicitly.</summary>
	internal const string WIDGET_TEMPLATE = """
		textextract 1

		field NAME `\S+`
		field SIZE `\d+`
		field TAGS `\S+` collect

		at-end discard

		state Start
			match `Widget\s+{{NAME}}\s+{{SIZE}}\s*$`
			match `\s+tag\s+{{TAGS}}\s*$`
			match `---` then emit
		""";

	/// <summary>Device output for <see cref="WIDGET_TEMPLATE"/>: two records, the first with two tags and the second with one.</summary>
	internal const string WIDGET_OUTPUT = """
		Widget alpha 3
			tag red
			tag blue
		---
		Widget beta 7
			tag green
		---
		""";

	/// <summary>A template that cannot be read: it declares a field and no state.</summary>
	internal const string BROKEN_TEMPLATE = """
		textextract 1

		field NAME `\S+`
		""";

	/// <summary>A catalog that cannot be read: its first directive is not the header.</summary>
	internal const string BROKEN_CATALOG = """
		entry `acme_os` `show widgets` uses acme_show_widgets
		""";

	/// <summary>A catalog that parses and holds no entry.</summary>
	internal const string EMPTY_CATALOG = "catalog 1";

	/// <summary>The platform of the templates of the Arista package, which the tests add to a host with the verbs of that package.</summary>
	internal const string ARISTA_PLATFORM = "arista_eos";

	/// <summary>A command that the templates of the Arista package map to <see cref="ARISTA_VERSION_TEMPLATE"/>.</summary>
	internal const string ARISTA_VERSION_COMMAND = "show version";

	/// <summary>The name of the template of the Arista package for <see cref="ARISTA_VERSION_COMMAND"/>.</summary>
	internal const string ARISTA_VERSION_TEMPLATE = "arista_eos_show_version";

	/// <summary>A command that the templates of the Arista package map to <see cref="ARISTA_HOSTNAME_TEMPLATE"/>.</summary>
	internal const string ARISTA_HOSTNAME_COMMAND = "show hostname";

	/// <summary>The name of the template of the Arista package for <see cref="ARISTA_HOSTNAME_COMMAND"/>.</summary>
	internal const string ARISTA_HOSTNAME_TEMPLATE = "arista_eos_show_hostname";

	/// <summary>The output of <see cref="ARISTA_HOSTNAME_COMMAND"/>: the template of the Arista package reads it into one record with the host name and the fully qualified name.</summary>
	internal const string ARISTA_HOSTNAME_OUTPUT = "Hostname: spine1\nFQDN:     spine1.company.com\n";

	/// <summary>A command that the templates of the Arista package map to <see cref="ARISTA_ROUTE_TEMPLATE"/>.</summary>
	internal const string ARISTA_ROUTE_COMMAND = "show ip route";

	/// <summary>The name of the template of the Arista package for <see cref="ARISTA_ROUTE_COMMAND"/>.</summary>
	internal const string ARISTA_ROUTE_TEMPLATE = "arista_eos_show_ip_route";

	/// <summary>The platform of the templates of the Cisco package that the tests add to a host with the verbs of that package.</summary>
	internal const string CISCO_PLATFORM = "cisco_ios";

	/// <summary>A command that the templates of the Cisco package map to <see cref="CISCO_VERSION_TEMPLATE"/>.</summary>
	internal const string CISCO_VERSION_COMMAND = "show version";

	/// <summary>The name of the template of the Cisco package for <see cref="CISCO_VERSION_COMMAND"/>.</summary>
	internal const string CISCO_VERSION_TEMPLATE = "cisco_ios_show_version";

	/// <summary>A command that the templates of the Cisco package map to <see cref="CISCO_MODULE_TEMPLATE"/>.</summary>
	internal const string CISCO_MODULE_COMMAND = "show module";

	/// <summary>The name of the template of the Cisco package for <see cref="CISCO_MODULE_COMMAND"/>.</summary>
	internal const string CISCO_MODULE_TEMPLATE = "cisco_ios_show_module";

	/// <summary>A command that the templates of the Cisco package map to <see cref="CISCO_POWER_TEMPLATE"/>.</summary>
	internal const string CISCO_POWER_COMMAND = "show power status";

	/// <summary>The name of the template of the Cisco package for <see cref="CISCO_POWER_COMMAND"/>.</summary>
	internal const string CISCO_POWER_TEMPLATE = "cisco_ios_show_power_status";

	/// <summary>Reads the device output of <see cref="ARISTA_ROUTE_COMMAND"/> from a curated fixture; the template of the Arista package reads it into one record (the route to 74.119.147.148 with two next hops).</summary>
	/// <returns>The device output.</returns>
	internal static string RouteOutput() => CuratedOutput(ARISTA_PLATFORM, "show_ip_route", "arista_eos_show_ip_route2");

	/// <summary>Reads the device output of <see cref="CISCO_MODULE_COMMAND"/> from a curated fixture; the template of the Cisco package reads it into two records (modules 1 and 2).</summary>
	/// <returns>The device output.</returns>
	internal static string ModuleOutput() => CuratedOutput(CISCO_PLATFORM, "show_module", "cisco_ios_show_module5");

	/// <summary>Reads the device output of <see cref="CISCO_POWER_COMMAND"/> from a curated fixture; the template of the Cisco package reads it into two records (supplies PS1 and PS2).</summary>
	/// <returns>The device output.</returns>
	internal static string PowerOutput() => CuratedOutput(CISCO_PLATFORM, "show_power_status", "cisco_ios_show_power_status2");

	/// <summary>Replaces the line ends of a text with line feeds, so that the carriage returns of the source file never reach the engine.</summary>
	/// <param name="text">The text.</param>
	/// <returns>The text with line feeds.</returns>
	internal static string Lf(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		return text.ReplaceLineEndings("\n");
	}

	/// <summary>Builds a catalog text from entries that each name one template.</summary>
	/// <param name="entries">The platform pattern, the command pattern and the template name of each entry, in order.</param>
	/// <returns>The catalog text.</returns>
	internal static string Catalog(params (string Platform, string Command, string Template)[] entries)
	{
		ArgumentNullException.ThrowIfNull(entries);

		StringBuilder builder = new();
		_ = builder.Append("catalog 1\n");
		foreach ((string platform, string command, string template) in entries)
		{
			_ = builder.Append("entry `").Append(platform).Append("` `").Append(command).Append("` uses ").Append(template).Append('\n');
		}

		return builder.ToString();
	}

	/// <summary>Builds a template with one field whose name identifies the source of the template, so that the result of a parse says which template was used.</summary>
	/// <param name="fieldName">The name of the only field.</param>
	/// <returns>The template text.</returns>
	internal static string Identified(string fieldName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(fieldName);

		return "textextract 1\n\nfield " + fieldName + " `\\S+`\n\nstate Start\n\tmatch `{{" + fieldName + "}}` then emit\n";
	}

	/// <summary>Builds an engine library over a catalog text and the text of its templates.</summary>
	/// <param name="catalog">The catalog text.</param>
	/// <param name="templates">The template texts by name.</param>
	/// <returns>The library.</returns>
	internal static TemplateLibrary Library(string catalog, IReadOnlyDictionary<string, string> templates)
	{
		ArgumentNullException.ThrowIfNull(catalog);
		ArgumentNullException.ThrowIfNull(templates);

		CatalogParseResult parsed = TemplateCatalog.Parse(Lf(catalog));
		TemplateCatalog parsedCatalog = parsed.Catalog ?? throw new InvalidOperationException("The sample catalog does not parse.");
		return new TemplateLibrary(parsedCatalog, name => templates.TryGetValue(name, out string? text) ? Lf(text) : null);
	}

	/// <summary>Builds a provider over an in-memory catalog and the text of its templates.</summary>
	/// <param name="catalog">The catalog text.</param>
	/// <param name="templates">The template texts by name.</param>
	/// <returns>The provider.</returns>
	internal static LibraryTemplateProvider Provider(string catalog, IReadOnlyDictionary<string, string> templates) => new(Library(catalog, templates));

	/// <summary>Builds a provider whose every entry names a template made by <see cref="Identified"/>, with the upper-case <paramref name="prefix"/> as its only field name.</summary>
	/// <param name="prefix">The prefix of the template names, which identifies the provider.</param>
	/// <param name="platform">The platform of every entry.</param>
	/// <param name="commands">The commands, each an entry.</param>
	/// <returns>The provider; the template of the entry for <c>show one</c> is called <c>prefix_show_one</c>.</returns>
	internal static LibraryTemplateProvider Identifying(string prefix, string platform, params IReadOnlyList<string> commands)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(prefix);
		ArgumentException.ThrowIfNullOrWhiteSpace(platform);
		ArgumentNullException.ThrowIfNull(commands);

		List<(string Platform, string Command, string Template)> entries = [];
		Dictionary<string, string> templates = new(StringComparer.Ordinal);
		foreach (string command in commands)
		{
			string name = IdentifyingName(prefix, command);
			entries.Add((platform, command, name));
			templates[name] = Identified(prefix.ToUpperInvariant());
		}

		return Provider(Catalog([.. entries]), templates);
	}

	/// <summary>Gets the template name that <see cref="Identifying"/> gives to the entry of a command.</summary>
	/// <param name="prefix">The prefix of the provider.</param>
	/// <param name="command">The command of the entry.</param>
	/// <returns>The template name.</returns>
	internal static string IdentifyingName(string prefix, string command)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(prefix);
		ArgumentException.ThrowIfNullOrWhiteSpace(command);

		return prefix + "_" + command.Replace(' ', '_');
	}

	/// <summary>Builds a container whose only template source is the pack of the Arista package, so that a test reads the real templates of a vendor through the provider that a host serves them with.</summary>
	/// <returns>The container, whose <see cref="ITextExtractTemplateProvider"/> serves the platform <see cref="ARISTA_PLATFORM"/> from the pack; the caller disposes it.</returns>
	internal static ServiceProvider AristaPackHost()
	{
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static templates => templates.AddAristaTemplates());
		return services.BuildServiceProvider();
	}

	/// <summary>Determines whether a provider holds nothing: a lookup for a command of a vendor pack finds no entry, and the template of that command is not known by name.</summary>
	/// <param name="provider">The provider.</param>
	/// <returns><see langword="true"/> when the provider finds no entry for the Arista version command and does not know the Arista version template; otherwise <see langword="false"/>.</returns>
	internal static bool HoldsNothing(ITextExtractTemplateProvider provider)
	{
		ArgumentNullException.ThrowIfNull(provider);

		return provider.Find(ARISTA_PLATFORM, ARISTA_VERSION_COMMAND) is null && !provider.GetTemplate(ARISTA_VERSION_TEMPLATE).Succeeded;
	}

	/// <summary>Reads the device output of a curated fixture of the test project.</summary>
	/// <param name="platform">The platform folder, for example <c>cisco_ios</c>.</param>
	/// <param name="commandDirectory">The command folder, for example <c>show_module</c>.</param>
	/// <param name="name">The name of the fixture without extension.</param>
	/// <returns>The text of the <c>.raw</c> file.</returns>
	internal static string CuratedOutput(string platform, string commandDirectory, string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(platform);
		ArgumentException.ThrowIfNullOrWhiteSpace(commandDirectory);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		return File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "tests", platform, commandDirectory, name + ".raw"), Encoding.UTF8);
	}
}
