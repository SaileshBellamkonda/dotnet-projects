// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

public sealed partial class PostgreSqlConcurrencyStressTests
{
	#region Measurement

	/// <summary>The counts of one shape. Written by many tasks, read after they finish.</summary>
	private sealed class ShapeTally
	{
		private int _calls;
		private int _succeeded;
		private int _expected;
		private int _deadlocks;
		private int _lateKeys;
		private int _unexpected;

		public int Calls => Volatile.Read(ref _calls);

		public int Succeeded => Volatile.Read(ref _succeeded);

		public int Expected => Volatile.Read(ref _expected);

		public int Deadlocks => Volatile.Read(ref _deadlocks);

		public int LateKeys => Volatile.Read(ref _lateKeys);

		public int Unexpected => Volatile.Read(ref _unexpected);

		public void Call() => Interlocked.Increment(ref _calls);

		public void Succeed() => Interlocked.Increment(ref _succeeded);

		public void Expect() => Interlocked.Increment(ref _expected);

		public void Deadlock() => Interlocked.Increment(ref _deadlocks);

		public void LateKey() => Interlocked.Increment(ref _lateKeys);

		public void Fail() => Interlocked.Increment(ref _unexpected);
	}

	/// <summary>Runs the calls of a plan, classifies how each ends, and writes the report.</summary>
	private sealed class Recorder
	{
		private const int KEPT_UNEXPECTED_DETAILS = 5;

		private readonly Dictionary<Shape, ShapeTally> _tallies;
		private readonly ConcurrentQueue<string> _deadlockDetails = new();
		private readonly ConcurrentQueue<string> _lateKeyDetails = new();
		private readonly ConcurrentQueue<string> _unexpectedDetails = new();
		private readonly ConcurrentQueue<CallInterval> _intervals = new();
		private int _plannedCalls;
		private int _timedOut;

		public Recorder(Shape shapes) => _tallies = Enum.GetValues<Shape>()
			.Where(shape => shape != Shape.None && shapes.HasFlag(shape))
			.ToDictionary(shape => shape, _ => new ShapeTally());

		public void MarkTimedOut() => Volatile.Write(ref _timedOut, 1);

		/// <summary>Counts the tasks a round is about to release, so that a plan whose tasks did not all run is told apart from a clean one.</summary>
		/// <param name="count">The number of tasks of the round.</param>
		public void Planned(int count) => _ = Interlocked.Add(ref _plannedCalls, count);

		/// <summary>Runs one store call and records how it ended.</summary>
		/// <param name="shape">The shape the call belongs to.</param>
		/// <param name="round">The round it runs in.</param>
		/// <param name="key">What identifies it within its round and shape.</param>
		/// <param name="allowed">The one failure this call may end with.</param>
		/// <param name="call">The call.</param>
		/// <param name="cancellationToken">The run's token, whose cancellation is the hard timeout.</param>
		/// <returns>A task completing when the call has ended and been recorded; it never faults.</returns>
		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The point of the run is to count every way a store call can end; nothing may escape this method and hide the others.")]
		public async Task RunAsync(Shape shape, int round, string key, Allowed allowed, Func<Task> call, CancellationToken cancellationToken)
		{
			ShapeTally tally = _tallies[shape];
			tally.Call();
			long started = Stopwatch.GetTimestamp();
			try
			{
				await call().ConfigureAwait(false);
				tally.Succeed();
			}
			catch (Exception ex)
			{
				if (cancellationToken.IsCancellationRequested)
				{
					MarkTimedOut();
				}
				else
				{
					Classify(tally, shape, round, key, allowed, ex);
				}
			}
			finally
			{
				_intervals.Enqueue(new CallInterval(shape, round, key, started, Stopwatch.GetTimestamp()));
			}
		}

