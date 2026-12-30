// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Provides extension methods for <see cref="WorkflowRunContext"/> to create proxy-based step clients with
/// optional retry logic, and a logger that is safe across replays.
/// </summary>
/// <remarks>
/// <para>
/// These extensions turn an annotated interface into a strongly-typed, compile-time-safe way to schedule steps:
/// each call on the returned proxy becomes a <see cref="WorkflowRunContext.ScheduleStep{TResult}(string, string?, object?[])"/> invocation,
/// with the step's name and version read from the method's <see cref="StepAttribute"/>. That removes the need
/// for string-based step names and hand-written parameter serialization at every call site.
/// </para>
/// <para>
/// They live here, on the hosting layer, rather than on the run context itself. The engine deliberately exposes
/// no client-creation or retry overloads — both are policy layered over plain step scheduling, and keeping them
/// out of the engine is what lets the engine stay free of both reflection and retry semantics.
/// </para>
/// </remarks>
public static class WorkflowRunContextExtensions
{
	/// <summary>Wraps a logger so that a workflow writes each of its lines once, not again on every replay.</summary>
	/// <param name="context">The workflow run context.</param>
	/// <param name="logger">The logger to write to, typically one injected into the workflow.</param>
	/// <returns>A logger that writes to <paramref name="logger"/> only while the workflow runs something for the first time.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="logger"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A workflow body runs again from the start on every turn, so a plain logger repeats its lines in every sink. The
	/// workflow log store leaves replayed lines out whichever logger wrote them (see <see cref="WorkflowWorker.CaptureLogs"/>);
	/// this does the same for the other sinks. A turn that fails to be checkpointed runs again, and these sinks then see
	/// its lines twice.
	/// <para>
	/// Usage example:
	/// <code>
	/// ILogger log = context.CreateReplaySafeLogger(logger);
	/// </code>
	/// </para>
	/// </remarks>
	public static ILogger CreateReplaySafeLogger(this WorkflowRunContext context, ILogger logger)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(logger);

