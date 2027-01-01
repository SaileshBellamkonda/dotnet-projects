// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.Ssh.Protocol.Middleware;

// The state of one run. The request is dead once it is refused; what follows the pipeline then never starts.
// Specification: none (GoldBull design).
public sealed partial class SshMiddlewarePipeline<TContext>
{
	private sealed class Run(
		SshMiddlewarePipeline<TContext> pipeline,
		TContext context,
		SshMiddlewareNext<TContext> terminal)
	{
		private readonly Lock _gate = new();

		// Completes when the caller gives up or the time limit passes.
		private readonly TaskCompletionSource _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);

		private CancellationToken _caller;
		private CancellationTokenSource? _abandon;
		private ITimer? _timer;
		private TimeSpan _remaining;
		private long _since;
		private Task? _terminal;
		private Exception? _terminalFailure;
		private string? _deepest;
		private string? _refusedBy;
		private bool _dead;
		private bool _expired;
		private bool _paused;
		private bool _over;

		public async ValueTask<SshMiddlewareResult> ExecuteAsync(TimeSpan? timeLimit, CancellationToken cancellationToken = default)
		{
			_caller = cancellationToken;
			_caller.ThrowIfCancellationRequested();
			using CancellationTokenSource abandon = CancellationTokenSource.CreateLinkedTokenSource(_caller);
			_abandon = abandon;
			await using ConfiguredAsyncDisposable given = _caller.UnsafeRegister(static state => ((Run)state!)._stopped.TrySetResult(), this)
				.ConfigureAwait(false);

			if (timeLimit is TimeSpan limit)
			{
				_remaining = limit;
				_since = pipeline._time.GetTimestamp();
				_timer = pipeline._time.CreateTimer(static state => ((Run)state!).Expire(), this, limit, Timeout.InfiniteTimeSpan);
			}

			try
			{
				Task chain = InvokeAsync(0, abandon.Token);
				_ = await Task.WhenAny(chain, _stopped.Task).ConfigureAwait(false);

				Task? running;

				lock (_gate)
				{
					running = _terminal;
					_dead |= running is null;
				}

				if (running is null)
				{
					Forget(chain);
					_caller.ThrowIfCancellationRequested();

					return Refusal();
				}

				// What has started is waited for, whoever gave up: it holds the token of the caller itself.
				_ = await Task.WhenAny(running).ConfigureAwait(false);

				if (!chain.IsCompleted)
				{
					_ = await Task.WhenAny(chain, _stopped.Task).ConfigureAwait(false);

					if (!chain.IsCompleted)
					{
						Forget(chain);
						ReportTimeout();
					}
				}

				await running.ConfigureAwait(false);

				return new SshMiddlewareResult(SshMiddlewareOutcome.Allowed);
			}
			finally
			{
				lock (_gate)
				{
					_over = true;
					_dead = true;
				}

				// It waits for a callback that runs, which cancels the source that is disposed after it.
				if (_timer is not null)
				{
					await _timer.DisposeAsync().ConfigureAwait(false);
				}
			}
		}

		private static void Forget(Task chain) =>
			_ = chain.ContinueWith(
				static task => _ = task.Exception,
				CancellationToken.None,
				TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
				TaskScheduler.Default);

		private SshMiddlewareResult Refusal()
		{
			ReportTimeout();

			return new SshMiddlewareResult(SshMiddlewareOutcome.Refused, _refusedBy ?? _deepest, _expired);
		}

		private void ReportTimeout()
		{
			if (_expired && (_refusedBy ?? _deepest) is string name)
			{
				SshMiddlewareLog.TimedOut(pipeline._logger, name);
			}
		}

		private void Expire()
		{
			lock (_gate)
			{
				if (_over || _paused)
				{
					return;
				}

				_expired = true;
				_dead |= _terminal is null;
			}

			GiveUp();
		}

