// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

/// <content>The router nodes of the vendor labs: FRRouting, Nokia SR Linux, VyOS and MikroTik RouterOS. Thin factories over data verified against the real images, plus the preparation FRR needs.</content>
internal static partial class ClabLabs
{
	/// <summary>The FRRouting image built for containerlab.</summary>
	public const string FRR_IMAGE = "quay.io/frrouting/frr:containerlab-10.7.1";

	/// <summary>The container port of the SSH server in the FRR image.</summary>
	public const int FRR_SSH_PORT = 22;

	/// <summary>The login user of the FRR image; its shell is <c>vtysh</c>, and its password is locked until <see cref="PrepareFrrAsync"/> sets one.</summary>
	public const string FRR_USER = "admin";

	/// <summary>The NetTiller device type of FRR nodes (the type that detection finds on a real FRR node).</summary>
	public const string FRR_DEVICE_TYPE = "frr";

	/// <summary>The Nokia SR Linux image (anonymously pullable).</summary>
	public const string SRL_IMAGE = "ghcr.io/nokia/srlinux:26.7.2";

	/// <summary>The containerlab kind of SR Linux nodes.</summary>
	public const string SRL_KIND = "nokia_srlinux";

	/// <summary>The container port of SR Linux's SSH server.</summary>
	public const int SRL_SSH_PORT = 22;

	/// <summary>The default login user of SR Linux.</summary>
	public const string SRL_USER = "admin";

	/// <summary>The default password of SR Linux's <c>admin</c> user.</summary>
	public const string SRL_PASSWORD = "NokiaSrl1!";

	/// <summary>The NetTiller device type of SR Linux nodes (the type that detection finds on a real SR Linux node).</summary>
	public const string SRL_DEVICE_TYPE = "nokia_srl";

	/// <summary>The containerlab kind of VyOS nodes.</summary>
	public const string VYOS_KIND = "vyosnetworks_vyos";

	/// <summary>The default VyOS image; override it with the environment variable <see cref="VYOS_IMAGE_VARIABLE"/>.</summary>
	public const string DEFAULT_VYOS_IMAGE = "ghcr.io/gold-bull/vyos-stream:latest";

	/// <summary>The environment variable that replaces <see cref="DEFAULT_VYOS_IMAGE"/>.</summary>
	public const string VYOS_IMAGE_VARIABLE = "NETTILLER_IT_VYOS_IMAGE";

	/// <summary>The container port of VyOS's SSH server.</summary>
	public const int VYOS_SSH_PORT = 22;

	/// <summary>The kind's login user of VyOS.</summary>
	public const string VYOS_USER = "admin";

	/// <summary>The kind's password of VyOS's <c>admin</c> user. It is a substring of ordinary device output (<c>admin@n1</c>), so a domain using it sets <see cref="NetTillerDomain.ScannedSecrets"/> to empty.</summary>
	public const string VYOS_PASSWORD = "admin";

	/// <summary>The NetTiller device type of VyOS nodes.</summary>
	public const string VYOS_DEVICE_TYPE = "vyos";

	/// <summary>The management network a lab with a VyOS node needs: VyOS's Docker documentation wants an IPv6-enabled network, and <c>auto</c> lets containerlab pick the subnet.</summary>
	public static readonly ContainerLabMgmtNetwork VyosMgmt = new() { Ipv6Subnet = "auto" };

	/// <summary>
	/// The default MikroTik RouterOS image: RouterOS 7.23.8 (long-term) Cloud Hosted Router in a community container image that runs the vendor's disk image in QEMU, anonymously pullable and pinned by its digest;
	/// override it with the environment variable <see cref="MIKROTIK_IMAGE_VARIABLE"/>.
	/// </summary>
	public const string DEFAULT_MIKROTIK_IMAGE = "evilfreelancer/docker-routeros@sha256:f8a8fd412668f5e995d239621caa98b70ba178d2fb0f6eb938fe977e97b166d9";

	/// <summary>The environment variable that replaces <see cref="DEFAULT_MIKROTIK_IMAGE"/>.</summary>
	public const string MIKROTIK_IMAGE_VARIABLE = "NETTILLER_IT_MIKROTIK_IMAGE";

	/// <summary>The RouterOS version of <see cref="DEFAULT_MIKROTIK_IMAGE"/>.</summary>
	public const string DEFAULT_MIKROTIK_VERSION = "7.23.8";

	/// <summary>The container port of the SSH server of the RouterOS image.</summary>
	public const int MIKROTIK_SSH_PORT = 22;

