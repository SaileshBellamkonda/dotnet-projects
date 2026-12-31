// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Internal;

/// <summary>
/// A <see cref="DispatchProxy"/> that transparently converts interface method calls into step-scheduling
/// operations on the workflow's run context.
/// </summary>
/// <remarks>
/// <para>
/// Every intercepted method must:
/// <list type="bullet">
///   <item>Be decorated with <see cref="StepAttribute"/> specifying both <c>Name</c> and <c>Version</c>.</item>
///   <item>Return <see cref="Task"/> or <see cref="Task{TResult}"/> for proper integration with replay.</item>
///   <item>Have arguments (except <see cref="CancellationToken"/>) passed as step input.</item>
/// </list>
/// </para>
/// <para>
/// This is one half of a format contract whose other half is <see cref="MethodStep"/>, which parses back apart
/// what this writes. Neither sees the other's code — only the shape between them, pinned by the
/// <c>GenericInvocationArray</c> golden.
/// </para>
/// <para>
/// <see cref="DispatchProxy"/> requires a non-sealed type with a parameterless constructor. The proxy type it generates
/// may derive from an internal class, so this class is internal. <see cref="Initialize"/> supplies the context/service-key
/// state a constructor-injected interceptor would have carried instead. Created only through <see cref="Create"/>.
/// </para>
/// </remarks>
[SuppressMessage("Design", "CA1052:Static holder types should be Static or NotInheritable",
	Justification = "DispatchProxy requires a non-sealed type with a parameterless constructor to generate a derived proxy type from.")]
internal class StepClientProxy : DispatchProxy, IStepDeadlineTarget
{
	/// <summary>
	/// Cached reflection info for <see cref="WorkflowRunContext.ScheduleStep{TResult}(string, string?, object?[])"/>, used to invoke generic
	/// scheduling for step methods.
	/// </summary>
	/// <remarks>
	/// Bound by name and parameter types rather than by a lambda, because the method is generic in its result and
	/// the result type is only known per call. The parameter array matches the declared
	/// <c>(string, string?, params object?[])</c>: nullable annotations are erased at runtime and <c>params</c> is
	/// an attribute rather than part of the signature, so <c>object[]</c> is the type to ask for. A mismatch here
	/// throws from this static initializer, surfacing as a <see cref="TypeInitializationException"/> at first use —
	/// <c>StepClientProxyTests</c> resolves it directly so the failure names itself instead.
	/// </remarks>
	private static readonly MethodInfo _scheduleMethod = typeof(WorkflowRunContext).GetMethod(
		nameof(WorkflowRunContext.ScheduleStep),
		BindingFlags.Instance | BindingFlags.Public,
		[typeof(string), typeof(string), typeof(object[])])
		?? throw new MissingMethodException($"Method '{nameof(WorkflowRunContext.ScheduleStep)}' not found. Type Name: {nameof(WorkflowRunContext)}");

	/// <summary>Cached reflection info for the <see cref="StepScheduleOptions"/>-taking overload, used whenever a proxy is created with per-call tuning.</summary>
	/// <remarks>See <see cref="_scheduleMethod"/>'s own remarks for why binding is by exact parameter types rather than a lambda.</remarks>
	private static readonly MethodInfo _scheduleMethodWithOptions = typeof(WorkflowRunContext).GetMethod(
		nameof(WorkflowRunContext.ScheduleStep),
		BindingFlags.Instance | BindingFlags.Public,
		[typeof(string), typeof(string), typeof(StepScheduleOptions), typeof(object[])])
		?? throw new MissingMethodException($"Method '{nameof(WorkflowRunContext.ScheduleStep)}' not found. Type Name: {nameof(WorkflowRunContext)}");

	private WorkflowRunContext _context = null!;
	private string? _serviceKey;
	private StepCallOptions? _callOptions;

	/// <inheritdoc/>
	/// <remarks>Set for the duration of one call by an enclosing <see cref="StepDeadlineProxy"/>; <see langword="null"/> when no deadline wraps this call.</remarks>
	public CancellationToken? DeadlineAbandonToken { get; set; }

	/// <summary>
	/// Creates a proxy implementing <typeparamref name="T"/> that schedules every method call as a step through
	/// <paramref name="context"/>.
	/// </summary>
	/// <typeparam name="T">The interface type to proxy.</typeparam>
	/// <param name="context">The workflow run context used to schedule steps.</param>
	/// <param name="serviceKey">Optional service key to prefix step names for multi-tenant scenarios.</param>
	/// <param name="callOptions">Per-call tuning (an attempt timeout, say) applied to every scheduled call, or <see langword="null"/> to schedule with no options.</param>
	/// <returns>A proxy instance implementing <typeparamref name="T"/>.</returns>
	public static T Create<T>(WorkflowRunContext context, string? serviceKey, StepCallOptions? callOptions = null) where T : class
	{
		T proxy = Create<T, StepClientProxy>();
		((StepClientProxy)(object)proxy).Initialize(context, serviceKey, callOptions);
		return proxy;
	}

