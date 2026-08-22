// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Services;

/// <summary>Reads what was typed as the JSON input of a request.</summary>
internal static class JsonInput
{
	/// <summary>Reads a text as JSON; a blank text is no input.</summary>
	/// <param name="text">The text, or <see langword="null"/>.</param>
	/// <param name="input">The input, or <see langword="null"/> for a blank text or one that is not JSON.</param>
	/// <returns><see langword="false"/> when the text is not blank and not JSON.</returns>
	public static bool TryRead(string? text, out JsonElement? input)
	{
		input = null;

		if (string.IsNullOrWhiteSpace(text))
		{
			return true;
		}

		try
		{
			using JsonDocument document = JsonDocument.Parse(text);
			input = document.RootElement.Clone();
			return true;
		}
		catch (JsonException)
		{
			return false;
		}
	}
}
