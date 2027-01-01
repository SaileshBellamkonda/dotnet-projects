// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;

namespace GoldBull.Lode.Reading;

/// <summary>
/// A map that is being read, in the order in which its keys first appear.
/// </summary>
/// <remarks>
/// <para>
/// A key holds nothing while its value is read, a value once it is complete, or another builder when a label or a
/// dotted key implies a map, which later entries may add to.
/// </para>
/// </remarks>
internal sealed class MapBuilder
{
	private readonly List<string> _keys = [];
	private readonly List<TextPosition> _positions = [];
	private readonly Dictionary<string, object?> _values = new(StringComparer.Ordinal);

	/// <summary>Gets the number of keys.</summary>
	/// <value>The keys added so far.</value>
	public int Count => _keys.Count;

	/// <summary>Looks a key up.</summary>
	/// <param name="key">The key.</param>
	/// <param name="value">What the key holds.</param>
	/// <returns><see langword="true"/> when the map has the key.</returns>
	public bool TryGet(string key, out object? value)
		=> _values.TryGetValue(key, out value);

	/// <summary>Adds a key that is not in the map yet.</summary>
	/// <param name="key">The key.</param>
	/// <param name="value">What it holds so far.</param>
	/// <param name="at">Where the key stands.</param>
	public void Add(string key, object? value, TextPosition at = default)
	{
		_values.Add(key, value);
		_keys.Add(key);
		_positions.Add(at);
	}

	/// <summary>Gets where each key stands.</summary>
	/// <value>In the order of the keys.</value>
	public IReadOnlyList<TextPosition> Positions => _positions;

	/// <summary>Completes a key that was added.</summary>
	/// <param name="key">The key.</param>
	/// <param name="value">Its value.</param>
	public void Set(string key, LodeNode value)
		=> _values[key] = value;

	/// <summary>Makes the map and the implied maps in it, with no recursion.</summary>
	/// <param name="positions">Receives the positions of the keys, and of the implied maps; or <see langword="null"/>.</param>
	/// <returns>The map. Every key must be complete.</returns>
	public LodeMap Build(SourcePositions? positions = null)
	{
		// A builder comes after the one that holds it, so the reverse order builds the inner maps first.
		List<MapBuilder> builders = [this];
		for (int index = 0; index < builders.Count; index++)
		{
			foreach (string key in builders[index]._keys)
			{
				if (builders[index]._values[key] is MapBuilder child)
				{
					builders.Add(child);
				}
			}
		}

		Dictionary<MapBuilder, LodeMap> built = [];
		for (int index = builders.Count - 1; index >= 0; index--)
		{
			MapBuilder builder = builders[index];
			KeyValuePair<string, LodeNode>[] entries = new KeyValuePair<string, LodeNode>[builder._keys.Count];
			for (int entry = 0; entry < entries.Length; entry++)
			{
				object? value = builder._values[builder._keys[entry]];
				LodeNode node = value switch
				{
					MapBuilder child => built[child],
					LodeNode complete => complete,
					_ => throw new InvalidOperationException("A key has no value."),
				};
				entries[entry] = new(builder._keys[entry], node);
			}

			LodeMap map = new(entries);
			built.Add(builder, map);
			if (positions is not null)
			{
				positions.Keys.Add(map, [.. builder._positions]);
				// An implied map stands where its first key stands; the outer one is placed by its frame.
				if (index > 0 && builder._positions.Count > 0)
				{
					positions.Values.Add(map, builder._positions[0]);
				}
			}
		}

		return built[this];
	}
}
