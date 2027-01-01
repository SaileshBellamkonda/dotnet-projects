// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The template provider of the sample: one template, in memory, for the command <see cref="COMMAND"/> of the loopback platform.
/// </summary>
/// <remarks>
/// <para>
/// A template provider answers two questions: which template covers a command of a platform (<see cref="Find"/>), and what is the template of a name (<see cref="GetTemplate"/>). This one delegates both to a
/// <see cref="TemplateLibrary"/> built from a catalog (the platform, the command and the name of the template) and a source of template text, both held in strings, so the sample needs no file. The platform is the name that
/// <see cref="DeviceDriver.GetTemplatePlatforms"/> gives for the device type of the sample, which is the name of the platform: <c>loopback</c>.
/// </para>
/// <para>
/// The sample adds the provider with <see cref="NetTillerTextExtractBuilderExtensions.AddTemplateProvider(INetTillerBuilder, ITextExtractTemplateProvider)"/> in <see cref="SampleBuilderExtensions.AddSampleTemplates"/>. The providers of a package join the sources that the host selects with
/// <c>UseTextExtractTemplates</c>, behind the host's own, so the host must make that call; no verb of the sample does, because a later call replaces the sources of an earlier one. The library caches what it builds and is safe to
/// share, so one instance serves every credential domain.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal sealed class LoopbackTemplates : ITextExtractTemplateProvider
{
	/// <summary>The command that the template covers.</summary>
	internal const string COMMAND = "show version";

	private const string TEMPLATE_NAME = "loopback_show_version";

	// The text of the catalog and of the template have line feeds only, written out, so the result does not depend on the line endings of this file.
	private const string CATALOG = "catalog 1\n" + "entry `" + SamplePlatform.NAME + "` `" + COMMAND + "` uses " + TEMPLATE_NAME + "\n";

	private const string TEMPLATE =
		"textextract 1\n"
		+ "\n"
		+ "field VERSION `\\S+`\n"
		+ "field UPTIME `.+`\n"
		+ "\n"
		+ "state Start\n"
		+ "\tmatch `Loopback OS\\s+{{VERSION}}\\s*$`\n"
		+ "\tmatch `Uptime:\\s+{{UPTIME}}\\s*$` then emit\n";

	private readonly TemplateLibrary _library;

	/// <summary>Initializes a new instance of the <see cref="LoopbackTemplates"/> class.</summary>
	/// <exception cref="InvalidOperationException">The catalog of the sample does not parse, which is a defect of the sample.</exception>
	internal LoopbackTemplates()
	{
		CatalogParseResult parsed = TemplateCatalog.Parse(CATALOG);
		TemplateCatalog catalog = parsed.Catalog ?? throw new InvalidOperationException("The catalog of the sample does not parse.");
		_library = new TemplateLibrary(catalog, static name => string.Equals(name, TEMPLATE_NAME, StringComparison.Ordinal) ? TEMPLATE : null);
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
