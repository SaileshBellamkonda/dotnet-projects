// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.NetTiller.Inventory.NetBox;

/// <summary>
/// The plain values of one custom field. NetBox 4.7 answers a selection as <c>{"value", "label"}</c> and older releases as the value alone; a multiple selection is a list of either.
/// </summary>
internal static class NetBoxCustomValue
{
	// One value for a text, a number, a flag or a selection, several for a multiple selection and none for a field that is not filled.
	// Null when the field holds something else, such as a reference to an object or text that is no string.
	internal static IReadOnlyList<string>? Read(JsonElement value)
	{
		if (value.ValueKind != JsonValueKind.Array)
		{
			if (value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
			{
				return [];
			}

			return Single(value) is { } one ? (one.Length == 0 ? [] : [one]) : null;
		}

		List<string> values = [];
		foreach (JsonElement item in value.EnumerateArray())
		{
			if (Single(item) is not { } one)
			{
				return null;
			}

			if (one.Length > 0)
			{
				values.Add(one);
			}
		}

		return values;
	}

	private static string? Single(JsonElement value)
	{
		if (value.ValueKind == JsonValueKind.Object)
		{
			if (!value.TryGetProperty("label", out _) || !value.TryGetProperty("value", out JsonElement chosen) || chosen.ValueKind == JsonValueKind.Object)
			{
				return null;
			}

			value = chosen;
		}

		try
		{
			return value.ValueKind switch
			{
				JsonValueKind.String => value.GetString(),
				JsonValueKind.Number => value.GetRawText(),
				JsonValueKind.True => "true",
				JsonValueKind.False => "false",
				_ => null,
			};
		}
		catch (InvalidOperationException)
		{
			// An escaped half of a surrogate pair passes the parser and makes no string.
			return null;
		}
	}
}
