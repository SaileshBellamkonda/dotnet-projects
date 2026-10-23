// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Structured;

/// <summary>
/// Test support for the structural comparison tests: a seeded random tree generator, a mutator that derives a second tree from a first,
/// an independent oracle for tree equality, exclusion and RFC 6902 patch application. Nothing here calls the code under test.
/// </summary>
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "Seeded pseudo-random data makes the property tests reproducible; nothing here is security related.")]
internal static class StructuredTestTrees
{
	private static readonly string[] _memberNames = ["a", "b", "k1", "id", "name", "", "a/b", "~x", "é", "A", "rows"];

	private static readonly string[] _strings = ["", "x", "up", "down", "1", "Gi0/1", "é", "a\"b", "tab\there", "<&>'"];

	private static readonly string[] _numbers = ["0", "1", "1.0", "1e0", "10e-1", "2", "-3", "0.5", "5e-1", "12345678901234567891", "-0", "1.25"];

	private static readonly string[] _idLiterals = ["1", "2", "3", "\"x\"", "\"y\"", "1.0"];

	/// <summary>
	/// Generates one random tree.
	/// </summary>
	/// <param name="random">The seeded generator.</param>
	/// <param name="depth">The nesting depth of the node to generate (the root is 0).</param>
	/// <returns>The tree; <see langword="null"/> stands for the JSON null.</returns>
	public static JsonNode? Generate(Random random, int depth = 0)
	{
		int roll = random.Next(depth >= 3 ? 5 : 9);
		return roll switch
		{
			0 => null,
			1 => JsonValue.Create(random.Next(2) == 0),
			2 => JsonNode.Parse(_numbers[random.Next(_numbers.Length)]),
			3 => JsonValue.Create(_strings[random.Next(_strings.Length)]),
			4 => JsonValue.Create(random.Next(0, 4)),
			5 or 6 or 7 => GenerateObject(random, depth),
			_ => GenerateArray(random, depth),
		};
	}

	/// <summary>
	/// Derives a second tree from the first: a copy with shuffled members (no change in meaning), or a copy with one to three random edits.
	/// </summary>
	/// <param name="random">The seeded generator.</param>
	/// <param name="tree">The tree to derive from; it is never changed.</param>
	/// <param name="shuffleLists">Whether the elements of lists are shuffled too (for the list modes that ignore order).</param>
	/// <returns>The derived tree.</returns>
	public static JsonNode? Mutate(Random random, JsonNode? tree, bool shuffleLists)
	{
		JsonNode? copy = tree?.DeepClone();
		if (random.Next(10) < 3)
		{
			return Shuffle(copy, random, shuffleLists);
		}

		int edits = 1 + random.Next(3);
		for (int edit = 0; edit < edits; edit++)
		{
			copy = ApplyRandomEdit(copy, random);
		}

		return random.Next(2) == 0 ? Shuffle(copy, random, shuffleLists) : copy;
	}

	/// <summary>
	/// Rebuilds a tree with its object members in random order.
	/// </summary>
	/// <param name="node">The tree.</param>
	/// <param name="random">The seeded generator.</param>
	/// <param name="shuffleLists">Whether the elements of lists are shuffled too.</param>
	/// <returns>A new tree equal to <paramref name="node"/> in meaning.</returns>
	public static JsonNode? Shuffle(JsonNode? node, Random random, bool shuffleLists)
	{
		switch (node)
		{
			case JsonObject obj:
				JsonObject rebuilt = [];
				foreach (KeyValuePair<string, JsonNode?> member in obj.OrderBy(_ => random.Next()))
				{
					rebuilt.Add(member.Key, Shuffle(member.Value, random, shuffleLists));
				}

				return rebuilt;
			case JsonArray array:
				IEnumerable<JsonNode?> items = array;
				IEnumerable<JsonNode?> ordered = shuffleLists ? items.OrderBy(_ => random.Next()) : items;
				JsonArray copy = [];
				foreach (JsonNode? item in ordered)
				{
					copy.Add(Shuffle(item, random, shuffleLists));
				}

				return copy;
			default:
				return node?.DeepClone();
		}
	}

