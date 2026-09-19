// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.AuditChain;

/// <summary>
/// Why a hash-chained audit did not verify: the fixed reason that <see cref="AuditChainVerifier"/> reports for the first record that is wrong.
/// </summary>
/// <remarks>
/// <para>
/// The reasons are checked in the order of this list, so a record that is wrong in several ways is reported by the first of them. They are codes, not texts: a message never holds a word of the record.
/// </para>
/// </remarks>
public enum AuditChainFailure
{
	/// <summary>Nothing is wrong: every record is well formed, in its place, linked to the one before it and hashed correctly.</summary>
	None = 0,

	/// <summary>The line is not a record: it is not JSON, a member is missing, repeated, extra or in another place, a value has another type, there is text after the record, or the line is longer than a record may be.</summary>
	Malformed = 1,

	/// <summary>The index of the record is not its position in the chain: a record was deleted, inserted, repeated or moved, or the first record is not the first of its chain.</summary>
	IndexMismatch = 2,

	/// <summary>The record does not name the hash of the record before it: the record before it was replaced, or the record is from another chain.</summary>
	LinkMismatch = 3,

	/// <summary>The hash of the record is not the hash of its content: a member of the record was changed.</summary>
	HashMismatch = 4,
}
