// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Docker.DotNet;
using Docker.DotNet.Models;

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

using ImageInspectResponse = Docker.DotNet.Models.ImageInspectResponse;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>One node of the mixed lab (see <see cref="MixedLab.Nodes"/>).</summary>
/// <param name="Name">The node name, also its host name and the name of its device target.</param>
/// <param name="DeviceType">The NetTiller device type (<c>linux</c>, <c>nokia_srl</c>, <c>frr</c>, <c>vyos</c>).</param>
/// <param name="ContainerPort">The container port of the node's SSH server, which the lab publishes.</param>
/// <param name="ServiceKey">The key of the credential domain that logs in to the node (see <see cref="MixedLab.Domains"/>).</param>
/// <param name="Loopback">The node's loopback address (a <c>/32</c>), or <see langword="null"/> for a host.</param>
/// <param name="AutonomousSystem">The BGP autonomous system the BGP tests give the node, or <see langword="null"/> for a host.</param>
internal sealed record MixedNode(string Name, string DeviceType, int ContainerPort, string ServiceKey, string? Loopback, int? AutonomousSystem)
{
	/// <summary>Gets a value indicating whether the node is a Linux host (an OpenSSH server).</summary>
	/// <value><see langword="true"/> for <c>h1</c> and <c>h2</c>.</value>
	public bool IsHost => string.Equals(DeviceType, MixedLab.LINUX_DEVICE_TYPE, StringComparison.Ordinal);
}

/// <summary>One end of a link of the mixed lab.</summary>
/// <param name="Node">The node name.</param>
/// <param name="TopologyInterface">The interface name the topology uses (<c>eth1</c>, <c>e1-1</c>).</param>
/// <param name="CliInterface">The interface name the node's own CLI and operating system use (<c>eth1</c>, <c>ethernet-1/1</c>).</param>
/// <param name="Address">The IPv4 address of the end, without a prefix length.</param>
internal sealed record MixedPort(string Node, string TopologyInterface, string CliInterface, string Address)
{
	/// <summary>Gets the topology endpoint (<c>node:interface</c>).</summary>
	/// <value>For example <c>srl:e1-1</c>.</value>
	public string Endpoint => $"{Node}:{TopologyInterface}";
}

/// <summary>One link of the mixed lab: its two ends and the subnet they share.</summary>
/// <param name="Name">The link name (<c>LINK1</c> to <c>LINK4</c>).</param>
/// <param name="A">The first end.</param>
/// <param name="B">The second end.</param>
/// <param name="PrefixLength">The prefix length of the link's subnet.</param>
/// <param name="NeedsVyos">Whether the link exists only when the lab has a VyOS node.</param>
internal sealed record MixedLink(string Name, MixedPort A, MixedPort B, int PrefixLength, bool NeedsVyos = false)
{
	/// <summary>Gets the address of an end in CIDR notation (<c>10.0.23.1/30</c>).</summary>
	/// <param name="port">One of the two ends.</param>
	/// <returns>The address and the prefix length.</returns>
	public string Cidr(MixedPort port)
	{
		ArgumentNullException.ThrowIfNull(port);

		return string.Create(CultureInfo.InvariantCulture, $"{port.Address}/{PrefixLength}");
	}
}

