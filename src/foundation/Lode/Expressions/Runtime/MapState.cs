// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Expressions.Syntax;
using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Expressions.Runtime;

/// <summary>
/// The entries of a map that is written in a document, each computed when it is needed.
/// </summary>
internal sealed class MapState
{
	private readonly Dictionary<string, Cell> _keys = new(StringComparer.Ordinal);
	private readonly Dictionary<string, Cell> _declared = new(StringComparer.Ordinal);
	private readonly Dictionary<string, TextPosition> _positions = new(StringComparer.Ordinal);

	/// <summary>Initializes the entries of a map.</summary>
	/// <param name="node">The map, with or without entries that have no key.</param>
	/// <param name="outer">The names around the map.</param>
	/// <param name="level">The nesting level of the map.</param>
	public MapState(LodeNode node, Scope outer, int level)
	{
		Scope = new Scope(outer, outer.Document) { Map = this };
		LodeMap map = node as LodeMap ?? ((LodeScope)node).Map;
		IReadOnlyList<(int Keys, LodeDeferred Entry)> declarations = node is LodeScope scope ? scope.Declarations : [];
		int next = 0;
		for (int key = 0; key <= map.Entries.Count; key++)
		{
			while (next < declarations.Count && declarations[next].Keys == key)
			{
				Declare(declarations[next++].Entry, level);
			}

			if (key < map.Entries.Count)
			{
				(string name, LodeNode value) = map.Entries[key];
				Cell cell = new(value, Scope, level + 1, name);
				_keys.Add(name, cell);
				if (node is LodeScope written)
				{
					_positions.Add(name, written.KeyPositions[key]);
				}

				Entries.Add((name, cell));
			}
		}
	}

	/// <summary>Initializes the entries of a map whose values are computed already.</summary>
	/// <param name="values">The map.</param>
	/// <param name="outer">The names around the map.</param>
	public MapState(LodeMap values, Scope outer)
	{
		Scope = new Scope(outer, outer.Document) { Map = this };
		foreach ((string name, LodeNode value) in values.Entries)
		{
			Cell cell = new(value, Scope);
			_keys.Add(name, cell);
			Entries.Add((name, cell));
		}
	}

	/// <summary>Gets the names of the map.</summary>
	/// <value>The scope of its entries.</value>
	public Scope Scope { get; }

	/// <summary>Gets the entries in the order of the document.</summary>
	/// <value>A name is <see langword="null"/> for an entry without a key: a spread when its node is one.</value>
	public List<(string? Key, Cell Cell)> Entries { get; } = [];

	/// <summary>Gets where a written key stands.</summary>
	/// <param name="key">The key.</param>
	/// <returns>The position, in a map that has entries without keys.</returns>
	public TextPosition KeyPosition(string key)
		=> _positions.GetValueOrDefault(key);

	/// <summary>Gets the spreads of the map, which add keys that are not written.</summary>
	/// <value>In the order of the document.</value>
	public List<Cell> Spreads { get; } = [];

	/// <summary>Gets the value of a written key.</summary>
	/// <param name="key">The key.</param>
	/// <returns>The cell, or <see langword="null"/>.</returns>
	public Cell? Key(string key)
		=> _keys.GetValueOrDefault(key);

	/// <summary>Gets what a name stands for in this map.</summary>
	/// <param name="name">A key, a <c>let</c> name or an alias.</param>
	/// <returns>The cell, or <see langword="null"/>.</returns>
	public Cell? Find(string name)
		=> _keys.GetValueOrDefault(name) ?? _declared.GetValueOrDefault(name);

	// Type declarations are left out of the result and of the evaluation.
	private void Declare(LodeDeferred entry, int level)
	{
		(string name, LodeNode value) = entry switch
		{
			LetNode let => (let.Name, let.Value),
			ImportNode import => (import.Alias, (LodeNode)import),
			_ => (string.Empty, entry),
		};
		if (entry is TypeNode)
		{
			return;
		}

		Cell cell = new(value, Scope, level + 1, name);
		if (name.Length > 0)
		{
			_declared.Add(name, cell);
		}

		Entries.Add((null, cell));
		if (entry is SpreadNode)
		{
			Spreads.Add(cell);
		}
	}
}
