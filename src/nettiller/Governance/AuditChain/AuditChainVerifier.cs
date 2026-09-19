// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.AuditChain;

/// <summary>
/// Verifies a hash-chained audit: reads the records of a chain, one line each, and reports the first record that is wrong, or that the chain verifies.
/// </summary>
/// <remarks>
/// <para>
/// <b>What is checked.</b> Each record, in order, must be a well-formed record (<see cref="AuditChainFailure.Malformed"/>), have the index of its position, counted from zero in what is read (<see cref="AuditChainFailure.IndexMismatch"/>: a record that was deleted, inserted,
/// repeated or moved), name the hash of the record before it, which is the genesis for the first (<see cref="AuditChainFailure.LinkMismatch"/>), and carry the hash of its own content (<see cref="AuditChainFailure.HashMismatch"/>: a member that was changed). The first record that fails
/// ends the verification, with its zero-based position and the reason; the result also holds the head of the records before it. A message is the fixed text of the reason and never quotes a record. Reading is strict, so no value that is not hashed can ride along on a record that verifies; only the white space and the choice of escapes are free (see below).
/// A line is at most 16384 bytes without its line ending; a longer one is malformed, and the stream is not read beyond it. The hash covers the values of a record, not the text of the line, so a line that holds the same values with other white space or other escapes
/// of the same characters verifies as the same record.
/// </para>
/// <para>
/// <b>The limits of a chain, which no verification can remove.</b> The hash is a plain SHA-256 and no secret goes into it. First, <b>the tail cannot be checked by the chain alone</b>: records that were cut off the end leave a chain that verifies, and an empty file verifies as a chain of
/// no records. Second, whoever can write the file can change a record and compute the hashes of every record after it, and the result verifies. Both are caught only by a host that keeps the head of the chain (<see cref="AuditChainVerification.Head"/>, the count and the hash) outside the file,
/// where the writers of the file cannot reach, and compares it with the head of the verification. A chain that is not anchored shows that the lines the verifier sees agree with one another, in the order they are in: it does not show who wrote them, that none is missing or that nothing was removed, because whoever can write the file can append a record or write
/// a whole chain.
/// </para>
/// <para>
/// <b>A torn last line.</b> A write that was cut off leaves a last line that is not a record: the verification fails at it (<see cref="AuditChainFailure.Malformed"/>) and <see cref="AuditChainVerification.ValidByteLength"/> is the length of the records before it, which is what
/// a host cuts the destination to before it continues from <see cref="AuditChainVerification.Head"/>; cut it only when the bytes after that length are one partial last line: a failure in the middle of the file (a corruption, an edit, a byte-order mark, which gives a length of zero) would delete every record after it, so keep a copy and look first. A last record that lost only its line feed verifies, and the length that is reported holds no line feed for it: a host checks that the destination ends with a line feed
/// before it appends.
/// </para>
/// </remarks>
public static class AuditChainVerifier
{
	/// <summary>Verifies a sequence of records, one line of the chain each.</summary>
	/// <param name="records">The lines, in the order of the chain, each without its line ending.</param>
	/// <returns>The result: valid with the head of the chain, or the zero-based position of the first record that is wrong, the reason and the head of the records before it.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="records"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>A line that is <see langword="null"/> is a record that is not one. The sequence is read once, to the first record that is wrong, and no further.</para>
	/// </remarks>
	public static AuditChainVerification Verify(IEnumerable<string> records)
	{
		ArgumentNullException.ThrowIfNull(records);

		ChainWalk walk = new();
		foreach (string? record in records)
		{
			AuditChainFailure failure = walk.Check(record is null ? [] : Encoding.UTF8.GetBytes(record), endingBytes: 1);
			if (failure != AuditChainFailure.None)
			{
				return walk.Result(failure);
			}
		}

		return walk.Result(AuditChainFailure.None);
	}

	/// <summary>Verifies a stream of records, one line of the chain each.</summary>
	/// <param name="records">The stream: the lines of the chain as UTF-8, each ended by a line feed or a carriage return and a line feed, the last one by the end of the stream too. The stream is read to its end or to the first record that is wrong and is left open.</param>
	/// <param name="cancellationToken">A token that stops the reading.</param>
	/// <returns>A task whose result is valid with the head of the chain, or the zero-based position of the first record that is wrong, the reason and the head of the records before it.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="records"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">The token was canceled.</exception>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter. A blank line is a record that is not one. The reader keeps one buffer of 16386 bytes in memory (a record, its line ending and what the same read brought of the lines after it), whatever the stream gives it and however long the chain is.</para>
	/// </remarks>
	public static async Task<AuditChainVerification> VerifyAsync(Stream records, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(records);

		ChainWalk walk = new();
		byte[] buffer = new byte[ChainRecord.MAX_RECORD_BYTES + 2];
		int start = 0;
		int end = 0;
		while (true)
		{
			int lineFeed = buffer.AsSpan(start, end - start).IndexOf((byte)'\n');
			if (lineFeed >= 0)
			{
				AuditChainFailure failure = walk.Check(buffer.AsSpan(start, lineFeed), endingBytes: 1);
				if (failure != AuditChainFailure.None)
				{
					return walk.Result(failure);
				}

				start += lineFeed + 1;
				continue;
			}

			// A line that has not ended in a buffer that holds no more than a record and its line ending is too long to be a record.
			if (start == 0 && end == buffer.Length)
			{
				return walk.Result(AuditChainFailure.Malformed);
			}

			cancellationToken.ThrowIfCancellationRequested();
			buffer.AsSpan(start, end - start).CopyTo(buffer);
			end -= start;
			start = 0;
			int read = await records.ReadAsync(buffer.AsMemory(end), cancellationToken).ConfigureAwait(false);
			if (read == 0)
			{
				// The last record may end with the stream and not with a line feed.
				return end > 0 ? walk.Result(walk.Check(buffer.AsSpan(0, end), endingBytes: 0)) : walk.Result(AuditChainFailure.None);
			}

			end += read;
		}
	}
}
