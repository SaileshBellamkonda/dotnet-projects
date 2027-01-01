// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;

namespace GoldBull.OpsRotaPlus.Ui.Services;

/// <summary>Reads JSON that a user typed.</summary>
internal static class JsonText
{
	/// <summary>Reads an optional JSON object: an empty text is none, and anything but one object is wrong.</summary>
	public static bool TryReadObject(string? text, out JsonObject? value)
	{
		value = null;

		if (string.IsNullOrWhiteSpace(text))
		{
			return true;
		}

		try
		{
			value = JsonNode.Parse(text) as JsonObject;

			// A name given twice shows only when the members are read.
			_ = value?.Count;
		}
		catch (Exception exception) when (exception is JsonException or ArgumentException)
		{
			value = null;
		}

		return value is not null;
	}
}
