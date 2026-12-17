// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

public sealed partial class PostgreSqlConcurrencyStressTests
{
	/// <summary>
	/// Prints, and asserts nothing, how long one <c>SendMessagesAsync</c> to many distinct existing targets takes: to 1, 10, 100 and
	/// 500 plain targets, and separately to 100 plain and 20 entity targets, each the median of several sends after a warm-up, so
	/// that two versions of the schema can be compared in one window.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task FanOut_OneSendToManyExistingTargets_PrintsTheElapsedTime()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string[] plainIds = [.. Enumerable.Range(0, FAN_OUT_PLAIN_TARGETS).Select(index => $"fan-out-{index:D4}")];
		string[] entityIds = [.. Enumerable.Range(0, FAN_OUT_ENTITY_TARGETS).Select(index => EntityInstanceId.Format(ENTITY_NAME, $"fan-out-{index:D2}"))];

		foreach (string instanceId in plainIds.Concat(entityIds))
		{
			await Store.CreateWorkflowAsync(NewCreateRequest(instanceId, []), cancellationToken).ConfigureAwait(true);
		}

		StringBuilder text = new();
		text.AppendLine(CultureInfo.InvariantCulture, $"Fan-out timing: one SendMessagesAsync to distinct existing targets, median of {FAN_OUT_TIMED_SENDS} after {FAN_OUT_WARM_UP_SENDS} warm-up sends (milliseconds, not asserted).");
		foreach (int count in new[] { 1, 10, 100, FAN_OUT_PLAIN_TARGETS })
		{
			IReadOnlyList<WorkflowOutboundMessage> batch = [.. plainIds.Take(count).Select(PlainEvent)];
			double median = await MedianSendMillisecondsAsync(batch, cancellationToken).ConfigureAwait(true);
			text.AppendLine(CultureInfo.InvariantCulture, $"  {count,4} plain targets: {median,8:0.0} ms");
		}

		IReadOnlyList<WorkflowOutboundMessage> mixed = [.. plainIds.Take(FAN_OUT_MIXED_PLAIN_TARGETS).Select(PlainEvent), .. entityIds.Select(EntitySignal)];
		double mixedMedian = await MedianSendMillisecondsAsync(mixed, cancellationToken).ConfigureAwait(true);
		text.AppendLine(CultureInfo.InvariantCulture, $"  {FAN_OUT_MIXED_PLAIN_TARGETS,4} plain and {FAN_OUT_ENTITY_TARGETS} entity targets: {mixedMedian,8:0.0} ms");

