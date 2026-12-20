// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;
using System.Xml;
using System.Xml.Linq;

namespace GoldBull.NetTiller.Protocol.RestConf.Loopback;

/// <content>YANG Patch (RFC 8072) and operation resources (RFC 8040 sections 3.6 and 4.4.2).</content>
/// <remarks>The edits apply in order to a copy, which replaces the tree only when all succeed. An insert and a move do not reorder entries.</remarks>
internal sealed partial class RestConfLoopbackServer
{
	private const string PATCH_JSON = "application/yang-patch+json";

	private const string PATCH_XML = "application/yang-patch+xml";

	private const string PATCH_NAMESPACE = "urn:ietf:params:xml:ns:yang:ietf-yang-patch";

	/// <summary>Gets the operations that are served, by <c>module:name</c>, with the body each answers with; <see langword="null"/> answers 204.</summary>
	public Dictionary<string, string?> Operations { get; } = new(StringComparer.Ordinal);

	private HttpResponseMessage Invoke(HttpRequestMessage request, string name, bool xml)
	{
		if (request.Method != HttpMethod.Post)
		{
			return NotAllowed("POST", xml);
		}

		if (!Operations.TryGetValue(name, out string? output))
		{
			throw new RestConfRefusal(404, "invalid-value");
		}

		return output is null ? Empty(204) : Body(200, output, output.StartsWith('<') ? XML : JSON);
	}

	private HttpResponseMessage ApplyPatch(HttpRequestMessage request, string path, string body, bool xml)
	{
		(string patchId, List<PatchEdit> edits) = ReadPatch(request.Content!.Headers.ContentType!.MediaType!, body);
		JsonObject root = (JsonObject)Data.Root.DeepClone();
		foreach (PatchEdit edit in edits)
		{
			string below = edit.Target.TrimStart('/');
			string resource = below.Length == 0 ? path : path.Length == 0 ? below : $"{path}/{below}";
			try
			{
				Apply(root, RestConfDataTree.ParsePath(resource), edit);
			}
			catch (RestConfRefusal refusal)
			{
				return PatchStatus(refusal.Status, patchId, edit.EditId, refusal.Tag, xml);
			}
		}

		Data.Root = root;
		_revision++;
		_modified = time.GetUtcNow();
		return PatchStatus(200, patchId, editId: null, tag: null, xml);
	}

	// RFC 8072 section 2.5.
	private void Apply(JsonObject root, List<PathStep> steps, PatchEdit edit)
	{
		Resource resource = Data.Find((JsonObject)root.DeepClone(), steps, create: true);
		bool exists = resource.Node is not null;
		if (edit.Operation is "delete" or "remove")
		{
			if (exists)
			{
				_ = Delete(root, steps);
			}
			else if (edit.Operation == "delete")
			{
				throw new RestConfRefusal(409, "data-missing");
			}

			return;
		}

		if (edit.Operation == "move")
		{
			_ = exists ? true : throw new RestConfRefusal(409, "data-missing");
			return;
		}

		if (edit.Operation is "create" or "insert" && exists)
		{
			throw new RestConfRefusal(409, "data-exists");
		}

		(string key, JsonNode? value) = edit.Value is { Count: 1 } one ? one.First() : throw new RestConfRefusal(400, "invalid-value");
		(string? module, string name) = RestConfDataTree.Split(key);
		_ = edit.Operation == "merge" && exists
			? Patch(root, steps, module ?? resource.Module, name, value)
			: Replace(root, steps, module ?? resource.Module, name, value);
	}

	private sealed record PatchEdit(string EditId, string Operation, string Target, JsonObject? Value);

	private (string PatchId, List<PatchEdit> Edits) ReadPatch(string type, string body)
	{
		if (type == PATCH_JSON)
		{
			JsonNode patch = RestConfDataTree.ParseJson(body)["ietf-yang-patch:yang-patch"] ?? throw new RestConfRefusal(400, "invalid-value");
			return ((string)patch["patch-id"]!, [.. patch["edit"]!.AsArray().Select(static edit =>
				new PatchEdit((string)edit!["edit-id"]!, (string)edit["operation"]!, (string)edit["target"]!, edit["value"]?.DeepClone().AsObject()))]);
		}

		try
		{
			// The default reader settings refuse a DTD.
			using XmlReader reader = XmlReader.Create(new StringReader(body));
			XElement patch = XElement.Load(reader);
			XNamespace ns = PATCH_NAMESPACE;
			return patch.Name == ns + "yang-patch"
				? (patch.Element(ns + "patch-id")!.Value, [.. patch.Elements(ns + "edit").Select(edit => new PatchEdit(
					edit.Element(ns + "edit-id")!.Value,
					edit.Element(ns + "operation")!.Value,
					edit.Element(ns + "target")!.Value,
					edit.Element(ns + "value") is { } value ? Data.FromXml(value.Elements(), null) : null))])
				: throw new RestConfRefusal(400, "invalid-value");
		}
		catch (XmlException)
		{
			throw new RestConfRefusal(400, "malformed-message");
		}
	}

	// RFC 8072 section 2.3: ok, or the errors of the edit that failed.
	private static HttpResponseMessage PatchStatus(int status, string patchId, string? editId, string? tag, bool xml)
	{
		if (xml)
		{
			XNamespace ns = PATCH_NAMESPACE;
			XElement outcome = editId is null
				? new(ns + "ok")
				: new(ns + "edit-status", new XElement(ns + "edit", new XElement(ns + "edit-id", editId),
					new XElement(ns + "errors", new XElement(ns + "error", new XElement(ns + "error-type", "application"), new XElement(ns + "error-tag", tag)))));
			return Body(status, new XElement(ns + "yang-patch-status", new XElement(ns + "patch-id", patchId), outcome).ToString(SaveOptions.DisableFormatting), XML);
		}

		JsonObject json = new() { ["patch-id"] = patchId };
		if (editId is null)
		{
			json["ok"] = new JsonArray((JsonNode?)null);
		}
		else
		{
			JsonObject error = new() { ["error-type"] = "application", ["error-tag"] = tag };
			json["edit-status"] = new JsonObject { ["edit"] = new JsonArray(new JsonObject { ["edit-id"] = editId, ["errors"] = new JsonObject { ["error"] = new JsonArray(error) } }) };
		}

		return Body(status, new JsonObject { ["ietf-yang-patch:yang-patch-status"] = json }.ToJsonString(), JSON);
	}
}
