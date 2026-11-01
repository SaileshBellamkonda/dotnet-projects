// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Templates;

/// <summary>
/// A templates scope that holds the packs that verbs add to it, in the order they were added, and drops the pack that a verb removes, the way an engine that keeps its packs by id does. A pack that is added again replaces the pack with the same id in place.
/// </summary>
internal sealed class StoringTemplatesBuilder : ITemplatesBuilder
{
	private readonly ServiceCollection _services = [];

	/// <summary>Gets the packs that the scope holds now, in the order of their first addition.</summary>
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

		int index = Packs.FindIndex(held => string.Equals(held.Id, pack.Id, StringComparison.Ordinal));
		if (index >= 0)
		{
			Packs[index] = pack;
		}
		else
		{
			Packs.Add(pack);
		}

		return this;
	}

	/// <inheritdoc/>
	public ITemplatesBuilder RemovePack(string owner, string packId)
	{
		ArgumentNullException.ThrowIfNull(packId);

		_ = Packs.RemoveAll(held => string.Equals(held.Id, packId, StringComparison.Ordinal));
		return this;
	}

	/// <inheritdoc/>
	public ITemplatesBuilder UpdateTemplate(string owner, string platform, string templateName, string content) => this;

	/// <inheritdoc/>
	public ITemplatesBuilder RemoveTemplate(string owner, string platform, string templateName) => this;
}
