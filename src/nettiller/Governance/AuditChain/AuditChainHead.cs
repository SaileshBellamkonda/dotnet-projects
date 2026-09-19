// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.NetTiller.Governance.AuditChain;

/// <summary>
/// The head of a hash-chained audit: how many records the chain holds and the hash of the last one.
/// </summary>
/// <remarks>
/// <para>
/// The head is what a host keeps outside the file to anchor the chain, and what it hands to <see cref="AuditChainBuilderExtensions.AddHashChainedAudit(IGovernanceBuilder, Func{Stream}, AuditChainHead)"/> to continue a chain after a restart. The chain
/// alone cannot tell that records were cut off its end, and cannot tell that a record was changed and the records after it were chained again, because the hash is not keyed: a host that needs either must keep the head (the count and the hash) where whoever can write the
/// file cannot, and compare it with the head that <see cref="AuditChainVerification.Head"/> reports. A chain of no records has the head <see cref="Genesis"/>.
/// </para>
/// </remarks>
public sealed record AuditChainHead
{
	/// <summary>The hash that the first record of a chain follows: 64 zeros.</summary>
	internal const string GENESIS_HASH = "0000000000000000000000000000000000000000000000000000000000000000";

	private static readonly SearchValues<char> _hexDigits = SearchValues.Create("0123456789abcdef");

	/// <summary>Initializes a new instance of the <see cref="AuditChainHead"/> class.</summary>
	/// <param name="count">The number of records in the chain; zero for a chain with none.</param>
	/// <param name="hash">The hash of the last record: 64 lowercase hexadecimal digits, or the hash of the genesis when <paramref name="count"/> is zero.</param>
	/// <exception cref="ArgumentNullException"><paramref name="hash"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is negative.</exception>
	/// <exception cref="ArgumentException"><paramref name="hash"/> is not 64 lowercase hexadecimal digits, or <paramref name="count"/> is zero and <paramref name="hash"/> is not the hash of the genesis.</exception>
	public AuditChainHead(long count, string hash)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(count);
		ArgumentNullException.ThrowIfNull(hash);

		if (!IsHash(hash))
		{
			throw new ArgumentException("The hash must be 64 lowercase hexadecimal digits.", nameof(hash));
		}

		if (count == 0 && !string.Equals(hash, GENESIS_HASH, StringComparison.Ordinal))
		{
			throw new ArgumentException("A chain of no records has the hash of the genesis.", nameof(hash));
		}

		Count = count;
		Hash = hash;
	}

	/// <summary>Gets the head of a chain of no records.</summary>
	/// <value>Count zero and the hash of 64 zeros, which the first record of every chain follows.</value>
	public static AuditChainHead Genesis { get; } = new(0, GENESIS_HASH);

	/// <summary>Gets the number of records in the chain.</summary>
	/// <value>Zero or more. The index of the next record is this number.</value>
	public long Count { get; }

	/// <summary>Gets the hash of the last record.</summary>
	/// <value>64 lowercase hexadecimal digits; the hash of the genesis for a chain of no records.</value>
	public string Hash { get; }

	/// <summary>Tells whether a text is a hash: 64 lowercase hexadecimal digits.</summary>
	/// <param name="text">The text.</param>
	/// <returns><see langword="true"/> when the text is a hash.</returns>
	internal static bool IsHash(string text) => text.Length == 64 && text.AsSpan().IndexOfAnyExcept(_hexDigits) < 0;
}
