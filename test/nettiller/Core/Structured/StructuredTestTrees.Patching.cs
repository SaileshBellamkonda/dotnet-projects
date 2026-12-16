// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Structured;

internal static partial class StructuredTestTrees
{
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
}
