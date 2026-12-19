// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Internal;

/// <summary>
/// A <see cref="DispatchProxy"/> that races a wrapped step client's call — every attempt and retry combined —
/// against a durable workflow timer, so a workflow can give up waiting on it after
/// <see cref="StepCallOptions.TotalTimeout"/> elapses.
/// </summary>
/// <remarks>
/// <para>
/// The outermost layer whenever <see cref="StepCallOptions.TotalTimeout"/> is set: it wraps whatever
/// <see cref="WorkflowRunContextExtensions.CreateClient{T}(Engine.WorkflowRunContext, StepCallOptions, string?)"/>
/// already built from <see cref="StepClientProxy"/> and, when <see cref="StepCallOptions.Retry"/> is also set,
/// <see cref="RetryStepClientProxy"/> — so the deadline spans every attempt a retry policy would otherwise make.
/// </para>
/// <para>
/// The timer races the call by cancelling a <see cref="IStepDeadlineTarget.DeadlineAbandonToken"/> set on the
/// target for the call's duration, rather than by a plain <see cref="Task.WhenAny(Task, Task)"/> over two opaque
/// tasks: a scheduled step already carries real dispatched work, so simply discarding the losing task the way a
/// timer's own cancellation can would leave the run context waiting on it forever and unable to checkpoint. Routing
/// through <see cref="StepScheduleOptions.AbandonToken"/> instead abandons only the local wait.
/// </para>
/// <para>
/// <see cref="DispatchProxy"/> requires a non-sealed type with a parameterless constructor. The proxy type it generates
/// may derive from an internal class, so this class is internal. <see cref="Initialize"/> supplies the context/timeout/target
/// state a constructor-injected interceptor would have carried instead. Created only through <see cref="Create"/>.
/// </para>
/// </remarks>
[SuppressMessage("Design", "CA1052:Static holder types should be Static or NotInheritable",
	Justification = "DispatchProxy requires a non-sealed type with a parameterless constructor to generate a derived proxy type from.")]
internal class StepDeadlineProxy : DispatchProxy
{
	/// <summary>
	/// Cached reflection info for the non-public <see cref="InvokeWithDeadlineAsync{TReturnType}"/> method, used to
	/// build a type-specific generic invocation per intercepted method's <c>Task&lt;TResult&gt;</c> result type.
	/// </summary>
	private static readonly MethodInfo _invokeWithDeadlineMethod = typeof(StepDeadlineProxy).GetMethod(
		nameof(InvokeWithDeadlineAsync),
		BindingFlags.Instance | BindingFlags.NonPublic)
		?? throw new MissingMethodException($"Method '{nameof(InvokeWithDeadlineAsync)}' not found. Type Name: {nameof(StepDeadlineProxy)}");

	private WorkflowRunContext _context = null!;
	private TimeSpan _totalTimeout;
	private object _target = null!;

	/// <summary>
	/// Creates a proxy implementing <typeparamref name="T"/> that races every call to <paramref name="target"/>
	/// against a <paramref name="totalTimeout"/> durable timer.
	/// </summary>
	/// <typeparam name="T">The interface type to proxy.</typeparam>
	/// <param name="context">The workflow run context used to durably time the deadline.</param>
	/// <param name="totalTimeout">How long the whole call — every attempt and retry combined — may run before it is abandoned.</param>
	/// <param name="target">The inner client (e.g. an <see cref="StepClientProxy"/> or <see cref="RetryStepClientProxy"/>) to race.</param>
	/// <returns>A proxy instance implementing <typeparamref name="T"/> with a total-timeout race applied to every call.</returns>
	public static T Create<T>(WorkflowRunContext context, TimeSpan totalTimeout, T target) where T : class
	{
		T proxy = Create<T, StepDeadlineProxy>();
		((StepDeadlineProxy)(object)proxy).Initialize(context, totalTimeout, target);
		return proxy;
	}

