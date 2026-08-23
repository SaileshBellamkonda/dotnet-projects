// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Mail;

/// <summary>
/// Defines email activity methods for DTFx orchestrations.
/// </summary>
/// <remarks>
/// Supports email notification delivery and conversion to text for logging. Implementations must ensure idempotency for DTFx retry semantics.
/// </remarks>
/// <seealso cref="EmailNotificationDataV1"/>
public interface IEmailActivities
{
	/// <summary>
	/// Sends an email notification using SMTP delivery.
	/// </summary>
	/// <param name="request">The <see cref="EmailNotificationDataV1"/> containing complete email information.</param>
	/// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
	[Activity(Name = "Email/SendNotification", Version = "V1")]
	Task SendEmailV1Async(EmailNotificationDataV1 request);

	/// <summary>
	/// Converts email notification data to a human-readable text representation.
	/// </summary>
	/// <param name="request">The <see cref="EmailNotificationDataV1"/> to convert to text format.</param>
	/// <returns>A <see cref="Task{TResult}"/> containing the formatted text representation.</returns>
	/// <remarks>
	/// Useful for audit logging, debugging, and creating text-based previews.
	/// </remarks>
	[Activity(Name = "Email/MsgToText", Version = "V1")]
	Task<string> EmailDataToTextV1Async(EmailNotificationDataV1 request);
}
