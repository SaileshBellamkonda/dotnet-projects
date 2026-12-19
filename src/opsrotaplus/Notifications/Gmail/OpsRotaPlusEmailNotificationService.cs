// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Implements <see cref="IOpsRotaPlusEmailNotificationService"/> using the Gmail API's <c>users.messages.send</c>.
/// </summary>
/// <param name="gmailService">The Gmail API client, authenticated as <see cref="OpsRotaPlusGmailOptions.SenderEmail"/> via domain-wide delegation.</param>
/// <param name="gmailOptions">Validated Gmail configuration options, including the sending mailbox.</param>
/// <param name="logger">Logger for diagnostics and error reporting.</param>
/// <param name="redactorProvider">Supplies the redactors that mask recipient identifiers in log messages; <see cref="RedactorProvider.Default"/> when <see langword="null"/>.</param>
/// <remarks>
/// <para>
/// The Gmail API has no structured "compose a message" request shape - it accepts only a full RFC 2822 message,
/// base64url-encoded into <see cref="Message.Raw"/> (<see cref="Base64Url"/>, the URL-safe, unpadded BCL encoder
/// added in .NET 9 - no third-party MIME package needed for this single-part, plain-text body). A non-ASCII
/// <c>subject</c>[see <see cref="SendEmailAsync"/>] is RFC 2047 encoded-word wrapped; ASCII subjects are
/// left verbatim. The body is sent base64-encoded (<c>Content-Transfer-Encoding: base64</c>, lines of at most 76
/// characters), so no body byte can be read as a header or a line-start dot.
/// </para>
/// <para>
/// A raw message is assembled from caller-supplied text, so a carriage return or line feed in the subject, the
/// recipient or the sender would start a new header (for example an extra <c>Bcc</c>). Those values are rejected
/// with an <see cref="ArgumentException"/> rather than sanitized.
/// </para>
/// <para>
/// Like SMTP and Outlook, Gmail's <c>users.messages.send</c> either completes (message accepted) or throws - there
/// is no separate delivery-status concept this interface's single method can poll. Accordingly this service returns
/// <see langword="true"/> on success and lets send failures propagate as exceptions.
/// </para>
/// </remarks>
/// <seealso cref="OpsRotaPlusGmailOptions"/>
/// <seealso cref="IOpsRotaPlusEmailNotificationService"/>
/// <seealso href="https://developers.google.com/workspace/gmail/api/guides/sending">Gmail API: sending email</seealso>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IOpsRotaPlusEmailNotificationService, so it is not actually unused.")]
internal sealed class OpsRotaPlusEmailNotificationService(
	GmailService gmailService,
	OpsRotaPlusGmailOptions gmailOptions,
	ILogger<OpsRotaPlusEmailNotificationService>? logger,
	IRedactorProvider? redactorProvider = null
	) : IOpsRotaPlusEmailNotificationService
{
	private readonly IRedactorProvider _redactors = redactorProvider ?? RedactorProvider.Default;

	/// <summary>
	/// Sends an email asynchronously to the specified recipient via the Gmail API.
	/// </summary>
	/// <param name="toEmail">The recipient's email address. Must be a valid RFC 5322-compliant address.</param>
	/// <param name="subject">The subject of the email. Cannot be <see langword="null"/> or empty.</param>
	/// <param name="body">The body content of the email. Cannot be <see langword="null"/> or empty.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <see langword="true"/> once the Gmail API accepts the message.</returns>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="toEmail"/>, <paramref name="subject"/>, or <paramref name="body"/> is null or empty.</exception>
	/// <exception cref="FormatException">Thrown if <paramref name="toEmail"/> is not a valid RFC 5322 address.</exception>
	/// <exception cref="ArgumentException">Thrown if <paramref name="subject"/> or the configured sender address contains a carriage return or line feed.</exception>
	/// <remarks>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </remarks>
	/// <example>
	/// <code>
	/// bool sent = await service.SendEmailAsync(&quot;user@example.com&quot;, &quot;Subject&quot;, &quot;Body&quot;);
	/// </code>
	/// </example>
	public async Task<bool> SendEmailAsync(string toEmail, string subject, string body, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(toEmail);
		ArgumentException.ThrowIfNullOrWhiteSpace(subject);
		ArgumentException.ThrowIfNullOrWhiteSpace(body);

		MailAddress toAddress = new(toEmail);

		return await OpsRotaPlusTelemetry.MeasureAsync(
			OpsRotaPlusTelemetry.Channels.EMAIL,
			OpsRotaPlusTelemetry.Providers.GMAIL,
			() => SendEmailCoreAsync(toAddress, toEmail, subject, body, cancellationToken),
			static sent => sent).ConfigureAwait(false);
	}

	private async Task<bool> SendEmailCoreAsync(MailAddress toAddress, string toEmail, string subject, string body, CancellationToken cancellationToken)
	{
		try
		{
			Message message = new()
			{
				Raw = CreateRawMessage(toAddress.Address, subject, body),
			};

			await gmailService.Users.Messages.Send(message, "me").ExecuteAsync(cancellationToken).ConfigureAwait(false);

			return true;
		}
		catch (Exception ex)
		{
			logger?.LogException($"Error sending Gmail email to {_redactors.Redact(Taxonomy.EmailAddress, toEmail)}", ex);
			throw;
		}
	}

	/// <summary>
	/// Builds a base64url-encoded RFC 2822 message from the given recipient, subject, and body.
	/// </summary>
	/// <param name="toAddress">The recipient's normalized email address.</param>
	/// <param name="subject">The message subject.</param>
	/// <param name="body">The plain-text message body.</param>
	/// <returns>The base64url-encoded message, ready for <see cref="Message.Raw"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="toAddress"/>, <paramref name="subject"/> or the configured sender address contains a carriage return or line feed.</exception>
	internal string CreateRawMessage(string toAddress, string subject, string body)
	{
		ThrowIfContainsLineBreak(gmailOptions.SenderEmail, nameof(gmailOptions.SenderEmail));
		ThrowIfContainsLineBreak(toAddress, nameof(toAddress));
		ThrowIfContainsLineBreak(subject, nameof(subject));

		string encodedSubject = subject.All(c => c < 128)
			? subject
			: $"=?UTF-8?B?{Convert.ToBase64String(Encoding.UTF8.GetBytes(subject))}?=";

		// Base64 keeps the 8-bit body inside 7-bit transport and cannot carry a header or a line-start dot.
		string encodedBody = Convert.ToBase64String(Encoding.UTF8.GetBytes(body), Base64FormattingOptions.InsertLineBreaks).ReplaceLineEndings("\r\n");

		string mimeMessage =
			$"From: {gmailOptions.SenderEmail}\r\n" +
			$"To: {toAddress}\r\n" +
			$"Subject: {encodedSubject}\r\n" +
			"MIME-Version: 1.0\r\n" +
			"Content-Type: text/plain; charset=\"UTF-8\"\r\n" +
			"Content-Transfer-Encoding: base64\r\n" +
			"\r\n" +
			encodedBody;

		return Base64Url.EncodeToString(Encoding.UTF8.GetBytes(mimeMessage));
	}

	/// <summary>
	/// Rejects a value that would end its header line early and start a new one.
	/// </summary>
	/// <param name="value">The header value to check.</param>
	/// <param name="paramName">The name reported in the exception.</param>
	/// <exception cref="ArgumentException">Thrown when <paramref name="value"/> contains a carriage return or line feed.</exception>
	private static void ThrowIfContainsLineBreak(string? value, string paramName)
	{
		if (value is not null && value.AsSpan().ContainsAny('\r', '\n'))
		{
			throw new ArgumentException("A mail header value must not contain a carriage return or line feed.", paramName);
		}
	}
}
