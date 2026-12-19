// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

#pragma warning disable GBNP0003 // the typed members of the experimental transcript

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// The scenarios every <see cref="ISessionTranscriptSink"/> must pass, free of any test framework.
/// </summary>
/// <remarks>
/// <para>
/// They check the sink side of the transcript seam as <see cref="ISessionTranscriptSink"/> and <see cref="ISessionTranscript"/> document it: a transcript keeps what it is given, in order and exactly once; entries that arrive
/// from several threads are serialized; an entry without text is an entry; appending to or disposing a transcript that was disposed does nothing; a failure of the store never leaves the sink as an exception; and a cancelled
/// token either cancels the call or lets it complete, never anything else. The session side (a sink that fails or is too slow ends the session once, and the time bound) belongs to the recorder of the session.
/// </para>
/// <para>
/// A scenario that finds a clause broken throws <see cref="ContractViolationException"/>; so does a scenario that gets an exception from the sink that the contract does not allow, so the message always starts with the
/// name of the scenario. The set uses no reflection and no test framework; an adapter of the test framework in use runs each scenario as a test of the same name.
/// </para>
/// </remarks>
public static class SessionTranscriptSinkContractScenarios
{
	private const int PRODUCERS = 8;

	private const int ENTRIES_PER_PRODUCER = 20;

	private static readonly TimeSpan _bound = TimeSpan.FromSeconds(30);

	/// <summary>Lists the scenarios of the transcript sink contract.</summary>
	/// <value>The scenarios, in the order of the contract: round trip, sessions apart, use after disposal, concurrency, entries without text, failure of the store, cancellation.</value>
	public static IReadOnlyList<ContractScenario<ISessionTranscriptSinkContractHarness>> All { get; } =
	[
		new("Transcript_RoundTrip_StoresEveryEntryInOrder", "A transcript opened, appended to and disposed keeps every entry once, with its direction, text and offset, in the order it was appended.", RoundTripAsync),
		new("OpenAsync_ForTwoSessions_StoresEachOnItsOwn", "A sink opens one transcript per session: the entries of two sessions that are open at the same time are kept apart.", TwoSessionsAsync),
		new("Transcript_UsedAfterDispose_DoesNothing", "Appending to a transcript that was disposed does nothing, and disposing it again is harmless.", UseAfterDisposeAsync),
		new("AppendAsync_Concurrently_StoresEveryEntryIntact", "Entries may be appended from several threads: the transcript serializes them, so each entry is kept once and whole, and the entries of one thread stay in order.", ConcurrentAsync),
		new("AppendAsync_WithoutText_IsStoredWithItsDirection", "An entry with a missing or empty text is accepted and kept with its direction; it is not an error.", WithoutTextAsync),
		new("Store_WhenItFails_NeverThrowsOutOfTheSink", "A failure of the store does not leave the sink as an exception: opening, appending and disposing a transcript over a store that fails complete without throwing.", StoreFailureAsync),
		new("OpenAsync_WithACancelledToken_CancelsOrOpens", "OpenAsync with a token that is already cancelled throws OperationCanceledException or opens a transcript that can be disposed; it never fails otherwise.", CancelledOpenAsync),
		new("AppendAsync_WithACancelledToken_CancelsOrStores", "AppendAsync with a token that is already cancelled throws OperationCanceledException or stores the entry; it never fails otherwise, and the entries around it are kept intact.", CancelledAppendAsync),
		new("AppendAsync_OfATypedMessage_KeepsCorrelationAndOperation", "In a session of typed messages an entry keeps its correlation and its operation name, and the entries of a command-line session have neither.", TypedMessagesAsync),
	];

	/// <summary>Finds a scenario by its name.</summary>
	/// <param name="name">The name of the scenario.</param>
	/// <returns>The scenario.</returns>
	/// <exception cref="ArgumentException">There is no scenario of that name.</exception>
	public static ContractScenario<ISessionTranscriptSinkContractHarness> Find(string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		foreach (ContractScenario<ISessionTranscriptSinkContractHarness> scenario in All)
		{
			if (string.Equals(scenario.Name, name, StringComparison.Ordinal))
			{
				return scenario;
			}
		}

		throw new ArgumentException($"There is no transcript sink contract scenario named '{name}'.", nameof(name));
	}

