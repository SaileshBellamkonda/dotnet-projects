// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>An email to send, with blind copies, attachments and a message identifier.</summary>
/// <param name="From">The address of the sender.</param>
/// <param name="To">The addresses of the recipients. <paramref name="To"/>, <paramref name="Cc"/> and <paramref name="Bcc"/> hold at least one together.</param>
/// <param name="Subject">The subject line.</param>
/// <param name="Body">The text of the message, or <see langword="null"/> for none.</param>
/// <param name="IsBodyHtml">Whether <paramref name="Body"/> is HTML.</param>
/// <param name="Cc">The addresses that receive a copy.</param>
/// <param name="ReplyTo">The addresses a reply goes to.</param>
/// <param name="Bcc">The addresses that receive a copy the other recipients do not see.</param>
/// <param name="Attachments">The files to attach.</param>
/// <param name="MessageId">
/// The <c>Message-ID</c> of the message, such as <c>&lt;order-42@example.com&gt;</c>, with or without the angle brackets: one <c>left@right</c> in printable
/// ASCII. The step makes one when it is left out. A step that is retried sends the message again, so give a value the workflow keeps when a mail system should see one message.
/// </param>
/// <remarks>
/// <para>No address, subject, message identifier, file name or media type may hold a line break.</para>
/// <para>
/// <paramref name="From"/> is one mailbox. An entry of <paramref name="To"/>, <paramref name="Cc"/>, <paramref name="Bcc"/> or <paramref name="ReplyTo"/> is one mailbox
/// or several separated by commas. A mailbox is an address alone or <c>name &lt;address&gt;</c>, with a name that holds <c>@</c> in double quotes. A value of which a
/// part would be lost, such as <c>a@x.com b@x.com</c>, is refused.
/// </para>
/// </remarks>
public record EmailNotificationDataV2(
	string From,
	IEnumerable<string> To,
	string Subject,
	string? Body = null,
	bool IsBodyHtml = false,
	IEnumerable<string>? Cc = null,
	IEnumerable<string>? ReplyTo = null,
	IEnumerable<string>? Bcc = null,
	IEnumerable<EmailAttachmentV1>? Attachments = null,
	string? MessageId = null
	) : BaseInput;