/// <summary>
/// The shared lab of the mixed-NOS tests: ONE lab with Nokia SR Linux, FRRouting, two Linux hosts and (when its image can be had) VyOS, driven through ONE multi-domain NetTiller worker host.
/// </summary>
/// <remarks>
/// <para>
/// <b>Topology</b> (a line, plus a VyOS leaf; the Linux hosts publish 2222, the routers 22; SR Linux interfaces are <c>ethernet-1/N</c> in the CLI and <c>e1-N</c> in the topology):
/// </para>
/// <code>
///   h1 --eth1-- LINK1 --e1-1-- srl --e1-2-- LINK2 --eth1-- frr --eth2-- LINK3 --eth1-- h2
///                                                          frr --eth3-- LINK4 --eth1-- vyos      (only when the VyOS image is available)
///
///   LINK1  192.168.1.0/24   h1 .10   srl .1          LINK3  10.0.34.0/30   frr .1   h2 .2
///   LINK2  10.0.23.0/30     srl .1   frr .2          LINK4  10.0.35.0/30   frr .1   vyos .2
///   loopbacks (/32)      srl 10.255.0.2   frr 10.255.0.3   vyos 10.255.0.4        BGP AS  srl 65002   frr 65003   vyos 65004
/// </code>
/// <para>
/// The far end of the line is two nodes here so that ONE lab serves both test sets: <c>h2</c> (Linux, the free set) on <c>LINK3</c> and <c>vyos</c> (the bring-your-own-image set) on its own link <c>LINK4</c> to a spare port of
/// <c>frr</c>. None of the subnets overlaps containerlab's management network. The tables <see cref="Nodes"/> and <see cref="Links"/> are the single source of the topology, the addressing, the targets and the
/// credential domains.
/// </para>
/// <para>
/// <b>VyOS is optional.</b> The image is resolved without skipping the class (<see cref="ClabLabs.ResolveVyosImageAsync(CancellationToken)"/> would skip every test): when the registry denies or does not know
/// it, <see cref="HasVyos"/> is <see langword="false"/>, the lab has no <c>vyos</c> node and no <c>LINK4</c>, and a test that needs VyOS calls <see cref="RequireVyos"/> to skip. A malformed override or a pull
/// error other than denied or unknown FAILS the fixture; so does an image that is present but does not boot. Adding the VyOS node switches the WHOLE lab's management network to IPv6-auto (a VyOS requirement of
/// the kind). <see cref="VyosImageDescription"/> records the image id and digest, because <c>:latest</c> moves.
/// </para>
/// <para>
/// <b>Cost</b>: image resolution plus the deploy of the largest lab of the tier, then the class setup below (see docs/dev/containerlab/integration-tier.md section 10.5 for the measured costs as they are recorded).
/// </para>
/// <para>
/// <b>Class setup</b> (<see cref="PrepareAsync"/>, before any test): FRR gets its default route and <c>admin</c> password back, every SSH port is awaited, the Linux hosts get a seeded configuration file
/// (<see cref="LINUX_CONFIG_FILE"/>, what the <c>linux</c> driver's running-configuration command <see cref="LINUX_RUNNING_CONFIG_COMMAND"/> reads) and a <c>show</c> shim, the Linux host keys are read (the
/// Linux domain is <c>Strict</c>, pinned <c>host:port</c> for both hosts), and every link and loopback is ADDRESSED (<see cref="MixedAddressing"/>); the addresses are left in place. A test therefore starts from a
/// lab whose links are up and whose baseline configuration is stable. Tests of the class share the devices and run one after another: each puts back what it changed and asserts that it did.
/// </para>
/// <para>
/// <b>Credentials and domains</b> (<see cref="Domains"/>): one NetTiller credential domain per credential SET, each registered under a service key: <see cref="LINUX_KEY"/> (<c>nt</c> plus the sudo secret, both
/// <see cref="Password"/>), <see cref="SRL_KEY"/> (<c>admin</c>/<c>NokiaSrl1!</c>), <see cref="FRR_KEY"/> (<c>admin</c> and the random <see cref="FrrPassword"/>) and <see cref="VYOS_KEY"/> (<c>admin</c>/<c>admin</c>, with
/// <c>ScannedSecrets = []</c> because <c>admin</c> is part of ordinary output). Every device is reached through the same helper host with its own Docker-assigned port, so a host key pin is <c>host:port</c>; the
/// Linux domain pins both hosts. Targets carry the node's endpoint, device type and service key (<see cref="Target"/>, <see cref="MixedTargets"/>).
/// </para>
/// <para>
/// <b>FRR daemons.</b> The FRR image runs only <c>zebra</c>, <c>staticd</c> and <c>mgmtd</c>; a BGP test must start <c>bgpd</c> first (<see cref="MixedAddressing.EnableFrrDaemonAsync"/>, which keeps the addresses).
/// </para>
/// <para>
/// Usage (a new mixed-lab test class shares ONE lab with this one by being another part of the partial test class <see cref="MixedContainerLabTests"/>, or deploys its own with
/// <c>IClassFixture&lt;MixedLab&gt;</c>):
/// </para>
/// <code>
/// DeployedContainerLab lab = await labFixture.RequireAsync();                       // skip, fail or the shared lab
/// labFixture.RequireVyos();                                                        // only in a test that needs VyOS
/// await using NetTillerWorkerHost host = await labFixture.StartHostAsync(lab, extraWorkflows: [typeof(MyParent)], cancellationToken: ct);
/// DeviceTargetV2 frr = MixedLab.Target(lab, MixedLab.FRR);                         // host:port, "frr" device type, "frr" service key
/// string running = await MixedAddressing.FrrRunAsync(lab, MixedLab.FRR, "show running-config", ct);   // the device's own view, not through NetTiller
/// </code>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
public sealed class MixedLab : ClabLabFixture
{
	/// <summary>The Linux host at the left end of the line (<c>LINK1</c>).</summary>
	internal const string H1 = "h1";

