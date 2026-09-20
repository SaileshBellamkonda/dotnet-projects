// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// The scenarios every <see cref="IDeviceTransport"/> (and <see cref="IAbortableTransport"/>) must pass, free of any test framework.
/// </summary>
/// <remarks>
/// <para>
/// The scenarios check the contract as the Core documents it, with the behaviour that the first-party transports share where the documents are silent (each such rule is named in the clause of
/// the scenario): ordering and verbatim delivery of writes, the drain-and-clear semantics of <see cref="IDeviceTransport.ReadAvailable"/>, the three ways a wait ends (data, timeout,
/// cancellation), a bounded buffer that fails loudly instead of truncating, a close by the device that releases every wait, and an abort and a dispose that are idempotent, bounded and never
/// throw. An implementation supplies a <see cref="ITransportContractHarness"/>; the optional behaviours it lacks are stated in <see cref="TransportContractCapabilities"/> and the scenarios that
/// need them end as not applicable.
/// </para>
/// <para>
/// The set uses no reflection and no test framework, so it can run under any framework by looping over <see cref="All"/>; an adapter of the test framework in use runs each scenario as a test of the same name.
/// </para>
/// </remarks>
public static partial class TransportContractScenarios
{
	/// <summary>Gets the scenarios of the transport contract.</summary>
	/// <value>The scenarios, in the order of the contract: state, reads, writes, waits, limits, closing.</value>
	public static IReadOnlyList<ContractScenario<ITransportContractHarness>> All { get; } =
	[
		new("IsAlive_AfterOpen_IsTrue", "IDeviceTransport.IsAlive: true while the remote end has not closed the channel.", IsAliveAfterOpenAsync),
		new("ReadAvailable_WithNothingPending_ReturnsTheEmptyString", "ReadAvailable: returns the empty string, at once, when nothing is available.", ReadAvailableWithNothingPendingReturnsEmptyAsync),
		new("ReadAvailable_Drains_AndClears", "ReadAvailable: drains all data currently available, in order, and a second call returns nothing.", ReadAvailableDrainsAndClearsAsync),
		new("Read_Output_IsDeliveredAsReceived", "IDeviceTransport: the transport delivers text as received; line-feed normalization and ANSI stripping happen above this layer.", ReadOutputIsDeliveredAsReceivedAsync),
		new("Read_UnicodeText_IsDecoded", "IDeviceTransport: bytes are decoded with the encoding of the request (UTF-8).", ReadUnicodeTextIsDecodedAsync),
		new("Read_LargeOutput_ArrivesCompleteAndInOrder", "A reader that keeps up loses no data under the bounded buffer.", ReadLargeOutputArrivesCompleteInOrderAsync),
		new("Read_SplitMultiByteCharacters_AreReassembled", "One stateful decoder per session: a character split over reads is reassembled, and WaitForDataAsync is true exactly when ReadAvailable returns something.", ReadSplitMultiByteCharactersAreReassembledAsync),
		new("Read_SplitEscapeSequence_ArrivesIntact", "The transport does not interpret or drop escape sequences, whatever packets they arrive in.", ReadSplitEscapeSequenceArrivesIntactAsync),
		new("Read_WhileWriting_LosesNothing", "One reader and one writer at the same time lose nothing and fail nothing (carrier rule; see SupportsConcurrentUse).", ReaderAndWriterRunConcurrentlyWithoutLossAsync),
		new("Write_Text_ArrivesVerbatim", "WriteAsync: the text reaches the device as given, with no line ending added and nothing altered.", WriteTextArrivesVerbatimAsync),
		new("Write_Sequence_ArrivesInOrder", "WriteAsync: writes awaited one after the other reach the device in order.", WriteSequenceArrivesInOrderAsync),
		new("Write_Empty_SendsNothing", "WriteAsync(\"\"): completes, sends nothing, leaves the transport usable.", WriteEmptySendsNothingAsync),
		new("Write_Null_ThrowsArgumentNull", "WriteAsync(null): argument validation comes first and leaves the transport usable.", WriteNullThrowsArgumentNullAsync),
		new("Write_WithACancelledToken_ThrowsAndSendsNothing", "WriteAsync observes its token: a cancelled token throws OperationCanceledException before anything is sent.", WriteWithACancelledTokenThrowsAndSendsNothingAsync),
		new("Write_Large_ArrivesComplete", "WriteAsync: a large write (256 KiB, one logical line) reaches the device complete.", WriteLargeArrivesCompleteAsync),
		new("Write_Concurrent_DoesNotInterleaveWithinAWrite", "Writes from several threads are serialized: a write is never interleaved with another (carrier rule; see SupportsConcurrentUse).", WriteConcurrentDoesNotInterleaveWithinAWriteAsync),
		new("WaitForData_WithPendingData_ReturnsTrueWithoutConsumingIt", "WaitForDataAsync: true when data is available, and waiting consumes nothing.", WaitForDataWithPendingDataReturnsTrueWithoutConsumingItAsync),
		new("WaitForData_WithNoData_ReturnsFalseAfterTheTimeout", "WaitForDataAsync: false once the timeout elapses, measured with the clock of the transport.", WaitForDataWithNoDataReturnsFalseAfterTheTimeoutAsync),
		new("WaitForData_WithZeroTimeout_ReturnsAtOnce", "WaitForDataAsync: a timeout of zero does not wait.", WaitForDataWithZeroTimeoutReturnsAtOnceAsync),
		new("WaitForData_DataArrivingDuringTheWait_ReturnsTrue", "WaitForDataAsync: returns as soon as data arrives, not when the timeout elapses.", WaitForDataArrivingDuringTheWaitReturnsTrueAsync),
		new("WaitForData_DataArrivingAfterTheTimeout_IsFoundByTheNextWait", "WaitForDataAsync: a wait that timed out loses nothing; the next wait finds the data.", WaitForDataArrivingAfterTheTimeoutIsFoundByTheNextWaitAsync),
		new("WaitForData_WithACancelledToken_Throws", "WaitForDataAsync observes its token: a cancelled token throws OperationCanceledException.", WaitForDataWithACancelledTokenThrowsAsync),
		new("WaitForData_CancelledWhileWaiting_ReturnsWithinOneSecond", "WaitForDataAsync: cancellation while waiting is observed within one second and does not close the transport.", WaitForDataCancelledWhileWaitingReturnsWithinOneSecondAsync),
		new("Output_AtTheLimit_IsDeliveredComplete", "The buffer bound counts unread text and is exceeded only above the limit: text of exactly the limit is delivered.", OutputAtTheLimitIsDeliveredCompleteAsync),
		new("Output_BeyondTheLimit_FailsWithTheLimitAndNoOutput", "ReadAvailable: output beyond the buffer limit fails with DeviceOutputLimitExceededException (Limit set, no output in the message), never silently truncates.", OutputBeyondTheLimitFailsWithTheLimitAndNoOutputAsync),
		new("PeerClose_EndsTheTransport_AndReleasesAPendingWait", "IsAlive is false once the device closed the connection, and a pending WaitForDataAsync is released (returns false).", PeerCloseEndsTheTransportAndReleasesAPendingWaitAsync),
		new("PeerDrop_EndsTheTransport_AndReleasesAPendingWait", "The same when the connection is cut abruptly.", PeerDropEndsTheTransportAndReleasesAPendingWaitAsync),
		new("PeerClose_LeavesTheOutputSentBeforeItReadable", "Output that arrived before the device closed is still readable after the close; only then do waits return false.", PeerCloseLeavesTheOutputSentBeforeItReadableAsync),
		new("Write_AfterThePeerClosed_FailsWithTheDocumentedException", "WriteAsync on a closed transport fails (with the exception the implementation documents) instead of hanging or succeeding silently.", WriteAfterThePeerClosedFailsWithTheDocumentedExceptionAsync),
		new("Abort_ReturnsAtOnce_AndMarksTheTransportClosed", "IAbortableTransport.Abort: returns at once, IsAlive is false, waits complete, writes fail with DeviceConnectionException.", AbortReturnsAtOnceAndMarksTheTransportClosedAsync),
		new("Abort_ReleasesAPendingWait", "IAbortableTransport.Abort: every pending WaitForDataAsync completes.", AbortReleasesAPendingWaitAsync),
		new("Abort_KeepsTheOutputThatArrivedBeforeIt", "IAbortableTransport.Abort: the output that arrived before the abort is still readable.", AbortKeepsTheOutputThatArrivedBeforeItAsync),
		new("Abort_IsIdempotent_FromManyThreads_AndNeverThrows", "IAbortableTransport.Abort: idempotent, safe from any thread, never throws; DisposeAsync after it completes within the close limit.", AbortIsIdempotentFromManyThreadsAndNeverThrowsAsync),
		new("Abort_FreesAWriteBlockedByAStalledPeer", "IAbortableTransport.Abort: frees a call that is blocked inside the wire library, which no token can cancel.", AbortFreesAWriteBlockedByAStalledPeerAsync),
		new("Dispose_IsIdempotent_AndConcurrentCallsAllComplete", "DisposeAsync: idempotent, concurrent calls all complete within the close limit, never throws.", DisposeIsIdempotentAndConcurrentCallsAllCompleteAsync),
		new("Dispose_ReleasesAPendingWait", "DisposeAsync: a pending WaitForDataAsync is released (carrier rule shared by SSH and Telnet).", DisposeReleasesAPendingWaitAsync),
		new("Dispose_WithAStalledPeer_CompletesWithinTheCloseLimit", "DisposeAsync: bounded by the close limit even when the device has stopped reading.", DisposeWithAStalledPeerCompletesWithinTheCloseLimitAsync),
		new("Dispose_AfterThePeerClosed_Completes", "DisposeAsync after the device closed the connection completes and never throws.", DisposeAfterThePeerClosedCompletesAsync),
		new("AfterDispose_TheTransportIsClosed", "After DisposeAsync: IsAlive is false, waits return false at once, reads are empty, writes fail.", AfterDisposeTheTransportIsClosedAsync),
	];

	/// <summary>Finds a scenario by its name.</summary>
	/// <param name="name">The name of the scenario.</param>
	/// <returns>The scenario.</returns>
	/// <exception cref="ArgumentException">There is no scenario of that name.</exception>
	public static ContractScenario<ITransportContractHarness> Find(string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		foreach (ContractScenario<ITransportContractHarness> scenario in All)
		{
			if (string.Equals(scenario.Name, name, StringComparison.Ordinal))
			{
				return scenario;
			}
		}

		throw new ArgumentException($"There is no transport contract scenario named '{name}'.", nameof(name));
	}
}
