// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.IO.Compression;
using System.Runtime.CompilerServices;

namespace GoldBull.Workflow.Steps.Files.Internal;

/// <summary>Extract. The archive is taken to be hostile.</summary>
internal sealed partial class FilesSteps
{
	private async Task<FileExtractResultV1> ExtractAsync(FileExtractRequestV1 request, CancellationToken cancellationToken)
	{
		if (request.Format is { } given && !Enum.IsDefined(given))
		{
			throw Refusal.Because("The format is not one of Zip, Tar, TarGz and GZip.");
		}

		string source = Resolve(request.Source, ConfinedPathIntent.Read);
		string destination = Resolve(request.Destination, ConfinedPathIntent.Write);
		FileArchiveFormat format = request.Format ?? FormatOf(request.Source);

		FileAttributes? existing = FileContent.Attributes(destination);
		if (existing is { } attributes)
		{
			if (!request.Overwrite)
			{
				throw Refusal.Because($"'{destination}' exists and may not be replaced.");
			}

			if (((attributes & FileAttributes.Directory) != 0) == (format == FileArchiveFormat.GZip))
			{
				throw Refusal.Because(format == FileArchiveFormat.GZip ? $"'{destination}' is a folder." : $"'{destination}' is not a folder.");
			}
		}

		try
		{
			return format == FileArchiveFormat.GZip
				? await ExtractFileAsync(request, source, destination, existing is not null, cancellationToken).ConfigureAwait(false)
				: await ExtractTreeAsync(request, source, Path.TrimEndingDirectorySeparator(destination), format, existing is not null, cancellationToken)
					.ConfigureAwait(false);
		}
		catch (PathTooLongException)
		{
			// The message of the file system would repeat a name from the archive
			throw Refusal.Because("A name in the archive is too long for the destination.");
		}
		catch (Exception exception) when (exception is InvalidDataException or EndOfStreamException or FormatException)
		{
			// The message of the reader may hold a piece of the content
			throw Refusal.Because($"'{source}' is cut off or is not a usable {format} archive.");
		}
	}

	private static FileArchiveFormat FormatOf(string source)
	{
		bool Ends(string ending) => source.EndsWith(ending, StringComparison.OrdinalIgnoreCase);

		if (Ends(".tar.gz") || Ends(".tgz"))
		{
			return FileArchiveFormat.TarGz;
		}

		if (Ends(".gz"))
		{
			return FileArchiveFormat.GZip;
		}

		if (Ends(".tar"))
		{
			return FileArchiveFormat.Tar;
		}

		return Ends(".zip") ? FileArchiveFormat.Zip : throw Refusal.Because($"The name of '{source}' does not tell its format; give Format.");
	}

	// One file, so the atomic write is all that is needed
	private async Task<FileExtractResultV1> ExtractFileAsync(
		FileExtractRequestV1 request,
		string source,
		string destination,
		bool exists,
		CancellationToken cancellationToken)
	{
		long limit = Math.Min(options.MaxExtractedBytes, options.MaxFileBytes);
		UnixFileMode? replaced = exists ? FileContent.ModeOf(destination) : null;
		FileStream archive = FileContent.Open(source, options.MaxFileBytes);
		await using (archive.ConfigureAwait(false))
		{
			// No gzip file is shorter than this, and an empty one would pass for one of no content
			if (archive.Length < 20)
			{
				throw new InvalidDataException("Not a gzip file.");
			}

			UnixFileMode? mode = FileContent.ModeOf(archive.SafeFileHandle);
			long byteCount = await StoreAsync(
				request.Destination,
				destination,
				request.Overwrite,
				FileContent.Narrowed(replaced, mode),
				async (target, token) =>
				{
					WholeGZipStream content = new(archive);
					await using (content.ConfigureAwait(false))
					{
						CappedStream capped = new(content, limit, leaveOpen: true);
						await using (capped.ConfigureAwait(false))
						{
							try
							{
								await capped.CopyToAsync(target, token).ConfigureAwait(false);
							}
							catch (IOException) when (capped.LimitExceeded)
							{
								throw Refusal.Because($"The content expands to more than {limit} bytes.");
							}
						}
					}
				},
				cancellationToken).ConfigureAwait(false);

			return new FileExtractResultV1(destination, 1, byteCount);
		}
	}

