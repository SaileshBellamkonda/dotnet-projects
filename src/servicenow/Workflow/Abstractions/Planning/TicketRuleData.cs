// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow.Planning;

/// <summary>
/// Builds the JSON that a comparison rule reads for a ticket.
/// </summary>
/// <remarks>
/// <para>
/// A ticket becomes one <see cref="JsonObject"/> that is built once and reused for every pair it takes part in: the matcher sets it into the pair, evaluates the rule, and removes it, which
/// clears its parent. A field with a dotted name (<c>cmdb_ci.name</c>) becomes a nested object, so a rule reads it as <c>primary.cmdb_ci.name</c>. The derived values sit under
/// <c>derived</c>, a name that no ticket field can use.
/// </para>
/// </remarks>
internal static class TicketRuleData
{
	/// <summary>
	/// Builds the JSON of one ticket.
	/// </summary>
	/// <param name="fields">The names of the fields to put in, in the order the provider returned them. A name that repeats is put in once.</param>
	/// <param name="record">The ticket as the provider returned it. A field that is missing reads as null.</param>
	/// <param name="derived">The derived values of the ticket, or <see langword="null"/> when there are none.</param>
	/// <returns>The ticket as a JSON object that has no parent.</returns>
	/// <exception cref="InvalidOperationException">A field name is both a field and the start of another field's dotted name, or a field is named <c>derived</c>.</exception>
	public static JsonObject CreateTicket(IEnumerable<string> fields, IReadOnlyDictionary<string, string?> record, IReadOnlyDictionary<string, string>? derived)
	{
		ArgumentNullException.ThrowIfNull(fields);
		ArgumentNullException.ThrowIfNull(record);

		JsonObject root = [];
		foreach (string field in fields)
		{
			Set(root, field, record.TryGetValue(field, out string? value) ? value : null);
		}

		if (derived is { Count: > 0 })
		{
			if (root.ContainsKey(ServiceNowWorkflowConstants.RULE_DATA_DERIVED))
			{
				throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"A ticket field cannot be named '{ServiceNowWorkflowConstants.RULE_DATA_DERIVED}', which holds the derived fields."));
			}

			JsonObject derivedNode = [];
			foreach ((string name, string value) in derived)
			{
				derivedNode[name] = JsonValue.Create(value);
			}

			root[ServiceNowWorkflowConstants.RULE_DATA_DERIVED] = derivedNode;
		}

		return root;
	}

	private static void Set(JsonObject root, string path, string? value)
	{
		string[] segments = path.Split('.');
		JsonObject current = root;
		for (int index = 0; index < segments.Length - 1; index++)
		{
			if (current.TryGetPropertyValue(segments[index], out JsonNode? existing))
			{
				current = existing as JsonObject ?? throw Conflict(path);
			}
			else
			{
				JsonObject child = [];
				current[segments[index]] = child;
				current = child;
			}
		}

		string leaf = segments[^1];
		if (current.TryGetPropertyValue(leaf, out JsonNode? present))
		{
			if (present is JsonObject)
			{
				throw Conflict(path);
			}

			// The same field twice: the first value stands.
			return;
		}

		current[leaf] = value is null ? null : JsonValue.Create(value);
	}

	private static InvalidOperationException Conflict(string path)
		=> new(string.Create(CultureInfo.InvariantCulture, $"The ticket field '{path}' is both a field and the start of another field's dotted name, so it cannot be read as one value."));
}
