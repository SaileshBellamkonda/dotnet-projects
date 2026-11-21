// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Providers;

namespace GoldBull.NetTiller.Templates.TextExtract.Extension;

/// <summary>
/// The templates of an imaginary consumer that overrides one command of the default templates and names another template of them, and the host that the extension tests build around them. The default templates of these tests are the IOS templates of
/// the Cisco package, which the host adds as a pack (the bundle of the engine holds no Cisco template), so what the test names call the bundled templates are the templates behind the sources of the consumer.
/// </summary>
internal static class ConsumerCollections
{
	/// <summary>The name of the consumer template that replaces the bundled <c>show module</c> template.</summary>
	internal const string MODULE_TEMPLATE_NAME = "acme_module";

	/// <summary>A catalog with one entry that takes over the <c>show module</c> command (and its short form <c>sh module</c>) of the platform <c>cisco_ios</c>.</summary>
	internal const string MODULE_CATALOG = """
		catalog 1
		entry `cisco_ios` `sh(ow)? module` uses acme_module
		""";

	/// <summary>A template that reads the slot and the model of each module of a switch stack; its field names differ from those of the bundled template, so a record says which template made it.</summary>
	internal const string MODULE_TEMPLATE = """
		textextract 1

		field SLOT `\d+`
		field MODEL `\S+`

		at-end discard

		state Start
			match `Switch\s+Ports`
			match `\s*{{SLOT}}\s+\d+\s+{{MODEL}}\s+` then emit
		""";

	/// <summary>A template with the name of the bundled power status template and different fields, for the lookup of a template by name.</summary>
	internal const string POWER_TEMPLATE = """
		textextract 1

		field SUPPLY `PS\d+`

		at-end discard

		state Start
			match `{{SUPPLY}}\s+\S+` then emit
		""";

	/// <summary>The consumer collection that overrides <c>show module</c>: the template by its name.</summary>
	/// <returns>A new dictionary of template texts.</returns>
	internal static Dictionary<string, string> ModuleTemplates() => new(StringComparer.Ordinal) { [MODULE_TEMPLATE_NAME] = MODULE_TEMPLATE };

	/// <summary>Builds a container with NetTiller and the TextExtract templates, with the pack of the IOS templates of the Cisco package, which serves the commands that the consumer collections override and the commands that they leave to the templates of the package.</summary>
	/// <param name="configure">The options of the template sources.</param>
	/// <returns>The container; the caller disposes it.</returns>
	internal static ServiceProvider Host(Action<TextExtractTemplateOptions>? configure) => Host(static templates => templates.AddCiscoIosTemplates(), configure);

	/// <summary>Builds a container with NetTiller and the TextExtract templates, with the packs that a callback adds to the templates scope.</summary>
	/// <param name="templates">The callback of the templates scope, for example one that adds the pack of a vendor package.</param>
	/// <param name="configure">The options of the template sources.</param>
	/// <returns>The container; the caller disposes it.</returns>
	internal static ServiceProvider Host(Action<ITemplatesBuilder> templates, Action<TextExtractTemplateOptions>? configure)
	{
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(templates, configure);
		return services.BuildServiceProvider();
	}

	/// <summary>Builds a provider for the consumer collection that overrides <c>show module</c>.</summary>
	/// <returns>The provider.</returns>
	internal static LibraryTemplateProvider ModuleProvider() => SampleTemplates.Provider(MODULE_CATALOG, ModuleTemplates());
}
