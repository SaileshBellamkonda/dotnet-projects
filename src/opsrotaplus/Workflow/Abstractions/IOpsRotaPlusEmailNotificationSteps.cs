// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Defines contract for steps that send email notifications within the OpsRotaPlus workflow system.
/// </summary>
/// <remarks>
/// <para>
/// Provides a durable, workflow-safe abstraction for sending transactional and operational email notifications as part of automated workflows in OpsRotaPlus.
/// </para>
/// <para>
/// Key responsibilities:
/// <list type="bullet">
///   <item>Ensures reliable, idempotent email delivery in distributed workflows.</item>
///   <item>Supports custom subject, body, and recipient addressing for dynamic notification scenarios.</item>
///   <item>Integrates with OpsRotaPlus escalation, assignment, and alerting flows.</item>
///   <item>Handles transient failures, retries, and logs delivery status for auditability.</item>
/// </list>
/// </para>
/// <para>
/// Usage scenarios:
/// <list type="bullet">
///   <item>Escalation notifications to on-call engineers or assignment groups.</item>
///   <item>Automated alerts for schedule changes, incidents, or policy violations.</item>
///   <item>Integration with external ticketing or monitoring systems via email.</item>
/// </list>
/// </para>
/// <para>
/// Implementation notes:
/// <list type="bullet">
///   <item>Should be implemented as a step for workflow compatibility.</item>
///   <item>Must validate email addresses and sanitize content to prevent injection attacks.</item>
///   <item>Should support configuration for SMTP, API-based, or pluggable email providers.</item>
///   <item>All exceptions and failures should be logged with sufficient context for troubleshooting.</item>
/// </list>
/// </para>
/// <para>
/// Security considerations:
/// <list type="bullet">
///   <item>Do not include sensitive data in email bodies or subjects.</item>
///   <item>Ensure compliance with organizational email policies and anti-spam regulations.</item>
/// </list>
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // steps is the IOpsRotaPlusEmailNotificationSteps implementation the host that runs the step provides.
/// bool sent = await steps.SendEmailAsync("user@example.com", "OpsRotaPlus Alert", "Incident detected.", cancellationToken);
/// </code>
/// </example>

public interface IOpsRotaPlusEmailNotificationSteps
{
	/// <summary>
	/// Sends an email to the specified recipient.
	/// </summary>
	/// <param name="toEmail">The recipient's email address as a string.</param>
	/// <param name="subject">The subject of the email as a string.</param>
	/// <param name="body">The body content of the email as a string.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <c>true</c> if the email was sent successfully; otherwise, <c>false</c>.</returns>
	/// <remarks>
	/// Implementations should handle email delivery, error reporting, and ensure compliance with email sending best practices.
	/// The method is asynchronous and returns a boolean indicating success or failure.
	/// </remarks>
	Task<bool> SendEmailAsync(string toEmail, string subject, string body, CancellationToken cancellationToken = default);
}
