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
/// A scope fails when its body or one of its tasks throws. The first failure cancels <see cref="CancellationToken"/>,
/// and <c>RunAsync</c> rethrows it after every task has ended. An <see cref="OperationCanceledException"/> thrown because
/// the scope was cancelled is not a failure.
/// </para>
/// <para>
/// Cancellation is cooperative: a task that ignores the token is still awaited, and delays the return of <c>RunAsync</c>
/// until it ends.
/// </para>
/// </remarks>
public sealed class TaskScope
{
	private readonly Lock _gate = new();
	private readonly List<Task> _children = [];
	private readonly CancellationTokenSource _cancellation;
	private ExceptionDispatchInfo? _failure;
	private Task _cancelling = Task.CompletedTask;
	private bool _isCancelled;
	private bool _hasEnded;

	private TaskScope(CancellationTokenSource cancellation)
	{
		_cancellation = cancellation;
		CancellationToken = cancellation.Token;
	}

	/// <summary>
	/// Gets the token of the scope, cancelled when the scope fails or its caller cancels.
	/// </summary>
	/// <value>The token that the body and the tasks of the scope observe.</value>
	public CancellationToken CancellationToken { get; }

	/// <summary>
	/// Runs a body in a new scope and waits for every task the scope starts.
	/// </summary>
	/// <param name="body">The code that starts the tasks of the scope.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the body and every task of the scope have ended.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="body"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> stopped the body or a task.</exception>
	public static Task RunAsync(Func<TaskScope, Task> body, CancellationToken cancellationToken = default)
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
			cancellationToken);
	}

	/// <summary>
	/// Runs a body with a result in a new scope and waits for every task the scope starts.
	/// </summary>
	/// <typeparam name="TResult">The type of the result of the body.</typeparam>
	/// <param name="body">The code that starts the tasks of the scope and produces the result.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result of the body once every task of the scope has ended.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="body"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> stopped the body or a task.</exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The failure is kept and rethrown once the tasks have ended.")]
	public static async Task<TResult> RunAsync<TResult>(Func<TaskScope, Task<TResult>> body, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(body);
		cancellationToken.ThrowIfCancellationRequested();

		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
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

		// A token callback that threw does not replace the failure that caused the cancellation.
		await scope._cancelling.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		scope._failure?.Throw();

		return scope._isCancelled ? throw new OperationCanceledException(cancellationToken) : result;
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
			else if (_failure is null)
			{
				_failure = ExceptionDispatchInfo.Capture(exception);

				// CancelAsync marks the token at once and runs its callbacks elsewhere, so none runs under the lock.
				_cancelling = _cancellation.CancelAsync();
			}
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
