// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Security.Cryptography;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Workflow.Steps.Files.Internal;

/// <summary>What the steps ask of one file: what it is, what it holds and who may read it.</summary>
internal static class FileContent
{
	private const int BUFFER_SIZE = 81_920;

	private const UnixFileMode PERMISSION_BITS =
		UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
		| UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute
		| UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;

	/// <summary>Gets the attributes of a path, those of a link for a link.</summary>
	/// <returns><see langword="null"/> when nothing is there. A path that may not be looked at throws.</returns>
	public static FileAttributes? Attributes(string path)
	{
		try
		{
			return File.GetAttributes(path);
		}
		catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
		{
			return null;
		}
	}

	public static bool IsFile(string path) => Attributes(path) is { } attributes && (attributes & FileAttributes.Directory) == 0;

	/// <summary>Opens a file that is not larger than <paramref name="limit"/>.</summary>
	/// <remarks>A file may grow after this check, so whoever reads it applies the limit to the bytes as well.</remarks>
	public static FileStream Open(string path, long limit)
	{
		FileAttributes attributes = Attributes(path) ?? throw Refusal.Because($"The file '{path}' does not exist.");
		if ((attributes & FileAttributes.Directory) != 0)
		{
			throw Refusal.Because($"'{path}' is a folder.");
		}

		FileStream stream = OpenRead(path);
		if (stream.Length > limit)
		{
			stream.Dispose();
			throw Refusal.TooLarge(limit);
		}

		return stream;
	}

	private static FileStream OpenRead(string path)
		=> new(path, FileMode.Open, FileAccess.Read, FileShare.Read, BUFFER_SIZE, FileOptions.Asynchronous | FileOptions.SequentialScan);

	/// <summary>Reads a stream to its end, at most <paramref name="limit"/> bytes.</summary>
	/// <returns>The digest and the number of bytes read. The bytes also go to <paramref name="copy"/> when one is given.</returns>
	public static async Task<(byte[] Digest, long ByteCount)> DigestAsync(
		Stream source,
		HashAlgorithmName algorithm,
		long limit,
		Stream? copy,
		CancellationToken cancellationToken)
	{
		using IncrementalHash hash = IncrementalHash.CreateHash(algorithm);
		byte[] buffer = ArrayPool<byte>.Shared.Rent(BUFFER_SIZE);
		try
		{
			long byteCount = 0;
			CappedStream capped = new(source, limit, leaveOpen: true);
			await using (capped.ConfigureAwait(false))
			{
				int read;
				while ((read = await capped.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
				{
					hash.AppendData(buffer, 0, read);
					byteCount += read;
					if (copy is not null)
					{
						await copy.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
					}
				}
			}

			return (hash.GetHashAndReset(), byteCount);
		}
		finally
		{
			ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
		}
	}

	/// <summary>Gets whether a file holds exactly the content of the given length and SHA-256 digest.</summary>
	public static async Task<bool> HoldsAsync(string path, long length, ReadOnlyMemory<byte> digest, CancellationToken cancellationToken)
	{
		FileStream stream = OpenRead(path);
		await using (stream.ConfigureAwait(false))
		{
			if (stream.Length != length)
			{
				return false;
			}

			(byte[] held, _) = await DigestAsync(stream, HashAlgorithmName.SHA256, length, copy: null, cancellationToken).ConfigureAwait(false);
			return digest.Span.SequenceEqual(held);
		}
	}

	/// <summary>Gets the Unix permissions of an open file, or <see langword="null"/> on Windows.</summary>
	public static UnixFileMode? ModeOf(SafeFileHandle file)
		=> OperatingSystem.IsWindows() ? null : File.GetUnixFileMode(file) & PERMISSION_BITS;

	/// <summary>Gets the Unix permissions of a file, or <see langword="null"/> on Windows.</summary>
	public static UnixFileMode? ModeOf(string path)
		=> OperatingSystem.IsWindows() ? null : File.GetUnixFileMode(path) & PERMISSION_BITS;

	/// <summary>Narrows the permissions of a file to those that its content allows, before any content is in it.</summary>
	/// <param name="target">The new file.</param>
	/// <param name="content">The permissions that every source of the content allows.</param>
	public static void Restrict(Stream target, UnixFileMode? content)
	{
		if (!OperatingSystem.IsWindows() && content is { } allowed && target is FileStream file)
		{
			// Some mounts refuse any change of permissions, so one is made only where it is needed
			UnixFileMode current = File.GetUnixFileMode(file.SafeFileHandle);
			if ((current & allowed) != current)
			{
				File.SetUnixFileMode(file.SafeFileHandle, current & allowed);
			}
		}
	}

	/// <summary>Chooses the permissions of a written file: those of a new one or of the one it replaces, as far as its content allows them.</summary>
	/// <param name="replaced">The permissions of the file that it replaces, if it replaces one.</param>
	/// <param name="content">The permissions that every source of the content allows, or <see langword="null"/> on Windows.</param>
	/// <returns>The choice for <see cref="AtomicFileWriter"/>, or <see langword="null"/> for that of any new file.</returns>
	public static Func<UnixFileMode, UnixFileMode>? Narrowed(UnixFileMode? replaced, UnixFileMode? content)
		=> content is { } allowed ? newFile => (replaced ?? newFile) & allowed : null;
}