	/// <summary>The Nokia SR Linux router.</summary>
	internal const string SRL = "srl";

	/// <summary>The FRRouting router in the middle of the line.</summary>
	internal const string FRR = "frr";

	/// <summary>The Linux host at the right end of the line (<c>LINK3</c>).</summary>
	internal const string H2 = "h2";

	/// <summary>The VyOS router, a leaf of <c>frr</c> (<c>LINK4</c>); present only when <see cref="HasVyos"/>.</summary>
	internal const string VYOS = "vyos";

	/// <summary>The NetTiller device type of the Linux hosts.</summary>
	internal const string LINUX_DEVICE_TYPE = "linux";

	/// <summary>The service key of the Linux credential domain (both hosts).</summary>
	internal const string LINUX_KEY = "linux";

	/// <summary>The service key of the SR Linux credential domain.</summary>
	internal const string SRL_KEY = "srl";

	/// <summary>The service key of the FRR credential domain.</summary>
	internal const string FRR_KEY = "frr";

	/// <summary>The service key of the VyOS credential domain.</summary>
	internal const string VYOS_KEY = "vyos";

	/// <summary>The service key of the extra domain of <see cref="LockedDomain"/>.</summary>
	internal const string LOCKED_KEY = "locked";

	/// <summary>The file on each Linux host that the <c>linux</c> driver reads as its running configuration.</summary>
	internal const string LINUX_CONFIG_FILE = "/var/tmp/nt-running.conf";

	/// <summary>The running-configuration command of the <c>linux</c> driver in this lab: the file <see cref="LINUX_CONFIG_FILE"/>. Pass it to the worker host (<see cref="StartHostAsync"/> does).</summary>
	internal const string LINUX_RUNNING_CONFIG_COMMAND = "cat " + LINUX_CONFIG_FILE;

	/// <summary>The name of the lab (containerlab adds its prefix).</summary>
	internal const string LAB_NAME = "clab-nt-mixed";

	/// <summary>The command every device of the lab answers, the Linux hosts through the <c>show</c> shim <see cref="PrepareAsync"/> installs.</summary>
	internal const string COMMON_COMMAND = "show version";

	private const string SHIM_PATH = "/usr/local/bin/show";

	private const string ROUTER_HOST_KEY_FILE = "/etc/ssh/ssh_host_ecdsa_key.pub";

	// The sshd of VyOS serves an RSA and an Ed25519 key and no ECDSA key, and the SSH client builds in no Ed25519, so it negotiates the RSA key.
	private const string VYOS_HOST_KEY_FILE = "/etc/ssh/ssh_host_rsa_key.pub";

	/// <summary>The nodes of the lab, in line order. <c>vyos</c> is listed last and exists only when <see cref="HasVyos"/>.</summary>
	internal static readonly IReadOnlyList<MixedNode> Nodes =
	[
		new(H1, LINUX_DEVICE_TYPE, ClabLabs.OPEN_SSH_PORT, LINUX_KEY, null, null),
		new(SRL, ClabLabs.SRL_DEVICE_TYPE, ClabLabs.SRL_SSH_PORT, SRL_KEY, "10.255.0.2", 65002),
		new(FRR, ClabLabs.FRR_DEVICE_TYPE, ClabLabs.FRR_SSH_PORT, FRR_KEY, "10.255.0.3", 65003),
		new(H2, LINUX_DEVICE_TYPE, ClabLabs.OPEN_SSH_PORT, LINUX_KEY, null, null),
		new(VYOS, ClabLabs.VYOS_DEVICE_TYPE, ClabLabs.VYOS_SSH_PORT, VYOS_KEY, "10.255.0.4", 65004),
	];

