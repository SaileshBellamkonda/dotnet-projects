// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

/// <summary>
/// The building blocks of a containerlab lab for NetTiller tests: node factories (an OpenSSH Linux host, an Alpine peer, and the FRR, SR Linux and VyOS routers), the readiness waits, link and interface
/// helpers, and the mapping from a deployed node to NetTiller connection options and a device target.
/// </summary>
/// <remarks>
/// <para>
/// A lab test class declares its topology in a <see cref="ClabLabFixture"/> subclass, built from these factories:
/// </para>
/// <code>
/// public sealed class MyLab : ClabLabFixture
/// {
///     public string Password { get; } = ClabLabs.NewPassword();
///
///     protected override ContainerLabTopology BuildTopology() =&gt; ContainerLabTopologyBuilder.Create("clab-nt-my")
///         .AddOpenSshNode("n1", Password)          // published on 2222, NET_ADMIN
///         .AddAlpineNode("n2")                     // peer, NET_ADMIN
///         .AddLink("n1:eth1", "n2:eth1")           // one data link per test: tests own disjoint interfaces
///         .Build();
///
///     protected override Task PrepareAsync(DeployedContainerLab lab, CancellationToken cancellationToken) =&gt;
///         ClabLabs.WaitForSshAsync(lab, "n1", cancellationToken: cancellationToken);
/// }
/// </code>
/// <para>
/// Published ports are assigned by Docker (Rancher Desktop forwards only random host ports to WSL), so an endpoint is only ever resolved with <c>DeployedContainerLab.GetNodeEndpoint</c> after the deploy,
/// never chosen. Every endpoint of a lab shares the helper's host name, so host key pins (see <see cref="DeviceOptions(DeployedContainerLab, string, string, string?)"/>) are keyed <c>host:port</c>.
/// </para>
/// <para>
/// Verified against real containers on this repository's reference box: the <c>linux</c> kind is privileged by default (so omitting <c>NET_ADMIN</c> is NOT a way to make <c>ip link set</c> fail; a
/// node with <c>SUDO_ACCESS=false</c> is, because <c>sudo -s</c> then fails); <c>ExecAsync</c> keeps a quoted <c>sh -c "..."</c> argument whole; an exec costs about 0.2 s.
/// </para>
/// </remarks>
internal static partial class ClabLabs
{
	/// <summary>The container port of the OpenSSH server in the <c>linuxserver/openssh-server</c> image.</summary>
	public const int OPEN_SSH_PORT = 2222;

	/// <summary>The login user of an OpenSSH node.</summary>
	public const string OPEN_SSH_USER = "nt";

	/// <summary>The pinned OpenSSH server image of the OpenSSH nodes.</summary>
	public const string OPEN_SSH_IMAGE = "lscr.io/linuxserver/openssh-server:10.3_p1-r1-ls237";

	/// <summary>The pinned image of the Alpine peer nodes.</summary>
	public const string ALPINE_IMAGE = "alpine:3.20";

	/// <summary>The containerlab kind of the Linux-based nodes (OpenSSH, Alpine, FRR).</summary>
	public const string LINUX_KIND = "linux";

	/// <summary>The host key file of the OpenSSH server image, whose fingerprint <see cref="ReadFingerprintAsync"/> reads.</summary>
	public const string OPEN_SSH_HOST_KEY_FILE = "/config/ssh_host_keys/ssh_host_ed25519_key.pub";

	private const string NET_ADMIN = "NET_ADMIN";

	/// <summary>Creates a random password for a lab node: 24 upper-case hexadecimal characters, safe inside a shell command line and an environment variable.</summary>
	/// <returns>The password.</returns>
	public static string NewPassword() => Convert.ToHexString(RandomNumberGenerator.GetBytes(12));

