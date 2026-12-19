// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// The scenarios every <see cref="IAuditSink"/> must pass, free of any test framework.
/// </summary>
/// <remarks>
/// <para>
/// They check the sink side of the audit seam as <see cref="IAuditSink"/> documents it: an event of every outcome is kept with all the members it was written with, in the order it was written, and exactly once; events that are written
/// from several threads at the same time are all kept, whole; and a token that is already cancelled either cancels the call or lets it complete, never anything else. A sink that may drop an event
/// (<see cref="AuditSinkContractCapabilities.IsBounded"/>) is held to the same checks, except that it may keep fewer events than it was given, never an event it was not given and never one twice.
/// </para>
/// <para>
/// A scenario that finds a clause broken throws <see cref="ContractViolationException"/>, so the message starts with the name of the scenario. The scenarios never read a clock: a scenario that needs calls in flight together brings
/// them together with a handshake. The set uses no reflection and no test framework.
/// </para>
/// </remarks>
public static class AuditSinkContractScenarios
{
	private const int PRODUCERS = 8;

	private const int EVENTS_PER_PRODUCER = 10;

	private static readonly DateTimeOffset _epoch = new(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);

	/// <summary>Lists the scenarios of the audit sink contract.</summary>
	/// <value>The scenarios, in the order of the contract: round trip, concurrency, cancellation.</value>
	public static IReadOnlyList<ContractScenario<IAuditSinkContractHarness>> All { get; } =
	[
		new("WriteAsync_OfEventsOfEveryOutcome_StoresEachWithAllItsMembers", "An event of every outcome (succeeded, failed, denied, started), with and without its optional members (among them the protocol, operation name and access of a typed operation), is kept once with every member it was written with, in the order the events were written.", RoundTripAsync),
		new("WriteAsync_Concurrently_StoresEveryEventOnce", "A sink is shared by every caller, so events that are written from several threads at the same time are all kept, once and whole, and the events of one thread stay in order.", ConcurrentAsync),
		new("WriteAsync_WithACancelledToken_CancelsOrStores", "WriteAsync with a token that is already cancelled throws OperationCanceledException or stores the event; it never fails otherwise, and the events around it are kept intact.", CancelledAsync),
	];

	/// <summary>Finds a scenario by its name.</summary>
	/// <param name="name">The name of the scenario.</param>
	/// <returns>The scenario.</returns>
	/// <exception cref="ArgumentException">There is no scenario of that name.</exception>
	public static ContractScenario<IAuditSinkContractHarness> Find(string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		foreach (ContractScenario<IAuditSinkContractHarness> scenario in All)
		{
			if (string.Equals(scenario.Name, name, StringComparison.Ordinal))
			{
				return scenario;
			}
		}

		throw new ArgumentException($"There is no audit sink contract scenario named '{name}'.", nameof(name));
	}

	private static async Task RoundTripAsync(IAuditSinkContractHarness harness, CancellationToken cancellationToken)
	{
		AuditEvent[] written =
		[
			EventOf(1, AuditOutcome.Succeeded) with { Kind = DeviceOperationKind.SendConfig, CredentialDomain = "audit-domain", TransportName = "ssh", CommandCount = 3, Actor = "audit-actor", Protocol = "echo", OperationName = "config.set", Access = DeviceOperationAccess.Write },
			EventOf(2, AuditOutcome.Failed) with { Kind = DeviceOperationKind.TransferFile, FailureKind = NetTillerFailureKind.ConfigRejected, CommandCount = 1, Protocol = "echo", OperationName = "device.restart", Access = DeviceOperationAccess.Control },
			EventOf(3, AuditOutcome.Denied) with { Kind = DeviceOperationKind.Execute, ReasonCode = "policy.denied", IsDryRun = true, Actor = "audit-actor", Protocol = "echo", OperationName = "config.get", Access = DeviceOperationAccess.Read },
			EventOf(4, AuditOutcome.Started),
		];

		foreach (AuditEvent auditEvent in written)
		{
			await harness.Sink.WriteAsync(auditEvent, cancellationToken).ConfigureAwait(false);
		}

		AssertStored(harness.Capabilities, written, await harness.ReadStoredAsync(cancellationToken).ConfigureAwait(false), "the events written one after the other");
	}

