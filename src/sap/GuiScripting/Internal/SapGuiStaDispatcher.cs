// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// The <see cref="ISapGuiStaDispatcher"/> that runs work items on one dedicated background STA thread.
/// </summary>
/// <remarks>
/// <para>
/// The thread starts with the dispatcher and reads a blocking queue. Work items run in submission order, one at a time. Disposal completes the queue, lets the pending items
/// finish, and joins the thread. COM work never runs on the thread pool.
/// </para>
/// </remarks>
internal sealed class SapGuiStaDispatcher : ISapGuiStaDispatcher
{
	// The state of a work item: it leaves ITEM_PENDING once, for the thread that runs it or for a cancellation.
	private const int ITEM_PENDING = 0;
	private const int ITEM_STARTED = 1;
	private const int ITEM_CANCELED = 2;

	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "The queue is disposed by the dispatcher thread after it drains the queue, so a pending item is never lost.")]
	private readonly BlockingCollection<Action> _queue = [];
	private readonly Thread _thread;
	private readonly ILogger _logger;
	private int _disposed;

	/// <summary>
	/// Initializes a new instance of the <see cref="SapGuiStaDispatcher"/> class and starts the thread.
	/// </summary>
	/// <param name="logger">The logger.</param>
	internal SapGuiStaDispatcher(ILogger logger)
	{
		ArgumentNullException.ThrowIfNull(logger);

		_logger = logger;
		_thread = new Thread(Run)
		{
			IsBackground = true,
			Name = "GoldBull.Sap.GuiScripting.Sta",
		};
		_thread.SetApartmentState(ApartmentState.STA);
		_thread.Start();
	}

	/// <inheritdoc />
	public Task<T> InvokeAsync<T>(Func<T> func, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(func);
		ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

		if (cancellationToken.IsCancellationRequested)
		{
			return Task.FromCanceled<T>(cancellationToken);
		}

		TaskCompletionSource<T> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
		int state = ITEM_PENDING;
		// Completes a pending item's task at once on cancellation, however long the thread is busy. The state settles the race with the thread: a started item is never reported as
		// canceled. Registered before the item is queued, so the thread never sees an unassigned registration.
		CancellationTokenRegistration registration = cancellationToken.Register(() =>
		{
			if (Interlocked.CompareExchange(ref state, ITEM_CANCELED, ITEM_PENDING) == ITEM_PENDING)
			{
				completion.TrySetCanceled(cancellationToken);
			}
		});
		try
		{
			Action work = () => Execute(func, completion, ref state, registration, cancellationToken);
			// The caller's context goes with the work, so that spans started on the thread belong to the caller's trace.
			ExecutionContext? caller = ExecutionContext.Capture();
			_queue.Add(caller is null ? work : () => ExecutionContext.Run(caller, static item => ((Action)item!)(), work), CancellationToken.None);
		}
		catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
		{
			registration.Unregister();
			throw new ObjectDisposedException(nameof(SapGuiStaDispatcher), ex);
		}

		return completion.Task;
	}

	/// <inheritdoc />
	public Task InvokeAsync(Action action, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(action);

		return InvokeAsync<object?>(
			() =>
			{
				action();
				return null;
			},
			cancellationToken);
	}

	/// <inheritdoc />
	public ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _disposed, 1) != 0)
		{
			return ValueTask.CompletedTask;
		}

		_queue.CompleteAdding();
		if (Thread.CurrentThread == _thread)
		{
			return ValueTask.CompletedTask;
		}

		return new ValueTask(Task.Run(_thread.Join));
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The exception is handed to the caller through the returned task.")]
	private static void Execute<T>(Func<T> func, TaskCompletionSource<T> completion, ref int state, CancellationTokenRegistration registration, CancellationToken cancellationToken)
	{
		// The registration is held until the work item is over, however it ends.
		using CancellationTokenRegistration held = registration;

		// A token can be canceled before its callbacks have run, so it is checked as well as the state.
		if (cancellationToken.IsCancellationRequested)
		{
			completion.TrySetCanceled(cancellationToken);
			return;
		}

		if (Interlocked.CompareExchange(ref state, ITEM_STARTED, ITEM_PENDING) != ITEM_PENDING)
		{
			return;
		}

		try
		{
			completion.TrySetResult(func());
		}
		catch (Exception ex)
		{
			completion.TrySetException(ex);
		}
	}

	private void Run()
	{
		SapGuiLog.StaThreadStarted(_logger);
		try
		{
			foreach (Action work in _queue.GetConsumingEnumerable())
			{
				work();
			}
		}
		finally
		{
			_queue.Dispose();
			SapGuiLog.StaThreadStopped(_logger);
		}
	}
}
