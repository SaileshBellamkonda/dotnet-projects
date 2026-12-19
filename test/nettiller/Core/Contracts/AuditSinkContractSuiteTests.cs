// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// Tests of the audit sink contract suite itself: a sink that keeps the contract passes every scenario, and the same sink made to break one clause fails the scenario of that clause, with a message that starts with the name
/// of the scenario. Every scenario has at least one such failing example, and the capabilities of a harness change the verdict as documented. The sink that keeps the contract is the reference double of these tests; the
/// recording sink of the plugin API tests and the sink of the sample run the suite in their own classes.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AuditSinkContractSuiteTests
{
	private const string ROUND_TRIP = "WriteAsync_OfEventsOfEveryOutcome_StoresEachWithAllItsMembers";

	private const string CONCURRENT = "WriteAsync_Concurrently_StoresEveryEventOnce";

	private const string CANCELLED = "WriteAsync_WithACancelledToken_CancelsOrStores";

	private enum Fault
	{
		None,
		DropsEveryOtherEvent,
		ReversesTheOrder,
		LosesTheReasonCode,
		LosesTheFailureKind,
		LosesTheActor,
		LosesTheDryRunFlag,
		LosesTheProtocol,
		LosesTheOperationName,
		LosesTheAccess,
		TruncatesTheTimeToTheSecond,
		StoresAnEventTwice,
		StoresAnEventThatWasNotWritten,
		DropsOverlappingWrites,
		ThrowsOnACancelledToken,
		CancelsOnACancelledToken,
		SwallowsACancelledWrite,
		CancelsButDropsTheNextEvent,
		CancelsButStoresTheEventTwice,
		AltersTheKind,
		AltersTheHost,
		AltersThePort,
		AltersTheDeviceType,
		AltersTheIdentity,
		LosesTheCredentialDomain,
		LosesTheTransportName,
		AltersTheCommandCount,
		AltersTheOutcome,
		AltersTheDuration,
	}

	// A sink broken in one place: the scenario that must fail, the name of the case, and what the message must say.
	private static readonly (string Scenario, Fault Fault, string Message)[] _failures =
	[
		(ROUND_TRIP, Fault.DropsEveryOtherEvent, "the number of events stored for the events written one after the other: expected 4 but was 2"),
		(ROUND_TRIP, Fault.ReversesTheOrder, "The events are stored out of order (the events written one after the other): the event with the sequence 3 follows the event with the sequence 4."),
		(ROUND_TRIP, Fault.LosesTheReasonCode, "the reason code of the stored event (the events written one after the other, event 3): expected \"policy.denied\" but was null."),
		(ROUND_TRIP, Fault.LosesTheFailureKind, "the failure kind of the stored event (the events written one after the other, event 2): expected ConfigRejected but was null."),
		(ROUND_TRIP, Fault.LosesTheActor, "the actor of the stored event (the events written one after the other, event 1): expected \"audit-actor\" but was null."),
		(ROUND_TRIP, Fault.LosesTheProtocol, "the protocol of the stored event (the events written one after the other, event 1): expected \"echo\" but was null."),
		(ROUND_TRIP, Fault.LosesTheOperationName, "the operation name of the stored event (the events written one after the other, event 1): expected \"config.set\" but was null."),
		(ROUND_TRIP, Fault.LosesTheAccess, "the access of the stored event (the events written one after the other, event 1): expected Write but was null."),
		(ROUND_TRIP, Fault.LosesTheDryRunFlag, "the dry-run flag of the stored event (the events written one after the other, event 3): expected True but was False."),
		(ROUND_TRIP, Fault.TruncatesTheTimeToTheSecond, "the time of the stored event (the events written one after the other, event 1)"),
		(ROUND_TRIP, Fault.StoresAnEventTwice, "The event with the sequence 2 is stored more than once (the events written one after the other)."),
		(ROUND_TRIP, Fault.StoresAnEventThatWasNotWritten, "A stored event is not one that was written (the events written one after the other): its sequence 9999 was never written."),
		(CONCURRENT, Fault.DropsOverlappingWrites, "the number of events stored for the events written from several threads: expected 80 but was 78"),
		(CONCURRENT, Fault.ReversesTheOrder, "The events are stored out of order (the events written from several threads)"),
		(CANCELLED, Fault.ThrowsOnACancelledToken, "WriteAsync with a cancelled token threw InvalidOperationException, but it must cancel or complete."),
		(CANCELLED, Fault.DropsEveryOtherEvent, "the number of events stored for the events around a write with a cancelled token that completed: expected 3 but was 2"),
		(CANCELLED, Fault.SwallowsACancelledWrite, "the number of events stored for the events around a write with a cancelled token that completed: expected 3 but was 2"),
		(CANCELLED, Fault.CancelsButDropsTheNextEvent, "the number of events stored for the events around a cancelled write: expected 3 but was 1"),
		(CANCELLED, Fault.CancelsButStoresTheEventTwice, "The event with the sequence 2 is stored more than once (the events around a cancelled write)."),

		// One row for each member of an event that the round trip compares: a sink that alters or drops exactly that member fails with a message that names it.
		(ROUND_TRIP, Fault.AltersTheKind, "the kind of the stored event (the events written one after the other, event 1): expected SendConfig but was Open."),
		(ROUND_TRIP, Fault.AltersTheHost, "the host of the stored event (the events written one after the other, event 1): expected \"audit-host-1.example.net\" but was \"other-audit-host-1.example.net\"."),
		(ROUND_TRIP, Fault.AltersThePort, "the port of the stored event (the events written one after the other, event 1): expected 22 but was 2222."),
		(ROUND_TRIP, Fault.AltersTheDeviceType, "the device type of the stored event (the events written one after the other, event 1): expected \"linux\" but was \"other-linux\"."),
		(ROUND_TRIP, Fault.AltersTheIdentity, "the identity of the stored event (the events written one after the other, event 1): expected \"audit-device-1\" but was \"other-audit-device-1\"."),
		(ROUND_TRIP, Fault.LosesTheCredentialDomain, "the credential domain of the stored event (the events written one after the other, event 1): expected \"audit-domain\" but was null."),
		(ROUND_TRIP, Fault.LosesTheTransportName, "the transport name of the stored event (the events written one after the other, event 1): expected \"ssh\" but was null."),
		(ROUND_TRIP, Fault.AltersTheCommandCount, "the command count of the stored event (the events written one after the other, event 1): expected 3 but was 0."),
		(ROUND_TRIP, Fault.AltersTheOutcome, "the outcome of the stored event (the events written one after the other, event 1): expected Succeeded but was Failed."),
		(ROUND_TRIP, Fault.AltersTheDuration, "the duration of the stored event (the events written one after the other, event 1): expected 251 but was 252."),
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
	public static TheoryData<string> Scenarios => [.. AuditSinkContractScenarios.All.Select(static scenario => scenario.Name)];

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
		await using BrokenHarness harness = new(Fault.None, new AuditSinkContractCapabilities());

		// Act
		Exception? failure = await Record.ExceptionAsync(() => AuditSinkContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that a sink that cancels a write that it is given with a cancelled token passes every scenario: the interface allows a cancellation, and this is the run that reaches the branch of the scenario for it.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(Scenarios))]
	public async Task Scenario_OnASinkThatCancelsACancelledWrite_Passes(string scenario)
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.CancelsOnACancelledToken, new AuditSinkContractCapabilities());

		// Act
		Exception? failure = await Record.ExceptionAsync(() => AuditSinkContractScenarios.Find(scenario).RunAsync(harness, Ct));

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
		await using BrokenHarness harness = new(fault, new AuditSinkContractCapabilities());

		// Act
		ContractViolationException failure = await Assert.ThrowsAsync<ContractViolationException>(() => AuditSinkContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.StartsWith(scenario + ": ", failure.Message, StringComparison.Ordinal);
		Assert.Contains(expected, failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the sink that drops overlapping writes holds its first write until the second one arrives and holds no write after that pair: the pair is brought together by a handshake and not by a timer, so the
	/// verdict of the concurrent scenario does not depend on the clock or on the order in which the producers start.
	/// </summary>
	/// <returns>A task that completes when the writes have completed.</returns>
	[Fact]
	public async Task OverlappingSink_AfterTheFirstPair_HoldsNoWrite()
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.DropsOverlappingWrites, new AuditSinkContractCapabilities());

		// Act
		ValueTask first = harness.Sink.WriteAsync(Event(1), Ct);
		bool firstWaitsForItsPartner = !first.IsCompleted;
		ValueTask second = harness.Sink.WriteAsync(Event(2), Ct);
		await second;
		await first;
		ValueTask third = harness.Sink.WriteAsync(Event(3), Ct);
		bool thirdCompletesAtOnce = third.IsCompletedSuccessfully;
		await third;
		IReadOnlyList<AuditEvent> stored = await harness.ReadStoredAsync(Ct);

		// Assert
		Assert.True(firstWaitsForItsPartner);
		Assert.True(thirdCompletesAtOnce);
		Assert.Equal([3L], stored.Select(static auditEvent => auditEvent.Sequence));
	}

	/// <summary>
	/// Verifies that every scenario has at least one failing example.
	/// </summary>
	[Fact]
	public void Failures_CoverEveryScenario()
	{
		// Arrange
		string[] covered = [.. _failures.Select(static row => row.Scenario).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
		string[] scenarios = [.. AuditSinkContractScenarios.All.Select(static scenario => scenario.Name).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(scenarios, covered);
	}

	/// <summary>
	/// Verifies the scenarios of the suite by a fixed list, so that a scenario cannot be dropped from the list without a test failing, and that every name is unique and every clause is a sentence.
	/// </summary>
	[Fact]
	public void Scenarios_AreTheThreeOfTheContract_WithUniqueNamesAndAClause()
	{
		// Assert
		Assert.Equal([ROUND_TRIP, CONCURRENT, CANCELLED], AuditSinkContractScenarios.All.Select(static scenario => scenario.Name));
		Assert.All(AuditSinkContractScenarios.All, static scenario => Assert.True(scenario.Clause.Length > 20, "A scenario must state its clause in a sentence."));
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
	public async Task OrderChecks_OnAStoreThatReversesTheOrder_AreJudgedByTheCapability(bool keepsOrder, bool passes)
	{
		// Arrange
		AuditSinkContractCapabilities capabilities = new() { KeepsOrder = keepsOrder };
		await using BrokenHarness first = new(Fault.ReversesTheOrder, capabilities);
		await using BrokenHarness second = new(Fault.ReversesTheOrder, capabilities);

		// Act
		Exception? roundTrip = await Record.ExceptionAsync(() => AuditSinkContractScenarios.Find(ROUND_TRIP).RunAsync(first, Ct));
		Exception? concurrent = await Record.ExceptionAsync(() => AuditSinkContractScenarios.Find(CONCURRENT).RunAsync(second, Ct));

		// Assert
		Assert.Equal(passes, roundTrip is null);
		Assert.Equal(passes, concurrent is null);
	}

	/// <summary>
	/// Verifies that a sink that may drop an event passes the counting checks when the harness says it is bounded, and fails them when it does not.
	/// </summary>
	/// <param name="bounded">What the harness states.</param>
	/// <returns>A task that completes when the scenarios have run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task CountingChecks_OnASinkThatDropsEvents_AreJudgedByTheCapability(bool bounded)
	{
		// Arrange
		AuditSinkContractCapabilities capabilities = new() { IsBounded = bounded };
		await using BrokenHarness first = new(Fault.DropsEveryOtherEvent, capabilities);
		await using BrokenHarness second = new(Fault.DropsEveryOtherEvent, capabilities);

		// Act
		Exception? roundTrip = await Record.ExceptionAsync(() => AuditSinkContractScenarios.Find(ROUND_TRIP).RunAsync(first, Ct));
		Exception? cancelled = await Record.ExceptionAsync(() => AuditSinkContractScenarios.Find(CANCELLED).RunAsync(second, Ct));

		// Assert
		Assert.Equal(bounded, roundTrip is null);
		Assert.Equal(bounded, cancelled is null);
	}

	/// <summary>
	/// Verifies that a bounded sink is never allowed to hold an event that was not written, nor one twice.
	/// </summary>
	/// <param name="faultName">The name of the fault.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[InlineData(nameof(Fault.StoresAnEventTwice))]
	[InlineData(nameof(Fault.StoresAnEventThatWasNotWritten))]
	public async Task RoundTrip_OnABoundedSink_StillRefusesAnEventThatWasNotWrittenOrIsStoredTwice(string faultName)
	{
		// Arrange
		await using BrokenHarness harness = new(Enum.Parse<Fault>(faultName), new AuditSinkContractCapabilities { IsBounded = true });

		// Act
		Exception? failure = await Record.ExceptionAsync(() => AuditSinkContractScenarios.Find(ROUND_TRIP).RunAsync(harness, Ct));

		// Assert
		Assert.IsType<ContractViolationException>(failure);
	}

	/// <summary>
	/// Verifies that an unknown or blank scenario name is refused.
	/// </summary>
	[Fact]
	public void Find_WithAnUnknownOrBlankName_Throws()
	{
		// Act and Assert
		Assert.Throws<ArgumentException>(static () => AuditSinkContractScenarios.Find("No_Such_Scenario"));
		Assert.Throws<ArgumentException>(static () => AuditSinkContractScenarios.Find(" "));
		Assert.Throws<ArgumentNullException>(static () => AuditSinkContractScenarios.Find(null!));
	}

	private static AuditEvent Event(long sequence) => new()
	{
		Timestamp = new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero),
		Kind = DeviceOperationKind.SendCommand,
		Host = "host.example.net",
		Port = 22,
		DeviceType = "linux",
		Identity = "device",
		Outcome = AuditOutcome.Succeeded,
		Duration = TimeSpan.FromMilliseconds(5),
		Sequence = sequence,
	};

	private sealed class BrokenHarness(Fault fault, AuditSinkContractCapabilities capabilities) : IAuditSinkContractHarness
	{
		private readonly Lock _gate = new();

		private readonly List<AuditEvent> _stored = [];

		private BrokenSink? _sink;

		public AuditSinkContractCapabilities Capabilities { get; } = capabilities;

		public IAuditSink Sink
		{
			get
			{
				lock (_gate)
				{
					return _sink ??= new BrokenSink(this, fault);
				}
			}
		}

		public ValueTask<IReadOnlyList<AuditEvent>> ReadStoredAsync(CancellationToken cancellationToken)
		{
			lock (_gate)
			{
				return ValueTask.FromResult<IReadOnlyList<AuditEvent>>([.. _stored]);
			}
		}

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;

		public void Store(AuditEvent auditEvent, bool atTheFront = false)
		{
			lock (_gate)
			{
				if (atTheFront)
				{
					_stored.Insert(0, auditEvent);
				}
				else
				{
					_stored.Add(auditEvent);
				}
			}
		}
	}

	private sealed class BrokenSink(BrokenHarness harness, Fault fault) : IAuditSink
	{
		private readonly TaskCompletionSource _firstPair = new(TaskCreationOptions.RunContinuationsAsynchronously);

		private int _count;

		private int _dropNext;

		public async ValueTask WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(auditEvent);

			if (cancellationToken.IsCancellationRequested)
			{
				switch (fault)
				{
					case Fault.ThrowsOnACancelledToken:
						throw new InvalidOperationException("cancelled");
					case Fault.CancelsOnACancelledToken:
						throw new OperationCanceledException(cancellationToken);
					case Fault.SwallowsACancelledWrite:
						return;
					case Fault.CancelsButDropsTheNextEvent:
						_dropNext = 1;
						throw new OperationCanceledException(cancellationToken);
					case Fault.CancelsButStoresTheEventTwice:
						harness.Store(auditEvent);
						harness.Store(auditEvent);
						throw new OperationCanceledException(cancellationToken);
					default:
						break;
				}
			}

			if (Interlocked.Exchange(ref _dropNext, 0) == 1)
			{
				return;
			}

			int number = Interlocked.Increment(ref _count);
			if (fault == Fault.DropsEveryOtherEvent && number % 2 == 0)
			{
				return;
			}

			if (fault == Fault.DropsOverlappingWrites && number <= 2)
			{
				// The first two writes are the pair: the first waits until the second arrives, so two writes are in flight together whatever the clock, the order in which the producers start or the number of free pool threads
				// (a waiting write gives its thread back); the store loses both. No other write waits, so no write after the pair is left waiting for a partner that does not come.
				if (number == 1)
				{
					await _firstPair.Task.WaitAsync(cancellationToken);
				}
				else
				{
					_firstPair.SetResult();
				}

				return;
			}

			AuditEvent kept = fault switch
			{
				Fault.LosesTheReasonCode => auditEvent with { ReasonCode = null },
				Fault.LosesTheFailureKind => auditEvent with { FailureKind = null },
				Fault.LosesTheActor => auditEvent with { Actor = null },
				Fault.LosesTheDryRunFlag => auditEvent with { IsDryRun = false },
				Fault.LosesTheProtocol => auditEvent with { Protocol = null },
				Fault.LosesTheOperationName => auditEvent with { OperationName = null },
				Fault.LosesTheAccess => auditEvent with { Access = null },
				Fault.TruncatesTheTimeToTheSecond => auditEvent with { Timestamp = auditEvent.Timestamp.AddTicks(-(auditEvent.Timestamp.Ticks % TimeSpan.TicksPerSecond)) },
				Fault.AltersTheKind => auditEvent with { Kind = DeviceOperationKind.Open },
				Fault.AltersTheHost => auditEvent with { Host = "other-" + auditEvent.Host },
				Fault.AltersThePort => auditEvent with { Port = 2222 },
				Fault.AltersTheDeviceType => auditEvent with { DeviceType = "other-" + auditEvent.DeviceType },
				Fault.AltersTheIdentity => auditEvent with { Identity = "other-" + auditEvent.Identity },
				Fault.LosesTheCredentialDomain => auditEvent with { CredentialDomain = null },
				Fault.LosesTheTransportName => auditEvent with { TransportName = null },
				Fault.AltersTheCommandCount => auditEvent with { CommandCount = 0 },
				Fault.AltersTheOutcome => auditEvent with { Outcome = auditEvent.Outcome == AuditOutcome.Succeeded ? AuditOutcome.Failed : AuditOutcome.Succeeded },
				Fault.AltersTheDuration => auditEvent with { Duration = auditEvent.Duration + TimeSpan.FromMilliseconds(1) },
				_ => auditEvent,
			};

			harness.Store(kept, atTheFront: fault == Fault.ReversesTheOrder);
			if (fault == Fault.StoresAnEventTwice && number == 2)
			{
				harness.Store(kept);
			}

			if (fault == Fault.StoresAnEventThatWasNotWritten && number == 1)
			{
				harness.Store(auditEvent with { Sequence = 9999 });
			}
		}
	}
}
