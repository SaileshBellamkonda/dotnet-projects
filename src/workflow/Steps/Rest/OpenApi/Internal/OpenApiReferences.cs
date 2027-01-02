// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.Rest.OpenApi.Internal;

/// <summary>Makes every <c>$ref</c> of a document safe for the reader before it sees it.</summary>
/// <remarks>
/// The reader looks a reference up by the section it is used in and by its last part, whatever the text says, and follows
/// a reference to a reference by recursion. So only <c>#/components/{section}/{name}</c> is left for it, between two
/// components only within one section, and no loop or long chain. Every other reference is replaced by one to nothing.
/// </remarks>
internal static class OpenApiReferences
{
	private const int MAX_CHAIN = 32;

	// The reader builds the address of a reference again at every use of it, which a long name makes costly.
	private const int MAX_REFERENCE = 512;

	private const string NOTHING = "#/x-unresolved";

	// These change what a reference means, and nothing they say is taken into a definition.
	private static readonly string[] _identifiers = ["$id", "$anchor", "$schema", "$dynamicRef", "$dynamicAnchor", "$recursiveRef", "$recursiveAnchor"];

	public static void Neutralize(JsonObject document, OpenApiReport report)
	{
		List<JsonObject> references = [];
		Collect(document, references);

		// The components that are themselves a reference, with their section.
		Dictionary<JsonObject, string> entries = new(ReferenceEqualityComparer.Instance);
		foreach ((string section, JsonNode? members) in document["components"] as JsonObject ?? [])
		{
			foreach ((_, JsonNode? member) in members as JsonObject ?? [])
			{
				if (member is JsonObject entry)
				{
					entries[entry] = section;
				}
			}
		}

		// Judged against the document as it is, and changed only afterwards.
		// The filter keeps only the entries with a problem.
		List<(JsonObject Holder, string Problem)> refused = [.. references
			.Select(holder => (Holder: holder, Problem: Problem(document, entries, holder)))
			.Where(found => found.Problem is not null)
			.Select(found => (found.Holder, found.Problem!))];
		foreach ((JsonObject holder, string problem) in refused)
		{
			holder["$ref"] = NOTHING;
			report.Warn(problem);
		}
	}

	private static void Collect(JsonNode? node, List<JsonObject> references)
	{
		if (node is JsonObject members)
		{
			foreach (string identifier in _identifiers)
			{
				// An object of that name is a property that is called so.
				if (members.TryGetPropertyValue(identifier, out JsonNode? value) && value is JsonValue)
				{
					_ = members.Remove(identifier);
				}
			}

			if (Reference(members) is not null)
			{
				references.Add(members);
			}

			foreach ((_, JsonNode? member) in members)
			{
				Collect(member, references);
			}
		}
		else if (node is JsonArray items)
		{
			foreach (JsonNode? item in items)
			{
				Collect(item, references);
			}
		}
	}

	private static string? Reference(JsonObject holder)
		=> holder.TryGetPropertyValue("$ref", out JsonNode? value) && value?.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : null;

	private static string? Problem(JsonObject document, Dictionary<JsonObject, string> entries, JsonObject holder)
	{
		HashSet<JsonObject> seen = new(ReferenceEqualityComparer.Instance) { holder };
		JsonObject current = holder;
		while (Reference(current) is { } reference)
		{
			if (!reference.StartsWith('#'))
			{
				return "a reference that leaves the document is not followed.";
			}

			if (reference.Length > MAX_REFERENCE)
			{
				return "a reference longer than 512 characters is not followed.";
			}

			string[] parts = reference.Split('/');
			if (parts is not ["#", "components", string section, string name]
				|| name.AsSpan().IndexOfAny('~', '%') >= 0
				|| (entries.TryGetValue(current, out string? own) && own != section)
				|| (document["components"] as JsonObject)?[section] is not JsonObject members
				|| members[name] is not JsonObject target)
			{
				return "a reference that is not to a component of the document, '#/components/{section}/{name}', is not followed.";
			}

			if (!seen.Add(target) || seen.Count > MAX_CHAIN)
			{
				return "a reference cycle, or a chain of more than 32 references, is not followed.";
			}

			current = target;
		}

		return null;
	}
}