	private static TranscriptSessionInfo NewSession() => new() { SessionId = Guid.CreateVersion7(), DeviceType = "linux" };

	private static TranscriptEntry EntryOf(int offsetMilliseconds, TranscriptDirection direction, string? text) => new(TimeSpan.FromMilliseconds(offsetMilliseconds), direction, text);

	private static async Task<ISessionTranscript> OpenAsync(ISessionTranscriptSink sink, TranscriptSessionInfo session, CancellationToken cancellationToken)
	{
		try
		{
			return ContractCheck.NotNull(await sink.OpenAsync(session, cancellationToken).ConfigureAwait(false), "the transcript that OpenAsync returned");
		}
		catch (Exception ex) when (ex is not (ContractViolationException or ContractNotApplicableException or OperationCanceledException))
		{
			throw ContractCheck.Fail($"OpenAsync threw {ex.GetType().Name} for a store that works.");
		}
	}

	private static async Task AppendAllAsync(ISessionTranscript transcript, IEnumerable<TranscriptEntry> entries, CancellationToken cancellationToken)
	{
		foreach (TranscriptEntry entry in entries)
		{
			await ContractCheck.DoesNotThrowAsync(async () => await transcript.AppendAsync(entry, cancellationToken).ConfigureAwait(false), $"AppendAsync of a {entry.Direction} entry").ConfigureAwait(false);
		}
	}

	private static async Task DisposeAsync(ISessionTranscript transcript)
	{
		await ContractCheck.DoesNotThrowAsync(async () => await transcript.DisposeAsync().ConfigureAwait(false), "DisposeAsync of the transcript").ConfigureAwait(false);
	}

	private static string KeyOf(TranscriptEntry entry) =>
		string.Create(CultureInfo.InvariantCulture, $"{entry.Direction}|{Math.Round(entry.Offset.TotalMilliseconds)}|{entry.Text ?? string.Empty}|{entry.Correlation}|{entry.Operation}");

	/// <summary>Judges what the store holds against what was appended.</summary>
	/// <param name="capabilities">The behaviours the harness states.</param>
	/// <param name="appended">The entries that were appended and accepted, in order.</param>
	/// <param name="stored">The entries the store holds.</param>
	/// <param name="subject">What was stored.</param>
	private static void AssertStored(SessionTranscriptSinkContractCapabilities capabilities, IReadOnlyList<TranscriptEntry> appended, IReadOnlyList<TranscriptEntry> stored, string subject)
	{
		string[] expected = [.. appended.Select(KeyOf)];
		string[] actual = [.. stored.Select(KeyOf)];

		if (!capabilities.IsBounded)
		{
			ContractCheck.Equal(expected.Length, actual.Length, $"the number of entries stored for {subject}");
		}
		else
		{
			ContractCheck.True(actual.Length <= expected.Length, $"The store holds {actual.Length} entries for {subject}, more than the {expected.Length} that were appended.");
		}

		if (capabilities.KeepsOrder)
		{
			for (int index = 0; index < actual.Length; index++)
			{
				ContractCheck.EqualText(expected[index], actual[index], $"entry {index} stored for {subject}");
			}

			return;
		}

		Dictionary<string, int> remaining = [];
		foreach (string key in expected)
		{
			remaining[key] = remaining.GetValueOrDefault(key) + 1;
		}

		foreach (string key in actual)
		{
			int count = remaining.GetValueOrDefault(key);
			ContractCheck.True(count > 0, $"The store holds an entry that was not appended, or holds one more than once, for {subject}: {ContractCheck.Describe(key)}.");
			remaining[key] = count - 1;
		}
	}

	private static async Task RoundTripAsync(ISessionTranscriptSinkContractHarness harness, CancellationToken cancellationToken)
	{
		TranscriptSessionInfo session = NewSession();
		TranscriptEntry[] entries =
		[
			EntryOf(0, TranscriptDirection.Read, "login: "),
			EntryOf(12, TranscriptDirection.Write, "show version\n"),
			EntryOf(250, TranscriptDirection.Read, "Cisco IOS café \"quoted\" \\ back\r\nrouter#"),
			EntryOf(251, TranscriptDirection.Error, "ReadTimeout (Read)"),
			EntryOf(900, TranscriptDirection.Close, null),
		];

		ISessionTranscript transcript = await OpenAsync(harness.Sink, session, cancellationToken).ConfigureAwait(false);
		await AppendAllAsync(transcript, entries, cancellationToken).ConfigureAwait(false);
		await DisposeAsync(transcript).ConfigureAwait(false);

		IReadOnlyList<TranscriptEntry> stored = await harness.ReadStoredAsync(session, cancellationToken).ConfigureAwait(false);
		AssertStored(harness.Capabilities, entries, stored, "the round trip");
	}

