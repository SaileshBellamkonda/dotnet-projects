// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;

namespace GoldBull.NetTiller.Protocol.RestConf.Loopback;

/// <summary>A refusal of a request: the status and the <c>error-tag</c> of RFC 8040 section 7.</summary>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "Thrown and caught inside the loopback server only, always with a status and a tag.")]
internal sealed class RestConfRefusal(int status, string tag) : Exception(tag)
{
	public int Status { get; } = status;

	public string Tag { get; } = tag;
}

/// <summary>One step of a data resource path (RFC 8040 section 3.5.3).</summary>
internal sealed record PathStep(string? Module, string Name, string[]? Keys);

/// <summary>Where a data resource sits: its parent object, its member and, for a list entry, the list and the index (-1 when the entry is absent).</summary>
internal sealed record Resource(JsonObject Parent, string Member, string Module, PathStep Step, JsonArray? List, int Index)
{
	public JsonNode? Node => Step.Keys is null ? Parent[Member] : Index < 0 ? null : List![Index];
}

/// <summary>
/// The data of the loopback server: a tree in the JSON encoding of RFC 7951, the keys of its lists (there is no YANG schema to read them from) and the XML view of the same tree.
/// </summary>
internal sealed class RestConfDataTree
{
	private static readonly XNamespace _restConf = "urn:ietf:params:xml:ns:yang:ietf-restconf";

	private readonly Dictionary<string, string[]> _lists = new(StringComparer.Ordinal);

	public JsonObject Root { get; set; } = [];

	/// <summary>Declares a list by the name of its node, with its keys in order; a declaration without keys is a leaf-list.</summary>
	public void DefineList(string name, params string[] keys) => _lists[name] = keys;

	/// <summary>Adds top-level members.</summary>
	public void Seed(string json) => Merge(Root, ParseJson(json), null);

