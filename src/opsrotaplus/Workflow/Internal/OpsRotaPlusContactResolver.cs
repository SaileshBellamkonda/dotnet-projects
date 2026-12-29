// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;

namespace GoldBull.OpsRotaPlus.Workflow.Internal;

/// <summary>
/// Implements <see cref="IOpsRotaPlusContactResolver"/> over the users and groups of the data operations.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by dependency injection.")]
internal sealed class OpsRotaPlusContactResolver(IOpsRotaPlusDataOperations data) : IOpsRotaPlusContactResolver
{
	private const int MAX_CONNECTION_NAME_LENGTH = 64;

	/// <inheritdoc/>
	public async Task<string?> ResolveUserAddressAsync(Guid userId, NotificationType channel, CancellationToken cancellationToken = default)
	{
		User? user = await data.GetUserByIdAsync(userId, cancellationToken).ConfigureAwait(false);
		if (user is not { IsActive: true })
		{
			return null;
		}

		return channel switch
		{
			NotificationType.Email => NotBlank(user.Email),
			NotificationType.Sms or NotificationType.PhoneCall => NotBlank(user.Phone),
			NotificationType.PushNotification => FromMetadata(user.Metadata, "pushRecipientId"),
			_ => SharedAddress(user.Metadata, channel),
		};
	}

	/// <inheritdoc/>
	public async Task<string?> ResolveGroupAddressAsync(Guid groupId, NotificationType channel, CancellationToken cancellationToken = default)
	{
		Group? group = await data.GetGroupByIdAsync(groupId, cancellationToken).ConfigureAwait(false);
		return group is { IsActive: true } ? SharedAddress(group.Metadata, channel) : null;
	}

	// The channels for which a group can have an address as well as a user.
	private static string? SharedAddress(JsonNode metadata, NotificationType channel) => channel switch
	{
		NotificationType.Slack => FromMetadata(metadata, "slackChannelId"),
		NotificationType.MicrosoftTeams => FromMetadata(metadata, "teamsChannelKey"),
		NotificationType.Webhook => FromMetadata(metadata, "webhookConnection") is { } name && IsConnectionName(name) ? name : null,
		_ => null,
	};

	private static string? FromMetadata(JsonNode metadata, string key)
		=> metadata is JsonObject values && values[key] is JsonValue value && value.GetValueKind() == JsonValueKind.String
			? NotBlank(value.GetValue<string>())
			: null;

	private static string? NotBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

	// The rule of ConnectionDefinition.Name, which is not public. It also keeps a URL from being taken for a name.
	internal static bool IsConnectionName(string name)
		=> name.Length <= MAX_CONNECTION_NAME_LENGTH && name.All(static c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-');
}
