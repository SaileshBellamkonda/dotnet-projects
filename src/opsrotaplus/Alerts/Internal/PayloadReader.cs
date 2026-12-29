// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text.Json;

namespace GoldBull.OpsRotaPlus.Alerts.Internal;

// Reads single values of a body; every method answers null or nothing for a value of another kind.
internal static class PayloadReader
{
	public const int MAX_ENTRIES = 128;

	public const int MAX_NAME_LENGTH = 200;

	public const int MAX_LABEL_LENGTH = 1024;

	public const int MAX_ANNOTATION_LENGTH = 4096;

	private const int MAX_URL_LENGTH = 2048;

	public static string? Text(JsonNode? node)
		=> node is JsonValue value && value.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : null;

	public static string? Scalar(JsonNode? node)
		=> node?.GetValueKind() switch
		{
			JsonValueKind.String => node.GetValue<string>(),
			JsonValueKind.Number => node.ToJsonString(),
			JsonValueKind.True => "true",
			JsonValueKind.False => "false",
			_ => null
		};

	public static void Add(Dictionary<string, string> target, string name, string value, int length, ref bool trimmed)
	{
		string key = PayloadText.Cut(PayloadText.Clean(name), MAX_NAME_LENGTH, ref trimmed);

		if (key.Length == 0 || target.ContainsKey(key))
		{
			return;
		}

		if (target.Count >= MAX_ENTRIES)
		{
			trimmed = true;
			return;
		}

		target.Add(key, PayloadText.Cut(PayloadText.Clean(value), length, ref trimmed));
	}

	public static DateTimeOffset? Time(string? value)
	{
		// The parser would also take a time of day alone and put today's date in front of it.
		if (value is not { Length: >= 10 } || value[4] != '-')
		{
			return null;
		}

		// A sender writes the first year for a time that is not set.
		return DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTimeOffset time) && time.Year > 1
			? time
			: null;
	}

	public static string? WebAddress(string? value)
		=> value is { Length: > 0 and <= MAX_URL_LENGTH }
			&& !value.Any(char.IsControl)
			&& Uri.TryCreate(value, UriKind.Absolute, out Uri? address)
			&& (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps)
				? value
				: null;
}