		/// <summary>Writes the report of a finished run.</summary>
		/// <param name="name">What the plan measures.</param>
		/// <param name="rounds">The rounds it was given.</param>
		/// <param name="setup">How long setup took.</param>
		/// <param name="stress">How long the rounds took.</param>
		/// <param name="deadlockTimeout">The <c>deadlock_timeout</c> the sessions ran with.</param>
		/// <param name="lateKeyCeiling">How many calls may end in a late-key abort before the run fails.</param>
		public StressReport Complete(string name, int rounds, TimeSpan setup, TimeSpan stress, string deadlockTimeout, int lateKeyCeiling)
		{
			List<string> failures = [];
			int deadlocks = _tallies.Values.Sum(tally => tally.Deadlocks);
			int lateKeys = _tallies.Values.Sum(tally => tally.LateKeys);
			int unexpected = _tallies.Values.Sum(tally => tally.Unexpected);
			int calls = _tallies.Values.Sum(tally => tally.Calls);
			(int peak, int pairs, int overlappingPairs) = Overlap();

			if (Volatile.Read(ref _timedOut) != 0)
			{
				failures.Add($"TIMED OUT after {HARD_TIMEOUT_SECONDS} s: a call never returned, a possible hang on a lock wait that no deadlock check resolves.");
			}

			if (deadlocks > 0)
			{
				failures.Add($"{deadlocks} DEADLOCK(S) (SQLSTATE {DEADLOCK_SQL_STATE}).");
			}

			if (lateKeys > lateKeyCeiling)
			{
				failures.Add($"{lateKeys} LATE KEY abort(s) (SQLSTATE {LATE_KEY_SQL_STATE}, message beginning '{LATE_KEY_MESSAGE_PREFIX}'), more than the {lateKeyCeiling} this test allows (a call ends this way only after five attempts, each of which met a late key).");
			}

			if (unexpected > 0)
			{
				failures.Add($"{unexpected} UNEXPECTED store exception(s).");
			}

			if (failures.Count == 0)
			{
				// A clean count means something only if the calls ran, and ran at the same time.
				if (calls != Volatile.Read(ref _plannedCalls))
				{
					failures.Add($"NOT A MEASUREMENT: {Volatile.Read(ref _plannedCalls)} calls were planned and {calls} ran.");
				}

				if (peak < 2)
				{
					failures.Add("NOT A MEASUREMENT: no two calls were ever in flight at the same time.");
				}

				foreach ((Shape shape, ShapeTally tally) in _tallies)
				{
					int completed = shape == Shape.StepCompletions ? tally.Succeeded + tally.Expected : tally.Succeeded;
					if (completed == 0)
					{
						failures.Add($"NOT A MEASUREMENT: no {shape} call completed.");
					}
				}
			}

			StringBuilder text = new();
			text.AppendLine(CultureInfo.InvariantCulture, $"Concurrency stress '{name}': {(failures.Count == 0 ? "clean" : "FAILED")}.");
			foreach (string failure in failures)
			{
				text.AppendLine(CultureInfo.InvariantCulture, $"  {failure}");
			}

			double millisecondsPerCall = calls == 0 ? 0 : stress.TotalMilliseconds / calls;
			text.AppendLine(CultureInfo.InvariantCulture, $"  {rounds} rounds, {calls} calls; setup {setup.TotalSeconds:0.0} s, rounds {stress.TotalSeconds:0.0} s ({millisecondsPerCall:0.0} ms per call); deadlock_timeout {deadlockTimeout}.");
			text.AppendLine(CultureInfo.InvariantCulture, $"  Deadlocks {deadlocks}; late key aborts {lateKeys} (at most {lateKeyCeiling} allowed); unexpected {unexpected}.");
			text.AppendLine(CultureInfo.InvariantCulture, $"  Overlap: at most {peak} calls in flight at once; {overlappingPairs} of {pairs} replace and step completion pairs ran at the same time.");
			text.AppendLine(CultureInfo.InvariantCulture, $"  {"Shape",-22} {"calls",6} {"ok",6} {"allowed",8} {"deadlock",9} {"late key",9} {"unexpected",11}");
			foreach ((Shape shape, ShapeTally tally) in _tallies.OrderBy(entry => entry.Key))
			{
				text.AppendLine(CultureInfo.InvariantCulture, $"  {shape,-22} {tally.Calls,6} {tally.Succeeded,6} {tally.Expected,8} {tally.Deadlocks,9} {tally.LateKeys,9} {tally.Unexpected,11}");
			}

			if (_deadlockDetails.TryPeek(out string? firstDeadlock))
			{
				text.AppendLine("First deadlock:");
				text.AppendLine(firstDeadlock);
			}

			if (_lateKeyDetails.TryPeek(out string? firstLateKey))
			{
				text.AppendLine("First late key abort:");
				text.AppendLine(firstLateKey);
			}

			if (!_unexpectedDetails.IsEmpty)
			{
				text.AppendLine(CultureInfo.InvariantCulture, $"First unexpected exceptions (up to {KEPT_UNEXPECTED_DETAILS}):");
				foreach (string detail in _unexpectedDetails)
				{
					text.AppendLine(detail);
				}
			}

			return new StressReport(failures, text.ToString());
		}