	/// <summary>The login user of the RouterOS image; its password is empty until <c>RouterOsFirstLogin</c> sets one.</summary>
	public const string MIKROTIK_USER = "admin";

	/// <summary>The NetTiller device type of RouterOS nodes.</summary>
	public const string MIKROTIK_DEVICE_TYPE = "mikrotik_routeros";

	private static readonly Regex _shellSafe = new(@"^[A-Za-z0-9]{1,128}$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

	private static readonly Regex _inet = new(@"\binet\s+(?<address>\d{1,3}(?:\.\d{1,3}){3})/(?<prefix>\d{1,2})\b", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

	/// <summary>Adds an FRRouting node: the containerlab FRR image of the <c>linux</c> kind, SSH published, with the capabilities FRR's zebra needs. Call <see cref="PrepareFrrAsync"/> after the deploy.</summary>
	/// <param name="builder">The topology builder.</param>
	/// <param name="name">The node name.</param>
	/// <returns>The builder, for chaining.</returns>
	public static ContainerLabTopologyBuilder AddFrrNode(this ContainerLabTopologyBuilder builder, string name)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return builder.AddNode(name, kind: LINUX_KIND, image: FRR_IMAGE, ports: [FRR_SSH_PORT.ToString(CultureInfo.InvariantCulture)], capAdd: [NET_ADMIN, "SYS_ADMIN", "NET_RAW"]);
	}

	/// <summary>
	/// Makes a deployed FRR node reachable and loggable: restores the default route its image deletes (without it a published port cannot be reached from a source outside the management subnet, which
	/// is how the host reaches it on Rancher Desktop) and sets the password of the locked <c>admin</c> user. Run it BEFORE <see cref="WaitForSshAsync"/>.
	/// </summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="node">The node name.</param>
	/// <param name="password">The password to set; letters and digits only (it goes into a shell command line), for example <see cref="NewPassword"/>.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The management gateway the default route now points at.</returns>
	/// <exception cref="ArgumentException">The password is not letters and digits only.</exception>
	public static async Task<string> PrepareFrrAsync(DeployedContainerLab lab, string node, string password, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(lab);
		ArgumentException.ThrowIfNullOrWhiteSpace(node);
		EnsureShellSafe(password);

		// The gateway of the management network is the first address of its subnet; the subnet comes from the node's own management address (the topology rarely names one).
		ContainerLabExecResult address = await lab.ExecAsync(node, "ip -4 -o addr show dev eth0", cancellationToken).ConfigureAwait(false);
		string? gateway = DeriveGateway(address.Stdout);
		if (gateway is null)
		{
			Assert.Fail($"`ip -4 -o addr show dev eth0` inside {node} (exit code {address.ExitCode}) showed no IPv4 management address to derive the gateway from: {address.Stdout}{address.Stderr}");
		}

		// replace, not add: idempotent whether or not a default route exists.
		ContainerLabExecResult route = await lab.ExecAsync(node, $"ip route replace default via {gateway}", cancellationToken).ConfigureAwait(false);
		if (route.ExitCode != 0)
		{
			Assert.Fail($"`ip route replace default via {gateway}` inside {node} exited with {route.ExitCode}: {route.Stdout}{route.Stderr}");
		}

		ContainerLabExecResult chpasswd = await lab.ExecAsync(node, $"sh -c \"echo {FRR_USER}:{password} | chpasswd\"", cancellationToken).ConfigureAwait(false);
		if (chpasswd.ExitCode != 0)
		{
			Assert.Fail($"Setting the {FRR_USER} password inside {node} with chpasswd exited with {chpasswd.ExitCode}: {chpasswd.Stderr}");
		}

		return gateway!;
	}

	/// <summary>
	/// Derives the management gateway from the output of <c>ip -4 -o addr show dev eth0</c>: the first usable address of the subnet the node's address is in (<c>172.18.0.5/16</c> gives
	/// <c>172.18.0.1</c>), which is where Docker and containerlab put the bridge gateway unless a topology says otherwise.
	/// </summary>
	/// <param name="ipAddrOutput">The output of the <c>ip addr</c> command, or just an address with its prefix length.</param>
	/// <returns>The gateway, or <see langword="null"/> when the text holds no IPv4 address with a prefix length of 8 to 30.</returns>
	public static string? DeriveGateway(string? ipAddrOutput)
	{
		if (string.IsNullOrEmpty(ipAddrOutput))
		{
			return null;
		}

		// Accept a bare "a.b.c.d/nn" as well as the "inet a.b.c.d/nn" of ip addr.
		Match match = _inet.Match(ipAddrOutput.Contains("inet", StringComparison.Ordinal) ? ipAddrOutput : "inet " + ipAddrOutput.Trim());
		if (!match.Success
			|| !IPAddress.TryParse(match.Groups["address"].Value, out IPAddress? address)
			|| !int.TryParse(match.Groups["prefix"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int prefix)
			|| prefix is < 8 or > 30)
		{
			return null;
		}

		byte[] octets = address.GetAddressBytes();
		uint value = ((uint)octets[0] << 24) | ((uint)octets[1] << 16) | ((uint)octets[2] << 8) | octets[3];
		uint mask = uint.MaxValue << (32 - prefix);
		uint first = (value & mask) + 1;
		return string.Create(CultureInfo.InvariantCulture, $"{first >> 24}.{(first >> 16) & 0xFF}.{(first >> 8) & 0xFF}.{first & 0xFF}");
	}

	/// <summary>Maps a deployed FRR node to NetTiller connection options: user <see cref="FRR_USER"/> with the password <see cref="PrepareFrrAsync"/> set, device type <see cref="FRR_DEVICE_TYPE"/>, any host key, patient timeouts.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="node">The node name.</param>
	/// <param name="password">The password given to <see cref="PrepareFrrAsync"/>.</param>
	/// <returns>The options.</returns>
	public static NetTillerOptions FrrDeviceOptions(DeployedContainerLab lab, string node, string password) =>
		DeviceOptions(lab, node, FRR_SSH_PORT, FRR_USER, password, secret: null, hostKeyFingerprint: null, deviceType: FRR_DEVICE_TYPE);

	/// <summary>Adds a Nokia SR Linux node: <c>kind: nokia_srlinux</c>, the pinned image, SSH published, and NO command (it would replace SR Linux's own launch command). Its <c>deploy</c> blocks until the CLI is ready (about 40 s here).</summary>
	/// <param name="builder">The topology builder.</param>
	/// <param name="name">The node name.</param>
	/// <returns>The builder, for chaining.</returns>
	public static ContainerLabTopologyBuilder AddSrlNode(this ContainerLabTopologyBuilder builder, string name)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return builder.AddNode(name, kind: SRL_KIND, image: SRL_IMAGE, ports: [SRL_SSH_PORT.ToString(CultureInfo.InvariantCulture)]);
	}

	/// <summary>The topology endpoint of an SR Linux data port: <c>e1-N</c> is the link-side name of the CLI interface <c>ethernet-1/N</c> (SR Linux enables only linked ports by default).</summary>
	/// <param name="node">The node name.</param>
	/// <param name="port">The port number, from 1.</param>
	/// <returns>The endpoint, for example <c>srl:e1-1</c>.</returns>
	public static string SrlEndpoint(string node, int port)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(node);
		ArgumentOutOfRangeException.ThrowIfLessThan(port, 1);

		return string.Create(CultureInfo.InvariantCulture, $"{node}:e1-{port}");
	}

