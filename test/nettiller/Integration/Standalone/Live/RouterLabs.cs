// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Security.Cryptography;

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The VyOS lab of the live tier: one VyOS node (the stream image, kind <c>vyosnetworks_vyos</c>, the kind's <c>admin</c>/<c>admin</c>) on an IPv6-enabled management network, which VyOS needs.
/// </summary>
/// <remarks>
/// The image is <see cref="DEFAULT_IMAGE"/> unless <see cref="IMAGE_VARIABLE"/> names another. It is used when present locally and pulled otherwise; a pull that the registry denies or does not know
/// skips the tests of the class, any other pull failure fails them (<see cref="LiveImage"/>).
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
public sealed class VyosRouterLab : RouterLab
{
	/// <summary>The default VyOS image.</summary>
	internal const string DEFAULT_IMAGE = "ghcr.io/gold-bull/vyos-stream:latest";

	/// <summary>The environment variable that replaces <see cref="DEFAULT_IMAGE"/>.</summary>
	internal const string IMAGE_VARIABLE = "NETTILLER_IT_VYOS_IMAGE";

	/// <summary>The login user and password of the kind.</summary>
	internal const string USER = "admin";

	/// <summary>The login password of the kind. It is a substring of ordinary output (<c>admin@r1</c>), so the engine masks it wherever it scrubs device text.</summary>
	internal const string PASSWORD = "admin";

	/// <summary>Initializes a new instance of the <see cref="VyosRouterLab"/> class on the real Docker engine.</summary>
	public VyosRouterLab()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="VyosRouterLab"/> class on the given environment.</summary>
	/// <param name="environment">The environment.</param>
	internal VyosRouterLab(RouterLabEnvironment environment)
		: base(environment)
	{
	}

	/// <summary>Gets the image reference the lab runs: the override of <see cref="IMAGE_VARIABLE"/>, or <see cref="DEFAULT_IMAGE"/>.</summary>
	internal static string ImageReference => Environment.GetEnvironmentVariable(IMAGE_VARIABLE) is { Length: > 0 } configured ? configured : DEFAULT_IMAGE;

	/// <inheritdoc/>
	internal override string Family => "vyos";

	/// <summary>Builds the topology on an image that is known to be available (the hermetic tests use it without Docker).</summary>
	/// <param name="image">The image reference.</param>
	/// <returns>The topology.</returns>
	internal static ContainerLabTopology Topology(string image) =>
		ContainerLabTopologyBuilder.Create("clab-nt-live-vyos")
			.WithMgmt(new ContainerLabMgmtNetwork { Ipv6Subnet = "auto" })
			.AddNode(NODE, kind: "vyosnetworks_vyos", image: image, ports: [SSH_PORT.ToString(CultureInfo.InvariantCulture)])
			.Build();

	/// <inheritdoc/>
	internal override async Task<ContainerLabTopology> BuildTopologyAsync(CancellationToken cancellationToken)
	{
		LiveImageResolution resolution = await LiveImage.ResolveAsync(ImageReference, cancellationToken).ConfigureAwait(false);
		Assert.SkipUnless(resolution.IsAvailable, resolution.UnavailableReason ?? "The VyOS image is not available.");
		return Topology(ImageReference);
	}

	/// <inheritdoc/>
	internal override async Task<RouterNode> CreateNodeAsync(DeployedContainerLab lab, ContainerLabNodeEndpoint endpoint, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(lab);
		ArgumentNullException.ThrowIfNull(endpoint);

		string image = await LiveImage.DescribeAsync(ImageReference, cancellationToken).ConfigureAwait(false);
		return new RouterNode(lab, LiveNode.ForLabRouter(Family, endpoint.Host, endpoint.Port, "vyos", USER, PASSWORD, "show version"), image, "cat /proc/net/tcp /proc/net/tcp6");
	}
}

/// <summary>
/// The FRRouting lab of the live tier: one FRR node (the containerlab image, <c>vtysh</c> as the login shell of <c>admin</c>), with the default route and the password its image lacks restored before
/// SSH is waited for.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
public sealed class FrrRouterLab : RouterLab
{
	/// <summary>The FRRouting image built for containerlab.</summary>
	internal const string IMAGE = "quay.io/frrouting/frr:containerlab-10.7.1";

	/// <summary>The login user; its shell is <c>vtysh</c>, and its password is locked until <see cref="PrepareAsync"/> sets one.</summary>
	internal const string USER = "admin";

	private static readonly Regex _inet = new(@"\binet\s+(?<address>\d{1,3}(?:\.\d{1,3}){3})/(?<prefix>\d{1,2})\b", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

	/// <summary>Initializes a new instance of the <see cref="FrrRouterLab"/> class on the real Docker engine.</summary>
	public FrrRouterLab()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="FrrRouterLab"/> class on the given environment.</summary>
	/// <param name="environment">The environment.</param>
	internal FrrRouterLab(RouterLabEnvironment environment)
		: base(environment)
	{
	}

	/// <summary>Gets the login password this lab sets: letters and digits only, because it goes into a shell command line.</summary>
	internal string Password { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(12));

	/// <inheritdoc/>
	internal override string Family => "frr";

	/// <summary>Builds the topology: the <c>linux</c> kind with the capabilities FRR's <c>zebra</c> needs.</summary>
	/// <returns>The topology.</returns>
	internal static ContainerLabTopology Topology() =>
		ContainerLabTopologyBuilder.Create("clab-nt-live-frr")
			.AddNode(NODE, kind: "linux", image: IMAGE, ports: [SSH_PORT.ToString(CultureInfo.InvariantCulture)], capAdd: ["NET_ADMIN", "SYS_ADMIN", "NET_RAW"])
			.Build();

	/// <summary>
	/// Derives the management gateway from the output of <c>ip -4 -o addr show dev eth0</c>: the first address of the subnet of the node's address (<c>172.18.0.5/16</c> gives <c>172.18.0.1</c>),
	/// where Docker puts the bridge gateway.
	/// </summary>
	/// <param name="ipAddrOutput">The output of the command.</param>
	/// <returns>The gateway, or <see langword="null"/> when the text holds no IPv4 address with a prefix length of 8 to 30.</returns>
	internal static string? DeriveGateway(string? ipAddrOutput)
	{
		Match match = _inet.Match(ipAddrOutput ?? string.Empty);
		if (!match.Success
			|| !IPAddress.TryParse(match.Groups["address"].Value, out IPAddress? address)
			|| !int.TryParse(match.Groups["prefix"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int prefix)
			|| prefix is < 8 or > 30)
		{
			return null;
		}

		byte[] octets = address.GetAddressBytes();
		uint value = ((uint)octets[0] << 24) | ((uint)octets[1] << 16) | ((uint)octets[2] << 8) | octets[3];
		uint first = (value & (uint.MaxValue << (32 - prefix))) + 1;
		return string.Create(CultureInfo.InvariantCulture, $"{first >> 24}.{(first >> 16) & 0xFF}.{(first >> 8) & 0xFF}.{first & 0xFF}");
	}

	/// <inheritdoc/>
	internal override Task<ContainerLabTopology> BuildTopologyAsync(CancellationToken cancellationToken) => Task.FromResult(Topology());

	/// <summary>
	/// Restores the default route that the image deletes at start (without it the published port cannot be reached from outside the management subnet) and sets the password of the locked user.
	/// </summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="cancellationToken">A token that abandons the preparation.</param>
	/// <returns>A task that completes when the node is prepared.</returns>
	internal override async Task PrepareAsync(DeployedContainerLab lab, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(lab);

		ContainerLabExecResult address = await lab.ExecAsync(NODE, "ip -4 -o addr show dev eth0", cancellationToken).ConfigureAwait(false);
		string? gateway = DeriveGateway(address.Stdout);
		Assert.True(gateway is not null, $"`ip -4 -o addr show dev eth0` inside the FRR node (exit code {address.ExitCode}) showed no IPv4 management address: {address.Stdout}{address.Stderr}");

		ContainerLabExecResult route = await lab.ExecAsync(NODE, $"ip route replace default via {gateway}", cancellationToken).ConfigureAwait(false);
		Assert.True(route.ExitCode == 0, $"`ip route replace default via {gateway}` inside the FRR node exited with {route.ExitCode}: {route.Stdout}{route.Stderr}");

		ContainerLabExecResult password = await lab.ExecAsync(NODE, $"sh -c \"echo {USER}:{Password} | chpasswd\"", cancellationToken).ConfigureAwait(false);
		Assert.True(password.ExitCode == 0, $"Setting the password of {USER} inside the FRR node exited with {password.ExitCode}: {password.Stderr}");
	}

	/// <inheritdoc/>
	internal override Task<RouterNode> CreateNodeAsync(DeployedContainerLab lab, ContainerLabNodeEndpoint endpoint, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(lab);
		ArgumentNullException.ThrowIfNull(endpoint);

		return Task.FromResult(new RouterNode(lab, LiveNode.ForLabRouter(Family, endpoint.Host, endpoint.Port, "frr", USER, Password, "show version"), IMAGE, "cat /proc/net/tcp /proc/net/tcp6"));
	}
}

/// <summary>
/// The Nokia SR Linux lab of the live tier: one SR Linux node (kind <c>nokia_srlinux</c>, no command, the image's <c>admin</c> with its default password). Its deploy returns once the CLI is ready.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
public sealed class SrlRouterLab : RouterLab
{
	/// <summary>The SR Linux image (anonymously pullable).</summary>
	internal const string IMAGE = "ghcr.io/nokia/srlinux:26.7.2";

	/// <summary>The default login user.</summary>
	internal const string USER = "admin";

	/// <summary>The default password of <see cref="USER"/>.</summary>
	internal const string PASSWORD = "NokiaSrl1!";

	/// <summary>Initializes a new instance of the <see cref="SrlRouterLab"/> class on the real Docker engine.</summary>
	public SrlRouterLab()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SrlRouterLab"/> class on the given environment.</summary>
	/// <param name="environment">The environment.</param>
	internal SrlRouterLab(RouterLabEnvironment environment)
		: base(environment)
	{
	}

	/// <inheritdoc/>
	internal override string Family => "nokia_srl";

	/// <summary>Builds the topology: the kind's own launch command (none given here would be replaced).</summary>
	/// <returns>The topology.</returns>
	internal static ContainerLabTopology Topology() =>
		ContainerLabTopologyBuilder.Create("clab-nt-live-srl")
			.AddNode(NODE, kind: "nokia_srlinux", image: IMAGE, ports: [SSH_PORT.ToString(CultureInfo.InvariantCulture)])
			.Build();

	/// <inheritdoc/>
	internal override Task<ContainerLabTopology> BuildTopologyAsync(CancellationToken cancellationToken) => Task.FromResult(Topology());

	/// <inheritdoc/>
	internal override Task<RouterNode> CreateNodeAsync(DeployedContainerLab lab, ContainerLabNodeEndpoint endpoint, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(lab);
		ArgumentNullException.ThrowIfNull(endpoint);

		// The SSH server of SR Linux listens in the network namespace of the management network instance, not in the namespace of the container.
		return Task.FromResult(new RouterNode(lab, LiveNode.ForLabRouter(Family, endpoint.Host, endpoint.Port, "nokia_srl", USER, PASSWORD, "show version"), IMAGE, "ip netns exec srbase-mgmt cat /proc/net/tcp /proc/net/tcp6"));
	}
}

/// <summary>
/// The MikroTik RouterOS lab of the live tier: one RouterOS 7 Cloud Hosted Router, which a community container image runs as a virtual machine in QEMU (kind <c>linux</c>, the image's own entrypoint), with the
/// fresh-router preparation done before NetTiller connects (<see cref="RouterOsFirstLogin"/>).
/// </summary>
/// <remarks>
/// <para>
/// The image is <see cref="DEFAULT_IMAGE"/>, pinned by digest, unless <see cref="IMAGE_VARIABLE"/> names another. It is used when present locally and pulled otherwise; a pull that the registry denies or does not know
/// skips the tests of the class, any other pull failure fails them (<see cref="LiveImage"/>). The node is one router with no peer and no link: the guest has a single network card that QEMU's user-mode networking
/// provides (<c>ether1</c>, which carries the SSH session), so a data link that containerlab adds to the container never reaches the guest. The rows therefore read and change the state of interfaces that they
/// create on the router themselves (a bridge, and a VLAN on it), and never touch <c>ether1</c>.
/// </para>
/// <para>
/// The router boots in about half a minute after the container starts. Its SSH port is published by number alone, like every router lab, and the base class waits for the TCP port and the SSH banner; the preparation
/// then waits for the guest to answer a command and sets the password and declines the licence ahead of the first NetTiller session.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
public sealed class MikroTikRouterLab : RouterLab
{
	/// <summary>The default image: RouterOS 7.23.8 (long-term) Cloud Hosted Router in the community container image, anonymously pullable, pinned by its digest.</summary>
	internal const string DEFAULT_IMAGE = "evilfreelancer/docker-routeros@sha256:f8a8fd412668f5e995d239621caa98b70ba178d2fb0f6eb938fe977e97b166d9";

	/// <summary>The environment variable that replaces <see cref="DEFAULT_IMAGE"/>.</summary>
	internal const string IMAGE_VARIABLE = "NETTILLER_IT_MIKROTIK_IMAGE";

	/// <summary>The RouterOS version of <see cref="DEFAULT_IMAGE"/>.</summary>
	internal const string DEFAULT_VERSION = "7.23.8";

	/// <summary>The login user; its password is empty until <see cref="RouterOsFirstLogin"/> sets one.</summary>
	internal const string USER = "admin";

	/// <summary>The NetTiller device type of the node.</summary>
	internal const string DEVICE_TYPE = "mikrotik_routeros";

	/// <summary>Initializes a new instance of the <see cref="MikroTikRouterLab"/> class on the real Docker engine.</summary>
	public MikroTikRouterLab()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="MikroTikRouterLab"/> class on the given environment.</summary>
	/// <param name="environment">The environment.</param>
	internal MikroTikRouterLab(RouterLabEnvironment environment)
		: base(environment)
	{
	}

	/// <summary>Gets the image reference the lab runs: the override of <see cref="IMAGE_VARIABLE"/>, or <see cref="DEFAULT_IMAGE"/>.</summary>
	internal static string ImageReference => ResolveImageReference(Environment.GetEnvironmentVariable);

	/// <summary>Gets the login password this lab sets: letters and digits only, because it goes into a command line.</summary>
	internal string Password { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(12));

	/// <summary>Gets the text that the <c>version</c> line of <c>/system resource print</c> must contain: the exact version of the default image, and the major version the driver is written for for any other image.</summary>
	internal static string ExpectedVersion => string.Equals(ImageReference, DEFAULT_IMAGE, StringComparison.Ordinal) ? DEFAULT_VERSION : "7.";

	/// <inheritdoc/>
	internal override string Family => DEVICE_TYPE;

	/// <summary>Reads the image reference from an environment.</summary>
	/// <param name="getVariable">Reads an environment variable; returns <see langword="null"/> when it is not set.</param>
	/// <returns>The value of <see cref="IMAGE_VARIABLE"/> when it is set and not empty, otherwise <see cref="DEFAULT_IMAGE"/>.</returns>
	internal static string ResolveImageReference(Func<string, string?> getVariable)
	{
		ArgumentNullException.ThrowIfNull(getVariable);

		return getVariable(IMAGE_VARIABLE) is { Length: > 0 } configured ? configured : DEFAULT_IMAGE;
	}

	/// <summary>Builds the topology on an image that is known to be available (the hermetic tests use it without Docker): the <c>linux</c> kind with the image's own entrypoint, no capability, no peer and no link.</summary>
	/// <param name="image">The image reference.</param>
	/// <returns>The topology.</returns>
	internal static ContainerLabTopology Topology(string image) =>
		ContainerLabTopologyBuilder.Create("clab-nt-live-mikrotik")
			.AddNode(NODE, kind: "linux", image: image, ports: [SSH_PORT.ToString(CultureInfo.InvariantCulture)])
			.Build();

	/// <inheritdoc/>
	internal override async Task<ContainerLabTopology> BuildTopologyAsync(CancellationToken cancellationToken)
	{
		LiveImageResolution resolution = await LiveImage.ResolveAsync(ImageReference, cancellationToken).ConfigureAwait(false);
		Assert.SkipUnless(resolution.IsAvailable, resolution.UnavailableReason ?? "The RouterOS image is not available.");
		return Topology(ImageReference);
	}

	/// <summary>Prepares the fresh router (its password, the licence question) and describes the node; this runs after the SSH banner is seen, because the preparation talks to the guest.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="endpoint">The published SSH endpoint of the node.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The node.</returns>
	internal override async Task<RouterNode> CreateNodeAsync(DeployedContainerLab lab, ContainerLabNodeEndpoint endpoint, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(lab);
		ArgumentNullException.ThrowIfNull(endpoint);

		await RouterOsFirstLogin.PrepareAsync(endpoint.Host, endpoint.Port, USER, Password, cancellationToken).ConfigureAwait(false);
		string image = await LiveImage.DescribeAsync(ImageReference, cancellationToken).ConfigureAwait(false);
		return new RouterNode(lab, LiveNode.ForLabRouter(Family, endpoint.Host, endpoint.Port, DEVICE_TYPE, USER, Password, "/system resource print"), image, "cat /proc/net/tcp", RetriesRefusedLogins: true);
	}
}
