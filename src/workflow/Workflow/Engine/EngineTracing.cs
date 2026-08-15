// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// The engine's one <see cref="System.Diagnostics.ActivitySource"/>, plus the span vocabulary and the
/// context-propagation helpers every dispatcher shares.
/// </summary>
/// <remarks>
/// One file, like <see cref="EngineLog"/> and <see cref="EngineMetrics"/>, so the span names and attribute keys —
/// operator-visible contract — stay in one place.
/// <para>
/// <strong>There is no OpenTelemetry semantic convention for durable execution.</strong> The registry has no
/// namespace for workflow orchestration and the trace conventions have no orchestration section, so following
/// OTel's durable-task conventions can only mean two things, and both are done here: obey the general OTel
/// span-naming rule — a name identifies an interesting <em>class</em> of spans, never an instance, so ids go in
/// attributes and never in the name — and mirror the de-facto shape the Durable Task Framework established
/// (<c>{operation}:{name}</c>, Producer at the scheduling side, Server at the executing side), translated into this
/// repo's own vocabulary.
/// </para>
/// <para>
/// Attribute keys share the <c>workflow.</c> root and the exact spellings <see cref="EngineMetrics"/> already uses
/// for its tags, so a span and a metric describing the same thing can be joined without a translation table.
/// Instance and execution ids <em>are</em> attributes here, unlike in metrics: a span is one operation, not a
/// pre-aggregated series, so it has no cardinality budget to blow.
/// </para>
/// </remarks>
internal static class EngineTracing
{
	/// <summary>The name every engine span is published under.</summary>
	internal const string SOURCE_NAME = "GoldBull.Workflow.Engine";

	// ---- Span name prefixes. The suffix is always a catalog-resolved name, never a caller-supplied string. ----

	/// <summary>Prefixes the span a client emits when it asks for a new workflow instance.</summary>
	internal const string CREATE_WORKFLOW_SPAN = "create_workflow";

	/// <summary>Prefixes the span covering one generation of a workflow body.</summary>
	internal const string WORKFLOW_SPAN = "workflow";

	/// <summary>Prefixes the span covering one step dispatch.</summary>
	internal const string STEP_SPAN = "step";

	/// <summary>The span a client emits when it asks for a rewind. Unsuffixed — a rewind targets an instance, and an instance id must never be in a span name.</summary>
	internal const string REWIND_WORKFLOW_SPAN = "rewind_workflow";

	/// <summary>The span a client emits when it asks for an execution to be run again from a task. Unsuffixed, as <see cref="REWIND_WORKFLOW_SPAN"/> is.</summary>
	internal const string RERUN_WORKFLOW_SPAN = "rerun_workflow";

	/// <summary>The span covering one dispatched durable-entity batch.</summary>
	/// <remarks>One span per batch, not per operation: the batch is what holds the lease and commits as one transaction, and the operations in it are a synchronous fold with no waiting of their own to show.</remarks>
	internal const string ENTITY_SPAN = "entity";

	// ---- Attribute keys. ----

	/// <summary>Attribute carrying the workflow instance id.</summary>
	internal const string INSTANCE_ID_ATTRIBUTE = "workflow.instance_id";

	/// <summary>Attribute carrying the execution (generation) id.</summary>
	internal const string EXECUTION_ID_ATTRIBUTE = "workflow.execution_id";

	/// <summary>Attribute carrying the scheduled task id a step or sub-workflow correlates on.</summary>
	internal const string TASK_ID_ATTRIBUTE = "workflow.task_id";

	/// <summary>Attribute carrying a failure's bounded <see cref="FailureCategory"/>, wherever one was captured.</summary>
	/// <remarks>Safe as a span attribute precisely because it is a fixed, small enum rather than the unbounded <see cref="FailureDetails.ErrorType"/> string.</remarks>
	internal const string FAILURE_CATEGORY_ATTRIBUTE = "workflow.failure_category";

	/// <summary>The longest <c>tracestate</c> that is persisted; anything longer is dropped.</summary>
	/// <remarks>The W3C floor every vendor must be able to propagate, so nothing conformant is lost — see <see cref="History.StepScheduledRecord.TraceState"/>.</remarks>
	internal const int MAX_TRACE_STATE_LENGTH = 512;

	/// <summary>Gets the source every engine span is started from, unless a caller injects its own.</summary>
	internal static ActivitySource Source { get; } = new(SOURCE_NAME);

