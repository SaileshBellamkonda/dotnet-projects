// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Adapters;
using GoldBull.NetTiller.TestKit.Contracts;
using GoldBull.NetTiller.TestKit.TestDoubles;

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// The connection guard contract, run against the token bucket guard as a rate limit: a device that used its burst is refused as busy, inside a real client over a scripted device.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes; this class inherits its tests from the adapter base.")]
public sealed class TokenBucketGuardContractTests : ConnectionGuardContractTests
{
	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The adapter base owns the harness and disposes it after the scenario.")]
	protected override ValueTask<IConnectionGuardContractHarness> CreateHarnessAsync() => ValueTask.FromResult<IConnectionGuardContractHarness>(new TokenBucketGuardContractHarness());
}

/// <summary>
/// A harness for the connection guard contract over <see cref="TokenBucketGuard"/>: a bucket of five attempts that does not refill during a scenario (an interval of an hour on the fake clock that the scenarios advance by seconds), which refuses a device
/// whose burst is used up as busy.
/// </summary>
internal sealed class TokenBucketGuardContractHarness : IConnectionGuardContractHarness
{
	private const int BURST = 5;

	/// <summary>Initializes a new instance of the <see cref="TokenBucketGuardContractHarness"/> class.</summary>
	internal TokenBucketGuardContractHarness()
	{
		Guard = new TokenBucketGuard(new TokenBucketOptions { Burst = BURST, RefillInterval = TimeSpan.FromHours(1) }, Clock, rejected: null);
	}

	/// <inheritdoc/>
	public ConnectionGuardContractCapabilities Capabilities { get; } = new() { CanBeDrivenToRefusal = true, Refusal = ConnectionRefusal.Busy, KeepsStatePerDevice = true, CallBound = TimeSpan.FromSeconds(5) };

	/// <inheritdoc/>
	public IConnectionGuard Guard { get; }

	/// <inheritdoc/>
	public ManualTimeProvider Clock { get; } = new();

	/// <inheritdoc/>
	public async ValueTask DriveToRefusalAsync(ConnectionGuardContractDriver driver, string device, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(driver);
		ArgumentException.ThrowIfNullOrWhiteSpace(device);

		for (int call = 0; call < BURST + 2; call++)
		{
			Exception? ended = await driver.ConnectAsync(device, cancellationToken);
			if (ended is DeviceBusyException)
			{
				return;
			}
		}
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
