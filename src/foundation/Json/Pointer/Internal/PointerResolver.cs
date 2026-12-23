// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Json.Internal;

namespace GoldBull.Json.Pointer.Internal;

/// <summary>
/// Follows the reference tokens of a pointer through a document.
/// </summary>
/// <remarks>
/// <para>Every walk is a loop, so a deep document cannot exhaust the stack.</para>
/// <para>Specification: RFC 6901 section 4.</para>
/// </remarks>
internal static class PointerResolver
{
	/// <summary>
	/// Looks up the node after the first <paramref name="count"/> tokens.
	/// </summary>
	internal static bool TryGet(JsonNode? root, IReadOnlyList<string> segments, int count, out JsonNode? value)
	{
		JsonNode? current = root;
		for (int position = 0; position < count; position++)
		{
			if (!TryGetChild(current, segments[position], out current))
			{
				value = null;
				return false;
			}
		}

		value = current;
		return true;
	}

	/// <summary>
	/// Gets the object or array that holds, or would hold, the value the pointer refers to.
	/// </summary>
	internal static bool TryGetParent(JsonNode? root, JsonPointer pointer, [NotNullWhen(true)] out JsonNode? parent)
	{
		parent = null;
		if (!pointer.IsRoot
			&& TryGet(root, pointer.Segments, pointer.Segments.Count - 1, out JsonNode? node)
			&& node is JsonObject or JsonArray)
		{
			parent = node;
		}

		return parent is not null;
	}

	/// <summary>
	/// Replaces the referenced value, adds a missing object member or appends to an array.
	/// </summary>
	internal static bool TrySet(JsonNode root, JsonPointer pointer, JsonNode? value)
	{
		if (!TryGetParent(root, pointer, out JsonNode? parent))
		{
			return false;
		}

		string token = pointer.Segments[^1];
		if (parent is JsonObject members)
		{
			return TrySetMember(members, token, value);
		}

		JsonArray items = (JsonArray)parent;
		if (!TryGetPlace(items, token, out int index))
		{
			return false;
		}

		if (index == items.Count)
		{
			items.Add(Detach(value, items));
		}
		else
		{
			items[index] = Detach(value, items);
		}

		return true;
	}

	/// <summary>
	/// Adds a value as the <c>add</c> operation of RFC 6902 section 4.1 does, except for the whole document: an array item
	/// is inserted and the later ones move up, an object member is added or replaced.
	/// </summary>
	internal static bool TryInsert(JsonNode root, JsonPointer pointer, JsonNode? value)
	{
		if (!TryGetParent(root, pointer, out JsonNode? parent))
		{
			return false;
		}

		string token = pointer.Segments[^1];
		if (parent is JsonObject members)
		{
			return TrySetMember(members, token, value);
		}

		JsonArray items = (JsonArray)parent;
		if (!TryGetPlace(items, token, out int index))
		{
			return false;
		}

		items.Insert(index, Detach(value, items));
		return true;
	}

	/// <summary>
	/// Removes the referenced object member or array item.
	/// </summary>
	internal static bool TryRemove(JsonNode root, JsonPointer pointer)
	{
		if (!TryGetParent(root, pointer, out JsonNode? parent))
		{
			return false;
		}

		string token = pointer.Segments[^1];
		if (parent is JsonObject members)
		{
			return TryGetMember(members, token, out _) && members.Remove(token);
		}

		JsonArray items = (JsonArray)parent;
		if (!TryGetIndex(token, out int index) || index >= items.Count)
		{
			return false;
		}

		items.RemoveAt(index);
		return true;
	}

	private static bool TrySetMember(JsonObject members, string name, JsonNode? value)
	{
		if (!TryFindMember(members, name, out _, out _))
		{
			return false;
		}

		members[name] = Detach(value, members);
		return true;
	}

	// The position in an array that a value can be written to, which is at most the one after the last item.
	private static bool TryGetPlace(JsonArray items, string token, out int index)
	{
		if (token == "-")
		{
			index = items.Count;
			return true;
		}

		return TryGetIndex(token, out index) && index <= items.Count;
	}

	// A node has one parent at most and cannot be put inside itself; in either case a copy goes into the document.
	private static JsonNode? Detach(JsonNode? value, JsonNode target)
	{
		if (value is null)
		{
			return null;
		}

		if (value.Parent is not null)
		{
			return JsonCloner.Clone(value);
		}

		for (JsonNode? node = target; node is not null; node = node.Parent)
		{
			if (ReferenceEquals(node, value))
			{
				return JsonCloner.Clone(value);
			}
		}

		return value;
	}

	private static bool TryGetChild(JsonNode? node, string token, out JsonNode? child)
	{
		child = null;
		if (node is JsonObject members)
		{
			return TryGetMember(members, token, out child);
		}

		if (node is JsonArray items && TryGetIndex(token, out int index) && index < items.Count)
		{
			child = items[index];
			return true;
		}

		return false;
	}

	// Finds the member of exactly this name. False when the object cannot be read, and when it holds the name in another
	// casing only and matches names without regard to case: nothing can be written under this name then.
	private static bool TryFindMember(JsonObject members, string name, out bool exists, out JsonNode? value)
	{
		exists = false;
		int index;
		try
		{
			if (!members.TryGetPropertyValue(name, out value, out index))
			{
				return true;
			}
		}
		catch (ArgumentException)
		{
			// An object that was parsed with a repeated name cannot be read.
			value = null;
			return false;
		}

		// The object's own lookup may ignore case; RFC 6901 section 4 does not.
		exists = string.Equals(members.GetAt(index).Key, name, StringComparison.Ordinal);
		if (!exists)
		{
			value = null;
		}

		return exists;
	}

	/// <summary>
	/// Gets the member of exactly this name; false when there is none or the object cannot be read.
	/// </summary>
	internal static bool TryGetMember(JsonObject members, string name, out JsonNode? value)
		=> TryFindMember(members, name, out bool exists, out value) && exists;

	// "0", or digits that do not start with "0". NumberStyles.None takes neither a sign nor white space.
	private static bool TryGetIndex(string token, out int index)
	{
		index = 0;
		return (token.Length == 1 || !token.StartsWith('0'))
			&& int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out index);
	}
}
