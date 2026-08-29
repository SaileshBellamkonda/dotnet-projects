// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Defines a contract for sending push notifications within the OpsRotaPlus domain.
/// </summary>
/// <remarks>
/// <para>
/// Abstracts push notification delivery for integration with cloud services (Azure Notification Hubs, Firebase, APNs) and custom providers.
/// </para>
/// <para>
/// Key capabilities:
/// <list type="bullet">
///   <item>Asynchronous methods with cancellation support</item>
///   <item>Secure transmission and platform-specific authentication</item>
///   <item>Audit logging and delivery status tracking</item>
/// </list>
/// </para>
/// <para>
/// <b>Example usage:</b>
/// <code>
/// // Typical usage in an application service or workflow:
/// bool sent = await service.SendPushNotificationAsync(&quot;device-id-1234&quot;, &quot;You have a new alert!&quot;, cancellationToken);
/// if (!sent)
/// {
///     // Log or handle delivery failure
/// }
/// </code>
/// </para>
/// </remarks>
public interface IOpsRotaPlusPushNotificationService
{
	/// <summary>
	/// Sends a push notification asynchronously to the specified device or user.
	/// </summary>
	/// <param name="recipientId">The recipient's device or user ID as a string.</param>
	/// <param name="message">The push notification message content as a string.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <c>true</c> if the notification was sent successfully; otherwise, <c>false</c>.</returns>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="recipientId"/> or <paramref name="message"/> is null or empty.</exception>
	/// <exception cref="InvalidOperationException">Thrown if the notification cannot be sent due to infrastructure errors.</exception>
	/// <remarks>
	/// Implementations should handle push notification delivery, error reporting, and ensure compliance with platform-specific requirements.
	/// The method is asynchronous, supports cancellation, and returns a boolean indicating success or failure.
	/// Delivery guarantees and error handling should be documented by the implementation.
	/// </remarks>
	/// <example>
	/// <code>
	/// bool sent = await service.SendPushNotificationAsync(&quot;device-id&quot;, &quot;You have a new alert!&quot;);
	/// </code>
	/// </example>
	/// <seealso href="https://learn.microsoft.com/en-us/azure/notification-hubs/notification-hubs-push-notification-overview"/>
	/// <seealso href="https://firebase.google.com/docs/cloud-messaging"/>
	/// <seealso href="https://developer.apple.com/documentation/usernotifications/"/>
	Task<bool> SendPushNotificationAsync(string recipientId, string message, CancellationToken cancellationToken = default);
}
