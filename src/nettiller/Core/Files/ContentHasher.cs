// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Security.Cryptography;

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// Computes <see cref="ContentDigests"/> over a stream.
/// </summary>
/// <remarks>
/// <para>
/// SHA-256 is always computed. MD5 is computed only when a platform verifies with it (a device <c>verify /md5</c> command): it is a
/// compatibility requirement of comparing against the device's own digest, an integrity check against accidental
/// corruption, not a security control.
/// </para>
/// </remarks>
internal static class ContentHasher
{
	private const int BUFFER_SIZE = 81920;

	/// <summary>Reads a stream to its end and hashes it.</summary>
	/// <param name="stream">The stream, read from its current position.</param>
	/// <param name="includeMd5">Whether to compute MD5 as well.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the digests.</returns>
	internal static async Task<ContentDigests> ComputeAsync(Stream stream, bool includeMd5, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(stream);

		using DigestAccumulator accumulator = new(includeMd5);
		byte[] buffer = ArrayPool<byte>.Shared.Rent(BUFFER_SIZE);
		try
		{
			int read;
			while ((read = await stream.ReadAsync(buffer.AsMemory(0, BUFFER_SIZE), cancellationToken).ConfigureAwait(false)) > 0)
			{
				accumulator.Append(buffer.AsSpan(0, read));
			}
		}
		finally
		{
			ArrayPool<byte>.Shared.Return(buffer);
		}

		return accumulator.Complete();
	}

	/// <summary>Accumulates digests over data appended in pieces.</summary>
	internal sealed class DigestAccumulator : IDisposable
	{
		private readonly IncrementalHash _sha256 = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

		private readonly IncrementalHash? _md5;

		private long _length;

		/// <summary>Initializes a new instance of the <see cref="DigestAccumulator"/> class.</summary>
		/// <param name="includeMd5">Whether to compute MD5 as well.</param>
		[SuppressMessage("Security", "CA5351:Do not use broken cryptographic algorithms", Justification = "MD5 is only compared with the digest printed by the device's own verify command ('verify /md5'), an integrity check against accidental corruption; it protects nothing.")]
		public DigestAccumulator(bool includeMd5) =>
			_md5 = includeMd5 ? IncrementalHash.CreateHash(HashAlgorithmName.MD5) : null;

		/// <summary>Gets the number of bytes appended so far.</summary>
		public long Length => _length;

		/// <summary>Adds data.</summary>
		/// <param name="data">The data.</param>
		public void Append(ReadOnlySpan<byte> data)
		{
			_sha256.AppendData(data);
			_md5?.AppendData(data);
			_length += data.Length;
		}

		/// <summary>Finishes and returns the digests.</summary>
		/// <returns>The digests of everything appended.</returns>
		public ContentDigests Complete() =>
			new(Convert.ToHexString(_sha256.GetHashAndReset()), _md5 is null ? null : Convert.ToHexString(_md5.GetHashAndReset()), _length);

		/// <inheritdoc/>
		public void Dispose()
		{
			_sha256.Dispose();
			_md5?.Dispose();
		}
	}
}
