// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections;

namespace GoldBull.TextExtract.Shared;

/// <summary>
/// The contract of every list that the API exposes (section 8.1 of the TextExtract specification): read-only for the caller and so for good, an immutable array or a
/// read-only wrapper, never a mutable list or an array handed out through the interface.
/// </summary>
internal static class ListContract
{
	/// <summary>
	/// Asserts that a list cannot be modified through any interface it implements, and that it is not a <see cref="List{T}"/> or an array with elements
	/// (an empty array has nothing to change and is let through, as the shared helper of the other tests does).
	/// </summary>
	/// <typeparam name="T">The element type.</typeparam>
	/// <param name="list">The list.</param>
	/// <param name="sample">An element to try to add.</param>
	internal static void AssertReadOnlyList<T>(IReadOnlyList<T> list, T sample)
	{
		Assert.NotNull(list);
		Assert.False(list is Array { Length: > 0 }, "The API handed out an array with elements in it.");
		Assert.False(list is List<T>, "The API handed out a mutable List<T>.");
		T[] before = [.. list];

		if (list is IList<T> generic)
		{
			Assert.True(generic.IsReadOnly, "The generic list interface is not read-only.");
			Assert.Throws<NotSupportedException>(() => generic.Add(sample));
			Assert.Throws<NotSupportedException>(() => generic.Insert(0, sample));
			Assert.Throws<NotSupportedException>(generic.Clear);
			if (generic.Count > 0)
			{
				Assert.Throws<NotSupportedException>(() => generic.RemoveAt(0));
				Assert.Throws<NotSupportedException>(() => generic[0] = sample);
				Assert.Throws<NotSupportedException>(() => generic.Remove(generic[0]));
			}
		}

		if (list is ICollection<T> collection)
		{
			Assert.True(collection.IsReadOnly, "The generic collection interface is not read-only.");
		}

		if (list is IList legacy && list is not Array)
		{
			Assert.True(legacy.IsReadOnly, "The non-generic list interface is not read-only.");
			Assert.Throws<NotSupportedException>(() => legacy.Add(sample));
			Assert.Throws<NotSupportedException>(legacy.Clear);
		}

		Assert.Equal(before, [.. list]);
	}
}
