// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Health;

/// <summary>
/// Tests of <see cref="NetTillerHealthCounters.NoteSuccess"/> under contention: when many threads note a success at the same moment, the last success that is kept is the latest time any of them was
/// given, so a thread that is a step behind cannot overwrite or drop a later one.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerHealthCountersContentionTests
{
	private const int THREADS = 8;

	private const int ROUNDS = 2000;

	private static readonly TimeSpan _patience = TimeSpan.FromSeconds(30);

	/// <summary>
	/// Verifies that eight threads released together, each noting one success against a clock whose every reading is later than the one before, leave the latest reading as the last success after every one
	/// of many rounds, for the whole counters and for the domain. The threads read the same value, race to store theirs, and the one that is a step behind must retry instead of giving up; the check runs
	/// at the end of each round, when nobody is left to write a later value over a lost one.
	/// </summary>
	[Fact]
	public void NoteSuccess_FromManyThreadsReleasedTogether_KeepsTheLatestTimeAnyThreadWasGiven()
	{
		// Arrange
		TickingTimeProvider clock = new(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).Ticks);
		NetTillerHealthCounters counters = new(clock);
		SpinBarrier barrier = new(THREADS, _patience);
		List<string> wrong = [];
		int rounds = 0;
		int calls = 0;

		void CheckTheRound()
		{
			long latest = clock.LastIssued;
			long wholeCounters = counters.Snapshot(DateTimeOffset.UnixEpoch).LastSuccessAt?.UtcTicks ?? 0;
			long ofTheDomain = counters.DomainActivity("lab").Success;
			if (wholeCounters != latest || ofTheDomain != latest)
			{
				wrong.Add($"round {rounds}: latest {latest}, whole {wholeCounters}, domain {ofTheDomain}");
			}

			rounds++;
		}

		void Work()
		{
			if (!barrier.SignalAndWait(null))
			{
				return;
			}

			for (int round = 0; round < ROUNDS; round++)
			{
				counters.NoteSuccess("lab");
				_ = Interlocked.Increment(ref calls);
				if (!barrier.SignalAndWait(CheckTheRound))
				{
					return;
				}
			}
		}

		Thread[] workers = [.. Enumerable.Range(0, THREADS).Select(_ => new Thread(Work) { IsBackground = true })];

		// Act
		foreach (Thread worker in workers)
		{
			worker.Start();
		}

		bool allFinished = workers.All(static worker => worker.Join(_patience));

		// Assert
		Assert.True(allFinished, "A worker did not finish.");
		Assert.False(barrier.Aborted, "A worker waited longer than the patience for the others.");
		Assert.Equal(THREADS * ROUNDS, calls);
		Assert.Equal(ROUNDS, rounds);
		Assert.Empty(wrong);
	}

	/// <summary>A clock whose every reading is one tick later than the one before, however many threads read it.</summary>
	/// <param name="firstTick">The tick the first reading gives.</param>
	private sealed class TickingTimeProvider(long firstTick) : TimeProvider
	{
		private long _issued = firstTick - 1;

		/// <summary>Gets the latest tick handed out.</summary>
		public long LastIssued => Interlocked.Read(ref _issued);

		/// <inheritdoc/>
		public override DateTimeOffset GetUtcNow() => new(Interlocked.Increment(ref _issued), TimeSpan.Zero);
	}

	/// <summary>
	/// A barrier whose waiting threads spin, so that they all leave it within a few nanoseconds of each other (a blocking barrier wakes them one by one, and the race the test needs is gone).
	/// </summary>
	/// <param name="participants">The number of threads that meet at the barrier.</param>
	/// <param name="patience">How long a thread waits for the others before it gives up.</param>
	private sealed class SpinBarrier(int participants, TimeSpan patience)
	{
		private int _arrived;

		private int _phase;

		private int _aborted;

		/// <summary>Gets a value indicating whether a thread gave up waiting.</summary>
		public bool Aborted => Volatile.Read(ref _aborted) != 0;

		/// <summary>Waits for every participant; the last one to arrive runs an action while the others still wait.</summary>
		/// <param name="lastToArrive">What the last participant to arrive does before all are released, or <see langword="null"/> for nothing.</param>
		/// <returns><see langword="false"/> when a thread gave up waiting, so the caller stops.</returns>
		public bool SignalAndWait(Action? lastToArrive)
		{
			int phase = Volatile.Read(ref _phase);
			if (Interlocked.Increment(ref _arrived) == participants)
			{
				lastToArrive?.Invoke();
				Volatile.Write(ref _arrived, 0);
				_ = Interlocked.Increment(ref _phase);
				return !Aborted;
			}

			long started = Stopwatch.GetTimestamp();
			SpinWait spinner = default;
			while (Volatile.Read(ref _phase) == phase)
			{
				if (Aborted)
				{
					return false;
				}

				if (Stopwatch.GetElapsedTime(started) > patience)
				{
					Volatile.Write(ref _aborted, 1);
					return false;
				}

				spinner.SpinOnce(-1);
			}

			return !Aborted;
		}
	}
}