	private static async Task TwoSessionsAsync(ISessionTranscriptSinkContractHarness harness, CancellationToken cancellationToken)
	{
		TranscriptSessionInfo firstSession = NewSession();
		TranscriptSessionInfo secondSession = NewSession();
		TranscriptEntry[] first = [EntryOf(1, TranscriptDirection.Read, "first-a"), EntryOf(3, TranscriptDirection.Read, "first-b")];
		TranscriptEntry[] second = [EntryOf(2, TranscriptDirection.Write, "second-a"), EntryOf(4, TranscriptDirection.Close, null)];

		ISessionTranscript firstTranscript = await OpenAsync(harness.Sink, firstSession, cancellationToken).ConfigureAwait(false);
		ISessionTranscript secondTranscript = await OpenAsync(harness.Sink, secondSession, cancellationToken).ConfigureAwait(false);
		await AppendAllAsync(firstTranscript, first.Take(1), cancellationToken).ConfigureAwait(false);
		await AppendAllAsync(secondTranscript, second.Take(1), cancellationToken).ConfigureAwait(false);
		await AppendAllAsync(firstTranscript, first.Skip(1), cancellationToken).ConfigureAwait(false);
		await AppendAllAsync(secondTranscript, second.Skip(1), cancellationToken).ConfigureAwait(false);
		await DisposeAsync(firstTranscript).ConfigureAwait(false);
		await DisposeAsync(secondTranscript).ConfigureAwait(false);

		AssertStored(harness.Capabilities, first, await harness.ReadStoredAsync(firstSession, cancellationToken).ConfigureAwait(false), "the first session");
		AssertStored(harness.Capabilities, second, await harness.ReadStoredAsync(secondSession, cancellationToken).ConfigureAwait(false), "the second session");
	}

	private static async Task TypedMessagesAsync(ISessionTranscriptSinkContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Capabilities.SupportsTypedMessages, "The sink records command-line sessions only.");

		TranscriptSessionInfo session = new() { SessionId = Guid.CreateVersion7(), DeviceType = "linux", Kind = TranscriptKind.Rpc };
		TranscriptEntry[] entries =
		[
			EntryOf(1, TranscriptDirection.Write, "<get/>") with { Correlation = "101", Operation = "config.get" },
			EntryOf(2, TranscriptDirection.Read, "<reply/>") with { Correlation = "101", Operation = "config.get" },
			EntryOf(3, TranscriptDirection.Read, "{}") with { Operation = "config.watch" },
			EntryOf(4, TranscriptDirection.Error, "ReadFailed") with { Correlation = "102" },
		];

		ISessionTranscript transcript = await OpenAsync(harness.Sink, session, cancellationToken).ConfigureAwait(false);
		await AppendAllAsync(transcript, entries, cancellationToken).ConfigureAwait(false);
		await DisposeAsync(transcript).ConfigureAwait(false);