		private void Classify(ShapeTally tally, Shape shape, int round, string key, Allowed allowed, Exception exception)
		{
			PostgresException? postgres = exception as PostgresException ?? exception.InnerException as PostgresException;
			string? sqlState = (exception as WorkflowStoreException)?.ProviderErrorCode ?? postgres?.SqlState;

			if (string.Equals(sqlState, DEADLOCK_SQL_STATE, StringComparison.Ordinal))
			{
				tally.Deadlock();
				_deadlockDetails.Enqueue(Describe(shape, round, key, exception, postgres, sqlState));
			}
			else if (IsLateKey(exception, postgres, sqlState))
			{
				tally.LateKey();
				if (_lateKeyDetails.IsEmpty)
				{
					_lateKeyDetails.Enqueue(Describe(shape, round, key, exception, postgres, sqlState));
				}
			}
			else if (IsAllowed(allowed, exception))
			{
				tally.Expect();
			}
			else
			{
				tally.Fail();
				if (_unexpectedDetails.Count < KEPT_UNEXPECTED_DETAILS)
				{
					_unexpectedDetails.Enqueue(Describe(shape, round, key, exception, postgres, sqlState));
				}
			}
		}

		/// <summary>
		/// Tells a late-key abort from any other failure. The SQLSTATE alone does not: <c>40001</c> is also what a serialization failure
		/// raises, and that stays an unexpected exception. The text is the server's own message, without the SQLSTATE prefix
		/// the Npgsql exception adds to its <c>Message</c>.
		/// </summary>
		internal static bool IsLateKey(Exception exception, PostgresException? postgres, string? sqlState)
			=> string.Equals(sqlState, LATE_KEY_SQL_STATE, StringComparison.Ordinal)
				&& (postgres?.MessageText ?? exception.Message).StartsWith(LATE_KEY_MESSAGE_PREFIX, StringComparison.Ordinal);

		private static bool IsAllowed(Allowed allowed, Exception exception) => allowed switch
		{
			Allowed.InstanceExists => exception is WorkflowInstanceAlreadyExistsException,
			Allowed.StepMissing => exception is WorkflowStoreException { ProviderErrorCode: RAISED_EXCEPTION_SQL_STATE } store
				&& exception.GetType() == typeof(WorkflowStoreException)
				&& store.Message.StartsWith(STEP_MISSING_MESSAGE_PREFIX, StringComparison.Ordinal),
			_ => false,
		};

		private static string Describe(Shape shape, int round, string key, Exception exception, PostgresException? postgres, string? sqlState)
		{
			StringBuilder text = new();
			text.AppendLine(CultureInfo.InvariantCulture, $"  [{shape}] round {round}, '{key}': {exception.GetType().Name} (SQLSTATE {sqlState ?? "none"}): {exception.Message}");
			if (postgres is not null)
			{
				text.AppendLine(CultureInfo.InvariantCulture, $"    Detail: {postgres.Detail}");
				text.AppendLine(CultureInfo.InvariantCulture, $"    Where: {postgres.Where}");
				text.AppendLine(CultureInfo.InvariantCulture, $"    Hint: {postgres.Hint}");
			}

			return text.ToString();
		}

		/// <summary>
		/// Measures whether the calls overlapped: the most in flight at once, and of the replace and step completion pairs
		/// on one instance, how many ran at the same time.
		/// </summary>
		private (int Peak, int Pairs, int OverlappingPairs) Overlap()
		{
			CallInterval[] intervals = [.. _intervals];

			List<(long At, int Delta)> edges = [.. intervals.SelectMany(interval => new[] { (interval.Start, 1), (interval.End, -1) })];
			edges.Sort(static (left, right) => left.At != right.At ? left.At.CompareTo(right.At) : left.Delta.CompareTo(right.Delta));
			int current = 0;
			int peak = 0;
			foreach ((long _, int delta) in edges)
			{
				current += delta;
				peak = Math.Max(peak, current);
			}

			int pairs = 0;
			int overlapping = 0;
			foreach (IGrouping<(int Round, string Key), CallInterval> group in intervals
				.Where(interval => interval.Shape is Shape.Replaces or Shape.StepCompletions)
				.GroupBy(interval => (interval.Round, interval.Key)))
			{
				CallInterval? replace = group.FirstOrDefault(interval => interval.Shape == Shape.Replaces);
				CallInterval? complete = group.FirstOrDefault(interval => interval.Shape == Shape.StepCompletions);
				if (replace is null || complete is null)
				{
					continue;
				}

				pairs++;
				if (replace.Start < complete.End && complete.Start < replace.End)
				{
					overlapping++;
				}
			}

			return (peak, pairs, overlapping);
		}
	}

	#endregion
}