	/// <summary>The links of the lab with their addresses (see the table in the class remarks). <c>LINK4</c> exists only when <see cref="HasVyos"/>.</summary>
	internal static readonly IReadOnlyList<MixedLink> Links =
	[
		new("LINK1", new(H1, "eth1", "eth1", "192.168.1.10"), new(SRL, "e1-1", ClabLabs.SrlInterface(1), "192.168.1.1"), 24),
		new("LINK2", new(SRL, "e1-2", ClabLabs.SrlInterface(2), "10.0.23.1"), new(FRR, "eth1", "eth1", "10.0.23.2"), 30),
		new("LINK3", new(FRR, "eth2", "eth2", "10.0.34.1"), new(H2, "eth1", "eth1", "10.0.34.2"), 30),
		new("LINK4", new(FRR, "eth3", "eth3", "10.0.35.1"), new(VYOS, "eth1", "eth1", "10.0.35.2"), 30, NeedsVyos: true),
	];

	private readonly Dictionary<string, string> _hostKeys = new(StringComparer.Ordinal);

	private Stopwatch? _deployWatch;

	/// <summary>Gets the login (and <c>sudo</c>) password of both Linux hosts, generated per fixture.</summary>
	public string Password { get; } = ClabLabs.NewPassword();

	/// <summary>Gets the password of the FRR <c>admin</c> user, generated per fixture.</summary>
	public string FrrPassword { get; } = ClabLabs.NewPassword();

	/// <summary>Gets a value indicating whether the lab has a VyOS node (the image could be had). Meaningful once <see cref="ClabLabFixture.RequireAsync"/> has returned.</summary>
	/// <value><see langword="true"/> when <c>vyos</c> and <c>LINK4</c> exist.</value>
	public bool HasVyos { get; private set; }

	/// <summary>Gets why there is no VyOS node (the registry's refusal), or <see langword="null"/> when there is one.</summary>
	public string? VyosUnavailableReason { get; private set; }

	/// <summary>Gets the VyOS image reference of the node (empty when there is none).</summary>
	public string VyosImage { get; private set; } = string.Empty;

	/// <summary>Gets what the Docker engine says about the VyOS image that ran: its id, its repository digests and its creation time (empty when there is none).</summary>
	public string VyosImageDescription { get; private set; } = string.Empty;

	/// <summary>Gets how long the image resolution and the deploy took, INCLUDING any wait for the machine-wide deploy lock held by another test process.</summary>
	public TimeSpan DeployDuration { get; private set; }

	/// <summary>Gets how long <see cref="PrepareAsync"/> took (readiness waits, seeding, host keys and addressing).</summary>
	public TimeSpan PrepareDuration { get; private set; }

	/// <summary>Gets the names of the nodes the lab has, in line order (<c>vyos</c> only when <see cref="HasVyos"/>).</summary>
	public IReadOnlyList<string> NodeNames => [.. Nodes.Where(node => HasVyos || node.Name != VYOS).Select(static node => node.Name)];

	/// <summary>Gets the links the lab has (<c>LINK4</c> only when <see cref="HasVyos"/>).</summary>
	internal IReadOnlyList<MixedLink> ActiveLinks => [.. Links.Where(link => HasVyos || !link.NeedsVyos)];

	/// <summary>Gets a node of the table by name.</summary>
	/// <param name="name">The node name.</param>
	/// <returns>The node.</returns>
	/// <exception cref="ArgumentException">There is no such node in the table.</exception>
	internal static MixedNode Node(string name) =>
		Nodes.FirstOrDefault(node => node.Name == name) ?? throw new ArgumentException($"'{name}' is not a node of the mixed lab.", nameof(name));

	/// <summary>Skips the calling test when the lab has no VyOS node.</summary>
	public void RequireVyos() => Assert.SkipUnless(HasVyos, VyosUnavailableReason ?? "The VyOS image is not available, so the lab has no VyOS node.");

	/// <summary>Builds the device target of a node: its published endpoint, device type and service key.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="node">The node name (also the target's name).</param>
	/// <returns>The target.</returns>
	internal static DeviceTargetV2 Target(DeployedContainerLab lab, string node)
	{
		MixedNode entry = Node(node);
		return ClabLabs.Target(lab, entry.Name, entry.DeviceType, entry.ContainerPort, entry.ServiceKey);
	}

