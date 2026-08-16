// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>
/// Defines email step methods for workflows.
/// </summary>
/// <remarks>
/// Supports email notification delivery and conversion to text for logging. Implementations must ensure idempotency for Workflow retry semantics.
/// </remarks>
/// <seealso cref="EmailNotificationDataV1"/>
public interface IEmailSteps
{
	/// <summary>
	/// Sends an email notification using SMTP delivery.
	/// </summary>
	/// <param name="request">The <see cref="EmailNotificationDataV1"/> containing complete email information.</param>
	/// <param name="cancellationToken">A token combined with <see cref="SmtpSettings.SendTimeout"/>, if set, so either one ends the send.</param>
	/// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
	[Step(Name = "Email/SendNotification", Version = "V1")]
	Task SendEmailV1Async(EmailNotificationDataV1 request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Converts email notification data to a human-readable text representation.
	/// </summary>
	/// <param name="request">The <see cref="EmailNotificationDataV1"/> to convert to text format.</param>
	/// <returns>A <see cref="Task{TResult}"/> containing the formatted text representation.</returns>
	/// <remarks>
	/// Useful for audit logging, debugging, and creating text-based previews.
	/// </remarks>
	[Step(Name = "Email/MsgToText", Version = "V1")]
	Task<string> EmailDataToTextV1Async(EmailNotificationDataV1 request);
}
