// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// The shared lab of <see cref="MikroTikContainerLabTests"/>: one real MikroTik RouterOS 7 node (<c>n1</c>, a Cloud Hosted Router that a community container image runs as a virtual machine in QEMU), with no peer and no
/// link, prepared as a fresh router needs before NetTiller connects.
/// </summary>
/// <remarks>
/// <para>
/// The guest has a single network card, which QEMU's user-mode networking provides as <c>ether1</c> and which carries the SSH session, so a data link that containerlab adds to the container never reaches the guest.
/// The tests therefore create the interfaces they touch on the router themselves (a bridge, a VLAN on it, an EoIP tunnel), each test its own (see the constants), and never touch <c>ether1</c>. RouterOS has no
/// configuration mode and no commit: a line takes effect when it is entered, so every test that changes the router puts it back in a <see langword="finally"/> block.
/// </para>
/// <para>
/// The image is resolved by <see cref="ClabLabs.ResolveMikroTikImageAsync(CancellationToken)"/>: <c>NETTILLER_IT_MIKROTIK_IMAGE</c> or the default, which is pinned by digest. An image the registry denies or does not know
/// skips the tests, anything else (a malformed override, a guest that does not boot) fails them. The router boots about half a minute after the container starts, so <see cref="PrepareAsync"/> waits for the SSH banner for
/// minutes, then sets a random password and declines the licence question in a throw-away login (<c>RouterOsFirstLogin</c>, shared with the standalone live tier), because NetTiller answers neither.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
public sealed class MikroTikLab : ClabLabFixture
{
	/// <summary>The name of the RouterOS node.</summary>
	internal const string NODE = "n1";

	/// <summary>The bridge the already-up PortDown test owns: created, it runs.</summary>
	internal const string UP_BRIDGE = "nt-wf-up";

	/// <summary>An interface the router does not have; RouterOS prints nothing for it.</summary>
	internal const string MISSING_INTERFACE = "nt-wf-absent";

	/// <summary>The bridge the administratively-down PortDown test owns: created disabled.</summary>
	internal const string ADMIN_DOWN_BRIDGE = "nt-wf-adm";

	/// <summary>The EoIP tunnel the diagnose-only PortDown test owns: enabled, and never running because its peer does not answer.</summary>
	internal const string DIAGNOSE_TUNNEL = "nt-wf-eoip-d";

	/// <summary>The tunnel id of <see cref="DIAGNOSE_TUNNEL"/>.</summary>
	internal const int DIAGNOSE_TUNNEL_ID = 11;

	/// <summary>The EoIP tunnel the dry-run PortDown test owns.</summary>
	internal const string PLANNED_TUNNEL = "nt-wf-eoip-p";

	/// <summary>The tunnel id of <see cref="PLANNED_TUNNEL"/>.</summary>
	internal const int PLANNED_TUNNEL_ID = 12;

	/// <summary>The EoIP tunnel the policy PortDown test owns. It is named like a tunnel interface of the built-in deny list (<c>tunnelN</c>), so the policy refuses to bounce it.</summary>
	internal const string PROTECTED_TUNNEL = "tunnel7";

	/// <summary>The tunnel id of <see cref="PROTECTED_TUNNEL"/>.</summary>
	internal const int PROTECTED_TUNNEL_ID = 13;

	/// <summary>The EoIP tunnel the bounce that cannot help owns: the bounce disables and enables it and it never runs.</summary>
	internal const string STILL_DOWN_TUNNEL = "nt-wf-eoip-s";

	/// <summary>The tunnel id of <see cref="STILL_DOWN_TUNNEL"/>.</summary>
	internal const int STILL_DOWN_TUNNEL_ID = 14;

	/// <summary>The bridge the recovering bounce owns: created disabled, so the VLAN on it does not run.</summary>
	internal const string RESTORED_BRIDGE = "nt-wf-rbr";

	/// <summary>The VLAN the recovering bounce owns: it runs only while <see cref="RESTORED_BRIDGE"/> is enabled.</summary>
	internal const string RESTORED_VLAN = "nt-wf-rvl";

	/// <summary>The bridge the configuration push tests own.</summary>
	internal const string PUSH_BRIDGE = "nt-wf-push";

	/// <summary>The bridge the rejected-line push tests own: the line before the rejected one creates it.</summary>
	internal const string REJECTED_BRIDGE = "nt-wf-rej";

	/// <summary>The bridge a line after the rejected one would create; it must never exist.</summary>
	internal const string NEVER_BRIDGE = "nt-wf-never";

	/// <summary>The bridge the backup test owns.</summary>
	internal const string BACKUP_BRIDGE = "nt-wf-bak";

	private static readonly TimeSpan _bannerTimeout = TimeSpan.FromMinutes(4);

	/// <summary>Gets the login password of <c>admin</c>, generated per fixture and set on the fresh router by the preparation.</summary>
	public string Password { get; } = ClabLabs.NewPassword();

	/// <summary>Gets the image the lab runs, as the node's reference (empty until the lab is built).</summary>
	public string Image { get; private set; } = string.Empty;

	/// <summary>Gets what the Docker engine says about the image that ran: its id, its repository digests and its creation time.</summary>
	public string ImageDescription { get; private set; } = string.Empty;

	/// <inheritdoc/>
	protected override async Task<ContainerLabTopology> BuildTopologyAsync(CancellationToken cancellationToken)
	{
		// A skip (denied or unknown image) passes through the fixture as a skip of every test of the class.
		Image = await ClabLabs.ResolveMikroTikImageAsync(cancellationToken).ConfigureAwait(false);
		ImageDescription = await ClabImages.DescribeAsync(Image, cancellationToken).ConfigureAwait(false);

		// One node, no peer and no link: the guest never sees a containerlab data link.
		return ContainerLabTopologyBuilder.Create("clab-nt-mikrotik").AddMikroTikNode(NODE, Image).Build();
	}

	/// <inheritdoc/>
	protected override async Task PrepareAsync(DeployedContainerLab lab, CancellationToken cancellationToken)
	{
		// The container accepts a connection long before the guest answers, so the banner is waited for as long as the guest needs to boot.
		ContainerLabNodeEndpoint endpoint = await ClabLabs.WaitForSshAsync(lab, NODE, ClabLabs.MIKROTIK_SSH_PORT, bannerTimeout: _bannerTimeout, cancellationToken: cancellationToken).ConfigureAwait(false);
		await RouterOsFirstLogin.PrepareAsync(endpoint.Host, endpoint.Port, ClabLabs.MIKROTIK_USER, Password, cancellationToken).ConfigureAwait(false);
	}
}
