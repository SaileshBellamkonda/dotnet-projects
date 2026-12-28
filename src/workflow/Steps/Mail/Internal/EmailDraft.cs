// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail.Internal;

/// <summary>
/// The parts of a version 2 message that every sender treats the same way: checked, made distinct and, for the attachments,
/// read, all before any connection. A refusal names the member and never its value.
/// </summary>
/// <param name="To">The recipients, each once.</param>
/// <param name="Cc">The copy recipients, each once.</param>
/// <param name="Bcc">The blind copy recipients, each once.</param>
/// <param name="ReplyTo">The reply addresses, each once.</param>
/// <param name="MessageId">The <c>Message-ID</c> header value, angle brackets included.</param>
/// <param name="Attachments">The attachments with their content.</param>
internal sealed record EmailDraft(
	IReadOnlyList<string> To,
	IReadOnlyList<string> Cc,
	IReadOnlyList<string> Bcc,
	IReadOnlyList<string> ReplyTo,
	string MessageId,
	IReadOnlyList<EmailDraftAttachment> Attachments)
{
	/// <summary>Checks a request and reads its attachments.</summary>
	/// <param name="request">The message to send.</param>
	/// <param name="settings">The settings that bound the attachments.</param>
	/// <param name="wholeEntries">
	/// Whether an address entry has to be read whole and the sender has to be one mailbox. Version 1 does not ask for it.
	/// </param>
	/// <param name="cancellationToken">A token that cancels the reading of a file.</param>
	/// <returns>A task that returns the draft.</returns>
	/// <exception cref="StepFailureException">The request cannot be sent.</exception>
	public static async Task<EmailDraft> CreateAsync(EmailNotificationDataV2 request, SmtpSettings settings, bool wholeEntries, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);

		CheckOneLine(request.From, nameof(request.From));
		CheckOneLine(request.Subject, nameof(request.Subject));
		CheckOneLine(request.MessageId, nameof(request.MessageId));
		string[] to = Addresses(request.To, nameof(request.To));
		string[] cc = Addresses(request.Cc, nameof(request.Cc));
		string[] bcc = Addresses(request.Bcc, nameof(request.Bcc));
		string[] replyTo = Addresses(request.ReplyTo, nameof(request.ReplyTo));
		if (to.Length == 0 && cc.Length == 0 && bcc.Length == 0)
		{
			throw Refused("The message has no recipient in To, Cc or Bcc.");
		}

		if (wholeEntries)
		{
			RequireWholeEntries(request.From, to, cc, bcc, replyTo);
		}

		string messageId = request.MessageId is null ? NewMessageId(request.From) : Bracketed(request.MessageId);
		IReadOnlyList<EmailDraftAttachment> attachments =
			await EmailDraftAttachment.ReadAllAsync(request.Attachments, settings, cancellationToken).ConfigureAwait(false);

		return new EmailDraft(to, cc, bcc, replyTo, messageId, attachments);
	}

	/// <summary>Creates the failure of a message that cannot be sent.</summary>
	/// <param name="message">What is wrong, without any value of the input.</param>
	/// <returns>The failure.</returns>
	public static StepFailureException Refused(string message) => new(message, (FailureDetails?)null);

	/// <summary>Refuses a value that would add lines to the header of a message.</summary>
	/// <param name="value">The value, or <see langword="null"/>.</param>
	/// <param name="name">What the value is, for the failure.</param>
	/// <exception cref="StepFailureException">The value holds a carriage return or a line feed.</exception>
	public static void CheckOneLine(string? value, string name)
	{
		if (value is not null && value.AsSpan().ContainsAny('\r', '\n'))
		{
			throw Refused($"The {name} value holds a line break.");
		}
	}

	private static string[] Addresses(IEnumerable<string>? addresses, string name)
	{
		string[] distinct = [.. (addresses ?? []).Distinct(StringComparer.OrdinalIgnoreCase)];
		foreach (string address in distinct)
		{
			CheckOneLine(address, name);
		}

		return distinct;
	}

	private static void RequireWholeEntries(string from, string[] to, string[] cc, string[] bcc, string[] replyTo)
	{
		if (EmailAddressEntry.CountMailboxes(from) != 1)
		{
			throw Refused("The From value is not one mailbox: write an address alone or name <address>.");
		}

		foreach ((string name, string[] entries) in new[] { ("To", to), ("Cc", cc), ("Bcc", bcc), ("ReplyTo", replyTo) })
		{
			if (entries.Any(static entry => EmailAddressEntry.CountMailboxes(entry) == 0))
			{
				throw Refused($"An entry of the {name} value cannot be read whole: write an address alone or name <address>, and separate several with commas.");
			}
		}
	}

	// A new identifier for every send, in the domain of the sender, which has to be written in ASCII
	private static string NewMessageId(string from)
		=> $"<{Guid.NewGuid():N}@{new IdnMapping().GetAscii(new MailAddress(from).Host)}>";

	// RFC 5322, section 3.6.4: one "left@right" of printable ASCII, written between angle brackets
	private static string Bracketed(string messageId)
	{
		ReadOnlySpan<char> id = messageId.StartsWith('<') && messageId.EndsWith('>') ? messageId.AsSpan()[1..^1] : messageId;
		int at = id.IndexOf('@');
		return at > 0 && at == id.LastIndexOf('@') && at < id.Length - 1 && !id.ContainsAnyExceptInRange('!', '~') && !id.ContainsAny('<', '>')
			? $"<{id}>"
			: throw Refused("The MessageId value is not one identifier of the form left@right in printable ASCII.");
	}
}
