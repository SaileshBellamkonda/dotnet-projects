// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using MimeKit;

namespace GoldBull.Workflow.Steps.Mail.Internal;

/// <summary>Reads what a step returns out of the bytes of a message.</summary>
/// <remarks>
/// The sender of the mail wrote these bytes. MimeKit parses them with a bound on how deeply parts are nested, and every value that goes into the
/// history of the workflow is cut.
/// </remarks>
internal static class MailboxMessageReader
{
	private const int MAX_NESTING = 32;
	private const int MAX_ENTRIES = 100;
	private const int MAX_SUBJECT = 1000;
	private const int MAX_ADDRESS = 512;
	private const int MAX_MESSAGE_ID = 512;
	private const int MAX_FILE_NAME = 255;
	private const int MAX_MEDIA_TYPE = 127;

	/// <summary>Reads a message, or the start of one.</summary>
	/// <param name="content">The bytes of the message, at most one more than <paramref name="maxBytes"/>.</param>
	/// <param name="maxBytes">The most bytes that are parsed.</param>
	/// <param name="maxBodyCharacters">The most characters of the body that are returned.</param>
	/// <param name="uid">The UID of the message.</param>
	/// <param name="uidValidity">The UID validity of the folder.</param>
	/// <param name="cancellationToken">A token that cancels the parsing.</param>
	/// <returns>A task that returns the message.</returns>
	/// <exception cref="StepFailureException">The bytes cannot be read as a message.</exception>
	public static async Task<MailboxMessageV1> ReadAsync(
		Stream content, int maxBytes, int maxBodyCharacters, uint uid, uint uidValidity, CancellationToken cancellationToken)
	{
		bool cut = content.Length > maxBytes;
		if (cut)
		{
			content.SetLength(maxBytes);
		}

		MimeMessage message = await ParseAsync(content, cancellationToken).ConfigureAwait(false);

		using (message)
		{
			string? body = message.TextBody;
			bool html = false;
			if (body is null)
			{
				body = message.HtmlBody;
				html = body is not null;
			}

			return new MailboxMessageV1(
				uid,
				uidValidity,
				Addresses(message.From),
				Addresses(message.To),
				Addresses(message.Cc),
				Addresses(message.ReplyTo),
				Cut(message.Subject ?? string.Empty, MAX_SUBJECT),
				message.Date == DateTimeOffset.MinValue ? null : message.Date,
				string.IsNullOrEmpty(message.MessageId) ? null : Cut($"<{message.MessageId}>", MAX_MESSAGE_ID),
				body is null ? null : Cut(body, maxBodyCharacters),
				html,
				cut || body?.Length > maxBodyCharacters,
				cut,
				[
					.. message.Attachments.Take(MAX_ENTRIES).Select(static part =>
					{
						(string? name, string mediaType) = Describe(part);
						return new MailboxAttachmentV1(name, mediaType);
					}),
				]);
		}
	}

	/// <summary>Parses a message with a bound on how deeply its parts are nested.</summary>
	/// <param name="content">The bytes of the message, or of its start.</param>
	/// <param name="cancellationToken">A token that cancels the parsing.</param>
	/// <returns>A task that returns the message, which the caller disposes.</returns>
	/// <exception cref="StepFailureException">The bytes cannot be read as a message.</exception>
	public static async Task<MimeMessage> ParseAsync(Stream content, CancellationToken cancellationToken)
	{
		content.Position = 0;
		ParserOptions parser = ParserOptions.Default.Clone();
		parser.MaxMimeDepth = MAX_NESTING;
		try
		{
			return await MimeMessage.LoadAsync(parser, content, cancellationToken).ConfigureAwait(false);
		}
		catch (FormatException)
		{
			throw new StepFailureException("The message cannot be read as MIME.", (FailureDetails?)null);
		}
	}

	/// <summary>Reads what the sender says about an attachment, cut as the results return it.</summary>
	/// <param name="part">The attachment.</param>
	/// <returns>The file name, or <see langword="null"/> when there is none, and the media type.</returns>
	public static (string? Name, string MediaType) Describe(MimeEntity part)
		=> ((part.ContentDisposition?.FileName ?? part.ContentType.Name) is { } name ? Cut(name, MAX_FILE_NAME) : null,
			Cut(part.ContentType.MimeType, MAX_MEDIA_TYPE));

	private static string[] Addresses(InternetAddressList addresses)
		=> [.. addresses.Take(MAX_ENTRIES).Select(static address => Cut(address.ToString(), MAX_ADDRESS))];

	// Never between the two halves of one character
	private static string Cut(string value, int length)
		=> value.Length <= length ? value : value[..(char.IsHighSurrogate(value[length - 1]) ? length - 1 : length)];
}
