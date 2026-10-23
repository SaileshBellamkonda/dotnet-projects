// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Live;

/// <summary>
/// What is known about one interface, in the terms of a Linux kernel (<c>ip link</c>): whether it exists, whether it is administratively up, and whether it has a carrier.
/// </summary>
/// <param name="Exists">Whether the interface exists at all.</param>
/// <param name="AdminUp">Whether the interface is administratively up (the <c>UP</c> flag).</param>
/// <param name="LowerUp">Whether the interface has a carrier (the <c>LOWER_UP</c> flag): it is up and the link to its peer is up.</param>
/// <param name="ErrDisabled">Whether the platform shut the interface down for a violation (an <c>err-disabled</c> port). The kernel has no such state, so only a simulated state ever sets it.</param>
internal readonly record struct InterfaceStatus(bool Exists, bool AdminUp, bool LowerUp, bool ErrDisabled = false)
{
	/// <summary>Gets the status of an interface that does not exist.</summary>
	public static InterfaceStatus Missing => default;
}

/// <summary>
/// The seam between the simulated vendor CLI and the interface state behind it. Everything above this interface (the status renderers, the wrapper that turns configuration
/// lines into state changes, the scenario matrix) talks only to it, in Linux interface names, so the same renderers, wrapper and scenarios run over an in-memory table
/// (<c>InMemoryInterfaceState</c> of the consuming project, hermetic, no Docker) and, later, over the real kernel state of a containerlab node.
/// </summary>
/// <remarks>
/// <para>
/// A kernel-backed implementation maps <see cref="Read"/> to <c>ip -o link show</c>, <see cref="SetAdmin"/> to <c>ip link set dev X up|down</c> (finished before it returns, or the
/// next guard or verification reads stale state), and <see cref="SetCarrier"/> to taking the <em>peer</em> end of the veth pair down or up. The vendor-name map of a platform
/// (see <see cref="InterfaceNameMap"/>) is the only place that knows <c>GigabitEthernet0/1</c> is <c>eth1</c>.
/// </para>
/// <para>
/// The calls are synchronous on purpose: the scripted device answers on a pump thread that has no synchronization context, and a bounded blocking call there is safe.
/// </para>
/// </remarks>
internal interface IInterfaceState
{
	/// <summary>Reads the status of an interface.</summary>
	/// <param name="linuxName">The Linux name of the interface, for example <c>eth1</c>.</param>
	/// <returns>The status; <see cref="InterfaceStatus.Missing"/> when there is no such interface.</returns>
	InterfaceStatus Read(string linuxName);

	/// <summary>Sets the administrative state of an interface (<c>no shutdown</c> is <see langword="true"/>, <c>shutdown</c> is <see langword="false"/>).</summary>
	/// <param name="linuxName">The Linux name of the interface.</param>
	/// <param name="adminUp">Whether the interface becomes administratively up.</param>
	void SetAdmin(string linuxName, bool adminUp);

	/// <summary>
	/// Takes the carrier away from an interface, or gives it back, the way a cable or a peer that goes away does: the interface stays administratively up and is operationally
	/// down. It is how a test makes (and unmakes) a genuine oper-down port.
	/// </summary>
	/// <param name="linuxName">The Linux name of the interface.</param>
	/// <param name="present">Whether the carrier is present.</param>
	void SetCarrier(string linuxName, bool present);
}
