// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// An assembly for the tests that holds the manifest resources it was given and records every resource that was asked for. A resource with no content is listed by name and has no stream, as when a resource is listed but cannot be opened.
/// </summary>
internal sealed class ResourceAssembly : Assembly
{
	private readonly List<(string Name, string? Content)> _resources = [];

	/// <summary>Initializes a new instance of the <see cref="ResourceAssembly"/> class.</summary>
	/// <param name="resources">The resources in the order the assembly lists them.</param>
	public ResourceAssembly(params IReadOnlyList<(string Name, string? Content)> resources) => _resources.AddRange(resources);

	/// <summary>Gets the names that were asked for, in order.</summary>
	public List<string> Requested { get; } = [];

	/// <summary>Adds a resource after the source was made.</summary>
	/// <param name="name">The full name of the resource.</param>
	/// <param name="content">The content of the resource.</param>
	public void Add(string name, string content) => _resources.Add((name, content));

	/// <inheritdoc/>
	public override string[] GetManifestResourceNames() => [.. _resources.Select(static resource => resource.Name)];

	/// <inheritdoc/>
	public override Stream? GetManifestResourceStream(string name)
	{
		Requested.Add(name);
		string? content = _resources.FirstOrDefault(resource => string.Equals(resource.Name, name, StringComparison.Ordinal)).Content;
		return content is null ? null : new MemoryStream(Encoding.UTF8.GetBytes(content));
	}
}
