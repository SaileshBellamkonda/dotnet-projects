// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Binary;
using System.Security.Cryptography;

namespace GoldBull.LogMgmt.Evidence;

/// <summary>
/// The bytes that rows and checkpoints are hashed and signed as. Every text carries its length, -1 for none, and numbers
/// are big endian, so that no two values have the same bytes. A change of this form needs a new <see cref="FORMAT_VERSION"/>.
/// </summary>
internal static class LogCheckpointCanonical
{
	/// <summary>The version of the form.</summary>
	internal const int FORMAT_VERSION = 1;

	/// <summary>The bytes of one row.</summary>
	/// <param name="row">The row.</param>
	/// <returns>The bytes.</returns>
	internal static byte[] Row(LogRowImage row)
	{
		ArrayBufferWriter<byte> bytes = new(256);
		Identifier(bytes, row.Id);
		Identifier(bytes, row.ApplicationId);
		Time(bytes, row.Timestamp);
		Text(bytes, row.Level);
		Text(bytes, row.TraceId);
		Text(bytes, row.SpanId);
		Text(bytes, row.Exception);
		Text(bytes, row.Message);
		Count(bytes, row.Properties.Count);
		foreach ((string key, string? value) in row.Properties.OrderBy(static property => property.Key, StringComparer.Ordinal))
		{
			Text(bytes, key);
			Text(bytes, value);
		}

		Time(bytes, row.CreatedAt);
		Text(bytes, row.CreatedBy);

		return bytes.WrittenSpan.ToArray();
	}

	/// <summary>The bytes of a checkpoint that are signed: all of it but the signature.</summary>
	/// <param name="checkpoint">The checkpoint.</param>
	/// <returns>The bytes.</returns>
	internal static byte[] SignedForm(LogCheckpoint checkpoint)
	{
		ArrayBufferWriter<byte> bytes = new(256);
		Text(bytes, "goldbull-log-checkpoint");
		Count(bytes, checkpoint.FormatVersion);
		Text(bytes, checkpoint.KeyId);
		Text(bytes, checkpoint.Kind.ToString());
		Number(bytes, checkpoint.Sequence);
		Count(bytes, checkpoint.From is null ? 0 : 1);
		Time(bytes, checkpoint.From ?? DateTimeOffset.UnixEpoch);
		Time(bytes, checkpoint.To);
		Text(bytes, checkpoint.PreviousHash);
		Count(bytes, checkpoint.Partitions.Count);
		foreach (LogCheckpointPartition partition in checkpoint.Partitions)
		{
			Text(bytes, partition.Name);
			Number(bytes, partition.Rows);
			Text(bytes, partition.Hash);
			Number(bytes, partition.CoveredRows);
			Count(bytes, partition.DifferingWindows.Count);
			foreach (long window in partition.DifferingWindows)
			{
				Number(bytes, window);
			}
		}

		return bytes.WrittenSpan.ToArray();
	}

	/// <summary>The hash that the next checkpoint of the chain names.</summary>
	/// <param name="checkpoint">The checkpoint.</param>
	/// <returns>The SHA-256 of the signed form, lower case hexadecimal.</returns>
	internal static string Hash(LogCheckpoint checkpoint) => Convert.ToHexStringLower(SHA256.HashData(SignedForm(checkpoint)));

	/// <summary>Signs a checkpoint, naming the key of the signer and the version of the form.</summary>
	/// <param name="checkpoint">The checkpoint.</param>
	/// <param name="signer">The signer.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the signed checkpoint.</returns>
	internal static async Task<LogCheckpoint> SignAsync(LogCheckpoint checkpoint, ILogCheckpointSigner signer, CancellationToken cancellationToken = default)
	{
		LogCheckpoint named = checkpoint with { KeyId = signer.KeyId, FormatVersion = FORMAT_VERSION };
		byte[] signature = await signer.SignAsync(SignedForm(named), cancellationToken).ConfigureAwait(false);

		return named with { Signature = Convert.ToBase64String(signature) };
	}

	private static void Identifier(ArrayBufferWriter<byte> bytes, Guid value)
	{
		_ = value.TryWriteBytes(bytes.GetSpan(16), bigEndian: true, out int written);
		bytes.Advance(written);
	}

	// Microseconds, which is what the database keeps.
	private static void Time(ArrayBufferWriter<byte> bytes, DateTimeOffset value)
		=> Number(bytes, (value.UtcTicks - DateTimeOffset.UnixEpoch.UtcTicks) / TimeSpan.TicksPerMicrosecond);

	private static void Number(ArrayBufferWriter<byte> bytes, long value)
	{
		BinaryPrimitives.WriteInt64BigEndian(bytes.GetSpan(sizeof(long)), value);
		bytes.Advance(sizeof(long));
	}

	private static void Count(ArrayBufferWriter<byte> bytes, int value)
	{
		BinaryPrimitives.WriteInt32BigEndian(bytes.GetSpan(sizeof(int)), value);
		bytes.Advance(sizeof(int));
	}

	private static void Text(ArrayBufferWriter<byte> bytes, string? value)
	{
		if (value is null)
		{
			Count(bytes, -1);
			return;
		}

		int length = Encoding.UTF8.GetByteCount(value);
		Count(bytes, length);
		bytes.Advance(Encoding.UTF8.GetBytes(value, bytes.GetSpan(length)));
	}
}
