// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.Teams.Internal;

/// <summary>Builds the card that shows a text as it is.</summary>
internal static class TeamsTextCard
{
	/// <summary>Builds the card.</summary>
	/// <param name="text">The text, which may be workflow data.</param>
	/// <returns>The Adaptive Card.</returns>
	/// <remarks>
	/// The text goes into text runs, which read no markdown, so it makes no link and needs no escaping. Each line is a block of its own, because a
	/// text run need not show line breaks.
	/// </remarks>
	public static JsonObject Create(string text)
	{
		JsonArray body = [];
		string spacing = "None";
		foreach (string line in text.ReplaceLineEndings("\n").Split('\n'))
		{
			// A text run without text is refused, so an empty line is space above the next one
			if (string.IsNullOrWhiteSpace(line))
			{
				spacing = "Medium";
				continue;
			}

			body.Add((JsonNode)new JsonObject
			{
				["type"] = "RichTextBlock",
				["spacing"] = spacing,
				["inlines"] = new JsonArray(new JsonObject { ["type"] = "TextRun", ["text"] = line }),
			});
			spacing = "None";
		}

		return new JsonObject
		{
			["$schema"] = "http://adaptivecards.io/schemas/adaptive-card.json",
			["type"] = "AdaptiveCard",
			["version"] = "1.4",
			["body"] = body,
		};
	}
}
