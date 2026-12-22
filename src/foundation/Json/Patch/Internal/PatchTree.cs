// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Patch.Internal;

/// <summary>
/// Looks over a tree before it is copied or compared, without recursion.
/// </summary>
internal static class PatchTree
{
	/// <summary>
	/// Returns how deeply arrays and objects are nested in the node, and refuses a tree that cannot be read or is too deep.
	/// </summary>
	/// <param name="node">The tree; <see langword="null"/> is the JSON value <c>null</c>.</param>
	/// <param name="maxDepth">The most levels of arrays and objects.</param>
	/// <param name="budget">Charged a unit for every node, or <see langword="null"/> to charge nothing.</param>
	internal static int Measure(JsonNode? node, int maxDepth, WorkBudget? budget = null)
	{
		budget?.Charge(1);
		if (node is not (JsonObject or JsonArray))
		{
			return 0;
		}

		int deepest = 0;
		Stack<(JsonNode Node, int Depth)> open = new();
		open.Push((node, 1));
		while (open.TryPop(out (JsonNode Node, int Depth) next))
		{
			if (next.Depth > maxDepth)
			{
				throw new JsonPatchException("A value is nested too deeply.");
			}

			deepest = Math.Max(deepest, next.Depth);
			// The items are charged before they are listed, so that a large one is refused first.
			budget?.Charge(Count(next.Node));
			foreach (JsonNode? child in Children(next.Node))
			{
				if (child is JsonObject or JsonArray)
				{
					open.Push((child, next.Depth + 1));
				}
			}
		}

		return deepest;
	}

	/// <summary>
	/// Refuses a result that an object ignoring case cannot hold: two member names that differ only in case.
	/// </summary>
	/// <param name="target">The members the object is to have.</param>
	/// <param name="ignoreCase">Whether the object ignores case; when it does not, every set of members passes.</param>
	internal static void CheckCasings(JsonObject target, bool ignoreCase)
	{
		if (!ignoreCase)
		{
			return;
		}

		HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
		foreach (KeyValuePair<string, JsonNode?> member in target)
		{
			if (!names.Add(member.Key))
			{
				throw new JsonPatchException($"An object that ignores case cannot hold '{member.Key}' next to another casing of it.");
			}
		}
	}

	/// <summary>
	/// Determines whether reading a node failed because of what it holds.
	/// </summary>
	internal static bool IsContentFailure(Exception exception)
		=> exception is ArgumentException or InvalidOperationException or FormatException or OverflowException or NotSupportedException or JsonException;

	// The first read of a parsed object fails when a name is repeated.
	private static int Count(JsonNode node)
	{
		try
		{
			return node is JsonObject members ? members.Count : ((JsonArray)node).Count;
		}
		catch (Exception exception) when (IsContentFailure(exception))
		{
			throw new JsonPatchException("An object cannot be read: a member name is repeated or is not valid.", exception);
		}
	}

	private static IEnumerable<JsonNode?> Children(JsonNode node)
		=> node is JsonObject members ? members.Select(member => member.Value) : (JsonArray)node;
}
