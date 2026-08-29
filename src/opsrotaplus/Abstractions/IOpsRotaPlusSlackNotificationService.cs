// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Defines a contract for sending Slack notifications within the OpsRotaPlus domain.
/// </summary>
/// <remarks>
/// <para>
/// Abstracts Slack notification delivery for integration with Slack Web API, custom gateways, or future messaging platforms.
/// </para>
/// <para>
/// Key capabilities:
/// <list type="bullet">
///   <item>Asynchronous methods with cancellation support</item>
///   <item>Secure transmission and OAuth authentication</item>
///   <item>Audit logging and delivery status tracking</item>
/// </list>
/// </para>
/// <para>
/// <b>See also:</b>
/// <list type="bullet">
///   <item><see href="https://api.slack.com/messaging/sending"/> (Sending messages with Slack API)</item>
///   <item><see href="https://api.slack.com/docs/rate-limits"/> (Slack API rate limits)</item>
/// </list>
/// </para>
/// </remarks>
public interface IOpsRotaPlusSlackNotificationService
{
	/// <summary>
	/// Sends a message asynchronously to a Slack channel or user, supporting secure, reliable, and auditable delivery within the OpsRotaPlus domain.
	/// </summary>
	/// <param name="channelId">The Slack channel ID or user ID as a <see langword="string"/>. Must not be <see langword="null"/> or empty.</param>
	/// <param name="message">The message content to send as a <see langword="string"/>. Must not be <see langword="null"/> or empty. Slack formatting and length limits apply.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete. Supports cooperative cancellation for distributed and long-running operations.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the message was sent successfully; otherwise, <see langword="false"/>. The result reflects only delivery to Slack API, not end-user receipt.</returns>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="channelId"/> or <paramref name="message"/> is <see langword="null"/> or empty.</exception>
	/// <exception cref="InvalidOperationException">Thrown if the message cannot be sent due to Slack API errors, rate limiting, authentication failure, or connectivity issues.</exception>
	/// <remarks>
	/// <para>
	/// Implements secure, asynchronous Slack notification delivery with support for cancellation, error handling, and compliance with Slack platform requirements.
	/// </para>
	/// <para>
	/// <list type="bullet">
	///   <item>Handles Slack API integration, authentication, and error reporting, including rate limiting and retry policies.</item>
	///   <item>Supports audit logging, delivery status tracking, and integration with incident/event management workflows.</item>
	///   <item>Implements input validation, message sanitization, and compliance with security best practices.</item>
	///   <item>Returns <see langword="false"/> for recoverable failures (e.g., transient network issues); throws for unrecoverable or contract violations.</item>
	///   <item>See <see href="https://api.slack.com/web"/> and <see href="https://api.slack.com/messaging/sending"/> for Slack API details.</item>
	/// </list>
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// bool sent = await service.SendSlackMessageAsync(&quot;C1234567890&quot;, &quot;OpsRotaPlus: Incident escalated to Tier 2.&quot;);
	/// if (!sent) { /* log or alert on delivery failure */ }
	/// </code>
	/// </example>
	/// <seealso href="https://api.slack.com/web"/>
	/// <seealso href="https://api.slack.com/messaging/sending"/>
	Task<bool> SendSlackMessageAsync(string channelId, string message, CancellationToken cancellationToken = default);
}