	// The whole archive is unpacked into a temporary folder on the volume of the destination before anything of it is put in place
	private async Task<FileExtractResultV1> ExtractTreeAsync(
		FileExtractRequestV1 request,
		string source,
		string destination,
		FileArchiveFormat format,
		bool exists,
		CancellationToken cancellationToken)
	{
		string? holder = exists ? destination : Path.GetDirectoryName(destination);
		if (holder is null || FileContent.Attributes(holder) is not { } attributes || (attributes & FileAttributes.Directory) == 0)
		{
			throw Refusal.Because($"The folder that is to hold '{destination}' does not exist.");
		}

		string temporary = Path.Join(holder, $".{Guid.NewGuid():N}.tmp");
		RequireTarget(temporary, isFolder: true, destination);
		FileStream archive = FileContent.Open(source, options.MaxFileBytes);
		await using ConfiguredAsyncDisposable closing = archive.ConfigureAwait(false);

		// Nobody else may look inside or swap something there while it is filled
		if (OperatingSystem.IsWindows())
		{
			Directory.CreateDirectory(temporary);
		}
		else
		{
			Directory.CreateDirectory(temporary, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
		}

		try
		{
			string content = Directory.CreateDirectory(Path.Join(temporary, "content")).FullName;
			ExtractedTree tree = await UnpackAsync(archive, content, format, cancellationToken).ConfigureAwait(false);
			cancellationToken.ThrowIfCancellationRequested();
			Install(tree, content, request.Destination, destination, exists);
			return new FileExtractResultV1(destination, tree.Files.Count, tree.ByteCount);
		}
		catch (Exception exception) when (exception is ConfinedPathException or UnauthorizedAccessException or (IOException and not PathTooLongException))
		{
			// These name the path they failed on, which holds names from the archive, so neither message nor exception goes on
			string reason = exception is ConfinedPathException refused ? refused.Reason.ToString() : exception.GetType().Name;
			throw Refusal.Because($"An entry of the archive could not be put below '{destination}' ({reason}).");
		}
		finally
		{
			Discard(temporary);
		}
	}

	private async Task<ExtractedTree> UnpackAsync(FileStream archive, string folder, FileArchiveFormat format, CancellationToken cancellationToken)
	{
		ExtractedTree tree = new(
			folder,
			options.MaxArchiveEntries,
			options.MaxExtractedBytes,
			options.MaxFileBytes,
			FileContent.ModeOf(archive.SafeFileHandle));

		if (format == FileArchiveFormat.Zip)
		{
			await ArchiveReader.ZipAsync(archive, tree, options.MaxArchiveEntries, cancellationToken).ConfigureAwait(false);
		}
		else if (format == FileArchiveFormat.Tar)
		{
			await ArchiveReader.TarAsync(archive, tree, options.MaxArchiveEntries, cancellationToken).ConfigureAwait(false);
		}
		else
		{
			GZipStream expanded = new(archive, CompressionMode.Decompress, leaveOpen: true);
			await using (expanded.ConfigureAwait(false))
			{
				await ArchiveReader.TarAsync(expanded, tree, options.MaxArchiveEntries, cancellationToken).ConfigureAwait(false);
			}
		}

		return tree;
	}

	// Every target is judged before the first one is touched, so a refused one leaves the destination as it was. Nothing here is
	// cancelled: a move that stopped half way would leave a mix of old and new files.
	private void Install(ExtractedTree tree, string content, string requested, string destination, bool exists)
	{
		if (!string.Equals(Path.TrimEndingDirectorySeparator(Resolve(requested, ConfinedPathIntent.Write)), destination, StringComparison.Ordinal))
		{
			throw Refusal.Because($"'{destination}' changed while the step ran.");
		}

		foreach (string folder in tree.Folders)
		{
			RequireTarget(Path.Join(destination, folder), isFolder: true, destination);
		}

		foreach (string file in tree.Files)
		{
			RequireTarget(Path.Join(destination, file), isFolder: false, destination);
		}

		if (!exists)
		{
			Directory.Move(content, destination);
			return;
		}

		foreach (string folder in tree.Folders)
		{
			string target = Path.Join(destination, folder);
			RequireTarget(target, isFolder: true, destination);
			Directory.CreateDirectory(target);
		}

		foreach (string file in tree.Files)
		{
			string target = Path.Join(destination, file);
			RequireTarget(target, isFolder: false, destination);
			string unpacked = Path.Join(content, file);
			KeepPermissions(target, unpacked);
			File.Move(unpacked, target, overwrite: true);
		}
	}

	// A target has to be the place its name says: no link on the way to it, not even one that stays within the roots. The target
	// holds a name from the archive, so a refusal names the destination only.
	private void RequireTarget(string target, bool isFolder, string destination)
	{
		if (!string.Equals(Resolve(target, ConfinedPathIntent.Write), target, StringComparison.Ordinal))
		{
			throw Refusal.Because($"A target below '{destination}' is a link or lies behind one.");
		}

		if (FileContent.Attributes(target) is { } attributes && ((attributes & FileAttributes.Directory) != 0) != isFolder)
		{
			throw Refusal.Because(isFolder ? $"A file below '{destination}' is where a folder is to go." : $"A folder below '{destination}' is where a file is to go.");
		}
	}

	// A replaced file lends its permissions to the new one, as far as the archive allows them
	private static void KeepPermissions(string replaced, string unpacked)
	{
		if (!OperatingSystem.IsWindows() && File.Exists(replaced))
		{
			UnixFileMode current = File.GetUnixFileMode(unpacked);
			UnixFileMode kept = File.GetUnixFileMode(replaced) & current;
			if (kept != current)
			{
				File.SetUnixFileMode(unpacked, kept);
			}
		}
	}

	// A failure here must not replace the failure that led to the clean-up
	private void Discard(string temporary)
	{
		try
		{
			Directory.Delete(temporary, recursive: true);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			if (logger is not null)
			{
				LogLeftBehind(logger, temporary, exception.GetType().Name);
			}
		}
	}

	[LoggerMessage(EventId = 2102, Level = LogLevel.Warning, Message = "Files/Extract could not remove {Path}: {Error}")]
	private static partial void LogLeftBehind(ILogger logger, string path, string error);
}