	private static async Task ConcurrentAsync(IAuditSinkContractHarness harness, CancellationToken cancellationToken)
	{
		List<AuditEvent> written = [];
		List<Func<Task>> producers = [];
		for (int producer = 0; producer < PRODUCERS; producer++)
		{
			AuditEvent[] mine = [.. Enumerable.Range(0, EVENTS_PER_PRODUCER).Select(number => EventOf((producer * EVENTS_PER_PRODUCER) + number + 1, AuditOutcome.Succeeded))];
			written.AddRange(mine);
			producers.Add(async () =>
			{
				foreach (AuditEvent auditEvent in mine)
				{
					await harness.Sink.WriteAsync(auditEvent, CancellationToken.None).ConfigureAwait(false);
				}
			});
		}

		await SeamContractSupport.RunTogetherAsync(producers, "concurrent writes from several threads", cancellationToken).ConfigureAwait(false);

		IReadOnlyList<AuditEvent> stored = await harness.ReadStoredAsync(cancellationToken).ConfigureAwait(false);
		AssertStored(harness.Capabilities, written, stored, "the events written from several threads", orderPerProducer: true);
	}

	private static async Task CancelledAsync(IAuditSinkContractHarness harness, CancellationToken cancellationToken)
	{
		AuditEvent before = EventOf(1, AuditOutcome.Succeeded);
		AuditEvent cancelledEvent = EventOf(2, AuditOutcome.Failed);
		AuditEvent after = EventOf(3, AuditOutcome.Succeeded);
		await harness.Sink.WriteAsync(before, cancellationToken).ConfigureAwait(false);

		(bool accepted, _) = await SeamContractSupport.CancelsOrCompletesAsync(
			async token =>
			{
				await harness.Sink.WriteAsync(cancelledEvent, token).ConfigureAwait(false);
				return true;
			},
			"WriteAsync").ConfigureAwait(false);

		await harness.Sink.WriteAsync(after, cancellationToken).ConfigureAwait(false);
		IReadOnlyList<AuditEvent> stored = await harness.ReadStoredAsync(cancellationToken).ConfigureAwait(false);
		if (accepted)
		{
			AssertStored(harness.Capabilities, [before, cancelledEvent, after], stored, "the events around a write with a cancelled token that completed");
			return;
		}

		// A write that was cancelled may or may not have reached the store; either way the events around it are intact and it appears at most once.
		try
		{
			AssertStored(harness.Capabilities, [before, after], stored, "the events around a cancelled write");
		}
		catch (ContractViolationException)
		{
			AssertStored(harness.Capabilities, [before, cancelledEvent, after], stored, "the events around a cancelled write");
		}
	}

	// The event of a number: every required member has a value that no other number shares, so a store that mixes two events up is seen.
	private static AuditEvent EventOf(int sequence, AuditOutcome outcome) => new()
	{
		Timestamp = _epoch.AddMilliseconds(sequence * 10),
		Kind = DeviceOperationKind.SendCommand,
		Host = $"audit-host-{sequence}.example.net",
		Port = 22,
		DeviceType = "linux",
		Identity = $"audit-device-{sequence}",
		Sequence = sequence,
		Outcome = outcome,
		Duration = TimeSpan.FromMilliseconds(250 + sequence),
	};

