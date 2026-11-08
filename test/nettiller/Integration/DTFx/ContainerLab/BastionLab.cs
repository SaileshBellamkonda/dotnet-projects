// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// The shape of the labs that put a real data link between a jump host and the device behind it: <c>bastion</c> (OpenSSH, published, <c>NET_ADMIN</c>) and <c>dev</c> (OpenSSH, <b>not</b> published), joined by one veth
/// link per test (<c>bastion:ethK</c> — <c>dev:ethK</c>), each link on its own <c>192.0.2.x/30</c> subnet. The only way to reach <c>dev</c> is through the bastion, over the data link, so a command that runs on
/// <c>dev</c> has really crossed it.
/// </summary>
/// <remarks>
/// <para>
/// The lab prepares itself before the first test: it waits for the bastion's published SSH port, gives both ends of every link an address (<c>ip addr add</c> with <c>exec</c>, the lab has no other way to), enables
/// <c>AllowTcpForwarding</c> in the bastion's <c>sshd</c> (the image disables it; the script is the one of the NetTiller Docker tier's <c>BastionFixture</c>, run with <c>sh -c</c>), reads both host key fingerprints (so the
/// tests can pin both hops with <see cref="HostKeyVerificationMode.Strict"/>) and polls a real pinned connection through the bastion until the restarted <c>sshd</c> forwards.
/// </para>
/// <para>
/// A link is identified by its index (0-based): <see cref="Interface(int)"/> is <c>eth1</c> for link 0, the bastion's address on it <c>192.0.2.1</c>, the device's <c>192.0.2.2</c>; link 1 is <c>eth2</c>, <c>192.0.2.5</c> and
/// <c>192.0.2.6</c>; and so on. Each test owns one link, so no test sees another's link state.
/// </para>
/// <para>
/// The two nodes have different passwords, so each hop authenticates with its own credential (the bastion's is the jump host's, the device's is the domain's login and sudo password).
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
public abstract class BastionLab : ClabLabFixture
{
	/// <summary>The name of the bastion node.</summary>
	internal const string BASTION = "bastion";

	/// <summary>The name of the device node behind the bastion; also its host name.</summary>
	internal const string DEVICE = "dev";

	private static readonly TimeSpan _forwardingTimeout = TimeSpan.FromSeconds(60);

	private readonly string _labName;

	private readonly int _linkCount;

	/// <summary>Initializes a new instance of the <see cref="BastionLab"/> class.</summary>
	/// <param name="labName">The lab name (containerlab appends a per-deployment suffix).</param>
	/// <param name="linkCount">How many data links the lab has (at most 63, one per test).</param>
	protected BastionLab(string labName, int linkCount)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(labName);
		ArgumentOutOfRangeException.ThrowIfLessThan(linkCount, 1);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(linkCount, 63);

