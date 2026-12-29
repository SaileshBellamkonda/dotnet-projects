// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.Teams.Internal;

/// <summary>Builds cards that show texts as they are.</summary>
/// <remarks>
/// A text goes into text runs, which read no markdown, so it makes no link and needs no escaping. Each line is a block of its own, because a text
/// run need not show line breaks.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class TeamsTextCard
{
	/// <summary>The space between a block and the one above it that belongs to it.</summary>
	public const string CLOSE = "None";

	/// <summary>The space that sets a block apart from the one above it.</summary>
	public const string APART = "Medium";

	// Teams limits the size of a message, so the lines of a text past this many share a block
	private const int MAX_BLOCKS_PER_TEXT = 60;

	/// <summary>Builds the card that shows one text.</summary>
	/// <param name="text">The text, which may be workflow data.</param>
	/// <returns>The Adaptive Card.</returns>
	public static JsonObject Create(string text)
	{
		JsonArray body = [];
		AddLines(body, text, CLOSE);
		return Card(body);
	}

	/// <summary>Builds a card around its elements.</summary>
	/// <param name="body">The elements.</param>
	/// <param name="actions">What can be clicked, or <see langword="null"/> for nothing.</param>
	/// <returns>The Adaptive Card.</returns>
	public static JsonObject Card(JsonArray body, JsonArray? actions = null)
	{
		JsonObject card = new()
		{
			["$schema"] = "http://adaptivecards.io/schemas/adaptive-card.json",
			["type"] = "AdaptiveCard",
			["version"] = "1.4",
			["body"] = body,
		};
		if (actions is not null)
		{
			card["actions"] = actions;
		}

		return card;
	}

	/// <summary>Adds the blocks of a text to the elements of a card.</summary>
	/// <param name="body">The elements.</param>
	/// <param name="text">The text.</param>
	/// <param name="spacing">The space above the first block.</param>
	public static void AddLines(JsonArray body, string text, string spacing)
	{
		string[] lines = text.ReplaceLineEndings("\n").Split('\n');
		int blocks = 0;
		for (int index = 0; index < lines.Length; index++)
		{
			// A text run without text is refused, so an empty line is space above the next one
			if (string.IsNullOrWhiteSpace(lines[index]))
			{
				spacing = blocks == 0 ? spacing : APART;
				continue;
			}

			bool last = blocks == MAX_BLOCKS_PER_TEXT - 1;
			string line = last ? string.Join(' ', lines[index..].Where(static rest => !string.IsNullOrWhiteSpace(rest))) : lines[index];
			body.Add((JsonNode)Block(line, spacing));
			if (last)
			{
				return;
			}

			blocks++;
			spacing = CLOSE;
		}
	}

	/// <summary>Builds the block of one line.</summary>
	/// <param name="text">The line, which may not be empty.</param>
	/// <param name="spacing">The space above the block.</param>
	/// <param name="heading">Whether the line is the heading of the card.</param>
	/// <returns>The block.</returns>
	public static JsonObject Block(string text, string spacing, bool heading = false)
	{
		JsonObject run = new() { ["type"] = "TextRun", ["text"] = text };
		if (heading)
		{
			run["weight"] = "Bolder";
			run["size"] = "Medium";
		}

		return new JsonObject { ["type"] = "RichTextBlock", ["spacing"] = spacing, ["inlines"] = new JsonArray(run) };
	}
}
