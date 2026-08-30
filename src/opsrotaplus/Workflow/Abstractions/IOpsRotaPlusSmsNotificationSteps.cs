// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Defines contract for all SMS notification steps within the OpsRotaPlus workflow domain.
/// </summary>
/// <remarks>
/// <para>
/// This interface provides a set of asynchronous steps for sending and tracking SMS notifications as part of automated workflows in the OpsRotaPlus system. It is designed for use with workflows and ensures reliable, auditable, and compliant SMS delivery to users for on-call, escalation, and alerting scenarios.
/// </para>
/// <para>
/// Key responsibilities:
/// <list type="bullet">
///   <item>Abstracts SMS sending logic for use in workflows and steps.</item>
///   <item>Supports status tracking and correlation of SMS messages via unique message IDs.</item>
///   <item>Enforces reliable delivery, error handling, and compliance with messaging regulations (e.g., opt-out, rate limiting, PII protection).</item>
///   <item>Integrates with pluggable infrastructure for SMS providers (e.g., Twilio, AWS SNS, custom gateways).</item>
///   <item>Supports extensibility for future notification channels and advanced delivery semantics.</item>
/// </list>
/// </para>
/// <para>
/// Usage scenarios:
/// <list type="bullet">
///   <item>On-call engineer alerting for incident response and escalation.</item>
///   <item>Automated notifications for schedule changes, shift handovers, or critical system events.</item>
///   <item>Audit logging and compliance reporting for notification delivery and user acknowledgments.</item>
/// </list>
/// </para>
/// <para>
/// Implementation notes:
/// <list type="bullet">
///   <item>All methods must be idempotent and support distributed execution in workflows.</item>
///   <item>Implementations should let the engine's payload serializer handle inputs and results, rather than serializing by hand, so the wire shape stays consistent.</item>
///   <item>All exceptions must be documented and surfaced to workflows for retry and compensation logic.</item>
///   <item>Inputs and outputs must use strict DTOs defined in contracts projects, with validation enforced.</item>
/// </list>
/// </para>
/// <para>
/// Security considerations:
/// <list type="bullet">
///   <item>All user identifiers must be UUIDs to prevent enumeration attacks.</item>
///   <item>Message content must be sanitized and logged securely, avoiding PII exposure.</item>
///   <item>Rate limiting and opt-out compliance must be enforced at the infrastructure layer.</item>
/// </list>
/// </para>
/// </remarks>
public interface IOpsRotaPlusSmsNotificationSteps
{
	/// <summary>
	/// Sends an SMS message to a user asynchronously and returns the message ID for tracking.
	/// </summary>
	/// <param name="userId">The unique identifier of the user to whom the SMS will be sent.</param>
	/// <param name="message">The content of the SMS message to be sent.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns a string representing the SMS message ID for status tracking, or <c>null</c> if the SMS failed or was cancelled.</returns>
	/// <remarks>
	/// The returned SMS message ID can be used to query the status of the message using <see cref="GetSmsStatusAsync"/>.
	/// Implementations must ensure the message is delivered securely, reliably, and in compliance with messaging regulations.
	/// </remarks>
	Task<string?> SendSmsAsync(Guid userId, string message, CancellationToken cancellationToken = default);

	/// <summary>
	/// Gets the status of a previously sent SMS message asynchronously.
	/// </summary>
	/// <param name="smsId">The unique identifier of the SMS message whose status is to be retrieved.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns an <see cref="SmsStatus"/> enum value indicating the current status of the SMS message.</returns>
	/// <remarks>
	/// Possible return values include:
	/// <list type="bullet">
	///   <item><see cref="SmsStatus.Sent"/>: The SMS has been successfully sent.</item>
	///   <item><see cref="SmsStatus.Delivered"/>: The SMS has been delivered to the recipient.</item>
	///   <item><see cref="SmsStatus.Failed"/>: The SMS failed to send.</item>
	///   <item><see cref="SmsStatus.Undelivered"/>: The SMS could not be delivered.</item>
	///   <item><see cref="SmsStatus.PartiallyDelivered"/>: The SMS was only partially delivered.</item>
	///   <item><see cref="SmsStatus.Queued"/>: The SMS is queued for sending.</item>
	///   <item><see cref="SmsStatus.Sending"/>: The SMS is currently being sent.</item>
	///   <item><see cref="SmsStatus.Cancelled"/>: The SMS sending was cancelled.</item>
	///   <item><see cref="SmsStatus.Unknown"/>: The status of the SMS is unknown.</item>
	/// </list>
	/// Implementations must handle various states and ensure accurate status reporting.
	/// </remarks>
	/// <seealso cref="SmsStatus"/>
	Task<SmsStatus> GetSmsStatusAsync(string smsId, CancellationToken cancellationToken = default);
}
