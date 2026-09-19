// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.AuditChain;

/// <summary>
/// The state of a verification: how many records were accepted and the hash of the last one, which the next record must name.
/// </summary>
internal sealed class ChainWalk
{
	private long _count;

	private long _bytes;

	private string _hash = AuditChainHead.GENESIS_HASH;

	/// <summary>Checks the next line of the chain and, when it is a record that belongs there, accepts it.</summary>
	/// <param name="line">The bytes of the line, with or without a carriage return at its end.</param>
	/// <param name="endingBytes">The length of the line ending that followed the line in the source: 1 for a line feed, 0 for a last line that the source ended without one. The carriage return of a carriage return and a line feed is part of <paramref name="line"/>.</param>
	/// <returns><see cref="AuditChainFailure.None"/> when the line was accepted; otherwise the reason that it is wrong, and nothing is accepted.</returns>
	internal AuditChainFailure Check(ReadOnlySpan<byte> line, int endingBytes)
	{
		int lineBytes = line.Length;
		if (!line.IsEmpty && line[^1] == (byte)'\r')
		{
			line = line[..^1];
		}

		if (line.Length > ChainRecord.MAX_RECORD_BYTES || !ChainRecord.TryRead(line, out ChainRecord? record))
		{
			return AuditChainFailure.Malformed;
		}

		if (record.Index != _count)
		{
			return AuditChainFailure.IndexMismatch;
		}

		if (!string.Equals(record.PreviousHash, _hash, StringComparison.Ordinal))
		{
			return AuditChainFailure.LinkMismatch;
		}

		// The texts of a record that was read are valid Unicode (the reader refuses an escape that is not), so the hash can be computed.
		string computed = record.ComputeHash(_hash);
		if (!string.Equals(record.Hash, computed, StringComparison.Ordinal))
		{
			return AuditChainFailure.HashMismatch;
		}

		_count++;
		_bytes += lineBytes + endingBytes;
		_hash = computed;
		return AuditChainFailure.None;
	}

	/// <summary>Makes the result of the verification.</summary>
	/// <param name="failure">The reason that the next record is wrong, or <see cref="AuditChainFailure.None"/> when the chain ended without one.</param>
	/// <returns>The result, with the head and the length in bytes of the records that were accepted.</returns>
	internal AuditChainVerification Result(AuditChainFailure failure) => new(new AuditChainHead(_count, _hash), failure, _bytes);
}
