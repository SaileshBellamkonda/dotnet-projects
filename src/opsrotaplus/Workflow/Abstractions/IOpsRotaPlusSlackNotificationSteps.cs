// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Defines a contract for durable steps that send Slack notifications as part of the OpsRotaPlus workflow system.
/// </summary>
/// <remarks>
/// <para>
/// This interface specifies methods for reliable, asynchronous delivery of messages to Slack channels or users, supporting automated workflows and incident management in OpsRotaPlus.
/// </para>
/// <para>
/// <list type="bullet">
///   <item>Supports integration with the Slack Web API for message delivery.</item>
///   <item>Enables notification of on-call engineers, escalation of incidents, and broadcasting of operational events.</item>
///   <item>Designed for use in workflows, integrating with assignment, escalation, and automation rules.</item>
/// </list>
/// </para>
/// <para>
/// Security and compliance:
/// <list type="bullet">
///   <item>Messages must be sanitized to prevent injection attacks and data leakage.</item>
///   <item>API tokens and secrets must be securely managed and never exposed in logs or error messages.</item>
///   <item>Audit logs should capture notification attempts, recipients, and outcomes for traceability.</item>
/// </list>
/// </para>
/// <para>
/// Usage scenarios:
/// <list type="bullet">
///   <item>Notifying on-call staff of incidents or escalations.</item>
///   <item>Broadcasting schedule changes or shift handovers.</item>
///   <item>Sending automated reminders or acknowledgments for operational tasks.</item>
/// </list>
/// </para>
/// <para>
/// Implementation notes:
/// <list type="bullet">
///   <item>Implementations must handle Slack API rate limits, retries, and transient failures gracefully.</item>
///   <item>All methods must be idempotent to support step replay semantics.</item>
///   <item>Consider batching or deduplicating notifications to reduce noise.</item>
/// </list>
/// </para>
/// </remarks>
public interface IOpsRotaPlusSlackNotificationSteps
{
	/// <summary>
	/// Sends a message asynchronously to a Slack channel.
	/// </summary>
	/// <param name="channelId">The Slack channel ID as a string.</param>
	/// <param name="message">The message content to send as a string.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <c>true</c> if the message was sent successfully; otherwise, <c>false</c>.</returns>
	/// <remarks>
	/// Implementations should handle Slack API integration, error reporting, rate limiting, and ensure compliance with Slack's platform requirements.
	/// The method is asynchronous and returns a boolean indicating success or failure.
	/// Delivery guarantees and error handling should be documented by the implementation.
	/// </remarks>
	Task<bool> SendSlackMessageAsync(string channelId, string message, CancellationToken cancellationToken = default);
}
