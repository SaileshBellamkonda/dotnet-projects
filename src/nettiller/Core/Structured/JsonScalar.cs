// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Structured;

/// <summary>
/// The JSON type of a node, with the JSON null (a <see langword="null"/> reference in a tree) as a type of its own and the two Boolean values apart.
/// </summary>
internal enum NodeKind
{
	/// <summary>The JSON null.</summary>
	Null,

	/// <summary>The Boolean <see langword="false"/>.</summary>
	False,

	/// <summary>The Boolean <see langword="true"/>.</summary>
	True,

	/// <summary>A number.</summary>
	Number,

	/// <summary>A string.</summary>
	String,

	/// <summary>An object.</summary>
	Object,

	/// <summary>A list.</summary>
	Array,
}

/// <summary>
/// Reads the type and the scalar content of a <see cref="JsonNode"/>.
/// </summary>
internal static class JsonScalar
{
	/// <summary>Gets the type of a node.</summary>
	/// <param name="node">The node; <see langword="null"/> is the JSON null.</param>
	/// <returns>The type.</returns>
	public static NodeKind KindOf(JsonNode? node)
	{
		switch (node)
		{
			case null:
				return NodeKind.Null;
			case JsonObject:
				return NodeKind.Object;
			case JsonArray:
				return NodeKind.Array;
			default:
				return node.GetValueKind() switch
				{
					JsonValueKind.Number => NodeKind.Number,
					JsonValueKind.True => NodeKind.True,
					JsonValueKind.False => NodeKind.False,
					_ => NodeKind.String,
				};
		}
	}

	/// <summary>Gets the text of a string node.</summary>
	/// <param name="node">A node of type <see cref="NodeKind.String"/>.</param>
	/// <returns>The string.</returns>
	public static string GetString(JsonNode node)
	{
		if (node is JsonValue value && value.TryGetValue(out string? text))
		{
			return text;
		}

		using JsonDocument document = JsonDocument.Parse(node.ToJsonString());
		return document.RootElement.GetString()!;
	}

	/// <summary>Gets the literal of a number node.</summary>
	/// <param name="node">A node of type <see cref="NodeKind.Number"/>.</param>
	/// <returns>The JSON text of the number, as the node would write it.</returns>
	/// <exception cref="ArgumentException">The number cannot be written as JSON (not a number, or infinite).</exception>
	public static string GetNumberText(JsonNode node) => node.ToJsonString();
}
