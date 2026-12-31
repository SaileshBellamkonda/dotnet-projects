// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;

namespace GoldBull.Lode.Reading;

/// <summary>
/// An open map.
/// </summary>
internal sealed class MapFrame : ContainerFrame
{
	/// <summary>Initializes a frame of an empty map.</summary>
	public MapFrame()
		=> Target = Map;

	/// <summary>Gets the map that is read.</summary>
	/// <value>The entries so far.</value>
	public MapBuilder Map { get; } = new();

	/// <summary>Gets or sets the map that receives the value of the current entry.</summary>
	/// <value>Not <see cref="Map"/> after a dotted key, a label or a removal marker.</value>
	public MapBuilder Target { get; set; }

	/// <summary>Gets or sets the key that receives the value of the current entry.</summary>
	/// <value>The last segment of the key path.</value>
	public string Key { get; set; } = string.Empty;

	/// <summary>Gets the entries that are no keys, each after the number of keys that precede it.</summary>
	/// <value><see langword="null"/> in a map of data.</value>
	public List<(int Keys, LodeDeferred Entry)>? Declarations { get; private set; }

	/// <summary>Gets the names that the <c>let</c> and <c>import</c> entries of the map declare.</summary>
	/// <value><see langword="null"/> without one.</value>
	public HashSet<string>? Names { get; private set; }

	/// <summary>Gets the names that the <c>type</c> entries of the map declare.</summary>
	/// <value><see langword="null"/> without one.</value>
	public HashSet<string>? TypeNames { get; private set; }

	/// <summary>Gets or sets a value indicating whether the current entry is removed.</summary>
	/// <value>Set for an entry after a removal marker.</value>
	public bool Discard { get; set; }

	/// <inheritdoc/>
	public override TokenKind Separator => TokenKind.Semicolon;

	/// <summary>Says whether a <c>let</c> or <c>import</c> entry declares a name.</summary>
	/// <param name="name">The name.</param>
	/// <returns><see langword="true"/> when it does.</returns>
	public bool Declares(string name)
		=> Names?.Contains(name) == true;

	/// <summary>Declares a name of a <c>let</c> or <c>import</c> entry, unless the entry is removed.</summary>
	/// <param name="name">The name.</param>
	/// <returns><see langword="false"/> when the map already has the name as a declaration or a key.</returns>
	public bool Declare(string name)
		=> Discard || (!Map.TryGet(name, out _) && (Names ??= new(StringComparer.Ordinal)).Add(name));

	/// <summary>Declares the name of a <c>type</c> entry, unless the entry is removed.</summary>
	/// <param name="name">The name.</param>
	/// <returns><see langword="false"/> when the map already declares it.</returns>
	public bool DeclareType(string name)
		=> Discard || (TypeNames ??= new(StringComparer.Ordinal)).Add(name);

	/// <inheritdoc/>
	public override void Add(LodeNode value)
	{
		if (value is not LodeDeferred { IsEntry: true } entry)
		{
			Target.Set(Key, value);
		}
		else if (!Discard)
		{
			(Declarations ??= []).Add((Map.Count, entry));
		}
	}

	/// <inheritdoc/>
	public override LodeNode Build(SourcePositions? positions = null)
		=> Declarations is null ? Map.Build(positions) : new LodeScope(Map.Build(positions), Declarations, [.. Map.Positions]);
}
