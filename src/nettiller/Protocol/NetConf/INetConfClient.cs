// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// Calls the NETCONF server of a device over TLS. Each call runs as a governed operation of the credential domain.
/// </summary>
/// <remarks>
/// <para>Specification: RFC 6241 and RFC 7589.</para>
/// <para>A call that takes a target is complete in itself. <see cref="OpenAsync"/> holds one session for a sequence that the caller composes.</para>
/// </remarks>
public interface INetConfClient
{
	/// <summary>Reads the running configuration and the state data.</summary>
	/// <param name="target">The device.</param>
	/// <param name="filter">The part of the data to return, or <see langword="null"/> for all of it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer of the device.</returns>
	/// <remarks>RFC 6241 section 7.7.</remarks>
	Task<NetConfResult> GetAsync(DeviceTarget target, NetConfFilter? filter = null, CancellationToken cancellationToken = default);

	/// <summary>Reads a configuration datastore.</summary>
	/// <param name="target">The device.</param>
	/// <param name="source">The datastore to read.</param>
	/// <param name="filter">The part of the data to return, or <see langword="null"/> for all of it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer of the device.</returns>
	/// <remarks>RFC 6241 section 7.1.</remarks>
	Task<NetConfResult> GetConfigAsync(DeviceTarget target, NetConfDatastore source, NetConfFilter? filter = null, CancellationToken cancellationToken = default);

	/// <summary>Reads the capabilities of a device.</summary>
	/// <param name="target">The device.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the capabilities.</returns>
	/// <remarks>RFC 6241 section 8.1.</remarks>
	Task<NetConfCapabilities> GetCapabilitiesAsync(DeviceTarget target, CancellationToken cancellationToken = default);

	/// <summary>Changes a datastore as one transaction in one session.</summary>
	/// <param name="target">The device.</param>
	/// <param name="request">The change.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer of the device.</returns>
	/// <remarks>Lock, edit, validate when asked, commit and unlock (RFC 6241 sections 7.2, 7.5 and 8). A failure after the first write leaves the state of the device unknown unless the reply proves otherwise.</remarks>
	Task<NetConfResult> ApplyChangeAsync(DeviceTarget target, NetConfEditRequest request, CancellationToken cancellationToken = default);

	/// <summary>Changes the candidate datastore with a commit that the device reverts unless it is confirmed in time.</summary>
	/// <param name="target">The device.</param>
	/// <param name="request">The change.</param>
	/// <param name="confirmTimeout">How long the device waits for the confirmation; <see langword="null"/> for 600 seconds.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer of the device.</returns>
	/// <remarks>RFC 6241 section 8.4. <see cref="NetConfResult.PersistId"/> confirms or cancels it, also from another session. With <see cref="NetConfEditRequest.ContinuePending"/>, a repeat of the request continues the pending commit.</remarks>
	Task<NetConfResult> ApplyConfirmedAsync(DeviceTarget target, NetConfEditRequest request, TimeSpan? confirmTimeout = null, CancellationToken cancellationToken = default);

	/// <summary>Confirms a confirmed commit.</summary>
	/// <param name="target">The device.</param>
	/// <param name="persistId">The token that the confirmed commit returned.</param>
	/// <param name="dryRun"><see langword="true"/> to plan the call and send nothing.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer of the device.</returns>
	/// <remarks>RFC 6241 section 8.4. The candidate datastore is locked around the commit, because the commit takes what it holds.</remarks>
	Task<NetConfResult> ConfirmCommitAsync(DeviceTarget target, string persistId, bool dryRun = false, CancellationToken cancellationToken = default);

	/// <summary>Cancels a confirmed commit, which reverts it at once.</summary>
	/// <param name="target">The device.</param>
	/// <param name="persistId">The token that the confirmed commit returned.</param>
	/// <param name="dryRun"><see langword="true"/> to plan the call and send nothing.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer of the device.</returns>
	/// <remarks>RFC 6241 section 8.4.4.1.</remarks>
	Task<NetConfResult> CancelCommitAsync(DeviceTarget target, string persistId, bool dryRun = false, CancellationToken cancellationToken = default);

	/// <summary>Resets the candidate datastore to the running configuration.</summary>
	/// <param name="target">The device.</param>
	/// <param name="dryRun"><see langword="true"/> to plan the call and send nothing.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer of the device.</returns>
	/// <remarks>RFC 6241 section 8.3.4.2. It also discards the changes that others left in the candidate.</remarks>
	Task<NetConfResult> DiscardChangesAsync(DeviceTarget target, bool dryRun = false, CancellationToken cancellationToken = default);

	/// <summary>Replaces a datastore with the content of another.</summary>
	/// <param name="target">The device.</param>
	/// <param name="source">The datastore that is copied.</param>
	/// <param name="destination">The datastore that is replaced.</param>
	/// <param name="dryRun"><see langword="true"/> to plan the call and send nothing.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer of the device.</returns>
	/// <remarks>RFC 6241 section 7.3.</remarks>
	Task<NetConfResult> CopyConfigAsync(DeviceTarget target, NetConfDatastore source, NetConfDatastore destination, bool dryRun = false, CancellationToken cancellationToken = default);

	/// <summary>Deletes the startup datastore.</summary>
	/// <param name="target">The device.</param>
	/// <param name="dryRun"><see langword="true"/> to plan the call and send nothing.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer of the device.</returns>
	/// <remarks>RFC 6241 section 7.4: the running and the candidate datastore cannot be deleted.</remarks>
	Task<NetConfResult> DeleteConfigAsync(DeviceTarget target, bool dryRun = false, CancellationToken cancellationToken = default);

	/// <summary>Validates a datastore.</summary>
	/// <param name="target">The device.</param>
	/// <param name="source">The datastore to validate.</param>
	/// <param name="dryRun"><see langword="true"/> to plan the call and send nothing.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer of the device.</returns>
	/// <remarks>RFC 6241 section 8.6.</remarks>
	Task<NetConfResult> ValidateAsync(DeviceTarget target, NetConfDatastore source, bool dryRun = false, CancellationToken cancellationToken = default);

	/// <summary>Ends another session of the device, which releases its locks.</summary>
	/// <param name="target">The device.</param>
	/// <param name="sessionId">The identifier of the session to end.</param>
	/// <param name="dryRun"><see langword="true"/> to plan the call and send nothing.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer of the device.</returns>
	/// <remarks>RFC 6241 section 7.9.</remarks>
	Task<NetConfResult> KillSessionAsync(DeviceTarget target, uint sessionId, bool dryRun = false, CancellationToken cancellationToken = default);

	/// <summary>Tests that the device answers over NETCONF; a failure is returned as data.</summary>
	/// <param name="target">The device.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result of the test.</returns>
	/// <remarks>The test connects, exchanges the <c>hello</c> messages and closes.</remarks>
	Task<DeviceProbeResult> ProbeAsync(DeviceTarget target, CancellationToken cancellationToken = default);

	/// <summary>Proposes the device type from the capabilities of the device.</summary>
	/// <param name="target">The device.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the detection result.</returns>
	/// <remarks>A device that nothing matches is <c>endpoint_only</c>.</remarks>
	Task<DeviceTypeDetectionResult> DetectDeviceTypeAsync(DeviceTarget target, CancellationToken cancellationToken = default);

	/// <summary>Opens a session and holds it for a sequence of operations.</summary>
	/// <param name="target">The device.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the held session.</returns>
	/// <remarks>The session holds one slot of the device until it is disposed, which the caller does.</remarks>
	Task<INetConfSession> OpenAsync(DeviceTarget target, CancellationToken cancellationToken = default);
}
