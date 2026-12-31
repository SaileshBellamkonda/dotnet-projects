// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.TestKit.Logging;
using GoldBull.Ssh.TestKit.Time;

namespace GoldBull.Ssh.Protocol.Middleware;

/// <summary>Proves that the runner runs middleware in order and fails closed.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SshPipelineTests
{
	private static readonly TimeSpan _limit = TimeSpan.FromSeconds(30);

	private readonly List<string> _ran = [];
	private readonly ManualTimeProvider _time = new();
	private readonly RecordingLogger _logger = new();
	private readonly Request _request = new();

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <summary>Verifies the order of entry and of leaving.</summary>
	[Fact, Trait("Case", "TC-MWREG-001")]
	public async Task RunAsync_WithMiddleware_ShouldEnterThemInOrderAndLeaveThemInReverse()
	{
		// Arrange
		SshMiddlewarePipeline<Request> pipeline = Compose(Passing("a"), Passing("b"), Passing("c"));

		// Act
		SshMiddlewareResult result = await pipeline.RunAsync(_request, Terminal, cancellationToken: Token);

		// Assert
		Assert.Equal(new SshMiddlewareResult(SshMiddlewareOutcome.Allowed), result);
		Assert.Equal(["a", "b", "c", "end", "/c", "/b", "/a"], _ran);
		Assert.Equal(["a", "b", "c"], pipeline.Names);
	}

	/// <summary>Verifies that a pipeline without middleware runs what follows it.</summary>
	[Fact, Trait("Case", "TC-MWREG-002")]
	public async Task RunAsync_WithoutMiddleware_ShouldRunWhatFollows()
	{
		// Arrange
		SshMiddlewarePipeline<Request> pipeline = Compose();

		// Act
		SshMiddlewareResult result = await pipeline.RunAsync(_request, Terminal, cancellationToken: Token);

		// Assert
		Assert.True(pipeline.IsEmpty);
		Assert.Equal(SshMiddlewareOutcome.Allowed, result.Outcome);
		Assert.Equal(["end"], _ran);
	}

	/// <summary>Verifies that not calling next refuses.</summary>
	[Fact, Trait("Case", "TC-MWREG-006")]
	public async Task RunAsync_WhenNextIsNotCalled_ShouldRefuse()
	{
		// Arrange
		SshMiddlewarePipeline<Request> pipeline = Compose(Step("a", static (_, _, _) => ValueTask.CompletedTask), Passing("b"));

		// Act
		SshMiddlewareResult result = await pipeline.RunAsync(_request, Terminal, cancellationToken: Token);

		// Assert
		Assert.Equal(new SshMiddlewareResult(SshMiddlewareOutcome.Refused, "a"), result);
		Assert.Empty(_ran);
	}

	/// <summary>Verifies that a throw before next refuses and stays in the pipeline.</summary>
	[Fact, Trait("Case", "TC-MWREG-007")]
	public async Task RunAsync_WhenAMiddlewareThrowsBeforeNext_ShouldRefuse()
	{
		// Arrange
		SshMiddlewarePipeline<Request> pipeline = Compose(
			Passing("a"),
			Step("b", static (_, _, _) => throw new InvalidOperationException("secret")));

		// Act
		SshMiddlewareResult result = await pipeline.RunAsync(_request, Terminal, cancellationToken: Token);

		// Assert
		Assert.Equal(new SshMiddlewareResult(SshMiddlewareOutcome.Refused, "b"), result);
		Assert.Equal(["a", "/a"], _ran);
		Assert.Contains("InvalidOperationException", _logger.Text, StringComparison.Ordinal);
		Assert.DoesNotContain("secret", _logger.Text, StringComparison.Ordinal);
	}

	/// <summary>Verifies that next takes no context but the one the middleware was given.</summary>
	[Fact, Trait("Case", "TC-MWREG-007")]
	public async Task RunAsync_WhenNextIsGivenAnotherContext_ShouldRefuse()
	{
		// Arrange
		SshMiddlewarePipeline<Request> pipeline = Compose(Step("a", static (_, next, token) => next(new Request(), token)));

		// Act
		SshMiddlewareResult result = await pipeline.RunAsync(_request, Terminal, cancellationToken: Token);

		// Assert
		Assert.Equal(SshMiddlewareOutcome.Refused, result.Outcome);
		Assert.Empty(_ran);
	}

	/// <summary>Verifies that returning before next completes refuses, and that what waits cannot go on.</summary>
	[Fact, Trait("Case", "TC-MWREG-008")]
	public async Task RunAsync_WhenAMiddlewareReturnsWithoutAwaitingNext_ShouldRefuse()
	{
		// Arrange
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource<Exception> refused = new(TaskCreationOptions.RunContinuationsAsynchronously);
		SshMiddlewarePipeline<Request> pipeline = Compose(
			Step("a", static (context, next, token) =>
			{
				_ = next(context, token).AsTask();

				return ValueTask.CompletedTask;
			}),
			Step("b", async (context, next, token) =>
			{
				await release.Task;
				refused.SetResult(await Assert.ThrowsAsync<InvalidOperationException>(() => next(context, token).AsTask()));
			}));

		// Act
		SshMiddlewareResult result = await pipeline.RunAsync(_request, Terminal, cancellationToken: Token);
		release.SetResult();
		_ = await refused.Task;

		// Assert
		Assert.Equal(new SshMiddlewareResult(SshMiddlewareOutcome.Refused, "a"), result);
		Assert.Empty(_ran);
	}

	/// <summary>Verifies that a middleware that ignores its token is given up at the limit.</summary>
	[Fact, Trait("Case", "TC-MWREG-009")]
	public async Task RunAsync_WhenTheTimeLimitPasses_ShouldRefuseAMiddlewareThatIgnoresItsToken()
	{
		// Arrange
		SshMiddlewarePipeline<Request> pipeline = Compose(Step("a", static (_, _, _) => Never(CancellationToken.None)));
		Task<SshMiddlewareResult> run = pipeline.RunAsync(_request, Terminal, _limit, Token).AsTask();

		// Act
		_time.Advance(_limit);
		SshMiddlewareResult result = await run;

		// Assert
		Assert.Equal(new SshMiddlewareResult(SshMiddlewareOutcome.Refused, "a", TimedOut: true), result);
		Assert.Empty(_ran);
	}

	/// <summary>Verifies that a middleware that observes its token at the limit refuses too.</summary>
	[Fact, Trait("Case", "TC-MWREG-009")]
	public async Task RunAsync_WhenTheTimeLimitPasses_ShouldRefuseAMiddlewareThatObservesItsToken()
	{
		// Arrange
		SshMiddlewarePipeline<Request> pipeline = Compose(Step("a", async (_, _, token) => await Task.Delay(Timeout.InfiniteTimeSpan, token)));
		Task<SshMiddlewareResult> run = pipeline.RunAsync(_request, Terminal, _limit, Token).AsTask();

		// Act
		_time.Advance(_limit);
		SshMiddlewareResult result = await run;

		// Assert
		Assert.Equal(new SshMiddlewareResult(SshMiddlewareOutcome.Refused, "a", TimedOut: true), result);
	}

	/// <summary>Verifies that what follows does not start past the limit, though the timer has not fired yet.</summary>
	[Fact, Trait("Case", "TC-MWREG-009")]
	public async Task RunAsync_WhenTheLimitPassedBeforeTheTimerFired_ShouldRefuse()
	{
		// Arrange
		LateTimerClock clock = new();
		SshMiddlewarePipeline<Request> pipeline = new(
			[
				Step("a", async (context, next, token) =>
				{
					clock.Pass(_limit);
					await next(context, token);
				}),
			],
			clock,
			_logger);

		// Act
		SshMiddlewareResult result = await pipeline.RunAsync(_request, Terminal, _limit, Token);

		// Assert
		Assert.Equal(new SshMiddlewareResult(SshMiddlewareOutcome.Refused, "a", TimedOut: true), result);
		Assert.Empty(_ran);
	}

	/// <summary>Verifies that cancelling the token passed on refuses, and that later middleware see it.</summary>
	[Theory, Trait("Case", "TC-MWREG-029")]
	[InlineData(true)]
	[InlineData(false)]
	public async Task RunAsync_WhenAMiddlewareCancelsTheTokenItPassedOn_ShouldRefuse(bool ownToken)
	{
		// Arrange
		using CancellationTokenSource own = new();
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		bool seen = false;
		SshMiddlewarePipeline<Request> pipeline = Compose(
			Step("a", async (context, next, _) =>
			{
				Task rest = next(context, own.Token).AsTask();
				await own.CancelAsync();
				release.SetResult();
				await rest;
			}),
			Step("b", async (context, next, token) =>
			{
				await release.Task;
				seen = token.IsCancellationRequested;
				await next(context, ownToken ? token : CancellationToken.None);
			}));

		// Act
		SshMiddlewareResult result = await pipeline.RunAsync(_request, Terminal, cancellationToken: Token);

		// Assert
		Assert.True(seen);
		Assert.Equal(SshMiddlewareOutcome.Refused, result.Outcome);
		Assert.Empty(_ran);
	}

	/// <summary>Verifies that the time what follows takes does not count.</summary>
	[Fact, Trait("Case", "TC-MWREG-010")]
	public async Task RunAsync_WhenWhatFollowsIsSlow_ShouldAllow()
	{
		// Arrange
		TaskCompletionSource answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
		SshMiddlewarePipeline<Request> pipeline = Compose(Passing("a"));
		Task<SshMiddlewareResult> run = pipeline.RunAsync(_request, (_, _) => new ValueTask(answer.Task), _limit, Token).AsTask();

		// Act
		_time.Advance(_limit * 10);
		bool waited = !run.IsCompleted;
		answer.SetResult();
		SshMiddlewareResult result = await run;

		// Assert
		Assert.True(waited);
		Assert.Equal(SshMiddlewareOutcome.Allowed, result.Outcome);
	}

	/// <summary>Verifies that a middleware that hangs after next does not hold the run, which stays allowed.</summary>
	[Fact, Trait("Case", "TC-MWREG-010")]
	public async Task RunAsync_WhenAMiddlewareHangsAfterNext_ShouldAllowAtTheLimit()
	{
		// Arrange
		SshMiddlewarePipeline<Request> pipeline = Compose(Step("a", static async (context, next, token) =>
		{
			await next(context, token);
			await Never(CancellationToken.None);
		}));
		Task<SshMiddlewareResult> run = pipeline.RunAsync(_request, Terminal, _limit, Token).AsTask();

		// Act
		await Waiting(() => _time.UntilNextTimer is not null && _ran.Count == 1, Token);
		_time.Advance(_limit);
		SshMiddlewareResult result = await run;

		// Assert
		Assert.Equal(new SshMiddlewareResult(SshMiddlewareOutcome.Allowed), result);
		Assert.Contains("time limit", _logger.Text, StringComparison.Ordinal);
	}

	/// <summary>Verifies that next is dead after a time limit.</summary>
	[Fact, Trait("Case", "TC-MWREG-011")]
	public async Task RunAsync_WhenTimedOut_ShouldLeaveNextDead()
	{
		// Arrange
		SshMiddlewareNext<Request>? kept = null;
		SshMiddlewarePipeline<Request> pipeline = Compose(Step("a", (_, next, _) =>
		{
			kept = next;

			return Never(CancellationToken.None);
		}));
		Task<SshMiddlewareResult> run = pipeline.RunAsync(_request, Terminal, _limit, Token).AsTask();
		_time.Advance(_limit);
		_ = await run;

		SshMiddlewareNext<Request> next = Assert.IsType<SshMiddlewareNext<Request>>(kept);

		// Act
		Task Call(CancellationToken cancellationToken = default) => next(_request, cancellationToken).AsTask();

		// Assert
		await Assert.ThrowsAsync<InvalidOperationException>(() => Call(Token));
		Assert.Empty(_ran);
	}

	/// <summary>Verifies that a second call of next throws and runs nothing.</summary>
	[Fact, Trait("Case", "TC-MWREG-012")]
	public async Task RunAsync_WhenNextIsCalledTwice_ShouldThrowFromTheSecondCall()
	{
		// Arrange
		Exception? second = null;
		SshMiddlewarePipeline<Request> pipeline = Compose(Step("a", async (context, next, token) =>
		{
			await next(context, token);
			second = await Assert.ThrowsAsync<InvalidOperationException>(() => next(context, token).AsTask());
		}));

		// Act
		SshMiddlewareResult result = await pipeline.RunAsync(_request, Terminal, cancellationToken: Token);

		// Assert
		Assert.NotNull(second);
		Assert.Equal(SshMiddlewareOutcome.Allowed, result.Outcome);
		Assert.Equal(["end"], _ran);
	}

	/// <summary>Verifies that a throw after next is logged and changes nothing.</summary>
	[Fact, Trait("Case", "TC-MWREG-013")]
	public async Task RunAsync_WhenAMiddlewareThrowsAfterNext_ShouldAllowAndLog()
	{
		// Arrange
		SshMiddlewarePipeline<Request> pipeline = Compose(Step("a", static async (context, next, token) =>
		{
			await next(context, token);

			throw new NotSupportedException("secret");
		}));

		// Act
		SshMiddlewareResult result = await pipeline.RunAsync(_request, Terminal, cancellationToken: Token);

		// Assert
		Assert.Equal(SshMiddlewareOutcome.Allowed, result.Outcome);
		Assert.Contains("NotSupportedException", _logger.Text, StringComparison.Ordinal);
		Assert.DoesNotContain("secret", _logger.Text, StringComparison.Ordinal);
	}

	/// <summary>Verifies that what follows the pipeline fails the run even when a middleware catches its failure.</summary>
	[Fact, Trait("Case", "TC-MWREG-013")]
	public async Task RunAsync_WhenWhatFollowsThrowsAndAMiddlewareCatchesIt_ShouldThrow()
	{
		// Arrange
		SshMiddlewarePipeline<Request> pipeline = Compose(Step("a", static async (context, next, token) =>
			_ = await Assert.ThrowsAsync<TimeoutException>(() => next(context, token).AsTask())));

		// Act
		Task<SshMiddlewareResult> run = pipeline.RunAsync(_request, static (_, _) => throw new TimeoutException(), cancellationToken: Token).AsTask();

		// Assert
		await Assert.ThrowsAsync<TimeoutException>(() => run);
	}

	/// <summary>Verifies that a caller that gives up does not wait for a middleware that ignores its token.</summary>
	[Fact, Trait("Case", "TC-MWREG-014")]
	public async Task RunAsync_WhenTheCallerGivesUp_ShouldNotWaitForTheMiddleware()
	{
		// Arrange
		using CancellationTokenSource caller = new();
		SshMiddlewarePipeline<Request> pipeline = Compose(Step("a", static (_, _, _) => Never(CancellationToken.None)));
		Task<SshMiddlewareResult> run = pipeline.RunAsync(_request, Terminal, cancellationToken: caller.Token).AsTask();

		// Act
		await caller.CancelAsync();

		// Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
		Assert.Empty(_ran);
	}

	/// <summary>Verifies that the items of a connection reach later middleware and no other connection.</summary>
	[Fact, Trait("Case", "TC-MWREG-015")]
	public async Task RunAsync_WithItems_ShouldKeepThemToTheirConnection()
	{
		// Arrange
		int seen = 0;
		SshMiddlewarePipeline<Request> pipeline = Compose(
			Step("a", static async (context, next, token) =>
			{
				_ = Parallel.For(0, 100, number => context.Items.Set(number, number));
				await next(context, token);
			}),
			Step("b", async (context, next, token) =>
			{
				seen = Enumerable.Range(0, 100).Count(number => context.Items.TryGetValue(number, out object? value) && Equals(value, number));
				await next(context, token);
			}));
		Request other = new();

		// Act
		_ = await pipeline.RunAsync(_request, Terminal, cancellationToken: Token);

		// Assert
		Assert.Equal(100, seen);
		Assert.False(other.Items.TryGetValue(0, out _));
	}

	private static ValueTask Never(CancellationToken cancellationToken = default) => new(new TaskCompletionSource().Task.WaitAsync(cancellationToken));

	private static async Task Waiting(Func<bool> condition, CancellationToken cancellationToken = default)
	{
		while (!condition())
		{
			await Task.Delay(1, cancellationToken);
		}
	}

	private static SshMiddlewareStep<Request> Step(string name, Func<Request, SshMiddlewareNext<Request>, CancellationToken, ValueTask> invoke) =>
		new(name, invoke);

	private SshMiddlewareStep<Request> Passing(string name) => Step(name, async (context, next, token) =>
	{
		_ran.Add(name);
		await next(context, token);
		_ran.Add("/" + name);
	});

	private SshMiddlewarePipeline<Request> Compose(params SshMiddlewareStep<Request>[] steps) => new(steps, _time, _logger);

	private ValueTask Terminal(Request context, CancellationToken cancellationToken)
	{
		_ran.Add("end");

		return ValueTask.CompletedTask;
	}

	// Its time passes and its timers never fire, as a timer that is late does not yet.
	private sealed class LateTimerClock : TimeProvider
	{
		private long _now;

		public override long TimestampFrequency => TimeSpan.TicksPerSecond;

		public override long GetTimestamp() => _now;

		public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => new Unfired();

		public void Pass(TimeSpan time) => _now += time.Ticks;

		private sealed class Unfired : ITimer
		{
			public bool Change(TimeSpan dueTime, TimeSpan period) => true;

			public void Dispose()
			{
			}

			public ValueTask DisposeAsync() => ValueTask.CompletedTask;
		}
	}

	private sealed class Request
	{
		public SshMiddlewareItems Items { get; } = new();
	}
}