	private static void AssertStored(AuditSinkContractCapabilities capabilities, IReadOnlyList<AuditEvent> written, IReadOnlyList<AuditEvent> stored, string subject, bool orderPerProducer = false)
	{
		HashSet<long> seen = [];
		long last = long.MinValue;
		foreach (AuditEvent auditEvent in stored)
		{
			AuditEvent? expected = written.FirstOrDefault(candidate => candidate.Sequence == auditEvent.Sequence);
			ContractCheck.True(expected is not null, $"A stored event is not one that was written ({subject}): its sequence {auditEvent.Sequence} was never written.");
			ContractCheck.True(seen.Add(auditEvent.Sequence), $"The event with the sequence {auditEvent.Sequence} is stored more than once ({subject}).");
			AssertSame(expected!, auditEvent, subject);
			if (capabilities.KeepsOrder)
			{
				bool inOrder = orderPerProducer ? InOrderOfItsProducer(stored, auditEvent) : auditEvent.Sequence > last;
				ContractCheck.True(inOrder, $"The events are stored out of order ({subject}): the event with the sequence {auditEvent.Sequence} follows the event with the sequence {last}.");
				last = auditEvent.Sequence;
			}
		}

		if (!capabilities.IsBounded)
		{
			ContractCheck.Equal(written.Count, stored.Count, $"the number of events stored for {subject}");
		}
	}

	// The events of one producer have consecutive sequences, so the events of one producer are in order when, for every stored event, the stored events of the same producer that precede it have lower sequences.
	private static bool InOrderOfItsProducer(IReadOnlyList<AuditEvent> stored, AuditEvent auditEvent)
	{
		int producer = (int)((auditEvent.Sequence - 1) / EVENTS_PER_PRODUCER);
		int at = -1;
		for (int index = 0; index < stored.Count; index++)
		{
			if (stored[index].Sequence == auditEvent.Sequence)
			{
				at = index;
			}
		}

		for (int index = 0; index < at; index++)
		{
			if ((int)((stored[index].Sequence - 1) / EVENTS_PER_PRODUCER) == producer && stored[index].Sequence > auditEvent.Sequence)
			{
				return false;
			}
		}

		return true;
	}

	private static void AssertSame(AuditEvent expected, AuditEvent actual, string subject)
	{
		string at = $"{subject}, event {expected.Sequence}";
		ContractCheck.Equal(expected.Timestamp.ToUnixTimeMilliseconds(), actual.Timestamp.ToUnixTimeMilliseconds(), $"the time of the stored event ({at})");
		ContractCheck.Equal(expected.Kind, actual.Kind, $"the kind of the stored event ({at})");
		ContractCheck.Equal(expected.Host, actual.Host, $"the host of the stored event ({at})");
		ContractCheck.Equal(expected.Port, actual.Port, $"the port of the stored event ({at})");
		ContractCheck.Equal(expected.DeviceType, actual.DeviceType, $"the device type of the stored event ({at})");
		ContractCheck.Equal(expected.Identity, actual.Identity, $"the identity of the stored event ({at})");
		ContractCheck.Equal(expected.CredentialDomain, actual.CredentialDomain, $"the credential domain of the stored event ({at})");
		ContractCheck.Equal(expected.TransportName, actual.TransportName, $"the transport name of the stored event ({at})");
		ContractCheck.Equal(expected.CommandCount, actual.CommandCount, $"the command count of the stored event ({at})");
		ContractCheck.Equal(expected.Protocol, actual.Protocol, $"the protocol of the stored event ({at})");
		ContractCheck.Equal(expected.OperationName, actual.OperationName, $"the operation name of the stored event ({at})");
		ContractCheck.Equal(expected.Access, actual.Access, $"the access of the stored event ({at})");
		ContractCheck.Equal(expected.IsDryRun, actual.IsDryRun, $"the dry-run flag of the stored event ({at})");
		ContractCheck.Equal(expected.Outcome, actual.Outcome, $"the outcome of the stored event ({at})");
		ContractCheck.Equal(expected.FailureKind, actual.FailureKind, $"the failure kind of the stored event ({at})");
		ContractCheck.Equal(expected.Actor, actual.Actor, $"the actor of the stored event ({at})");
		ContractCheck.Equal(expected.ReasonCode, actual.ReasonCode, $"the reason code of the stored event ({at})");
		ContractCheck.Equal(expected.Duration.TotalMilliseconds, actual.Duration.TotalMilliseconds, $"the duration of the stored event ({at})");
	}
}
