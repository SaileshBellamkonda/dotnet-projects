// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Testing.Contracts;

namespace GoldBull.NetTiller.TestKit.Adapters;

/// <summary>
/// The xunit entry point of <see cref="TransportContractScenarios"/>: derive a test class in the test project of an <see cref="IDeviceTransport"/> implementation, supply its harness, and
/// every scenario of the transport contract runs against that implementation as a test of the same name.
/// </summary>
/// <remarks>
/// <para>
/// There is one test per scenario and its method name is the name of the scenario, so a test result names the clause that failed. A scenario the implementation cannot exercise (a capability the harness
/// does not state) is reported as skipped with the reason. A test of the derived class that is skipped for a reason other than the capabilities of the harness is a defect of the harness.
/// </para>
/// <para>
/// The derived class creates a new harness for each test (<see cref="CreateHarnessAsync"/>) and owns nothing across tests. Whether the derived class is parallel, in a collection or in a fixture is its
/// decision: the scenarios measure time, so a carrier that counts threads or bounds latency belongs in a non-parallel collection.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public abstract class TransportContractTests
{
	/// <summary>Creates the harness of the implementation under test for one scenario.</summary>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the harness; it is disposed after the scenario.</returns>
	protected abstract ValueTask<ITransportContractHarness> CreateHarnessAsync();

	/// <summary>IDeviceTransport.IsAlive: true while the remote end has not closed the channel.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task IsAlive_AfterOpen_IsTrue() => RunAsync(nameof(IsAlive_AfterOpen_IsTrue));

	/// <summary>ReadAvailable: returns the empty string, at once, when nothing is available.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task ReadAvailable_WithNothingPending_ReturnsTheEmptyString() => RunAsync(nameof(ReadAvailable_WithNothingPending_ReturnsTheEmptyString));

	/// <summary>ReadAvailable: drains all data currently available, in order, and a second call returns nothing.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task ReadAvailable_Drains_AndClears() => RunAsync(nameof(ReadAvailable_Drains_AndClears));

	/// <summary>IDeviceTransport: the transport delivers text as received; line-feed normalization and ANSI stripping happen above this layer.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Read_Output_IsDeliveredAsReceived() => RunAsync(nameof(Read_Output_IsDeliveredAsReceived));

	/// <summary>IDeviceTransport: bytes are decoded with the encoding of the request (UTF-8).</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Read_UnicodeText_IsDecoded() => RunAsync(nameof(Read_UnicodeText_IsDecoded));

	/// <summary>A reader that keeps up loses no data under the bounded buffer.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Read_LargeOutput_ArrivesCompleteAndInOrder() => RunAsync(nameof(Read_LargeOutput_ArrivesCompleteAndInOrder));

	/// <summary>One stateful decoder per session: a character split over reads is reassembled, and WaitForDataAsync is true exactly when ReadAvailable returns something.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Read_SplitMultiByteCharacters_AreReassembled() => RunAsync(nameof(Read_SplitMultiByteCharacters_AreReassembled));

	/// <summary>The transport does not interpret or drop escape sequences, whatever packets they arrive in.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Read_SplitEscapeSequence_ArrivesIntact() => RunAsync(nameof(Read_SplitEscapeSequence_ArrivesIntact));

	/// <summary>One reader and one writer at the same time lose nothing and fail nothing (carrier rule; see SupportsConcurrentUse).</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Read_WhileWriting_LosesNothing() => RunAsync(nameof(Read_WhileWriting_LosesNothing));

	/// <summary>WriteAsync: the text reaches the device as given, with no line ending added and nothing altered.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Write_Text_ArrivesVerbatim() => RunAsync(nameof(Write_Text_ArrivesVerbatim));

	/// <summary>WriteAsync: writes awaited one after the other reach the device in order.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Write_Sequence_ArrivesInOrder() => RunAsync(nameof(Write_Sequence_ArrivesInOrder));

	/// <summary>WriteAsync(""): completes, sends nothing, leaves the transport usable.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Write_Empty_SendsNothing() => RunAsync(nameof(Write_Empty_SendsNothing));

	/// <summary>WriteAsync(null): argument validation comes first and leaves the transport usable.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Write_Null_ThrowsArgumentNull() => RunAsync(nameof(Write_Null_ThrowsArgumentNull));

	/// <summary>WriteAsync observes its token: a cancelled token throws OperationCanceledException before anything is sent.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Write_WithACancelledToken_ThrowsAndSendsNothing() => RunAsync(nameof(Write_WithACancelledToken_ThrowsAndSendsNothing));

	/// <summary>WriteAsync: a large write (256 KiB, one logical line) reaches the device complete.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Write_Large_ArrivesComplete() => RunAsync(nameof(Write_Large_ArrivesComplete));

	/// <summary>Writes from several threads are serialized: a write is never interleaved with another (carrier rule; see SupportsConcurrentUse).</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Write_Concurrent_DoesNotInterleaveWithinAWrite() => RunAsync(nameof(Write_Concurrent_DoesNotInterleaveWithinAWrite));

	/// <summary>WaitForDataAsync: true when data is available, and waiting consumes nothing.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task WaitForData_WithPendingData_ReturnsTrueWithoutConsumingIt() => RunAsync(nameof(WaitForData_WithPendingData_ReturnsTrueWithoutConsumingIt));

	/// <summary>WaitForDataAsync: false once the timeout elapses, measured with the clock of the transport.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task WaitForData_WithNoData_ReturnsFalseAfterTheTimeout() => RunAsync(nameof(WaitForData_WithNoData_ReturnsFalseAfterTheTimeout));

	/// <summary>WaitForDataAsync: a timeout of zero does not wait.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task WaitForData_WithZeroTimeout_ReturnsAtOnce() => RunAsync(nameof(WaitForData_WithZeroTimeout_ReturnsAtOnce));

	/// <summary>WaitForDataAsync: returns as soon as data arrives, not when the timeout elapses.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task WaitForData_DataArrivingDuringTheWait_ReturnsTrue() => RunAsync(nameof(WaitForData_DataArrivingDuringTheWait_ReturnsTrue));

	/// <summary>WaitForDataAsync: a wait that timed out loses nothing; the next wait finds the data.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task WaitForData_DataArrivingAfterTheTimeout_IsFoundByTheNextWait() => RunAsync(nameof(WaitForData_DataArrivingAfterTheTimeout_IsFoundByTheNextWait));

	/// <summary>WaitForDataAsync observes its token: a cancelled token throws OperationCanceledException.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task WaitForData_WithACancelledToken_Throws() => RunAsync(nameof(WaitForData_WithACancelledToken_Throws));

	/// <summary>WaitForDataAsync: cancellation while waiting is observed within one second and does not close the transport.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task WaitForData_CancelledWhileWaiting_ReturnsWithinOneSecond() => RunAsync(nameof(WaitForData_CancelledWhileWaiting_ReturnsWithinOneSecond));

	/// <summary>The buffer bound counts unread text and is exceeded only above the limit: text of exactly the limit is delivered.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Output_AtTheLimit_IsDeliveredComplete() => RunAsync(nameof(Output_AtTheLimit_IsDeliveredComplete));

	/// <summary>ReadAvailable: output beyond the buffer limit fails with DeviceOutputLimitExceededException (Limit set, no output in the message), never silently truncates.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Output_BeyondTheLimit_FailsWithTheLimitAndNoOutput() => RunAsync(nameof(Output_BeyondTheLimit_FailsWithTheLimitAndNoOutput));

	/// <summary>IsAlive is false once the device closed the connection, and a pending WaitForDataAsync is released (returns false).</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task PeerClose_EndsTheTransport_AndReleasesAPendingWait() => RunAsync(nameof(PeerClose_EndsTheTransport_AndReleasesAPendingWait));

	/// <summary>The same when the connection is cut abruptly.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task PeerDrop_EndsTheTransport_AndReleasesAPendingWait() => RunAsync(nameof(PeerDrop_EndsTheTransport_AndReleasesAPendingWait));

	/// <summary>Output that arrived before the device closed is still readable after the close; only then do waits return false.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task PeerClose_LeavesTheOutputSentBeforeItReadable() => RunAsync(nameof(PeerClose_LeavesTheOutputSentBeforeItReadable));

	/// <summary>WriteAsync on a closed transport fails (with the exception the implementation documents) instead of hanging or succeeding silently.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Write_AfterThePeerClosed_FailsWithTheDocumentedException() => RunAsync(nameof(Write_AfterThePeerClosed_FailsWithTheDocumentedException));

	/// <summary>IAbortableTransport.Abort: returns at once, IsAlive is false, waits complete, writes fail with DeviceConnectionException.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Abort_ReturnsAtOnce_AndMarksTheTransportClosed() => RunAsync(nameof(Abort_ReturnsAtOnce_AndMarksTheTransportClosed));

	/// <summary>IAbortableTransport.Abort: every pending WaitForDataAsync completes.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Abort_ReleasesAPendingWait() => RunAsync(nameof(Abort_ReleasesAPendingWait));

	/// <summary>IAbortableTransport.Abort: the output that arrived before the abort is still readable.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Abort_KeepsTheOutputThatArrivedBeforeIt() => RunAsync(nameof(Abort_KeepsTheOutputThatArrivedBeforeIt));

	/// <summary>IAbortableTransport.Abort: idempotent, safe from any thread, never throws; DisposeAsync after it completes within the close limit.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Abort_IsIdempotent_FromManyThreads_AndNeverThrows() => RunAsync(nameof(Abort_IsIdempotent_FromManyThreads_AndNeverThrows));

	/// <summary>IAbortableTransport.Abort: frees a call that is blocked inside the wire library, which no token can cancel.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Abort_FreesAWriteBlockedByAStalledPeer() => RunAsync(nameof(Abort_FreesAWriteBlockedByAStalledPeer));

	/// <summary>DisposeAsync: idempotent, concurrent calls all complete within the close limit, never throws.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Dispose_IsIdempotent_AndConcurrentCallsAllComplete() => RunAsync(nameof(Dispose_IsIdempotent_AndConcurrentCallsAllComplete));

	/// <summary>DisposeAsync: a pending WaitForDataAsync is released (carrier rule shared by SSH and Telnet).</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Dispose_ReleasesAPendingWait() => RunAsync(nameof(Dispose_ReleasesAPendingWait));

	/// <summary>DisposeAsync: bounded by the close limit even when the device has stopped reading.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Dispose_WithAStalledPeer_CompletesWithinTheCloseLimit() => RunAsync(nameof(Dispose_WithAStalledPeer_CompletesWithinTheCloseLimit));

	/// <summary>DisposeAsync after the device closed the connection completes and never throws.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Dispose_AfterThePeerClosed_Completes() => RunAsync(nameof(Dispose_AfterThePeerClosed_Completes));

	/// <summary>After DisposeAsync: IsAlive is false, waits return false at once, reads are empty, writes fail.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task AfterDispose_TheTransportIsClosed() => RunAsync(nameof(AfterDispose_TheTransportIsClosed));

	private async Task RunAsync(string name)
	{
		ContractScenario<ITransportContractHarness> scenario = TransportContractScenarios.Find(name);
		await using ITransportContractHarness harness = await CreateHarnessAsync();

		try
		{
			await scenario.RunAsync(harness, TestContext.Current.CancellationToken);
		}
		catch (ContractNotApplicableException notApplicable)
		{
			Assert.Skip(notApplicable.Message);
		}
	}
}
