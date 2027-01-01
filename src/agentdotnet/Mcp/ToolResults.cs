// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;

namespace GoldBull.AgentDotNet.Mcp;

/// <summary>
/// The one way a report leaves the server: as JSON whose strings have no secret and a bounded length.
/// </summary>
/// <remarks>
/// The services redact what they read, but not every value they pass on, so every string is redacted again here.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Constants of this repository are upper case.")]
internal static class ToolResults
{
	/// <summary>The most characters of one string of a result, before the note that says how many were cut.</summary>
	public const int MAX_TEXT = 4000;

	/// <summary>
	/// Writes a report as JSON.
	/// </summary>
	/// <param name="report">The report.</param>
	/// <param name="typeInfo">The serialization metadata of the report.</param>
	/// <param name="omitted">Properties to add that count what was left out; a count of zero is not written.</param>
	public static string ToJson<T>(T report, JsonTypeInfo<T> typeInfo, params ReadOnlySpan<(string Name, int Count)> omitted)
	{
		JsonNode node = JsonSerializer.SerializeToNode(report, typeInfo)!;
		foreach ((string name, int count) in omitted)
		{
			if (count > 0)
			{
				node.AsObject()[name] = count;
			}
		}

		return Clean(node)!.ToJsonString();
	}

	private static JsonNode? Clean(JsonNode? node)
	{
		switch (node)
		{
			case JsonObject properties:
				foreach (string name in properties.Select(static property => property.Key).ToArray())
				{
					Replace(properties[name], value => properties[name] = value);
				}

				return node;
			case JsonArray items:
				for (int index = 0; index < items.Count; index++)
				{
					Replace(items[index], value => items[index] = value);
				}

				return node;
			default:
				return node;
		}
	}

	private static void Replace(JsonNode? node, Action<JsonNode> set)
	{
		if (node is JsonValue value && value.GetValueKind() == JsonValueKind.String)
		{
			string text = value.GetValue<string>();
			string safe = Cut(SecretRedactor.Redact(text));
			if (safe != text)
			{
				set(JsonValue.Create(safe));
			}
		}
		else
		{
			_ = Clean(node);
		}
	}

	// Redacted before it is cut, so that a cut cannot split a secret from what marks it.
	private static string Cut(string text)
	{
		if (text.Length <= MAX_TEXT)
		{
			return text;
		}

		int end = char.IsHighSurrogate(text[MAX_TEXT - 1]) ? MAX_TEXT - 1 : MAX_TEXT;
		return string.Create(CultureInfo.InvariantCulture, $"{text[..end]}... ({text.Length - end} characters cut)");
	}
}
