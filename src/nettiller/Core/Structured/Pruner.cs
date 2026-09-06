// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Structured;

/// <summary>
/// Applies the exclusions of the options to a document: the object members that are left out are dropped, everything else is copied.
/// </summary>
/// <param name="options">The resolved options.</param>
internal sealed class Pruner(ResolvedOptions options)
{
	/// <summary>Builds the document that a comparison or a snapshot works on.</summary>
	/// <param name="document">The document; it is never changed.</param>
	/// <param name="options">The resolved options.</param>
	/// <returns>The document itself when nothing can be left out, otherwise a pruned copy that shares no node with it.</returns>
	public static JsonNode? Apply(JsonNode? document, ResolvedOptions options) =>
		options.HasExclusions ? new Pruner(options).Prune(document, PathNode.Root) : document;

	private JsonNode? Prune(JsonNode? node, PathNode path)
	{
		RuntimeHelpers.EnsureSufficientExecutionStack();
		bool track = options.ExcludeGlobs.Length > 0;
		switch (node)
		{
			case JsonObject source:
				JsonObject copy = [];
				foreach (KeyValuePair<string, JsonNode?> member in source)
				{
					if (options.ExcludeKeys.Contains(member.Key))
					{
						continue;
					}

					PathNode child = track ? path.Child(member.Key) : path;
					if (track && options.IsExcludedByGlob(child))
					{
						continue;
					}

					copy.Add(member.Key, Prune(member.Value, child));
				}

				return copy;
			case JsonArray list:
				JsonArray items = [];
				for (int i = 0; i < list.Count; i++)
				{
					items.Add(Prune(list[i], track ? path.Child(i) : path));
				}

				return items;
			default:
				return node?.DeepClone();
		}
	}
}
