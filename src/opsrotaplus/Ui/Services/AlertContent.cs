// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Json.Nodes;

namespace GoldBull.OpsRotaPlus.Ui.Services;

/// <summary>Reads what a monitoring system put into an alert. All of it is untrusted and shown as text.</summary>
internal static class AlertContent
{
	public const string RESOLVED = "Resolved";

	public const string ACKNOWLEDGED = "Acknowledged";

	/// <summary>Gets the name of an alert: its alert name, else its summary, else its key.</summary>
	public static string Title(AlertResponse alert)
		=> Member(alert.Data, "labels", "alertname") ?? Member(alert.Data, "annotations", "summary") ?? alert.DedupKey;

	/// <summary>Gets the members of an object as names and texts.</summary>
	public static IReadOnlyList<KeyValuePair<string, string>> Pairs(JsonNode? node)
		=> node is JsonObject members ? [.. members.Select(static member => KeyValuePair.Create(member.Key, Text(member.Value)))] : [];

	public static string Text(JsonNode? node) => node switch
	{
		null => string.Empty,
		JsonValue value when value.TryGetValue(out string? text) => text,
		_ => node.ToJsonString(),
	};

	/// <summary>Gets whether a text may be the address of a link: only an absolute http or https address may.</summary>
	public static bool IsWebLink(string text)
		=> (text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || text.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
			&& Uri.TryCreate(text, UriKind.Absolute, out _);

	public static UiTone SeverityTone(string severity) => severity switch
	{
		"Critical" or "High" => UiTone.Error,
		"Medium" => UiTone.Warning,
		_ => UiTone.Info,
	};

	public static UiTone StatusTone(string status) => status switch
	{
		RESOLVED => UiTone.Success,
		ACKNOWLEDGED => UiTone.Primary,
		_ => UiTone.Warning,
	};

	/// <summary>Turns the name of a kind of history entry, such as <c>SeverityRaised</c>, into words.</summary>
	public static string Words(string name)
	{
		StringBuilder words = new(name.Length + 4);

		foreach (char letter in name)
		{
			if (char.IsUpper(letter) && words.Length > 0)
			{
				words.Append(' ').Append(char.ToLowerInvariant(letter));
			}
			else
			{
				words.Append(letter);
			}
		}

		return words.ToString();
	}

	/// <summary>Gets an instant of the API, which is in UTC, as the kit takes it.</summary>
	public static DateTimeOffset? Instant(DateTime? utc)
		=> utc is { } value ? new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc)) : null;

	private static string? Member(JsonNode? data, string group, string name)
	{
		string text = Text(((data as JsonObject)?[group] as JsonObject)?[name]);
		return string.IsNullOrWhiteSpace(text) ? null : text;
	}
}