		_labName = labName;
		_linkCount = linkCount;
	}

	/// <summary>Gets the login password of the bastion (the jump host's), generated per fixture.</summary>
	public string BastionPassword { get; } = ClabLabs.NewPassword();

	/// <summary>Gets the login (and sudo) password of the device, generated per fixture; different from <see cref="BastionPassword"/>.</summary>
	public string DevicePassword { get; } = ClabLabs.NewPassword();

	/// <summary>Gets the bastion's SHA-256 host key fingerprint; set when the lab is prepared.</summary>
	public string BastionFingerprint { get; private set; } = string.Empty;

	/// <summary>Gets the device's SHA-256 host key fingerprint; set when the lab is prepared.</summary>
	public string DeviceFingerprint { get; private set; } = string.Empty;

	/// <summary>Gets the name of the interface (on both nodes) of a link.</summary>
	/// <param name="link">The link index (0-based).</param>
	/// <returns>The interface name.</returns>
	public static string Interface(int link) => $"eth{link + 1}";

	/// <summary>Gets the bastion's address on a link.</summary>
	/// <param name="link">The link index (0-based).</param>
	/// <returns>The IPv4 address, the first usable one of the link's <c>/30</c>.</returns>
	public static string BastionAddress(int link) => string.Create(CultureInfo.InvariantCulture, $"192.0.2.{(link * 4) + 1}");

	/// <summary>Gets the device's address on a link: the target a test dials, through the bastion.</summary>
	/// <param name="link">The link index (0-based).</param>
	/// <returns>The IPv4 address, the second usable one of the link's <c>/30</c>.</returns>
	public static string DeviceAddress(int link) => string.Create(CultureInfo.InvariantCulture, $"192.0.2.{(link * 4) + 2}");

	/// <summary>Builds the device target of a link: the device's address on it, port 2222, the <c>linux</c> type. The orchestration's connection override carries it to the activities.</summary>
	/// <param name="link">The link index (0-based).</param>
	/// <returns>The target.</returns>
	public static DeviceTargetV2 Target(int link) => new(DEVICE, DeviceAddress(link), ClabLabs.OPEN_SSH_PORT, "linux");

	/// <summary>
	/// Builds the NetTiller options of a test: the device's login and sudo secret, the jump host (the bastion's published endpoint and login), and a <c>Strict</c> pin for BOTH hops (the bastion under its published
	/// endpoint, the device under its address on the link and port 2222).
	/// </summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="link">The link index (0-based) whose device address is the domain's host.</param>
	/// <param name="deviceFingerprint">The fingerprint to pin for the device; <see langword="null"/> for the device's real one (<see cref="DeviceFingerprint"/>).</param>
	/// <returns>The options; mutable, so a test can adjust them.</returns>
	public NetTillerOptions Options(DeployedContainerLab lab, int link, string? deviceFingerprint = null)
	{
		ArgumentNullException.ThrowIfNull(lab);

		ContainerLabNodeEndpoint bastion = lab.GetNodeEndpoint(BASTION, ClabLabs.OPEN_SSH_PORT);
		NetTillerOptions options = new() { Host = DeviceAddress(link), Port = ClabLabs.OPEN_SSH_PORT };
		_ = ClabLabs.ConfigureLabOptions(options, ClabLabs.OPEN_SSH_USER, DevicePassword, DevicePassword, deviceFingerprint ?? DeviceFingerprint, deviceType: null);
		LabSshSettings.For(options).HostKeyFingerprints[$"{bastion.Host}:{bastion.Port}"] = BastionFingerprint;
		LabSshSettings.For(options).JumpHost = new SshJumpHostOptions { Host = bastion.Host, Port = bastion.Port, Username = ClabLabs.OPEN_SSH_USER, Password = BastionPassword };
		return options;
	}

	/// <inheritdoc/>
	protected override ContainerLabTopology BuildTopology()
	{
		ContainerLabTopologyBuilder builder = ContainerLabTopologyBuilder.Create(_labName)
			.AddOpenSshNode(BASTION, BastionPassword)
			.AddOpenSshNode(DEVICE, DevicePassword, published: false);
		for (int link = 0; link < _linkCount; link++)
		{
			_ = builder.AddLink($"{BASTION}:{Interface(link)}", $"{DEVICE}:{Interface(link)}");
		}

		return builder.Build();
	}

	/// <inheritdoc/>
	protected override async Task PrepareAsync(DeployedContainerLab lab, CancellationToken cancellationToken)
	{
		_ = await ClabLabs.WaitForSshAsync(lab, BASTION, cancellationToken: cancellationToken).ConfigureAwait(false);

		for (int link = 0; link < _linkCount; link++)
		{
			await AddAddressAsync(lab, BASTION, BastionAddress(link), Interface(link), cancellationToken).ConfigureAwait(false);
			await AddAddressAsync(lab, DEVICE, DeviceAddress(link), Interface(link), cancellationToken).ConfigureAwait(false);
		}

		BastionFingerprint = await ClabLabs.ReadFingerprintAsync(lab, BASTION, cancellationToken: cancellationToken).ConfigureAwait(false);
		DeviceFingerprint = await ClabLabs.ReadFingerprintAsync(lab, DEVICE, cancellationToken: cancellationToken).ConfigureAwait(false);

		await EnableTcpForwardingAsync(lab, cancellationToken).ConfigureAwait(false);
		await WaitForForwardingAsync(lab, cancellationToken).ConfigureAwait(false);
	}

	private static async Task AddAddressAsync(DeployedContainerLab lab, string node, string address, string interfaceName, CancellationToken cancellationToken)
	{
		ContainerLabExecResult added = await lab.ExecAsync(node, $"ip addr add {address}/30 dev {interfaceName}", cancellationToken).ConfigureAwait(false);
		if (added.ExitCode != 0)
		{
			Assert.Fail($"`ip addr add {address}/30 dev {interfaceName}` inside {node} exited with {added.ExitCode}: {added.Stdout}{added.Stderr}");
		}

		await ClabLabs.SetLinkAsync(lab, node, interfaceName, up: true, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Switches TCP forwarding on in the bastion's <c>sshd</c> and makes it re-read its configuration. The script is the NetTiller Docker tier's <c>BastionFixture</c> one; it avoids <c>$(...)</c> and inner double
	/// quotes only because the exec command line is split by containerlab before <c>sh</c> sees it.
	/// </summary>
	private static async Task EnableTcpForwardingAsync(DeployedContainerLab lab, CancellationToken cancellationToken)
	{
		const string script = "sed -i 's/^AllowTcpForwarding no/AllowTcpForwarding yes/' /config/sshd/sshd_config && grep -q '^AllowTcpForwarding yes' /config/sshd/sshd_config && cat /config/sshd.pid | xargs kill -HUP";
		ContainerLabExecResult reload = await lab.ExecAsync(BASTION, $"sh -c \"{script}\"", cancellationToken).ConfigureAwait(false);
		if (reload.ExitCode != 0)
		{
			Assert.Fail($"Enabling TCP forwarding in the bastion exited with {reload.ExitCode}: {reload.Stdout}{reload.Stderr}");
		}
	}

	/// <summary>
	/// Polls a real, pinned connection through the bastion to the device until it is made: <c>sshd</c> re-executes itself on SIGHUP and refuses connections for a moment, and a connection right after the signal can
	/// still reach the old process, which has forwarding off. Only a connection that crosses the bastion and the data link proves both the new <c>sshd</c> and the addresses.
	/// </summary>
	private async Task WaitForForwardingAsync(DeployedContainerLab lab, CancellationToken cancellationToken)
	{
		NetTillerOptions options = Options(lab, link: 0);
		ServiceCollection services = [];
		_ = services.AddLogging();
		_ = services.AddNetTillerWithDefaultDrivers(core => NetTillerWorkerHost.CopyOptions(options, core)).UseSshProtocol(ssh => NetTillerWorkerHost.CopySshOptions(LabSshSettings.For(options), ssh));
		await using ServiceProvider provider = services.BuildServiceProvider();
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();

		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		limit.CancelAfter(_forwardingTimeout);
		DeviceProbeResult? last = null;
		try
		{
			while (true)
			{
				last = await client.TestConnectionAsync(new DeviceTarget(DeviceAddress(0), ClabLabs.OPEN_SSH_PORT, "linux"), limit.Token).ConfigureAwait(false);
				if (last.Connected)
				{
					return;
				}

				await Task.Delay(TimeSpan.FromMilliseconds(500), limit.Token).ConfigureAwait(false);
			}
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			Assert.Fail($"The device ({DeviceAddress(0)}:{ClabLabs.OPEN_SSH_PORT}) did not accept a pinned connection through the bastion within {_forwardingTimeout.TotalSeconds:F0} s of enabling TCP forwarding. Last probe: {last?.ErrorKind} {last?.Error}");
		}
	}
}
