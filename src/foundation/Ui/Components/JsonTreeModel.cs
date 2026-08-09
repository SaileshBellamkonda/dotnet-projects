// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Components;

/// <summary>
/// Which nodes a freshly built tree starts open with.
/// </summary>
internal enum JsonTreeExpansion
{
	/// <summary>The levels above the configured depth.</summary>
	Initial,

	/// <summary>Every node, up to the limit.</summary>
	All,

	/// <summary>The root only.</summary>
	Collapsed,
}

/// <summary>
/// One value of a JSON document and how far it is rendered.
/// </summary>
/// <param name="value">The value.</param>
/// <param name="name">The property name or array index, or <see langword="null"/> for the root.</param>
/// <param name="depth">The distance from the root.</param>
/// <param name="pageSize">How many children one step renders.</param>
internal sealed class JsonTreeNode(JsonElement value, string? name, int depth, int pageSize)
{
	/// <summary>Gets the value.</summary>
	public JsonElement Value { get; } = value;

	/// <summary>Gets the property name or array index, or <see langword="null"/> for the root.</summary>
	public string? Name { get; } = name;

	/// <summary>Gets the distance from the root.</summary>
	public int Depth { get; } = depth;

	/// <summary>Gets the number of properties or items; zero for anything but an object or an array.</summary>
	public int ChildCount { get; } = value.ValueKind switch
	{
		JsonValueKind.Object => value.GetPropertyCount(),
		JsonValueKind.Array => value.GetArrayLength(),
		_ => 0,
	};

	/// <summary>Gets or sets whether the node starts open.</summary>
	public bool Open { get; set; }

	/// <summary>
	/// Gets or sets whether the node was left for the first time it is opened, which is when the page asks for its
	/// children. It does not change once the node has been shown.
	/// </summary>
	public bool Deferred { get; set; } = true;

	/// <summary>Gets the children that are rendered, or <see langword="null"/> when none is yet.</summary>
	public List<JsonTreeNode>? Children { get; private set; }

	/// <summary>Gets the number of children that are not rendered.</summary>
	public int Remaining => ChildCount - (Children?.Count ?? 0);

	/// <summary>Gets or sets whether a long text is shown in full.</summary>
	public bool ShowsFullText { get; set; }

	/// <summary>
	/// Renders the first page of children when none is rendered yet.
	/// </summary>
	public void Materialize()
	{
		if (Children is null)
		{
			RenderMore();
		}
	}

	/// <summary>
	/// Renders the next page of children.
	/// </summary>
	public void RenderMore()
	{
		Children ??= [];
		int start = Children.Count;

		if (Value.ValueKind == JsonValueKind.Array)
		{
			Children.AddRange(Value.EnumerateArray()
				.Skip(start)
				.Take(pageSize)
				.Select((item, offset) => new JsonTreeNode(item, (start + offset).ToString(CultureInfo.InvariantCulture), Depth + 1, pageSize)));
		}
		else if (Value.ValueKind == JsonValueKind.Object)
		{
			Children.AddRange(Value.EnumerateObject()
				.Skip(start)
				.Take(pageSize)
				.Select(property => new JsonTreeNode(property.Value, property.Name, Depth + 1, pageSize)));
		}
	}
}

/// <summary>
/// The rendered part of one JSON document.
/// </summary>
internal sealed class JsonTreeModel
{
	/// <summary>
	/// Builds the tree breadth first: nodes are rendered ahead of time, so that the browser can open them by itself,
	/// until the limit is reached.
	/// </summary>
	/// <param name="root">The document.</param>
	/// <param name="expansion">Which nodes start open.</param>
	/// <param name="expandDepth">The number of levels that are open in <see cref="JsonTreeExpansion.Initial"/>.</param>
	/// <param name="limit">How many nodes may be rendered ahead of time.</param>
	/// <param name="pageSize">How many children one step renders.</param>
	public JsonTreeModel(JsonElement root, JsonTreeExpansion expansion, int expandDepth, int limit, int pageSize)
	{
		Root = new JsonTreeNode(root, name: null, depth: 0, pageSize);

		Queue<JsonTreeNode> queue = new();
		queue.Enqueue(Root);
		int rendered = 0;

		while (queue.TryDequeue(out JsonTreeNode? node))
		{
			if (node.ChildCount == 0)
			{
				continue;
			}

			int next = Math.Min(node.ChildCount, pageSize);

			// The first level is always there; below it the limit decides.
			if (node.Depth > 0 && rendered + next > limit)
			{
				Truncated |= expansion == JsonTreeExpansion.All;
				continue;
			}

			rendered += next;
			node.Deferred = false;
			node.Materialize();
			node.Open = expansion switch
			{
				JsonTreeExpansion.All => true,
				JsonTreeExpansion.Collapsed => node.Depth == 0,
				_ => node.Depth < expandDepth,
			};

			foreach (JsonTreeNode child in node.Children!)
			{
				queue.Enqueue(child);
			}
		}
	}

	/// <summary>Gets the node of the whole document.</summary>
	public JsonTreeNode Root { get; }

	/// <summary>Gets whether expanding everything stopped at the limit.</summary>
	public bool Truncated { get; }
}
