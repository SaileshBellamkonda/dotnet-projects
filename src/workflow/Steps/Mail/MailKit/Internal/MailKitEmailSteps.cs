// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using MailKit.Net.Smtp;
using MailKit.Security;

using MimeKit;
using MimeKit.Text;

using MailAddress = System.Net.Mail.MailAddress;
using MailAddressCollection = System.Net.Mail.MailAddressCollection;

namespace GoldBull.Workflow.Steps.Mail.Internal;

/// <summary>The email steps sent through MailKit.</summary>
/// <remarks>
/// <para>
/// A request is checked and its attachments are read before a connection is made, by the code the <c>SmtpClient</c> sender uses for
/// version 2; version 1 goes the same way. Addresses are read with <see cref="MailAddress"/>, so that one value means the same to
/// both senders. The blind copies are put into the envelope only and never into the message. MailKit names each address of the
/// envelope once, also one that is in several of To, Cc and Bcc.
/// </para>
/// <para>
/// The certificate of the server is judged by MailKit and the system. Nothing here overrides that, and no protocol log is written,
/// which would hold the credential.
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the registration.")]
internal sealed class MailKitEmailSteps : IEmailSteps
{
	// How long the goodbye after an accepted message may take
	private static readonly TimeSpan _quitTimeout = TimeSpan.FromSeconds(5);

	private readonly SmtpSettings _settings;
	private readonly ILogger<MailKitEmailSteps>? _logger;
	private readonly EmailSendInstruments _sendV1;
	private readonly EmailSendInstruments _sendV2;
	private readonly Meter _textMeter;
	private readonly Counter<long> _textRuns;
	private readonly UpDownCounter<long> _textActive;

	/// <summary>Initializes a new instance of the <see cref="MailKitEmailSteps"/> class.</summary>
	/// <param name="smtpSettings">The server to send to.</param>
	/// <param name="logger">The logger of the failures, or <see langword="null"/>.</param>
	/// <param name="meterFactory">The meter factory of the host, or <see langword="null"/>.</param>
	/// <exception cref="InvalidOperationException">The settings hold a credential while <see cref="SmtpSettings.UseSSL"/> is <see langword="false"/>.</exception>
	public MailKitEmailSteps(SmtpSettings smtpSettings, ILogger<MailKitEmailSteps>? logger, IMeterFactory? meterFactory)
	{
		SmtpSettingsValidator.ThrowIfCredentialWithoutTls(smtpSettings);
		_settings = smtpSettings;
		_logger = logger;
		_sendV1 = new EmailSendInstruments(meterFactory, "V1");
		_sendV2 = new EmailSendInstruments(meterFactory, "V2");
		_textMeter = meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;
		_textRuns = _textMeter.CreateCounter<long>("step.email_to_text.runs");
		_textActive = _textMeter.CreateUpDownCounter<long>("step.email_to_text.active");
	}

	/// <inheritdoc/>
	public Task SendEmailV1Async(EmailNotificationDataV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return SendAsync(
			new EmailNotificationDataV2(request.From, request.To, request.Subject, request.Body, request.IsBodyHtml, request.Cc, request.ReplyTo),
			_sendV1,
			wholeEntries: false,
			cancellationToken);
	}