	/// <summary>
	/// Intercepts a proxied interface method call and converts it into a step-scheduling operation.
	/// </summary>
	/// <param name="targetMethod">The invoked interface method.</param>
	/// <param name="args">The invocation's argument values, in parameter order.</param>
	/// <returns>The <see cref="Task"/> or <see cref="Task{TResult}"/> the scheduling call returned.</returns>
	/// <exception cref="InvalidOperationException">
	/// <paramref name="targetMethod"/> does not return a <see cref="Task"/>, or lacks a valid <see cref="StepAttribute"/>.
	/// </exception>
	protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
	{
		ArgumentNullException.ThrowIfNull(targetMethod);

		Type returnType = targetMethod.ReturnType;
		if (!typeof(Task).IsAssignableFrom(returnType))
		{
			throw new InvalidOperationException($"Invoked method must return a task. Current return type is {returnType}");
		}

		StepAttribute? methodStepAttribute = targetMethod.GetCustomAttribute<StepAttribute>();
		if (methodStepAttribute is null
			|| string.IsNullOrWhiteSpace(methodStepAttribute.Name)
			|| string.IsNullOrWhiteSpace(methodStepAttribute.Version))
		{
			throw new InvalidOperationException("Invoked method must have 'Step' attribute defined, Name and Version properties are mandatory");
		}

		// Individual argument values may legitimately be null (a nullable step parameter, say); tokens are dropped
		// because the step runs in another turn entirely, where the caller's token has no meaning — MethodStep
		// injects the dispatcher's own abort/lease-loss token for any token-typed parameter instead of reading one
		// from here, which is why that token never crosses turns: it belongs to whichever worker ends up running
		// the step, not to the scheduling turn.
		object[] arguments = [.. (args ?? []).Where(a => a?.GetType() != typeof(CancellationToken)).Select(a => a!)];

		string stepName = string.IsNullOrWhiteSpace(_serviceKey) ? methodStepAttribute.Name : $"{_serviceKey}/{methodStepAttribute.Name}";
		object[] invocationArguments = targetMethod.IsGenericMethod
			? new object[]
			{
				targetMethod.GetGenericArguments()
					.Select(t => string.Format(CultureInfo.CurrentCulture, "{0}, {1}", t.FullName, t.Assembly.FullName?.Split(',')[0]))
					.ToArray(),
				arguments,
			}
			: arguments;

		TimeSpan? attemptTimeout = _callOptions?.AttemptTimeout;
		CancellationToken? deadlineAbandonToken = DeadlineAbandonToken;
		WorkflowStepLimit? limit = _callOptions?.Limit;
		WorkflowStepPriority priority = _callOptions?.Priority ?? WorkflowStepPriority.Normal;
		string? fairnessKey = _callOptions?.FairnessKey;
		StepScheduleOptions? scheduleOptions = attemptTimeout is not null || deadlineAbandonToken is not null || limit is not null || priority != WorkflowStepPriority.Normal || fairnessKey is not null
			? new StepScheduleOptions { AttemptTimeout = attemptTimeout, AbandonToken = deadlineAbandonToken, Limit = limit, Priority = priority, FairnessKey = fairnessKey }
			: null;

		if (returnType == typeof(Task))
		{
			// invocationArguments, not arguments: a generic method's input is the [typeNames, arguments] pair that
			// MethodStep splits apart, so scheduling the bare arguments here would have it read the first real
			// argument as the type-name array.
			return scheduleOptions is null
				? _context.ScheduleStep<object>(stepName, methodStepAttribute.Version, invocationArguments)
				: _context.ScheduleStep<object>(stepName, methodStepAttribute.Version, scheduleOptions, invocationArguments);
		}

		Type resultType = returnType.GetGenericArguments().Single();

		return scheduleOptions is null
			? _scheduleMethod.MakeGenericMethod(resultType).Invoke(_context, [stepName, methodStepAttribute.Version, invocationArguments])
			: _scheduleMethodWithOptions.MakeGenericMethod(resultType).Invoke(_context, [stepName, methodStepAttribute.Version, scheduleOptions, invocationArguments]);
	}

	private void Initialize(WorkflowRunContext context, string? serviceKey, StepCallOptions? callOptions)
	{
		_context = context;
		_serviceKey = serviceKey;
		_callOptions = callOptions;
	}
}
