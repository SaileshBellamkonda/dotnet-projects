// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Adapters;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Resilience.Lockout;

/// <summary>
/// The connection guard contract of NetTiller.TestKit, run against the lockout guard: the scenarios check, over a real client and scripted devices, what the engine and any guard owe one another: that the guard is asked once for every attempt (the retry
/// attempts and the file channel of a transfer included), is told how each ended, refuses with a reason code of its own and the kind it declares, never holds a device against another, and gives back what it held.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes; this class inherits its tests from the adapter base.")]
public sealed class LockoutGuardContractTests : ConnectionGuardContractTests
{
	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The adapter base owns the harness and disposes it after the scenario.")]
	protected override ValueTask<IConnectionGuardContractHarness> CreateHarnessAsync() => ValueTask.FromResult<IConnectionGuardContractHarness>(new LockoutGuardContractHarness());

	private sealed class LockoutGuardContractHarness : IConnectionGuardContractHarness
	{
		private const int MAX_REFUSALS = 3;

		public LockoutGuardContractHarness() => Guard = new DeviceLockoutGuard(new LockoutGuardOptions { MaxRefusals = MAX_REFUSALS }, Clock);

		/// <inheritdoc/>
		public ConnectionGuardContractCapabilities Capabilities { get; } = new() { CanBeDrivenToRefusal = true, Refusal = ConnectionRefusal.LockedOut, KeepsStatePerDevice = true, KeepsStatePerProtocol = false, CallBound = TimeSpan.FromSeconds(5) };

		/// <inheritdoc/>
		public IConnectionGuard Guard { get; }

		/// <inheritdoc/>
		public ManualTimeProvider Clock { get; } = new();

		/// <inheritdoc/>
		public async ValueTask DriveToRefusalAsync(ConnectionGuardContractDriver driver, string device, CancellationToken cancellationToken)
		{
			ArgumentNullException.ThrowIfNull(driver);

			for (int refusal = 0; refusal < MAX_REFUSALS; refusal++)
			{
				_ = await driver.ConnectAndFailAsync(device, new DeviceAuthenticationException("The device refused the credentials.") { IsDeviceRefusal = true }, cancellationToken);
			}
		}

		/// <inheritdoc/>
		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}
}
