// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Provides configuration options for Microsoft Teams integration in the OpsRotaPlus system.
/// </summary>
/// <remarks>
/// <para>
/// Microsoft's legacy Office 365 Connector incoming webhooks were fully decommissioned (May 2026); the supported
/// replacement is a Power Automate "Workflows" webhook - a per-channel URL an admin provisions in the Teams admin
/// center, not something this service can discover or create itself. <see cref="ChannelWebhookUrls"/> is therefore
/// a caller-maintained lookup from a logical channel identifier (the <c>teamsChannelId</c> callers pass to
/// <see cref="OpsRotaPlusTeamsNotificationService.SendTeamsMessageAsync"/>) to that provisioned URL.
/// </para>
/// <para>
/// <list type="bullet">
///   <item>All properties are validated using data annotations.</item>
///   <item>Webhook URLs should be stored securely using environment variables or secret management.</item>
/// </list>
/// </para>
/// </remarks>
/// <seealso href="https://learn.microsoft.com/en-us/microsoftteams/platform/webhooks-and-connectors/how-to/add-incoming-webhook"/>
public sealed class OpsRotaPlusTeamsOptions
{
	/// <summary>
	/// Gets or sets the mapping from a logical Teams channel identifier to its provisioned Workflows webhook URL.
	/// </summary>
	/// <value>
	/// An <see cref="IReadOnlyDictionary{TKey, TValue}"/> keyed by channel identifier, or <see langword="null"/> if not configured.
	/// </value>
	/// <remarks>
	/// Not annotated with <see cref="MinLengthAttribute"/> - it requires reflecting over <c>Count</c>, which is
	/// incompatible with this repo's <c>IsAotCompatible</c> build setting. An empty map is instead caught at first
	/// use: <see cref="OpsRotaPlusTeamsNotificationService.SendTeamsMessageAsync"/> throws a clear
	/// <see cref="InvalidOperationException"/> for any channel ID that fails to resolve.
	/// </remarks>
	/// <exception cref="ValidationException">Thrown if the value is <see langword="null"/> during validation.</exception>
	[Required]
	public IReadOnlyDictionary<string, string>? ChannelWebhookUrls { get; set; }
}