	/// <summary>Builds a span name from an operation and a resolved name, keeping the name out of it when it has not been resolved.</summary>
	/// <param name="operation">One of the <c>*_SPAN</c> prefixes.</param>
	/// <param name="resolvedName">A workflow or step name that the registration catalog resolved.</param>
	/// <returns>The span name.</returns>
	/// <remarks>
	/// The same bound <see cref="EngineMetrics"/> applies to its name tags, for the same reason one level up: an
	/// unresolvable name is a free-form caller string, and OTel's naming rule calls an identifier in a span name
	/// the archetypal excessive-cardinality mistake.
	/// </remarks>
	internal static string SpanName(string operation, string resolvedName) => $"{operation}:{resolvedName}";

	/// <summary>Reads the current activity's W3C context as the pair of strings a history record persists.</summary>
	/// <returns>The <c>traceparent</c> and <c>tracestate</c>, both <see langword="null"/> when nothing is being traced.</returns>
	/// <remarks><c>tracestate</c> is dropped rather than truncated when it is too long: a truncated one is not valid W3C, and a malformed value is worse than none.</remarks>
	internal static (string? TraceParent, string? TraceState) CaptureCurrent() => Capture(Activity.Current);

	/// <summary>Reads one activity's W3C context as the pair of strings a history record persists.</summary>
	/// <param name="activity">The activity to read, or <see langword="null"/>.</param>
	/// <returns>The <c>traceparent</c> and <c>tracestate</c>, both <see langword="null"/> when <paramref name="activity"/> is <see langword="null"/>.</returns>
	internal static (string? TraceParent, string? TraceState) Capture(Activity? activity)
	{
		if (activity is null)
		{
			return (null, null);
		}

		string? traceState = activity.TraceStateString;
		return (activity.Id, traceState is { Length: > MAX_TRACE_STATE_LENGTH } ? null : traceState);
	}

	/// <summary>Parses a persisted W3C context back into something a span can be parented or linked from.</summary>
	/// <param name="traceParent">The persisted <c>traceparent</c>, or <see langword="null"/>.</param>
	/// <param name="traceState">The persisted <c>tracestate</c>, or <see langword="null"/>.</param>
	/// <returns>The parsed context, or <c>default</c> if there was none or it was malformed.</returns>
	/// <remarks>
	/// Parsed as <em>remote</em>, because it genuinely is: it crossed a durable store, and usually a process. A
	/// malformed value degrades to <c>default</c> rather than throwing — history written by an older build has no
	/// context at all, and that must stay a non-event.
	/// </remarks>
	internal static ActivityContext ParseContext(string? traceParent, string? traceState)
		=> !string.IsNullOrEmpty(traceParent) && ActivityContext.TryParse(traceParent, traceState, isRemote: true, out ActivityContext context)
			? context
			: default;

	/// <summary>Starts a span under an explicit parent, and under <em>no</em> parent when there is none.</summary>
	/// <param name="source">The source to start from.</param>
	/// <param name="name">The span name.</param>
	/// <param name="kind">The span kind.</param>
	/// <param name="parent">The parsed parent context, or <c>default</c> for a root span.</param>
	/// <param name="links">Links to attach, or <see langword="null"/> for none.</param>
	/// <returns>The started span, or <see langword="null"/> if nothing is listening.</returns>
	/// <remarks>
	/// <strong>The reason this helper exists at all:</strong> <c>StartActivity</c> falls back to
	/// <see cref="Activity.Current"/> whenever the context it is given is <c>default</c> — and on the dispatch path
	/// <see cref="Activity.Current"/> is very often <em>not</em> null but is entirely unrelated. The pump hands each
	/// work item to <see cref="Task.Run(Func{Task})"/>, which flows the ambient
	/// <see cref="System.Threading.ExecutionContext"/> captured when the worker started, so every turn with no
	/// persisted parent would silently attach to whatever the host was doing at startup and stay there for the
	/// process's whole life. That is the common case, not an edge: no history written before this shipped carries a
	/// context. Clearing <see cref="Activity.Current"/> across the call is the only way to say "root" and mean it.
	/// <para>
	/// The previous ambient activity is restored only when nothing was started, so a started span is left current
	/// for its own scope, as every caller's <see langword="using"/> expects.
	/// </para>
	/// </remarks>
	internal static Activity? StartRooted(ActivitySource source, string name, ActivityKind kind, ActivityContext parent, IEnumerable<ActivityLink>? links = null)
	{
		if (parent != default)
		{
			return source.StartActivity(name, kind, parent, links: links);
		}

		Activity? ambient = Activity.Current;
		Activity.Current = null;
		Activity? started = source.StartActivity(name, kind, default(ActivityContext), links: links);
		if (started is null)
		{
			Activity.Current = ambient;
		}

		return started;
	}
}
