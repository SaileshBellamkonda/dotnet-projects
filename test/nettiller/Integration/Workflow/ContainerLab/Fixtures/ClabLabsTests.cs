// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

namespace GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

/// <summary>
/// Hermetic tests of the parts of <see cref="ClabLabs"/> that need no Docker: the node factories (pure data), the option mapping, the gateway and fingerprint parsing, the interface-state patterns, the output poll and the
/// SSH readiness wait (against a loopback listener).
/// </summary>
[Collection(ContainerLabCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ClabLabsTests
{
	private const string FINGERPRINT = "SHA256:Zi3RZEu0n0RJeJKFAbJt3ZiWv0w7Fst9rkn1SAVYPR8";

	/// <summary>Verifies that generated passwords are 24 upper-case hexadecimal characters (safe in a shell command line and an environment variable) and differ from call to call.</summary>
	[Fact]
	public void NewPassword_IsShellSafeHexAndUnique()
	{
		// Arrange / Act
		string first = ClabLabs.NewPassword();
		string second = ClabLabs.NewPassword();

		// Assert
		Assert.Matches("^[0-9A-F]{24}$", first);
		Assert.NotEqual(first, second);
	}

	/// <summary>Verifies the OpenSSH node: the pinned image, the login environment (user, password, sudo, password access), NET_ADMIN, and the published SSH port.</summary>
	[Fact]
	public void AddOpenSshNode_DescribesThePinnedImageWithLoginEnvironmentAndPublishedPort()
	{
		// Arrange / Act
		ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("t").AddOpenSshNode("n1", "pw123").Build();
		ContainerLabNode node = topology.Nodes["n1"];

		// Assert
		Assert.Equal("linux", node.Kind);
		Assert.Equal(ClabLabs.OPEN_SSH_IMAGE, node.Image);
		Assert.Equal(["2222"], node.Ports);
		Assert.Equal(["NET_ADMIN"], node.CapAdd);
		Assert.Equal("nt", node.Env["USER_NAME"]);
		Assert.Equal("pw123", node.Env["USER_PASSWORD"]);
		Assert.Equal("true", node.Env["SUDO_ACCESS"]);
		Assert.Equal("true", node.Env["PASSWORD_ACCESS"]);
		Assert.Null(node.Cmd);
	}

	/// <summary>Verifies the OpenSSH node options: an unpublished node publishes nothing, sudo can be turned off (the deterministic way to make elevation fail), and the capability can be left out.</summary>
	[Fact]
	public void AddOpenSshNode_WithOptions_AppliesThem()
	{
		// Arrange / Act
		ContainerLabNode node = ContainerLabTopologyBuilder.Create("t").AddOpenSshNode("dev", "pw", published: false, netAdmin: false, sudo: false, user: "ops").Build().Nodes["dev"];

		// Assert
		Assert.Empty(node.Ports);
		Assert.Empty(node.CapAdd);
		Assert.Equal("false", node.Env["SUDO_ACCESS"]);
		Assert.Equal("ops", node.Env["USER_NAME"]);
	}

	/// <summary>Verifies that the Alpine peer is pinned to a tag (not <c>latest</c>) and gets NET_ADMIN.</summary>
	[Fact]
	public void AddAlpineNode_IsPinnedAndHasNetAdmin()
	{
		// Arrange / Act
		ContainerLabNode node = ContainerLabTopologyBuilder.Create("t").AddAlpineNode("n2").Build().Nodes["n2"];

		// Assert
		Assert.Equal("alpine:3.20", node.Image);
		Assert.Equal("linux", node.Kind);
		Assert.Equal(["NET_ADMIN"], node.CapAdd);
		Assert.Empty(node.Ports);
		Assert.DoesNotContain(":latest", node.Image, StringComparison.Ordinal);
	}

	/// <summary>Verifies the FRR node: the containerlab FRR image, SSH published on 22, and the three capabilities.</summary>
	[Fact]
	public void AddFrrNode_DescribesTheContainerlabImageWithItsCapabilities()
	{
		// Arrange / Act
		ContainerLabNode node = ContainerLabTopologyBuilder.Create("t").AddFrrNode("frr").Build().Nodes["frr"];

		// Assert
		Assert.Equal("linux", node.Kind);
		Assert.Equal("quay.io/frrouting/frr:containerlab-10.7.1", node.Image);
		Assert.Equal(["22"], node.Ports);
		Assert.Equal(["NET_ADMIN", "SYS_ADMIN", "NET_RAW"], node.CapAdd);
		Assert.Null(node.Cmd);
	}

	/// <summary>Verifies the SR Linux node: its kind, the pinned image, SSH published on 22, and NO command (it would replace SR Linux's own launch command).</summary>
	[Fact]
	public void AddSrlNode_HasNoCommandAndPublishesSsh()
	{
		// Arrange / Act
		ContainerLabNode node = ContainerLabTopologyBuilder.Create("t").AddSrlNode("srl").Build().Nodes["srl"];

		// Assert
		Assert.Equal("nokia_srlinux", node.Kind);
		Assert.Equal("ghcr.io/nokia/srlinux:26.7.2", node.Image);
		Assert.Equal(["22"], node.Ports);
		Assert.Null(node.Cmd);
		Assert.Empty(node.CapAdd);
	}

	/// <summary>Verifies the VyOS node: its kind, the given image, no command, and the IPv6 management network the topology needs.</summary>
	[Fact]
	public void AddVyosNode_SetsTheKindTheImageAndTheIpv6Management()
	{
		// Arrange / Act
		ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("t").AddVyosNode("vyos", "example.com/vyos:1").Build();
		ContainerLabNode node = topology.Nodes["vyos"];

		// Assert
		Assert.Equal("vyosnetworks_vyos", node.Kind);
		Assert.Equal("example.com/vyos:1", node.Image);
		Assert.Equal(["22"], node.Ports);
		Assert.Null(node.Cmd);
		Assert.Equal("auto", topology.Mgmt!.Ipv6Subnet);
	}

	/// <summary>Verifies the RouterOS node: the <c>linux</c> kind with the image's own entrypoint, the given image, SSH published, no command, no capability and no link (the guest never sees a containerlab data link).</summary>
	[Fact]
	public void AddMikroTikNode_IsALinuxKindNodeWithSshPublishedAndNoLink()
	{
		// Arrange / Act
		ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("t").AddMikroTikNode("ros", "example.com/routeros:7.99").Build();
		ContainerLabNode node = topology.Nodes["ros"];

		// Assert
		Assert.Equal("linux", node.Kind);
		Assert.Equal("example.com/routeros:7.99", node.Image);
		Assert.Equal(["22"], node.Ports);
		Assert.Null(node.Cmd);
		Assert.Empty(node.CapAdd);
		Assert.Empty(topology.Links);
		Assert.Null(topology.Mgmt);
	}

	/// <summary>Verifies that the version a RouterOS test asks for is the exact version of the default image and only the major version for any other image.</summary>
	/// <param name="reference">The image reference that ran.</param>
	/// <param name="expected">The text the version line must contain.</param>
	[Theory]
	[InlineData(ClabLabs.DEFAULT_MIKROTIK_IMAGE, ClabLabs.DEFAULT_MIKROTIK_VERSION)]
	[InlineData("example.com/routeros:7.99", "7.")]
	public void ExpectedMikroTikVersion_IsExactOnlyForTheDefaultImage(string reference, string expected)
	{
		// Act
		string version = ClabLabs.ExpectedMikroTikVersion(reference);

		// Assert
		Assert.Equal(expected, version);
	}

	/// <summary>Verifies the SR Linux naming helpers: link endpoints use <c>e1-N</c>, the CLI uses <c>ethernet-1/N</c>.</summary>
	[Fact]
	public void SrlNames_MapAPortToTheLinkAndTheCliSpelling()
	{
		// Arrange / Act / Assert
		Assert.Equal("srl:e1-2", ClabLabs.SrlEndpoint("srl", 2));
		Assert.Equal("ethernet-1/2", ClabLabs.SrlInterface(2));
		Assert.Throws<ArgumentOutOfRangeException>(() => ClabLabs.SrlInterface(0));
		Assert.ThrowsAny<ArgumentException>(() => ClabLabs.SrlEndpoint(" ", 1));
	}

	/// <summary>Verifies how the lab conventions are applied to options: credentials, the sudo secret, the device type, and a Strict pin keyed <c>host:port</c> when a fingerprint is given.</summary>
	[Fact]
	public void ConfigureLabOptions_WithAFingerprint_PinsHostAndPortStrictly()
	{
		// Arrange
		NetTillerOptions options = new() { Host = "127.0.0.1", Port = 32768 };

		// Act
		_ = ClabLabs.ConfigureLabOptions(options, "nt", "pw", "pw", FINGERPRINT, "linux");

		// Assert
		Assert.Equal("nt", options.Username);
		Assert.Equal("pw", options.Password);
		Assert.Equal("pw", options.PrivilegedModeSecret);
		Assert.Equal("linux", options.DeviceType);
		Assert.Equal(SshHostKeyVerificationMode.Strict, LabSshSettings.For(options).HostKeyVerification);
		Assert.Equal(FINGERPRINT, LabSshSettings.For(options).HostKeyFingerprints["127.0.0.1:32768"]);
		Assert.Single(LabSshSettings.For(options).HostKeyFingerprints);
	}

	/// <summary>Verifies that without a fingerprint any host key is accepted (a lab node's key is generated per deployment) and no pin is written.</summary>
	[Fact]
	public void ConfigureLabOptions_WithoutAFingerprint_AcceptsAnyKey()
	{
		// Arrange
		NetTillerOptions options = new() { Host = "127.0.0.1", Port = 32768 };

		// Act
		_ = ClabLabs.ConfigureLabOptions(options, "admin", "pw", secret: null, hostKeyFingerprint: null, deviceType: null);

		// Assert
		Assert.Equal(SshHostKeyVerificationMode.AcceptAny, LabSshSettings.For(options).HostKeyVerification);
		Assert.Empty(LabSshSettings.For(options).HostKeyFingerprints);
		Assert.Null(options.PrivilegedModeSecret);
		Assert.Null(options.DeviceType);
	}

	/// <summary>Verifies the gateway derivation from the management address: the first address of the subnet, for several prefix lengths, from <c>ip addr</c> output or a bare address.</summary>
	/// <param name="text">The text holding the address.</param>
	/// <param name="expected">The expected gateway.</param>
	[Theory]
	[InlineData("2: eth0    inet 172.18.0.5/16 brd 172.18.255.255 scope global eth0\\       valid_lft forever preferred_lft forever", "172.18.0.1")]
	[InlineData("inet 172.20.20.2/24", "172.20.20.1")]
	[InlineData("172.20.20.130/25", "172.20.20.129")]
	[InlineData("inet 10.1.2.77/8", "10.0.0.1")]
	[InlineData("inet 192.168.5.9/30", "192.168.5.9")]
	public void DeriveGateway_GivesTheFirstAddressOfTheSubnet(string text, string expected)
	{
		// Arrange / Act
		string? gateway = ClabLabs.DeriveGateway(text);

		// Assert
		Assert.Equal(expected, gateway);
	}

	/// <summary>Verifies that no gateway is derived from text without a usable IPv4 address and prefix.</summary>
	/// <param name="text">The text.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("Device \"eth0\" does not exist.")]
	[InlineData("inet6 fd00::2/64")]
	[InlineData("inet 10.0.0.1/32")]
	[InlineData("inet 10.0.0.1/31")]
	[InlineData("inet 10.0.0.1/4")]
	public void DeriveGateway_WithoutAUsableAddress_ReturnsNull(string? text)
	{
		// Arrange / Act / Assert
		Assert.Null(ClabLabs.DeriveGateway(text));
	}

	/// <summary>Verifies the fingerprint is read from <c>ssh-keygen -lf</c> output and that other text gives none.</summary>
	[Fact]
	public void ParseFingerprint_FindsTheSha256Fingerprint()
	{
		// Arrange / Act / Assert
		Assert.Equal(FINGERPRINT, ClabLabs.ParseFingerprint($"256 {FINGERPRINT} root@n1 (ED25519)\n"));
		Assert.Null(ClabLabs.ParseFingerprint("ssh-keygen: no such file"));
		Assert.Null(ClabLabs.ParseFingerprint("256 SHA256:tooshort root@n1 (ED25519)"));
		Assert.Null(ClabLabs.ParseFingerprint(null));
	}

	/// <summary>Verifies the interface-state patterns against the flag lists real <c>ip link show</c> output has for each state.</summary>
	/// <param name="flags">The flag list.</param>
	/// <param name="adminUp">Whether the interface is administratively up.</param>
	/// <param name="lowerUp">Whether it has carrier.</param>
	[Theory]
	[InlineData("<BROADCAST,MULTICAST,UP,LOWER_UP>", true, true)]
	[InlineData("<NO-CARRIER,BROADCAST,MULTICAST,UP>", true, false)]
	[InlineData("<BROADCAST,MULTICAST>", false, false)]
	[InlineData("<LOOPBACK,UP,LOWER_UP>", true, true)]
	public void InterfacePatterns_ClassifyTheFlagList(string flags, bool adminUp, bool lowerUp)
	{
		// Arrange
		string output = $"5: eth1@if6: {flags} mtu 1500 qdisc noqueue state UP mode DEFAULT group default";

		// Act / Assert
		Assert.Equal(adminUp, Regex.IsMatch(output, ClabLabs.INTERFACE_ADMIN_UP));
		Assert.Equal(!adminUp, Regex.IsMatch(output, ClabLabs.INTERFACE_ADMIN_DOWN));
		Assert.Equal(lowerUp, Regex.IsMatch(output, ClabLabs.INTERFACE_LOWER_UP));
		Assert.Equal(adminUp && !lowerUp, Regex.IsMatch(output, ClabLabs.INTERFACE_NO_CARRIER));
	}

	/// <summary>Verifies that an interface name that would break an exec command line (the name is placed in it unquoted) is refused before anything runs, and that real interface names pass.</summary>
	/// <param name="name">The interface name.</param>
	/// <param name="valid">Whether it is acceptable.</param>
	[Theory]
	[InlineData("eth1", true)]
	[InlineData("ethernet-1/1", false)]
	[InlineData("eth1.100", true)]
	[InlineData("veth0@if5", true)]
	[InlineData("eth1; reboot", false)]
	[InlineData("eth1 up", false)]
	[InlineData("$(id)", false)]
	[InlineData("", false)]
	public void EnsureInterfaceName_AcceptsPlainNamesOnly(string name, bool valid)
	{
		// Arrange / Act
		Exception? error = Record.Exception(() => ClabLabs.EnsureInterfaceName(name));

		// Assert
		Assert.Equal(valid, error is null);
	}

	/// <summary>Verifies that the poll returns as soon as the output matches, and that it then does not read again.</summary>
	[Fact]
	public async Task PollOutputAsync_ReturnsTheFirstMatchingOutput()
	{
		// Arrange
		int reads = 0;

		// Act
		string output = await ClabLabs.PollOutputAsync(
			_ => Task.FromResult(++reads < 3 ? "state DOWN" : "state UP"),
			"state UP",
			TimeSpan.FromSeconds(10),
			TimeSpan.FromMilliseconds(10),
			"the fake",
			TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("state UP", output);
		Assert.Equal(3, reads);
	}

	/// <summary>Verifies that a poll that never matches fails the test at the timeout with the pattern and the last output in the message.</summary>
	[Fact]
	public async Task PollOutputAsync_WhenNeverMatching_FailsWithTheLastOutput()
	{
		// Arrange / Act
		Exception? failure = await Record.ExceptionAsync(() => ClabLabs.PollOutputAsync(
			_ => Task.FromResult("state DOWN"),
			"state UP",
			TimeSpan.FromMilliseconds(300),
			TimeSpan.FromMilliseconds(10),
			"`ip link show eth1` inside n1",
			TestContext.Current.CancellationToken));

		// Assert
		Assert.NotNull(failure);
		Assert.Contains("`ip link show eth1` inside n1", failure.Message, StringComparison.Ordinal);
		Assert.Contains("state UP", failure.Message, StringComparison.Ordinal);
		Assert.Contains("Last output:\nstate DOWN", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>Verifies that a poll the caller cancels ends as a cancellation, not as the timeout failure.</summary>
	[Fact]
	public async Task PollOutputAsync_WhenTheCallerCancels_Cancels()
	{
		// Arrange
		using CancellationTokenSource cancel = new();
		await cancel.CancelAsync();

		// Act / Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ClabLabs.PollOutputAsync(_ => Task.FromResult("x"), "y", TimeSpan.FromSeconds(30), TimeSpan.FromMilliseconds(10), "never", cancel.Token));
	}

	/// <summary>Verifies the SSH readiness wait against a loopback listener that sends an SSH identification line: it succeeds.</summary>
	[Fact]
	public async Task WaitForEndpointAsync_WhenTheEndpointSendsASshBanner_Succeeds()
	{
		// Arrange
		await using LoopbackServer server = LoopbackServer.Start("SSH-2.0-OpenSSH_test\r\n", TestContext.Current.CancellationToken);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => ClabLabs.WaitForEndpointAsync(
			server.Endpoint, "n1", (_, _) => Task.FromResult("unused"), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that a published port that accepts TCP but never sends a banner is a FAILURE (never a skip) whose message names the endpoint and carries what the node reports about itself.
	/// </summary>
	[Fact]
	public async Task WaitForEndpointAsync_WhenTheEndpointStaysSilent_FailsWithDiagnostics()
	{
		// Arrange
		await using LoopbackServer server = LoopbackServer.Start(banner: null, TestContext.Current.CancellationToken);
		List<string> commands = [];

		// Act
		Exception? failure = await Record.ExceptionAsync(() => ClabLabs.WaitForEndpointAsync(
			server.Endpoint,
			"n1",
			(command, _) =>
			{
				commands.Add(command);
				return Task.FromResult("LISTEN 0 128 *:22");
			},
			TimeSpan.FromSeconds(10),
			TimeSpan.FromMilliseconds(600),
			TestContext.Current.CancellationToken));

		// Assert
		Assert.NotNull(failure);
		Assert.IsNotType<Xunit.Sdk.SkipException>(failure);
		Assert.Contains($"127.0.0.1:{server.Endpoint.Port}", failure.Message, StringComparison.Ordinal);
		Assert.Contains("never sent an SSH banner", failure.Message, StringComparison.Ordinal);
		Assert.Contains("LISTEN 0 128 *:22", failure.Message, StringComparison.Ordinal);
		Assert.Single(commands);
	}

	/// <summary>
	/// Verifies that a published port that never accepts a connection is a FAILURE too, with a message that names the endpoint and still reports the diagnostics when the diagnostic command itself fails.
	/// </summary>
	[Fact]
	public async Task WaitForEndpointAsync_WhenNothingListens_FailsAndSurvivesAFailingDiagnostic()
	{
		// Arrange: a port that was free a moment ago and has no listener now.
		int closedPort;
		await using (LoopbackServer probe = LoopbackServer.Start(banner: null, TestContext.Current.CancellationToken))
		{
			closedPort = probe.Endpoint.Port;
		}

		ContainerLabNodeEndpoint endpoint = new() { Host = "127.0.0.1", Port = closedPort };

		// Act
		Exception? failure = await Record.ExceptionAsync(() => ClabLabs.WaitForEndpointAsync(
			endpoint,
			"frr",
			(_, _) => throw new InvalidOperationException("exec is down"),
			TimeSpan.FromMilliseconds(600),
			TimeSpan.FromSeconds(1),
			TestContext.Current.CancellationToken));

		// Assert
		Assert.NotNull(failure);
		Assert.Contains($"127.0.0.1:{closedPort}", failure.Message, StringComparison.Ordinal);
		Assert.Contains("never accepted a raw TCP connection", failure.Message, StringComparison.Ordinal);
		Assert.Contains("TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1", failure.Message, StringComparison.Ordinal);
		Assert.Contains("the diagnostic command failed: InvalidOperationException: exec is down", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>A loopback TCP server on a free port that accepts connections and optionally sends a banner line to each; disposing it stops it and closes everything.</summary>
	private sealed class LoopbackServer : IAsyncDisposable
	{
		private readonly TcpListener _listener;

		private readonly CancellationTokenSource _stop;

		private readonly List<TcpClient> _clients = [];

		private Task _serving = Task.CompletedTask;

		private LoopbackServer(TcpListener listener, CancellationTokenSource stop)
		{
			_listener = listener;
			_stop = stop;
			Endpoint = new ContainerLabNodeEndpoint { Host = "127.0.0.1", Port = ((IPEndPoint)listener.LocalEndpoint).Port };
		}

		public ContainerLabNodeEndpoint Endpoint { get; }

		public static LoopbackServer Start(string? banner, CancellationToken cancellationToken)
		{
			TcpListener listener = new(IPAddress.Loopback, 0);
			listener.Start();
			LoopbackServer server = new(listener, CancellationTokenSource.CreateLinkedTokenSource(cancellationToken));
			server._serving = server.ServeAsync(banner);
			return server;
		}

		public async ValueTask DisposeAsync()
		{
			await _stop.CancelAsync();
			await _serving;
			_listener.Dispose();
			_stop.Dispose();
		}

		private async Task ServeAsync(string? banner)
		{
			try
			{
				while (!_stop.IsCancellationRequested)
				{
					TcpClient client = await _listener.AcceptTcpClientAsync(_stop.Token);
					_clients.Add(client);
					if (banner is not null)
					{
						await client.GetStream().WriteAsync(Encoding.ASCII.GetBytes(banner), _stop.Token);
					}
				}
			}
			catch (OperationCanceledException)
			{
				// The test is over.
			}
			finally
			{
				foreach (TcpClient client in _clients)
				{
					client.Dispose();
				}
			}
		}
	}
}
