// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.ExceptionServices;

namespace GoldBull.AgentDotNet.Concurrency;

/// <summary>
/// Owns the tasks started in one block of code: none of them outlives the call to <c>RunAsync</c> that created the scope.
/// </summary>
/// <remarks>
/// <para>
/// A scope fails when its body or one of its tasks throws. The first failure cancels <see cref="CancellationToken"/>.
/// After every task has ended, <c>RunAsync</c> rethrows the failure, or throws an <see cref="AggregateException"/> when
/// there are several. An <see cref="OperationCanceledException"/> thrown because the scope was cancelled is not a
/// failure. Without a failure, a caller that stopped the scope gets an <see cref="OperationCanceledException"/>, and a
/// passed deadline gives a <see cref="TimeoutException"/>.
/// </para>
/// <para>
/// Cancellation is cooperative, and no task is abandoned: one that ignores the token is still awaited, and delays the
/// return of <c>RunAsync</c>, also a <see cref="TimeoutException"/>, until it ends.
/// </para>
/// </remarks>
public sealed class TaskScope
{
	private static readonly TaskScopeOptions _defaultOptions = new();

	private readonly Lock _gate = new();
	private readonly List<Task> _children = [];
	private readonly CancellationTokenSource _cancellation;
	private readonly List<ExceptionDispatchInfo> _failures = [];
	private Task _cancelling = Task.CompletedTask;
	private bool _isCancelled;
	private bool _hasEnded;

	private TaskScope(CancellationTokenSource cancellation)
	{
		_cancellation = cancellation;
		CancellationToken = cancellation.Token;
	}

	/// <summary>
	/// Gets the token of the scope, cancelled when the scope fails, its caller cancels or its deadline passes.
	/// </summary>
	/// <value>The token that the body and the tasks of the scope observe.</value>
	public CancellationToken CancellationToken { get; }

	/// <summary>
	/// Runs a body in a new scope and waits for every task the scope starts.
	/// </summary>
	/// <param name="body">The code that starts the tasks of the scope.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the body and every task of the scope have ended.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> stopped the body or a task.</exception>
	/// <exception cref="AggregateException">Thrown when the body and the tasks failed more than once.</exception>
	public static Task RunAsync(Func<TaskScope, Task> body, CancellationToken cancellationToken = default) =>
		RunAsync(body, _defaultOptions, cancellationToken);

	/// <summary>
	/// Runs a body in a new scope with settings, and waits for every task the scope starts.
	/// </summary>
	/// <param name="body">The code that starts the tasks of the scope.</param>
	/// <param name="options">The settings of the scope.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the body and every task of the scope have ended.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the deadline is negative, other than <see cref="Timeout.InfiniteTimeSpan"/>, or longer than a timer can measure.</exception>
	/// <exception cref="TimeoutException">Thrown when the deadline passed and nothing else failed.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> stopped the body or a task.</exception>
	/// <exception cref="AggregateException">Thrown when the body and the tasks failed more than once.</exception>
	public static Task RunAsync(Func<TaskScope, Task> body, TaskScopeOptions options, CancellationToken cancellationToken = default)
	{
		if (body is null)
		{
			return Task.FromException(new ArgumentNullException(nameof(body)));
		}

		return RunAsync<bool>(
			async scope =>
			{
				await body(scope).ConfigureAwait(false);
				return true;
			},
			options,
			cancellationToken);
	}

	/// <summary>
	/// Runs a body with a result in a new scope and waits for every task the scope starts.
	/// </summary>
	/// <typeparam name="TResult">The type of the result of the body.</typeparam>
	/// <param name="body">The code that starts the tasks of the scope and produces the result.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result of the body once every task of the scope has ended.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> stopped the body or a task.</exception>
	/// <exception cref="AggregateException">Thrown when the body and the tasks failed more than once.</exception>
	public static Task<TResult> RunAsync<TResult>(Func<TaskScope, Task<TResult>> body, CancellationToken cancellationToken = default) =>
		RunAsync(body, _defaultOptions, cancellationToken);