	/// <summary>Builds the targets of the given nodes, in the order given.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="nodes">The node names.</param>
	/// <returns>One target per node.</returns>
	internal static List<DeviceTargetV2> Targets(DeployedContainerLab lab, params IReadOnlyList<string> nodes) => [.. nodes.Select(node => Target(lab, node))];

	/// <summary>Builds the targets of every node of the lab, in line order (<c>h1</c>, <c>srl</c>, <c>frr</c>, <c>h2</c>, then <c>vyos</c> when present), each with the right device type and service key.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <returns>The targets.</returns>
	internal List<DeviceTargetV2> MixedTargets(DeployedContainerLab lab) => Targets(lab, [.. NodeNames]);

	/// <summary>Makes options <c>Strict</c> with a <c>host:port</c> pin for a node (when asked to), keeping the pins already there.</summary>
	private NetTillerOptions Pinned(DeployedContainerLab lab, string node, NetTillerOptions options, bool pin)
	{
		if (pin)
		{
			ContainerLabNodeEndpoint endpoint = lab.GetNodeEndpoint(node, Node(node).ContainerPort);
			LabSshSettings.For(options).HostKeyVerification = SshHostKeyVerificationMode.Strict;
			LabSshSettings.For(options).HostKeyFingerprints[$"{endpoint.Host}:{endpoint.Port}"] = HostKey(node);
		}

		return options;
	}

	/// <summary>Builds the credential domains: one per credential set, each under its service key (see the class remarks). The VyOS domain is included only when <see cref="HasVyos"/>.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="pinRouters">
	/// <see langword="false"/> (the default): the router domains accept any host key (the keys are generated per deployment), which is what lets a request through the WRONG domain reach the login and fail as
	/// <c>AuthFailed</c>. <see langword="true"/>: every router domain is <c>Strict</c> with a <c>host:port</c> pin for its own router (the key the SSH client negotiates: ECDSA, RSA for VyOS), so a request through the
	/// wrong domain is refused as <c>HostKeyRejected</c> before authentication.
	/// </param>
	/// <returns>The domains.</returns>
	internal IReadOnlyList<NetTillerDomain> Domains(DeployedContainerLab lab, bool pinRouters = false)
	{
		ArgumentNullException.ThrowIfNull(lab);

		List<NetTillerDomain> domains = [LinuxDomain(lab), SrlDomain(lab, pinRouters), FrrDomain(lab, pinRouters)];
		if (HasVyos)
		{
			domains.Add(VyosDomain(lab, pinRouters));
		}

		return domains;
	}

	/// <summary>Gets the SHA-256 host key fingerprint (<c>SHA256:...</c>, of the ECDSA key, the RSA key for VyOS) of a node, read at class setup.</summary>
	/// <param name="node">The node name.</param>
	/// <returns>The fingerprint, in the form NetTiller's host key pins and <c>ssh-keygen -lf</c> use.</returns>
	internal string HostKey(string node) =>
		_hostKeys.TryGetValue(node, out string? fingerprint) ? fingerprint : throw new ArgumentException($"The host key of '{node}' was not read: it is not a node of this lab.", nameof(node));

	/// <summary>
	/// Builds the credential domain of the Linux hosts: user <c>nt</c>, the sudo secret, device type <c>linux</c>, and <c>Strict</c> host key verification with a <c>host:port</c> pin for BOTH hosts (they share the
	/// helper's host name, so a pin keyed by host alone could not tell them apart).
	/// </summary>
	/// <param name="lab">The deployed lab.</param>
	/// <returns>The domain, under <see cref="LINUX_KEY"/>.</returns>
	internal NetTillerDomain LinuxDomain(DeployedContainerLab lab)
	{
		ArgumentNullException.ThrowIfNull(lab);

		NetTillerOptions options = ClabLabs.DeviceOptions(lab, H1, Password, _hostKeys[H1]);
		options.DeviceType = LINUX_DEVICE_TYPE;
		ContainerLabNodeEndpoint h2 = lab.GetNodeEndpoint(H2, ClabLabs.OPEN_SSH_PORT);
		LabSshSettings.For(options).HostKeyFingerprints[$"{h2.Host}:{h2.Port}"] = _hostKeys[H2];
		return new NetTillerDomain(LINUX_KEY, options);
	}

