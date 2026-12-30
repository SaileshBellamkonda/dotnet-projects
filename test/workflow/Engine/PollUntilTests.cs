// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Testing;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Durable polling in a running worker whose clock skips over timers. The expected times follow from the options: the wait grows by the backoff up to
/// the cap, the last one is cut to the timeout, and no more checks are made than the attempt limit allows.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PollUntilTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task PollUntilAsync_OperationThatIsDoneAtOnce_ChecksOnceAndWaitsNot()
	{
		PollRun result = await RunAsync(new PollRequest { DoneAfter = 1 }).ConfigureAwait(true);

		Assert.Equal("done", result.Outcome);
		Assert.Equal([0], result.CheckedAt);
	}

	[Fact]
	public async Task PollUntilAsync_WaitsLongerAfterEachCheck_UpToTheCap()
	{
		PollRun result = await RunAsync(new PollRequest { DoneAfter = 5, MaxInterval = 40 }).ConfigureAwait(true);

		Assert.Equal("done", result.Outcome);
		Assert.Equal([0, 10, 30, 70, 110], result.CheckedAt);
	}

	[Fact]
	public async Task PollUntilAsync_WithASuggestedDelay_WaitsThatLong()
	{
		PollRun result = await RunAsync(new PollRequest { DoneAfter = 4, Suggested = 7 }).ConfigureAwait(true);

		Assert.Equal([0, 7, 14, 21], result.CheckedAt);
	}

	[Fact]
	public async Task PollUntilAsync_PastTheTimeout_FailsAndNamesTheOperation()
	{
		PollRun result = await RunAsync(new PollRequest { DoneAfter = 100, Timeout = 25 }).ConfigureAwait(true);

		Assert.Equal(nameof(TimeoutException), result.Outcome);
		Assert.Contains("deploy of app-1", result.Message, StringComparison.Ordinal);
		Assert.Equal([0, 10, 25], result.CheckedAt);
	}

	[Fact]
	public async Task PollUntilAsync_PastTheAttemptLimit_FailsAndNamesTheOperation()
	{
		PollRun result = await RunAsync(new PollRequest { DoneAfter = 100, MaxAttempts = 3 }).ConfigureAwait(true);

		Assert.Equal(nameof(TimeoutException), result.Outcome);
		Assert.Contains("deploy of app-1", result.Message, StringComparison.Ordinal);
		Assert.Equal([0, 10, 30], result.CheckedAt);
	}

	[Fact]
	public async Task PollUntilAsync_CanceledWhileItWaits_EndsWithoutAnotherCheck()
	{
		PollRun result = await RunAsync(new PollRequest { DoneAfter = 100, CancelAfter = 15 }).ConfigureAwait(true);

		Assert.Equal("canceled", result.Outcome);
		Assert.Equal([0, 10], result.CheckedAt);
	}

	[Theory]
	[InlineData(0, 40, 2, 100, 3)]
	[InlineData(10, 5, 2, 100, 3)]
	[InlineData(10, 40, 0.5, 100, 3)]
	[InlineData(10, 40, 2, 0, 3)]
	[InlineData(10, 40, 2, 100, 0)]
	public async Task PollUntilAsync_WithOptionsOutOfRange_RefusesBeforeTheFirstCheck(int interval, int cap, double backoff, int timeout, int attempts)
	{
		PollRun result = await RunAsync(new PollRequest
		{
			DoneAfter = 1,
			Interval = interval,
			MaxInterval = cap,
			Backoff = backoff,
			Timeout = timeout,
			MaxAttempts = attempts,
		}).ConfigureAwait(true);

		Assert.Equal(nameof(ArgumentOutOfRangeException), result.Outcome);
		Assert.Empty(result.CheckedAt);
	}

	// The history of a run with timers, a check on every turn and the cut last wait must replay the same way
	[Theory]
	[InlineData(5, 3600)]
	[InlineData(100, 25)]
	public async Task PollUntilAsync_ReplaysTheHistoryItRecorded(int doneAfter, int timeout)
	{
		WorkflowTestEnvironment environment = await WorkflowTestEnvironment.StartAsync(Register, cancellationToken: Ct).ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			WorkflowInstanceId instance = await environment.Client
				.StartWorkflowAsync("Poll", "1", new PollRequest { DoneAfter = doneAfter, Timeout = timeout }, Ct)
				.ConfigureAwait(true);
			WorkflowSnapshot state = await environment.WaitForCompletionAsync(instance.InstanceId, Ct).ConfigureAwait(true);
			WorkflowHistory history = await environment.ExportHistoryAsync(instance.InstanceId, Ct).ConfigureAwait(true);

			WorkflowReplayResult result = new WorkflowReplayer(Register).Replay(history);

			Assert.Equal(WorkflowStatus.Completed, state.Status);
			Assert.Equal(WorkflowReplayOutcome.Replayed, result.Outcome);
		}
	}

	private static async Task<PollRun> RunAsync(PollRequest request)
	{
		WorkflowTestEnvironment environment = await WorkflowTestEnvironment.StartAsync(Register, cancellationToken: Ct).ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			return (await environment.RunAsync<PollRun>("Poll", "1", request, Ct).ConfigureAwait(true))!;
		}
	}

	private static void Register(IWorkflowWorkerBuilder builder)
	{
		builder.Services.AddSingleton<IPollSteps>(new PollSteps());
		_ = builder
			.AddWorkflow(static _ => new PollWorkflow(), "Poll", "1")
			.AddAnnotatedStepsFromInterface<IPollSteps>();
	}

	internal interface IPollSteps
	{
		[Step(Name = "PollState", Version = "1")]
		Task<PollState> ReadAsync(PollState previous);
	}

	private sealed class PollSteps : IPollSteps
	{
		public Task<PollState> ReadAsync(PollState previous) => Task.FromResult(previous with { Checks = previous.Checks + 1 });
	}

	internal sealed record PollState : BaseInput
	{
		public int Checks { get; init; }
	}

	internal sealed record PollRequest : BaseInput
	{
		public int DoneAfter { get; init; }

		public int Interval { get; init; } = 10;

		public int MaxInterval { get; init; } = 300;

		public double Backoff { get; init; } = 2;

		public int Timeout { get; init; } = 3600;

		public int MaxAttempts { get; init; } = 500;

		public int Suggested { get; init; }

		public int CancelAfter { get; init; }
	}

	internal sealed record PollRun : BaseResult
	{
		public string Outcome { get; init; } = string.Empty;

		public string Message { get; init; } = string.Empty;

		public IReadOnlyList<int> CheckedAt { get; init; } = [];
	}

	private sealed class PollWorkflow : WorkflowBase<PollRequest, PollRun>
	{
		protected override async Task<PollRun> ExecuteAsync(WorkflowRunContext context, PollRequest input)
		{
			IPollSteps steps = context.CreateClient<IPollSteps>();
			DateTime start = context.CurrentUtcDateTime;
			List<int> checkedAt = [];
			PollState state = new();
			using CancellationTokenSource cancel = new();
			PollOptions options = new()
			{
				Interval = TimeSpan.FromSeconds(input.Interval),
				MaxInterval = TimeSpan.FromSeconds(input.MaxInterval),
				Backoff = input.Backoff,
				Timeout = TimeSpan.FromSeconds(input.Timeout),
				MaxAttempts = input.MaxAttempts,
			};

			try
			{
				Task<PollState> polled = context.PollUntilAsync(
					"deploy of app-1",
					async () =>
					{
						checkedAt.Add((int)Math.Round((context.CurrentUtcDateTime - start).TotalSeconds));
						state = await steps.ReadAsync(state).ConfigureAwait(true);
						return state;
					},
					read => read.Checks >= input.DoneAfter,
					options,
					_ => input.Suggested > 0 ? TimeSpan.FromSeconds(input.Suggested) : null,
					cancel.Token);

				if (input.CancelAfter > 0)
				{
					_ = await context.CreateTimer(start.AddSeconds(input.CancelAfter), true).ConfigureAwait(true);

					// CancelAsync would run the callbacks off the thread that replays the workflow
#pragma warning disable CA1849
					cancel.Cancel();
#pragma warning restore CA1849
				}

				_ = await polled.ConfigureAwait(true);
				return new PollRun { Outcome = "done", CheckedAt = checkedAt };
			}
			catch (OperationCanceledException)
			{
				return new PollRun { Outcome = "canceled", CheckedAt = checkedAt };
			}
			catch (Exception exception) when (exception is TimeoutException or ArgumentOutOfRangeException)
			{
				return new PollRun { Outcome = exception.GetType().Name, Message = exception.Message, CheckedAt = checkedAt };
			}
		}
	}
}