		Note(text.ToString());
	}

	/// <summary>
	/// Prints, and asserts nothing, how calls fare when many callers address one hot instance: sixteen callers make twenty calls each,
	/// all addressing one existing plain instance. Three calls in four are a batched send to it and to one to three other existing
	/// instances; one in four is a checkpoint of another claimed instance that messages it, half of those claimed instances sorting
	/// before the hot one and half after it. Every call is timed, a failed one too. The line printed is the median over three timed
	/// repeats, after a warm-up, of the 50th and 95th percentile and the maximum of the calls' latencies and of the time all the
	/// calls took, with the deadlocks, late-key aborts and other failures counted and not judged (the stress tests assert those),
	/// so that two versions of the schema can be compared in one window. A second line gives the statistics by kind of call, and a
	/// block after it says what the backends inside a call were waiting for (see <see cref="WaitSampler"/>).
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task FanIn_ManyCallersAddressingOneHotInstance_PrintsTheLatency()
	{
		string description = string.Create(CultureInfo.InvariantCulture, $"one in {FAN_IN_CHECKPOINT_EVERY} a checkpoint messaging the hot instance, the rest batched sends to it and 1 to 3 others");
		FanInPlan plan = new("Fan-in timing", FAN_IN_CALLS_PER_CALLER, FAN_IN_CHECKPOINT_EVERY, description, ReportsKinds: true);

		await RunFanInAsync(plan).ConfigureAwait(true);
	}

	/// <summary>
	/// The same measurement with no checkpoint: every one of the twenty calls of every caller is a batched send to the hot instance
	/// and to one to three others. It prints the same line and the same block of waits, so that what the sends cost on their own
	/// can be told from what the checkpoints add.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task FanIn_SendsOnly_ManyCallersAddressingOneHotInstance_PrintsTheLatency()
	{
		FanInPlan plan = new("Fan-in sends only", FAN_IN_CALLS_PER_CALLER, CheckpointEvery: 0, "every call a batched send to the hot instance and 1 to 3 others", ReportsKinds: false);

		await RunFanInAsync(plan).ConfigureAwait(true);
	}

	/// <summary>
	/// The same measurement with no send: every one of the five calls of every caller is a checkpoint of another claimed instance
	/// that messages the hot instance, so that a repeat uses as many claims (eighty) as the mixed measurement does. It prints the
	/// same line and the same block of waits.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task FanIn_CheckpointsOnly_ManyCallersAddressingOneHotInstance_PrintsTheLatency()
	{
		FanInPlan plan = new("Fan-in checkpoints only", FAN_IN_CHECKPOINTS_ONLY_CALLS_PER_CALLER, CheckpointEvery: 1, "every call a checkpoint of another claimed instance that messages the hot instance", ReportsKinds: false);

		await RunFanInAsync(plan).ConfigureAwait(true);
	}

	/// <summary>
	/// Runs one variant of the fan-in measurement under its own hard timeout and prints what it found. The warm-up repeat is not
	/// sampled; the timed ones are, by a connection of the sampler's own that is opened before the first repeat.
	/// </summary>
	private async Task RunFanInAsync(FanInPlan plan)
	{
		using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		timeout.CancelAfter(TimeSpan.FromSeconds(FAN_IN_HARD_TIMEOUT_SECONDS));
		CancellationToken cancellationToken = timeout.Token;

		int repeats = FAN_IN_WARM_UP_REPEATS + FAN_IN_TIMED_REPEATS;
		int checkpointsPerRepeat = FAN_IN_CALLERS * plan.CheckpointsPerCaller;
		List<FanInRepeat> timed = [];
		WaitSampler sampler = new(fixture.ConnectionString);
		await using (sampler.ConfigureAwait(true))
		{
			bool timedOut = false;
			try
			{
				await sampler.OpenAsync(cancellationToken).ConfigureAwait(true);
				await WarmPoolAsync(cancellationToken).ConfigureAwait(true);

				// All claims first: a claim takes whichever instance is claimable, so the hot instance and the others are made afterwards.
				// A claim is spent by its checkpoint, so every checkpoint of every repeat has one of its own.
				List<WorkflowClaim> claims = [];
				for (int index = 0; index < repeats * checkpointsPerRepeat; index++)
				{
					string claimedId = $"fan-in-{(index % 2 == 0 ? "a" : "z")}-claimed-{index:D4}";
					await Store.CreateWorkflowAsync(NewCreateRequest(claimedId, []), cancellationToken).ConfigureAwait(true);
					claims.Add(await ClaimWorkflowAsync(claimedId, cancellationToken).ConfigureAwait(true));
				}

				string hotId = "fan-in-hot";
				string[] otherIds = [.. Enumerable.Range(0, FAN_IN_OTHER_TARGETS).Select(index => $"fan-in-{(index % 2 == 0 ? "a" : "z")}-other-{index:D2}")];
				foreach (string instanceId in otherIds.Prepend(hotId))
				{
					await Store.CreateWorkflowAsync(NewCreateRequest(instanceId, []), cancellationToken).ConfigureAwait(true);
				}

				for (int repeat = 0; repeat < repeats; repeat++)
				{
					IReadOnlyList<WorkflowClaim> repeatClaims = [.. claims.Skip(repeat * checkpointsPerRepeat).Take(checkpointsPerRepeat)];
					bool isTimed = repeat >= FAN_IN_WARM_UP_REPEATS;
					FanInRepeat result = await RunFanInRepeatAsync(plan, hotId, otherIds, repeatClaims, isTimed ? sampler : null, cancellationToken).ConfigureAwait(true);
					if (isTimed)
					{
						timed.Add(result);
					}
				}
			}
			catch (OperationCanceledException) when (timeout.IsCancellationRequested && !TestContext.Current.CancellationToken.IsCancellationRequested)
			{
				timedOut = true;
			}

			if (timedOut || timed.Count == 0)
			{
				Note($"{plan.Label}: TIMED OUT after {FAN_IN_HARD_TIMEOUT_SECONDS} s, nothing to report.");
				if (sampler.Samples > 0)
				{
					Note(sampler.Describe());
				}

				return;
			}

			Note(string.Create(
				CultureInfo.InvariantCulture,
				$"{plan.Label}: {FAN_IN_CALLERS} callers x {plan.CallsPerCaller} calls ({timed[0].Calls} calls a repeat, {plan.Description}), median of {FAN_IN_TIMED_REPEATS} after {FAN_IN_WARM_UP_REPEATS} warm-up (milliseconds, not asserted): p50 {Median(timed.Select(repeat => repeat.P50)):0.0}, p95 {Median(timed.Select(repeat => repeat.P95)):0.0}, max {Median(timed.Select(repeat => repeat.Max)):0.0}, total {Median(timed.Select(repeat => repeat.Total)):0.0}; deadlocks {timed.Sum(repeat => repeat.Deadlocks)}, late key aborts {timed.Sum(repeat => repeat.LateKeys)}, other failures {timed.Sum(repeat => repeat.Failures)} (summed over the timed repeats)."));

			if (plan.ReportsKinds)
			{
				Note($"Fan-in by kind: {FormatKind("sends", [.. timed.Select(repeat => repeat.Sends)])}; {FormatKind("checkpoints", [.. timed.Select(repeat => repeat.Checkpoints)])}. Milliseconds, median over the timed repeats.");
			}

			Note(sampler.Describe());
		}
	}

	/// <summary>Formats the statistics of one kind of call for the line by kind, as a median over the timed repeats.</summary>
	private static string FormatKind(string name, List<KindStats> repeats)
		=> repeats[0].Calls == 0
			? string.Create(CultureInfo.InvariantCulture, $"{name} none (0 calls a repeat)")
			: string.Create(
				CultureInfo.InvariantCulture,
				$"{name} p50 {Median(repeats.Select(repeat => repeat.P50)):0.0}, p95 {Median(repeats.Select(repeat => repeat.P95)):0.0}, max {Median(repeats.Select(repeat => repeat.Max)):0.0} ({repeats[0].Calls} calls a repeat)");

	/// <summary>Runs every caller of one repeat of the fan-in measurement from one gate and summarises how their calls fared.</summary>
	private async Task<FanInRepeat> RunFanInRepeatAsync(FanInPlan plan, string hotId, string[] otherIds, IReadOnlyList<WorkflowClaim> claims, WaitSampler? sampler, CancellationToken cancellationToken)
	{
		int checkpointsPerCaller = plan.CheckpointsPerCaller;
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		List<Task<FanInCaller>> callers = [];
		for (int caller = 0; caller < FAN_IN_CALLERS; caller++)
		{
			IReadOnlyList<WorkflowClaim> callerClaims = [.. claims.Skip(caller * checkpointsPerCaller).Take(checkpointsPerCaller)];
			callers.Add(RunFanInCallerAsync(plan, gate.Task, caller, hotId, otherIds, callerClaims, cancellationToken));
		}

		sampler?.Start();
		long started = Stopwatch.GetTimestamp();
		gate.SetResult();
		FanInCaller[] results = await Task.WhenAll(callers).ConfigureAwait(false);
		double total = Stopwatch.GetElapsedTime(started).TotalMilliseconds;

		// The sampler stops after the time is taken, so that stopping it is not part of the total. A caller never throws, so this is reached.
		if (sampler is not null)
		{
			await sampler.StopAsync().ConfigureAwait(false);
		}

		cancellationToken.ThrowIfCancellationRequested();

		List<double> latencies = [.. results.SelectMany(result => result.Latencies)];
		latencies.Sort();
		return new FanInRepeat(
			latencies.Count,
			Percentile(latencies, 50),
			Percentile(latencies, 95),
			latencies.Count == 0 ? 0 : latencies[^1],
			total,
			results.Sum(result => result.Deadlocks),
			results.Sum(result => result.LateKeys),
			results.Sum(result => result.Failures),
			SummariseKind([.. results.SelectMany(result => result.SendLatencies)]),
			SummariseKind([.. results.SelectMany(result => result.CheckpointLatencies)]));
	}

	/// <summary>Sorts the latencies of one kind of call and takes their statistics.</summary>
	private static KindStats SummariseKind(List<double> latencies)
	{
		latencies.Sort();
		return new KindStats(latencies.Count, Percentile(latencies, 50), Percentile(latencies, 95), latencies.Count == 0 ? 0 : latencies[^1]);
	}

	/// <summary>Makes the calls of one caller, one after the other, timing each, and counts how they end. It never throws, and stops when the run's token is cancelled.</summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The point of the measurement is to count every way a call can end; nothing may escape this method and hide the others.")]
	private async Task<FanInCaller> RunFanInCallerAsync(FanInPlan plan, Task gate, int caller, string hotId, string[] otherIds, IReadOnlyList<WorkflowClaim> claims, CancellationToken cancellationToken)
	{
		await gate.ConfigureAwait(false);

		List<double> latencies = [];
		List<double> sendLatencies = [];
		List<double> checkpointLatencies = [];
		int deadlocks = 0;
		int lateKeys = 0;
		int failures = 0;
		for (int call = 0; call < plan.CallsPerCaller; call++)
		{
			bool isCheckpoint = plan.IsCheckpoint(call);
			long started = Stopwatch.GetTimestamp();
			try
			{
				if (isCheckpoint)
				{
					WorkflowClaim claim = claims[call / plan.CheckpointEvery];
					WorkflowStoreCheckpoint checkpoint = BuildCheckpoint(claim, WorkflowStatus.Running, [PlainEvent(hotId)], stepMessages: [], history: []);
					await Store.CheckpointWorkflowAsync(checkpoint, cancellationToken).ConfigureAwait(false);
				}
				else
				{
					await Store.SendMessagesAsync(BuildFanInSend(caller, call, hotId, otherIds), cancellationToken).ConfigureAwait(false);
				}
			}
			catch (Exception ex)
			{
				if (cancellationToken.IsCancellationRequested)
				{
					break;
				}

				switch (ClassifyFanInFailure(ex))
				{
					case FanInFailure.Deadlock:
						deadlocks++;
						break;
					case FanInFailure.LateKey:
						lateKeys++;
						break;
					default:
						failures++;
						break;
				}
			}

			double elapsed = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
			latencies.Add(elapsed);
			(isCheckpoint ? checkpointLatencies : sendLatencies).Add(elapsed);
		}

		return new FanInCaller(latencies, sendLatencies, checkpointLatencies, deadlocks, lateKeys, failures);
	}

	/// <summary>One message to the hot instance and to one to three other existing instances, the hot one at a place in the batch that follows the caller and the call.</summary>
	private static List<WorkflowOutboundMessage> BuildFanInSend(int caller, int call, string hotId, string[] otherIds)
	{
		int others = 1 + ((caller + call) % 3);
		List<WorkflowOutboundMessage> batch = [.. Enumerable.Range(0, others).Select(offset => PlainEvent(otherIds[((caller * FAN_IN_CALLS_PER_CALLER) + call + offset) % otherIds.Length]))];
		batch.Insert((caller + call) % (others + 1), PlainEvent(hotId));
		return batch;
	}

	private static FanInFailure ClassifyFanInFailure(Exception exception)
	{
		PostgresException? postgres = exception as PostgresException ?? exception.InnerException as PostgresException;
		string? sqlState = (exception as WorkflowStoreException)?.ProviderErrorCode ?? postgres?.SqlState;
		if (string.Equals(sqlState, DEADLOCK_SQL_STATE, StringComparison.Ordinal))
		{
			return FanInFailure.Deadlock;
		}

		return Recorder.IsLateKey(exception, postgres, sqlState) ? FanInFailure.LateKey : FanInFailure.Other;
	}

	private static double Percentile(List<double> sorted, double percent)
	{
		if (sorted.Count == 0)
		{
			return 0;
		}

		int rank = (int)Math.Ceiling(percent / 100d * sorted.Count);
		return sorted[Math.Clamp(rank - 1, 0, sorted.Count - 1)];
	}

	private static double Median(IEnumerable<double> values)
	{
		List<double> sorted = [.. values.Order()];
		return sorted.Count == 0 ? 0 : sorted[sorted.Count / 2];
	}

	private async Task<double> MedianSendMillisecondsAsync(IReadOnlyList<WorkflowOutboundMessage> batch, CancellationToken cancellationToken)
	{
		List<double> milliseconds = [];
		for (int send = 0; send < FAN_OUT_WARM_UP_SENDS + FAN_OUT_TIMED_SENDS; send++)
		{
			long started = Stopwatch.GetTimestamp();
			await Store.SendMessagesAsync(batch, cancellationToken).ConfigureAwait(false);
			if (send >= FAN_OUT_WARM_UP_SENDS)
			{
				milliseconds.Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
			}
		}

		milliseconds.Sort();
		return milliseconds[milliseconds.Count / 2];
	}
}
