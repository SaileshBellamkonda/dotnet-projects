// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Ssh.Testing.Contracts.SshContractViolationException;

namespace GoldBull.Ssh.Testing.Contracts;

/// <summary>The scenarios every <see cref="ISshAuditSink"/> passes.</summary>
/// <remarks>
/// <para>
/// An event is found in the records by its target, which is plain text made for it.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshAuditSinkContractScenarios
{
	private const string USER = "contract-user";

	private const int PRODUCERS = 8;

	private const int EVENTS_PER_PRODUCER = 25;

	/// <summary>Gets the scenarios.</summary>
	/// <value>Writes in order, writes at once, text of a peer and a cancelled write.</value>
	public static IReadOnlyList<SshContractScenario<ISshAuditSinkContractHarness>> All { get; } =
	[
		new("Events_OneAfterTheOther_AreStoredOnceInOrder", "Every event, of every outcome, with and without a chain link, is stored once, in the order it was written.", InOrder),
		new("Events_WrittenAtOnce_AreAllStoredOnce", "A sink takes writes from several threads at once and loses and repeats none.", AtOnce),
		new("PeerText_WithLineBreaks_StaysInOneRecord", "Text of a peer, control characters included, does not end a record or start one.", PeerText),
		new("CancelledWrite_CancelsOrStores", "A write with a cancelled token is cancelled or stores the event, and fails in no other way.", Cancelled),
	];

	private static async Task InOrder(ISshAuditSinkContractHarness harness, CancellationToken cancellationToken)
	{
		SshAuditOutcome[] outcomes = Enum.GetValues<SshAuditOutcome>();
		SshAuditChainLink link = new() { PreviousDigest = ReadOnlyMemory<byte>.Empty, Digest = new byte[32] };
		List<string> targets = [];

		for (int i = 0; i < outcomes.Length * 2; i++)
		{
			targets.Add(Target(i));
			await harness.Sink.WriteAsync(Event(i, outcomes[i % outcomes.Length]), i % 2 == 0 ? null : link, cancellationToken).ConfigureAwait(false);
		}

		IReadOnlyList<string> records = await harness.ReadStoredAsync(cancellationToken).ConfigureAwait(false);
		int previous = -1;

		foreach (string target in targets)
		{
			int at = Single(records, target);
			Require(at > previous, "The records are not in the order of the writes.");
			Require(records[at].Contains(USER, StringComparison.Ordinal), "A record does not hold the user name.");
			previous = at;
		}
	}

	private static async Task AtOnce(ISshAuditSinkContractHarness harness, CancellationToken cancellationToken)
	{
		await Task.WhenAll(Enumerable.Range(0, PRODUCERS).Select(producer => Task.Run(
			async () =>
			{
				for (int i = 0; i < EVENTS_PER_PRODUCER; i++)
				{
					await harness.Sink.WriteAsync(Event((producer * EVENTS_PER_PRODUCER) + i, SshAuditOutcome.Success), chain: null, cancellationToken).ConfigureAwait(false);
				}
			},
			cancellationToken))).ConfigureAwait(false);

		IReadOnlyList<string> records = await harness.ReadStoredAsync(cancellationToken).ConfigureAwait(false);

		for (int i = 0; i < PRODUCERS * EVENTS_PER_PRODUCER; i++)
		{
			_ = Single(records, Target(i));
		}
	}

	private static async Task PeerText(ISshAuditSinkContractHarness harness, CancellationToken cancellationToken)
	{
		string target = $"{Target(1)}\r\n\u001b]\"\\ {Target(2)}";

		await harness.Sink.WriteAsync(Event(1, SshAuditOutcome.Denied) with { Target = target }, chain: null, cancellationToken).ConfigureAwait(false);
		IReadOnlyList<string> records = await harness.ReadStoredAsync(cancellationToken).ConfigureAwait(false);

		Require(Single(records, Target(1)) == Single(records, Target(2)), "A line break in a value splits the record.");
	}

	private static async Task Cancelled(ISshAuditSinkContractHarness harness, CancellationToken cancellationToken)
	{
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync().ConfigureAwait(false);
		bool refused = false;

		try
		{
			await harness.Sink.WriteAsync(Event(1, SshAuditOutcome.Success), chain: null, cancelled.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			refused = true;
		}
#pragma warning disable CA1031 // Any other failure of the sink under test breaks the rule.
		catch (Exception exception)
#pragma warning restore CA1031
		{
			throw new SshContractViolationException($"A cancelled write fails with {exception.GetType().Name}.", exception);
		}

		IReadOnlyList<string> records = await harness.ReadStoredAsync(cancellationToken).ConfigureAwait(false);
		int stored = records.Count(static record => record.Contains(Target(1), StringComparison.Ordinal));

		Require(refused ? stored <= 1 : stored == 1, $"The event of a cancelled write is stored {stored} times.");
	}

	// The end keeps one marker from being part of another.
	private static string Target(int number) => $"contract-target-{number}-end";

	private static SshAuditEvent Event(int number, SshAuditOutcome outcome) => new()
	{
		Type = SshAuditEventTypes.POLICY_DECISION,
		Sequence = number + 1,
		Time = new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero),
		Outcome = outcome,
		UserName = USER,
		Target = Target(number),
	};

	// The index of the one record that holds a marker.
	private static int Single(IReadOnlyList<string> records, string marker)
	{
		int[] found = [.. Enumerable.Range(0, records.Count).Where(i => records[i].Contains(marker, StringComparison.Ordinal))];
		Require(found.Length == 1, $"The event of '{marker}' is stored {found.Length} times.");

		return found[0];
	}
}
