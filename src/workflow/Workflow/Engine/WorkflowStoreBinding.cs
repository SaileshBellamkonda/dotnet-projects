// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Translates between the dispatchers' in-memory types and an <see cref="IWorkflowStore"/>, and supplies the
/// delegates both dispatchers are constructed from.
/// </summary>
/// <remarks>
/// This is the layer that lives in the engine, rather than in each provider, between the dispatchers and the store
/// SPI. The dispatchers
/// deal in live objects and know nothing about storage; the store deals in serialized envelopes and knows nothing
/// about replay. Everything in between happens here, in one place, so a provider never serializes and the
/// dispatchers never see a lock token.
/// <para>
/// Almost nothing here is a pass-through. Sequence numbers, the consumed-message set, message visibility times,
/// sub-workflow bootstraps, the published snapshot and the superseded-execution link are all <em>derived</em>,
/// and a wrong derivation produces a checkpoint the store accepts and silently mis-applies rather than an error.
/// The individual rules are documented where they are computed.
/// </para>
/// <para>
/// History events and message envelopes are always written and read as the engine's fixed JSON
/// (<see cref="JsonPayloadSerializer.Default"/>). The binding deliberately has no serializer setting: the host's
/// <see cref="IPayloadSerializer"/> covers user payloads only, so choosing another payload format can neither change
/// what a store holds nor make a claim unreadable by another worker, and two providers stay byte-compatible with each
/// other and with the histories already persisted.
/// </para>
/// </remarks>
public sealed partial class WorkflowStoreBinding
{
	// The name of the step dispatcher, which the step pool reports its metrics and logs under.
	private const string STEP_DISPATCHER = "steps";

	private const int BACKOFF_SECONDS = 5;
	private const int RETRY_DELAY_BASE_SECONDS = 1;
	private const int RETRY_DELAY_MAX_SECONDS = 300;

	// The engine's own history events and message envelopes are a fixed JSON wire format. They are deliberately NOT
	// read or written through the host's IPayloadSerializer: a custom payload serializer (any text format the host
	// likes for its workflow inputs and outputs) must never be able to change what a store holds as history, or
	// two workers sharing a store would stop being able to read each other's claims.
	private static readonly JsonPayloadSerializer _envelopeSerializer = JsonPayloadSerializer.Default;

	private readonly IWorkflowStore _store;

	/// <summary>Initializes a new instance of the <see cref="WorkflowStoreBinding"/> class.</summary>
	/// <param name="store">The store to translate to and from.</param>
	/// <exception cref="ArgumentNullException"><paramref name="store"/> is <see langword="null"/>.</exception>
	public WorkflowStoreBinding(IWorkflowStore store)
	{
		ArgumentNullException.ThrowIfNull(store);
		this._store = store;
	}

	/// <summary>Gets the time provider used to stamp new executions and snapshot updates.</summary>
	/// <remarks>Injected because a store may partition on the execution creation times it is given, which makes them routing keys rather than diagnostics.</remarks>
	public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

	/// <summary>Gets the logger of the claims that the binding gives up on by itself.</summary>
	internal ILogger Logger { get; init; } = NullLogger.Instance;

	/// <summary>Gets the meter those claims are counted on.</summary>
	internal Meter Meter { get; init; } = WorkflowEngineMeter.Instance;

	/// <summary>Gets which queue this binding claims from. Defaults to ordinary workflow work.</summary>
	/// <remarks>
	/// Workflow and entity work are queued separately, and a worker with no entity dispatcher must leave entity
	/// work untouched rather than claiming work it cannot run. A binding therefore claims from exactly one pool,
	/// and a worker that runs both wires one binding per pool.
	/// </remarks>
	public WorkflowWorkItemKind WorkItemKind { get; init; } = WorkflowWorkItemKind.Workflow;

	/// <summary>Gets the maximum number of times a claim whose payload cannot be read may be reclaimed before it is given up on outright. Defaults to ten; zero disables the cutoff (retries forever).</summary>
	/// <remarks>
	/// See <see cref="FetchWorkflowAsync"/>'s deserialize-failure branch: below this ceiling the claim still backs
	/// off and retries (a provider or serializer upgrade mid-rollout can resolve this on its own), and at the
	/// ceiling it is given up instead of retried forever. A workflow-kind claim of an execution still going fails it;
	/// one of a finished execution, and every entity-kind claim, is discarded. The exception is an entity claim whose
	/// history reads and which holds a lock release that does too: that one is returned with only its releases, so they
	/// are applied rather than lost.
	/// </remarks>
	public int MaxDeliveryAttempts { get; init; } = 10;

	/// <summary>Gets the starting delay before a failing item's first retry. Defaults to one second.</summary>
	/// <remarks>See <see cref="ComputeConfiguredRetryDelay"/> for how this doubles per consecutive failure up to <see cref="RetryDelayMax"/>.</remarks>
	public TimeSpan RetryDelayBase { get; init; } = TimeSpan.FromSeconds(RETRY_DELAY_BASE_SECONDS);

	/// <summary>Gets the longest a failing item's retry delay is allowed to grow to. Defaults to five minutes.</summary>
	public TimeSpan RetryDelayMax { get; init; } = TimeSpan.FromSeconds(RETRY_DELAY_MAX_SECONDS);