	/// <summary>The CLI name of an SR Linux data port, the one NetTiller commands use.</summary>
	/// <param name="port">The port number, from 1.</param>
	/// <returns>The interface name, for example <c>ethernet-1/1</c>.</returns>
	public static string SrlInterface(int port)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(port, 1);

		return string.Create(CultureInfo.InvariantCulture, $"ethernet-1/{port}");
	}

	/// <summary>Maps a deployed SR Linux node to NetTiller connection options: <c>admin</c> with the default password, device type <see cref="SRL_DEVICE_TYPE"/>, any host key (generated per deployment), patient timeouts (a session takes 2 to 4 s).</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="node">The node name.</param>
	/// <returns>The options.</returns>
	public static NetTillerOptions SrlDeviceOptions(DeployedContainerLab lab, string node)
	{
		NetTillerOptions options = DeviceOptions(lab, node, SRL_SSH_PORT, SRL_USER, SRL_PASSWORD, secret: null, hostKeyFingerprint: null, deviceType: SRL_DEVICE_TYPE);
		return WithPatientTimeouts(options);
	}

	/// <summary>
	/// Adds a VyOS node: <c>kind: vyosnetworks_vyos</c>, the given image, SSH published, no command and no capabilities. VyOS needs an IPv6-enabled management network, so this also sets the topology's
	/// management network to <see cref="VyosMgmt"/> (replacing any management network set earlier on the builder).
	/// </summary>
	/// <param name="builder">The topology builder.</param>
	/// <param name="name">The node name.</param>
	/// <param name="image">The image to run; resolve it first with <see cref="ResolveVyosImageAsync"/>.</param>
	/// <returns>The builder, for chaining.</returns>
	public static ContainerLabTopologyBuilder AddVyosNode(this ContainerLabTopologyBuilder builder, string name, string image)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(image);

		return builder
			.WithMgmt(VyosMgmt)
			.AddNode(name, kind: VYOS_KIND, image: image, ports: [VYOS_SSH_PORT.ToString(CultureInfo.InvariantCulture)]);
	}

	/// <summary>Maps a deployed VyOS node to NetTiller connection options: the kind's <c>admin</c>/<c>admin</c>, device type <see cref="VYOS_DEVICE_TYPE"/>, any host key, patient timeouts (a VyOS session costs about 2 s on a quiet box, more when the machine is loaded).</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="node">The node name.</param>
	/// <returns>The options.</returns>
	public static NetTillerOptions VyosDeviceOptions(DeployedContainerLab lab, string node)
	{
		NetTillerOptions options = DeviceOptions(lab, node, VYOS_SSH_PORT, VYOS_USER, VYOS_PASSWORD, secret: null, hostKeyFingerprint: null, deviceType: VYOS_DEVICE_TYPE);
		return WithPatientTimeouts(options);
	}

	/// <summary>
	/// Finds the VyOS image for a lab and SKIPS the test when it cannot be had: the reference is <see cref="VYOS_IMAGE_VARIABLE"/> when set, else <see cref="DEFAULT_VYOS_IMAGE"/>; an image present locally is
	/// used; otherwise it is pulled. A pull the registry denies or does not know (401, 403, 404, "denied") is a SKIP with the reason; a malformed reference and any other pull error FAIL the test. An image
	/// that is present or pulled but does not boot is found out by the deploy and the SSH wait, and fails there.
	/// </summary>
	/// <param name="cancellationToken">A token that abandons the resolution.</param>
	/// <returns>The image reference to put in the VyOS node.</returns>
	public static async Task<string> ResolveVyosImageAsync(CancellationToken cancellationToken = default)
	{
		ClabImageResolution resolution = await ResolveVyosImageAsync(Environment.GetEnvironmentVariable, ClabImages.DockerStore, cancellationToken).ConfigureAwait(false);
		Assert.SkipUnless(resolution.IsAvailable, resolution.UnavailableReason ?? "The VyOS image is not available.");
		return resolution.Reference;
	}

	/// <summary>The resolution behind <see cref="ResolveVyosImageAsync(CancellationToken)"/>, on an environment reader and an image store, so it is testable without Docker.</summary>
	/// <param name="getEnvironmentVariable">Reads an environment variable.</param>
	/// <param name="store">The image store.</param>
	/// <param name="cancellationToken">A token that abandons the resolution.</param>
	/// <returns>The resolution.</returns>
	/// <exception cref="ArgumentException">The override in <see cref="VYOS_IMAGE_VARIABLE"/> is not a valid image reference.</exception>
	/// <exception cref="ClabImagePullException">The pull failed for a reason other than a denied or unknown image.</exception>
	internal static Task<ClabImageResolution> ResolveVyosImageAsync(Func<string, string?> getEnvironmentVariable, IClabImageStore store, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(getEnvironmentVariable);

		string? configured = getEnvironmentVariable(VYOS_IMAGE_VARIABLE);
		string reference = string.IsNullOrEmpty(configured) ? DEFAULT_VYOS_IMAGE : configured;
		return ClabImages.ResolveAsync(reference, store, cancellationToken);
	}

	/// <summary>
	/// Adds a MikroTik RouterOS node: the <c>linux</c> kind with the image's own entrypoint, no command, no capability and SSH published. The router is a virtual machine that QEMU runs inside the container with a single
	/// network card (<c>ether1</c>, which carries the SSH session), so a data link added to the node never reaches the guest: a RouterOS lab has no peer and no link. Prepare the fresh router with
	/// <c>RouterOsFirstLogin</c> after the SSH banner is seen.
	/// </summary>
	/// <param name="builder">The topology builder.</param>
	/// <param name="name">The node name.</param>
	/// <param name="image">The image to run; resolve it first with <see cref="ResolveMikroTikImageAsync(CancellationToken)"/>.</param>
	/// <returns>The builder, for chaining.</returns>
	public static ContainerLabTopologyBuilder AddMikroTikNode(this ContainerLabTopologyBuilder builder, string name, string image)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(image);

		return builder.AddNode(name, kind: LINUX_KIND, image: image, ports: [MIKROTIK_SSH_PORT.ToString(CultureInfo.InvariantCulture)]);
	}

	/// <summary>
	/// Maps a deployed RouterOS node to NetTiller connection options: user <see cref="MIKROTIK_USER"/> with the password that <c>RouterOsFirstLogin</c> set, device type <see cref="MIKROTIK_DEVICE_TYPE"/>, any host key, and
	/// timeouts for a guest that takes 1.6 to 3.3 s to open a session and that throttles logins (the wait for a session slot outlasts a retried login).
	/// </summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="node">The node name.</param>
	/// <param name="password">The password the preparation set.</param>
	/// <returns>The options.</returns>
	public static NetTillerOptions MikroTikDeviceOptions(DeployedContainerLab lab, string node, string password)
	{
		NetTillerOptions options = DeviceOptions(lab, node, MIKROTIK_SSH_PORT, MIKROTIK_USER, password, secret: null, hostKeyFingerprint: null, deviceType: MIKROTIK_DEVICE_TYPE);
		options.ConnectionTimeout = TimeSpan.FromSeconds(60);
		options.ReadTimeout = TimeSpan.FromSeconds(60);
		options.SessionAcquireTimeout = TimeSpan.FromSeconds(180);
		options.SessionCloseTimeout = TimeSpan.FromSeconds(20);
		return options;
	}

	/// <summary>
	/// Finds the RouterOS image for a lab and SKIPS the test when it cannot be had: the reference is <see cref="MIKROTIK_IMAGE_VARIABLE"/> when set, else <see cref="DEFAULT_MIKROTIK_IMAGE"/>; an image present locally is
	/// used; otherwise it is pulled. A pull the registry denies or does not know (401, 403, 404, "denied") is a SKIP with the reason; a malformed reference and any other pull error FAIL the test. An image that is
	/// present or pulled but does not boot is found out by the SSH wait and the preparation, and fails there.
	/// </summary>
	/// <param name="cancellationToken">A token that abandons the resolution.</param>
	/// <returns>The image reference to put in the RouterOS node.</returns>
	public static async Task<string> ResolveMikroTikImageAsync(CancellationToken cancellationToken = default)
	{
		ClabImageResolution resolution = await ResolveMikroTikImageAsync(Environment.GetEnvironmentVariable, ClabImages.DockerStore, cancellationToken).ConfigureAwait(false);
		Assert.SkipUnless(resolution.IsAvailable, resolution.UnavailableReason ?? "The RouterOS image is not available.");
		return resolution.Reference;
	}

	/// <summary>The resolution behind <see cref="ResolveMikroTikImageAsync(CancellationToken)"/>, on an environment reader and an image store, so it is testable without Docker.</summary>
	/// <param name="getEnvironmentVariable">Reads an environment variable.</param>
	/// <param name="store">The image store.</param>
	/// <param name="cancellationToken">A token that abandons the resolution.</param>
	/// <returns>The resolution.</returns>
	/// <exception cref="ArgumentException">The override in <see cref="MIKROTIK_IMAGE_VARIABLE"/> is not a valid image reference.</exception>
	/// <exception cref="ClabImagePullException">The pull failed for a reason other than a denied or unknown image.</exception>
	internal static Task<ClabImageResolution> ResolveMikroTikImageAsync(Func<string, string?> getEnvironmentVariable, IClabImageStore store, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(getEnvironmentVariable);

		string? configured = getEnvironmentVariable(MIKROTIK_IMAGE_VARIABLE);
		string reference = string.IsNullOrEmpty(configured) ? DEFAULT_MIKROTIK_IMAGE : configured;
		return ClabImages.ResolveAsync(reference, store, cancellationToken);
	}

	/// <summary>Gives the text that the <c>version</c> line of <c>/system resource print</c> must contain for an image: the exact version of the default image, and the major version the driver is written for for any other.</summary>
	/// <param name="reference">The image reference the lab ran.</param>
	/// <returns>The version text.</returns>
	public static string ExpectedMikroTikVersion(string reference)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(reference);

		return string.Equals(reference, DEFAULT_MIKROTIK_IMAGE, StringComparison.Ordinal) ? DEFAULT_MIKROTIK_VERSION : "7.";
	}

	private static NetTillerOptions WithPatientTimeouts(NetTillerOptions options)
	{
		options.ConnectionTimeout = TimeSpan.FromSeconds(30);
		options.ReadTimeout = TimeSpan.FromSeconds(30);
		options.SessionAcquireTimeout = TimeSpan.FromSeconds(60);
		options.SessionCloseTimeout = TimeSpan.FromSeconds(10);
		return options;
	}

	private static void EnsureShellSafe(string password)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(password);
		if (!_shellSafe.IsMatch(password))
		{
			throw new ArgumentException("The password goes into a shell command line (echo user:password | chpasswd) and may only contain letters and digits.", nameof(password));
		}
	}
}
