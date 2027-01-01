// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Model;

/// <summary>
/// Ordered values.
/// </summary>
/// <param name="items">The elements.</param>
public sealed class LodeList(IReadOnlyList<LodeNode> items) : LodeNode(LodeKind.List, Hash(items))
{
	/// <summary>Gets the content.</summary>
	/// <value>The elements.</value>
	public IReadOnlyList<LodeNode> Items { get; } = Array.AsReadOnly(items.ToArray());

	/// <inheritdoc/>
	private protected override bool ContentEquals(LodeNode other, Stack<(LodeNode Left, LodeNode Right)> pending)
		=> PushElements((LodeList)other, pending);

	private static int Hash(IReadOnlyList<LodeNode> items)
	{
		ArgumentNullException.ThrowIfNull(items);
		HashCode hash = default;
		foreach (LodeNode item in items)
		{
			ArgumentNullException.ThrowIfNull(item, nameof(items));
			hash.Add(item);
		}

		return hash.ToHashCode();
	}

	private bool PushElements(LodeList other, Stack<(LodeNode Left, LodeNode Right)> pending)
	{
		if (other.Items.Count != Items.Count)
		{
			return false;
		}

		for (int index = 0; index < Items.Count; index++)
		{
			pending.Push((Items[index], other.Items[index]));
		}

		return true;
	}
}