	/// <summary>
	/// Compares two trees by meaning: members in any order, lists by position, numbers by decimal value.
	/// </summary>
	/// <param name="left">The first tree.</param>
	/// <param name="right">The second tree.</param>
	/// <returns><see langword="true"/> when both trees mean the same.</returns>
	public static bool TreeEquals(JsonNode? left, JsonNode? right)
	{
		if (left is null || right is null)
		{
			return left is null && right is null;
		}

		JsonValueKind leftKind = left.GetValueKind();
		if (leftKind != right.GetValueKind())
		{
			return false;
		}

		switch (leftKind)
		{
			case JsonValueKind.Object:
				JsonObject leftObject = left.AsObject();
				JsonObject rightObject = right.AsObject();
				Dictionary<string, JsonNode?> rightMembers = new(StringComparer.Ordinal);
				foreach (KeyValuePair<string, JsonNode?> member in rightObject)
				{
					rightMembers[member.Key] = member.Value;
				}

				return leftObject.Count == rightObject.Count
					&& leftObject.All(member => rightMembers.TryGetValue(member.Key, out JsonNode? other) && TreeEquals(member.Value, other));
			case JsonValueKind.Array:
				JsonArray leftArray = left.AsArray();
				JsonArray rightArray = right.AsArray();
				return leftArray.Count == rightArray.Count && Enumerable.Range(0, leftArray.Count).All(i => TreeEquals(leftArray[i], rightArray[i]));
			case JsonValueKind.Number:
				return decimal.Parse(left.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture) == decimal.Parse(right.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture);
			case JsonValueKind.String:
				return string.Equals(left.GetValue<string>(), right.GetValue<string>(), StringComparison.Ordinal);
			default:
				return true;
		}
	}

	/// <summary>
	/// Removes the object members that the exclusions name, with a glob matcher of its own (a whole token <c>*</c> is one token, <c>**</c> is zero or more).
	/// </summary>
	/// <param name="node">The tree; it is never changed.</param>
	/// <param name="keys">The member names to remove at any depth.</param>
	/// <param name="globs">The path globs of members to remove.</param>
	/// <returns>A pruned copy.</returns>
	public static JsonNode? Prune(JsonNode? node, IReadOnlyList<string> keys, IReadOnlyList<string> globs)
	{
		string[][] globTokens = [.. globs.Select(static glob => glob.Length == 0 ? [] : glob[1..].Split('/'))];
		return PruneCore(node, keys, globTokens, []);
	}

	/// <summary>
	/// Applies an RFC 6902 patch of add, remove and replace operations to a copy of the document.
	/// </summary>
	/// <param name="document">The document; it is never changed.</param>
	/// <param name="patch">The patch.</param>
	/// <returns>The patched copy.</returns>
	/// <exception cref="InvalidOperationException">An operation does not apply, which a valid patch never does.</exception>
	public static JsonNode? ApplyPatch(JsonNode? document, JsonArray patch)
	{
		JsonNode? current = document?.DeepClone();
		foreach (JsonNode? entry in patch)
		{
			JsonObject operation = entry!.AsObject();
			string op = operation["op"]!.GetValue<string>();
			string path = operation["path"]!.GetValue<string>();
			JsonNode? value = operation.ContainsKey("value") ? operation["value"]?.DeepClone() : null;
			if (path.Length == 0)
			{
				current = op == "replace" ? value : throw new InvalidOperationException($"Only replace applies to the root, not {op}.");
				continue;
			}

			string[] tokens = [.. path[1..].Split('/').Select(static token => token.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal))];
			JsonNode? parent = current;
			foreach (string token in tokens[..^1])
			{
				parent = Step(parent, token, path);
			}

			string last = tokens[^1];
			switch (parent)
			{
				case JsonObject obj:
					ApplyToObject(obj, op, last, value, path);
					break;
				case JsonArray array:
					ApplyToArray(array, op, last, value, path);
					break;
				default:
					throw new InvalidOperationException($"The parent of {path} is not a container.");
			}
		}

