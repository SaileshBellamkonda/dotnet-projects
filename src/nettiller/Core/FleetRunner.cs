// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Runs one operation on many devices with a bounded number of them in flight at a time.
/// </summary>
/// <remarks>
/// <para>
/// <b>What it does.</b> The runner calls <see cref="INetTillerClient.ExecuteAsync{T}"/> once for each target, so a target goes through everything a call of the client goes through (the checks, the credentials, the filters, the
/// slot of the device, the connection, the close) and the drivers come from the registry of the client. The runner names no driver and no device type of its own. It adds the fleet: at most
/// <see cref="FleetOptions.MaxDegreeOfParallelism"/> targets are in flight, an optional limit applies to each target (<see cref="FleetOptions.PerTargetTimeout"/>), and the run can stop starting targets after the first
/// failure (<see cref="FleetOptions.StopOnFirstFailure"/>). One <see cref="FleetResult{T}"/> comes back for every target, whatever became of it; a target that fails does not fail the run.
/// </para>
/// <para>
/// <b>Devices.</b> How many sessions one device takes is not the business of the runner: the client takes the slots from its lease coordinator, so targets that name one device (the same address, or the same
/// <see cref="DeviceTarget.DeviceKey"/>) share the <see cref="NetTillerOptions.MaxConcurrentSessionsPerDevice"/> of the credential domain, whatever the degree of parallelism is. A target that has to wait for a slot waits inside the client, up to
/// <see cref="NetTillerOptions.SessionAcquireTimeout"/>, and holds one of the places of the run while it waits, so a fleet with many targets for one device needs a longer wait or fewer places.
/// </para>
/// <para>
/// <b>The session pool.</b> A run never pools its sessions. Each target opens one session, runs the operation on it and closes it, and the slot is free again when the target ends: the per-target call of the runner is
/// <see cref="INetTillerClient.ExecuteAsync{T}"/>, which does not take part in the pool of the client, and <see cref="FleetOptions"/> has no pool setting. With <see cref="NetTillerOptions.SessionPoolEnabled"/> off, the default, a run creates
/// no pool object, starts no timer for a pool and keeps no state between targets. With it on, the pool is neither used nor fed by the run; a session that earlier calls left idle in the pool holds the slot of its device, and
/// the client closes it when a target of the run is refused that slot, as it does for every call that does not use the pool.
/// </para>
/// <para>
/// <b>Cancelling.</b> Cancelling the run is not an error. <see cref="RunAsync{T}"/> and <see cref="RunStreamingAsync{T}"/> report every target that has no result yet, at once, without waiting for the sessions: as
/// <see cref="FleetOutcome.Cancelled"/>, or, for a target whose operation had already returned and whose call was still ending (the session closing), as <see cref="FleetOutcome.Succeeded"/> with the value of the operation and
/// <see cref="FleetResult{T}.CloseCancelled"/> set. The calls that were in flight are cancelled, and each of them closes its session and releases its slot on its own, as a cancelled call of the client does, bounded by
/// <see cref="NetTillerOptions.SessionCloseTimeout"/>. The run has nothing to throw about those closes: the runner keeps reading the outcome of every call it started, so a call that fails after the run returned is read and dropped,
/// and a close that fails after the cancellation is never reported. A target whose call ended well, and whose result had not been recorded yet when the cancellation arrived, is reported as <see cref="FleetOutcome.Succeeded"/> with the
/// value of the call and without the flag; a target whose call ended badly at that moment is reported as <see cref="FleetOutcome.Cancelled"/> with no value. A host filter of the client can replace the value of a flagged target or fail
/// after the cancellation, and neither is reported. Targets that were not started are never started after the cancellation. A token that is already cancelled gives a run in which every target is cancelled.
/// </para>
/// <para>
/// <b>The limit of a target.</b> With <see cref="FleetOptions.PerTargetTimeout"/> the token of each call is cancelled when the time runs out, and the target gets <see cref="FleetOutcome.TimedOut"/> once its call has ended, so the
/// session is closed and the slot released before the next target takes the place. Only the slow target is affected; the others go on. Nothing else cancels a single target.
/// </para>
/// <para>
/// <b>Threads.</b> The workers of a run start on the thread pool, so neither the client nor the operation is ever called on the thread that called <see cref="RunAsync{T}"/> or enumerated <see cref="RunStreamingAsync{T}"/>, whatever they
/// do before their first await. The operation is called from several threads at the same time, for different targets, and has to be safe for that; it receives the target it runs for. An operation has to observe the token it is given: the
/// token is cancelled when the run is cancelled and when <see cref="FleetOptions.PerTargetTimeout"/> elapses, and a target whose operation ignores it keeps its place in the run until the operation returns. An instance of the
/// runner holds no state of a run, so it can be shared and can start several runs.
/// </para>
/// <para>
/// <b>Registration.</b> <c>AddNetTiller</c> registers a runner for each credential domain, as a singleton over the client of the domain (the client without a service key for the default domain, and the client with the same key for a keyed domain) and the
/// <see cref="TimeProvider"/> of the container, so a host takes it from the container instead of making it. It is one of the default groups, so <c>RemoveDefaults</c> removes it, for the credential domain of the builder it is called on. The runner is made when it is first
/// asked for, and a host that never asks for it never makes it. A runner that the host registered before <c>AddNetTiller</c> keeps its place, and <c>RemoveDefaults</c> leaves it alone.
/// </para>
/// </remarks>
public sealed class FleetRunner
{
	private readonly INetTillerClient _client;