	/// <summary>
	/// Adds an OpenSSH Linux host: the pinned <c>linuxserver/openssh-server</c> image with password login, <paramref name="user"/>, and (by default) <c>sudo</c>, published on container port
	/// <see cref="OPEN_SSH_PORT"/>.
	/// </summary>
	/// <param name="builder">The topology builder.</param>
	/// <param name="name">The node name.</param>
	/// <param name="password">The login password; also the <c>sudo</c> password (the image does not configure <c>NOPASSWD</c>), which is why <see cref="DeviceOptions(DeployedContainerLab, string, string, string?)"/> sets it as the enable secret.</param>
	/// <param name="published">Whether to publish the SSH port. A node behind a bastion is not published.</param>
	/// <param name="netAdmin">Whether to add the <c>NET_ADMIN</c> capability (the <c>linux</c> kind is privileged by default, so this is documentation more than effect).</param>
	/// <param name="sudo">Whether <c>SUDO_ACCESS</c> is on. Off, the Linux driver's <c>sudo -s</c> elevation fails: a deterministic way to make a configuration push fail.</param>
	/// <param name="user">The login user.</param>
	/// <returns>The builder, for chaining.</returns>
	public static ContainerLabTopologyBuilder AddOpenSshNode(this ContainerLabTopologyBuilder builder, string name, string password, bool published = true, bool netAdmin = true, bool sudo = true, string user = OPEN_SSH_USER)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(password);
		ArgumentException.ThrowIfNullOrWhiteSpace(user);

		Dictionary<string, string> env = new()
		{
			["PUID"] = "1000",
			["PGID"] = "1000",
			["TZ"] = "Etc/UTC",
			["PASSWORD_ACCESS"] = "true",
			["USER_NAME"] = user,
			["USER_PASSWORD"] = password,
			["SUDO_ACCESS"] = sudo ? "true" : "false",
		};

