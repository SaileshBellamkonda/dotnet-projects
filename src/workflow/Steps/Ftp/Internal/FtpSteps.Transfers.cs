// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Utils.Files;

namespace GoldBull.Workflow.Steps.Ftp.Internal;

// Upload and download, and what they ask of the files of the worker
internal sealed partial class FtpSteps
{
	private const int STREAM_BUFFER_SIZE = 81_920;

	private const UnixFileMode PERMISSION_BITS =
		UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
		| UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute
		| UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;

	/// <inheritdoc/>
	public Task<FtpTransferResultV1> UploadV1Async(FtpUploadRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return RunAsync(request.Connection, context, () => Upload(request), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<FtpTransferResultV1> DownloadV1Async(FtpDownloadRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return RunAsync(request.Connection, context, () => Download(request), cancellationToken);
	}

	// Everything that can be refused without the server is refused here
	private Func<IFtpConnection, CancellationToken, Task<FtpTransferResultV1>> Upload(FtpUploadRequestV1 request)
	{
		RequirePath(request.RemotePath);
		RequireNewName(request.RemotePath[(request.RemotePath.LastIndexOf('/') + 1)..], request.RemotePath);
		bool fromFile = !string.IsNullOrWhiteSpace(request.LocalPath);
		if (fromFile == (request.InlineContentBase64 is not null))
		{
			throw Refused("Exactly one of LocalPath and InlineContentBase64 has to be set.");
		}

		string? localPath = null;
		byte[] content = [];
		if (fromFile)
		{
			localPath = ResolveLocalPath(request.LocalPath!, ConfinedPathIntent.Read);
			FileInfo file = new(localPath);
			if (!file.Exists)
			{
				throw Refused($"There is no file at LocalPath '{request.LocalPath}'.");
			}

			if (file.Length > options.MaxFileBytes)
			{
				throw Refused($"The file is larger than FtpStepOptions.MaxFileBytes ({options.MaxFileBytes}).");
			}
		}
		else
		{
			content = Decode(request.InlineContentBase64!);
		}

		return async (session, cancellationToken) =>
		{
			long started = Stopwatch.GetTimestamp();
			if (!request.Overwrite && await session.FindAsync(request.RemotePath, options.MaxListVisitedEntries, cancellationToken).ConfigureAwait(false) is not null)
			{
				throw Refused($"'{request.RemotePath}' exists on the server and may not be replaced.");
			}

			if (request.CreateRemoteDirectory)
			{
				await CreateParentsAsync(session, request.RemotePath, cancellationToken).ConfigureAwait(false);
			}

			Stream source = localPath is null
				? new MemoryStream(content, writable: false)
				: new FileStream(localPath, FileMode.Open, FileAccess.Read, FileShare.Read, STREAM_BUFFER_SIZE, useAsync: true);
			await using ConfiguredAsyncDisposable sourceScope = source.ConfigureAwait(false);

			// A file that grows while it is sent does not pass the limit either
			using CappedStream bounded = new(source, options.MaxFileBytes, leaveOpen: true);
			using SHA256 digest = SHA256.Create();
			CryptoStream hashed = new(bounded, digest, CryptoStreamMode.Read, leaveOpen: true);
			await using ConfiguredAsyncDisposable hashedScope = hashed.ConfigureAwait(false);
			await session.UploadAsync(request.ComputeSha256 ? hashed : bounded, request.RemotePath, cancellationToken).ConfigureAwait(false);

			long byteCount = source.Position;

			// A server can confirm a transfer of which it kept a part only
			long? held = await session.SizeAsync(request.RemotePath, cancellationToken).ConfigureAwait(false);
			if (held is not null && held != byteCount)
			{
				throw Refused($"The server holds {held} bytes of '{request.RemotePath}' after {byteCount} were sent.");
			}

			_bytes.Record(byteCount);
			return new FtpTransferResultV1(
				request.RemotePath,
				localPath,
				byteCount,
				request.ComputeSha256 ? Convert.ToHexString(digest.Hash!) : null,
				Duration: Stopwatch.GetElapsedTime(started));
		};
	}

	private Func<IFtpConnection, CancellationToken, Task<FtpTransferResultV1>> Download(FtpDownloadRequestV1 request)
	{
		RequirePath(request.RemotePath);
		bool toFile = !string.IsNullOrWhiteSpace(request.LocalPath);
		if (toFile == request.ReturnInlineContent)
		{
			throw Refused("Exactly one of LocalPath and ReturnInlineContent has to be set.");
		}

		string? localPath = toFile ? ResolveLocalPath(request.LocalPath!, ConfinedPathIntent.Write) : null;
		long limit = toFile ? options.MaxFileBytes : Math.Min(options.MaxInlineBytes, options.MaxFileBytes);
		string limitName = toFile || options.MaxFileBytes < options.MaxInlineBytes ? "FtpStepOptions.MaxFileBytes" : "FtpStepOptions.MaxInlineBytes";

		return async (session, cancellationToken) =>
		{
			long started = Stopwatch.GetTimestamp();
			FtpRemoteEntry entry = await session.FindAsync(request.RemotePath, options.MaxListVisitedEntries, cancellationToken).ConfigureAwait(false)
				?? throw Refused($"There is no file at '{request.RemotePath}' on the server.");
			if (entry.IsDirectory)
			{
				throw Refused($"'{request.RemotePath}' is a folder.");
			}

			StepFailureException tooLarge = Refused($"'{request.RemotePath}' is larger than {limitName} ({limit}).");
			if (entry.Size > limit)
			{
				throw tooLarge;
			}

			using SHA256 digest = SHA256.Create();

			// Writes the content to the target, within the limit, and refuses one that is shorter than the server said
			async Task ReceiveAsync(Stream target, CancellationToken token)
			{
				using CappedStream bounded = new(target, limit, leaveOpen: true);
				CryptoStream hashed = new(bounded, digest, CryptoStreamMode.Write, leaveOpen: true);
				await using ConfiguredAsyncDisposable hashedScope = hashed.ConfigureAwait(false);
				try
				{
					await session.DownloadAsync(request.RemotePath, hashed, token).ConfigureAwait(false);
				}
				catch (IOException) when (bounded.LimitExceeded)
				{
					throw tooLarge;
				}

				await hashed.FlushFinalBlockAsync(token).ConfigureAwait(false);

				// A data connection that is cut off can end like one that is complete
				if (target.Length < entry.Size)
				{
					throw Refused($"The server sent {target.Length} of the {entry.Size} bytes of '{request.RemotePath}'.");
				}
			}

			long byteCount;
			string? content = null;
			if (localPath is null)
			{
				using MemoryStream buffer = new();
				await ReceiveAsync(buffer, cancellationToken).ConfigureAwait(false);
				byteCount = buffer.Length;
				content = Convert.ToBase64String(buffer.GetBuffer(), 0, (int)buffer.Length);
			}
			else
			{
				byteCount = await WriteAsync(localPath, request.Overwrite, ReceiveAsync, cancellationToken).ConfigureAwait(false);
			}

			_bytes.Record(byteCount);
			return new FtpTransferResultV1(
				request.RemotePath,
				localPath,
				byteCount,
				request.ComputeSha256 ? Convert.ToHexString(digest.Hash!) : null,
				content,
				Stopwatch.GetElapsedTime(started));
		};
	}

	// The file appears complete or not at all, and a replaced one keeps its permission bits
	private Task<long> WriteAsync(string destination, bool overwrite, Func<Stream, CancellationToken, Task> receive, CancellationToken cancellationToken)
		=> AtomicFileWriter.WriteAsync(
			destination,
			overwrite,
			newFile => !OperatingSystem.IsWindows() && File.Exists(destination) ? File.GetUnixFileMode(destination) & PERMISSION_BITS : newFile,
			(target, token) => string.Equals(ResolveLocalPath(destination, ConfinedPathIntent.Write), destination, StringComparison.Ordinal)
				// Resolved again once the temporary file exists, so that a folder that became a link since the first check gets no content
				? receive(target, token)
				: throw Refused($"LocalPath '{destination}' is not allowed: it changed while the step ran."),
			cancellationToken);

	// The canonical path below an allowed folder, with links followed
	private string ResolveLocalPath(string localPath, ConfinedPathIntent intent)
	{
		ConfinedPathResolver resolver = new(options.AllowedRoots.Where(static root => !string.IsNullOrWhiteSpace(root)));
		string resolved;
		try
		{
			resolved = resolver.Resolve(localPath, intent);
		}
		catch (ConfinedPathException refusal)
		{
			string reason = refusal.Reason switch
			{
				ConfinedPathReason.NoRoots => "no FtpStepOptions.AllowedRoots are configured, so every LocalPath is rejected",
				ConfinedPathReason.NotAbsolute => "it is not an absolute path",
				ConfinedPathReason.TooManyLinks => "it resolves through too many nested symlinks",
				ConfinedPathReason.UnresolvableLink => $"'{refusal.Component}' is a reparse point this provider cannot resolve",
				_ => "it does not resolve inside any configured FtpStepOptions.AllowedRoots",
			};
			throw Refused($"LocalPath '{localPath}' is not allowed: {reason}.");
		}

		// A download writes its temporary file beside the target, which for a root is outside every root
		return intent == ConfinedPathIntent.Write && (resolver.IsRoot(resolved) || Directory.Exists(resolved))
			? throw Refused($"LocalPath '{localPath}' is not allowed: it is a folder or a configured root, where no file is written.")
			: resolved;
	}

	private byte[] Decode(string base64)
	{
		long limit = Math.Min(options.MaxInlineBytes, options.MaxFileBytes);
		StepFailureException tooLarge = Refused($"The inline content is larger than {limit} bytes (FtpStepOptions.MaxInlineBytes). Use LocalPath.");

		// Refused by its length before it is decoded
		if ((((long)base64.Length / 4) * 3) - 2 > limit)
		{
			throw tooLarge;
		}

		byte[] content;
		try
		{
			content = Convert.FromBase64String(base64);
		}
		catch (FormatException)
		{
			throw Refused("InlineContentBase64 is not valid Base64.");
		}

		return content.LongLength <= limit ? content : throw tooLarge;
	}

	// What every path of a request has to be, before anything is sent
	private static void RequirePath(string remotePath)
	{
		if (string.IsNullOrWhiteSpace(remotePath))
		{
			throw Refused("A remote path is required.");
		}

		if (remotePath.Length > MAX_PATH_LENGTH)
		{
			throw Refused($"A remote path is longer than {MAX_PATH_LENGTH} characters.");
		}

		// A line break would end the command and start another
		if (remotePath.Any(char.IsControl))
		{
			throw Refused("A remote path holds a control character.");
		}
	}

	// Creates the folders above a file that are missing
	private async Task CreateParentsAsync(IFtpConnection session, string remotePath, CancellationToken cancellationToken)
	{
		string path = remotePath.Replace('\\', '/');
		for (int end = path.IndexOf('/', 1); end > 0; end = path.IndexOf('/', end + 1))
		{
			string folder = path[..end];
			FtpRemoteEntry? entry = await session.FindAsync(folder, options.MaxListVisitedEntries, cancellationToken).ConfigureAwait(false);
			if (entry is null)
			{
				RequireNewName(folder[(folder.LastIndexOf('/') + 1)..], remotePath);
				await session.CreateDirectoryAsync(folder, cancellationToken).ConfigureAwait(false);
			}
			else if (!entry.IsDirectory)
			{
				throw Refused($"'{folder}' is not a folder.");
			}
		}
	}
}
