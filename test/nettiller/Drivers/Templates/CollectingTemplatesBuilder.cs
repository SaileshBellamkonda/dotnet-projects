// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Templates;

/// <summary>
/// A templates scope that collects the packs that verbs add to it and changes nothing else.
/// </summary>
internal sealed class CollectingTemplatesBuilder : ITemplatesBuilder
{
	private readonly ServiceCollection _services = [];

	/// <summary>Gets the packs that were added, in the order of the calls.</summary>
	internal List<TemplatePack> Packs { get; } = [];

	/// <inheritdoc/>
	public IServiceCollection Services => _services;

	/// <inheritdoc/>
	public string? Name => null;

	/// <inheritdoc/>
	public IReadOnlyCollection<string> ReadableFormats => [];

	/// <inheritdoc/>
	public ITemplatesBuilder AddPack(string owner, TemplatePack pack)
	{
		ArgumentNullException.ThrowIfNull(pack);

		Packs.Add(pack);
		return this;
	}

	/// <inheritdoc/>
	public ITemplatesBuilder RemovePack(string owner, string packId) => this;

	/// <inheritdoc/>
	public ITemplatesBuilder UpdateTemplate(string owner, string platform, string templateName, string content) => this;

	/// <inheritdoc/>
	public ITemplatesBuilder RemoveTemplate(string owner, string platform, string templateName) => this;
}
