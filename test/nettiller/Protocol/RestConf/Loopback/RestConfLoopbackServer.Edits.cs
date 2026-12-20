// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;
using System.Xml;
using System.Xml.Linq;

namespace GoldBull.NetTiller.Protocol.RestConf.Loopback;

/// <content>The edits of data resources (RFC 8040 sections 4.4.1 and 4.5 to 4.7).</content>
internal sealed partial class RestConfLoopbackServer
{
	// The message body as its one member (RFC 8040 sections 4.4.1, 4.5 and 4.6.1); the datastore is the member ietf-restconf:data.
	private (string Module, string Name, JsonNode? Value) Member(HttpRequestMessage request, string body)
	{
		string? type = request.Content?.Headers.ContentType?.MediaType;
		if (body.Length == 0)
		{
			throw new RestConfRefusal(400, "invalid-value");
		}

		JsonObject members;
		if (type == JSON)
		{
			members = RestConfDataTree.ParseJson(body);
		}
		else if (type == XML)
		{
			try
			{
				// The default reader settings refuse a DTD.
				using XmlReader reader = XmlReader.Create(new StringReader(body));
				members = Data.FromXml([XElement.Load(reader)], null);
			}
			catch (XmlException)
			{
				throw new RestConfRefusal(400, "malformed-message");
			}
		}
		else
		{
			throw new RestConfRefusal(415, "operation-not-supported");
		}

		if (members.Count != 1)
		{
			throw new RestConfRefusal(400, "invalid-value");
		}

		(string key, JsonNode? value) = members.First();
		(string? module, string name) = RestConfDataTree.Split(key);
		return (module ?? throw new RestConfRefusal(400, "unknown-namespace"), name, value);
	}

	private HttpResponseMessage Create(JsonObject root, List<PathStep> steps, Uri address, string module, string name, JsonNode? value)
	{
		JsonObject parent = root;
		string? parentModule = null;
		if (steps.Count > 0)
		{
			Resource resource = Data.Find(root, steps, create: true);
			if (resource.Node is null && resource.Step.Keys is null && !Data.IsList(resource.Step.Name))
			{
				resource.Parent[resource.Member] = new JsonObject();
			}

			parent = resource.Node as JsonObject ?? throw new RestConfRefusal(404, "invalid-value");
			parentModule = resource.Module;
		}

		string member = module == parentModule ? name : $"{module}:{name}";
		string child = member;
		if (Data.IsList(name))
		{
			string[] keys = Data.KeysOf(name);
			JsonNode? entry = value is JsonArray { Count: 1 } one ? one[0] : throw new RestConfRefusal(400, "invalid-value");
			string[] values = RestConfDataTree.KeyValues(entry, keys);
			JsonArray list = parent[member] as JsonArray ?? (JsonArray)(parent[member] = new JsonArray())!;
			if (RestConfDataTree.IndexOf(list, keys, values) >= 0)
			{
				throw new RestConfRefusal(409, "data-exists");
			}

			list.Add(RestConfDataTree.Normalize(entry, module));
			child = $"{member}={string.Join(',', values.Select(Uri.EscapeDataString))}";
		}
		else if (parent[member] is not null)
		{
			throw new RestConfRefusal(409, "data-exists");
		}
		else
		{
			parent[member] = RestConfDataTree.Normalize(value, module);
		}

		HttpResponseMessage response = Empty(201);
		response.Headers.Location = new Uri($"{address.GetLeftPart(UriPartial.Path).TrimEnd('/')}/{child}");
		return response;
	}

	private HttpResponseMessage Replace(JsonObject root, List<PathStep> steps, string module, string name, JsonNode? value)
	{
		if (steps.Count == 0)
		{
			RequireDatastore(module, name);
			root.Clear();
			Data.Merge(root, value as JsonObject ?? throw new RestConfRefusal(400, "invalid-value"), null);
			return Empty(204);
		}

		Resource resource = Data.Find(root, steps, create: true);
		JsonNode? entry = Target(resource, module, name, value);
		bool existed = resource.Node is not null;
		if (resource.Step.Keys is null)
		{
			resource.Parent[resource.Member] = RestConfDataTree.Normalize(entry, resource.Module);
		}
		else if (existed)
		{
			resource.List![resource.Index] = RestConfDataTree.Normalize(entry, resource.Module);
		}
		else
		{
			JsonArray list = resource.List ?? (JsonArray)(resource.Parent[resource.Member] = new JsonArray())!;
			list.Add(RestConfDataTree.Normalize(entry, resource.Module));
		}

		return Empty(existed ? 204 : 201);
	}

	private HttpResponseMessage Patch(JsonObject root, List<PathStep> steps, string module, string name, JsonNode? value)
	{
		if (steps.Count == 0)
		{
			RequireDatastore(module, name);
			Data.Merge(root, value as JsonObject ?? throw new RestConfRefusal(400, "invalid-value"), null);
			return Empty(204);
		}

		// A plain patch does not create its target.
		Resource resource = Data.Find(root, steps, create: false);
		JsonNode node = resource.Node ?? throw new RestConfRefusal(404, "invalid-value");
		JsonNode? entry = Target(resource, module, name, value);
		if (node is JsonObject target && entry is JsonObject source)
		{
			Data.Merge(target, source, resource.Module);
		}
		else if (resource.Step.Keys is null)
		{
			resource.Parent[resource.Member] = RestConfDataTree.Normalize(entry, resource.Module);
		}

		return Empty(204);
	}

	private static void RequireDatastore(string module, string name)
	{
		if (module != "ietf-restconf" || name != "data")
		{
			throw new RestConfRefusal(400, "invalid-value");
		}
	}

	// The body names the target, and a list entry carries the keys of the path.
	private JsonNode? Target(Resource resource, string module, string name, JsonNode? value)
	{
		if (module != resource.Module || name != resource.Step.Name)
		{
			throw new RestConfRefusal(400, "invalid-value");
		}

		if (resource.Step.Keys is not { } expected)
		{
			return value;
		}

		JsonNode? entry = value is JsonArray { Count: 1 } one ? one[0] : throw new RestConfRefusal(400, "invalid-value");
		return RestConfDataTree.KeyValues(entry, Data.KeysOf(name)).SequenceEqual(expected, StringComparer.Ordinal) ? entry : throw new RestConfRefusal(400, "invalid-value");
	}

	private HttpResponseMessage Delete(JsonObject root, List<PathStep> steps)
	{
		Resource resource = Data.Find(root, steps, create: false);
		if (resource.Node is null)
		{
			throw new RestConfRefusal(404, "invalid-value");
		}

		if (resource.Step.Keys is not null)
		{
			resource.List!.RemoveAt(resource.Index);
		}
		else if (Data.IsList(resource.Step.Name) || resource.Node is JsonArray and not [null])
		{
			// RFC 8040 section 4.7: a list or leaf-list is deleted one instance at a time; [null] is an empty leaf.
			throw new RestConfRefusal(400, "invalid-value");
		}

		if (resource.Step.Keys is null || resource.List!.Count == 0)
		{
			_ = resource.Parent.Remove(resource.Member);
		}

		return Empty(204);
	}
}
