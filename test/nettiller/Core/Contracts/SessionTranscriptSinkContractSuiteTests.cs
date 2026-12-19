// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

#pragma warning disable GBNP0003 // the tests exercise the typed members of the experimental transcript

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// Tests of the transcript sink contract suite itself: a sink that keeps the contract passes every scenario, and the same sink made to break one clause fails the scenario of that clause, with a message that starts with the
/// name of the scenario. Every scenario has at least one such failing example, and the capabilities of a harness change the verdict as documented.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SessionTranscriptSinkContractSuiteTests
{
	private const string ROUND_TRIP = "Transcript_RoundTrip_StoresEveryEntryInOrder";

	private const string TWO_SESSIONS = "OpenAsync_ForTwoSessions_StoresEachOnItsOwn";

	private const string AFTER_DISPOSE = "Transcript_UsedAfterDispose_DoesNothing";

	private const string CONCURRENT = "AppendAsync_Concurrently_StoresEveryEntryIntact";

	private const string WITHOUT_TEXT = "AppendAsync_WithoutText_IsStoredWithItsDirection";

	private const string STORE_FAILURE = "Store_WhenItFails_NeverThrowsOutOfTheSink";

	private const string CANCELLED_OPEN = "OpenAsync_WithACancelledToken_CancelsOrOpens";

	private const string CANCELLED_APPEND = "AppendAsync_WithACancelledToken_CancelsOrStores";

	private const string TYPED = "AppendAsync_OfATypedMessage_KeepsCorrelationAndOperation";

	private enum Fault
	{
		None,
		DropsEverySecondEntry,
		KeepsOnlyTheFirstTwoEntries,
		ReversesTheOrder,
		StoresAfterDispose,
		ThrowsAfterDispose,
		ThrowsOnTheSecondDispose,
		InterleavesConcurrentAppends,
		ThrowsWhenTheStoreFails,
		ThrowsOnACancelledOpen,
		ThrowsOnACancelledAppend,
		DropsEntriesWithoutText,
		SharesOneListBetweenSessions,
		DropsTheTypedMembers,
	}

	// A sink broken in one place: the scenario that must fail, the name of the case, and what the message must say.
	private static readonly (string Scenario, Fault Fault, string Message)[] _failures =
	[
		(ROUND_TRIP, Fault.DropsEverySecondEntry, "the number of entries stored for the round trip: expected 5 but was 3"),
		(ROUND_TRIP, Fault.KeepsOnlyTheFirstTwoEntries, "the number of entries stored for the round trip: expected 5 but was 2"),
		(ROUND_TRIP, Fault.ReversesTheOrder, "entry 0 stored for the round trip"),
		(TWO_SESSIONS, Fault.SharesOneListBetweenSessions, "the number of entries stored for the first session"),
		(AFTER_DISPOSE, Fault.StoresAfterDispose, "the number of entries stored for an entry appended before the disposal and one after it: expected 1 but was 2"),
		(AFTER_DISPOSE, Fault.ThrowsAfterDispose, "AppendAsync after DisposeAsync: expected to complete but ObjectDisposedException was thrown."),
		(AFTER_DISPOSE, Fault.ThrowsOnTheSecondDispose, "a second DisposeAsync: expected to complete but ObjectDisposedException was thrown."),
		(CONCURRENT, Fault.InterleavesConcurrentAppends, "A stored entry is not one that was appended"),
		(WITHOUT_TEXT, Fault.DropsEntriesWithoutText, "the number of entries stored for entries without text: expected 3 but was 1"),
		(STORE_FAILURE, Fault.ThrowsWhenTheStoreFails, "OpenAsync over a store that fails: expected to complete but IOException was thrown."),
		(CANCELLED_OPEN, Fault.ThrowsOnACancelledOpen, "OpenAsync with a cancelled token threw InvalidOperationException, but it must cancel or open."),
		(CANCELLED_APPEND, Fault.ThrowsOnACancelledAppend, "AppendAsync with a cancelled token threw InvalidOperationException, but it must cancel or store the entry."),
		(TYPED, Fault.DropsTheTypedMembers, "entry 0 stored for a session of typed messages"),
	];

	/// <summary>Gets the failing examples: the scenario that must fail and the name of the fault.</summary>
	/// <value>One row for each example.</value>
	public static TheoryData<string, string> Failures
	{
		get
		{
			TheoryData<string, string> rows = new();
			foreach ((string scenario, Fault fault, _) in _failures)
			{
				rows.Add(scenario, fault.ToString());
			}

			return rows;
		}
	}

	/// <summary>Gets the scenarios of the suite.</summary>
	/// <value>The names.</value>
	public static TheoryData<string> Scenarios => [.. SessionTranscriptSinkContractScenarios.All.Select(static scenario => scenario.Name)];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that a sink that keeps the contract passes every scenario, so that a failure below is caused by the one place where it was broken.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(Scenarios))]
	public async Task Scenario_OnASinkThatKeepsTheContract_Passes(string scenario)
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.None, new SessionTranscriptSinkContractCapabilities { CanFailStore = true });

		// Act
		Exception? failure = await Record.ExceptionAsync(() => SessionTranscriptSinkContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that a sink broken in one place fails the scenario of that place with a message that starts with the name of the scenario and says where.
	/// </summary>
	/// <param name="scenario">The name of the scenario that must fail.</param>
	/// <param name="faultName">The name of the fault.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(Failures))]
	public async Task Scenario_OnABrokenSink_FailsWithTheNameOfTheScenario(string scenario, string faultName)
	{
		// Arrange
		Fault fault = Enum.Parse<Fault>(faultName);
		string expected = _failures.Single(row => row.Scenario == scenario && row.Fault == fault).Message;
		await using BrokenHarness harness = new(fault, new SessionTranscriptSinkContractCapabilities { CanFailStore = true });

		// Act
		ContractViolationException failure = await Assert.ThrowsAsync<ContractViolationException>(() => SessionTranscriptSinkContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.StartsWith(scenario + ": ", failure.Message, StringComparison.Ordinal);
		Assert.Contains(expected, failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the sink that interleaves holds its first append until the second one arrives, and holds no append after that pair: the pair is brought together by a handshake and not by a timer, so the verdict of
	/// the concurrent scenario does not depend on the clock or on the order in which the producers start, and no append after the pair waits for a partner that does not come.
	/// </summary>
	/// <returns>A task that completes when the appends have completed.</returns>
	[Fact]
	public async Task InterleavingSink_AfterTheFirstPair_HoldsNoAppend()
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.InterleavesConcurrentAppends, new SessionTranscriptSinkContractCapabilities());
		TranscriptSessionInfo session = new() { SessionId = Guid.CreateVersion7(), DeviceType = "linux" };
		await using ISessionTranscript transcript = await harness.Sink.OpenAsync(session, Ct);

		// Act
		ValueTask first = transcript.AppendAsync(new TranscriptEntry(TimeSpan.Zero, TranscriptDirection.Read, "first"), Ct);
		bool firstWaitsForItsPartner = !first.IsCompleted;
		ValueTask second = transcript.AppendAsync(new TranscriptEntry(TimeSpan.Zero, TranscriptDirection.Read, "second"), Ct);
		await second;
		await first;
		ValueTask third = transcript.AppendAsync(new TranscriptEntry(TimeSpan.Zero, TranscriptDirection.Read, "third"), Ct);
		bool thirdCompletesAtOnce = third.IsCompletedSuccessfully;
		await third;
		IReadOnlyList<TranscriptEntry> stored = await harness.ReadStoredAsync(session, Ct);

		// Assert
		Assert.True(firstWaitsForItsPartner);
		Assert.True(thirdCompletesAtOnce);
		Assert.Equal(["<<interleaved>>", "<<interleaved>>", "third"], stored.Select(static entry => entry.Text));
	}

	/// <summary>
	/// Verifies that every scenario has at least one failing example.
	/// </summary>
	[Fact]
	public void Failures_CoverEveryScenario()
	{
		// Arrange
		string[] covered = [.. _failures.Select(static row => row.Scenario).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
		string[] scenarios = [.. SessionTranscriptSinkContractScenarios.All.Select(static scenario => scenario.Name).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(scenarios, covered);
	}

	/// <summary>
	/// Verifies that a harness that cannot make its store fail has the scenario of the failure of the store reported as not applicable, never as passed.
	/// </summary>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Fact]
	public async Task StoreFailureScenario_WhenTheHarnessCannotFailTheStore_IsNotApplicable()
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.None, new SessionTranscriptSinkContractCapabilities());

		// Act
		ContractNotApplicableException skipped = await Assert.ThrowsAsync<ContractNotApplicableException>(() => SessionTranscriptSinkContractScenarios.Find(STORE_FAILURE).RunAsync(harness, Ct));

		// Assert
		Assert.Contains("cannot make the store", skipped.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a sink that records command-line sessions only is not judged on typed messages.
	/// </summary>
	[Fact]
	public async Task TypedScenario_WhenTheSinkTakesNoTypedMessages_IsNotApplicable()
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.DropsTheTypedMembers, new SessionTranscriptSinkContractCapabilities { SupportsTypedMessages = false });

		// Act
		ContractNotApplicableException skipped = await Assert.ThrowsAsync<ContractNotApplicableException>(() => SessionTranscriptSinkContractScenarios.Find(TYPED).RunAsync(harness, Ct));

		// Assert
		Assert.Contains("command-line sessions only", skipped.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a store that keeps no order passes when the harness says so, and is judged on the order when it does not.
	/// </summary>
	/// <param name="keepsOrder">What the harness states.</param>
	/// <param name="passes">Whether the round trip and the concurrent scenario pass.</param>
	/// <returns>A task that completes when the scenarios have run.</returns>
	[Theory]
	[InlineData(true, false)]
	[InlineData(false, true)]
	public async Task OrderScenarios_OnAStoreThatReversesTheOrder_AreJudgedByTheCapability(bool keepsOrder, bool passes)
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.ReversesTheOrder, new SessionTranscriptSinkContractCapabilities { KeepsOrder = keepsOrder });

		// Act
		Exception? roundTrip = await Record.ExceptionAsync(() => SessionTranscriptSinkContractScenarios.Find(ROUND_TRIP).RunAsync(harness, Ct));
		Exception? concurrent = await Record.ExceptionAsync(() => SessionTranscriptSinkContractScenarios.Find(CONCURRENT).RunAsync(harness, Ct));

		// Assert
		Assert.Equal(passes, roundTrip is null);
		Assert.Equal(passes, concurrent is null);
	}

	/// <summary>
	/// Verifies that a sink with a size limit passes when the harness says it is bounded, and fails the scenarios when it does not.
	/// </summary>
	/// <param name="bounded">What the harness states.</param>
	/// <returns>A task that completes when the scenarios have run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task CountingScenarios_OnABoundedStore_AreJudgedByTheCapability(bool bounded)
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.KeepsOnlyTheFirstTwoEntries, new SessionTranscriptSinkContractCapabilities { IsBounded = bounded });

		// Act
		Exception? roundTrip = await Record.ExceptionAsync(() => SessionTranscriptSinkContractScenarios.Find(ROUND_TRIP).RunAsync(harness, Ct));
		Exception? withoutText = await Record.ExceptionAsync(() => SessionTranscriptSinkContractScenarios.Find(WITHOUT_TEXT).RunAsync(harness, Ct));

		// Assert
		Assert.Equal(bounded, roundTrip is null);
		Assert.Equal(bounded, withoutText is null);
	}

	/// <summary>
	/// Verifies that a bounded store is never allowed to hold an entry that was not appended, nor one twice, even without an order.
	/// </summary>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Fact]
	public async Task RoundTrip_OnAnUnorderedStoreThatHoldsAnEntryTwice_Fails()
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.None, new SessionTranscriptSinkContractCapabilities { KeepsOrder = false, IsBounded = true }) { RepeatTheFirstEntry = true };

		// Act
		ContractViolationException failure = await Assert.ThrowsAsync<ContractViolationException>(() => SessionTranscriptSinkContractScenarios.Find(ROUND_TRIP).RunAsync(harness, Ct));

		// Assert
		Assert.Contains("more than once", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an unknown or blank scenario name is refused.
	/// </summary>
	[Fact]
	public void Find_WithAnUnknownOrBlankName_Throws()
	{
		// Act and Assert
		Assert.Throws<ArgumentException>(static () => SessionTranscriptSinkContractScenarios.Find("No_Such_Scenario"));
		Assert.Throws<ArgumentException>(static () => SessionTranscriptSinkContractScenarios.Find(" "));
		Assert.Throws<ArgumentNullException>(static () => SessionTranscriptSinkContractScenarios.Find(null!));
	}

	private sealed class BrokenHarness(Fault fault, SessionTranscriptSinkContractCapabilities capabilities) : ISessionTranscriptSinkContractHarness
	{
		private readonly Lock _gate = new();

		private readonly Dictionary<Guid, List<TranscriptEntry>> _stored = [];

		private BrokenSink? _sink;

		public SessionTranscriptSinkContractCapabilities Capabilities { get; } = capabilities;

		public bool RepeatTheFirstEntry { get; init; }

		public ISessionTranscriptSink Sink => _sink ??= new BrokenSink(this, fault, failing: false);

		public ValueTask<IReadOnlyList<TranscriptEntry>> ReadStoredAsync(TranscriptSessionInfo session, CancellationToken cancellationToken)
		{
			lock (_gate)
			{
				Guid key = fault == Fault.SharesOneListBetweenSessions ? Guid.Empty : session.SessionId;
				List<TranscriptEntry> entries = _stored.TryGetValue(key, out List<TranscriptEntry>? held) ? [.. held] : [];
				if (RepeatTheFirstEntry && entries.Count > 0)
				{
					entries[Math.Min(1, entries.Count - 1)] = entries[0];
				}

				return ValueTask.FromResult<IReadOnlyList<TranscriptEntry>>(entries);
			}
		}

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The sink holds nothing to dispose.")]
		public ValueTask<ISessionTranscriptSink> CreateSinkWithFailingStoreAsync(CancellationToken cancellationToken) =>
			ValueTask.FromResult<ISessionTranscriptSink>(new BrokenSink(this, fault, failing: true));

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;

		public void Store(Guid sessionId, TranscriptEntry entry, bool atTheFront = false)
		{
			lock (_gate)
			{
				Guid key = fault == Fault.SharesOneListBetweenSessions ? Guid.Empty : sessionId;
				if (!_stored.TryGetValue(key, out List<TranscriptEntry>? entries))
				{
					entries = [];
					_stored[key] = entries;
				}

				if (atTheFront)
				{
					entries.Insert(0, entry);
				}
				else
				{
					entries.Add(entry);
				}
			}
		}

		public int CountOf(Guid sessionId)
		{
			lock (_gate)
			{
				return _stored.TryGetValue(fault == Fault.SharesOneListBetweenSessions ? Guid.Empty : sessionId, out List<TranscriptEntry>? entries) ? entries.Count : 0;
			}
		}
	}

	private sealed class BrokenSink(BrokenHarness harness, Fault fault, bool failing) : ISessionTranscriptSink
	{
		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the transcript and disposes it.")]
		public ValueTask<ISessionTranscript> OpenAsync(TranscriptSessionInfo session, CancellationToken cancellationToken = default)
		{
			if (failing && fault == Fault.ThrowsWhenTheStoreFails)
			{
				throw new IOException("the store is down");
			}

			if (fault == Fault.ThrowsOnACancelledOpen && cancellationToken.IsCancellationRequested)
			{
				throw new InvalidOperationException("cancelled");
			}

			return ValueTask.FromResult<ISessionTranscript>(new BrokenTranscript(harness, fault, failing, session.SessionId));
		}
	}

	private sealed class BrokenTranscript(BrokenHarness harness, Fault fault, bool failing, Guid sessionId) : ISessionTranscript
	{
		private readonly TaskCompletionSource _firstPair = new(TaskCreationOptions.RunContinuationsAsynchronously);

		private int _count;

		private int _disposals;

		private volatile bool _disposed;

		public async ValueTask AppendAsync(TranscriptEntry entry, CancellationToken cancellationToken = default)
		{
			ObjectDisposedException.ThrowIf(_disposed && fault == Fault.ThrowsAfterDispose, this);
			if (_disposed && fault != Fault.StoresAfterDispose)
			{
				return;
			}

			if (failing)
			{
				return;
			}

			if (fault == Fault.ThrowsOnACancelledAppend && cancellationToken.IsCancellationRequested)
			{
				throw new InvalidOperationException("cancelled");
			}

			if (fault == Fault.DropsEntriesWithoutText && string.IsNullOrEmpty(entry.Text))
			{
				return;
			}

			int number = Interlocked.Increment(ref _count);
			if (fault == Fault.DropsEverySecondEntry && number % 2 == 0)
			{
				return;
			}

			if (fault == Fault.KeepsOnlyTheFirstTwoEntries && number > 2)
			{
				return;
			}

			if (fault == Fault.InterleavesConcurrentAppends && number <= 2)
			{
				// The first two appends are the pair: the first waits until the second arrives, so two appends are in flight together whatever the clock, the order in which the producers start or the number of free pool threads
				// (a waiting append gives its thread back); the store mixes the entries of the pair. No other append waits, so no append after the pair is left waiting for a partner that does not come.
				// The wait is what ties the fault to a real overlap: the first append completes only after the second has arrived, so a scenario that stopped appending from several threads at once would leave the first append
				// waiting, and the scenario would end by its own time bound instead of by finding the interleaving. The wait has no bound of its own: it ends when the partner arrives or the token of the caller is cancelled, and the
				// concurrent scenario passes CancellationToken.None, so its time bound is what ends the wait there.
				if (number == 1)
				{
					await _firstPair.Task.WaitAsync(cancellationToken);
				}
				else
				{
					_firstPair.SetResult();
				}

				harness.Store(sessionId, entry with { Text = "<<interleaved>>" });
				return;
			}

			if (fault == Fault.DropsTheTypedMembers)
			{
				entry = entry with { Correlation = null, Operation = null };
			}

			harness.Store(sessionId, entry, atTheFront: fault == Fault.ReversesTheOrder);
		}

		public ValueTask DisposeAsync()
		{
			ObjectDisposedException.ThrowIf(Interlocked.Increment(ref _disposals) > 1 && fault == Fault.ThrowsOnTheSecondDispose, this);

			_disposed = true;
			return ValueTask.CompletedTask;
		}
	}
}
