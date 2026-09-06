// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Structured;

/// <summary>
/// A position in a document: the member or index that leads to a node from its parent, linked up to the document itself. Building a pointer text is deferred until a change needs one.
/// </summary>
internal sealed class PathNode
{
	/// <summary>Gets the position of the document itself.</summary>
	public static readonly PathNode Root = new(null, null, 0, 0);

	private PathNode(PathNode? parent, string? name, int index, int depth)
	{
		Parent = parent;
		Name = name;
		Index = index;
		Depth = depth;
	}

	/// <summary>Gets the position of the parent; <see langword="null"/> for the document itself.</summary>
	public PathNode? Parent { get; }

	/// <summary>Gets the member name; <see langword="null"/> when the position is a list index.</summary>
	public string? Name { get; }

	/// <summary>Gets the list index; meaningful only when <see cref="Name"/> is <see langword="null"/>.</summary>
	public int Index { get; }

	/// <summary>Gets the number of tokens of the pointer.</summary>
	public int Depth { get; }

	/// <summary>Gets the unescaped token of this position.</summary>
	public string Token => Name ?? Index.ToString(CultureInfo.InvariantCulture);

	/// <summary>Gets the position of a member of the object at this position.</summary>
	/// <param name="name">The member name.</param>
	/// <returns>The child position.</returns>
	public PathNode Child(string name) => new(this, name, 0, Depth + 1);

	/// <summary>Gets the position of an element of the list at this position.</summary>
	/// <param name="index">The zero-based index.</param>
	/// <returns>The child position.</returns>
	public PathNode Child(int index) => new(this, null, index, Depth + 1);

	/// <summary>Collects the unescaped tokens of the pointer, from the document down to this position.</summary>
	/// <param name="tokens">The list to fill; it is cleared first.</param>
	public void CollectTokens(List<string> tokens)
	{
		tokens.Clear();
		for (PathNode? node = this; node is { Parent: not null }; node = node.Parent)
		{
			tokens.Add(node.Token);
		}

		tokens.Reverse();
	}

	/// <summary>Builds the RFC 6901 pointer of this position.</summary>
	/// <returns>The pointer; the empty text for the document itself.</returns>
	public string ToPointer()
	{
		if (Depth == 0)
		{
			return string.Empty;
		}

		PathNode[] nodes = new PathNode[Depth];
		PathNode? current = this;
		for (int i = Depth - 1; i >= 0; i--)
		{
			nodes[i] = current!;
			current = current!.Parent;
		}

		StringBuilder builder = new();
		foreach (PathNode node in nodes)
		{
			builder.Append('/').Append(JsonPointers.Escape(node.Token));
		}

		return builder.ToString();
	}
}
