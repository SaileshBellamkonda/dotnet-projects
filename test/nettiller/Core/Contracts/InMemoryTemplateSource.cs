// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Parsing;

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// A template source over resources that are held in memory: the names in the order they were given, and a new read-only stream over the bytes of a resource for each call of <see cref="Open"/>.
/// </summary>
/// <param name="resources">The resources, by name; the order of the sequence is the order of <see cref="Names"/>.</param>
internal sealed class InMemoryTemplateSource(IReadOnlyList<KeyValuePair<string, byte[]>> resources) : ITemplateSource
{
	private readonly Dictionary<string, byte[]> _resources = new(resources, StringComparer.Ordinal);

	private readonly string[] _names = [.. resources.Select(static resource => resource.Key)];

	/// <inheritdoc />
	public IReadOnlyCollection<string> Names => _names;

	/// <inheritdoc />
	public Stream Open(string name)
	{
		ArgumentNullException.ThrowIfNull(name);

		return _resources.TryGetValue(name, out byte[]? bytes)
			? new MemoryStream(bytes, writable: false)
			: throw new FileNotFoundException($"The source holds no resource named '{name}'.", name);
	}
}
