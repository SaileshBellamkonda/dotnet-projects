// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// A templates scope that records every call, with its arguments, and changes nothing: the stand-in of a template engine for the tests of the verbs of the Cisco package, which has no reference to an engine.
/// </summary>
internal sealed class CiscoTemplateRecordingScope : ITemplatesBuilder
{
	/// <summary>Gets the names of the calls, in call order.</summary>
	internal List<string> Calls { get; } = [];

	/// <summary>Gets the owner and the pack of every call of <see cref="AddPack"/>.</summary>
	internal List<(string Owner, TemplatePack Pack)> AddedPacks { get; } = [];

	/// <summary>Gets the owner and the pack id of every call of <see cref="RemovePack"/>.</summary>
	internal List<(string Owner, string PackId)> RemovedPacks { get; } = [];

	/// <summary>Gets the owner, platform, template name and content of every call of <see cref="UpdateTemplate"/>.</summary>
	internal List<(string Owner, string Platform, string Name, string Content)> UpdatedTemplates { get; } = [];

	/// <summary>Gets the owner, platform and template name of every call of <see cref="RemoveTemplate"/>.</summary>
	internal List<(string Owner, string Platform, string Name)> RemovedTemplates { get; } = [];

	/// <inheritdoc/>
	public IServiceCollection Services { get; } = new ServiceCollection();

	/// <inheritdoc/>
	public string? Name => null;

	/// <inheritdoc/>
	public IReadOnlyCollection<string> ReadableFormats => ["textextract"];

	/// <inheritdoc/>
	public ITemplatesBuilder AddPack(string owner, TemplatePack pack)
	{
		Calls.Add(nameof(AddPack));
		AddedPacks.Add((owner, pack));
		return this;
	}

	/// <inheritdoc/>
	public ITemplatesBuilder RemovePack(string owner, string packId)
	{
		Calls.Add(nameof(RemovePack));
		RemovedPacks.Add((owner, packId));
		return this;
	}

	/// <inheritdoc/>
	public ITemplatesBuilder UpdateTemplate(string owner, string platform, string templateName, string content)
	{
		Calls.Add(nameof(UpdateTemplate));
		UpdatedTemplates.Add((owner, platform, templateName, content));
		return this;
	}

	/// <inheritdoc/>
	public ITemplatesBuilder RemoveTemplate(string owner, string platform, string templateName)
	{
		Calls.Add(nameof(RemoveTemplate));
		RemovedTemplates.Add((owner, platform, templateName));
		return this;
	}
}
