// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Defines contract for the SMS notification steps within the OpsRotaPlus workflow domain. Status lookup is <see cref="IOpsRotaPlusSmsStatusSteps"/>.
/// </summary>
/// <remarks>
/// <para>
/// This interface provides a set of asynchronous steps for sending SMS notifications as part of automated workflows in the OpsRotaPlus system. It is designed for use with workflows and ensures reliable, auditable, and compliant SMS delivery to users for on-call, escalation, and alerting scenarios.
/// </para>
/// <para>
/// Key responsibilities:
/// <list type="bullet">
///   <item>Abstracts SMS sending logic for use in workflows and steps.</item>
///   <item>Supports correlation of SMS messages via unique message IDs, which the status steps take.</item>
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
	/// <see cref="IOpsRotaPlusSmsStatusSteps"/> takes the returned SMS message ID to look up the status of the message.
	/// Implementations must ensure the message is delivered securely, reliably, and in compliance with messaging regulations.
	/// </remarks>
	Task<string?> SendSmsAsync(Guid userId, string message, CancellationToken cancellationToken = default);
}
