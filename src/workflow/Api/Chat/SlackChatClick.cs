// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;

using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Primitives;

namespace GoldBull.Workflow.Api.Chat;

/// <summary>A click on a button of an approval card, as a Slack interaction request tells it.</summary>
/// <param name="UserId">The user who clicked; empty when the request names none.</param>
/// <param name="UserTeamId">The workspace of that user; empty when the request names none.</param>
/// <param name="InstalledTeamId">The workspace the app is installed in; empty when the request names none.</param>
/// <param name="Card">The value of the button.</param>
/// <param name="Reason">What was typed into the reason input, or <see langword="null"/>.</param>
/// <param name="ResponseUrl">Where Slack takes answers to this click, or <see langword="null"/> when that is no address.</param>
/// <param name="Blocks">The blocks of the clicked message, or <see langword="null"/>.</param>
/// <remarks>Every part is data a user or an app can influence: the signature only proves that Slack sent it.</remarks>
internal sealed record SlackChatClick(
	string UserId,
	string UserTeamId,
	string InstalledTeamId,
	WorkflowChatCardValue Card,
	string? Reason,
	Uri? ResponseUrl,
	JsonElement? Blocks)
{
	// A repeated member would let two readers see two different values
	private static readonly JsonDocumentOptions _strict = new() { AllowDuplicateProperties = false };

	/// <summary>Reads the click a request body holds.</summary>
	/// <param name="body">The body, whose signature was verified: a form with the field <c>payload</c>.</param>
	/// <returns>
	/// The click, or <see langword="null"/> for anything else: another kind of interaction, an action that is no button of
	/// an approval card, a button whose value is no card value or decides another thing than the button.
	/// </returns>
	public static SlackChatClick? Read(ReadOnlySpan<byte> body)
	{
		if (!QueryHelpers.ParseQuery(Encoding.UTF8.GetString(body)).TryGetValue("payload", out StringValues payload) || payload.Count != 1)
		{
			return null;
		}

		try
		{
			using JsonDocument document = JsonDocument.Parse(payload[0]!, _strict);
			return Read(document.RootElement);
		}
		catch (Exception exception) when (exception is JsonException or InvalidOperationException or ArgumentException)
		{
			// Not JSON, or a text with half a surrogate pair
			return null;
		}
	}

	private static SlackChatClick? Read(JsonElement root)
	{
		if (Text(root, "type") is not "block_actions"
			|| Member(root, "actions") is not { ValueKind: JsonValueKind.Array } actions
			|| actions.GetArrayLength() != 1)
		{
			return null;
		}

		ApprovalDecision? button = Text(actions[0], "action_id") switch
		{
			WorkflowSlackCardIds.APPROVE_ACTION => ApprovalDecision.Approve,
			WorkflowSlackCardIds.DENY_ACTION => ApprovalDecision.Deny,
			_ => null,
		};
		if (button is null || !WorkflowChatCardValue.TryParse(Text(actions[0], "value"), out WorkflowChatCardValue? card) || card.Decision != button)
		{
			return null;
		}

		JsonElement? user = Member(root, "user");
		JsonElement? reason = Member(Member(Member(Member(root, "state"), "values"), WorkflowSlackCardIds.REASON_BLOCK), WorkflowSlackCardIds.REASON_ACTION);
		JsonElement? blocks = Member(Member(root, "message"), "blocks");

		return new SlackChatClick(
			Text(user, "id") ?? string.Empty,
			Text(user, "team_id") ?? string.Empty,
			Text(Member(root, "team"), "id") ?? string.Empty,
			card,
			Text(reason, "value"),
			Uri.TryCreate(Text(root, "response_url"), UriKind.Absolute, out Uri? address) ? address : null,
			blocks is { ValueKind: JsonValueKind.Array } ? blocks.Value.Clone() : null);
	}

	private static JsonElement? Member(JsonElement? element, string name)
		=> element is { ValueKind: JsonValueKind.Object } found && found.TryGetProperty(name, out JsonElement member) ? member : null;

	private static string? Text(JsonElement? element, string name)
		=> Member(element, name) is { ValueKind: JsonValueKind.String } member ? member.GetString() : null;
}
