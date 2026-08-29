// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Defines a contract for sending Microsoft Teams notifications within the OpsRotaPlus domain.
/// </summary>
/// <remarks>
/// <para>
/// Abstracts Teams notification delivery for integration with Microsoft Teams APIs, custom gateways, or third-party connectors.
/// </para>
/// <para>
/// Key capabilities:
/// <list type="bullet">
///   <item>Asynchronous methods with cancellation support</item>
///   <item>Secure transmission and OAuth2 authentication</item>
///   <item>Audit logging and delivery status tracking</item>
/// </list>
/// </para>
/// <para>
/// Example usage:
/// <code>
/// // Typical usage in a workflow or service:
/// bool sent = await service.SendTeamsMessageAsync(&quot;19:abc123@thread.tacv2&quot;, &quot;OpsRotaPlus: Incident escalated to Tier 2.&quot;);
/// if (!sent) { /* log or alert on delivery failure */ }
/// </code>
/// </para>
/// <para>
/// Integration notes:
/// <list type="bullet">
///   <item>See Microsoft Teams documentation for webhook and connector setup: <see href="https://learn.microsoft.com/en-us/microsoftteams/platform/webhooks-and-connectors/how-to/add-incoming-webhook"/></item>
///   <item>For advanced scenarios, consider batching, adaptive cards, or proactive messaging APIs.</item>
///   <item>Implementations should expose health checks and metrics for monitoring delivery success rates and latency.</item>
/// </list>
/// </para>
/// </remarks>
public interface IOpsRotaPlusTeamsNotificationService
{
	/// <summary>
	/// Sends a message asynchronously to a Microsoft Teams channel.
	/// </summary>
	/// <param name="teamsChannelId">The Teams channel ID as a string.</param>
	/// <param name="message">The message content to send as a string.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <c>true</c> if the message was sent successfully; otherwise, <c>false</c>.</returns>
	/// <remarks>
	/// Implementations should handle Teams API integration, error reporting, and ensure compliance with Microsoft Teams platform requirements.
	/// The method is asynchronous, supports cancellation, and returns a boolean indicating success or failure.
	/// Delivery guarantees and error handling should be documented by the implementation.
	/// </remarks>
	/// <example>
	/// <code>
	/// bool sent = await service.SendTeamsMessageAsync(&quot;channel-id&quot;, &quot;Notification message&quot;);
	/// </code>
	/// </example>
	/// <seealso href="https://learn.microsoft.com/en-us/microsoftteams/platform/webhooks-and-connectors/how-to/add-incoming-webhook"/>
	/// <seealso href="https://learn.microsoft.com/en-us/microsoftteams/platform/webhooks-and-connectors/what-are-webhooks-and-connectors"/>
	Task<bool> SendTeamsMessageAsync(string teamsChannelId, string message, CancellationToken cancellationToken = default);
}