		return builder.AddNode(
			name,
			kind: LINUX_KIND,
			image: OPEN_SSH_IMAGE,
			ports: published ? [OPEN_SSH_PORT.ToString(CultureInfo.InvariantCulture)] : null,
			env: env,
			capAdd: netAdmin ? [NET_ADMIN] : null);
	}

	/// <summary>Adds an Alpine peer node: the pinned <see cref="ALPINE_IMAGE"/>, nothing published, used as the other end of a data link whose interface a test brings down or up.</summary>
	/// <param name="builder">The topology builder.</param>
	/// <param name="name">The node name.</param>
	/// <param name="netAdmin">Whether to add the <c>NET_ADMIN</c> capability.</param>
	/// <returns>The builder, for chaining.</returns>
	public static ContainerLabTopologyBuilder AddAlpineNode(this ContainerLabTopologyBuilder builder, string name, bool netAdmin = true)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return builder.AddNode(name, kind: LINUX_KIND, image: ALPINE_IMAGE, capAdd: netAdmin ? [NET_ADMIN] : null);
	}

	/// <summary>
	/// Maps a deployed node to NetTiller connection options for a node that logs in with a user and a password over its published SSH port: host and port from <c>GetNodeEndpoint</c> (the bridge in
	/// <c>NetTiller.ContainerLab</c>), the credentials, <c>Strict</c> host key verification when a fingerprint is supplied and <c>AcceptAny</c> when not (a lab node's host key is generated per
	/// deployment), and the generous timeouts a lab needs.
	/// </summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="node">The node name.</param>
	/// <param name="containerPort">The published container port of the node's SSH server.</param>
	/// <param name="user">The login user.</param>
	/// <param name="password">The login password.</param>
	/// <param name="secret">The enable/sudo secret; <see langword="null"/> for none.</param>
	/// <param name="hostKeyFingerprint">The node's SHA-256 host key fingerprint (see <see cref="ReadFingerprintAsync"/>), pinned under <c>host:port</c>; <see langword="null"/> to accept any key.</param>
	/// <param name="deviceType">The domain's default device type; <see langword="null"/> leaves it unset (autodetection, or the request's own type).</param>
	/// <returns>The options; mutable, so a test can adjust them before handing them to <see cref="NetTillerWorkerHost"/>.</returns>
	public static NetTillerOptions DeviceOptions(DeployedContainerLab lab, string node, int containerPort, string user, string password, string? secret = null, string? hostKeyFingerprint = null, string? deviceType = null)
	{
		ArgumentNullException.ThrowIfNull(lab);
		ArgumentException.ThrowIfNullOrWhiteSpace(node);

		NetTillerOptions options = lab.ToNetTillerOptions(node, containerPort);
		return ConfigureLabOptions(options, user, password, secret, hostKeyFingerprint, deviceType);
	}

	/// <summary>Maps a deployed OpenSSH Linux node (see <see cref="AddOpenSshNode"/>) to NetTiller connection options: user <see cref="OPEN_SSH_USER"/>, the password also as the sudo secret.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="node">The node name.</param>
	/// <param name="password">The login password given to <see cref="AddOpenSshNode"/>.</param>
	/// <param name="hostKeyFingerprint">The node's SHA-256 host key fingerprint, pinned under <c>host:port</c> with <c>Strict</c> verification; <see langword="null"/> to accept any key.</param>
	/// <returns>The options; the device type is left unset.</returns>
	public static NetTillerOptions DeviceOptions(DeployedContainerLab lab, string node, string password, string? hostKeyFingerprint = null) =>
		DeviceOptions(lab, node, OPEN_SSH_PORT, OPEN_SSH_USER, password, secret: password, hostKeyFingerprint);

	/// <summary>Builds the device target of a deployed node: its name, the published host and port and the device type, ready to put in an orchestration input.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="node">The node name (also the target's name).</param>
	/// <param name="deviceType">The NetTiller device type (<c>linux</c>, <c>nokia_srl</c>, <c>frr</c>, <c>vyos</c>); <see langword="null"/> to leave it for autodetection or the domain default.</param>
	/// <param name="containerPort">The published container port of the node's SSH server.</param>
	/// <param name="serviceKey">The credential domain's service key; <see langword="null"/> for the default domain.</param>
	/// <returns>The target.</returns>
	public static DeviceTargetV2 Target(DeployedContainerLab lab, string node, string? deviceType = "linux", int containerPort = OPEN_SSH_PORT, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(lab);
		ArgumentException.ThrowIfNullOrWhiteSpace(node);

		ContainerLabNodeEndpoint endpoint = lab.GetNodeEndpoint(node, containerPort);
		return new DeviceTargetV2(node, endpoint.Host, endpoint.Port, deviceType, serviceKey);
	}

	/// <summary>Applies the lab conventions to freshly resolved options (see <see cref="DeviceOptions(DeployedContainerLab, string, int, string, string, string?, string?, string?)"/>).</summary>
	/// <param name="options">The options with host and port set.</param>
	/// <param name="user">The login user.</param>
	/// <param name="password">The login password.</param>
	/// <param name="secret">The enable/sudo secret.</param>
	/// <param name="hostKeyFingerprint">The pinned fingerprint, or <see langword="null"/>.</param>
	/// <param name="deviceType">The domain's default device type.</param>
	/// <returns>The same options.</returns>
	internal static NetTillerOptions ConfigureLabOptions(NetTillerOptions options, string user, string password, string? secret, string? hostKeyFingerprint, string? deviceType)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentException.ThrowIfNullOrWhiteSpace(user);
		ArgumentException.ThrowIfNullOrWhiteSpace(password);

		options.Username = user;
		options.Password = password;
		options.PrivilegedModeSecret = secret;
		options.DeviceType = deviceType;

		if (hostKeyFingerprint is null)
		{
			// The node's host key is generated fresh per deployment and never pinned ahead of time; this tier is a laboratory, not production traffic.
			LabSshSettings.For(options).HostKeyVerification = SshHostKeyVerificationMode.AcceptAny;
		}
		else
		{
			// Every endpoint of a lab shares the helper's host name, so a pin is always keyed host:port.
			LabSshSettings.For(options).HostKeyVerification = SshHostKeyVerificationMode.Strict;
			LabSshSettings.For(options).HostKeyFingerprints[$"{options.Host}:{options.Port}"] = hostKeyFingerprint;
		}

		options.ConnectionTimeout = TimeSpan.FromSeconds(15);
		options.ReadTimeout = TimeSpan.FromSeconds(15);
		options.SessionAcquireTimeout = TimeSpan.FromSeconds(15);
		options.SessionCloseTimeout = TimeSpan.FromSeconds(5);
		return options;
	}
}
