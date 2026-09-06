// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Structured;

/// <summary>
/// Copies a subtree for a result, with a bound on the nesting: the copy of the runtime recurses without a guard and takes time that grows with the square of the depth, so a deep value at a shallow position could end the process.
/// </summary>
internal static class JsonClones
{
	/// <summary>Copies a node and everything below it.</summary>
	/// <param name="node">The node; <see langword="null"/> is the JSON null.</param>
	/// <returns>A tree that shares no node with <paramref name="node"/> and keeps the options of the nodes it copies; <see langword="null"/> for the JSON null.</returns>
	/// <exception cref="InvalidOperationException">The subtree is nested deeper than <see cref="CanonicalWriter.MAX_DEPTH"/> levels, the most that the canonical form holds.</exception>
	/// <exception cref="InsufficientExecutionStackException">The stack of the thread cannot hold the copy.</exception>
	public static JsonNode? Clone(JsonNode? node) => Clone(node, 0);

	private static JsonNode? Clone(JsonNode? node, int depth)
	{
		switch (node)
		{
			case JsonObject source:
				JsonObject copy = new(source.Options);
				int objectLevel = Enter(depth);
				foreach (KeyValuePair<string, JsonNode?> member in source)
				{
					copy.Add(member.Key, Clone(member.Value, objectLevel));
				}

				return copy;
			case JsonArray list:
				JsonArray items = new(list.Options);
				int listLevel = Enter(depth);
				foreach (JsonNode? element in list)
				{
					items.Add(Clone(element, listLevel));
				}

				return items;
			default:
				return node?.DeepClone();
		}
	}

	private static int Enter(int depth)
	{
		RuntimeHelpers.EnsureSufficientExecutionStack();
		int level = depth + 1;
		if (level > CanonicalWriter.MAX_DEPTH)
		{
			throw new InvalidOperationException("A document is nested deeper than 1,000 levels, the most that a result can hold.");
		}

		return level;
	}
}