	/// <summary>
	/// Intercepts a proxied interface method call and wraps its execution with a total-timeout race.
	/// </summary>
	/// <param name="targetMethod">The invoked interface method.</param>
	/// <param name="args">The invocation's argument values, in parameter order.</param>
	/// <returns>The <see cref="Task"/> or <see cref="Task{TResult}"/> the raced call returned.</returns>
	/// <exception cref="InvalidOperationException"><paramref name="targetMethod"/> does not return a <see cref="Task"/>.</exception>
	protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
	{
		ArgumentNullException.ThrowIfNull(targetMethod);

		Type returnType = targetMethod.ReturnType;
		if (!typeof(Task).IsAssignableFrom(returnType))
		{
			throw new InvalidOperationException($"Invoked method must return a task. Current return type is {returnType}");
		}

		if (returnType == typeof(Task))
		{
			return InvokeWithDeadlineAsync<object>(targetMethod, args);
		}

		Type resultType = returnType.GetGenericArguments().Single();
		MethodInfo genericInvokeMethod = _invokeWithDeadlineMethod.MakeGenericMethod(resultType);
		return genericInvokeMethod.Invoke(this, [targetMethod, args]);
	}

	[SuppressMessage("Reliability", "CA2025", Justification = "WatchDeadlineAsync deliberately runs unawaited: it exists only to abandon the call's wait if the timer wins, and it disposes nothing of its own that outlives it.")]
	private async Task<TReturnType?> InvokeWithDeadlineAsync<TReturnType>(MethodInfo targetMethod, object?[]? args)
	{
		using CancellationTokenSource abandon = new();
		DateTime deadline = _context.CurrentUtcDateTime + _totalTimeout;

		if (_target is IStepDeadlineTarget deadlineTarget)
		{
			deadlineTarget.DeadlineAbandonToken = abandon.Token;
		}

		_ = WatchDeadlineAsync(deadline, abandon);

		try
		{
			Task<TReturnType> callTask = (Task<TReturnType>)targetMethod.Invoke(_target, args)!;
			return await callTask.ConfigureAwait(true);
		}
		catch (OperationCanceledException exception) when (exception.CancellationToken == abandon.Token)
		{
			throw new StepDeadlineExceededException(_totalTimeout, exception);
		}
		finally
		{
			if (_target is IStepDeadlineTarget deadlineTargetCleanup)
			{
				deadlineTargetCleanup.DeadlineAbandonToken = null;
			}

			if (!abandon.IsCancellationRequested)
			{
				await abandon.CancelAsync().ConfigureAwait(true);
			}
		}
	}

	/// <summary>Awaits the deadline's durable timer and abandons the call's wait if it fires before the call itself does.</summary>
	/// <remarks>
	/// Mirrors <c>ReceiveEventAwaited</c>'s own timer-racing helper in <c>ReplayWorkflowRunContext</c>: a single
	/// shared token is the thing both sides resolve, rather than a <see cref="Task.WhenAny(Task, Task)"/> over two
	/// independently-awaited tasks, which does not preserve the inline-resumption guarantee the replay engine
	/// depends on. A canceled timer means the call won the race and this simply returns; the <see langword="using"/>
	/// in <see cref="InvokeWithDeadlineAsync{TReturnType}"/> only disposes <paramref name="abandon"/> after
	/// cancelling it, so by the time that happens this await has already resolved.
	/// </remarks>
	private async Task WatchDeadlineAsync(DateTime deadline, CancellationTokenSource abandon)
	{
		try
		{
			await _context.CreateTimer(deadline, 0, abandon.Token).ConfigureAwait(true);
		}
		catch (OperationCanceledException)
		{
			return;
		}

		if (!abandon.IsCancellationRequested)
		{
			await abandon.CancelAsync().ConfigureAwait(true);
		}
	}

	private void Initialize(WorkflowRunContext context, TimeSpan totalTimeout, object target)
	{
		_context = context;
		_totalTimeout = totalTimeout;
		_target = target;
	}
}
