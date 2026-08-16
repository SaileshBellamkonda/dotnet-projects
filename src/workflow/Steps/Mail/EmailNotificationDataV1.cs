// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>
/// Represents the data required to compose and send an email notification within workflows.
/// </summary>
/// <param name="From">The sender's email address. Must be a valid RFC 5322-compliant address.</param>
/// <param name="To">Collection of recipient email addresses. At least one recipient is required.</param>
/// <param name="Subject">The subject line of the email.</param>
/// <param name="Body">The email message content. Supports plain text or HTML based on <paramref name="IsBodyHtml"/>.</param>
/// <param name="IsBodyHtml">Indicates whether the <paramref name="Body"/> is formatted as HTML.</param>
/// <param name="Cc">Optional carbon copy (CC) recipient email addresses.</param>
/// <param name="ReplyTo">Optional reply-to email addresses.</param>
/// <remarks>
/// Supports both plain text and HTML email bodies. Intended for use with Workflow mail steps.
/// Ensure all email addresses are validated and HTML content is sanitized before sending.
/// </remarks>
/// <seealso cref="BaseInput"/>
/// <seealso href="https://datatracker.ietf.org/doc/html/rfc5322">RFC 5322: Internet Message Format</seealso>
public record EmailNotificationDataV1(
	string From,
	IEnumerable<string> To,
	string Subject,
	string? Body = null,
	bool IsBodyHtml = false,
	IEnumerable<string>? Cc = null,
	IEnumerable<string>? ReplyTo = null
	) : BaseInput;
