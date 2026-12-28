// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Unicode;

namespace GoldBull.Workflow.Steps.Files.Internal;

/// <summary>Read, write and hash.</summary>
internal sealed partial class FilesSteps
{
	// Refuses a text with half a surrogate pair rather than writing a replacement character for it
	private static readonly UTF8Encoding _strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	private async Task<FileReadResultV1> ReadAsync(FileReadRequestV1 request, CancellationToken cancellationToken)
	{
		string path = Resolve(request.Path, ConfinedPathIntent.Read);
		long limit = Math.Min(options.MaxInlineBytes, options.MaxFileBytes);

		using MemoryStream content = new();
		byte[] digest;
		FileStream source = FileContent.Open(path, limit);
		await using (source.ConfigureAwait(false))
		{
			(digest, _) = await FileContent.DigestAsync(source, HashAlgorithmName.SHA256, limit, content, cancellationToken).ConfigureAwait(false);
		}

		ReadOnlySpan<byte> bytes = content.GetBuffer().AsSpan(0, (int)content.Length);
		string text;
		if (request.AsBase64)
		{
			text = Convert.ToBase64String(bytes);
		}
		else if (Utf8.IsValid(bytes))
		{
			ReadOnlySpan<byte> mark = Encoding.UTF8.Preamble;
			text = Encoding.UTF8.GetString(bytes.StartsWith(mark) ? bytes[mark.Length..] : bytes);
		}
		else
		{
			throw Refusal.Because($"'{path}' is not UTF-8 text; ask for it as Base64.");
		}

		return new FileReadResultV1(text, bytes.Length, Convert.ToHexStringLower(digest));
	}

	private async Task<FileWriteResultV1> WriteAsync(FileWriteRequestV1 request, CancellationToken cancellationToken)
	{
		string path = Resolve(request.Path, ConfinedPathIntent.Write);
		byte[] content = (request.Text, request.ContentBase64) switch
		{
			({ } text, null) => FromText(text),
			(null, { } base64) => FromBase64(base64),
			_ => throw Refusal.Because("Give exactly one of Text and ContentBase64."),
		};
		byte[] digest = SHA256.HashData(content);
		FileWriteResultV1 result = new(path, content.Length, Convert.ToHexStringLower(digest));

		Func<UnixFileMode, UnixFileMode>? permissions = null;
		if (FileContent.Attributes(path) is { } attributes)
		{
			if ((attributes & FileAttributes.Directory) != 0)
			{
				throw Refusal.Because($"'{path}' is a folder.");
			}

			if (!request.Overwrite)
			{
				// A step that runs again finds what it wrote
				return await FileContent.HoldsAsync(path, content.Length, digest, cancellationToken).ConfigureAwait(false)
					? result
					: throw Refusal.Because($"'{path}' exists and may not be replaced.");
			}

			if (FileContent.ModeOf(path) is { } kept)
			{
				permissions = _ => kept;
			}
		}

		await StoreAsync(request.Path, path, request.Overwrite, permissions, (target, token) => target.WriteAsync(content, token).AsTask(), cancellationToken)
			.ConfigureAwait(false);
		return result;
	}

	private async Task<FileHashResultV1> HashAsync(FileHashRequestV1 request, CancellationToken cancellationToken)
	{
		HashAlgorithmName algorithm = request.Algorithm switch
		{
			FileHashAlgorithm.Sha256 => HashAlgorithmName.SHA256,
			FileHashAlgorithm.Sha384 => HashAlgorithmName.SHA384,
			FileHashAlgorithm.Sha512 => HashAlgorithmName.SHA512,
			_ => throw Refusal.Because("The hash is not one of Sha256, Sha384 and Sha512."),
		};
		string path = Resolve(request.Path, ConfinedPathIntent.Read);

		FileStream source = FileContent.Open(path, options.MaxFileBytes);
		await using (source.ConfigureAwait(false))
		{
			(byte[] digest, long byteCount) = await FileContent.DigestAsync(source, algorithm, options.MaxFileBytes, copy: null, cancellationToken)
				.ConfigureAwait(false);
			return new FileHashResultV1(Convert.ToHexStringLower(digest), byteCount);
		}
	}

	private byte[] FromText(string text)
	{
		// A character is at least one byte, so this ends a huge text before it is counted
		if (text.Length > options.MaxFileBytes)
		{
			throw Refusal.TooLarge(options.MaxFileBytes);
		}

		try
		{
			return _strictUtf8.GetByteCount(text) > options.MaxFileBytes
				? throw Refusal.TooLarge(options.MaxFileBytes)
				: _strictUtf8.GetBytes(text);
		}
		catch (EncoderFallbackException)
		{
			// The exception names characters of the content
			throw Refusal.Because("Text is not valid Unicode.");
		}
	}

	private byte[] FromBase64(string base64)
	{
		if (!Base64.IsValid(base64, out int length))
		{
			throw Refusal.Because("ContentBase64 is not Base64.");
		}

		return length > options.MaxFileBytes ? throw Refusal.TooLarge(options.MaxFileBytes) : Convert.FromBase64String(base64);
	}

	// Writes all or nothing. The path is resolved again once the temporary file exists, so that a folder that became a link since the
	// first check receives no content.
	private Task<long> StoreAsync(
		string requested,
		string target,
		bool overwrite,
		Func<UnixFileMode, UnixFileMode>? permissions,
		Func<Stream, CancellationToken, Task> write,
		CancellationToken cancellationToken)
	{
		// The temporary file lies beside its target, which for a root is outside every root
		if (_resolver.IsRoot(target))
		{
			throw Refusal.Because($"'{target}' is a configured root, where no file is written.");
		}

		async Task CheckedWriteAsync(Stream stream, CancellationToken token)
		{
			if (!string.Equals(Resolve(requested, ConfinedPathIntent.Write), target, StringComparison.Ordinal))
			{
				throw Refusal.Because($"'{target}' changed while the step ran.");
			}

			await write(stream, token).ConfigureAwait(false);
		}

		return permissions is null
			? AtomicFileWriter.WriteAsync(target, overwrite, CheckedWriteAsync, cancellationToken)
			: AtomicFileWriter.WriteAsync(target, overwrite, permissions, CheckedWriteAsync, cancellationToken);
	}
}
