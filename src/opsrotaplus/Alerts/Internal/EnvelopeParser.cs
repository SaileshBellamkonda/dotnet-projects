// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.OpsRotaPlus.Alerts.Internal;

// The webhook envelope that Alertmanager and Grafana share; only the version differs.
internal static class EnvelopeParser
{
	private const int MAX_MEMBERS = 500;

	private const int MAX_FINGERPRINT_LENGTH = 256;

	public static AlertSignalV1 Parse(JsonNode? body, string source, string version)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(source);

		try
		{
			return Read(body as JsonObject ?? throw new AlertParseException("The body is not a JSON object."), source, version);
		}
		catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
		{
			// A name that occurs twice, or an escape that is half a character. The cause quotes the body.
			throw new AlertParseException("The body cannot be read.");
		}
	}

	private static AlertSignalV1 Read(JsonObject body, string source, string version)
	{
		if (Required(body, "version") != version)
		{
			throw new AlertParseException($"The field version is not \"{version}\".");
		}

		bool trimmed = false;
		string groupKey = PayloadText.Key(PayloadText.Clean(Required(body, "groupKey")), ref trimmed);
		AlertSignalStatusV1 status = Status(Required(body, "status"))
			?? throw new AlertParseException("The field status is neither firing nor resolved.");

		if (body["alerts"] is not JsonArray { Count: > 0 } alerts || alerts.Any(alert => alert is not JsonObject))
		{
			throw new AlertParseException("The field alerts is not a list of alerts.");
		}

		IEnumerable<JsonObject> kept = alerts.Cast<JsonObject>();
		if (alerts.Count > MAX_MEMBERS)
		{
			// A firing alert that is cut pages nobody, so the resolved ones go first.
			kept = kept.OrderBy(alert => Status(PayloadReader.Text(alert["status"])) ?? status).Take(MAX_MEMBERS);
		}

		List<AlertSignalMemberV1> members = [];
		foreach (JsonObject alert in kept)
		{
			members.Add(Member(alert, status, ref trimmed));
		}

		long cut = alerts.Count - members.Count;
		if (body["truncatedAlerts"] is JsonValue count && count.GetValueKind() == JsonValueKind.Number
			&& int.TryParse(count.ToJsonString(), out int reported) && reported > 0)
		{
			cut += reported;
		}

		return new AlertSignalV1
		{
			Source = source,
			GroupKey = groupKey,
			Status = status,
			Labels = Map(body["commonLabels"], PayloadReader.MAX_LABEL_LENGTH, ref trimmed),
			Annotations = Map(body["commonAnnotations"], PayloadReader.MAX_ANNOTATION_LENGTH, ref trimmed),
			Members = members,
			TruncatedCount = (int)Math.Min(cut, int.MaxValue),
			Trimmed = trimmed
		};
	}

	private static AlertSignalMemberV1 Member(JsonObject alert, AlertSignalStatusV1 groupStatus, ref bool trimmed)
	{
		string? fingerprint = PayloadReader.Text(alert["fingerprint"]) is { Length: > 0 } value
			? PayloadText.Cut(PayloadText.Clean(value), MAX_FINGERPRINT_LENGTH, ref trimmed)
			: null;

		return new AlertSignalMemberV1
		{
			Fingerprint = fingerprint,
			Status = Status(PayloadReader.Text(alert["status"])) ?? groupStatus,
			Labels = Map(alert["labels"], PayloadReader.MAX_LABEL_LENGTH, ref trimmed),
			Annotations = Map(alert["annotations"], PayloadReader.MAX_ANNOTATION_LENGTH, ref trimmed),
			StartsAt = PayloadReader.Time(PayloadReader.Text(alert["startsAt"])),
			EndsAt = PayloadReader.Time(PayloadReader.Text(alert["endsAt"])),
			GeneratorUrl = PayloadReader.WebAddress(PayloadReader.Text(alert["generatorURL"]))
		};
	}

	private static Dictionary<string, string> Map(JsonNode? node, int length, ref bool trimmed)
	{
		Dictionary<string, string> result = new(StringComparer.Ordinal);

		foreach ((string name, JsonNode? value) in node as JsonObject ?? [])
		{
			if (PayloadReader.Text(value) is { } text)
			{
				PayloadReader.Add(result, name, text, length, ref trimmed);
			}
		}

		return result;
	}

	private static string Required(JsonObject body, string field)
		=> PayloadReader.Text(body[field]) is { Length: > 0 } value
			? value
			: throw new AlertParseException($"The field {field} is missing or is not a text.");

	private static AlertSignalStatusV1? Status(string? value)
		=> value switch
		{
			"firing" => AlertSignalStatusV1.Firing,
			"resolved" => AlertSignalStatusV1.Resolved,
			_ => null
		};
}
