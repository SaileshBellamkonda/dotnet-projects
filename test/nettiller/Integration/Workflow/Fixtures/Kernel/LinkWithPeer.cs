// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// One veth link of the kernel lab, seen from the test: the device's end (on the node the simulated vendor CLI is backed by) and the peer's end (on the other node). The test owns the link for the
/// whole test, so no other test touches its two interfaces.
/// </summary>
/// <remarks>
/// <para>
/// The peer is how a test makes the device's port genuinely operationally down: <c>ip link set dev X down</c> on the peer end clears the carrier of the device's end (the kernel flags it
/// <c>NO-CARRIER</c>), and bringing the peer back up gives it back, instantly (a veth has no negotiation). Everything here goes through the lab's own <see cref="KernelExec"/>, not through the
/// cached <see cref="ContainerLabInterfaceState"/>, so what a test reads is the kernel's answer at that moment, independent of the simulated device.
/// </para>
/// </remarks>
internal sealed class LinkWithPeer
{
	private static readonly TimeSpan _settleTimeout = TimeSpan.FromSeconds(30);

	private readonly KernelExec _exec;

	/// <summary>Initializes a new instance of the <see cref="LinkWithPeer"/> class.</summary>
	/// <param name="exec">Runs a command inside a node of the lab.</param>
	/// <param name="deviceNode">The node of the device.</param>
	/// <param name="deviceInterface">The interface of the link on the device.</param>
	/// <param name="peerNode">The node of the peer.</param>
	/// <param name="peerInterface">The interface of the link on the peer.</param>
	public LinkWithPeer(KernelExec exec, string deviceNode, string deviceInterface, string peerNode, string peerInterface)
	{
		ArgumentNullException.ThrowIfNull(exec);
		ArgumentException.ThrowIfNullOrWhiteSpace(deviceNode);
		ArgumentException.ThrowIfNullOrWhiteSpace(deviceInterface);
		ArgumentException.ThrowIfNullOrWhiteSpace(peerNode);
		ArgumentException.ThrowIfNullOrWhiteSpace(peerInterface);

		_exec = exec;
		DeviceNode = deviceNode;
		DeviceInterface = deviceInterface;
		PeerNode = peerNode;
		PeerInterface = peerInterface;
	}

	/// <summary>Gets the node of the device.</summary>
	public string DeviceNode { get; }

	/// <summary>Gets the interface of the link on the device (the port under test).</summary>
	public string DeviceInterface { get; }

	/// <summary>Gets the node of the peer.</summary>
	public string PeerNode { get; }

	/// <summary>Gets the interface of the link on the peer.</summary>
	public string PeerInterface { get; }

	/// <summary>Gets the lab's command runner, for the simulated device's interface state.</summary>
	public KernelExec Exec => _exec;

	/// <summary>Brings the peer's end of the link up or down: the device's end loses its carrier while the peer is down, and gets it back when the peer is up again.</summary>
	/// <param name="up"><see langword="true"/> to bring it up.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>A task that completes when the kernel has changed the interface.</returns>
	public Task SetPeerAdminAsync(bool up, CancellationToken cancellationToken = default) => SetAsync(PeerNode, PeerInterface, up, cancellationToken);

	/// <summary>Brings the device's end of the link up or down directly in the kernel (the way a test arranges a port somebody shut down), not through the simulated device.</summary>
	/// <param name="up"><see langword="true"/> to bring it up.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>A task that completes when the kernel has changed the interface.</returns>
	public Task SetDeviceAdminAsync(bool up, CancellationToken cancellationToken = default) => SetAsync(DeviceNode, DeviceInterface, up, cancellationToken);

	/// <summary>Reads the device's end of the link from the kernel, now.</summary>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The status; <see cref="InterfaceStatus.Missing"/> when the kernel has no such interface.</returns>
	public Task<InterfaceStatus> ReadDeviceAsync(CancellationToken cancellationToken = default) => ReadAsync(DeviceNode, DeviceInterface, cancellationToken);

	/// <summary>Reads the peer's end of the link from the kernel, now.</summary>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The status; <see cref="InterfaceStatus.Missing"/> when the kernel has no such interface.</returns>
	public Task<InterfaceStatus> ReadPeerAsync(CancellationToken cancellationToken = default) => ReadAsync(PeerNode, PeerInterface, cancellationToken);

	/// <summary>Polls the kernel until the device's end of the link satisfies a condition (the kernel changes at once, so this normally holds on the first read).</summary>
	/// <param name="condition">The condition.</param>
	/// <param name="what">What is waited for, for the failure message.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The status that satisfied the condition.</returns>
	public async Task<InterfaceStatus> WaitForDeviceAsync(Func<InterfaceStatus, bool> condition, string what, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(condition);

		return await WorkflowIntegrationHost.PollAsync(() => ReadDeviceAsync(cancellationToken), condition, _settleTimeout, $"{DeviceNode}:{DeviceInterface} to be {what}", cancellationToken);
	}

	private async Task SetAsync(string node, string interfaceName, bool up, CancellationToken cancellationToken)
	{
		string state = up ? "up" : "down";
		KernelExecResult result = await _exec(node, $"ip link set dev {interfaceName} {state}", cancellationToken);
		if (!result.Succeeded)
		{
			throw new Xunit.Sdk.XunitException($"`ip link set dev {interfaceName} {state}` in node {node} exited with {result.ExitCode}: {result.Text.Trim()}");
		}
	}

	/// <summary>Reads any interface of either node from the kernel, now (an interface the link does not own, for example one that must not exist).</summary>
	/// <param name="node">The node.</param>
	/// <param name="interfaceName">The interface name.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The status; <see cref="InterfaceStatus.Missing"/> when the kernel has no such interface.</returns>
	public async Task<InterfaceStatus> ReadAsync(string node, string interfaceName, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(node);
		ArgumentException.ThrowIfNullOrWhiteSpace(interfaceName);

		KernelExecResult result = await _exec(node, $"ip -o link show {interfaceName}", cancellationToken);
		if (!result.Succeeded)
		{
			return InterfaceStatus.Missing;
		}

		return IpLinkParser.Parse(result.Stdout).TryGetValue(interfaceName, out KernelLinkEntry? entry) ? entry.Status : InterfaceStatus.Missing;
	}
}
