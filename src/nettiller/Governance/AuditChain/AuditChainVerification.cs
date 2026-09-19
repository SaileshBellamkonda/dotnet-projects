// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.AuditChain;

/// <summary>
/// The result of verifying a hash-chained audit: whether it verifies, the head of the part that does, and for a chain that does not, the index of the first record that is wrong and the fixed reason.
/// </summary>
/// <remarks>
/// <para>
/// <b>What a valid result proves, and what it does not.</b> A valid result says that the records read are well formed, numbered one after the other from zero, each linked to the hash of the one before it and each hashed correctly, so no record of the part that was read was
/// changed, deleted, moved, repeated or inserted without the records after it being made again. It does not say that records were not cut off the end, and it does not say that a record was not changed and every record after it was chained again, because the hash is a plain
/// SHA-256 and anybody who can write the file can compute it. Both are caught only by a host that kept the head of the chain (<see cref="Head"/>: the count and the hash) where the writers of the file cannot reach, and compares it with the head of the verification: a lower count is a
/// chain that was cut, another hash at the same count is a chain that was made again. Nothing in a result says who wrote the records: whoever can write the file can append a record or write a whole chain.
/// </para>
/// <para>
/// <b>No content.</b> <see cref="Message"/> is a fixed text of the reason and never quotes a record: a record holds the host and the identity of a device, and a verification that echoed it would copy them into logs.
/// </para>
/// </remarks>
public sealed class AuditChainVerification
{
	// Indexed by the value of AuditChainFailure; the texts never hold a word of a record.
	private static readonly string[] _messages =
	[
		"The chain verifies: every record is well formed, in its place, linked to the one before it and hashed correctly.",
		"A record is not a well-formed record of the chain.",
		"A record is not at the position that its index gives: a record was deleted, inserted, repeated or moved.",
		"A record does not link to the hash of the record before it.",
		"The hash of a record is not the hash of its content: the record was changed.",
	];

	/// <summary>Initializes a new instance of the <see cref="AuditChainVerification"/> class.</summary>
	/// <param name="head">The head of the records that verified.</param>
	/// <param name="failure">The reason that the next record is wrong, or <see cref="AuditChainFailure.None"/> when none is.</param>
	/// <param name="validByteLength">The length in bytes of the records that verified, each with its line ending.</param>
	internal AuditChainVerification(AuditChainHead head, AuditChainFailure failure, long validByteLength)
	{
		Head = head;
		Failure = failure;
		ValidByteLength = validByteLength;
	}

	/// <summary>Gets whether the chain verifies.</summary>
	/// <value><see langword="true"/> when no record is wrong (<see cref="Failure"/> is <see cref="AuditChainFailure.None"/>); an empty chain verifies.</value>
	public bool IsValid => Failure == AuditChainFailure.None;

	/// <summary>Gets the head of the records that verified.</summary>
	/// <value>The number of records that verified and the hash of the last of them. For a chain that verifies this is the head of the chain, which a host may keep to anchor it or hand to the verb that adds the audit to continue it; for a chain that does not, it is the head of the part before the first record that is wrong, and its count is <see cref="FirstBadIndex"/>.</value>
	public AuditChainHead Head { get; }

	/// <summary>Gets the index of the first record that is wrong.</summary>
	/// <value>The zero-based position, in what was verified, of the first record that is wrong, or <see langword="null"/> when the chain verifies.</value>
	public long? FirstBadIndex => IsValid ? null : Head.Count;

	/// <summary>Gets the length in bytes of the records that verified, each with its line ending.</summary>
	/// <value>The bytes of the records before the first one that is wrong, each with the line ending that it had (a line feed, or a carriage return and a line feed); for a chain that verifies, the length of everything that was read. For a sequence of lines (<see cref="AuditChainVerifier.Verify(IEnumerable{string})"/>) each line counts as its UTF-8 bytes and one line feed. Zero when no record verified. A host that finds a chain that does not verify at its end cuts the destination to this length, and then continues from <see cref="Head"/>; cut it only when the bytes after that length are one partial last line: a failure in the middle of the file (a corruption, an edit, a byte-order mark, which gives a length of zero) would delete every record after it, so keep a copy and look first.</value>
	public long ValidByteLength { get; }

	/// <summary>Gets the reason that the first wrong record is wrong.</summary>
	/// <value>The fixed reason, or <see cref="AuditChainFailure.None"/> when the chain verifies.</value>
	public AuditChainFailure Failure { get; }

	/// <summary>Gets the text of the result.</summary>
	/// <value>A fixed text for the reason, which holds no word of any record.</value>
	public string Message => _messages[(int)Failure];
}
