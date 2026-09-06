// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.State;

/// <summary>
/// The inventory sources that were registered, in registration order, for a host to read.
/// </summary>
/// <remarks>
/// <para>
/// The registry is a singleton of the container, shared by every credential domain like the sources it lists. <c>AddNetTiller</c> registers it, empty, so it resolves before any inventory source is registered
/// (<see cref="NetTillerStateBuilderExtensions.AddInventorySource{TSource}"/>), and it lists the unkeyed registrations made later. It lists the sources and nothing else: it calls no source and merges no entries, so
/// a host decides how several inventories combine.
/// </para>
/// <para>
/// When two registered sources share a name, ignoring case, the one registered first is the source of that name, so the plugin that was added first decides. A source whose name is not valid
/// (see <see cref="IDeviceInventorySource.Name"/>) fails the creation of the registry with an <see cref="InvalidOperationException"/> of fixed text.
/// </para>
/// </remarks>
public sealed class InventorySourceRegistry
{
	/// <summary>The fixed text of a source whose name cannot be used.</summary>
	internal const string INVALID_NAME_MESSAGE = "A registered inventory source has a name that is not valid. A name has 1 to 64 letters, digits, dots, hyphens or underscores.";

	private readonly IDeviceInventorySource[] _sources;

	/// <summary>Initializes a new instance of the <see cref="InventorySourceRegistry"/> class.</summary>
	/// <param name="sources">The registered sources, in registration order.</param>
	/// <exception cref="ArgumentNullException"><paramref name="sources"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">A source has a name that is not valid; the message is fixed text.</exception>
	internal InventorySourceRegistry(IEnumerable<IDeviceInventorySource> sources)
	{
		ArgumentNullException.ThrowIfNull(sources);

		List<IDeviceInventorySource> distinct = [];
		HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
		foreach (IDeviceInventorySource source in sources)
		{
			if (!FeatureNames.IsValidName(source.Name))
			{
				throw new InvalidOperationException(INVALID_NAME_MESSAGE);
			}

			if (names.Add(source.Name))
			{
				distinct.Add(source);
			}
		}

		_sources = [.. distinct];
	}

	/// <summary>Gets the sources, in registration order, one per name.</summary>
	/// <value>Every registered source.</value>
	public IReadOnlyList<IDeviceInventorySource> All => _sources;

	/// <summary>Finds a source by its name.</summary>
	/// <param name="name">The name of the source, compared ignoring case.</param>
	/// <returns>The source, or <see langword="null"/> when no registered source has that name.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
	public IDeviceInventorySource? Find(string name)
	{
		ArgumentNullException.ThrowIfNull(name);

		return Array.Find(_sources, source => string.Equals(source.Name, name, StringComparison.OrdinalIgnoreCase));
	}
}
