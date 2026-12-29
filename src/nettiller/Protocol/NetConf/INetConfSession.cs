// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// A held session with one device. Each method is its own governed operation; the disposal closes the session and releases its slot.
/// </summary>
/// <remarks>Specification: RFC 6241 sections 7 and 8. A dry run is asked for with <see cref="NetConfEditRequest.DryRun"/>.</remarks>
public interface INetConfSession : IAsyncDisposable
{
	/// <summary>Gets what the device said it can do.</summary>
	/// <value>The capabilities of this session.</value>
	NetConfCapabilities Capabilities { get; }

	/// <summary>Reads the running configuration and the state data.</summary>
	/// <param name="filter">The part of the data to return, or <see langword="null"/> for all of it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer of the device.</returns>
	/// <remarks>RFC 6241 section 7.7.</remarks>
	Task<NetConfResult> GetAsync(NetConfFilter? filter = null, CancellationToken cancellationToken = default);

	/// <summary>Reads a configuration datastore.</summary>
	/// <param name="source">The datastore to read.</param>
	/// <param name="filter">The part of the data to return, or <see langword="null"/> for all of it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer of the device.</returns>
	/// <remarks>RFC 6241 section 7.1.</remarks>
	Task<NetConfResult> GetConfigAsync(NetConfDatastore source, NetConfFilter? filter = null, CancellationToken cancellationToken = default);

	/// <summary>Locks a datastore against the changes of other sessions.</summary>
	/// <param name="datastore">The datastore.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer of the device.</returns>
	/// <remarks>RFC 6241 section 7.5. The disposal of the session releases the lock.</remarks>
	Task<NetConfResult> LockAsync(NetConfDatastore datastore, CancellationToken cancellationToken = default);

	/// <summary>Releases a lock of this session.</summary>
	/// <param name="datastore">The datastore.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer of the device.</returns>
	/// <remarks>RFC 6241 section 7.6.</remarks>
	Task<NetConfResult> UnlockAsync(NetConfDatastore datastore, CancellationToken cancellationToken = default);

	/// <summary>Edits a datastore, without a lock or a commit of its own.</summary>
	/// <param name="request">The change.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer of the device.</returns>
	/// <remarks>RFC 6241 section 7.2. <see cref="NetConfEditRequest.Validate"/> and <see cref="NetConfEditRequest.SaveToStartup"/> belong to a transaction and are not used here.</remarks>
	Task<NetConfResult> EditConfigAsync(NetConfEditRequest request, CancellationToken cancellationToken = default);

	/// <summary>Validates a datastore.</summary>
	/// <param name="source">The datastore to validate.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer of the device.</returns>
	/// <remarks>RFC 6241 section 8.6.</remarks>
	Task<NetConfResult> ValidateAsync(NetConfDatastore source, CancellationToken cancellationToken = default);

	/// <summary>Commits the candidate datastore.</summary>
	/// <param name="confirmTimeout">How long the device waits for a confirmation; <see langword="null"/> for a commit that needs none.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer of the device.</returns>
	/// <remarks>RFC 6241 sections 8.3 and 8.4. A confirmed commit of a held session has no persist token: a later call without a timeout on this session confirms it, and the end of the session reverts it.</remarks>
	Task<NetConfResult> CommitAsync(TimeSpan? confirmTimeout = null, CancellationToken cancellationToken = default);

	/// <summary>Resets the candidate datastore to the running configuration.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer of the device.</returns>
	/// <remarks>RFC 6241 section 8.3.4.2.</remarks>
	Task<NetConfResult> DiscardChangesAsync(CancellationToken cancellationToken = default);
}
