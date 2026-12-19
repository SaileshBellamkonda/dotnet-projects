// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;
using GoldBull.NetTiller.TestKit.TestDoubles;

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// Runs the connection guard contract against <see cref="LoopbackConnectionGuard"/>, the guard of the sample: a guard that refuses a device after <see cref="LoopbackConnectionGuard.MAX_REFUSALS"/> refusals of the same credentials by the
/// device, with <see cref="ConnectionRefusal.LockedOut"/>, and that keeps its count for each device.
/// </summary>
/// <remarks>
/// <para>
/// The guard reads no clock, so the clock of the harness is only the one of the client of the scenarios. It is driven to a refusal the way a lockout guard is: with calls whose connect fails with a refusal of the credentials by
/// the device (<see cref="DeviceAuthenticationException.IsDeviceRefusal"/>), as often as the guard allows before it stops asking.
/// </para>
/// </remarks>
internal sealed class SampleConnectionGuardContractHarness : IConnectionGuardContractHarness
{
	/// <inheritdoc/>
	public ConnectionGuardContractCapabilities Capabilities { get; } = new() { CanBeDrivenToRefusal = true, Refusal = ConnectionRefusal.LockedOut, KeepsStatePerDevice = true, KeepsStatePerProtocol = false, CallBound = TimeSpan.FromSeconds(5) };

	/// <inheritdoc/>
	public IConnectionGuard Guard { get; } = new LoopbackConnectionGuard();

	/// <inheritdoc/>
	public ManualTimeProvider Clock { get; } = new();

	/// <inheritdoc/>
	public async ValueTask DriveToRefusalAsync(ConnectionGuardContractDriver driver, string device, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(driver);

		for (int refusal = 0; refusal < LoopbackConnectionGuard.MAX_REFUSALS; refusal++)
		{
			_ = await driver.ConnectAndFailAsync(device, new DeviceAuthenticationException("The device refused the credentials.") { IsDeviceRefusal = true }, cancellationToken);
		}
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
