// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Internal;

/// <summary>
/// Copies a node without recursion, so that a deep one cannot exhaust the stack as <see cref="JsonNode.DeepClone"/> does.
/// </summary>
internal static class JsonCloner
{
	// JsonNode.Options calls itself on each parent while none of them has options, and DeepClone reads it. It is only used
	// this close to the top of a tree; a node further down takes the options of the node above it.
	internal const int MAX_OPTIONS_DEPTH = 512;

	/// <summary>
	/// Returns a copy of the node and everything below it, without a parent.
	/// </summary>
	internal static JsonNode Clone(JsonNode source)
	{
		JsonNodeOptions? options = OptionsOf(source, out int depth);
		if (!TryOpen(source, options, depth, out Frame? first))
		{
			return CopyWhole(source, options, depth);
		}

		Stack<Frame> open = new();
		open.Push(first);
		while (true)
		{
			Frame frame = open.Peek();
			if (frame.Next < frame.Children.Length)
			{
				JsonNode? child = frame.Children[frame.Next].Value;
				if (child is not null && TryOpen(child, frame.Options, frame.Depth + 1, out Frame? inner))
				{
					open.Push(inner);
				}
				else
				{
					frame.Add(child is null ? null : CopyWhole(child, frame.Options, frame.Depth + 1));
				}

				continue;
			}

			// A node is attached only when it is complete: the cycle check of System.Text.Json walks up from the new parent,
			// which has none yet.
			JsonNode built = open.Pop().Build();
			if (open.Count == 0)
			{
				return built;
			}

			open.Peek().Add(built);
		}
	}

	/// <summary>
	/// Returns the options a node has, without the recursion of <see cref="JsonNode.Options"/> on a deep one, and the
	/// number of nodes above it.
	/// </summary>
	internal static JsonNodeOptions? OptionsOf(JsonNode source, out int depth)
	{
		depth = 0;
		for (JsonNode? node = source.Parent; node is not null; node = node.Parent)
		{
			depth++;
		}

		JsonNode near = source;
		for (int level = depth; level > MAX_OPTIONS_DEPTH; level--)
		{
			near = near.Parent!;
		}

		return near.Options;
	}

	// An object or array whose children can be read.
	private static bool TryOpen(JsonNode node, JsonNodeOptions? inherited, int depth, [NotNullWhen(true)] out Frame? frame)
	{
		JsonNodeOptions? options = depth <= MAX_OPTIONS_DEPTH ? node.Options : inherited;
		frame = null;
		if (node is JsonArray items)
		{
			frame = new(false, options, depth, [.. items.Select(item => KeyValuePair.Create(string.Empty, item))]);
		}
		else if (node is JsonObject members)
		{
			try
			{
				frame = new(true, options, depth, [.. members]);
			}
			catch (ArgumentException)
			{
				// A parsed object that repeats a name cannot be read; it is copied whole.
			}
		}

		return frame is not null;
	}

	// A scalar, or an object that cannot be read.
	private static JsonNode CopyWhole(JsonNode node, JsonNodeOptions? options, int depth)
	{
		if (depth <= MAX_OPTIONS_DEPTH)
		{
			return node.DeepClone();
		}

		using JsonDocument document = JsonDocument.Parse(node.ToJsonString(), new JsonDocumentOptions { MaxDepth = int.MaxValue });
		JsonElement element = document.RootElement.Clone();
		return element.ValueKind == JsonValueKind.Object
			? JsonObject.Create(element, options)!
			: JsonValue.Create(element, options)!;
	}

	private sealed class Frame(bool isObject, JsonNodeOptions? options, int depth, KeyValuePair<string, JsonNode?>[] children)
	{
		private readonly JsonNode?[] _copies = new JsonNode?[children.Length];

		internal JsonNodeOptions? Options => options;

		internal int Depth => depth;

		internal KeyValuePair<string, JsonNode?>[] Children => children;

		internal int Next { get; private set; }

		internal void Add(JsonNode? copy)
			=> _copies[Next++] = copy;

		internal JsonNode Build()
		{
			if (isObject)
			{
				JsonObject members = new(options);
				for (int index = 0; index < children.Length; index++)
				{
					members.Add(children[index].Key, _copies[index]);
				}

				return members;
			}

			JsonArray items = new(options);
			foreach (JsonNode? copy in _copies)
			{
				items.Add(copy);
			}

			return items;
		}
	}
}