	/// <summary>Builds the credential domain of SR Linux: <c>admin</c> with the image's default password, device type <c>nokia_srl</c>.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="pin">Whether to verify the host key <c>Strict</c>ly against the read fingerprint.</param>
	/// <returns>The domain, under <see cref="SRL_KEY"/>.</returns>
	internal NetTillerDomain SrlDomain(DeployedContainerLab lab, bool pin = false)
	{
		ArgumentNullException.ThrowIfNull(lab);

		return new NetTillerDomain(SRL_KEY, Pinned(lab, SRL, ClabLabs.SrlDeviceOptions(lab, SRL), pin));
	}

	/// <summary>Builds the credential domain of FRR: <c>admin</c> with <see cref="FrrPassword"/>, device type <c>frr</c>, a 30 s read timeout.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="pin">Whether to verify the host key <c>Strict</c>ly against the read fingerprint.</param>
	/// <returns>The domain, under <see cref="FRR_KEY"/>.</returns>
	internal NetTillerDomain FrrDomain(DeployedContainerLab lab, bool pin = false)
	{
		ArgumentNullException.ThrowIfNull(lab);

		NetTillerOptions options = ClabLabs.FrrDeviceOptions(lab, FRR, FrrPassword);
		options.ReadTimeout = TimeSpan.FromSeconds(30);
		return new NetTillerDomain(FRR_KEY, Pinned(lab, FRR, options, pin));
	}

	/// <summary>Builds the credential domain of VyOS: the kind's <c>admin</c>/<c>admin</c>, device type <c>vyos</c>, a 90 s read timeout, and <c>ScannedSecrets = []</c> (the password is part of ordinary output).</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="pin">Whether to verify the host key <c>Strict</c>ly against the read fingerprint.</param>
	/// <returns>The domain, under <see cref="VYOS_KEY"/>.</returns>
	/// <exception cref="InvalidOperationException">The lab has no VyOS node.</exception>
	internal NetTillerDomain VyosDomain(DeployedContainerLab lab, bool pin = false)
	{
		ArgumentNullException.ThrowIfNull(lab);
		if (!HasVyos)
		{
			throw new InvalidOperationException("The lab has no VyOS node.");
		}

		NetTillerOptions options = ClabLabs.VyosDeviceOptions(lab, VYOS);
		options.ReadTimeout = TimeSpan.FromSeconds(90);
		return new NetTillerDomain(VYOS_KEY, Pinned(lab, VYOS, options, pin)) { ScannedSecrets = [] };
	}

	/// <summary>
	/// Builds the extra domain of the override tests: the FRR credentials and endpoint under <see cref="LOCKED_KEY"/>, with request-level connection overrides OFF. A request through it that names another host,
	/// port or device type than the domain's own (the FRR node, <c>frr</c>) is refused as <c>Unsupported</c> before any connection is made.
	/// </summary>
	/// <param name="lab">The deployed lab.</param>
	/// <returns>The domain; pass it to <see cref="StartHostAsync"/> as an extra domain.</returns>
	internal NetTillerDomain LockedDomain(DeployedContainerLab lab) => FrrDomain(lab, pin: false) with { Key = LOCKED_KEY, AllowRequestConnectionOverride = false };

	/// <summary>Starts a worker host with every domain of the lab (see <see cref="Domains"/>), the <c>linux</c> running-configuration command and the given test-only workflows.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="extraWorkflows">Test-only workflow types registered next to the real ones; <see langword="null"/> for none.</param>
	/// <param name="extraDomains">Domains added to the lab's own (for example <see cref="LockedDomain"/>); <see langword="null"/> for none.</param>
	/// <param name="pinRouters">Whether the router domains verify host keys <c>Strict</c>ly (see <see cref="Domains"/>).</param>
	/// <param name="cancellationToken">A token that abandons the start.</param>
	/// <returns>The running host; the caller disposes it.</returns>
	internal Task<NetTillerWorkerHost> StartHostAsync(
		DeployedContainerLab lab,
		IReadOnlyList<Type>? extraWorkflows = null,
		IReadOnlyList<NetTillerDomain>? extraDomains = null,
		bool pinRouters = false,
		CancellationToken cancellationToken = default) =>
		NetTillerWorkerHost.StartAsync([.. Domains(lab, pinRouters), .. extraDomains ?? []], extraWorkflows, LINUX_RUNNING_CONFIG_COMMAND, cancellationToken);

