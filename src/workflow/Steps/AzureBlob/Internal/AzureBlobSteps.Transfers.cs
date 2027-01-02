// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;

using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace GoldBull.Workflow.Steps.AzureBlob.Internal;

internal sealed partial class AzureBlobSteps
{
	// The metadata that keeps the digest of the content, by which a repeated put knows its own blob. Azure takes a C# identifier as its name
	private const string DIGEST_METADATA = "goldbull_sha256";

	private const int BUFFER_BYTES = 81_920;

	private const UnixFileMode PERMISSION_BITS = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
		| UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute
		| UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;

	private static readonly UTF8Encoding _strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	/// <inheritdoc/>
	public Task<AzureBlobPutResultV1> PutV1Async(AzureBlobPutRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return RunAsync("put", request.Connection, context, call => PutAsync(request, call, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<AzureBlobGetResultV1> GetV1Async(AzureBlobGetRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return RunAsync("get", request.Connection, context, call => GetAsync(request, call, cancellationToken), cancellationToken);
	}

	private async Task<AzureBlobPutResultV1> PutAsync(AzureBlobPutRequestV1 request, Call call, CancellationToken cancellationToken)
	{
		RequireObject(request.Connection, request.Container, request.Key);
		if ((request.Text is null ? 0 : 1) + (request.ContentBase64 is null ? 0 : 1) + (request.LocalPath is null ? 0 : 1) != 1)
		{
			throw Refused("A put takes exactly one of Text, ContentBase64 and LocalPath.");
		}

		Stream content = request.LocalPath is { } localPath ? OpenFile(localPath) : new MemoryStream(Inline(request), writable: false);
		await using ConfiguredAsyncDisposable contentScope = content.ConfigureAwait(false);
		(long size, string digest) = await DigestAsync(content, request.LocalPath, cancellationToken).ConfigureAwait(false);

		BlobContainerClient container = await OpenAsync(call, request.Container, cancellationToken).ConfigureAwait(false);
		BlobClient blob = container.GetBlobClient(request.Key);
		BlobUploadOptions upload = new()
		{
			HttpHeaders = new BlobHttpHeaders { ContentType = request.ContentType },
			Metadata = new Dictionary<string, string>(StringComparer.Ordinal) { [DIGEST_METADATA] = digest },
			Conditions = request.Overwrite ? null : new BlobRequestConditions { IfNoneMatch = ETag.All },
		};

		try
		{
			_ = await blob.UploadAsync(content, upload, cancellationToken).ConfigureAwait(false);
		}
		// The blob is there. When it holds this content the put has happened before, as when a step is retried
		catch (RequestFailedException exception) when (!request.Overwrite && (exception.ErrorCode == BlobErrorCode.BlobAlreadyExists || exception.Status == 412))
		{
			Response<BlobProperties> stored = await blob.GetPropertiesAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
			if (!stored.Value.Metadata.TryGetValue(DIGEST_METADATA, out string? kept) || !string.Equals(kept, digest, StringComparison.Ordinal))
			{
				throw Refused($"The blob '{request.Container}/{request.Key}' exists with other content, and Overwrite is false.");
			}
		}

		return new AzureBlobPutResultV1(request.Container, request.Key, size, digest);
	}

	private async Task<AzureBlobGetResultV1> GetAsync(AzureBlobGetRequestV1 request, Call call, CancellationToken cancellationToken)
	{
		RequireObject(request.Connection, request.Container, request.Key);
		string? destination = request.DestinationPath is null ? null : ResolveLocalPath(request.DestinationPath, ConfinedPathIntent.Write);
		if (destination is not null && !request.Overwrite && File.Exists(destination))
		{
			throw Refused($"DestinationPath '{request.DestinationPath}' exists, and Overwrite is false.");
		}

		long limit = destination is null ? options.MaxInlineBytes : options.MaxFileBytes;
		StepFailureException tooLarge = Refused(destination is null
			? $"The blob is larger than {limit} bytes (AzureBlobStepOptions.MaxInlineBytes). Use DestinationPath."
			: $"The blob is larger than {limit} bytes (AzureBlobStepOptions.MaxFileBytes).");

		BlobContainerClient container = await OpenAsync(call, request.Container, cancellationToken).ConfigureAwait(false);
		Response<BlobDownloadStreamingResult> response = await container.GetBlobClient(request.Key)
			.DownloadStreamingAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
		using BlobDownloadStreamingResult download = response.Value;
		if (download.Details.ContentLength > limit)
		{
			throw tooLarge;
		}

		long size = 0;
		using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

		async Task ReceiveAsync(Stream target, CancellationToken token)
		{
			// The length the account states is not trusted
			CappedStream capped = new(download.Content, limit, leaveOpen: true);
			await using ConfiguredAsyncDisposable cappedScope = capped.ConfigureAwait(false);
			byte[] buffer = new byte[BUFFER_BYTES];
			try
			{
				int read;
				while ((read = await capped.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
				{
					hash.AppendData(buffer, 0, read);
					await target.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
					size += read;
				}
			}
			catch (IOException) when (capped.LimitExceeded)
			{
				throw tooLarge;
			}
		}

		string? content = null;
		if (destination is null)
		{
			using MemoryStream received = new();
			await ReceiveAsync(received, cancellationToken).ConfigureAwait(false);
			content = Content(received.GetBuffer().AsSpan(0, (int)received.Length), request.AsBase64);
		}
		else
		{
			_ = await WriteFileAsync(destination, request.Overwrite, ReceiveAsync, cancellationToken).ConfigureAwait(false);
		}

		return new AzureBlobGetResultV1(
			request.Container, request.Key, size, Convert.ToHexStringLower(hash.GetHashAndReset()), download.Details.ContentType, content, destination);
	}

	private static string Content(ReadOnlySpan<byte> bytes, bool asBase64)
	{
		if (asBase64)
		{
			return Convert.ToBase64String(bytes);
		}

		try
		{
			return _strictUtf8.GetString(bytes);
		}
		catch (DecoderFallbackException)
		{
			throw Refused("The blob does not hold UTF-8 text. Set AsBase64.");
		}
	}

	private byte[] Inline(AzureBlobPutRequestV1 request)
	{
		int limit = options.MaxInlineBytes;
		StepFailureException tooLarge = Refused($"The inline content is larger than {limit} bytes (AzureBlobStepOptions.MaxInlineBytes). Use LocalPath.");

		if (request.Text is { } text)
		{
			return Encoding.UTF8.GetByteCount(text) <= limit ? Encoding.UTF8.GetBytes(text) : throw tooLarge;
		}

		string base64 = request.ContentBase64!;

		// Refused by its length before it is decoded
		if (((long)base64.Length / 4 * 3) - 2 > limit)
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
			throw Refused("ContentBase64 is not valid Base64.");
		}

		return content.Length <= limit ? content : throw tooLarge;
	}

	private FileStream OpenFile(string localPath)
	{
		string resolved = ResolveLocalPath(localPath, ConfinedPathIntent.Read);
		if (!File.Exists(resolved))
		{
			throw Refused($"LocalPath '{localPath}' is not a file.");
		}

		return new FileStream(resolved, FileMode.Open, FileAccess.Read, FileShare.Read, BUFFER_BYTES, useAsync: true);
	}

	// The size and the digest of what is sent, with the stream back at its start
	private async Task<(long Size, string Digest)> DigestAsync(Stream content, string? localPath, CancellationToken cancellationToken)
	{
		long limit = localPath is null ? options.MaxInlineBytes : options.MaxFileBytes;
		StepFailureException tooLarge = Refused($"LocalPath '{localPath}' is larger than {limit} bytes (AzureBlobStepOptions.MaxFileBytes).");
		if (content.Length > limit)
		{
			throw tooLarge;
		}

		byte[] digest;
		CappedStream capped = new(content, limit, leaveOpen: true);
		await using (capped.ConfigureAwait(false))
		{
			try
			{
				digest = await SHA256.HashDataAsync(capped, cancellationToken).ConfigureAwait(false);
			}
			catch (IOException) when (capped.LimitExceeded)
			{
				throw tooLarge;
			}
		}

		long size = content.Position;
		content.Position = 0;
		return size == content.Length
			? (size, Convert.ToHexStringLower(digest))
			: throw Refused($"LocalPath '{localPath}' changed while the step read it.");
	}

	// The file appears complete or not at all, and a replaced one keeps its permission bits
	private Task<long> WriteFileAsync(string destination, bool overwrite, Func<Stream, CancellationToken, Task> receive, CancellationToken cancellationToken)
		=> AtomicFileWriter.WriteAsync(
			destination,
			overwrite,
			newFile => !OperatingSystem.IsWindows() && File.Exists(destination) ? File.GetUnixFileMode(destination) & PERMISSION_BITS : newFile,
			(target, token) => string.Equals(ResolveLocalPath(destination, ConfinedPathIntent.Write), destination, StringComparison.Ordinal)
				// Resolved again once the temporary file exists, so that a folder that became a link since the first check gets no content
				? receive(target, token)
				: throw Refused($"DestinationPath '{destination}' is not allowed: it changed while the step ran."),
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
				ConfinedPathReason.NoRoots => "no AzureBlobStepOptions.AllowedRoots are configured, so every local path is rejected",
				ConfinedPathReason.NotAbsolute => "it is not an absolute path",
				ConfinedPathReason.TooManyLinks => "it resolves through too many nested symlinks",
				ConfinedPathReason.UnresolvableLink => $"'{refusal.Component}' is a reparse point this provider cannot resolve",
				_ => "it does not resolve inside any configured AzureBlobStepOptions.AllowedRoots",
			};
			throw Refused($"The local path '{localPath}' is not allowed: {reason}.");
		}

		// A get writes its temporary file beside the target, which for a root is outside every root
		return intent == ConfinedPathIntent.Write && (resolver.IsRoot(resolved) || Directory.Exists(resolved))
			? throw Refused($"The local path '{localPath}' is not allowed: it is a folder or a configured root, where no file is written.")
			: resolved;
	}
}
