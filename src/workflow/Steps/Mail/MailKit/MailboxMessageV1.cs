// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>A message of a mailbox. Its sender wrote every value of it.</summary>
/// <param name="Uid">The UID of the message.</param>
/// <param name="UidValidity">The UID validity of the folder.</param>
/// <param name="From">The senders, at most 100.</param>
/// <param name="To">The recipients, at most 100.</param>
/// <param name="Cc">The recipients of a copy, at most 100.</param>
/// <param name="ReplyTo">The addresses a reply goes to, at most 100.</param>
/// <param name="Subject">The subject line, at most 1000 characters.</param>
/// <param name="Date">The date the sender gave, or <see langword="null"/> when there is none.</param>
/// <param name="MessageId">The <c>Message-ID</c> with its angle brackets, or <see langword="null"/> when there is none.</param>
/// <param name="Body">The plain text of the message, or its HTML when it has no plain text, or <see langword="null"/> when it has neither.</param>
/// <param name="IsBodyHtml">Whether <paramref name="Body"/> is HTML.</param>
/// <param name="BodyTruncated">Whether <paramref name="Body"/> was cut, or may be incomplete because the message was not read whole.</param>
/// <param name="MessageTruncated">
/// Whether the message is larger than <see cref="MailKitMailboxOptions.MaxMessageBytes"/>, so that only its start was read and attachments may be missing.
/// </param>
/// <param name="Attachments">The attachments, at most 100. Their contents are not returned.</param>
/// <remarks>
/// <para>An address is <c>address</c> or <c>"name" &lt;address&gt;</c> and is cut at 512 characters.</para>
/// </remarks>
public record MailboxMessageV1(
	uint Uid,
	uint UidValidity,
	IReadOnlyList<string> From,
	IReadOnlyList<string> To,
	IReadOnlyList<string> Cc,
	IReadOnlyList<string> ReplyTo,
	string Subject,
	DateTimeOffset? Date,
	string? MessageId,
	string? Body,
	bool IsBodyHtml,
	bool BodyTruncated,
	bool MessageTruncated,
	IReadOnlyList<MailboxAttachmentV1> Attachments
	) : BaseResult;
