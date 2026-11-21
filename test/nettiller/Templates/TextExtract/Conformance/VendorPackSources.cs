// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Conformance;

/// <summary>
/// The sources of the packs that the default templates of the umbrella package add, in the format of TextExtract: the templates of the vendors, which ship them in their packages.
/// </summary>
internal static class VendorPackSources
{
	private const string FORMAT = "textextract";

	/// <summary>Reads the sources of the packs that <c>AddDefaultTemplates</c> adds.</summary>
	/// <returns>One source for each variant in the format of TextExtract of each pack that the verb adds, in the order of the packs.</returns>
	internal static IReadOnlyList<ITemplateSource> OfDefaultTemplates()
	{
		CollectingScope scope = new();
		_ = scope.AddEveryTemplate();
		return
		[
			.. scope.Packs
				.SelectMany(static pack => pack.Variants)
				.Where(static variant => string.Equals(variant.Format, FORMAT, StringComparison.Ordinal))
				.Select(static variant => variant.Source),
		];
	}

	// A templates scope that holds the packs that are added to it and nothing else.
	private sealed class CollectingScope : ITemplatesBuilder
	{
		public List<TemplatePack> Packs { get; } = [];

		public IServiceCollection Services { get; } = new ServiceCollection();

		public string? Name => null;

		public IReadOnlyCollection<string> ReadableFormats => [FORMAT];

		public ITemplatesBuilder AddPack(string owner, TemplatePack pack)
		{
			Packs.Add(pack);
			return this;
		}

		public ITemplatesBuilder RemovePack(string owner, string packId) => this;

		public ITemplatesBuilder UpdateTemplate(string owner, string platform, string templateName, string content) => this;

		public ITemplatesBuilder RemoveTemplate(string owner, string platform, string templateName) => this;
	}
}
