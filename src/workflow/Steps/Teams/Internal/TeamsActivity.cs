// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.Teams.Internal;

/// <summary>
/// The body of a message, to the Bot Connector service and to a Workflows webhook; a <see langword="null"/> member is left out.
/// </summary>
/// <param name="Type">Always <c>message</c>.</param>
/// <param name="Text">The text, for a message of a bot that has one.</param>
/// <param name="TextFormat">How Teams reads the text.</param>
/// <param name="Attachments">The cards.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed record TeamsActivity(string Type, string? Text = null, string? TextFormat = null, TeamsAttachment[]? Attachments = null)
{
	private const string MESSAGE = "message";

	// Text of a workflow is shown as it is, without formatting and without links made from addresses
	private const string PLAIN = "plain";

	private const string CARD_TYPE = "application/vnd.microsoft.card.adaptive";

	/// <summary>Makes the message of a bot.</summary>
	/// <param name="text">The text, which may be empty when there is a card.</param>
	/// <param name="card">The Adaptive Card, or <see langword="null"/> for none.</param>
	/// <returns>The message.</returns>
	/// <exception cref="ArgumentException">Thrown when there is neither a text nor a card.</exception>
	public static TeamsActivity OfBot(string text, JsonObject? card)
	{
		bool silent = string.IsNullOrEmpty(text);
		return silent && card is null
			? throw new ArgumentException("A message takes a text, a card or both.")
			: new TeamsActivity(MESSAGE, silent ? null : text, silent ? null : PLAIN, card is null ? null : [new TeamsAttachment(CARD_TYPE, card)]);
	}

	/// <summary>Makes the message of a webhook, which is a card.</summary>
	/// <param name="card">The Adaptive Card.</param>
	/// <returns>The message.</returns>
	public static TeamsActivity OfWebhook(JsonObject card) => new(MESSAGE, Attachments: [new TeamsAttachment(CARD_TYPE, card)]);
}
