// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Defines steps for sending push notifications within the OpsRotaPlus system.
/// </summary>
/// <remarks>
/// <para>
/// Provides a contract for durable, auditable, and platform-agnostic push notification delivery as part of OpsRotaPlus workflows.
/// </para>
/// <para>
/// <list type="bullet">
///   <item>Supports integration with multiple push notification providers (e.g., FCM, APNS, Azure Notification Hubs).</item>
///   <item>Ensures delivery tracking, error handling, and retry logic as required by workflows.</item>
///   <item>Enables notification payload customization and metadata enrichment for audit and compliance.</item>
/// </list>
/// </para>
/// <para>
/// Usage scenarios:
/// <list type="bullet">
///   <item>Escalation alerts to on-call engineers or assignment groups.</item>
///   <item>Automated reminders for schedule changes or incident updates.</item>
///   <item>Critical system health notifications to mobile devices.</item>
/// </list>
/// </para>
/// <para>
/// Implementations must:
/// <list type="number">
///   <item>Validate recipient identity and device registration before dispatch.</item>
///   <item>Log delivery attempts and outcomes for traceability.</item>
///   <item>Handle platform-specific throttling, failures, and retries according to OpsRotaPlus reliability standards.</item>
/// </list>
/// </para>
/// <para>
/// Security considerations:
/// <list type="bullet">
///   <item>All payloads must be sanitized to prevent injection attacks.</item>
///   <item>Personally identifiable information (PII) must not be included in notification content.</item>
///   <item>Notification tokens and credentials must be securely managed and rotated regularly.</item>
/// </list>
/// </para>
/// <para>
/// For workflow and step design guidelines, see <c>WorkflowConstants</c> and OpsRotaPlus Workflow documentation.
/// </para>
/// </remarks>
public interface IOpsRotaPlusPushNotificationSteps
{
	/// <summary>
	/// Sends a push notification asynchronously to a specified recipient in the OpsRotaPlus system.
	/// </summary>
	/// <param name="recipientId">The unique identifier of the recipient device or user. Must be a valid, registered push notification target.</param>
	/// <param name="message">The content of the push notification to be delivered. Should be concise and free of sensitive information.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the notification was sent successfully; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// <para>
	/// This method is intended for use within workflows and steps, supporting durable, auditable notification workflows.
	/// </para>
	/// <para>
	/// <list type="bullet">
	///   <item>Implements retry logic and exponential backoff for transient failures.</item>
	///   <item>Logs all delivery attempts, including payload, recipient, and outcome, for compliance and troubleshooting.</item>
	///   <item>Supports integration with multiple notification providers and adapts payloads as required.</item>
	/// </list>
	/// </para>
	/// <para>
	/// Usage notes:
	/// <list type="bullet">
	///   <item>Should be invoked only after validating recipient eligibility and notification content.</item>
	///   <item>May be subject to rate limits and platform-specific restrictions; see provider documentation.</item>
	///   <item>Returns <see langword="false"/> if delivery fails after all retry attempts.</item>
	/// </list>
	/// </para>
	/// <para>
	/// For workflow integration, see <c>WorkflowConstants</c> and OpsRotaPlus workflow samples.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// // Example usage in a workflow step
	/// bool sent = await pushNotificationSteps.SendPushNotificationAsync(
	///     recipientId: &quot;user-1234&quot;,
	///     message: &quot;You have a new on-call assignment.&quot;,
	///     cancellationToken: cancellationToken);
	/// </code>
	/// </example>
	Task<bool> SendPushNotificationAsync(string recipientId, string message, CancellationToken cancellationToken = default);
}
