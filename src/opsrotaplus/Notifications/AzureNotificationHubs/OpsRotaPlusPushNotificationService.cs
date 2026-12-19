// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Implements <see cref="IOpsRotaPlusPushNotificationService"/> using Azure Notification Hubs.
/// </summary>
/// <param name="notificationHubClient">The Azure Notification Hubs client for REST operations.</param>
/// <param name="logger">Logger for diagnostics and error reporting.</param>
/// <param name="redactorProvider">Supplies the redactors that mask recipient identifiers in log messages; <see cref="RedactorProvider.Default"/> when <see langword="null"/>.</param>
/// <remarks>
/// <para>
/// Sends a template notification (<see cref="INotificationHubClient.SendTemplateNotificationAsync(IDictionary{string, string}, string, CancellationToken)"/>)
/// addressed to <c>recipientId</c> used as an Azure Notification Hubs tag expression - a single tag is
/// a valid expression - rather than a platform-specific native notification (FCM/APNs/WNS), so this service stays
/// platform-agnostic: each recipient device's own registered template renders <c>message</c> for whichever
/// platform it registered on.
/// </para>
/// <para>
/// Like SMTP, Azure Notification Hubs has no separate delivery-status concept this interface's single method can
/// poll: the returned <see cref="NotificationOutcome"/> reports counts against the hub's own registrations, not a
/// single success/failure verdict, and per-device delivery outcomes only ever arrive later via Notification Hubs'
/// own telemetry. Accordingly this service returns <see langword="true"/> once the hub accepts the send request,
/// and lets failures propagate as exceptions.
/// </para>
/// </remarks>
/// <seealso cref="OpsRotaPlusAzureNotificationHubsOptions"/>
/// <seealso cref="IOpsRotaPlusPushNotificationService"/>
/// <seealso href="https://learn.microsoft.com/en-us/azure/notification-hubs/notification-hubs-push-notification-overview"/>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IOpsRotaPlusPushNotificationService, so it is not actually unused.")]
internal sealed class OpsRotaPlusPushNotificationService(
	INotificationHubClient notificationHubClient,
	ILogger<OpsRotaPlusPushNotificationService>? logger,
	IRedactorProvider? redactorProvider = null
	) : IOpsRotaPlusPushNotificationService
{
	private readonly IRedactorProvider _redactors = redactorProvider ?? RedactorProvider.Default;

	/// <summary>
	/// Sends a push notification asynchronously to the specified device or user.
	/// </summary>
	/// <param name="recipientId">The recipient's device or user ID, used as an Azure Notification Hubs tag expression; it must be a single tag.</param>
	/// <param name="message">The push notification message content as a string.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <see langword="true"/> once the hub accepts the notification for delivery.</returns>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="recipientId"/> or <paramref name="message"/> is null or empty.</exception>
	/// <exception cref="ArgumentException">Thrown if <paramref name="recipientId"/> is not a single tag: it contains <c>|</c>, <c>&amp;</c>, <c>!</c>, <c>(</c>, <c>)</c> or whitespace.</exception>
	/// <exception cref="InvalidOperationException">Thrown if the notification cannot be sent due to infrastructure errors.</exception>
	/// <remarks>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </remarks>
	/// <example>
	/// <code>
	/// bool sent = await service.SendPushNotificationAsync(&quot;device-id&quot;, &quot;You have a new alert!&quot;);
	/// </code>
	/// </example>
	public async Task<bool> SendPushNotificationAsync(string recipientId, string message, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(recipientId);
		ArgumentException.ThrowIfNullOrWhiteSpace(message);
		ThrowIfNotASingleTag(recipientId);

		return await OpsRotaPlusTelemetry.MeasureAsync(
			OpsRotaPlusTelemetry.Channels.PUSH,
			OpsRotaPlusTelemetry.Providers.AZURE_NOTIFICATION_HUBS,
			() => SendPushNotificationCoreAsync(recipientId, message, cancellationToken),
			static sent => sent).ConfigureAwait(false);
	}

	private async Task<bool> SendPushNotificationCoreAsync(string recipientId, string message, CancellationToken cancellationToken)
	{
		try
		{
			Dictionary<string, string> properties = new(StringComparer.Ordinal)
			{
				["message"] = message,
			};

			await notificationHubClient.SendTemplateNotificationAsync(properties, recipientId, cancellationToken).ConfigureAwait(false);

			return true;
		}
		catch (Exception ex)
		{
			logger?.LogException($"Error sending push notification to recipient {_redactors.Redact(Taxonomy.Identifier, recipientId)}", ex);
			throw;
		}
	}

	/// <summary>
	/// Rejects a recipient identifier that is not a single tag.
	/// </summary>
	/// <param name="recipientId">The recipient identifier that will be sent as the tag expression.</param>
	/// <exception cref="ArgumentException">Thrown when <paramref name="recipientId"/> contains <c>|</c>, <c>&amp;</c>, <c>!</c>, <c>(</c>, <c>)</c> or whitespace.</exception>
	/// <remarks>
	/// <paramref name="recipientId"/> is sent as a tag expression, where those characters are operators, so a value such
	/// as <c>a || b</c> would address every recipient tagged <c>a</c> or <c>b</c> instead of one. The value is not echoed
	/// in the message.
	/// </remarks>
	private static void ThrowIfNotASingleTag(string recipientId)
	{
		foreach (char character in recipientId)
		{
			if (character is '|' or '&' or '!' or '(' or ')' || char.IsWhiteSpace(character))
			{
				throw new ArgumentException("The recipient identifier must be a single tag: it must not contain '|', '&', '!', '(', ')' or whitespace.", nameof(recipientId));
			}
		}
	}
}
