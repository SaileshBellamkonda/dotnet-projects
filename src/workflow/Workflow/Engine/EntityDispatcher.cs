// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Fetches durable-entity work items, applies the claimed batch's operations to the entity's state one at a
/// time, and commits the result as a new execution.
/// </summary>
/// <remarks>
/// The third dispatcher, alongside
/// <see cref="WorkflowDispatcher"/> and <see cref="StepDispatcher"/>, and structurally the simplest of the three:
/// an entity has no replay, no history to reconcile against and no awaited tasks, so a batch is a straight
/// sequential fold over the messages the claim delivered.
/// <para>
/// <strong>Entities claim from their own pool, and that is a precondition rather than a tuning choice</strong>
/// An entity batch holds its work item far longer than a typical workflow turn, so sharing a pool
/// would let one hot entity starve workflow dispatch; the store expresses the split as
/// <see cref="WorkflowWorkItemKind"/>, which in PostgreSQL selects one of two partial indexes.
/// </para>
/// <para>
/// <strong>An entity is an ordinary workflow instance, and its state is the current execution's input.</strong>
/// Every batch therefore commits a <em>new</em> execution carrying the state forward — the perpetual
/// continue-as-new rotation — which is also what makes the state readable by
/// <c>FN_GET_ENTITY</c> without the store knowing anything about entities beyond the shape of the instance id.
/// </para>
/// <para>
/// <strong>What a batch does not do is queue.</strong> An earlier design carried undrained operations forward
/// inside the execution's input; bounding the claim itself removed the need. Messages beyond the bound simply
/// stay in the inbox, and because a checkpoint recomputes an instance's visibility from a fresh scan of that
/// inbox, the remainder re-reveals the entity the moment this batch commits. No continuation marker, no reserved
/// operation names, and no backlog rewritten on every rotation.
/// </para>
/// </remarks>
public sealed partial class EntityDispatcher : IDisposable
{
	private const int DEFAULT_MAX_CONCURRENT_WORK_ITEMS = 20;
	private const int DEFAULT_MAX_DELIVERY_ATTEMPTS = 10;

	/// <summary>The <see cref="DispatchContext"/> key under which the batch's entity name is stashed.</summary>
	/// <remarks>
	/// Named rather than type-keyed: <see cref="DispatchContext.SetProperty{T}(T)"/>'s type-keyed overload would
	/// collide entity name with <see cref="ENTITY_KEY_PROPERTY"/>, since both are plain <see cref="string"/>
	/// values. Read with <c>context.GetProperty&lt;string&gt;(EntityDispatcher.ENTITY_NAME_PROPERTY)</c>.
	/// </remarks>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "UPPER_SNAKE_CASE is this codebase's convention for every const field, per docs/dev/code-standards.md.")]
	public const string ENTITY_NAME_PROPERTY = "EntityName";

	/// <summary>The <see cref="DispatchContext"/> key under which the batch's entity key is stashed.</summary>
	/// <remarks>See <see cref="ENTITY_NAME_PROPERTY"/> for why this is named rather than type-keyed.</remarks>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "UPPER_SNAKE_CASE is this codebase's convention for every const field, per docs/dev/code-standards.md.")]
	public const string ENTITY_KEY_PROPERTY = "EntityKey";

	private readonly string _name;
	private readonly Func<TimeSpan, CancellationToken, Task<WorkflowWorkItem?>> _fetch;
	private readonly Func<WorkflowCheckpointRequest, Task> _checkpoint;
	private readonly RegisteredInstanceCatalog<EntityDefinition> _catalog;
	private readonly DispatchPipeline _pipeline = new();
	private WorkItemPump<WorkflowWorkItem>? _pump;
	private bool _disposed;

	/// <summary>Initializes a new instance of the <see cref="EntityDispatcher"/> class.</summary>
	/// <param name="name">A name identifying this dispatcher for logging and diagnostics.</param>
	/// <param name="fetch">Fetches the next entity work item, waiting up to the given timeout; returns <see langword="null"/> if none is available.</param>
	/// <param name="checkpoint">Atomically persists one dispatched batch's result.</param>
	/// <param name="catalog">Resolves an <see cref="EntityDefinition"/> by the registered entity name parsed from the instance id.</param>
	/// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="fetch"/>, <paramref name="checkpoint"/>, or <paramref name="catalog"/> is <see langword="null"/>.</exception>
	public EntityDispatcher(
		string name,
		Func<TimeSpan, CancellationToken, Task<WorkflowWorkItem?>> fetch,
		Func<WorkflowCheckpointRequest, Task> checkpoint,
		RegisteredInstanceCatalog<EntityDefinition> catalog)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(fetch);
		ArgumentNullException.ThrowIfNull(checkpoint);
		ArgumentNullException.ThrowIfNull(catalog);

