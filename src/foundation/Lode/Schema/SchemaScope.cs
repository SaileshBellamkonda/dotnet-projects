// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Schema;

/// <summary>
/// The type names that one map of a schema document declares, inside those of the maps around it.
/// </summary>
/// <param name="parent">The names around these, or <see langword="null"/>.</param>
internal sealed class SchemaScope(SchemaScope? parent)
{
	/// <summary>Gets the types of this map.</summary>
	/// <value>By name.</value>
	public Dictionary<string, Declaration> Types { get; } = new(StringComparer.Ordinal);

	/// <summary>Looks a type up, from this map outwards.</summary>
	/// <param name="name">The name.</param>
	/// <returns>The declaration, or <see langword="null"/>.</returns>
	public Declaration? Find(string name)
	{
		for (SchemaScope? scope = this; scope is not null; scope = scope.Parent)
		{
			if (scope.Types.TryGetValue(name, out Declaration? declaration))
			{
				return declaration;
			}
		}

		return null;
	}

	private SchemaScope? Parent { get; } = parent;
}
