// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Utils.Files;

using MailKit;

using MimeKit;

namespace GoldBull.Workflow.Steps.Mail.Internal;

/// <content>Saving an attachment. The target is treated as the file and download steps treat theirs.</content>
internal sealed partial class MailKitMailboxSteps
{
	private const UnixFileMode PERMISSION_BITS =
		UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
		| UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute
		| UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;

	/// <inheritdoc/>
	public Task<MailboxSaveAttachmentResultV1> SaveAttachmentV1Async(
		MailboxSaveAttachmentRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		ConfinedPathResolver resolver = new(options.AllowedRoots);
		string destination = string.Empty;
		return RunAsync(
			request.Connection,
			context,
			() =>
			{
				Check(request.Folder);
				CheckUid(request.Uid, request.UidValidity);
				if (request.Attachment < 0)
				{
					throw Refused("The position of an attachment is 0 or more.");
				}

				// Before the server is contacted
				destination = Destination(resolver, request.LocalPath);
			},
			request.Folder,
			FolderAccess.ReadOnly,
			(_, folder, token) => SaveAsync(folder, request, resolver, destination, token),
			cancellationToken);
	}

	private async Task<MailboxSaveAttachmentResultV1> SaveAsync(
		IMailFolder folder, MailboxSaveAttachmentRequestV1 request, ConfinedPathResolver resolver, string destination, CancellationToken cancellationToken)
	{
		CheckValidity(folder, request.Uid, request.UidValidity);

		using MemoryStream decoded = new();
		string? name;
		string mediaType;
		Stream content = await FetchAsync(folder, request.Uid, cancellationToken).ConfigureAwait(false);
		await using (content.ConfigureAwait(false))
		{
			// A part that is cut would be written as if it were whole
			if (content.Length > options.MaxMessageBytes)
			{
				throw Refused("The message is larger than MailKitMailboxOptions.MaxMessageBytes, so its attachments cannot be read whole.");
			}

			using MimeMessage message = await MailboxMessageReader.ParseAsync(content, cancellationToken).ConfigureAwait(false);
			MimeEntity part = message.Attachments.ElementAtOrDefault(request.Attachment)
				?? throw Refused($"The message has no attachment {request.Attachment}.");
			(name, mediaType) = MailboxMessageReader.Describe(part);

			// Decoding never makes more bytes than the message holds, which the limit above bounds
			switch (part)
			{
				case MimePart { Content: { } encoded }:
					await encoded.DecodeToAsync(decoded, cancellationToken).ConfigureAwait(false);
					break;
				case MessagePart { Message: { } attached }:
					await attached.WriteToAsync(decoded, cancellationToken).ConfigureAwait(false);
					break;
				case MimePart:
					// A file without content
					break;
				default:
					throw Refused($"The attachment {request.Attachment} is not a file.");
			}
		}

		ReadOnlyMemory<byte> bytes = decoded.GetBuffer().AsMemory(0, (int)decoded.Length);
		MailboxSaveAttachmentResultV1 result = new(destination, bytes.Length, Convert.ToHexStringLower(SHA256.HashData(bytes.Span)), name, mediaType);
		try
		{
			if (File.Exists(destination) && !request.Overwrite)
			{
				// A step that runs again finds what it wrote
				return await HoldsAsync(destination, bytes, cancellationToken).ConfigureAwait(false)
					? result
					: throw Refused("The local path has a file that may not be replaced.");
			}

			_ = await AtomicFileWriter.WriteAsync(
				destination,
				request.Overwrite,
				newFile => ReplacedMode(destination, newFile),
				async (target, token) =>
				{
					// Resolved again once the temporary file exists, so that a folder that became a link since the first check gets no content
					if (!string.Equals(Destination(resolver, request.LocalPath), destination, StringComparison.Ordinal))
					{
						throw Refused("The local path changed while the step ran.");
					}

					await target.WriteAsync(bytes, token).ConfigureAwait(false);
				},
				cancellationToken).ConfigureAwait(false);
			return result;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			throw Refused($"The attachment cannot be written to the local path ({exception.GetType().Name}).");
		}
	}

	// The file the path names, which is below an allowed root and can be written
	private static string Destination(ConfinedPathResolver resolver, string localPath)
	{
		if (string.IsNullOrWhiteSpace(localPath) || localPath.Contains('\0', StringComparison.Ordinal))
		{
			throw Refused("The local path is empty or holds a null character.");
		}

		string destination;
		try
		{
			destination = resolver.Resolve(localPath, ConfinedPathIntent.Write);
		}
		catch (ConfinedPathException refusal)
		{
			// The reason only: a link target is not the workflow's to read
			throw Refused($"The local path may not be used ({refusal.Reason}).");
		}

		// The temporary file lies beside its target, which for a root is outside every root
		if (Path.EndsInDirectorySeparator(destination) || resolver.IsRoot(destination) || Directory.Exists(destination))
		{
			throw Refused("No file is written to a folder or a configured root.");
		}

		return Directory.Exists(Path.GetDirectoryName(destination)) ? destination : throw Refused("There is no folder for the local path.");
	}

	private static async Task<bool> HoldsAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
	{
		FileStream file = new(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 81_920, FileOptions.Asynchronous | FileOptions.SequentialScan);
		await using (file.ConfigureAwait(false))
		{
			if (file.Length != bytes.Length)
			{
				return false;
			}

			byte[] digest = await SHA256.HashDataAsync(file, cancellationToken).ConfigureAwait(false);
			return digest.AsSpan().SequenceEqual(SHA256.HashData(bytes.Span));
		}
	}

	// A replaced file keeps its permissions, so that the new content is no wider than what was there
	private static UnixFileMode ReplacedMode(string destination, UnixFileMode newFile)
		=> !OperatingSystem.IsWindows() && File.Exists(destination) ? File.GetUnixFileMode(destination) & PERMISSION_BITS : newFile;
}