	/// <summary>
	/// Runs a body with a result in a new scope with settings, and waits for every task the scope starts.
	/// </summary>
	/// <typeparam name="TResult">The type of the result of the body.</typeparam>
	/// <param name="body">The code that starts the tasks of the scope and produces the result.</param>
	/// <param name="options">The settings of the scope.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result of the body once every task of the scope has ended.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the deadline is negative, other than <see cref="Timeout.InfiniteTimeSpan"/>, or longer than a timer can measure.</exception>
	/// <exception cref="TimeoutException">Thrown when the deadline passed and nothing else failed.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> stopped the body or a task.</exception>
	/// <exception cref="AggregateException">Thrown when the body and the tasks failed more than once.</exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The failure is kept and rethrown once the tasks have ended.")]
	public static async Task<TResult> RunAsync<TResult>(Func<TaskScope, Task<TResult>> body, TaskScopeOptions options, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(body);
		ArgumentNullException.ThrowIfNull(options);
		cancellationToken.ThrowIfCancellationRequested();

		using CancellationTokenSource? deadline = options.Deadline is { } limit ? new CancellationTokenSource(limit, options.TimeProvider) : null;

		if (deadline is { IsCancellationRequested: true })
		{
			throw CreateTimeout();
		}

		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline?.Token ?? CancellationToken.None);
		TaskScope scope = new(cancellation);

		// Read only when the body succeeded: every other path throws below.
		TResult result = default!;

		try
		{
			result = await body(scope).ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			scope.Record(exception);
		}

		await scope.WaitForChildrenAsync().ConfigureAwait(false);
		bool hasTimedOut = deadline is { IsCancellationRequested: true };

		// A token callback that threw does not replace the failure that caused the cancellation.
		await scope._cancelling.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		scope.ThrowFailures();

		if (scope._isCancelled && cancellationToken.IsCancellationRequested)
		{
			throw new OperationCanceledException(cancellationToken);
		}

		return hasTimedOut ? throw CreateTimeout() : result;
	}

	/// <summary>
	/// Starts a task that belongs to the scope.
	/// </summary>
	/// <remarks>
	/// The delegate runs on the calling thread until its first incomplete await. A task of the scope may start further
	/// tasks, also after the body has returned. The scope waits for the returned task, so it need not be awaited.
	/// </remarks>
	/// <param name="child">The work of the task, given the token of the scope.</param>
	/// <returns>A <see cref="Task"/> that ends as the work does.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="child"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">Thrown when the scope has ended.</exception>
	public Task Start(Func<CancellationToken, Task> child)
	{
		ArgumentNullException.ThrowIfNull(child);
		TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

		lock (_gate)
		{
			if (_hasEnded)
			{
				throw new InvalidOperationException("The task scope has ended and starts no more tasks.");
			}

			_children.Add(completion.Task);
		}

		_ = RunChildAsync(child, completion);

		return completion.Task;
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The exception goes to the task of the child and to the scope, which rethrows it.")]
	private async Task RunChildAsync(Func<CancellationToken, Task> child, TaskCompletionSource completion)
	{
		try
		{
			await child(CancellationToken).ConfigureAwait(false);
			completion.SetResult();
		}
		catch (OperationCanceledException exception)
		{
			Record(exception);
			completion.SetCanceled(exception.CancellationToken);
		}
		catch (Exception exception)
		{
			Record(exception);
			completion.SetException(exception);
		}
	}

	private void Record(Exception exception)
	{
		lock (_gate)
		{
			if (exception is OperationCanceledException && CancellationToken.IsCancellationRequested)
			{
				_isCancelled = true;
			}
			else if (!_failures.Exists(failure => ReferenceEquals(failure.SourceException, exception)))
			{
				// A body that passes on the exception of a task reports the same failure, not another one.
				_failures.Add(ExceptionDispatchInfo.Capture(exception));

				if (_failures.Count == 1)
				{
					// CancelAsync marks the token at once and runs its callbacks elsewhere, so none runs under the lock.
					_cancelling = _cancellation.CancelAsync();
				}
			}
		}
	}

	private static TimeoutException CreateTimeout() => new("The deadline of the task scope passed.");

	// Called once every task has ended, so nothing records a failure any more.
	private void ThrowFailures()
	{
		if (_failures.Count == 1)
		{
			_failures[0].Throw();
		}

		if (_failures.Count > 1)
		{
			throw new AggregateException(_failures.Select(static failure => failure.SourceException));
		}
	}

	private async Task WaitForChildrenAsync()
	{
		for (int index = 0; ; index++)
		{
			Task child;

			lock (_gate)
			{
				if (index == _children.Count)
				{
					_hasEnded = true;
					return;
				}

				child = _children[index];
			}

			await child.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

			// Marks a failure as observed: the scope reports it, whether or not the caller awaited the task.
			_ = child.Exception;
		}
	}
}