		private void GiveUp()
		{
			_ = _stopped.TrySetResult();

			try
			{
				_abandon!.Cancel();
			}
			catch (AggregateException exception)
			{
				// A callback of a middleware threw; on the thread of a timer it would end the process.
				SshMiddlewareLog.FailedBeforeNext(pipeline._logger, _deepest ?? string.Empty, exception.GetType().Name);
			}
		}

		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Any failure of a middleware refuses the request.")]
		private async Task InvokeAsync(int index, CancellationToken cancellationToken = default)
		{
			if (index == pipeline._steps.Length)
			{
				await TerminalAsync(cancellationToken).ConfigureAwait(false);

				return;
			}

			SshMiddlewareStep<TContext> step = pipeline._steps[index];
			Link link = new(this, index, cancellationToken);
			_deepest = step.Name;

			try
			{
				await step.Invoke(context, link.NextAsync, cancellationToken).ConfigureAwait(false);
				Leave(step.Name, link, null);
			}
			catch (Exception exception)
			{
				Leave(step.Name, link, exception);

				if (ReferenceEquals(exception, _terminalFailure))
				{
					throw;
				}
			}
		}

		// A middleware passed a token of its own on: later ones see it cancelled too, and it refuses once cancelled.
		private async Task InvokeLinkedAsync(int from, CancellationToken inherited, CancellationToken cancellationToken = default)
		{
			using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(inherited, cancellationToken);
			await InvokeAsync(from + 1, linked.Token).ConfigureAwait(false);

			lock (_gate)
			{
				if (_terminal is null && cancellationToken.IsCancellationRequested)
				{
					_refusedBy ??= pipeline._steps[from].Name;
					_dead = true;
				}
			}
		}

		private void Leave(string name, Link link, Exception? failure)
		{
			bool passed;

			lock (_gate)
			{
				passed = link.Passed is { IsCompleted: true };

				if (!passed && _terminal is null)
				{
					_refusedBy ??= name;
					_dead = true;
				}
			}

			if (failure is null || ReferenceEquals(failure, _terminalFailure) || (failure is OperationCanceledException && (_expired || _caller.IsCancellationRequested)))
			{
				return;
			}

			if (passed)
			{
				SshMiddlewareLog.FailedAfterNext(pipeline._logger, name, failure.GetType().Name);
			}
			else
			{
				SshMiddlewareLog.FailedBeforeNext(pipeline._logger, name, failure.GetType().Name);
			}
		}

		private async Task TerminalAsync(CancellationToken cancellationToken = default)
		{
			TaskCompletionSource done = new(TaskCreationOptions.RunContinuationsAsynchronously);
			bool late = false;

			lock (_gate)
			{
				if (_dead || cancellationToken.IsCancellationRequested)
				{
					_dead = true;

					return;
				}

				if (_timer is not null)
				{
					// The limit can have passed before the timer has said so.
					_remaining -= pipeline._time.GetElapsedTime(_since);
					late = _remaining <= TimeSpan.Zero;
				}

				if (late)
				{
					_expired = true;
					_dead = true;
				}
				else
				{
					_terminal = done.Task;
					_paused = true;
					_ = _timer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
				}
			}

			if (late)
			{
				GiveUp();

				return;
			}

			try
			{
				await terminal(context, _caller).ConfigureAwait(false);
				done.SetResult();
			}
			catch (Exception exception)
			{
				_terminalFailure = exception;
				done.SetException(exception);

				throw;
			}
			finally
			{
				Resume();
			}
		}

		private void Resume()
		{
			lock (_gate)
			{
				_paused = false;

				if (_timer is not null && !_over)
				{
					_since = pipeline._time.GetTimestamp();
					_ = _timer.Change(_remaining > TimeSpan.Zero ? _remaining : TimeSpan.Zero, Timeout.InfiniteTimeSpan);
				}
			}
		}

		// What one middleware was given as next.
		private sealed class Link(Run run, int index, CancellationToken abandoned)
		{
			private bool _called;

			public Task? Passed { get; private set; }

			public ValueTask NextAsync(TContext passed, CancellationToken cancellationToken = default)
			{
				if (!ReferenceEquals(passed, run.Context))
				{
					throw new ArgumentException("next takes the context the middleware was given.", nameof(passed));
				}

				lock (run._gate)
				{
					if (run._dead)
					{
						throw new InvalidOperationException("The request is refused or over, so next cannot be called any more.");
					}

					if (_called)
					{
						throw new InvalidOperationException("next was already called.");
					}

					_called = true;
				}

				cancellationToken.ThrowIfCancellationRequested();
				Passed = cancellationToken.CanBeCanceled && cancellationToken != abandoned
					? run.InvokeLinkedAsync(index, abandoned, cancellationToken)
					: run.InvokeAsync(index + 1, abandoned);

				return new ValueTask(Passed);
			}
		}

		private TContext Context => context;
	}
}