	/// <inheritdoc/>
	protected override async Task<ContainerLabTopology> BuildTopologyAsync(CancellationToken cancellationToken)
	{
		_deployWatch = Stopwatch.StartNew();

		// Not ClabLabs.ResolveVyosImageAsync(CancellationToken): that one SKIPS the test when the registry denies the image, which here would skip the free set too.
		ClabImageResolution vyos = await ClabLabs.ResolveVyosImageAsync(Environment.GetEnvironmentVariable, ClabImages.DockerStore, cancellationToken).ConfigureAwait(false);
		HasVyos = vyos.IsAvailable;
		VyosUnavailableReason = vyos.IsAvailable ? null : vyos.UnavailableReason ?? "The VyOS image is not available.";
		if (HasVyos)
		{
			VyosImage = vyos.Reference;
			VyosImageDescription = await DescribeImageAsync(vyos.Reference, cancellationToken).ConfigureAwait(false);
		}

		ContainerLabTopologyBuilder builder = ContainerLabTopologyBuilder.Create(LAB_NAME)
			.AddOpenSshNode(H1, Password)
			.AddSrlNode(SRL)
			.AddFrrNode(FRR)
			.AddOpenSshNode(H2, Password);
		if (HasVyos)
		{
			builder = builder.AddVyosNode(VYOS, VyosImage);
		}

		foreach (MixedLink link in ActiveLinks)
		{
			builder = builder.AddLink(link.A.Endpoint, link.B.Endpoint);
		}

		return builder.Build();
	}

	/// <inheritdoc/>
	protected override async Task PrepareAsync(DeployedContainerLab lab, CancellationToken cancellationToken)
	{
		DeployDuration = _deployWatch?.Elapsed ?? TimeSpan.Zero;
		Stopwatch stopwatch = Stopwatch.StartNew();

		// The route and password first (a published FRR port is unreachable without the route), then every SSH port.
		_ = await ClabLabs.PrepareFrrAsync(lab, FRR, FrrPassword, cancellationToken).ConfigureAwait(false);
		foreach (string node in NodeNames)
		{
			_ = await ClabLabs.WaitForSshAsync(lab, node, Node(node).ContainerPort, cancellationToken: cancellationToken).ConfigureAwait(false);
		}

		foreach (string host in (string[])[H1, H2])
		{
			await FleetLabs.SeedConfigAsync(lab, host, LINUX_CONFIG_FILE, revision: 1, cancellationToken).ConfigureAwait(false);
			_ = await FleetLabs.ShellOrFailAsync(
				lab,
				host,
				$"echo '#!/bin/sh' > {SHIM_PATH} && echo 'echo mixed-lab-linux-host `hostname` $*' >> {SHIM_PATH} && chmod 755 {SHIM_PATH}",
				cancellationToken).ConfigureAwait(false);
		}

		// The key of a node's sshd that the SSH client negotiates (ECDSA, RSA for VyOS): the OpenSSH server image keeps it under /config, the routers under /etc/ssh.
		foreach (string node in NodeNames)
		{
			string keyFile = Node(node).IsHost ? ClabLabs.OPEN_SSH_HOST_KEY_FILE : node == VYOS ? VYOS_HOST_KEY_FILE : ROUTER_HOST_KEY_FILE;
			_hostKeys[node] = await ClabLabs.ReadFingerprintAsync(lab, node, keyFile, cancellationToken).ConfigureAwait(false);
		}

		await MixedAddressing.AssignAsync(lab, this, cancellationToken).ConfigureAwait(false);
		PrepareDuration = stopwatch.Elapsed;
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client is disposed by the using declaration.")]
	private static async Task<string> DescribeImageAsync(string reference, CancellationToken cancellationToken)
	{
		using DockerClient client = new DockerClientBuilder().Build();
		ImageInspectResponse inspect = await client.Images.InspectImageAsync(reference, cancellationToken).ConfigureAwait(false);
		string digests = inspect.RepoDigests is { Count: > 0 } repoDigests ? string.Join(", ", repoDigests) : "(no repository digest: a local image)";
		return string.Create(CultureInfo.InvariantCulture, $"{reference} id={inspect.ID} digests=[{digests}] created={inspect.Created:O}");
	}
}
