// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Provides a contract for durable steps that send Microsoft Teams notifications within the OpsRotaPlus workflow system.
/// </summary>
/// <remarks>
/// <para>
/// Designed for use in workflows, this interface enables automated escalation, alerting, and status updates to on-call teams and stakeholders via Microsoft Teams.
/// </para>
/// <para>
/// Key features:
/// <list type="bullet">
///   <item>Asynchronous, reliable delivery to Teams channels or group chats.</item>
///   <item>Integration with Microsoft Graph API or Teams Webhook endpoints.</item>
///   <item>Error handling, retry logic, and rate limiting per Teams platform requirements.</item>
///   <item>Audit logging and traceability for notification events.</item>
///   <item>Extensibility for custom formatting, attachments, and adaptive cards.</item>
/// </list>
/// </para>
/// <para>
/// Usage scenarios:
/// <list type="number">
///   <item>Escalation notifications to on-call engineers during incidents.</item>
///   <item>Automated status updates for maintenance or deployments.</item>
///   <item>Broadcasting alerts to assignment groups based on automation rules.</item>
/// </list>
/// </para>
/// <para>
/// Security and integration notes:
/// <list type="bullet">
///   <item>Implementations must securely store Teams API credentials or webhook secrets.</item>
///   <item>All message content should be validated and sanitized to prevent injection attacks.</item>
///   <item>Audit logs must not expose sensitive content or credentials.</item>
/// </list>
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // steps is the IOpsRotaPlusTeamsNotificationSteps implementation the host that runs the step provides.
/// bool sent = await steps.SendTeamsMessageAsync(
///     &quot;19:abc123@thread.tacv2&quot;, &quot;Escalation triggered for incident #42.&quot;, cancellationToken);
/// </code>
/// </example>
/// <seealso cref="SendTeamsMessageAsync"/>
/// <seealso href="https://learn.microsoft.com/en-us/microsoftteams/platform/webhooks-and-connectors/how-to/add-incoming-webhook">Microsoft Teams Webhooks</seealso>
public interface IOpsRotaPlusTeamsNotificationSteps
{
	/// <summary>
	/// Sends a message asynchronously to a Microsoft Teams channel or group chat as part of an OpsRotaPlus workflow.
	/// </summary>
	/// <param name="teamsChannelId">The unique identifier for the target Teams channel or group chat (e.g., channel thread ID or chat ID).</param>
	/// <param name="message">The message content to send. Supports plain text, markdown, or adaptive card JSON depending on implementation.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the message was sent successfully; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// <para>
	/// Intended for use in workflows to automate notifications, escalations, and status updates to Microsoft Teams.
	/// </para>
	/// <para>
	/// <list type="bullet">
	///   <item>Integrates with Microsoft Graph API or Teams Webhook endpoints.</item>
	///   <item>Implements retry logic, error handling, and rate limiting as required by Teams platform policies.</item>
	///   <item>Supports extensibility for custom message formatting, attachments, and adaptive cards.</item>
	///   <item>Enables audit logging and traceability for notification events.</item>
	/// </list>
	/// </para>
	/// <para>
	/// Usage notes:
	/// <list type="number">
	///   <item>Escalation notifications to on-call engineers during incidents.</item>
	///   <item>Automated status updates for maintenance or deployments.</item>
	///   <item>Broadcasting alerts to assignment groups based on automation rules.</item>
	/// </list>
	/// </para>
	/// <para>
	/// Security considerations:
	/// <list type="bullet">
	///   <item>Implementations must securely store Teams API credentials or webhook secrets.</item>
	///   <item>All message content should be validated and sanitized to prevent injection attacks.</item>
	///   <item>Audit logs must not expose sensitive content or credentials.</item>
	/// </list>
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// // steps is the IOpsRotaPlusTeamsNotificationSteps implementation the host that runs the step provides.
	/// bool sent = await steps.SendTeamsMessageAsync(
	///     &quot;19:abc123@thread.tacv2&quot;, &quot;Escalation triggered for incident #42.&quot;, cancellationToken);
	/// </code>
	/// </example>
	/// <seealso cref="IOpsRotaPlusTeamsNotificationSteps"/>
	/// <seealso href="https://learn.microsoft.com/en-us/microsoftteams/platform/webhooks-and-connectors/how-to/add-incoming-webhook">Microsoft Teams Webhooks</seealso>
	Task<bool> SendTeamsMessageAsync(string teamsChannelId, string message, CancellationToken cancellationToken = default);
}
