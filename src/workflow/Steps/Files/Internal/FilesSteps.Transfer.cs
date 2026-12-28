// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Workflow.Steps.Files.Internal;

/// <summary>Copy and move.</summary>
internal sealed partial class FilesSteps
{
	private async Task<FileTransferResultV1> TransferAsync(FileTransferRequestV1 request, bool move, CancellationToken cancellationToken)
	{
		// Both are judged before anything is opened. A move removes its source, so that takes the write intent and the name as given.
		string source = move
			? Resolve(request.Source, ConfinedPathIntent.Write, followLastSegment: false)
			: Resolve(request.Source, ConfinedPathIntent.Read);
		string destination = Resolve(request.Destination, ConfinedPathIntent.Write);
		if (move)
		{
			RequireNoRoot(source);
		}

		if (FileContent.Attributes(source) is not { } attributes)
		{
			// A move that runs again finds its source gone and the destination there
			return move && FileContent.IsFile(destination)
				? new FileTransferResultV1(destination, AlreadyDone: true)
				: throw Refusal.Because($"The file '{source}' does not exist.");
		}

		if (move && (attributes & FileAttributes.ReparsePoint) != 0)
		{
			throw Refusal.Because($"'{source}' is a link, which is not moved.");
		}

		if ((attributes & FileAttributes.Directory) != 0)
		{
			throw Refusal.Because($"'{source}' is a folder.");
		}

		if (string.Equals(source, destination, StringComparison.Ordinal))
		{
			return new FileTransferResultV1(destination, AlreadyDone: true);
		}

		bool alreadyDone = false;
		long length;
		DateTime modified;
		UnixFileMode? replaced = null;
		FileStream content = FileContent.Open(source, options.MaxFileBytes);
		await using (content.ConfigureAwait(false))
		{
			length = content.Length;
			modified = File.GetLastWriteTimeUtc(content.SafeFileHandle);
			if (FileContent.Attributes(destination) is { } existing)
			{
				if ((existing & FileAttributes.Directory) != 0)
				{
					throw Refusal.Because($"'{destination}' is a folder.");
				}

				(byte[] digest, _) = await FileContent
					.DigestAsync(content, HashAlgorithmName.SHA256, options.MaxFileBytes, copy: null, cancellationToken)
					.ConfigureAwait(false);
				alreadyDone = await FileContent.HoldsAsync(destination, length, digest, cancellationToken).ConfigureAwait(false);
				if (!alreadyDone && !request.Overwrite)
				{
					throw Refusal.Because($"'{destination}' holds other content and may not be replaced.");
				}

				content.Position = 0;
				replaced = FileContent.ModeOf(destination);
			}

			if (!alreadyDone)
			{
				// A new destination takes the permissions of the source; a replaced one keeps only those that both allow
				UnixFileMode? mode = FileContent.ModeOf(content.SafeFileHandle);
				await StoreAsync(
					request.Destination,
					destination,
					request.Overwrite,
					FileContent.Narrowed(replaced ?? mode, mode),
					(target, token) => FileContent.DigestAsync(content, HashAlgorithmName.SHA256, options.MaxFileBytes, target, token),
					cancellationToken).ConfigureAwait(false);
			}
		}

		if (move)
		{
			RemoveMoved(source, destination, length, modified);
		}

		return new FileTransferResultV1(destination, alreadyDone);
	}

	// The source is first renamed within its folder. Should the destination vanish with it, both names meant one file (a second name of
	// a folder, or a file system that ignores case). Should the renamed file differ, it changed while it was copied. In both cases the
	// name is given back and nothing is deleted.
	private static void RemoveMoved(string source, string destination, long length, DateTime modified)
	{
		string claimed = Path.Join(Path.GetDirectoryName(source), $".{Guid.NewGuid():N}.tmp");
		File.Move(source, claimed);
		try
		{
			if (!File.Exists(destination))
			{
				throw Refusal.Because($"'{source}' and '{destination}' name the same file.");
			}

			FileInfo file = new(claimed);
			if (file.Length != length || file.LastWriteTimeUtc != modified)
			{
				throw Refusal.Because($"'{source}' changed while it was moved.");
			}

			File.Delete(claimed);
		}
		catch
		{
			GiveBack(claimed, source);
			throw;
		}
	}

	private static void GiveBack(string claimed, string source)
	{
		try
		{
			File.Move(claimed, source);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			throw Refusal.Because($"'{source}' could not be given its name back; the file is at '{claimed}'.");
		}
	}
}