	private readonly TimeProvider _timeProvider;

	/// <summary>Initializes a new instance of the <see cref="FleetRunner"/> class.</summary>
	/// <param name="client">The client every target is run through; it is not disposed by the runner.</param>
	/// <param name="timeProvider">The clock of the times in the results and of <see cref="FleetOptions.PerTargetTimeout"/>, or <see langword="null"/> for the system clock.</param>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	public FleetRunner(INetTillerClient client, TimeProvider? timeProvider = null)
	{
		ArgumentNullException.ThrowIfNull(client);

		_client = client;
		_timeProvider = timeProvider ?? TimeProvider.System;
	}

	/// <summary>Runs an operation on every target and returns one result per target, in the order of the targets.</summary>
	/// <typeparam name="T">The type the operation returns.</typeparam>
	/// <param name="targets">The devices. The sequence is read once, before anything is started; the same device may appear more than once, and each entry is a target of its own.</param>
	/// <param name="operation">The operation, called with the target, its open session and a token; see the remarks of <see cref="FleetRunner"/> for what it has to be safe for.</param>
	/// <param name="options">The options of the run, or <see langword="null"/> for the defaults.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete. Cancelling it does not throw: the targets without a result get <see cref="FleetOutcome.Cancelled"/>.</param>
	/// <returns>A task that returns the results when every target has one. An empty list of targets gives an empty list.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="targets"/> or <paramref name="operation"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="targets"/> holds a <see langword="null"/> entry.</exception>
	/// <remarks>
	/// <para>
	/// A call for a target that fails, in the operation or before it (a target the client refuses, a connection that cannot be made, a slot that does not become free), is reported in the result of that target. The task is faulted only
	/// by a problem with the arguments, which is thrown by the call itself before anything is started, or by a defect of the runner.
	/// </para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	public Task<IReadOnlyList<FleetResult<T>>> RunAsync<T>(
		IEnumerable<DeviceTarget> targets,
		Func<DeviceTarget, DeviceSession, CancellationToken, Task<T>> operation,
		FleetOptions? options = null,
		CancellationToken cancellationToken = default)
	{
		DeviceTarget[] list = Check(targets, operation);

		return RunToListAsync(list, operation, options ?? new FleetOptions(), cancellationToken);
	}

	/// <summary>Runs an operation on every target and returns the results as the targets end.</summary>
	/// <typeparam name="T">The type the operation returns.</typeparam>
	/// <param name="targets">The devices. The sequence is read once, before anything is started; the same device may appear more than once, and each entry is a target of its own.</param>
	/// <param name="operation">The operation, called with the target, its open session and a token; see the remarks of <see cref="FleetRunner"/> for what it has to be safe for.</param>
	/// <param name="options">The options of the run, or <see langword="null"/> for the defaults.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete. Cancelling it does not throw: the sequence goes on with a <see cref="FleetOutcome.Cancelled"/> result for every target without a result, and ends.</param>
	/// <returns>A sequence of one result per target, in the order the targets ended; <see cref="FleetResult{T}.Index"/> says which target a result is for. It ends when every target has a result.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="targets"/> or <paramref name="operation"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="targets"/> holds a <see langword="null"/> entry.</exception>
	/// <remarks>
	/// <para>
	/// The run starts when the sequence is first enumerated, and every enumeration is a run of its own. A caller that stops enumerating early, by leaving the loop or disposing the enumerator, ends the run: the targets that are in flight are cancelled, and the others are
	/// never started. The results the caller has not read are dropped.
	/// </para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter. The token that <c>WithCancellation</c> gives the enumerator is joined with it.</para>
	/// </remarks>
	public IAsyncEnumerable<FleetResult<T>> RunStreamingAsync<T>(
		IEnumerable<DeviceTarget> targets,
		Func<DeviceTarget, DeviceSession, CancellationToken, Task<T>> operation,
		FleetOptions? options = null,
		CancellationToken cancellationToken = default)
	{
		DeviceTarget[] list = Check(targets, operation);

		return RunToStreamAsync(list, operation, options ?? new FleetOptions(), cancellationToken);
	}

	// The arguments are checked by the public method itself, not by the task or the iterator it starts, so that a caller sees the exception at the call.
	private static DeviceTarget[] Check<T>(IEnumerable<DeviceTarget> targets, Func<DeviceTarget, DeviceSession, CancellationToken, Task<T>> operation)
	{
		ArgumentNullException.ThrowIfNull(targets);
		ArgumentNullException.ThrowIfNull(operation);

		DeviceTarget[] list = [.. targets];
		if (Array.Exists(list, static target => target is null))
		{
			throw new ArgumentException("The targets must not hold a null entry.", nameof(targets));
		}

		return list;
	}

	private async Task<IReadOnlyList<FleetResult<T>>> RunToListAsync<T>(DeviceTarget[] targets, Func<DeviceTarget, DeviceSession, CancellationToken, Task<T>> operation, FleetOptions options, CancellationToken cancellationToken)
	{
		FleetRun<T> run = new(_client, _timeProvider, targets, operation, options, cancellationToken);
		run.Start();
		await run.WaitAsync().ConfigureAwait(false);

		return run.Results;
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The run owns the source and disposes it when the last call has ended, which can be after this iterator has ended.")]
	private async IAsyncEnumerable<FleetResult<T>> RunToStreamAsync<T>(
		DeviceTarget[] targets,
		Func<DeviceTarget, DeviceSession, CancellationToken, Task<T>> operation,
		FleetOptions options,
		[EnumeratorCancellation] CancellationToken cancellationToken)
	{
		Channel<FleetResult<T>> results = Channel.CreateUnbounded<FleetResult<T>>(new UnboundedChannelOptions { SingleReader = true });
		CancellationTokenSource abort = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		FleetRun<T> run = new(_client, _timeProvider, targets, operation, options, abort.Token, results.Writer, abort);
		run.Start();
		try
		{
			// The reader ignores the token on purpose: a cancellation fills the empty slots, which writes their cancelled results and completes the channel, so the loop ends by itself.
			await foreach (FleetResult<T> result in results.Reader.ReadAllAsync(CancellationToken.None).ConfigureAwait(false))
			{
				yield return result;
			}
		}
		finally
		{
			// A caller that stopped reading ends the run; after a complete run this does nothing.
			if (!run.IsCompleted)
			{
				run.Abort();
			}
		}
	}
}