		this._name = name;
		this._fetch = fetch;
		this._checkpoint = checkpoint;
		this._catalog = catalog;
	}

	/// <summary>Adds a middleware component every batch dispatch runs through.</summary>
	/// <param name="middleware">The middleware; its second parameter continues to the next component, ending in the engine's own batch fold.</param>
	/// <remarks>
	/// The first component added is the <em>outermost</em>: it runs first on the way in and last on the way out,
	/// with each later component nested inside it. Registration order is therefore also execution order.
	/// <para>
	/// Unlike <see cref="WorkflowDispatcher"/> (once per generation) or <see cref="StepDispatcher"/> (once per
	/// work item), an entity has no generations or individual invocations to run the pipeline around — one run
	/// wraps the whole claimed batch, from entity/definition resolution through every operation the batch folds
	/// over. A component that never calls its continuation leaves the batch unchanged: it still commits (or
	/// rotates, if nothing was ever there), just with no operation applied — the same "silent middleware must not
	/// look like success" accounting <see cref="StepDispatcher.Use"/> applies to a step's own short-circuit.
	/// </para>
	/// </remarks>
	public void Use(Func<DispatchContext, Func<Task>, Task> middleware)
	{
		ArgumentNullException.ThrowIfNull(middleware);
		_pipeline.Use(middleware);
	}

	/// <summary>Gets the maximum number of entity work items processed concurrently.</summary>
	/// <remarks>Different entities are unordered with respect to each other, so they dispatch concurrently; two operations on the <em>same</em> entity never do, because one exclusive claim covers the whole batch.</remarks>
	public int MaxConcurrentWorkItems { get; init; } = DEFAULT_MAX_CONCURRENT_WORK_ITEMS;

	/// <summary>Gets the number of independent fetch/dispatch loops this dispatcher runs.</summary>
	public int DispatcherCount { get; init; } = 1;

	/// <summary>Gets the hook invoked to hand a fetched work item back without processing it.</summary>
	public Func<WorkflowWorkItem, Task>? ReleaseWorkItem { get; init; }

	/// <summary>Gets the hook invoked when a work item's processing fails, before <see cref="ReleaseWorkItem"/>.</summary>
	public Func<WorkflowWorkItem, Task>? AbandonWorkItem { get; init; }

	/// <summary>Gets the maximum number of times an unregistered entity's batch may be claimed before it is parked instead of retried again. Defaults to ten; zero disables the cutoff (parks on first sight).</summary>
	/// <remarks>
	/// Read from <see cref="WorkflowWorkItem.DequeueCount"/> — see <see cref="WorkflowDispatcher.MaxDeliveryAttempts"/>
	/// for why this is a consecutive-failure streak, not a lifetime total. Below this ceiling, an unregistered
	/// name is retried (thrown as <see cref="WorkAbortedException"/>, letting the pump abandon it with a growing
	/// delay) rather than parked outright — safe now that abandon holds a claim back by that delay instead of
	/// resetting its visibility to the oldest pending message, which is what made parking on first sight the only
	/// safe choice before backoff-on-abandon existed (see the call site's own remarks).
	/// </remarks>
	public int MaxDeliveryAttempts { get; init; } = DEFAULT_MAX_DELIVERY_ATTEMPTS;

	/// <summary>Gets the hook invoked periodically to extend a work item's lease while its batch runs, or <see langword="null"/> if this dispatcher's provider has no lease to renew.</summary>
	/// <remarks>Matters more here than for a workflow turn: an entity batch applies many operations under one lease, so it is the dispatcher most likely to outlive its lock without renewal.</remarks>
	public Func<WorkflowWorkItem, CancellationToken, Task>? RenewWorkItem { get; init; }

	/// <summary>Gets the minimum delay between successive lock-renewal attempts.</summary>
	public TimeSpan MinRenewalInterval { get; init; } = TimeSpan.FromSeconds(5);

	/// <summary>Gets the maximum delay between successive lock-renewal attempts.</summary>
	public TimeSpan MaxRenewalInterval { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets how far ahead of a work item's lock expiry a renewal is attempted.</summary>
	public TimeSpan RenewalSafetyMargin { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets the function computing how many seconds to back off after a fetch failure.</summary>
	public Func<Exception, int> GetFetchBackoffSeconds { get; init; } = static _ => 0;

	/// <summary>Gets the function computing how many seconds to back off after a processing failure.</summary>
	public Func<Exception, int> GetProcessBackoffSeconds { get; init; } = static _ => 0;

	/// <summary>Gets the longest a single dispatch loop's own backoff delay is allowed to grow to. Defaults to one minute.</summary>
	public TimeSpan MaxBackoff { get; init; } = TimeSpan.FromMinutes(1);

	/// <summary>Gets how long a message deferred by a held critical section waits before it is redelivered. Defaults to five seconds.</summary>
	/// <remarks>
	/// An entity inside somebody else's critical section cannot act on anything but that holder's calls, so
	/// everything else is re-sent to itself with this delay. It is a poll rather than a wakeup, deliberately:
	/// the alternative is a durable waiter list on every entity, which costs a write on every lock operation to
	/// remove a latency nobody inside a critical section is waiting on.
	/// </remarks>
	public TimeSpan DeferredMessageRetryInterval { get; init; } = TimeSpan.FromSeconds(5);

	/// <summary>Gets the timeout passed to the fetch delegate on every call.</summary>
	public TimeSpan FetchTimeout { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets the maximum time a graceful <see cref="StopAsync"/> waits for in-flight work to finish.</summary>
	public TimeSpan GracefulStopTimeout { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets the factory used to create a DI scope for each dispatched batch, or <see langword="null"/> to resolve without a scope.</summary>
	/// <remarks>One scope spans the whole batch, not one per operation: a batch is one unit of work and commits as one transaction, so a scoped dependency that differed between two operations in it would be observing a boundary the storage layer does not have.</remarks>
	public IServiceScopeFactory? ServiceScopeFactory { get; init; }

	/// <summary>Gets the serializer used for operation replies and requested-effect payloads.</summary>
	public IPayloadSerializer PayloadSerializer { get; init; } = JsonPayloadSerializer.Default;

	/// <summary>Gets the time provider driving every marker timestamp and backoff delay.</summary>
	public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

	/// <summary>Gets the logger this dispatcher reports failures to.</summary>
	public ILogger Logger { get; init; } = NullLogger.Instance;

	/// <summary>Gets the meter this dispatcher's pump publishes metrics to.</summary>
	public Meter Meter { get; init; } = WorkflowEngineMeter.Instance;

	/// <summary>Gets the source this dispatcher's per-batch spans are started from. Defaults to the engine's shared source.</summary>
	public ActivitySource ActivitySource { get; init; } = EngineTracing.Source;

	/// <summary>Gets the instrument set for <see cref="Meter"/>, materialized on first use.</summary>
	/// <remarks><see cref="Meter"/> is <see langword="init"/>-only and therefore set after the constructor runs, so this must never be built eagerly.</remarks>
	private EngineMetrics Metrics => field ??= EngineMetrics.For(Meter);

	/// <summary>Gets a value indicating whether this dispatcher's fetch/dispatch loops are currently running.</summary>
	internal bool IsRunning => _pump?.IsRunning ?? false;

	/// <summary>Starts <see cref="DispatcherCount"/> independent fetch/dispatch loops.</summary>
	/// <param name="cancellationToken">A token to observe while acquiring the internal start lock.</param>
	/// <returns>A task that completes once every loop has been launched.</returns>
	public async Task StartAsync(CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);
		_pump ??= BuildPump();
		await _pump.StartAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Stops every running fetch/dispatch loop.</summary>
	/// <param name="forced"><see langword="true"/> to return without waiting for in-flight batches; <see langword="false"/> to wait up to <see cref="GracefulStopTimeout"/>.</param>
	/// <param name="cancellationToken">A token to observe while stopping.</param>
	/// <returns>A task that completes once every loop has stopped.</returns>
	public async Task StopAsync(bool forced, CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);
		if (_pump is not null)
		{
			await _pump.StopAsync(forced, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}

		_disposed = true;
		_pump?.Dispose();
		GC.SuppressFinalize(this);
	}
}