		IReadOnlyList<TranscriptEntry> stored = await harness.ReadStoredAsync(session, cancellationToken).ConfigureAwait(false);
		AssertStored(harness.Capabilities, entries, stored, "a session of typed messages");
	}

	private static async Task UseAfterDisposeAsync(ISessionTranscriptSinkContractHarness harness, CancellationToken cancellationToken)
	{
		TranscriptSessionInfo session = NewSession();
		TranscriptEntry kept = EntryOf(5, TranscriptDirection.Read, "kept");

		ISessionTranscript transcript = await OpenAsync(harness.Sink, session, cancellationToken).ConfigureAwait(false);
		await AppendAllAsync(transcript, [kept], cancellationToken).ConfigureAwait(false);
		await DisposeAsync(transcript).ConfigureAwait(false);

		await ContractCheck.DoesNotThrowAsync(async () => await transcript.AppendAsync(EntryOf(6, TranscriptDirection.Read, "late"), cancellationToken).ConfigureAwait(false), "AppendAsync after DisposeAsync").ConfigureAwait(false);
		await ContractCheck.DoesNotThrowAsync(async () => await transcript.DisposeAsync().ConfigureAwait(false), "a second DisposeAsync").ConfigureAwait(false);

		IReadOnlyList<TranscriptEntry> stored = await harness.ReadStoredAsync(session, cancellationToken).ConfigureAwait(false);
		AssertStored(harness.Capabilities, [kept], stored, "an entry appended before the disposal and one after it");
	}

	private static async Task ConcurrentAsync(ISessionTranscriptSinkContractHarness harness, CancellationToken cancellationToken)
	{
		TranscriptSessionInfo session = NewSession();
		ISessionTranscript transcript = await OpenAsync(harness.Sink, session, cancellationToken).ConfigureAwait(false);

		Task[] producers =
		[
			.. Enumerable.Range(0, PRODUCERS).Select(producer => Task.Run(
				async () =>
				{
					for (int number = 0; number < ENTRIES_PER_PRODUCER; number++)
					{
						await transcript.AppendAsync(EntryOf(number, TranscriptDirection.Read, $"p{producer}-n{number}-{new string('x', 40 + number)}"), CancellationToken.None).ConfigureAwait(false);
					}
				},
				CancellationToken.None)),
		];

		try
		{
			await ContractCheck.CompletesWithinAsync(Task.WhenAll(producers), _bound, "concurrent appends from several threads", cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not (ContractViolationException or ContractNotApplicableException or OperationCanceledException))
		{
			throw ContractCheck.Fail($"A concurrent AppendAsync threw {ex.GetType().Name}.");
		}

		await DisposeAsync(transcript).ConfigureAwait(false);
		IReadOnlyList<TranscriptEntry> stored = await harness.ReadStoredAsync(session, cancellationToken).ConfigureAwait(false);

		if (!harness.Capabilities.IsBounded)
		{
			ContractCheck.Equal(PRODUCERS * ENTRIES_PER_PRODUCER, stored.Count, "the number of entries stored after the concurrent appends");
		}

		HashSet<string> seen = new(StringComparer.Ordinal);
		int[] last = new int[PRODUCERS];
		Array.Fill(last, -1);
		foreach (TranscriptEntry entry in stored)
		{
			string text = entry.Text ?? string.Empty;
			ContractCheck.True(TryParseEntry(text, out int producer, out int number), $"A stored entry is not one that was appended (it may be cut or interleaved with another): {ContractCheck.Describe(text)}.");
			ContractCheck.True(seen.Add($"{producer}-{number}"), $"The entry of producer {producer} with number {number} is stored more than once.");
			ContractCheck.EqualText($"p{producer}-n{number}-{new string('x', 40 + number)}", text, $"the text of the entry {producer}-{number}");
			if (harness.Capabilities.KeepsOrder)
			{
				ContractCheck.True(number > last[producer], $"The entries of producer {producer} are stored out of order: number {number} follows number {last[producer]}.");
				last[producer] = number;
			}
		}
	}

	private static bool TryParseEntry(string text, out int producer, out int number)
	{
		producer = -1;
		number = -1;
		if (!text.StartsWith('p'))
		{
			return false;
		}

		int separator = text.IndexOf("-n", StringComparison.Ordinal);
		int end = text.IndexOf('-', separator + 2);
		return separator > 1
			&& end > separator + 2
			&& int.TryParse(text.AsSpan(1, separator - 1), NumberStyles.None, CultureInfo.InvariantCulture, out producer)
			&& int.TryParse(text.AsSpan(separator + 2, end - separator - 2), NumberStyles.None, CultureInfo.InvariantCulture, out number)
			&& producer is >= 0 and < PRODUCERS
			&& number is >= 0 and < ENTRIES_PER_PRODUCER;
	}

	private static async Task WithoutTextAsync(ISessionTranscriptSinkContractHarness harness, CancellationToken cancellationToken)
	{
		TranscriptSessionInfo session = NewSession();
		TranscriptEntry[] entries =
		[
			EntryOf(1, TranscriptDirection.Read, string.Empty),
			EntryOf(2, TranscriptDirection.Close, null),
			EntryOf(3, TranscriptDirection.Read, "after the empty ones"),
		];

		ISessionTranscript transcript = await OpenAsync(harness.Sink, session, cancellationToken).ConfigureAwait(false);
		await AppendAllAsync(transcript, entries, cancellationToken).ConfigureAwait(false);
		await DisposeAsync(transcript).ConfigureAwait(false);

		IReadOnlyList<TranscriptEntry> stored = await harness.ReadStoredAsync(session, cancellationToken).ConfigureAwait(false);
		AssertStored(harness.Capabilities, entries, stored, "entries without text");
	}

	private static async Task StoreFailureAsync(ISessionTranscriptSinkContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Capabilities.CanFailStore, "The harness cannot make the store of the sink fail.");

		ISessionTranscriptSink sink = ContractCheck.NotNull(await harness.CreateSinkWithFailingStoreAsync(cancellationToken).ConfigureAwait(false), "the sink over a failing store");
		ISessionTranscript? transcript = null;
		await ContractCheck.DoesNotThrowAsync(async () => transcript = await sink.OpenAsync(NewSession(), cancellationToken).ConfigureAwait(false), "OpenAsync over a store that fails").ConfigureAwait(false);
		ISessionTranscript opened = ContractCheck.NotNull(transcript, "the transcript over a store that fails");

		await AppendAllAsync(opened, [EntryOf(1, TranscriptDirection.Read, "one"), EntryOf(2, TranscriptDirection.Read, "two"), EntryOf(3, TranscriptDirection.Close, null)], cancellationToken).ConfigureAwait(false);
		await DisposeAsync(opened).ConfigureAwait(false);
	}

	private static async Task CancelledOpenAsync(ISessionTranscriptSinkContractHarness harness, CancellationToken cancellationToken)
	{
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync().ConfigureAwait(false);

		ISessionTranscript? transcript = null;
		try
		{
			transcript = await harness.Sink.OpenAsync(NewSession(), cancelled.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			// Allowed: the sink observed the token.
		}
		catch (Exception ex) when (ex is not (ContractViolationException or ContractNotApplicableException))
		{
			throw ContractCheck.Fail($"OpenAsync with a cancelled token threw {ex.GetType().Name}, but it must cancel or open.");
		}

		if (transcript is not null)
		{
			await DisposeAsync(transcript).ConfigureAwait(false);
		}
	}

	private static async Task CancelledAppendAsync(ISessionTranscriptSinkContractHarness harness, CancellationToken cancellationToken)
	{
		TranscriptSessionInfo session = NewSession();
		TranscriptEntry before = EntryOf(1, TranscriptDirection.Read, "before");
		TranscriptEntry cancelledEntry = EntryOf(2, TranscriptDirection.Read, "cancelled");
		TranscriptEntry after = EntryOf(3, TranscriptDirection.Read, "after");
		ISessionTranscript transcript = await OpenAsync(harness.Sink, session, cancellationToken).ConfigureAwait(false);
		await AppendAllAsync(transcript, [before], cancellationToken).ConfigureAwait(false);

		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync().ConfigureAwait(false);
		bool accepted = true;
		try
		{
			await transcript.AppendAsync(cancelledEntry, cancelled.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			// Allowed: the sink observed the token.
			accepted = false;
		}
		catch (Exception ex) when (ex is not (ContractViolationException or ContractNotApplicableException))
		{
			throw ContractCheck.Fail($"AppendAsync with a cancelled token threw {ex.GetType().Name}, but it must cancel or store the entry.");
		}

		await AppendAllAsync(transcript, [after], cancellationToken).ConfigureAwait(false);
		await DisposeAsync(transcript).ConfigureAwait(false);

		IReadOnlyList<TranscriptEntry> stored = await harness.ReadStoredAsync(session, cancellationToken).ConfigureAwait(false);
		TranscriptEntry[] withIt = [before, cancelledEntry, after];
		if (accepted)
		{
			AssertStored(harness.Capabilities, withIt, stored, "the entries around an append with a cancelled token that completed");
			return;
		}

		// An append that threw OperationCanceledException may or may not have reached the store; either way the entries around it are intact and it appears at most once.
		try
		{
			AssertStored(harness.Capabilities, [before, after], stored, "the entries around a cancelled append");
		}
		catch (ContractViolationException)
		{
			AssertStored(harness.Capabilities, withIt, stored, "the entries around a cancelled append");
		}
	}
}
