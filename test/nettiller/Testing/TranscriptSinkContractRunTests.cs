// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Runs the transcript sink scenarios of the package against a sink that is written in this project, so that the package itself shows that the scenarios pass for a sink that keeps the contract and fail, with the
/// clause named, for a sink that breaks it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TranscriptSinkContractRunTests
{
	private const string CONCURRENT = "AppendAsync_Concurrently_StoresEveryEntryIntact";
	private const string CANCELLED_OPEN = "OpenAsync_WithACancelledToken_CancelsOrOpens";
	private const string CANCELLED_APPEND = "AppendAsync_WithACancelledToken_CancelsOrStores";
	private const string ROUND_TRIP = "Transcript_RoundTrip_StoresEveryEntryInOrder";

	/// <summary>Gets the names of the scenarios of the set, for the theory that runs every one of them.</summary>
	/// <returns>One row per scenario.</returns>
	public static TheoryData<string> ScenarioNames()
	{
		TheoryData<string> names = [];
		foreach (ContractScenario<ISessionTranscriptSinkContractHarness> scenario in SessionTranscriptSinkContractScenarios.All)
		{
			names.Add(scenario.Name);
		}

		return names;
	}

	/// <summary>
	/// Verifies that every scenario of the set passes for a sink that keeps the contract.
	/// </summary>
	/// <param name="name">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(ScenarioNames))]
	public async Task Scenario_OnASinkThatKeepsTheContract_Passes(string name)
	{
		// Arrange
		await using Harness harness = new(Fault.None);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => Run(harness, name));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that the scenarios of cancellation pass for a sink that observes the token, before it stores anything.
	/// </summary>
	/// <param name="name">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[InlineData(CANCELLED_OPEN)]
	[InlineData(CANCELLED_APPEND)]
	public async Task CancellationScenarios_OnASinkThatObservesTheToken_Pass(string name)
	{
		// Arrange
		await using Harness harness = new(Fault.ObservesCancellation);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => Run(harness, name));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that the append scenario of cancellation also passes for a sink whose cancelled append had already reached the store, because the contract allows either.
	/// </summary>
	[Fact]
	public async Task CancelledAppendScenario_OnASinkWhoseCancelledAppendWasStored_Passes()
	{
		// Arrange
		await using Harness harness = new(Fault.CancelledAppendIsStored);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => Run(harness, CANCELLED_APPEND));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that a sink whose store is down fails every scenario that opens a transcript, with the type of the exception.
	/// </summary>
	[Fact]
	public async Task RoundTripScenario_OnASinkThatThrowsFromOpen_FailsWithTheTypeOfTheException()
	{
		// Arrange
		await using Harness harness = new(Fault.OpenThrows);

		// Act
		ContractViolationException violation = await Violation(harness, ROUND_TRIP);

		// Assert
		Assert.Contains("OpenAsync threw InvalidOperationException for a store that works", violation.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a transcript that throws when it is appended to from several threads fails the concurrency scenario with the type of the exception.
	/// </summary>
	[Fact]
	public async Task ConcurrentScenario_OnATranscriptThatThrowsFromAppend_FailsWithTheTypeOfTheException()
	{
		// Arrange
		await using Harness harness = new(Fault.AppendThrows);

		// Act
		ContractViolationException violation = await Violation(harness, CONCURRENT);

		// Assert
		Assert.Contains("A concurrent AppendAsync threw InvalidOperationException", violation.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a sink that fails with something other than a cancellation for a cancelled token fails the open scenario.
	/// </summary>
	[Fact]
	public async Task CancelledOpenScenario_OnASinkThatThrowsAnotherException_FailsWithTheTypeOfTheException()
	{
		// Arrange
		await using Harness harness = new(Fault.ThrowsOnACancelledToken);

		// Act
		ContractViolationException violation = await Violation(harness, CANCELLED_OPEN);

		// Assert
		Assert.Contains("OpenAsync with a cancelled token threw InvalidOperationException", violation.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a transcript that throws something other than a cancellation for a cancelled append fails the append scenario.
	/// </summary>
	[Fact]
	public async Task CancelledAppendScenario_OnATranscriptThatThrowsAnotherException_FailsWithTheTypeOfTheException()
	{
		// Arrange
		await using Harness harness = new(Fault.ThrowsOnACancelledToken);

		// Act
		ContractViolationException violation = await Violation(harness, CANCELLED_APPEND);

		// Assert
		Assert.Contains("AppendAsync with a cancelled token threw InvalidOperationException", violation.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a transcript that observes the cancelled token but loses the entry that follows it fails the cancelled append scenario, after the scenario has tried both outcomes that the contract allows.
	/// </summary>
	[Fact]
	public async Task CancelledAppendScenario_OnATranscriptThatLosesAnEntry_Fails()
	{
		// Arrange
		await using Harness harness = new(Fault.LosesTheLastEntry);

		// Act
		ContractViolationException violation = await Violation(harness, CANCELLED_APPEND);

		// Assert
		Assert.Contains("the entries around a cancelled append", violation.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the lookup of a scenario refuses a name that no scenario has and a name that is missing or blank.
	/// </summary>
	[Fact]
	public void Find_WithAnUnknownOrABlankName_Refuses()
	{
		// Arrange / Act
		ArgumentException unknown = Assert.Throws<ArgumentException>(static () => SessionTranscriptSinkContractScenarios.Find("no such scenario"));
		ArgumentException blank = Assert.Throws<ArgumentException>(static () => SessionTranscriptSinkContractScenarios.Find(string.Empty));

		// Assert
		Assert.Equal("name", unknown.ParamName);
		Assert.Contains("no such scenario", unknown.Message, StringComparison.Ordinal);
		Assert.Equal("name", blank.ParamName);
	}

	private static Task Run(Harness harness, string name) => SessionTranscriptSinkContractScenarios.Find(name).RunAsync(harness, TestContext.Current.CancellationToken);

	private static async Task<ContractViolationException> Violation(Harness harness, string name) => await Assert.ThrowsAsync<ContractViolationException>(() => Run(harness, name));

	// The faults that a sink of the tests can have; each breaks one clause.
	private enum Fault
	{
		None,
		OpenThrows,
		AppendThrows,
		ObservesCancellation,
		ThrowsOnACancelledToken,
		CancelledAppendIsStored,
		LosesTheLastEntry,
	}

	// A sink that keeps the entries of every transcript in memory.
	private sealed class MemorySink(Fault fault) : ISessionTranscriptSink
	{
		private readonly ConcurrentDictionary<Guid, List<TranscriptEntry>> _stored = new();

		internal IReadOnlyList<TranscriptEntry> Read(Guid sessionId)
		{
			if (!_stored.TryGetValue(sessionId, out List<TranscriptEntry>? entries))
			{
				return [];
			}

			lock (entries)
			{
				return [.. entries];
			}
		}

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the transcript and disposes it.")]
		public ValueTask<ISessionTranscript> OpenAsync(TranscriptSessionInfo session, CancellationToken cancellationToken = default)
		{
			if (fault == Fault.OpenThrows)
			{
				throw new InvalidOperationException("The store is down.");
			}

			if (cancellationToken.IsCancellationRequested)
			{
				switch (fault)
				{
					case Fault.ObservesCancellation:
						throw new OperationCanceledException(cancellationToken);
					case Fault.ThrowsOnACancelledToken:
						throw new InvalidOperationException("The token was cancelled.");
					default:
						break;
				}
			}

			List<TranscriptEntry> entries = _stored.GetOrAdd(session.SessionId, static _ => []);
			return ValueTask.FromResult<ISessionTranscript>(new Transcript(entries, fault));
		}
	}

	private sealed class Transcript(List<TranscriptEntry> entries, Fault fault) : ISessionTranscript
	{
		private bool _disposed;

		public ValueTask AppendAsync(TranscriptEntry entry, CancellationToken cancellationToken = default)
		{
			if (_disposed)
			{
				return ValueTask.CompletedTask;
			}

			if (fault == Fault.AppendThrows)
			{
				throw new InvalidOperationException("The store rejected the entry.");
			}

			if (cancellationToken.IsCancellationRequested)
			{
				switch (fault)
				{
					case Fault.ObservesCancellation:
					case Fault.LosesTheLastEntry:
						throw new OperationCanceledException(cancellationToken);
					case Fault.ThrowsOnACancelledToken:
						throw new InvalidOperationException("The token was cancelled.");
					default:
						break;
				}
			}

			if (fault == Fault.LosesTheLastEntry && entry.Text == "after")
			{
				return ValueTask.CompletedTask;
			}

			lock (entries)
			{
				entries.Add(entry);
			}

			return cancellationToken.IsCancellationRequested && fault == Fault.CancelledAppendIsStored ? throw new OperationCanceledException(cancellationToken) : ValueTask.CompletedTask;
		}

		public ValueTask DisposeAsync()
		{
			_disposed = true;
			return ValueTask.CompletedTask;
		}
	}

	private sealed class Harness(Fault fault) : ISessionTranscriptSinkContractHarness
	{
		private readonly MemorySink _sink = new(fault);

		public SessionTranscriptSinkContractCapabilities Capabilities { get; } = new() { CanFailStore = true };

		public ISessionTranscriptSink Sink => _sink;

		public ValueTask<IReadOnlyList<TranscriptEntry>> ReadStoredAsync(TranscriptSessionInfo session, CancellationToken cancellationToken) => ValueTask.FromResult(_sink.Read(session.SessionId));

		public ValueTask<ISessionTranscriptSink> CreateSinkWithFailingStoreAsync(CancellationToken cancellationToken) => ValueTask.FromResult<ISessionTranscriptSink>(new FailingStoreSink());

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	// A sink whose store fails: it swallows the failure, as the contract demands, and keeps nothing.
	private sealed class FailingStoreSink : ISessionTranscriptSink
	{
		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the transcript and disposes it.")]
		public ValueTask<ISessionTranscript> OpenAsync(TranscriptSessionInfo session, CancellationToken cancellationToken = default) => ValueTask.FromResult<ISessionTranscript>(new Transcript([], Fault.None));
	}
}