		return current;
	}

	/// <summary>
	/// Resolves an RFC 6901 pointer against a tree, looking object members up by ordinal name.
	/// </summary>
	/// <param name="root">The tree.</param>
	/// <param name="pointer">The pointer.</param>
	/// <param name="node">The node the pointer addresses; <see langword="null"/> for a JSON null or when the pointer does not resolve.</param>
	/// <returns><see langword="true"/> when the pointer resolves.</returns>
	public static bool TryResolve(JsonNode? root, string pointer, out JsonNode? node)
	{
		node = root;
		if (pointer.Length == 0)
		{
			return true;
		}

		foreach (string raw in pointer[1..].Split('/'))
		{
			string token = raw.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal);
			switch (node)
			{
				case JsonObject obj:
					bool found = false;
					foreach (KeyValuePair<string, JsonNode?> member in obj)
					{
						if (string.Equals(member.Key, token, StringComparison.Ordinal))
						{
							node = member.Value;
							found = true;
							break;
						}
					}

					if (!found)
					{
						node = null;
						return false;
					}

					break;
				case JsonArray array:
					if (!int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out int index) || index >= array.Count)
					{
						node = null;
						return false;
					}

					node = array[index];
					break;
				default:
					node = null;
					return false;
			}
		}

		return true;
	}

	private static JsonNode? Step(JsonNode? parent, string token, string path)
	{
		switch (parent)
		{
			case JsonObject obj when obj.ContainsKey(token):
				return obj[token];
			case JsonArray array when int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out int index) && index < array.Count:
				return array[index];
			default:
				throw new InvalidOperationException($"{path} does not resolve at {token}.");
		}
	}

	private static void ApplyToObject(JsonObject obj, string op, string name, JsonNode? value, string path)
	{
		switch (op)
		{
			case "add":
				obj[name] = value;
				break;
			case "replace":
				if (!obj.ContainsKey(name))
				{
					throw new InvalidOperationException($"replace {path}: no such member.");
				}

				obj[name] = value;
				break;
			case "remove":
				if (!obj.Remove(name))
				{
					throw new InvalidOperationException($"remove {path}: no such member.");
				}

				break;
			default:
				throw new InvalidOperationException($"Unsupported operation {op}.");
		}
	}

	private static void ApplyToArray(JsonArray array, string op, string token, JsonNode? value, string path)
	{
		if (op == "add" && token == "-")
		{
			array.Add(value);
			return;
		}

		if (!int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out int index))
		{
			throw new InvalidOperationException($"{path}: {token} is not an index.");
		}

		switch (op)
		{
			case "add":
				if (index > array.Count)
				{
					throw new InvalidOperationException($"add {path}: index {index} is past the end ({array.Count}).");
				}

				array.Insert(index, value);
				break;
			case "replace":
				if (index >= array.Count)
				{
					throw new InvalidOperationException($"replace {path}: index {index} is out of range ({array.Count}).");
				}

				array[index] = value;
				break;
			case "remove":
				if (index >= array.Count)
				{
					throw new InvalidOperationException($"remove {path}: index {index} is out of range ({array.Count}).");
				}

				array.RemoveAt(index);
				break;
			default:
				throw new InvalidOperationException($"Unsupported operation {op}.");
		}
	}

	private static JsonNode? PruneCore(JsonNode? node, IReadOnlyList<string> keys, string[][] globs, List<string> path)
	{
		switch (node)
		{
			case JsonObject obj:
				JsonObject copy = [];
				foreach (KeyValuePair<string, JsonNode?> member in obj)
				{
					path.Add(member.Key);
					bool excluded = keys.Contains(member.Key, StringComparer.Ordinal) || globs.Any(glob => GlobMatches(glob, 0, path, 0));
					if (!excluded)
					{
						copy.Add(member.Key, PruneCore(member.Value, keys, globs, path));
					}

					path.RemoveAt(path.Count - 1);
				}

				return copy;
			case JsonArray array:
				JsonArray items = [];
				for (int i = 0; i < array.Count; i++)
				{
					path.Add(i.ToString(CultureInfo.InvariantCulture));
					items.Add(PruneCore(array[i], keys, globs, path));
					path.RemoveAt(path.Count - 1);
				}

				return items;
			default:
				return node?.DeepClone();
		}
	}

	private static bool GlobMatches(string[] glob, int globIndex, List<string> path, int pathIndex)
	{
		if (globIndex == glob.Length)
		{
			return pathIndex == path.Count;
		}

		string token = glob[globIndex];
		if (token == "**")
		{
			for (int skip = pathIndex; skip <= path.Count; skip++)
			{
				if (GlobMatches(glob, globIndex + 1, path, skip))
				{
					return true;
				}
			}

			return false;
		}

		if (pathIndex == path.Count)
		{
			return false;
		}

		string unescaped = token.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal);
		return (token == "*" || string.Equals(unescaped, path[pathIndex], StringComparison.Ordinal)) && GlobMatches(glob, globIndex + 1, path, pathIndex + 1);
	}

	private static JsonObject GenerateObject(Random random, int depth)
	{
		JsonObject obj = [];
		int count = random.Next(0, 5);
		for (int i = 0; i < count; i++)
		{
			string name = _memberNames[random.Next(_memberNames.Length)];
			if (!obj.ContainsKey(name))
			{
				obj.Add(name, Generate(random, depth + 1));
			}
		}

		if (random.Next(2) == 0)
		{
			obj["id"] = JsonNode.Parse(_idLiterals[random.Next(_idLiterals.Length)]);
		}

		return obj;
	}

	private static JsonArray GenerateArray(Random random, int depth)
	{
		JsonArray array = [];
		int count = random.Next(0, 5);
		for (int i = 0; i < count; i++)
		{
			array.Add(Generate(random, depth + 1));
		}

		return array;
	}

	private static JsonNode? ApplyRandomEdit(JsonNode? root, Random random)
	{
		List<(JsonNode? Container, string? Name, int Index)> slots = [(null, null, -1)];
		CollectSlots(root, slots);
		(JsonNode? container, string? name, int index) = slots[random.Next(slots.Count)];
		int action = random.Next(4);
		switch (container)
		{
			case null:
				return action == 0 ? Generate(random, 1) : Vary(root, random) ?? Generate(random, 1);
			case JsonObject obj:
				ApplyToObjectSlot(obj, name!, action, random);
				return root;
			default:
				ApplyToArraySlot(container.AsArray(), index, action, random);
				return root;
		}
	}

	private static void ApplyToObjectSlot(JsonObject obj, string name, int action, Random random)
	{
		switch (action)
		{
			case 0:
				obj.Remove(name);
				break;
			case 1:
				string fresh = _memberNames[random.Next(_memberNames.Length)];
				if (!obj.ContainsKey(fresh))
				{
					obj.Add(fresh, Generate(random, 2));
				}

				break;
			case 2:
				obj[name] = Generate(random, 2);
				break;
			default:
				obj[name] = Vary(obj[name], random);
				break;
		}
	}

	private static void ApplyToArraySlot(JsonArray array, int index, int action, Random random)
	{
		switch (action)
		{
			case 0:
				array.RemoveAt(index);
				break;
			case 1:
				array.Insert(random.Next(array.Count + 1), Generate(random, 2));
				break;
			case 2:
				array[index] = Generate(random, 2);
				break;
			default:
				array[index] = Vary(array[index], random);
				break;
		}
	}

	private static JsonNode? Vary(JsonNode? node, Random random)
	{
		if (node is null)
		{
			return Generate(random, 2);
		}

		return node.GetValueKind() switch
		{
			JsonValueKind.Number => JsonNode.Parse(_numbers[random.Next(_numbers.Length)]),
			JsonValueKind.String => JsonValue.Create(_strings[random.Next(_strings.Length)]),
			JsonValueKind.True => JsonValue.Create(false),
			JsonValueKind.False => JsonValue.Create(true),
			_ => node.DeepClone(),
		};
	}

	private static void CollectSlots(JsonNode? node, List<(JsonNode? Container, string? Name, int Index)> slots)
	{
		switch (node)
		{
			case JsonObject obj:
				foreach (KeyValuePair<string, JsonNode?> member in obj)
				{
					slots.Add((obj, member.Key, -1));
					CollectSlots(member.Value, slots);
				}

				break;
			case JsonArray array:
				for (int i = 0; i < array.Count; i++)
				{
					slots.Add((array, null, i));
					CollectSlots(array[i], slots);
				}

				break;
			default:
				break;
		}
	}
}
