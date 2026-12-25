// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// Reads what one custom field of a server holds. A selection may be answered as <c>{"value", "label"}</c> or as the value alone, and a multiple selection is a list of either.
/// </summary>
public static class InventoryCustomValue
{
	/// <summary>Reads the plain values of a custom field.</summary>
	/// <param name="value">The member as the server sent it.</param>
	/// <returns>
	/// One value for a text, a number, a flag or a selection, several for a multiple selection and none for a field that is not filled; <see langword="null"/> when the field holds something else,
	/// such as a reference to an object or text that is no string.
	/// </returns>
	public static IReadOnlyList<string>? Read(JsonElement value)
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

	/// <summary>Reads the port of a device from a custom field. The range of the number is checked with the whole entry, not here.</summary>
	/// <param name="value">The member as the server sent it.</param>
	/// <param name="port">The number, or <see langword="null"/> when the field is not filled or cannot be used.</param>
	/// <returns><see langword="false"/> when the field holds something that is no whole number without a sign.</returns>
	public static bool TryReadPort(JsonElement value, out int? port)
	{
		port = null;
		if (Read(value) is not { Count: <= 1 } values)
		{
			return false;
		}

		if (values.Count == 0)
		{
			return true;
		}

		if (!int.TryParse(values[0], NumberStyles.None, CultureInfo.InvariantCulture, out int number))
		{
			return false;
		}

		port = number;
		return true;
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
