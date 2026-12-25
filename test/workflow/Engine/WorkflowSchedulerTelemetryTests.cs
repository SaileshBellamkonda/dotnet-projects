// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using GoldBull.Workflow.Internal;

using Doubles = GoldBull.Workflow.Engine.WorkflowSchedulerHostedServiceTests;

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves what an operator sees of the scheduler: the starts, skips, misses, errors and lost leases it logs and counts, and that neither carries the input of a schedule.
/// </summary>
/// <remarks>
/// A claim is that of <see cref="WorkflowSchedulerHostedServiceTests"/> unless a test says otherwise: a schedule every ten minutes, due at 12:00 and claimed at 12:00:05. Metric names and outcomes are written
/// out, because dashboards and alerts are built on them.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowSchedulerTelemetryTests
{
	private const string ROUNDS = "workflow.engine.schedule.round.count";

	private const string STARTS = "workflow.engine.schedule.start.count";

	private const string SKIPPED = "workflow.engine.schedule.skipped.count";

	private const string MISSED = "workflow.engine.schedule.missed.count";

	private const string INPUT = "{\"password\":\"do-not-show-this\"}";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task AnAppliedRound_IsCountedAndItsStartsNamedByScheduleAndWorkflow()
	{
		Observed observed = await RunAsync(new Doubles.ScriptedScheduleStore(WithInput(Doubles.Claim("nightly"))));

		Assert.Equal([(ROUNDS, 1L, "workflow.outcome=completed"), (STARTS, 1L, "")], observed.Measurements);
		(LogLevel level, string message, _) = Assert.Single(observed.Logs);
		Assert.Equal(LogLevel.Information, level);
		Assert.Contains("'nightly'", message, StringComparison.Ordinal);
		Assert.Contains("'Report'", message, StringComparison.Ordinal);
		Assert.DoesNotContain("do-not-show-this", message, StringComparison.Ordinal);
	}

	// Claimed two hours late by a schedule that skips while an instance runs, with a window of one hour: seven due times are older than the window and six are inside it.
	[Fact]
	public async Task SkippedAndMissedDueTimes_AreCountedAndLogged()
	{
		WorkflowScheduleClaim late = WithInput(Doubles.Claim("nightly"));
		late = late with { RunningInstanceIds = ["earlier"], Schedule = late.Schedule with { NextDueAt = late.Now.AddHours(-2).AddSeconds(-5) } };

		Observed observed = await RunAsync(new Doubles.ScriptedScheduleStore(late));

		Assert.Equal([(ROUNDS, 1L, "workflow.outcome=completed"), (SKIPPED, 6L, ""), (MISSED, 7L, "")], observed.Measurements);
		Assert.Contains(observed.Logs, entry => entry.Level == LogLevel.Information && entry.Message.Contains("'nightly'", StringComparison.Ordinal) && entry.Message.Contains('6', StringComparison.Ordinal));
		Assert.Contains(observed.Logs, entry => entry.Level == LogLevel.Warning && entry.Message.Contains("'nightly'", StringComparison.Ordinal) && entry.Message.Contains('7', StringComparison.Ordinal));
		Assert.All(observed.Logs, entry => Assert.DoesNotContain("do-not-show-this", entry.Message, StringComparison.Ordinal));
	}

	[Fact]
	public async Task ARoundThatCouldNotBeEvaluated_IsCountedAsSuch()
	{
		WorkflowScheduleClaim broken = Doubles.Claim("broken");
		broken = broken with { Schedule = broken.Schedule with { Definition = broken.Schedule.Definition with { TimeZoneId = "Nowhere/Town" } } };

		Observed observed = await RunAsync(new Doubles.ScriptedScheduleStore(WithInput(broken)));

		Assert.Equal([(ROUNDS, 1L, "workflow.outcome=evaluation_failed")], observed.Measurements);
		Assert.Equal(LogLevel.Warning, Assert.Single(observed.Logs).Level);
	}

	// Nothing of a round whose lease was lost has happened, so none of its starts is counted.
	[Fact]
	public async Task ALostLease_IsCountedAndLogged()
	{
		Observed observed = await RunAsync(new Doubles.ScriptedScheduleStore(Doubles.Claim("nightly")) { LeaseHolds = false });

		Assert.Equal([(ROUNDS, 1L, "workflow.outcome=lease_lost")], observed.Measurements);
		(LogLevel level, string message, _) = Assert.Single(observed.Logs);
		Assert.Equal(LogLevel.Information, level);
		Assert.Contains("'nightly'", message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task AFailedStoreCall_IsCountedAndNamesTheScheduleWhenThereIsOne(bool theClaimFails)
	{
		Doubles.ScriptedScheduleStore store = new(Doubles.Claim("nightly"));
		InvalidOperationException failure = new("the database is away");
		if (theClaimFails)
		{
			store.ClaimFailure = failure;
		}
		else
		{
			store.CompletionFailure = failure;
		}

		Observed observed = await RunAsync(store);

		Assert.Equal([(ROUNDS, 1L, "workflow.outcome=store_failed")], observed.Measurements);
		(LogLevel level, string message, Exception? exception) = Assert.Single(observed.Logs);
		Assert.Equal(LogLevel.Warning, level);
		Assert.Same(failure, exception);
		Assert.Equal(!theClaimFails, message.Contains("'nightly'", StringComparison.Ordinal));
	}

	[Fact]
	public async Task ALookThatFindsNothing_IsNeitherCountedNorLogged()
	{
		Observed observed = await RunAsync(new Doubles.ScriptedScheduleStore());

		Assert.Empty(observed.Measurements);
		Assert.Empty(observed.Logs);
	}

	[Fact]
	public async Task AddWorkflowScheduler_CountsOnTheEngineMeterOfTheHost()
	{
		using RecordingMeterFactory meters = new();
		Doubles.SteppedTimeProvider time = new();
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(time).AddSingleton<IMeterFactory>(meters).AddSingleton<IWorkflowStore>(new Doubles.ScriptedScheduleStore(Doubles.Claim("nightly")));
		_ = services.AddWorkflowScheduler();
		await using ServiceProvider provider = services.BuildServiceProvider();
		IHostedService scheduler = Assert.Single(provider.GetServices<IHostedService>());

		await scheduler.StartAsync(Ct);
		await time.WaitForDelayAsync();
		await scheduler.StopAsync(Ct);

		Assert.Equal("GoldBull.Workflow.Engine", meters.Meter?.Name);
		Assert.Contains(meters.Measurements, measurement => measurement.Name == STARTS);
	}

	// A claim whose definition holds an input and a tag, neither of which may be shown.
	private static WorkflowScheduleClaim WithInput(WorkflowScheduleClaim claim) => claim with
	{
		Schedule = claim.Schedule with { Definition = claim.Schedule.Definition with { Input = INPUT, Tags = new Dictionary<string, string> { ["secret"] = "do-not-show-this" } } },
	};

	// One look of a scheduler, up to the point where it waits for the next.
	private static async Task<Observed> RunAsync(Doubles.ScriptedScheduleStore store)
	{
		using Meter meter = new("GoldBull.Workflow.Tests.Scheduler");
		using MeterListener listener = Listen(meter, out ConcurrentQueue<(string Name, long Value, string Tags)> measurements);
		Doubles.RecordingLogger logger = new();
		Doubles.SteppedTimeProvider time = new();
		using WorkflowSchedulerHostedService service = new(store, new WorkflowSchedulerOptions(), time, logger) { Meter = meter };

		await service.StartAsync(Ct).ConfigureAwait(false);
		await time.WaitForDelayAsync().ConfigureAwait(false);
		await service.StopAsync(Ct).ConfigureAwait(false);

		return new Observed([.. measurements], [.. logger.Entries]);
	}

	private static MeterListener Listen(Meter meter, out ConcurrentQueue<(string Name, long Value, string Tags)> measurements)
	{
		ConcurrentQueue<(string Name, long Value, string Tags)> recorded = new();
		MeterListener listener = new()
		{
			// By instance: other tests publish meters of their own at the same time.
			InstrumentPublished = (instrument, publishing) =>
			{
				if (ReferenceEquals(instrument.Meter, meter))
				{
					publishing.EnableMeasurementEvents(instrument);
				}
			},
		};
		listener.SetMeasurementEventCallback<long>((instrument, value, tags, _)
			=> recorded.Enqueue((instrument.Name, value, string.Join(';', tags.ToArray().Select(static tag => $"{tag.Key}={tag.Value}")))));
		listener.Start();
		measurements = recorded;
		return listener;
	}

	private sealed record Observed(
		IReadOnlyList<(string Name, long Value, string Tags)> Measurements,
		IReadOnlyList<(LogLevel Level, string Message, Exception? Exception)> Logs);

	/// <summary>A meter factory that keeps the meter it made and what that meter counted.</summary>
	private sealed class RecordingMeterFactory : IMeterFactory
	{
		private MeterListener? _listener;
		private ConcurrentQueue<(string Name, long Value, string Tags)> _measurements = new();

		public Meter? Meter { get; private set; }

		public IEnumerable<(string Name, long Value, string Tags)> Measurements => _measurements;

		public Meter Create(MeterOptions options)
		{
			ArgumentNullException.ThrowIfNull(options);
			Meter = new Meter(options.Name, options.Version);
			_listener = Listen(Meter, out _measurements);
			return Meter;
		}

		public void Dispose()
		{
			_listener?.Dispose();
			Meter?.Dispose();
		}
	}
}