		return new ReplaySafeLogger(context, logger);
	}

	/// <summary>
	/// Creates a proxy that converts interface method calls into step-scheduling operations.
	/// </summary>
	/// <typeparam name="T">The interface type to proxy. Must be an interface with methods decorated with <see cref="StepAttribute"/>.</typeparam>
	/// <param name="context">The workflow run context for step scheduling.</param>
	/// <param name="serviceKey">Optional service key to prefix step names for multi-tenant scenarios. When provided, step names become "{serviceKey}/{stepName}".</param>
	/// <returns>A proxy instance implementing <typeparamref name="T"/> that schedules each method call as a step.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException"><typeparamref name="T"/> is not an interface type.</exception>
	/// <remarks>
	/// <para>
	/// The proxy is created by <see cref="StepClientProxy"/>, which reads each method's
	/// <see cref="StepAttribute"/> for the name and version to schedule under. Arguments are serialized into
	/// the step's input and the return value is deserialized from its output.
	/// </para>
	/// <para>
	/// Usage example:
	/// <code>
	/// IMySteps client = context.CreateClient&lt;IMySteps&gt;();
	/// string result = await client.MyStepAsync(input);
	/// </code>
	/// </para>
	/// </remarks>
	public static T CreateClient<T>(this WorkflowRunContext context, string? serviceKey = null)
		where T : class
	{
		ArgumentNullException.ThrowIfNull(context);

		if (!typeof(T).IsInterface)
		{
			throw new InvalidOperationException($"{nameof(T)} must be an interface.");
		}

		return StepClientProxy.Create<T>(context, serviceKey);
	}

	/// <summary>
	/// Creates a proxy that converts interface method calls into step-scheduling operations, tuned by
	/// <paramref name="options"/>.
	/// </summary>
	/// <typeparam name="T">The interface type to proxy. Must be an interface with methods decorated with <see cref="StepAttribute"/>.</typeparam>
	/// <param name="context">The workflow run context for step scheduling.</param>
	/// <param name="options">This client's tuning — an attempt timeout, a total timeout, retry, or any combination — applied to every method call.</param>
	/// <param name="serviceKey">Optional service key to prefix step names for multi-tenant scenarios. When provided, step names become "{serviceKey}/{stepName}".</param>
	/// <returns>A proxy instance implementing <typeparamref name="T"/> that schedules each method call as a step.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException"><typeparamref name="T"/> is not an interface type.</exception>
	/// <remarks>
	/// A separate overload rather than optional parameters on <see cref="CreateClient{T}(WorkflowRunContext, string?)"/>,
	/// so an existing call with no options keeps resolving to the simpler overload unambiguously — the same reason
	/// <see cref="WorkflowRunContext.ScheduleStep{TResult}(string, string?, StepScheduleOptions, object?[])"/> is
	/// its own overload rather than an optional parameter.
	/// <para>
	/// Layering, outermost first: a <see cref="StepCallOptions.TotalTimeout"/> race
	/// (<see cref="Internal.StepDeadlineProxy"/>) wraps a <see cref="StepCallOptions.Retry"/> policy
	/// (<see cref="Internal.RetryStepClientProxy"/>), which wraps the scheduling proxy itself
	/// (<see cref="Internal.StepClientProxy"/>) — so a total timeout spans every attempt a retry policy makes,
	/// not just one of them.
	/// </para>
	/// </remarks>
	public static T CreateClient<T>(this WorkflowRunContext context, StepCallOptions options, string? serviceKey = null)
		where T : class
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(options);

		if (!typeof(T).IsInterface)
		{
			throw new InvalidOperationException($"{nameof(T)} must be an interface.");
		}

		T scheduleProxy = StepClientProxy.Create<T>(context, serviceKey, options);

		T retriedProxy = options.Retry is { } retryPolicy
			? RetryStepClientProxy.Create(context, retryPolicy, scheduleProxy)
			: scheduleProxy;

		return options.TotalTimeout is { } totalTimeout
			? StepDeadlineProxy.Create(context, totalTimeout, retriedProxy)
			: retriedProxy;
	}

	/// <summary>
	/// Creates a proxy with built-in retry logic for resilient step execution.
	/// </summary>
	/// <typeparam name="T">The interface type to proxy. Must be an interface with methods decorated with <see cref="StepAttribute"/>.</typeparam>
	/// <param name="context">The workflow run context for step scheduling and durable retry backoff.</param>
	/// <param name="retryPolicy">How many times to attempt, how long to wait between attempts, and which failures to retry.</param>
	/// <param name="serviceKey">Optional service key to prefix step names for multi-tenant scenarios. When provided, step names become "{serviceKey}/{stepName}".</param>
	/// <returns>A proxy instance implementing <typeparamref name="T"/> with retry logic applied to all method calls.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="retryPolicy"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException"><typeparamref name="T"/> is not an interface type.</exception>
	/// <remarks>
	/// <para>
	/// Two layers of proxy: the inner one schedules the step (via <see cref="CreateClient{T}(WorkflowRunContext, string?)"/>),
	/// and the outer one re-attempts it per <paramref name="retryPolicy"/>. The waiting between attempts is served
	/// by durable workflow timers, so retry state is persisted and survives replay and worker restarts.
	/// </para>
	/// <para>
	/// Usage example:
	/// <code>
	/// StepRetryPolicy retryPolicy = new(TimeSpan.FromSeconds(5), maxAttempts: 3);
	/// IMySteps client = context.CreateRetryableClient&lt;IMySteps&gt;(retryPolicy);
	/// string result = await client.MyStepAsync(input);
	/// </code>
	/// </para>
	/// </remarks>
	public static T CreateRetryableClient<T>(this WorkflowRunContext context,
		StepRetryPolicy retryPolicy,
		string? serviceKey = null
		)
		where T : class
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(retryPolicy);

		return context.CreateClient<T>(new StepCallOptions { Retry = retryPolicy }, serviceKey);
	}

	/// <summary>
	/// Runs <paramref name="call"/>, re-attempting it per <paramref name="retryPolicy"/> until it succeeds or the
	/// policy is spent, waiting between attempts on durable workflow timers.
	/// </summary>
	/// <typeparam name="TResult">The call's result type.</typeparam>
	/// <param name="context">The workflow run context, used for its replay-stable clock and its durable timers.</param>
	/// <param name="retryPolicy">How many times to attempt, how long to wait, and which failures to retry.</param>
	/// <param name="call">The call to attempt. Invoked afresh per attempt, so it must be re-runnable.</param>
	/// <returns>A task completing with the first successful attempt's result.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="retryPolicy"/>, or <paramref name="call"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The general-purpose form <see cref="CreateRetryableClient{T}(WorkflowRunContext, StepRetryPolicy, string?)"/>
	/// and <see cref="CreateRetryableSubWorkflowAsync{TResult}(WorkflowRunContext, string, string?, string?, object?, StepRetryPolicy)"/> are both built on: this retries any deterministic,
	/// re-runnable call — most usefully <see cref="WorkflowRunContext.CreateSubWorkflow{TResult}(string, string?, string?, object?)"/> with a
	/// caller-generated instance id, where the two convenience wrappers do not apply.
	/// </para>
	/// <para>
	/// The failure from the <em>last</em> attempt is rethrown with its original type and stack trace preserved.
	/// </para>
	/// </remarks>
	public static Task<TResult?> RetryAsync<TResult>(this WorkflowRunContext context, StepRetryPolicy retryPolicy, Func<Task<TResult>> call)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(retryPolicy);
		ArgumentNullException.ThrowIfNull(call);

		return StepRetry.RunAsync(context, retryPolicy, call);
	}

	/// <summary>
	/// Creates a sub-workflow instance and awaits its result, re-attempting per <paramref name="retryPolicy"/> if
	/// it fails.
	/// </summary>
	/// <typeparam name="TResult">The sub-workflow's result type.</typeparam>
	/// <param name="context">The workflow run context used to create the sub-workflow and durably time retry backoff.</param>
	/// <param name="name">The sub-workflow's registered name.</param>
	/// <param name="version">The sub-workflow's registered version, or <see langword="null"/> for the default version.</param>
	/// <param name="instanceId">An explicit instance id for the sub-workflow, or <see langword="null"/> to auto-generate one.</param>
	/// <param name="input">The input to pass to the sub-workflow.</param>
	/// <param name="retryPolicy">How many times to attempt, how long to wait, and which failures to retry.</param>
	/// <returns>A task completing with the first successful attempt's result.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="retryPolicy"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="name"/> is <see langword="null"/>, empty, or whitespace; <paramref name="instanceId"/> contains <c>:attempt-</c>; or the id an attempt uses breaks the instance id rule (<see cref="InstanceIdRule"/>), which a later attempt can do through its suffix.
	/// </exception>
	/// <remarks>
	/// A retried sub-workflow needs a fresh instance id per attempt: reusing the same explicit
	/// <paramref name="instanceId"/> would collide with the first attempt's own instance — instances are
	/// immutable and addressed by id, so a second <see cref="WorkflowRunContext.CreateSubWorkflow{TResult}(string, string?, string?, object?)"/> call
	/// against it either errors or binds back to that already-terminal instance, hanging this call forever. The
	/// first attempt uses <paramref name="instanceId"/> as given; attempt <em>k</em> ≥ 2 uses
	/// <c>"{instanceId}:attempt-{k}"</c> instead. A <see langword="null"/> <paramref name="instanceId"/> needs no
	/// such mangling: <see cref="WorkflowRunContext.CreateSubWorkflow{TResult}(string, string?, string?, object?)"/> auto-generates one from this
	/// call's own replay-stable task id, which is already unique per attempt. <paramref name="instanceId"/> may
	/// not itself contain <c>:attempt-</c>, for the same reason a <c>Tags</c> key may not contain <c>:</c>: an id
	/// that already collides with the mangling scheme would silently bind a later attempt back to an unrelated
	/// existing instance rather than create a new one, hanging the retry instead of failing loudly.
	/// <para>
	/// The id each attempt uses must satisfy the instance id rule, which allows at most 255 characters. Attempt 2 and
	/// later append <c>:attempt-</c> and the attempt number, a suffix of 10 characters or more, so a long
	/// <paramref name="instanceId"/> can pass the first attempt and make a later one throw <see cref="ArgumentException"/>;
	/// leave room for the suffix, or pass <see langword="null"/>.
	/// </para>
	/// <para>
	/// Every attempt asks for a hidden instance. Use
	/// <see cref="CreateRetryableSubWorkflowAsync{TResult}(WorkflowRunContext, string, string?, string?, object?, StepRetryPolicy, SubWorkflowOptions)"/>
	/// to ask for visible ones.
	/// </para>
	/// </remarks>
	public static Task<TResult?> CreateRetryableSubWorkflowAsync<TResult>(
		this WorkflowRunContext context,
		string name,
		string? version,
		string? instanceId,
		object? input,
		StepRetryPolicy retryPolicy)
		=> context.CreateRetryableSubWorkflowAsync<TResult>(name, version, instanceId, input, retryPolicy, new SubWorkflowOptions());

	/// <summary>
	/// Creates a sub-workflow instance with per-call tuning and awaits its result, re-attempting per
	/// <paramref name="retryPolicy"/> if it fails.
	/// </summary>
	/// <typeparam name="TResult">The sub-workflow's result type.</typeparam>
	/// <param name="context">The workflow run context used to create the sub-workflow and durably time retry backoff.</param>
	/// <param name="name">The sub-workflow's registered name.</param>
	/// <param name="version">The sub-workflow's registered version, or <see langword="null"/> for the default version.</param>
	/// <param name="instanceId">An explicit instance id for the sub-workflow, or <see langword="null"/> to auto-generate one.</param>
	/// <param name="input">The input to pass to the sub-workflow.</param>
	/// <param name="retryPolicy">How many times to attempt, how long to wait, and which failures to retry.</param>
	/// <param name="options">The tuning of every attempt, such as whether the instances are hidden.</param>
	/// <returns>A task completing with the first successful attempt's result.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="retryPolicy"/>, or <paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="name"/> is <see langword="null"/>, empty, or whitespace; <paramref name="instanceId"/> contains <c>:attempt-</c>; or the id an attempt uses breaks the instance id rule (<see cref="InstanceIdRule"/>), which a later attempt can do through its suffix.
	/// </exception>
	/// <remarks>
	/// Instance ids follow the rule described on
	/// <see cref="CreateRetryableSubWorkflowAsync{TResult}(WorkflowRunContext, string, string?, string?, object?, StepRetryPolicy)"/>.
	/// </remarks>
	public static Task<TResult?> CreateRetryableSubWorkflowAsync<TResult>(
		this WorkflowRunContext context,
		string name,
		string? version,
		string? instanceId,
		object? input,
		StepRetryPolicy retryPolicy,
		SubWorkflowOptions options)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(retryPolicy);
		ArgumentNullException.ThrowIfNull(options);

		if (instanceId is not null && instanceId.Contains(":attempt-", StringComparison.Ordinal))
		{
			throw new ArgumentException($"Instance id '{instanceId}' must not contain ':attempt-', which is reserved for this method's own retry-attempt suffix.", nameof(instanceId));
		}

		int attempt = 0;
		return context.RetryAsync(retryPolicy, () =>
		{
			attempt++;
			string? effectiveInstanceId = instanceId is not null && attempt > 1 ? $"{instanceId}:attempt-{attempt}" : instanceId;
			return context.CreateSubWorkflow<TResult>(name, version, effectiveInstanceId, input, options);
		});
	}

	/// <summary>Gets a hash for the workflow, computed once and returned again by every replay.</summary>
	/// <param name="context">The workflow run context.</param>
	/// <param name="name">The name that tells this call apart: not empty and at most 128 characters.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe before the call is made.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns 64 lower-case hexadecimal characters.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="context"/> or <paramref name="name"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="name"/> is empty, white space or holds an unpaired surrogate.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="name"/> is longer than 128 characters.</exception>
	/// <remarks>
	/// <para>The same as <see cref="HashAsync(WorkflowRunContext, string, object?, CancellationToken)"/> without an input; see there for what is hashed and what the value is not for.</para>
	/// </remarks>
	public static Task<string> HashAsync(this WorkflowRunContext context, string name, CancellationToken cancellationToken = default)
		=> context.HashAsync(name, input: null, cancellationToken);

	/// <summary>Gets a hash of an input for the workflow, computed once and returned again by every replay.</summary>
	/// <param name="context">The workflow run context.</param>
	/// <param name="name">The name that tells this call apart: not empty and at most 128 characters.</param>
	/// <param name="input">The value to hash; <see langword="null"/> is the same as no input.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe before the call is made.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns 64 lower-case hexadecimal characters.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="context"/> or <paramref name="name"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// Thrown when <paramref name="name"/> is empty, white space or holds an unpaired surrogate, or when
	/// <paramref name="input"/> holds a number a JSON double cannot hold exactly, a property name twice, an unpaired surrogate
	/// (also inside a <see cref="System.Text.Json.Nodes.JsonNode"/>), an object cycle, nesting deeper than the serializer allows,
	/// a type it cannot write, a member that throws when it is read, a <see cref="PreSerializedPayload"/> that is not valid JSON,
	/// or a value of a derived type, or of an implementation of a declared interface, whose own members the declared type of its
	/// position does not write, including a derived type that a polymorphism fallback would write as its base. The message says
	/// what kind of problem the input has, quotes nothing from it, and there is no inner exception.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="name"/> is longer than 128 characters.</exception>
	/// <remarks>
	/// <para>
	/// The value is the SHA-256 of these fields, in this order, each behind its length as four big-endian bytes: the label
	/// <c>GoldBull.Workflow.Hash/V1</c>, the instance id, the execution id, the task id of the call (four big-endian
	/// bytes), <see cref="WorkflowRunContext.CurrentUtcDateTime"/> in ticks (eight big-endian bytes), the call name, and
	/// the SHA-256 of the input as canonical JSON (RFC 8785), which is empty without an input. Text is UTF-8. The input is
	/// serialized with the engine's own fixed settings, not with the host's payload serializer, and is not stored.
	/// </para>
	/// <para>
	/// Public fields count like public properties, so the elements of a tuple and the fields of a class without properties are
	/// part of the input. A nested value is written by the declared type of its position (a property, a field, a collection
	/// element or a dictionary value), and by its own type only where that type is <see cref="object"/> or has
	/// <see cref="System.Text.Json.Serialization.JsonDerivedTypeAttribute"/> configured. A value whose own type has members the
	/// declared type does not write is refused instead of being written without them.
	/// </para>
	/// <para>
	/// The call is the global step <see cref="WorkflowGlobalSteps.HASH"/>: nothing is queued, and the value is kept on the
	/// record of the turn that computed it. A replay returns that value without comparing the input, as long as the input is
	/// accepted: the input is checked before the history is looked up, and a refused call takes no task id, so a changed input
	/// that is refused still throws on replay. One turn computes at most 10,000 results; a rewind drops the values of the calls
	/// after the last recorded task and the first turn of the rewound run computes them all again, so a long run of calls and
	/// events after the last task can fail the rewound run, at every further rewind too.
	/// </para>
	/// <para>
	/// Breaking: an input that was accepted before may now be refused, also when a stored run replays, because the input is
	/// checked before the recorded value is looked up. A value that is computed again for an input with tuples, public fields
	/// or nested derived members differs from the one computed before; a value already recorded does not change.
	/// </para>
	/// <para>
	/// <paramref name="name"/> tells calls apart, so give each call site its own constant; a loop may reuse it. It appears
	/// in the messages of non-determinism failures, so put no data and no secret in it.
	/// </para>
	/// <para>
	/// There is no secret in the value, so it is not for passwords, tokens, signatures or authentication, and it does not
	/// hide an input that can be guessed. Nor is it a key that must stay the same when a call is made again, such as an
	/// idempotency key: use <see cref="WorkflowRunContext.NewGuid"/> for that.
	/// </para>
	/// </remarks>
	public static Task<string> HashAsync(this WorkflowRunContext context, string name, object? input, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(name);

		return cancellationToken.IsCancellationRequested
			? Task.FromCanceled<string>(cancellationToken)
			: context.ScheduleStep<string>(WorkflowGlobalSteps.HASH, version: null, name, input);
	}

	/// <summary>
	/// Checks a remote operation until it is done, waiting on durable timers between the checks, so that no step blocks while the operation runs.
	/// </summary>
	/// <typeparam name="TResult">What a check returns.</typeparam>
	/// <param name="context">The context of the running workflow.</param>
	/// <param name="operation">What is waited for, named in the failure when polling gives up. It is kept in history: put no secret in it.</param>
	/// <param name="check">Asks for the state of the operation, usually by calling a step.</param>
	/// <param name="isDone">Whether a state ends the polling.</param>
	/// <param name="options">The intervals and limits.</param>
	/// <param name="suggestedDelay">The wait that a state asks for, such as from <c>Retry-After</c>; it replaces the computed one when above zero.</param>
	/// <param name="cancellationToken">A token that ends the polling. Cancel it with <see cref="CancellationTokenSource.Cancel()"/>.</param>
	/// <returns>A task that completes with the first state that <paramref name="isDone"/> accepts.</returns>
	/// <exception cref="ArgumentNullException">Thrown when a required argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="operation"/> is empty or white space.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when a value of <paramref name="options"/> is out of range.</exception>
	/// <exception cref="TimeoutException">Thrown when <see cref="PollOptions.Timeout"/> or <see cref="PollOptions.MaxAttempts"/> is reached.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
	/// <remarks>
	/// <para>
	/// Call this from workflow code only: it creates durable timers and reads the time of the context, never the system clock, so that a replay takes the
	/// same path. <paramref name="check"/>, <paramref name="isDone"/> and <paramref name="suggestedDelay"/> must be as deterministic as the rest of the
	/// workflow. A failure of <paramref name="check"/> is not caught; give its step a retry policy for that.
	/// </para>
	/// <para>
	/// The last wait is cut to what is left of the timeout, so one check is made when the time is up.
	/// </para>
	/// </remarks>
	public static Task<TResult> PollUntilAsync<TResult>(
		this WorkflowRunContext context,
		string operation,
		Func<Task<TResult>> check,
		Func<TResult, bool> isDone,
		PollOptions options,
		Func<TResult, TimeSpan?>? suggestedDelay = null,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentException.ThrowIfNullOrWhiteSpace(operation);
		ArgumentNullException.ThrowIfNull(check);
		ArgumentNullException.ThrowIfNull(isDone);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(options.Interval, TimeSpan.Zero, nameof(options));
		ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxInterval, options.Interval, nameof(options));
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(options.Timeout, TimeSpan.Zero, nameof(options));
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxAttempts, nameof(options));
		if (!(options.Backoff >= 1) || double.IsInfinity(options.Backoff))
		{
			throw new ArgumentOutOfRangeException(nameof(options), "The backoff is a number of at least 1.");
		}

		return PollAsync();

		// ConfigureAwait(true) throughout: a workflow has to stay on the thread that replays it
		async Task<TResult> PollAsync()
		{
			DateTime started = context.CurrentUtcDateTime;
			TimeSpan interval = options.Interval;
			for (int attempt = 1; ; attempt++)
			{
				cancellationToken.ThrowIfCancellationRequested();
				TResult state = await check().ConfigureAwait(true);
				if (isDone(state))
				{
					return state;
				}

				TimeSpan left = options.Timeout - (context.CurrentUtcDateTime - started);
				if (left <= TimeSpan.Zero)
				{
					throw new TimeoutException($"Gave up waiting for {operation}: not done after {options.Timeout}.");
				}

				if (attempt == options.MaxAttempts)
				{
					throw new TimeoutException($"Gave up waiting for {operation}: not done after {options.MaxAttempts} checks.");
				}

				TimeSpan delay = suggestedDelay?.Invoke(state) is { } asked && asked > TimeSpan.Zero ? asked : interval;
				_ = await context.CreateTimer(context.CurrentUtcDateTime + (delay < left ? delay : left), true, cancellationToken).ConfigureAwait(true);

				// Compared before the product is taken, which could pass the range of TimeSpan
				interval = interval.Ticks >= options.MaxInterval.Ticks / options.Backoff ? options.MaxInterval : interval * options.Backoff;
			}
		}
	}
}
