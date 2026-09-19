// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.AuditChain;

/// <summary>
/// What a host can read from the hash-chained audit of its container while it runs: the head of the chain, the records that were not written, the records that are waiting, and whether the chain stopped.
/// </summary>
/// <remarks>
/// <para>
/// The service is registered by <see cref="AuditChainBuilderExtensions.AddHashChainedAudit(IGovernanceBuilder, Func{Stream})"/> and removed with the audit; resolve it from the container, which gives the one instance that is also the audit sink. It is how a drop that does not
/// fail an operation becomes visible: the audit drops the event of an operation when its pending records are at the limit and when it was disposed, and the core logs only the events that a sink fails, not the ones that this sink drops quietly, so a host that watches the audit
/// watches <see cref="DroppedRecords"/>, <see cref="IsFaulted"/> and <see cref="AbandonedStreams"/>. The counts are in memory and lost when the process ends, and a dropped event leaves no trace in the destination: a start with no end record means that the outcome of the
/// operation is unknown, not that it did not run. The members are safe to read from any thread.
/// </para>
/// <para>
/// To start again after a failure, a host verifies the destination (<see cref="AuditChainVerifier"/>), cuts it to <see cref="AuditChainVerification.ValidByteLength"/> when the verification does not verify at the end, and continues from <see cref="AuditChainVerification.Head"/>; cut it only when the bytes after that length are one partial last line: a failure in the middle of the file (a corruption, an edit, a byte-order mark, which gives a length of zero) would delete every record after it, so keep a copy and look first.
/// </para>
/// </remarks>
public interface IAuditChainStatus
{
	/// <summary>Gets the head of the chain: the number of records that were written and flushed, and the hash of the last of them.</summary>
	/// <value>The head. After a failure of the destination it is the last record that is known to have been flushed; the destination may hold one record more, so a host that starts again verifies the destination, cuts it to the length that verified and continues from the head that the verifier reports.</value>
	AuditChainHead Head { get; }

	/// <summary>Gets the number of events that the chain did not write.</summary>
	/// <value>The count since the container started: events refused because the pending records were at their limit, events whose wait was canceled, events that failed to be written (the destination could not be opened or was refused, a write or a flush failed), events that were refused after the chain stopped or after the sink was disposed, and records that could not be made (a text that is not valid Unicode, a record over the limit). The core logs the failure of an event that was thrown, not one that was dropped quietly.</value>
	long DroppedRecords { get; }

	/// <summary>Gets the number of records that are waiting for the chain or being written.</summary>
	/// <value>From zero to the limit <c>MaxPendingRecords</c>; a value at the limit means that the destination is slow or hung.</value>
	int PendingRecords { get; }

	/// <summary>Gets the number of destinations that the disposal gave up on.</summary>
	/// <value>The count since the container started: disposals that did not get the chain within the bound (a write that did not finish) and so left the destination alone, neither flushed nor disposed, because a write may still be using it. Zero for a disposal that finished.</value>
	long AbandonedStreams { get; }

	/// <summary>Gets whether the chain stopped after a failure of the destination.</summary>
	/// <value><see langword="true"/> after a write or a flush failed: the destination may hold half a record, so nothing more is written until the container starts again (with the head of the destination), every event fails and is counted, and a domain that fails closed refuses every operation.</value>
	bool IsFaulted { get; }
}
