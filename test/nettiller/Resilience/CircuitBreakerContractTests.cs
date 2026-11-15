// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Adapters;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// The connection guard contract, run against the circuit breaker: the guard of this package passes the same suite as every guard of the core and of the sample, in a real client over a scripted device.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes; this class inherits its tests from the adapter base.")]
public sealed class CircuitBreakerContractTests : ConnectionGuardContractTests
{
	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The adapter base owns the harness and disposes it after the scenario.")]
	protected override ValueTask<IConnectionGuardContractHarness> CreateHarnessAsync() => ValueTask.FromResult<IConnectionGuardContractHarness>(new CircuitBreakerContractHarness());
}

/// <summary>
/// What the contract needs of the circuit breaker: the guard over the clock of the scenario, and the way to bring it to a refusal, which is the way of a circuit breaker: calls whose connect fails with a transient failure, as often as the default threshold says.
/// </summary>
internal sealed class CircuitBreakerContractHarness : IConnectionGuardContractHarness
{
	/// <inheritdoc/>
	public ConnectionGuardContractCapabilities Capabilities { get; } = new() { CanBeDrivenToRefusal = true, Refusal = ConnectionRefusal.Busy, KeepsStatePerDevice = true, CallBound = TimeSpan.FromSeconds(5) };

	/// <inheritdoc/>
	public ManualTimeProvider Clock { get; } = new();

	/// <inheritdoc/>
	public IConnectionGuard Guard => field ??= new CircuitBreakerGuard(new CircuitBreakerOptions(), Clock);

	/// <inheritdoc/>
	public async ValueTask DriveToRefusalAsync(ConnectionGuardContractDriver driver, string device, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(driver);

		// The default threshold, as a literal: the harness fails the contract if the default ever stops being the number of failures that opens a circuit.
		for (int failure = 0; failure < 5; failure++)
		{
			_ = await driver.ConnectAndFailAsync(device, new DeviceConnectionException("The connection was refused."), cancellationToken);
		}
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