	/// <summary>Computes how many seconds a dispatch loop should pause after a fetch failure.</summary>
	/// <param name="exception">The failure observed.</param>
	/// <returns>The number of seconds to wait before trying again.</returns>
	/// <remarks>Delegates to <see cref="ComputeBackoffSeconds"/> — see its remarks for what backs off and why.</remarks>
	internal static int GetFetchBackoffSeconds(Exception exception) => ComputeBackoffSeconds(exception);

	/// <summary>Computes how many seconds a dispatch loop should pause after a processing failure.</summary>
	/// <param name="exception">The failure observed.</param>
	/// <returns>The number of seconds to wait before trying again.</returns>
	/// <remarks>Delegates to <see cref="ComputeBackoffSeconds"/> — see its remarks for what backs off and why.</remarks>
	internal static int GetProcessBackoffSeconds(Exception exception) => ComputeBackoffSeconds(exception);

	/// <summary>Computes the backoff a caller-supplied delay should apply for the next attempt of an item that has already failed <paramref name="dequeueCount"/> times, using the default one-second base and five-minute cap.</summary>
	/// <param name="dequeueCount">The item's current consecutive-failure streak — see <see cref="WorkflowClaim.DequeueCount"/>.</param>
	/// <returns>A delay doubling with each attempt, starting at one second and never exceeding five minutes.</returns>
	/// <remarks>
	/// Kept static, with the defaults hard-coded, for callers (tests, mainly) that want the delay a default-configured
	/// binding would compute without constructing one. <see cref="ComputeConfiguredRetryDelay"/> is what this
	/// binding's own call sites use instead, so a caller-configured <see cref="RetryDelayBase"/>/<see cref="RetryDelayMax"/>
	/// is honored rather than silently ignored.
	/// </remarks>
	internal static TimeSpan ComputeRetryDelay(int dequeueCount)
		=> ComputeRetryDelay(dequeueCount, TimeSpan.FromSeconds(RETRY_DELAY_BASE_SECONDS), TimeSpan.FromSeconds(RETRY_DELAY_MAX_SECONDS));

	/// <summary>Computes the backoff for the next attempt of an item that has already failed <paramref name="dequeueCount"/> times, doubling from <paramref name="baseDelay"/> up to <paramref name="maxDelay"/>.</summary>
	/// <param name="dequeueCount">The item's current consecutive-failure streak — see <see cref="WorkflowClaim.DequeueCount"/>.</param>
	/// <param name="baseDelay">The delay for the first attempt.</param>
	/// <param name="maxDelay">The longest the delay is allowed to grow to.</param>
	/// <returns>A delay doubling with each attempt, starting at <paramref name="baseDelay"/> and never exceeding <paramref name="maxDelay"/>.</returns>
	/// <remarks>
	/// Item-scoped, not loop-scoped: unlike <see cref="GetFetchBackoffSeconds"/>/<see cref="GetProcessBackoffSeconds"/>
	/// (which throttle how fast a dispatch loop retries against a struggling store), this throttles how fast one
	/// specific poisoned item comes back onto the queue — so a workflow whose body keeps throwing backs off on its
	/// own without slowing down every other, healthy workflow the same loop is fetching.
	/// </remarks>
	internal static TimeSpan ComputeRetryDelay(int dequeueCount, TimeSpan baseDelay, TimeSpan maxDelay)
	{
		int attempt = Math.Max(dequeueCount, 1);

		// The exponent itself is capped, not just the result, so the left shift below can never overflow even for
		// an implausibly long failure streak.
		int exponent = Math.Min(attempt - 1, 30);
		long baseSeconds = Math.Max((long)baseDelay.TotalSeconds, 0);
		long maxSeconds = Math.Max((long)maxDelay.TotalSeconds, 0);
		long seconds = Math.Min(baseSeconds << exponent, maxSeconds);
		return TimeSpan.FromSeconds(seconds);
	}

	/// <summary>Computes <see cref="ComputeRetryDelay(int, TimeSpan, TimeSpan)"/> against this binding's own configured <see cref="RetryDelayBase"/>/<see cref="RetryDelayMax"/>.</summary>
	private TimeSpan ComputeConfiguredRetryDelay(int dequeueCount) => ComputeRetryDelay(dequeueCount, RetryDelayBase, RetryDelayMax);

	/// <summary>Computes how many seconds a dispatch loop should pause after a failure.</summary>
	/// <param name="exception">The failure observed.</param>
	/// <returns>The number of seconds to wait before trying again.</returns>
	/// <remarks>
	/// Wiring the two callers above is not optional: the pump's backoff hooks default to no delay, so a binding
	/// that left them unset would hot-loop against a store that is down. Only a genuine store failure backs off at
	/// all — an ordinary body or step failure is not evidence the store is unhealthy, and already backs off on its
	/// own terms through <see cref="ComputeConfiguredRetryDelay"/> when the item is abandoned, so throttling the whole
	/// dispatch loop for it too would be a second, redundant penalty that also slows down every other, healthy
	/// item the same loop is fetching. Two store failures return zero for opposite reasons — a configuration error
	/// will never resolve by waiting, and a lost lease means another worker already owns the work, so fetching
	/// again immediately is exactly right.
	/// </remarks>
	private static int ComputeBackoffSeconds(Exception exception) => exception switch
	{
		WorkflowStoreConfigurationException => 0,
		LeaseLostException => 0,
		WorkflowStoreException => BACKOFF_SECONDS,
		_ => 0,
	};
}
