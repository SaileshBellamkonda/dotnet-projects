// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Mime;

namespace GoldBull.Workflow.Steps.Mail.Internal;

/// <summary>Version 2 of the send step: blind copies, attachments and a <c>Message-ID</c>.</summary>
internal sealed partial class SmtpEmailSteps
{
	/// <inheritdoc/>
	/// <exception cref="OperationCanceledException">
	/// Thrown, unwrapped, when the <paramref name="cancellationToken"/> is canceled.
	/// </exception>
	public async Task<EmailNotificationResultV2> SendEmailV2Async(EmailNotificationDataV2 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		_activeSendEmailV2.Add(1);
		_sendEmailRunCountV2.Add(1);
		try
		{
			using CancellationTokenSource timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			if (_smtpSettings.SendTimeout is { } sendTimeout)
			{
				timeoutSource.CancelAfter(sendTimeout);
			}

			EmailDraft draft = await EmailDraft.CreateAsync(request, _smtpSettings, wholeEntries: true, timeoutSource.Token).ConfigureAwait(false);
			using SmtpClient smtpClient = GetSmtpClient();
			using MailMessage mailMessage = CreateMessage(request, draft);
			await smtpClient.SendMailAsync(mailMessage, timeoutSource.Token).ConfigureAwait(false);
			return new EmailNotificationResultV2(draft.MessageId);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception ex)
		{
			_sendEmailFailureCountV2.Add(1);
			StepFailureException failure = EmailSendFailure.Create(ex, _smtpSettings.Credential);
			_logger?.LogException(failure.Message, failure);
			throw failure;
		}
		finally
		{
			_activeSendEmailV2.Add(-1);
		}
	}

	private static MailMessage CreateMessage(EmailNotificationDataV2 request, EmailDraft draft)
	{
		MailMessage message = new();
		try
		{
			message.From = new MailAddress(request.From);
			message.Subject = request.Subject;
			message.Body = request.Body;
			message.IsBodyHtml = request.IsBodyHtml;
			Add(message.To, draft.To);
			Add(message.CC, draft.Cc);
			Add(message.Bcc, draft.Bcc);
			Add(message.ReplyToList, draft.ReplyTo);
			message.Headers.Add("Message-ID", draft.MessageId);
			foreach (EmailDraftAttachment attachment in draft.Attachments)
			{
				message.Attachments.Add(CreateAttachment(attachment));
			}

			return message;
		}
		catch
		{
			message.Dispose();
			throw;
		}
	}

	private static void Add(MailAddressCollection collection, IReadOnlyList<string> addresses)
	{
		foreach (string address in addresses)
		{
			collection.Add(address);
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The message disposes its attachments, and each attachment its stream.")]
	private static Attachment CreateAttachment(EmailDraftAttachment draft)
	{
		Attachment attachment = new(new MemoryStream(draft.Content, writable: false), new ContentType(draft.MediaType))
		{
			Name = draft.Name,
			// Text is not re-encoded, so that its line endings arrive as they are
			TransferEncoding = TransferEncoding.Base64,
		};
		attachment.ContentDisposition!.FileName = draft.Name;
		return attachment;
	}
}