	public static JsonObject ParseJson(string json)
	{
		try
		{
			// RFC 7951 section 4: member names are unique.
			return JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { AllowDuplicateProperties = false }) as JsonObject ?? throw new RestConfRefusal(400, "malformed-message");
		}
		catch (JsonException)
		{
			throw new RestConfRefusal(400, "malformed-message");
		}
	}

	public static (string? Module, string Name) Split(string qualified) =>
		qualified.IndexOf(':', StringComparison.Ordinal) is int colon and >= 0 ? (qualified[..colon], qualified[(colon + 1)..]) : (null, qualified);

	// A member is qualified when its module differs from that of its parent (RFC 7951 section 4).
	private static string Qualify(string module, string name, string? parentModule) => module == parentModule ? name : $"{module}:{name}";

	public static List<PathStep> ParsePath(string path)
	{
		List<PathStep> steps = [];
		foreach (string segment in path.Split('/'))
		{
			int equals = segment.IndexOf('=', StringComparison.Ordinal);
			(string? module, string name) = Split(Uri.UnescapeDataString(equals < 0 ? segment : segment[..equals]));
			if (name.Length == 0 || (steps.Count == 0 && module is null))
			{
				throw new RestConfRefusal(400, "invalid-value");
			}

			steps.Add(new(module, name, equals < 0 ? null : [.. segment[(equals + 1)..].Split(',').Select(Uri.UnescapeDataString)]));
		}

		return steps;
	}

	/// <summary>Finds the resource of a path in <paramref name="root"/>. With <paramref name="create"/>, missing containers above the resource are added.</summary>
	public Resource Find(JsonObject root, IReadOnlyList<PathStep> steps, bool create)
	{
		JsonObject parent = root;
		string? parentModule = null;
		for (int i = 0; ; i++)
		{
			PathStep step = steps[i];
			string module = step.Module ?? parentModule!;
			string member = Qualify(module, step.Name, parentModule);
			JsonArray? list = null;
			int index = -1;
			if (step.Keys is not null)
			{
				if (!_lists.TryGetValue(step.Name, out string[]? keys) || step.Keys.Length != Math.Max(keys.Length, 1))
				{
					throw new RestConfRefusal(400, "invalid-value");
				}

				list = parent[member] as JsonArray;
				index = IndexOf(list, keys, step.Keys);
			}

			Resource resource = new(parent, member, module, step, list, index);
			if (i == steps.Count - 1)
			{
				return resource;
			}

			JsonNode? node = resource.Node;
			if (node is null && create && step.Keys is null && !_lists.ContainsKey(step.Name))
			{
				node = parent[member] = new JsonObject();
			}

			parent = node as JsonObject ?? throw new RestConfRefusal(404, "invalid-value");
			parentModule = module;
		}
	}

	public string[] KeysOf(string name) => _lists.TryGetValue(name, out string[]? keys) ? keys : throw new RestConfRefusal(400, "bad-element");

	public bool IsList(string name) => _lists.ContainsKey(name);

	public static string Text(JsonNode? value) => value is JsonValue scalar && scalar.TryGetValue(out string? text) ? text : value?.ToJsonString() ?? string.Empty;

	/// <summary>The key values of an entry: its key leaves in order, or the entry itself for a leaf-list.</summary>
	public static string[] KeyValues(JsonNode? entry, string[] keys) => keys.Length == 0
		? [Text(entry)]
		: [.. keys.Select(key => entry is JsonObject item && item[key] is { } value ? Text(value) : throw new RestConfRefusal(400, "missing-element"))];

	public static int IndexOf(JsonArray? list, string[] keys, string[] values)
	{
		for (int i = 0; i < (list?.Count ?? 0); i++)
		{
			if (KeyValues(list![i], keys).SequenceEqual(values, StringComparer.Ordinal))
			{
				return i;
			}
		}

		return -1;
	}

	/// <summary>Drops the module prefixes that repeat the module of the parent, so that the tree holds one form of each name.</summary>
	public static JsonNode? Normalize(JsonNode? node, string? module)
	{
		switch (node)
		{
			case JsonArray array:
				return new JsonArray([.. array.Select(item => Normalize(item, module))]);
			case JsonObject item:
				JsonObject result = [];
				foreach ((string name, JsonNode? value) in item)
				{
					(string? own, string local) = Split(name);
					result[Qualify(own ?? module!, local, module)] = Normalize(value, own ?? module);
				}

				return result;
			default:
				return node?.DeepClone();
		}
	}

	/// <summary>Merges <paramref name="source"/> into <paramref name="target"/>: entries of a list are matched by their keys (RFC 8040 section 4.6.1).</summary>
	public void Merge(JsonObject target, JsonObject source, string? module)
	{
		foreach ((string name, JsonNode? value) in source)
		{
			(string? own, string local) = Split(name);
			string childModule = own ?? module!;
			string member = Qualify(childModule, local, module);
			switch (value)
			{
				case JsonObject item when target[member] is JsonObject existing:
					Merge(existing, item, childModule);
					break;
				case JsonArray items when target[member] is JsonArray existing && _lists.TryGetValue(local, out string[]? keys):
					foreach (JsonNode? entry in items)
					{
						int index = IndexOf(existing, keys, KeyValues(entry, keys));
						if (index < 0)
						{
							existing.Add(Normalize(entry, childModule));
						}
						else if (existing[index] is JsonObject old && entry is JsonObject added)
						{
							Merge(old, added, childModule);
						}
					}

					break;
				default:
					target[member] = Normalize(value, childModule);
					break;
			}
		}
	}

	// The XML view. The namespace of a module is made up, since no module is loaded: urn:loopback:<module>.
	private static XNamespace NamespaceOf(string module) => module == "ietf-restconf" ? _restConf : (XNamespace)$"urn:loopback:{module}";

	private static string ModuleOf(XNamespace ns) =>
		ns == _restConf ? "ietf-restconf"
		: ns.NamespaceName.StartsWith("urn:loopback:", StringComparison.Ordinal) ? ns.NamespaceName["urn:loopback:".Length..]
		: throw new RestConfRefusal(400, "unknown-namespace");

	/// <summary>Writes one member as XML elements, one per list entry.</summary>
	public static IEnumerable<XElement> ToXml(string name, JsonNode? value, string? module)
	{
		(string? own, string local) = Split(name);
		string childModule = own ?? module!;
		if (value is JsonArray array && !(array.Count == 1 && array[0] is null))
		{
			return array.SelectMany(item => ToXml($"{childModule}:{local}", item, module));
		}

		XElement element = new(NamespaceOf(childModule) + local);
		if (value is JsonObject container)
		{
			element.Add(container.SelectMany(member => ToXml(member.Key, member.Value, childModule)));
		}
		else if (value is JsonValue scalar)
		{
			element.Value = scalar.GetValueKind() == JsonValueKind.String ? scalar.GetValue<string>() : scalar.ToJsonString().ToString(CultureInfo.InvariantCulture);
		}

		return [element];
	}

	/// <summary>Reads XML elements as members in the JSON encoding; leaf values become strings.</summary>
	public JsonObject FromXml(IEnumerable<XElement> elements, string? module)
	{
		JsonObject result = [];
		foreach (IGrouping<XName, XElement> group in elements.GroupBy(static element => element.Name))
		{
			string childModule = ModuleOf(group.Key.Namespace);
			JsonNode?[] values = [.. group.Select(element => element.HasElements ? FromXml(element.Elements(), childModule) : (JsonNode?)JsonValue.Create(element.Value))];
			result[Qualify(childModule, group.Key.LocalName, module)] = values.Length > 1 || _lists.ContainsKey(group.Key.LocalName) ? new JsonArray(values) : values[0];
		}

		return result;
	}
}