	/// <inheritdoc/>
	public Task<EmailNotificationResultV2> SendEmailV2Async(EmailNotificationDataV2 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> SendAsync(request, _sendV2, wholeEntries: true, cancellationToken);

	/// <inheritdoc/>
	public Task<string> EmailDataToTextV1Async(EmailNotificationDataV1 request)
	{
		_textActive.Add(1);
		try
		{
			_textRuns.Add(1);
			return Task.FromResult(EmailText.Format(request));
		}
		finally
		{
			_textActive.Add(-1);
		}
	}

	private async Task<EmailNotificationResultV2> SendAsync(
		EmailNotificationDataV2 request, EmailSendInstruments instruments, bool wholeEntries, CancellationToken cancellationToken)
	{
		instruments.Active.Add(1);
		instruments.Runs.Add(1);
		try
		{
			using CancellationTokenSource timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			if (_settings.SendTimeout is { } sendTimeout)
			{
				timeoutSource.CancelAfter(sendTimeout);
			}

			EmailDraft draft = await EmailDraft.CreateAsync(request, _settings, wholeEntries, timeoutSource.Token).ConfigureAwait(false);
			MailboxAddress sender = Mailbox(new MailAddress(request.From));
			MailboxAddress[] to = Mailboxes(draft.To);
			MailboxAddress[] cc = Mailboxes(draft.Cc);
			MailboxAddress[] bcc = Mailboxes(draft.Bcc);

			using MimeMessage message = new();
			message.From.Add(sender);
			message.To.AddRange(to);
			message.Cc.AddRange(cc);
			message.ReplyTo.AddRange(Mailboxes(draft.ReplyTo));
			message.Subject = request.Subject ?? string.Empty;
			message.Headers.Replace(HeaderId.MessageId, draft.MessageId);
			message.Body = Body(request, draft.Attachments);

			// The blind copies are in the envelope only
			await DeliverAsync(message, sender, [.. to, .. cc, .. bcc], timeoutSource.Token).ConfigureAwait(false);
			return new EmailNotificationResultV2(draft.MessageId);
		}
		// The token of the step is the signal of the dispatcher; SendTimeout stays a failure of the step
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception)
		{
			instruments.Failures.Add(1);
			StepFailureException failure = EmailSendFailure.Create(exception, _settings.Credential);
			_logger?.LogException(failure.Message, failure);
			throw failure;
		}
		finally
		{
			instruments.Active.Add(-1);
		}
	}

	private async Task DeliverAsync(MimeMessage message, MailboxAddress sender, MailboxAddress[] recipients, CancellationToken cancellationToken)
	{
		using SmtpClient client = new();

		// Never Auto and never StartTlsWhenAvailable: a server that offers no STARTTLS gets nothing while UseSSL is set
		SecureSocketOptions security = _settings.UseSSL ? SecureSocketOptions.StartTls : SecureSocketOptions.None;
		await client.ConnectAsync(_settings.Host, _settings.Port, security, cancellationToken).ConfigureAwait(false);
		if (_settings.Credential is { } credential && (!string.IsNullOrEmpty(credential.UserName) || !string.IsNullOrEmpty(credential.Password)))
		{
			await client.AuthenticateAsync(credential, cancellationToken).ConfigureAwait(false);
		}

		_ = await client.SendAsync(new SmtpSendRequest(message, sender, recipients), cancellationToken).ConfigureAwait(false);

		// The server has the message: nothing from here on may fail the step, which would send it again. So the goodbye does
		// not take the token of the step, and MailKit ignores a failure of it
		using CancellationTokenSource quit = new(_quitTimeout);
		await client.DisconnectAsync(quit: true, quit.Token).ConfigureAwait(false);
	}

	// Read as the SmtpClient sender reads them, so that one entry holds the same addresses with both
	private static MailboxAddress[] Mailboxes(IReadOnlyList<string> entries)
	{
		MailAddressCollection parsed = [];
		foreach (string entry in entries)
		{
			parsed.Add(entry);
		}

		return [.. parsed.Select(Mailbox)];
	}

	// MailKit would send such an address to a server that never offered SMTPUTF8; SmtpClient refuses it
	private static MailboxAddress Mailbox(MailAddress address)
		=> Ascii.IsValid(address.User)
			? new MailboxAddress(address.DisplayName, address.Address)
			: throw EmailDraft.Refused("An address with a non-ASCII local part is not supported.");

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The message disposes its body, and a multipart body its parts.")]
	private static MimeEntity Body(EmailNotificationDataV2 request, IReadOnlyList<EmailDraftAttachment> attachments)
	{
		TextPart text = new(request.IsBodyHtml ? TextFormat.Html : TextFormat.Plain) { Text = request.Body ?? string.Empty };
		if (attachments.Count == 0)
		{
			return text;
		}

		Multipart mixed = new("mixed") { text };
		foreach (EmailDraftAttachment attachment in attachments)
		{
			mixed.Add(new MimePart(ContentType.Parse(attachment.MediaType))
			{
				Content = new MimeContent(new MemoryStream(attachment.Content, writable: false)),
				ContentDisposition = new ContentDisposition(ContentDisposition.Attachment),
				// Text is not re-encoded, so that its line endings arrive as they are
				ContentTransferEncoding = ContentEncoding.Base64,
				FileName = attachment.Name,
			});
		}

		return mixed;
	}
}
