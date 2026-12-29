// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Workflow.Api.Chat;

/// <summary>What an activity of the Bot Connector says about where it comes from.</summary>
/// <param name="ServiceUrl">The service address, or <see langword="null"/>.</param>
/// <param name="ChannelId">The channel, or <see langword="null"/>.</param>
/// <param name="TenantId">The tenant, or <see langword="null"/> when the activity names none or two different ones.</param>
/// <remarks>
/// The token proves that the Connector sent the request and for which service address, not the body. Every part is data a
/// user can influence.
/// </remarks>
internal sealed record TeamsChatActivity(string? ServiceUrl, string? ChannelId, string? TenantId)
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
			JsonElement root = document.RootElement;
			return root.ValueKind == JsonValueKind.Object
				? new TeamsChatActivity(Text(root, "serviceUrl"), Text(root, "channelId"), Tenant(root))
				: null;
		}
		catch (Exception exception) when (exception is JsonException or InvalidOperationException or ArgumentException)
		{
			// Not JSON, or a text with half a surrogate pair
			return null;
		}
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

	private static JsonElement? Member(JsonElement? element, string name)
		=> element is { ValueKind: JsonValueKind.Object } found && found.TryGetProperty(name, out JsonElement member) ? member : null;

	private static string? Text(JsonElement? element, string name)
		=> Member(element, name) is { ValueKind: JsonValueKind.String } member ? member.GetString() : null;
}
