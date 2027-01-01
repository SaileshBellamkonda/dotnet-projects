// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0004 // the member for streams names the experimental stream types

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// Runs the typed operations of a protocol under the governance of the command line: policy, approval, write gate, dry run, audit, telemetry and health.
/// </summary>
/// <remarks>
/// <para>
/// A command-line lease is not filtered again after it was opened, while every operation that runs on an endpoint lease passes the whole pipeline, because a typed operation has no session whose writes a gate could see.
/// </para>
/// <para>
/// For the same reason the write gate is asked once, before anything is sent, with every write that the spec states, where the command line also asks it about each line as it is written. A dry run is judged as the operation
/// would be, the write gate included, and then returns the planned text of the spec without running the work.
/// </para>
/// <para>
/// The runner never repeats a typed write. The work has to observe its token: it is canceled when the caller cancels and when the lease is lost, and the lease is held until the work ends. A failure after
/// <see cref="DeviceOperationScope.NoteWriteSent"/> is reported with an unknown state of the device, unless the exception states an impact of its own.
/// </para>
/// <para>
/// Each lease it opens has a transcript of its messages where a transcript sink records (<see cref="IOperationTranscript"/>); a transcript that cannot be kept ends the lease. A probe records nothing.
/// </para>
/// </remarks>
public interface IDeviceOperationRunner
{
	/// <summary>Opens a lease for an endpoint: guards, retry, lease and connect, audited as one open.</summary>
	/// <param name="request">The device, the protocol and the connect step.</param>
	/// <param name="cancellationToken">A token to cancel the open.</param>
	/// <returns>The lease, which the caller disposes.</returns>
	/// <exception cref="ArgumentException">The request breaks a rule.</exception>
	/// <exception cref="DeviceUnsupportedException">The output of the container is redacted (<see cref="NetTillerOptions.RedactCommandOutput"/>) and the protocol does not redact typed payloads; nothing was claimed or connected.</exception>
	/// <remarks>An idle pooled connection gives up its slot to a new one that needs it: an idle command-line session of a client makes room for an endpoint in the group <see cref="EndpointLeaseGroups.Session"/>, and the other way round, in any credential domain of the container. Idle connections of other processes that share a lease store keep their slots until their idle time passes.</remarks>
	ValueTask<DeviceEndpointLease> OpenEndpointAsync(DeviceEndpointRequest request, CancellationToken cancellationToken = default);

	/// <summary>Runs one operation on an open lease.</summary>
	/// <typeparam name="T">The result of the work.</typeparam>
	/// <param name="lease">The lease.</param>
	/// <param name="spec">What the operation is.</param>
	/// <param name="work">What it does, run only after every check passed and never for a dry run.</param>
	/// <param name="cancellationToken">A token to cancel the operation; the work also sees the loss of the lease.</param>
	/// <returns>How the operation ended.</returns>
	/// <exception cref="ArgumentException">The spec breaks a rule.</exception>
	/// <exception cref="DeviceUnsupportedException">A policy, an approval or a write gate refused the operation; nothing was sent.</exception>
	/// <exception cref="DeviceConnectionException">The lease was lost.</exception>
	/// <exception cref="NetTillerException">The work failed after a write with a failure that is not a NetTiller failure, which is its inner exception.</exception>
	ValueTask<DeviceOperationOutcome<T>> RunAsync<T>(DeviceEndpointLease lease, DeviceOperationSpec spec, Func<DeviceOperationScope, CancellationToken, ValueTask<T>> work, CancellationToken cancellationToken = default);

	/// <summary>Leases, connects, runs one operation and closes, as one pass through the pipeline.</summary>
	/// <typeparam name="T">The result of the work.</typeparam>
	/// <param name="request">The device, the protocol and the connect step.</param>
	/// <param name="spec">What the operation is.</param>
	/// <param name="work">What it does, run only after every check passed and never for a dry run.</param>
	/// <param name="cancellationToken">A token to cancel the operation.</param>
	/// <returns>How the operation ended.</returns>
	/// <exception cref="ArgumentException">The request or the spec breaks a rule.</exception>
	/// <exception cref="DeviceUnsupportedException">A policy, an approval or a write gate refused the operation, or the output of the container is redacted and the protocol does not redact typed payloads; nothing was sent.</exception>
	ValueTask<DeviceOperationOutcome<T>> RunAsync<T>(DeviceEndpointRequest request, DeviceOperationSpec spec, Func<DeviceOperationScope, CancellationToken, ValueTask<T>> work, CancellationToken cancellationToken = default);

	/// <summary>Connects to an endpoint and reports how it went, without an operation. It goes on when the lease store fails, as a connection test does.</summary>
	/// <param name="request">The device, the protocol and the connect step.</param>
	/// <param name="cancellationToken">A token to cancel the probe.</param>
	/// <returns>The result.</returns>
	/// <exception cref="DeviceUnsupportedException">The output of the container is redacted and the protocol does not redact typed payloads; nothing was claimed or connected.</exception>
	ValueTask<DeviceProbeResult> ProbeAsync(DeviceEndpointRequest request, CancellationToken cancellationToken = default);

	/// <summary>Opens a long-lived operation on an open lease and returns the stream of its events.</summary>
	/// <typeparam name="TEvent">The type of an event.</typeparam>
	/// <param name="lease">The lease, whose pool group the caller chose with <see cref="DeviceEndpointRequest.PoolGroup"/>. Disposing it ends the stream.</param>
	/// <param name="spec">What the operation is: its access is <see cref="DeviceOperationAccess.Subscribe"/>, it states no write and it is no dry run.</param>
	/// <param name="open">Starts the operation and returns its events, run only after every check passed. Its token is canceled when the stream ends for any reason.</param>
	/// <param name="options">The buffer and the idle limit of the stream, or <see langword="null"/> for the defaults.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the stream, which the caller disposes.</returns>
	/// <exception cref="ArgumentException">The spec breaks a rule, is no subscription or is a dry run.</exception>
	/// <exception cref="DeviceUnsupportedException">A policy or an approval refused the operation; <paramref name="open"/> was not run.</exception>
	/// <exception cref="ObjectDisposedException">The lease is disposed.</exception>
	/// <exception cref="DeviceConnectionException">The lease was lost.</exception>
	/// <remarks>
	/// <para>The operation is judged, approved and passed through the operation filters once, and is one operation of the audit, the telemetry and the health counts, from the open to the end of the stream. The events are not judged or recorded one by one.</para>
	/// <para>The token stays with the stream: canceling it after the open ends the stream.</para>
	/// </remarks>
	[Experimental("GBNP0004", Message = "Operation streams are experimental and may change in a minor release.")]
	ValueTask<DeviceEventStream<TEvent>> OpenStreamAsync<TEvent>(
		DeviceEndpointLease lease,
		DeviceOperationSpec spec,
		Func<DeviceOperationScope, CancellationToken, ValueTask<IAsyncEnumerable<TEvent>>> open,
		DeviceStreamOptions? options = null,
		CancellationToken cancellationToken = default);
}
