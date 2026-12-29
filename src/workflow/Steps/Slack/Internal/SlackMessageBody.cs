// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.Slack.Internal;

/// <summary>The body of <c>chat.postMessage</c> and of <c>chat.update</c>; a <see langword="null"/> member is left out.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed record SlackMessageBody
{
	// chat.update reads names in the text as mentions unless it is told not to; "none" also asks for no links made from addresses
	private const string NO_PARSING = "none";

	/// <summary>Gets the channel.</summary>
	/// <value>The id or the name.</value>
	public required string Channel { get; init; }

	/// <summary>Gets the text.</summary>
	/// <value>The text, already escaped.</value>
	public required string Text { get; init; }

	/// <summary>Gets the timestamp of the message that is changed.</summary>
	/// <value>The timestamp, for an update only.</value>
	public string? Ts { get; init; }

	/// <summary>Gets the blocks.</summary>
	/// <value>The blocks as they are sent.</value>
	public JsonArray? Blocks { get; init; }

	/// <summary>Gets the timestamp of the message that is answered.</summary>
	/// <value>The timestamp, for a reply in a thread only.</value>
	public string? ThreadTs { get; init; }

	/// <summary>Gets how Slack treats names and addresses in the text.</summary>
	/// <value>Always <c>none</c>.</value>
	public string Parse { get; init; } = NO_PARSING;

	/// <summary>Gets whether Slack formats the text.</summary>
	/// <value><see langword="false"/> for a post; an update cannot say it.</value>
	public bool? Mrkdwn { get; init; }

	/// <summary>Gets whether Slack shows a preview of a page that the text links to.</summary>
	/// <value><see langword="false"/> for a post; an update cannot say it.</value>
	public bool? UnfurlLinks { get; init; }

	/// <summary>Gets whether Slack shows a preview of media that the text links to.</summary>
	/// <value><see langword="false"/> for a post; an update cannot say it.</value>
	public bool? UnfurlMedia { get; init; }

	/// <summary>Makes the body of a new message, which Slack neither formats nor previews.</summary>
	/// <param name="channel">The channel.</param>
	/// <param name="text">The text, already escaped.</param>
	/// <param name="blocks">The blocks, or <see langword="null"/> for none.</param>
	/// <param name="threadTs">The timestamp of the message that is answered, or <see langword="null"/>.</param>
	/// <returns>The body.</returns>
	public static SlackMessageBody Post(string channel, string text, JsonArray? blocks, string? threadTs) => new()
	{
		Channel = channel,
		Text = text,
		Blocks = blocks,
		ThreadTs = threadTs,
		Mrkdwn = false,
		UnfurlLinks = false,
		UnfurlMedia = false,
	};

	/// <summary>Makes the body that changes a message.</summary>
	/// <param name="channel">The id of the channel.</param>
	/// <param name="ts">The timestamp of the message.</param>
	/// <param name="text">The text, already escaped.</param>
	/// <param name="blocks">The blocks, or <see langword="null"/> for none.</param>
	/// <returns>The body.</returns>
	public static SlackMessageBody Update(string channel, string ts, string text, JsonArray? blocks) => new()
	{
		Channel = channel,
		Ts = ts,
		Text = text,
		Blocks = blocks,
	};
}
