// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// What the endpoint contract scenarios need from the test project of one protocol: the real runner over a device that counts what reaches it, the recording seams and the operations of the protocol.
/// </summary>
/// <remarks>
/// <para>
/// A scenario gets a new harness. The three runners share the device and the sinks and differ only in the way they are composed. All of them register the command policy, the write gate, the connection guard, the audit sink and the
/// logger of <see cref="Sinks"/>; the approval hook is left out of <see cref="RunnerWithoutApprovalHook"/>. The session cap of a device and the capacity of the protocol are 1, and a call waits for a slot for at most one second.
/// </para>
/// </remarks>
[Experimental("GBNP0003", Message = "The operation runner is experimental: it has no protocol package yet and may change in a minor release.")]
public interface IEndpointContractHarness : IAsyncDisposable
{
	/// <summary>Gets what the protocol and the harness can do.</summary>
	EndpointContractCapabilities Capabilities { get; }

	/// <summary>Gets the runner, with an audit failure mode that lets an operation go on.</summary>
	IDeviceOperationRunner Runner { get; }

	/// <summary>Gets the runner of a host whose audit failure mode refuses an operation that cannot be recorded.</summary>
	IDeviceOperationRunner FailClosedRunner { get; }

	/// <summary>Gets the runner of a host that has no approval hook.</summary>
	IDeviceOperationRunner RunnerWithoutApprovalHook { get; }

	/// <summary>
	/// Gets a runner of a host like that of <see cref="Runner"/> with <see cref="NetTillerOptions.RedactCommandOutput"/> set.
	/// </summary>
	IDeviceOperationRunner RunnerWithRedactedOutput { get; }

	/// <summary>Gets the recording seams. Their meters are those of the runners of this harness.</summary>
	RecordingSinks Sinks { get; }

	/// <summary>Gets the device that the requests reach.</summary>
	LoopbackDeviceBase Device { get; }

	/// <summary>Gets the health of the host of <see cref="Runner"/>.</summary>
	NetTillerHealth Health { get; }

	/// <summary>Gets credentials other than those of <see cref="NewRequest"/> that the device accepts too. Their secrets are distinctive text.</summary>
	DeviceCredentials OtherCredentials { get; }

	/// <summary>Gets an operation that reads, with a summary.</summary>
	DeviceOperationSpec ReadSpec { get; }

	/// <summary>Gets an operation that writes, with one intent.</summary>
	DeviceOperationSpec WriteSpec { get; }

	/// <summary>Gets an operation that controls the device, with one intent.</summary>
	DeviceOperationSpec ControlSpec { get; }

	/// <summary>Gets the work of <see cref="ReadSpec"/>: it sends a request over the connection of the scope and returns what came back.</summary>
	Func<DeviceOperationScope, CancellationToken, ValueTask<string>> ReadWork { get; }

	/// <summary>Gets the work of the specs that write or control: it sends a request over the connection of the scope and returns what came back.</summary>
	Func<DeviceOperationScope, CancellationToken, ValueTask<string>> WriteWork { get; }

	/// <summary>Creates a request for one device with the credentials of the harness.</summary>
	/// <param name="host">The host, which is also the device key.</param>
	/// <returns>The request.</returns>
	DeviceEndpointRequest NewRequest(string host);

	/// <summary>Cuts every lease that is open, as a lease store that lost them does.</summary>
	/// <returns>A task that ends when the leases know it.</returns>
	ValueTask LoseLeasesAsync();

	/// <summary>Makes the lease store fail from now on.</summary>
	void FailLeaseStore();

	/// <summary>Gets a runner whose host has the circuit breaker and the lockout guard of <c>NetTiller.Resilience</c>, with their default options.</summary>
	/// <value>The runner, or <see langword="null"/> (the default) when the harness does not build one; the scenarios of those guards are then not applicable.</value>
	IDeviceOperationRunner? RunnerWithResilience => null;

	/// <summary>Gets the policy of the shipped policy engine with one rule, which denies the access <see cref="DeviceOperationAccess.Write"/>.</summary>
	/// <value>The policy, or <see langword="null"/> (the default) when the harness does not build one; the scenario of the engine is then not applicable.</value>
	ICommandPolicy? PolicyDenyingWrites => null;

	/// <summary>
	/// Gets a runner whose host has the deny lists of <c>NetTiller.Governance.DenyLists</c> and registers the protocol of <see cref="NewRequest"/> with the name of <see cref="ControlSpec"/> as a dangerous operation.
	/// </summary>
	/// <value>The runner, or <see langword="null"/> (the default) when the harness does not build one; the scenario of the deny lists is then not applicable.</value>
	IDeviceOperationRunner? RunnerWithDenyLists => null;
}
