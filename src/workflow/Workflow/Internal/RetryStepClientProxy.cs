// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Internal;

/// <summary>
/// A <see cref="DispatchProxy"/> that wraps an inner step client (typically an <see cref="StepClientProxy"/>)
/// and retries its scheduled calls according to a <see cref="StepRetryPolicy"/>.
/// </summary>
/// <remarks>
/// <see cref="DispatchProxy"/> requires a non-sealed type with a parameterless constructor. The proxy type it generates
/// may derive from an internal class, so this class is internal. <see cref="Initialize"/> supplies the context/policy/target
/// state a constructor-injected interceptor would have carried instead. Created only through <see cref="Create"/>.
/// <para>
/// The waiting between attempts is done on durable workflow timers by <see cref="StepRetry"/>, not by sleeping,
/// so a policy that backs off for an hour releases the workflow's lease for that hour and survives a worker
/// restart in the middle of it.
/// </para>
/// </remarks>
[SuppressMessage("Design", "CA1052:Static holder types should be Static or NotInheritable",
	Justification = "DispatchProxy requires a non-sealed type with a parameterless constructor to generate a derived proxy type from.")]
internal class RetryStepClientProxy : DispatchProxy, IStepDeadlineTarget
{
	/// <summary>
	/// Cached reflection info for the non-public <see cref="InvokeWithRetryAsync{TReturnType}"/> method, used to
	/// build a type-specific generic invocation per intercepted method's <c>Task&lt;TResult&gt;</c> result type.
	/// </summary>
	private static readonly MethodInfo _invokeWithRetryMethod = typeof(RetryStepClientProxy).GetMethod(
		nameof(InvokeWithRetryAsync),
		BindingFlags.Instance | BindingFlags.NonPublic)
		?? throw new MissingMethodException($"Method '{nameof(InvokeWithRetryAsync)}' not found. Type Name: {nameof(RetryStepClientProxy)}");

	private WorkflowRunContext _context = null!;
	private StepRetryPolicy _retryPolicy = null!;
	private object _target = null!;
	private CancellationToken? _deadlineAbandonToken;

	/// <inheritdoc/>
	/// <remarks>
	/// Forwarded onto <see cref="_target"/> as well when it is itself an <see cref="IStepDeadlineTarget"/> (an
	/// inner <see cref="StepClientProxy"/>), so a <see cref="StepDeadlineProxy"/> wrapping this proxy can abandon
	/// whichever attempt is currently in flight without knowing that a retry layer sits in between.
	/// </remarks>
	public CancellationToken? DeadlineAbandonToken
	{
		get => _deadlineAbandonToken;
		set
		{
			_deadlineAbandonToken = value;
			if (_target is IStepDeadlineTarget innerDeadlineTarget)
			{
				innerDeadlineTarget.DeadlineAbandonToken = value;
			}
		}
	}

	/// <summary>
	/// Creates a proxy implementing <typeparamref name="T"/> that retries every call to <paramref name="target"/>
	/// according to <paramref name="retryPolicy"/>.
	/// </summary>
	/// <typeparam name="T">The interface type to proxy.</typeparam>
	/// <param name="context">The workflow run context used to durably time retry backoff.</param>
	/// <param name="retryPolicy">Configuration for retry behavior.</param>
	/// <param name="target">The inner client (e.g. an <see cref="StepClientProxy"/>-created client) to retry calls against.</param>
	/// <returns>A proxy instance implementing <typeparamref name="T"/> with retry logic applied to every call.</returns>
	public static T Create<T>(WorkflowRunContext context, StepRetryPolicy retryPolicy, T target) where T : class
	{
		T proxy = Create<T, RetryStepClientProxy>();
		((RetryStepClientProxy)(object)proxy).Initialize(context, retryPolicy, target);
		return proxy;
	}

	/// <summary>
	/// Intercepts a proxied interface method call and wraps its execution with retry logic.
	/// </summary>
	/// <param name="targetMethod">The invoked interface method.</param>
	/// <param name="args">The invocation's argument values, in parameter order.</param>
	/// <returns>The <see cref="Task"/> or <see cref="Task{TResult}"/> the retried call returned.</returns>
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
			return InvokeWithRetryAsync<object>(targetMethod, args);
		}

		Type resultType = returnType.GetGenericArguments().Single();
		MethodInfo genericInvokeMethod = _invokeWithRetryMethod.MakeGenericMethod(resultType);
		return genericInvokeMethod.Invoke(this, [targetMethod, args]);
	}

	private async Task<TReturnType?> InvokeWithRetryAsync<TReturnType>(MethodInfo targetMethod, object?[]? args)
	{
		Task<TReturnType> RetryCallAsync() => (Task<TReturnType>)targetMethod.Invoke(_target, args)!;

		return await StepRetry.RunAsync(_context, _retryPolicy, RetryCallAsync, _deadlineAbandonToken ?? default).ConfigureAwait(true);
	}

	private void Initialize(WorkflowRunContext context, StepRetryPolicy retryPolicy, object target)
	{
		_context = context;
		_retryPolicy = retryPolicy;
		_target = target;
	}
}
