// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Contracts;

/// <summary>
/// The calls through which the harness of a connection guard brings the guard to a refusal: each makes one call of the client of the scenario that connects to a device, so the guard is asked and told like it is in production.
/// </summary>
/// <remarks>
/// <para>
/// A harness cannot ask the guard directly: the client builds the attempt with the credential fingerprint and the device identity, and the key of the fingerprint is random and never leaves the process. A rate limiter is
/// driven with <see cref="ConnectAsync"/> until it refuses; a circuit breaker or a lockout guard is driven with <see cref="ConnectAndFailAsync"/> and the failure that it counts (an <see cref="DeviceConnectionException"/>, or a
/// <see cref="DeviceAuthenticationException"/> with <see cref="DeviceAuthenticationException.IsDeviceRefusal"/> set).
/// </para>
/// <para>
/// The driver never throws for what the call ends with. It returns the exception, so that a harness that drives until the guard refuses can read the refusal: a <see cref="DeviceBusyException"/> for
/// <see cref="ConnectionRefusal.Busy"/> and a <see cref="DeviceAuthenticationException"/> with the failure kind <see cref="NetTillerFailureKind.LockoutGuard"/> for <see cref="ConnectionRefusal.LockedOut"/>.
/// </para>
/// </remarks>
public sealed class ConnectionGuardContractDriver
{
	private readonly ConnectionGuardContractRig _rig;

	/// <summary>Initializes a new instance of the <see cref="ConnectionGuardContractDriver"/> class.</summary>
	/// <param name="rig">The client of the scenario.</param>
	internal ConnectionGuardContractDriver(ConnectionGuardContractRig rig)
	{
		ArgumentNullException.ThrowIfNull(rig);

		_rig = rig;
	}

	/// <summary>Makes one call that connects to a device and succeeds, unless the guard refuses it.</summary>
	/// <param name="device">The name of the device.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <see langword="null"/> when the call connected, and otherwise the exception that ended it: the refusal of the guard, or a cancellation.</returns>
	/// <exception cref="ArgumentException"><paramref name="device"/> is <see langword="null"/>, empty or white space.</exception>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	public async Task<Exception?> ConnectAsync(string device, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(device);

		return (await _rig.CallAsync(device, cancellationToken).ConfigureAwait(false)).Failure;
	}

	/// <summary>Makes one call whose connect fails with an exception, unless the guard refuses it before.</summary>
	/// <param name="device">The name of the device.</param>
	/// <param name="failure">The exception that the connect to the device fails with; the guard is told its category.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the exception that ended the call: <paramref name="failure"/>, or the refusal of the guard when it did not let the attempt run.</returns>
	/// <exception cref="ArgumentException"><paramref name="device"/> is <see langword="null"/>, empty or white space.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="failure"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	public async Task<Exception?> ConnectAndFailAsync(string device, Exception failure, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(device);
		ArgumentNullException.ThrowIfNull(failure);

		_rig.Transports.FailNext(device, () => failure, 1);
		try
		{
			return (await _rig.CallAsync(device, cancellationToken).ConfigureAwait(false)).Failure;
		}
		finally
		{
			// A guard that refused the call never let the connect run, and the failure that was planned for it must not hit the next call.
			_rig.Transports.ClearFailures(device);
		}
	}
}
