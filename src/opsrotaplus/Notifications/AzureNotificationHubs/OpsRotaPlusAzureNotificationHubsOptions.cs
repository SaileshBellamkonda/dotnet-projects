// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Provides configuration options for Azure Notification Hubs integration in the OpsRotaPlus system.
/// </summary>
/// <remarks>
/// <para>
/// Azure Notification Hubs fans a single send out to whichever platform-specific service (FCM, APNs, WNS, ...)
/// the recipient's device registered with, using a <c>tag</c> supplied at registration time - a template
/// notification sent to that tag is rendered per-platform by each device's own registered template. This is why
/// <see cref="OpsRotaPlusPushNotificationService"/> needs no platform-specific configuration of its own.
/// </para>
/// <para>
/// <list type="bullet">
///   <item>All properties are validated using data annotations.</item>
///   <item>The connection string should be stored securely using environment variables or secret management.</item>
/// </list>
/// </para>
/// </remarks>
/// <seealso href="https://learn.microsoft.com/en-us/azure/notification-hubs/notification-hubs-push-notification-overview"/>
public sealed class OpsRotaPlusAzureNotificationHubsOptions
{
	/// <summary>
	/// Gets or sets the Azure Notification Hubs connection string used for authentication.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the connection string, or <see langword="null"/> if not configured.
	/// </value>
	/// <remarks>
	/// <para>
	/// Must carry at least the <c>Send</c> permission. Retrieve from the Azure portal's notification hub access
	/// policies.
	/// </para>
	/// <para>
	/// <b>Security:</b> Treat as a secret; retrieve from secure configuration sources.
	/// </para>
	/// </remarks>
	/// <exception cref="ValidationException">Thrown if the value is <see langword="null"/> or empty during validation.</exception>
	[Required]
	public string? ConnectionString { get; set; }

	/// <summary>
	/// Gets or sets the name of the Azure Notification Hub to send through.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the hub name, or <see langword="null"/> if not configured.
	/// </value>
	/// <exception cref="ValidationException">Thrown if the value is <see langword="null"/> or empty during validation.</exception>
	[Required]
	public string? HubName { get; set; }
}
