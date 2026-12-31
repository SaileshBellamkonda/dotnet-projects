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
	/// <summary>Initializes a map.</summary>
	/// <param name="entries">The entries.</param>
	/// <exception cref="ArgumentException">Thrown when a key appears twice.</exception>
	public LodeMap(IReadOnlyList<KeyValuePair<string, LodeNode>> entries)
		: base(LodeKind.Map)
	{
		throw new NotImplementedException();
	}

	/// <summary>Gets the entries.</summary>
	/// <value>The entries in order.</value>
	public IReadOnlyList<KeyValuePair<string, LodeNode>> Entries { get; }
}
