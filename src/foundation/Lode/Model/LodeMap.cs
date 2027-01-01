// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Model;

/// <summary>
/// Entries with unique string keys, in the order they were written.
/// </summary>
public sealed class LodeMap : LodeNode
{
	private readonly Dictionary<string, LodeNode> _byKey;

	/// <summary>Initializes a map.</summary>
	/// <param name="entries">The entries.</param>
	/// <exception cref="ArgumentException">Thrown when a key appears twice.</exception>
	public LodeMap(IReadOnlyList<KeyValuePair<string, LodeNode>> entries)
		: base(LodeKind.Map, Hash(entries))
	{
		KeyValuePair<string, LodeNode>[] copy = [.. entries];
		Dictionary<string, LodeNode> byKey = new(copy.Length, StringComparer.Ordinal);
		foreach ((string key, LodeNode value) in copy)
		{
			if (!byKey.TryAdd(key, value))
			{
				throw new ArgumentException("A key appears twice.", nameof(entries));
			}
		}

		Entries = Array.AsReadOnly(copy);
		_byKey = byKey;
	}

	/// <summary>Gets the entries.</summary>
	/// <value>The entries in order.</value>
	public IReadOnlyList<KeyValuePair<string, LodeNode>> Entries { get; }

	/// <summary>Gets the value of a key.</summary>
	/// <param name="key">The key.</param>
	/// <param name="value">Its value.</param>
	/// <returns><see langword="true"/> when the map has the key.</returns>
	internal bool TryGetValue(string key, [NotNullWhen(true)] out LodeNode? value)
		=> _byKey.TryGetValue(key, out value);

	/// <inheritdoc/>
	private protected override bool ContentEquals(LodeNode other, Stack<(LodeNode Left, LodeNode Right)> pending)
		=> PushValues((LodeMap)other, pending);

	// The sum does not depend on the order of the entries, as equality does not.
	private static int Hash(IReadOnlyList<KeyValuePair<string, LodeNode>> entries)
	{
		ArgumentNullException.ThrowIfNull(entries);
		int hash = 0;
		foreach ((string key, LodeNode value) in entries)
		{
			ArgumentNullException.ThrowIfNull(key, nameof(entries));
			ArgumentNullException.ThrowIfNull(value, nameof(entries));
			hash = unchecked(hash + HashCode.Combine(string.GetHashCode(key, StringComparison.Ordinal), value));
		}

		return hash;
	}

	private bool PushValues(LodeMap other, Stack<(LodeNode Left, LodeNode Right)> pending)
	{
		if (other.Entries.Count != Entries.Count)
		{
			return false;
		}

		foreach ((string key, LodeNode value) in Entries)
		{
			if (!other._byKey.TryGetValue(key, out LodeNode? match))
			{
				return false;
			}

			pending.Push((value, match));
		}

		return true;
	}
}
