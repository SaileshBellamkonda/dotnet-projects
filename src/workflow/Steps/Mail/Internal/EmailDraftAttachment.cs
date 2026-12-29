// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Text;
using System.Net.Mime;

using GoldBull.Utils.Files;

namespace GoldBull.Workflow.Steps.Mail.Internal;

/// <summary>One attachment with its content in memory.</summary>
/// <param name="Name">The name the recipient sees.</param>
/// <param name="MediaType">The media type, checked to be one.</param>
/// <param name="Content">The bytes of the attachment.</param>
/// <remarks>
/// A failure names an attachment by its number only: its path, its name and its content stay out of failures and logs, and the
/// exceptions of the file system, whose messages hold the path, are not kept.
/// </remarks>
internal sealed record EmailDraftAttachment(string Name, string MediaType, byte[] Content)
{
	private const string DEFAULT_MEDIA_TYPE = "application/octet-stream";

	/// <summary>Reads all attachments of a message, within <see cref="SmtpSettings.MaxAttachmentBytes"/> for all of them together.</summary>
	/// <param name="attachments">The attachments of the request, or <see langword="null"/> for none.</param>
	/// <param name="settings">The allowed roots and the size limit.</param>
	/// <param name="cancellationToken">A token that cancels the reading of a file.</param>
	/// <returns>A task that returns the attachments in the order they were given.</returns>
	/// <exception cref="StepFailureException">An attachment is refused, cannot be read or is too large.</exception>
	public static async Task<IReadOnlyList<EmailDraftAttachment>> ReadAllAsync(
		IEnumerable<EmailAttachmentV1>? attachments, SmtpSettings settings, CancellationToken cancellationToken)
	{
		List<EmailDraftAttachment> read = [];
		long remaining = settings.MaxAttachmentBytes;
		foreach (EmailAttachmentV1 attachment in attachments ?? [])
		{
			string label = string.Create(CultureInfo.InvariantCulture, $"attachment {read.Count + 1}");
			if (attachment is null || attachment.ContentBase64 is null == attachment.LocalPath is null)
			{
				throw EmailDraft.Refused($"Set ContentBase64 or LocalPath, and not both, for {label}.");
			}

			string mediaType = MediaTypeOf(attachment.ContentType, label);
			string? name = string.IsNullOrWhiteSpace(attachment.FileName) ? Path.GetFileName(attachment.LocalPath) : attachment.FileName;
			if (string.IsNullOrWhiteSpace(name))
			{
				throw EmailDraft.Refused($"A FileName is needed for {label}.");
			}

			EmailDraft.CheckOneLine(name, $"FileName of {label}");
			byte[] content = attachment.LocalPath is { } path
				? await ReadFileAsync(path, remaining, settings, label, cancellationToken).ConfigureAwait(false)
				: Decode(attachment.ContentBase64!, remaining, label);
			remaining -= content.Length;
			read.Add(new EmailDraftAttachment(name, mediaType, content));
		}

		return read;
	}

	private static string MediaTypeOf(string? contentType, string label)
	{
		if (contentType is null)
		{
			return DEFAULT_MEDIA_TYPE;
		}

		EmailDraft.CheckOneLine(contentType, $"ContentType of {label}");
		try
		{
			_ = new ContentType(contentType);
			return contentType;
		}
		catch (Exception exception) when (exception is FormatException or ArgumentException)
		{
			throw EmailDraft.Refused($"The ContentType of {label} is not a media type.");
		}
	}

	// The length of the bytes is known from the text, so a content over the limit is refused before they are made
	private static byte[] Decode(string base64, long limit, string label)
		=> !Base64.IsValid(base64.AsSpan(), out int length)
			? throw EmailDraft.Refused($"The ContentBase64 of {label} is not Base64.")
			: length > limit ? throw TooLarge(label) : Convert.FromBase64String(base64);

	private static async Task<byte[]> ReadFileAsync(string localPath, long limit, SmtpSettings settings, string label, CancellationToken cancellationToken)
	{
		try
		{
			string path = new ConfinedPathResolver(settings.AllowedRoots).Resolve(localPath, ConfinedPathIntent.Read);
			FileStream file = new(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 81_920, FileOptions.Asynchronous | FileOptions.SequentialScan);
			await using (file.ConfigureAwait(false))
			{
				if (file.CanSeek && file.Length > limit)
				{
					throw TooLarge(label);
				}

				// The length of a file that grows, or of a device, says nothing: what arrives is counted as well
				CappedStream capped = new(file, limit, leaveOpen: true);
				await using (capped.ConfigureAwait(false))
				{
					using MemoryStream content = new();
					try
					{
						await capped.CopyToAsync(content, cancellationToken).ConfigureAwait(false);
					}
					catch (IOException) when (capped.LimitExceeded)
					{
						throw TooLarge(label);
					}

					return content.ToArray();
				}
			}
		}
		catch (ConfinedPathException refusal)
		{
			throw EmailDraft.Refused($"The LocalPath of {label} may not be used ({refusal.Reason}).");
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
		{
			throw EmailDraft.Refused($"The file of {label} cannot be read ({exception.GetType().Name}).");
		}
	}

	private static StepFailureException TooLarge(string label)
		=> EmailDraft.Refused($"With {label}, the attachments are larger than SmtpSettings.MaxAttachmentBytes.");
}
