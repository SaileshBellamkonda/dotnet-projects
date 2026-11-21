// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Registration;

/// <summary>
/// A template engine of a third party for the tests, written the way a package writes one: it holds the packs that the host adds, registers itself with the packs it holds, and selects its format on the template-engine seam.
/// </summary>
internal static class SelectingTemplateEngine
{
	/// <summary>The package that supplies the engine.</summary>
	internal const string OWNER = "Fabrikam.Engine";

	/// <summary>The package that supplies the vendor verb of the tests.</summary>
	internal const string VENDOR_OWNER = "Contoso.Vendor";

	/// <summary>The id of the pack that the vendor verb adds.</summary>
	internal const string VENDOR_PACK = "acme-vendor";

	/// <summary>The platform of the pack that the vendor verb adds.</summary>
	internal const string VENDOR_PLATFORM = "acme_os";

	/// <summary>Uses an engine of a third party: runs the callback against a builder that holds the packs, registers the engine with them, and selects its format.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="format">The format that the engine is selected for; its parser answers with it.</param>
	/// <param name="readableFormats">The formats that the engine reads.</param>
	/// <param name="platforms">The platforms that the engine lists.</param>
	/// <param name="configure">The callback that adds packs.</param>
	/// <returns>The same <paramref name="builder"/>.</returns>
	internal static INetTillerBuilder UseSelectingEngineTemplates(this INetTillerBuilder builder, string format, IReadOnlyList<string> readableFormats, IReadOnlyList<string> platforms, Action<ITemplatesBuilder> configure)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(configure);

		HoldingTemplatesBuilder templates = new(builder.Services, readableFormats);
		configure(templates);
		new TemplateEngineRegistration(format, platforms, OWNER, _ => new NamedParser(format)).AddTo(templates, templates.Packs);
		FeatureOperations.Select(builder, OWNER, FeatureSeams.TEMPLATE_ENGINE, format, FeatureScope.Container);
		return builder;
	}

	/// <summary>The verb of a vendor: adds one pack for one platform, with a variant in the format of TextExtract and, when the vendor ships it, one in the format of the engine of the tests.</summary>
	/// <param name="templates">The templates scope.</param>
	/// <param name="shipsEngineFormat">Whether the pack has a variant in <c>acme-format</c> too.</param>
	/// <returns>The same <paramref name="templates"/>.</returns>
	internal static ITemplatesBuilder AddAcmeVendorTemplates(this ITemplatesBuilder templates, bool shipsEngineFormat = false)
	{
		ArgumentNullException.ThrowIfNull(templates);

		List<TemplateVariant> variants = [new TemplateVariant("textextract", 1, new EmptyTemplateSource())];
		if (shipsEngineFormat)
		{
			variants.Add(new TemplateVariant("acme-format", 1, new EmptyTemplateSource()));
		}

		return templates.AddPack(VENDOR_OWNER, new TemplatePack(VENDOR_PACK, [VENDOR_PLATFORM], variants));
	}

	/// <summary>Gets which engine made the record of an outcome: the format of an engine of a third party, or the label of the template that TextExtract answered with.</summary>
	/// <param name="outcome">The outcome of a parse that was answered.</param>
	/// <returns><c>engine:</c> and the format, or <c>textextract:</c> and the label.</returns>
	internal static string AnswerOf(ParseOutcome outcome)
	{
		ArgumentNullException.ThrowIfNull(outcome);

		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		ParsedRecord record = Assert.Single(outcome.Records);
		return record.Values.TryGetValue(CustomTemplateEngine.ENGINE_FIELD, out string? format) ? "engine:" + format : "textextract:" + Assert.Single(record.Values.Keys);
	}
}

/// <summary>A templates scope that holds the packs that are added to it.</summary>
internal sealed class HoldingTemplatesBuilder(IServiceCollection services, IReadOnlyList<string> readableFormats) : ITemplatesBuilder
{
	/// <summary>Gets the packs that were added and not removed.</summary>
	/// <value>The packs, in the order they were added.</value>
	public List<TemplatePack> Packs { get; } = [];

	public IServiceCollection Services { get; } = services;

	public string? Name => null;

	public IReadOnlyCollection<string> ReadableFormats { get; } = readableFormats;

	public ITemplatesBuilder AddPack(string owner, TemplatePack pack)
	{
		Packs.Add(pack);
		return this;
	}

	public ITemplatesBuilder RemovePack(string owner, string packId)
	{
		_ = Packs.RemoveAll(pack => pack.Id == packId);
		return this;
	}

	public ITemplatesBuilder UpdateTemplate(string owner, string platform, string templateName, string content) => this;

	public ITemplatesBuilder RemoveTemplate(string owner, string platform, string templateName) => this;
}
