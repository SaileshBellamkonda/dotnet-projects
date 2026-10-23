// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Contracts;

/// <summary>
/// What an implementation of <see cref="IConnectionGuard"/> supplies to <see cref="ConnectionGuardContractScenarios"/>: the guard, the clock it reads, what it says about itself, and a way to bring it to refuse a device.
/// </summary>
/// <remarks>
/// <para>
/// The scenarios run the guard inside a real client: they register it through <c>AddConnectionGuard</c> in a container with a scripted device, make calls that connect, and look at what the guard is asked, what it answers, what
/// it is told, and what the client does with a refusal. The guard is wrapped in a recorder that passes every call through, so the guard behaves exactly as it would unwrapped. The wrapper is the only way to see what a guard
/// is asked, because a refusal, a failure that is not repeated and a cancellation all end the call before the caller could tell.
/// </para>
/// <para>
/// <b>A guard that has no history.</b> A fresh harness, and so a fresh guard, is created for every scenario, and the guard must allow every attempt for a device that it has no history with, at least four in a row for one
/// device (the connect retry of a scenario makes three) and at the same time for several devices; for one device the scenarios keep at most one attempt in flight. The scenarios address devices by names of their own
/// (<c>concurrent-1-0a1b2c.contract.example</c>, and so on), so a guard that was configured with a list of devices must accept any.
/// </para>
/// <para>
/// <b>Driving the guard to a refusal.</b> What brings a guard to refuse is particular to it: a rate limiter has to be asked again and again, a circuit breaker has to see failures, a lockout guard has to see refusals by the
/// device. The harness knows which, and the scenarios hand it a driver over the same client (<see cref="ConnectionGuardContractDriver"/>): the calls the harness makes through it reach the guard with the credential fingerprint
/// and the device identity that the client computes, which a harness could not build by hand, because the key of the fingerprint is random and belongs to the process.
/// </para>
/// </remarks>
public interface IConnectionGuardContractHarness : IAsyncDisposable
{
	/// <summary>Gets the optional behaviours of the guard.</summary>
	/// <value>The capabilities; they do not change during the life of the harness.</value>
	ConnectionGuardContractCapabilities Capabilities { get; }

	/// <summary>Gets the guard under test, as the package registers it.</summary>
	/// <value>
	/// The guard; it is shared by every call of the scenario and must be safe for concurrent calls. While everything behind it works it answers every question with a decision and does not throw; the client's refusal for a guard
	/// that throws is a safety net that the scenarios check on a guard of their own, not on this one.
	/// </value>
	IConnectionGuard Guard { get; }

	/// <summary>Gets the clock of the client that the scenarios build.</summary>
	/// <value>
	/// A <see cref="ManualTimeProvider"/> that the scenarios advance to let the delays of the connect retry pass. A guard that reads the time (a window, a cool-down) is built with it by the harness, so that the client and the
	/// guard see the same time; a guard that reads no time ignores it.
	/// </value>
	ManualTimeProvider Clock { get; }

	/// <summary>Brings the guard to the state in which its next decision for a device is a refusal.</summary>
	/// <param name="driver">The driver over the client of the scenario: every call it makes reaches the guard like a call of an application.</param>
	/// <param name="device">The name of the device, for the driver.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the guard refuses the device, or when the harness has done everything it can. It is only called when <see cref="ConnectionGuardContractCapabilities.CanBeDrivenToRefusal"/> is <see langword="true"/>.</returns>
	/// <remarks>
	/// <para>
	/// The harness must change the state for <paramref name="device"/> only, so that every other device is still judged by what it did. This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	ValueTask DriveToRefusalAsync(ConnectionGuardContractDriver driver, string device, CancellationToken cancellationToken);
}
