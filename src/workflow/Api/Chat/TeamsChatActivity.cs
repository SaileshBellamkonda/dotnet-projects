// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Workflow.Api.Chat;

/// <summary>An activity of the Bot Connector, as far as the Teams callback reads it.</summary>
/// <param name="ServiceUrl">The service address, or <see langword="null"/>.</param>
/// <param name="ChannelId">The channel, or <see langword="null"/>.</param>
/// <param name="TenantId">The tenant, or <see langword="null"/> when the activity names none or two different ones.</param>
/// <param name="UserId">The Microsoft Entra ID object id of the sender as Teams names it; empty when the activity has none.</param>
/// <param name="ConversationId">The conversation, or <see langword="null"/>.</param>
/// <param name="IsInstall">Whether it tells that the app was installed in the conversation.</param>
/// <param name="IsCardAction">Whether it is the invoke <c>adaptiveCard/action</c>, an action of a card.</param>
/// <param name="Click">The button of an approval card that was clicked, or <see langword="null"/> for any other action.</param>
/// <remarks>
/// The token proves that the Connector sent the request and for which service address, not the body. Every part is data a
/// user can influence.
/// </remarks>
internal sealed record TeamsChatActivity(
	string? ServiceUrl,
	string? ChannelId,
	string? TenantId,
	string UserId,
	string? ConversationId,
	bool IsInstall,
	bool IsCardAction,
	TeamsChatClick? Click)
{
	// A repeated member would let two readers see two different values
	private static readonly JsonDocumentOptions _strict = new() { AllowDuplicateProperties = false };

	/// <summary>Reads the activity a request body holds.</summary>
	/// <param name="body">The body.</param>
	/// <returns>The activity, or <see langword="null"/> when the body is no JSON object.</returns>
	public static TeamsChatActivity? Read(ReadOnlyMemory<byte> body)
	{
		try
		{
			using JsonDocument document = JsonDocument.Parse(body, _strict);
			return document.RootElement.ValueKind == JsonValueKind.Object ? Read(document.RootElement) : null;
		}
		catch (Exception exception) when (exception is JsonException or InvalidOperationException or ArgumentException)
		{
			// Not JSON, or a text with half a surrogate pair
			return null;
		}
	}

	private static TeamsChatActivity Read(JsonElement root)
	{
		string? type = Text(root, "type");
		bool isCardAction = type is "invoke" && Text(root, "name") is "adaptiveCard/action";
		return new TeamsChatActivity(
			Text(root, "serviceUrl"),
			Text(root, "channelId"),
			Tenant(root),
			Text(Member(root, "from"), "aadObjectId") ?? string.Empty,
			Text(Member(root, "conversation"), "id"),
			type is "installationUpdate" && Text(root, "action") is "add" or "add-upgrade",
			isCardAction,
			isCardAction ? TeamsChatClick.Read(Member(root, "value")) : null);
	}

	// Teams names the tenant in up to three places. In a shared channel they could name different ones, and which of them is
	// the sender's is documented nowhere, so every one that is there has to say the same.
	private static string? Tenant(JsonElement root)
	{
		string? tenant = null;
		foreach (JsonElement? named in (JsonElement?[])
			[
				Member(Member(Member(root, "channelData"), "tenant"), "id"),
				Member(Member(root, "conversation"), "tenantId"),
				Member(Member(root, "from"), "tenantId"),
			])
		{
			if (named is null or { ValueKind: JsonValueKind.Null })
			{
				continue;
			}

			string? value = named is { ValueKind: JsonValueKind.String } text ? text.GetString() : null;
			if (string.IsNullOrWhiteSpace(value) || (tenant is not null && !string.Equals(tenant, value, StringComparison.OrdinalIgnoreCase)))
			{
				return null;
			}

			tenant = value;
		}

		return tenant;
	}

	/// <summary>Gets a member of a JSON object.</summary>
	/// <param name="element">The element, which may be anything or nothing.</param>
	/// <param name="name">The name of the member.</param>
	/// <returns>The member, or <see langword="null"/> when the element is no object or has none of that name.</returns>
	internal static JsonElement? Member(JsonElement? element, string name)
		=> element is { ValueKind: JsonValueKind.Object } found && found.TryGetProperty(name, out JsonElement member) ? member : null;

	/// <summary>Gets a member of a JSON object that is a string.</summary>
	/// <param name="element">The element, which may be anything or nothing.</param>
	/// <param name="name">The name of the member.</param>
	/// <returns>The string, or <see langword="null"/> when there is no such member or it is no string.</returns>
	internal static string? Text(JsonElement? element, string name)
		=> Member(element, name) is { ValueKind: JsonValueKind.String } member ? member.GetString() : null;
}
