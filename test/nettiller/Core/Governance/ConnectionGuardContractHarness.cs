// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// A harness for the connection guard contract over <see cref="ReferenceConnectionGuard"/>: the rate limited guard, which refuses a device whose attempts are used up as busy, or the lockout guard, which refuses a device
/// that refused the credentials too often as locked out; either may carry a <see cref="ConnectionGuardFault"/>.
/// </summary>
internal sealed class ConnectionGuardContractHarness : IConnectionGuardContractHarness
{
	private readonly bool _lockout;

	private ConnectionGuardContractHarness(ReferenceConnectionGuard guard, ConnectionGuardContractCapabilities capabilities, bool lockout)
	{
		Guard = guard;
		Capabilities = capabilities;
		_lockout = lockout;
	}

	/// <inheritdoc/>
	public ConnectionGuardContractCapabilities Capabilities { get; }

	/// <inheritdoc/>
	public IConnectionGuard Guard { get; }

	/// <inheritdoc/>
	public ManualTimeProvider Clock { get; } = new();

	/// <summary>The time bound that the harness says the client puts on a decision of a guard.</summary>
	internal static readonly TimeSpan CallBound = TimeSpan.FromSeconds(5);

	/// <summary>Creates the harness of the rate limited guard, which refuses as busy.</summary>
	/// <param name="fault">The fault to give the guard, or <see cref="ConnectionGuardFault.None"/>.</param>
	/// <returns>The harness.</returns>
	internal static ConnectionGuardContractHarness RateLimited(ConnectionGuardFault fault = ConnectionGuardFault.None) =>
		new(ReferenceConnectionGuard.RateLimited(fault), new ConnectionGuardContractCapabilities { Refusal = ConnectionRefusal.Busy, CallBound = CallBound }, lockout: false);

	/// <summary>Creates the harness of the lockout guard, which refuses as locked out.</summary>
	/// <param name="fault">The fault to give the guard, or <see cref="ConnectionGuardFault.None"/>.</param>
	/// <returns>The harness.</returns>
	internal static ConnectionGuardContractHarness LockingOut(ConnectionGuardFault fault = ConnectionGuardFault.None) =>
		new(ReferenceConnectionGuard.LockingOut(fault), new ConnectionGuardContractCapabilities { Refusal = ConnectionRefusal.LockedOut, KeepsStatePerProtocol = false, CallBound = CallBound }, lockout: true);

	/// <summary>Creates the harness of the rate limited guard with the capabilities a test gives, to see how a scenario answers to them.</summary>
	/// <param name="capabilities">What the harness says about the guard.</param>
	/// <returns>The harness.</returns>
	internal static ConnectionGuardContractHarness WithCapabilities(ConnectionGuardContractCapabilities capabilities) =>
		new(ReferenceConnectionGuard.RateLimited(), capabilities, lockout: false);

	/// <inheritdoc/>
	/// <remarks>
	/// The rate limited guard is asked again and again until it refuses; the lockout guard is shown refusals by the device until it locks the device out. Both stop at the first refusal that they see, and both give up after
	/// more calls than the guard needs, so a guard that never refuses ends the drive and the scenario finds the call allowed.
	/// </remarks>
	public async ValueTask DriveToRefusalAsync(ConnectionGuardContractDriver driver, string device, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(driver);
		ArgumentException.ThrowIfNullOrWhiteSpace(device);

		int calls = (_lockout ? ReferenceConnectionGuard.LOCKOUT_THRESHOLD : ReferenceConnectionGuard.BUDGET) + 2;
		for (int call = 0; call < calls; call++)
		{
			Exception? ended = _lockout
				? await driver.ConnectAndFailAsync(device, new DeviceAuthenticationException("The device refused the credentials.") { IsDeviceRefusal = true }, cancellationToken)
				: await driver.ConnectAsync(device, cancellationToken);
			if (ended is DeviceBusyException or DeviceAuthenticationException { FailureKind: NetTillerFailureKind.LockoutGuard })
			{
				return;
			}
		}
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
