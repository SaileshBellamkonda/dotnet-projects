// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using GoldBull.OpsRotaPlus.Alerts.Internal;

namespace GoldBull.OpsRotaPlus.Alerts;

/// <summary>Reads the webhook payload of Grafana alerting, version 1.</summary>
/// <remarks>
/// The source includes <c>orgId</c>, so that two organisations do not share an alert. <c>title</c> and <c>message</c>
/// become annotations unless the group has annotations of those names.
/// </remarks>
public static class GrafanaParser
{
	/// <summary>Reads one delivery.</summary>
	/// <param name="body">The body of the delivery.</param>
	/// <param name="source">The name of the source, usually the hook.</param>
	/// <returns>The signal, with its texts cleaned and capped.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="source"/> is <see langword="null"/> or white space.</exception>
	/// <exception cref="AlertParseException">Thrown when the body is not a version 1 payload.</exception>
	public static AlertSignalV1 Parse(JsonNode? body, string source)
	{
		AlertSignalV1 signal = EnvelopeParser.Parse(body, source, "1");
		JsonObject envelope = body!.AsObject();
		bool trimmed = signal.Trimmed;
		Dictionary<string, string> annotations = new(signal.Annotations, StringComparer.Ordinal);

		foreach (string field in (ReadOnlySpan<string>)["title", "message"])
		{
			if (envelope[field] is JsonValue value && value.GetValueKind() == JsonValueKind.String && !annotations.ContainsKey(field))
			{
				annotations[field] = PayloadText.Cut(PayloadText.Clean(Read(value)), PayloadReader.MAX_ANNOTATION_LENGTH, ref trimmed);
			}
		}

		string organisation = envelope["orgId"] is JsonValue id && id.GetValueKind() == JsonValueKind.Number
			? "/org/" + id.ToJsonString()
			: string.Empty;

		return signal with { Source = signal.Source + organisation, Annotations = annotations, Trimmed = trimmed };
	}

	private static string Read(JsonValue value)
	{
		try
		{
			return value.GetValue<string>();
		}
		catch (InvalidOperationException)
		{
			throw new AlertParseException("The body cannot be read.");
		}
	}
}
