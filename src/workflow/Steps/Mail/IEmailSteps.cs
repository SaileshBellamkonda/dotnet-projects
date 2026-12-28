// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>
/// Defines email step methods for workflows.
/// </summary>
/// <remarks>
/// Supports email notification delivery and conversion to text for logging. Sending is not idempotent: a send step that is retried sends the message
/// again. <see cref="EmailNotificationDataV2.MessageId"/> can carry a value the workflow keeps, so that a mail system can tell that two copies are one message.
/// </remarks>
/// <seealso cref="EmailNotificationDataV1"/>
public interface IEmailSteps
{
	/// <summary>
	/// Sends an email notification using SMTP delivery.
	/// </summary>
	/// <param name="request">The <see cref="EmailNotificationDataV1"/> containing complete email information.</param>
	/// <param name="context">
	/// The context of the run, which the engine supplies; a workflow leaves it out. Its step name is what a connection the sender uses is asked to admit.
	/// </param>
	/// <param name="cancellationToken">A token combined with <see cref="SmtpSettings.SendTimeout"/>, if set, so either one ends the send.</param>
	/// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
	[Step(Name = "Email/SendNotification", Version = "V1", Label = "Send an email notification",
		Description = "Sends a text or HTML email with copy and reply-to addresses.", ConnectionsMarked = true)]
	Task SendEmailV1Async(EmailNotificationDataV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Sends an email that may have blind copies and attachments.</summary>
	/// <param name="request">The message to send.</param>
	/// <param name="context">
	/// The context of the run, which the engine supplies; a workflow leaves it out. Its step name is what a connection the sender uses is asked to admit.
	/// </param>
	/// <param name="cancellationToken">A token combined with <see cref="SmtpSettings.SendTimeout"/>, if set, so either one ends the send.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the <c>Message-ID</c> of the message the server accepted.</returns>
	/// <exception cref="StepFailureException">
	/// A value of <paramref name="request"/> holds a line break or cannot be used, or an attachment is refused or larger than
	/// <see cref="SmtpSettings.MaxAttachmentBytes"/> (no connection is made), or the server cannot be reached, offers no STARTTLS while
	/// <see cref="SmtpSettings.UseSSL"/> is set, or refuses the message.
	/// </exception>
	[Step(Name = "Email/SendNotification", Version = "V2", Label = "Send an email with attachments",
		Description = "Sends an email with copy, blind copy and reply-to addresses and attachments, and returns its Message-ID.", ConnectionsMarked = true)]
	Task<EmailNotificationResultV2> SendEmailV2Async(EmailNotificationDataV2 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>
	/// Converts email notification data to a human-readable text representation.
	/// </summary>
	/// <param name="request">The <see cref="EmailNotificationDataV1"/> to convert to text format.</param>
	/// <returns>A <see cref="Task{TResult}"/> containing the formatted text representation.</returns>
	/// <remarks>
	/// Useful for audit logging, debugging, and creating text-based previews.
	/// </remarks>
	[Step(Name = "Email/MsgToText", Version = "V1", Label = "Show an email as text",
		Description = "Returns the addresses, the subject and the body of an email as plain text.", ConnectionsMarked = true)]
	Task<string> EmailDataToTextV1Async(EmailNotificationDataV1 request);
}
