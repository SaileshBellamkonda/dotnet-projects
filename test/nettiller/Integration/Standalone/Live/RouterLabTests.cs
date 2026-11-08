// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Xunit.Sdk;

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The guards of the router labs of the live tier, without Docker: the environment check and its skip-vs-fail rule, the deploy under the serializer and the cached failure, the
/// topologies (only Docker-assigned ports, nothing a bind could come from), and the helpers the rows read the node with.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RouterLabTests
{
	private const string WSL_KERNEL = "6.6.87.2-microsoft-standard-WSL2";

	private const string OTHER_KERNEL = "6.8.0-1017-azure";

	private static readonly DockerEngineStatus _engine = DockerEngineStatus.Available();

	private static readonly DockerEngineStatus _noEngine = DockerEngineStatus.Unreachable("No Docker engine is reachable at the default Docker endpoint (test).");

	/// <summary>Gets the topologies of the router labs, by name.</summary>
	public static TheoryData<string> Labs => ["vyos", "frr", "nokia_srl", "mikrotik_routeros", "arista_eos", "cisco_ios"];

	/// <summary>Verifies that no Docker engine skips the lab with the probe's reason.</summary>
	[Fact]
	public void Precheck_WhenNoEngineAnswers_Skips()
	{
		// Act
		RouterLabVerdict verdict = RouterLabPrecheck.Evaluate(_noEngine, WSL_KERNEL, hostOverride: null);

		// Assert
		Assert.Equal(RouterLabOutcome.Skip, verdict.Outcome);
		Assert.Equal(_noEngine.Reason, verdict.Reason);
	}

	/// <summary>Verifies that an engine on a WSL kernel without the host override fails the lab at once, with the hint.</summary>
	[Fact]
	public void Precheck_OnAWslKernelWithoutTheHostOverride_FailsWithTheHint()
	{
		// Act
		RouterLabVerdict verdict = RouterLabPrecheck.Evaluate(_engine, WSL_KERNEL, hostOverride: " ");

		// Assert
		Assert.Equal(RouterLabOutcome.Fail, verdict.Outcome);
		Assert.Contains(DockerEngineProbe.HOST_OVERRIDE_HINT, verdict.Reason, StringComparison.Ordinal);
	}

	/// <summary>Verifies that an engine on a WSL kernel with the host override runs the lab.</summary>
	[Fact]
	public void Precheck_OnAWslKernelWithTheHostOverride_Runs()
	{
		// Act
		RouterLabVerdict verdict = RouterLabPrecheck.Evaluate(_engine, WSL_KERNEL, hostOverride: "127.0.0.1");

		// Assert
		Assert.Equal(new RouterLabVerdict(RouterLabOutcome.Run, null), verdict);
	}

	/// <summary>Verifies that an engine on another kernel runs the lab without the host override (a CI runner reaches its containers directly).</summary>
	[Fact]
	public void Precheck_OnAnotherKernelWithoutTheHostOverride_Runs()
	{
		// Act
		RouterLabVerdict verdict = RouterLabPrecheck.Evaluate(_engine, OTHER_KERNEL, hostOverride: null);

		// Assert
		Assert.Equal(RouterLabOutcome.Run, verdict.Outcome);
	}

	/// <summary>Verifies that a lab whose engine does not answer is skipped and never deployed.</summary>
	[Fact]
	public async Task RequireAsync_WhenNoEngineAnswers_SkipsAndNeverDeploys()
	{
		// Arrange
		FakeEnvironment environment = new(_noEngine, OTHER_KERNEL, hostOverride: null);
		await using FrrRouterLab lab = new(environment.Build());

		// Act
		// Record.ExceptionAsync would hand the skip to the test runner, which would report this test as skipped: the skip is caught by its type.
		SkipException? skip = null;
		try
		{
			_ = await lab.RequireAsync();
		}
		catch (SkipException ex)
		{
			skip = ex;
		}

		// Assert
		Assert.NotNull(skip);
		Assert.EndsWith(_noEngine.Reason!, skip.Message, StringComparison.Ordinal);
		Assert.Equal(0, environment.Deploys);
	}

	/// <summary>Verifies that an engine on a WSL kernel without the host override fails the lab with the hint and never deploys it.</summary>
	[Fact]
	public async Task RequireAsync_OnAWslKernelWithoutTheHostOverride_FailsAndNeverDeploys()
	{
		// Arrange
		FakeEnvironment environment = new(_engine, WSL_KERNEL, hostOverride: null);
		await using FrrRouterLab lab = new(environment.Build());

		// Act
		XunitException failure = await Assert.ThrowsAsync<XunitException>(lab.RequireAsync);

		// Assert
		Assert.Contains(DockerEngineProbe.HOST_OVERRIDE_HINT, failure.Message, StringComparison.Ordinal);
		Assert.Equal(0, environment.Deploys);
	}

	/// <summary>Verifies that a deploy that fails on an engine that answers fails every test of the class with the same failure, from one deploy.</summary>
	[Fact]
	public async Task RequireAsync_WhenTheDeployFails_FailsEveryCallFromOneDeploy()
	{
		// Arrange
		FakeEnvironment environment = new(_engine, OTHER_KERNEL, hostOverride: null);
		await using FrrRouterLab lab = new(environment.Build());

		// Act
		XunitException first = await Assert.ThrowsAsync<XunitException>(lab.RequireAsync);
		XunitException second = await Assert.ThrowsAsync<XunitException>(lab.RequireAsync);

		// Assert
		Assert.Same(first, second);
		Assert.Contains(FakeEnvironment.DEPLOY_FAILURE, first.Message, StringComparison.Ordinal);
		Assert.Contains(DockerEngineProbe.HOST_OVERRIDE_HINT, first.Message, StringComparison.Ordinal);
		Assert.Equal(1, environment.Deploys);
	}

	/// <summary>Verifies that the deploy of the lab's own topology runs inside the serializer (the machine-wide deploy lock in the real environment).</summary>
	[Fact]
	public async Task RequireAsync_DeploysTheTopologyInsideTheSerializer()
	{
		// Arrange
		FakeEnvironment environment = new(_engine, OTHER_KERNEL, hostOverride: null);
		await using FrrRouterLab lab = new(environment.Build());

		// Act
		_ = await Assert.ThrowsAsync<XunitException>(lab.RequireAsync);

		// Assert
		Assert.Equal(["serialize: enter", "deploy clab-nt-live-frr", "serialize: leave"], environment.Steps);
	}

	/// <summary>Verifies that every router lab is one node whose only published port is the SSH port, published by number alone, so that Docker assigns the host port.</summary>
	/// <param name="family">The lab.</param>
	[Theory]
	[MemberData(nameof(Labs))]
	public void Topology_OfEveryRouterLab_PublishesOnlyTheSshPortToADockerAssignedPort(string family)
	{
		// Act
		ContainerLabTopology topology = TopologyOf(family);

		// Assert
		KeyValuePair<string, ContainerLabNode> node = Assert.Single(topology.Nodes);
		Assert.Equal(RouterLab.NODE, node.Key);
		Assert.Equal(["22"], node.Value.Ports);
		Assert.Empty(topology.Links);
	}

	/// <summary>Verifies that the SR Linux, VyOS, cEOS and IOL nodes keep the launch command of their kind (a command of the topology would replace it).</summary>
	/// <param name="family">The lab.</param>
	[Theory]
	[InlineData("vyos")]
	[InlineData("nokia_srl")]
	[InlineData("arista_eos")]
	[InlineData("cisco_ios")]
	public void Topology_OfAVendorKind_KeepsTheKindsLaunchCommand(string family)
	{
		// Act
		ContainerLabNode node = TopologyOf(family).Nodes[RouterLab.NODE];

		// Assert
		Assert.Null(node.Cmd);
	}

	/// <summary>Verifies that the VyOS lab runs on an IPv6-enabled management network whose subnet containerlab picks, which VyOS needs.</summary>
	[Fact]
	public void Topology_OfTheVyosLab_HasAnIpv6ManagementNetwork()
	{
		// Act
		ContainerLabTopology topology = VyosRouterLab.Topology("example.com/vyos:1");

		// Assert
		Assert.Equal("auto", topology.Mgmt?.Ipv6Subnet);
	}

	/// <summary>
	/// Verifies that the RouterOS lab is one <c>linux</c> node on an image pinned by digest, with the image's own entrypoint (a command of the topology would replace it), no added capability, and no peer and no
	/// link, because a link that containerlab adds never reaches the guest.
	/// </summary>
	[Fact]
	public void Topology_OfTheMikroTikLab_IsOneLinuxNodeOnAnImagePinnedByDigestWithItsOwnEntrypoint()
	{
		// Act
		ContainerLabTopology topology = MikroTikRouterLab.Topology(MikroTikRouterLab.DEFAULT_IMAGE);

		// Assert
		ContainerLabNode node = Assert.Single(topology.Nodes).Value;
		Assert.Equal("linux", node.Kind);
		Assert.Matches(@"^[a-z0-9./_-]+@sha256:[0-9a-f]{64}$", node.Image);
		Assert.Null(node.Cmd);
		Assert.Empty(node.CapAdd);
		Assert.Empty(topology.Links);
	}

	/// <summary>Verifies that the image of the RouterOS lab is the pinned default unless the environment variable names another, and that an unset or empty variable selects the default.</summary>
	/// <param name="configured">The value of the variable, or <see langword="null"/> when it is not set.</param>
	/// <param name="expected">The image the lab runs.</param>
	[Theory]
	[InlineData(null, MikroTikRouterLab.DEFAULT_IMAGE)]
	[InlineData("", MikroTikRouterLab.DEFAULT_IMAGE)]
	[InlineData("example.com/routeros:7.99", "example.com/routeros:7.99")]
	public void ResolveImageReference_OfTheMikroTikLab_IsTheOverrideOrThePinnedDefault(string? configured, string expected)
	{
		// Arrange
		string? asked = null;

		// Act
		string image = MikroTikRouterLab.ResolveImageReference(name =>
		{
			asked = name;
			return configured;
		});

		// Assert
		Assert.Equal(expected, image);
		Assert.Equal(MikroTikRouterLab.IMAGE_VARIABLE, asked);
	}

	/// <summary>Verifies that the flags of an item of a terse RouterOS listing are the letters between the item number and the first key, and that only the <c>name</c> key identifies an item.</summary>
	/// <param name="listing">The listing.</param>
	/// <param name="name">The name asked for.</param>
	/// <param name="flags">The expected flags, or <see langword="null"/> when no item has the name.</param>
	[Theory]
	[InlineData("2 R name=nt-live-pbr type=bridge mtu=auto actual-mtu=1500", "nt-live-pbr", "R")]
	[InlineData("2 X name=nt-live-pbr type=bridge mtu=auto", "nt-live-pbr", "X")]
	[InlineData("2 name=nt-live-eoip type=eoip mtu=1500", "nt-live-eoip", "")]
	[InlineData("0 R name=ether1 default-name=ether1 type=ether\r\n1 R name=lo type=loopback\r\n", "lo", "R")]
	[InlineData("0 R name=ether1 default-name=ether1 type=ether", "ether", null)]
	[InlineData("0 R name=bridge1 default-name=ether1 type=ether", "ether1", null)]
	[InlineData("", "ether1", null)]
	public void FlagsOf_AnItemOfATerseListing_AreTheLettersBeforeTheFirstKey(string listing, string name, string? flags)
	{
		// Act
		string? found = RouterOsListing.FlagsOf(listing, name);

		// Assert
		Assert.Equal(flags, found);
	}

	/// <summary>Verifies that a login the node refuses is tried again, and that the retry stops at the first outcome that is not a refusal.</summary>
	[Fact]
	public async Task RefusedLoginRetry_WhenTheLoginIsRefusedTwice_TriesThreeTimesAndPassesOnTheOtherOutcome()
	{
		// Arrange
		ScriptedFactory inner = new(new DeviceAuthenticationException("refused"), new DeviceAuthenticationException("refused"), new DeviceConnectTimeoutException("another outcome"));
		RefusedLoginRetryFactory factory = new(inner, TimeSpan.FromMilliseconds(5), TimeSpan.FromSeconds(30));

		// Act
		DeviceConnectTimeoutException outcome = await Assert.ThrowsAsync<DeviceConnectTimeoutException>(() => factory.ConnectAsync(Connection(), TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal("another outcome", outcome.Message);
		Assert.Equal(3, inner.Attempts);
	}

	/// <summary>Verifies that a failure that is not a refused login is not retried.</summary>
	[Fact]
	public async Task RefusedLoginRetry_WhenTheFailureIsNotAnAuthenticationFailure_DoesNotTryAgain()
	{
		// Arrange
		ScriptedFactory inner = new(new DeviceConnectTimeoutException("no answer"));
		RefusedLoginRetryFactory factory = new(inner, TimeSpan.FromMilliseconds(5), TimeSpan.FromSeconds(30));

		// Act
		_ = await Assert.ThrowsAsync<DeviceConnectTimeoutException>(() => factory.ConnectAsync(Connection(), TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal(1, inner.Attempts);
	}

	/// <summary>Verifies that a login that stays refused fails with the authentication failure once the window is over, so that a wrong password is still reported.</summary>
	[Fact]
	public async Task RefusedLoginRetry_WhenTheLoginStaysRefused_FailsOnceTheWindowIsOver()
	{
		// Arrange
		ScriptedFactory inner = new(new DeviceAuthenticationException("refused"));
		RefusedLoginRetryFactory factory = new(inner, TimeSpan.FromMilliseconds(5), TimeSpan.FromMilliseconds(100));

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => factory.ConnectAsync(Connection(), TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal("refused", failure.Message);
		Assert.True(inner.Attempts > 1, $"The login was tried {inner.Attempts} time(s).");
	}

	/// <summary>Verifies that the counter of the retry factory counts every attempt, and the attempts the router refused apart from the others, so that a test can report what a scenario cost.</summary>
	[Fact]
	public async Task RefusedLoginRetry_CountsTheAttemptsAndTheRefusals()
	{
		// Arrange
		ScriptedFactory inner = new(new DeviceAuthenticationException("refused"), new DeviceAuthenticationException("refused"), new DeviceConnectTimeoutException("another outcome"));
		RefusedLoginCounter counter = new();
		RefusedLoginRetryFactory factory = new(inner, TimeSpan.FromMilliseconds(5), TimeSpan.FromSeconds(30), counter);

		// Act
		_ = await Assert.ThrowsAsync<DeviceConnectTimeoutException>(() => factory.ConnectAsync(Connection(), TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal(3, counter.Attempts);
		Assert.Equal(2, counter.Refusals);
		Assert.Equal("3 login attempt(s), 2 refused", counter.ToString());
	}

	/// <summary>Verifies that the registration wraps the session factory that <c>AddNetTiller</c> registered: a client resolves the retrying factory, and a login the router refuses is retried through it.</summary>
	[Fact]
	public async Task AddRefusedLoginRetry_WrapsTheRegisteredFactory()
	{
		// Arrange
		ScriptedFactory inner = new(new DeviceAuthenticationException("refused"), new DeviceConnectTimeoutException("another outcome"));
		RefusedLoginCounter counter = new();
		ServiceCollection services = new();
		_ = services.AddSingleton<IDeviceSessionFactory>(_ => inner);

		// Act
		_ = services.AddRefusedLoginRetry(counter);
		using ServiceProvider provider = services.BuildServiceProvider();
		IDeviceSessionFactory resolved = provider.GetRequiredService<IDeviceSessionFactory>();
		_ = await Assert.ThrowsAsync<DeviceConnectTimeoutException>(() => resolved.ConnectAsync(Connection(), TestContext.Current.CancellationToken));

		// Assert
		Assert.IsType<RefusedLoginRetryFactory>(resolved);
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IDeviceSessionFactory));
		Assert.Equal(2, inner.Attempts);
		Assert.Equal(1, counter.Refusals);
	}

	/// <summary>Verifies that the registration refuses a collection that has no factory to wrap, or one that a keyed registration alone provides, instead of silently doing nothing.</summary>
	[Fact]
	public void AddRefusedLoginRetry_WithoutAnUnkeyedFactory_Throws()
	{
		// Arrange
		ServiceCollection empty = new();
		ServiceCollection keyed = new();
		_ = keyed.AddKeyedSingleton<IDeviceSessionFactory>("domain", (_, _) => new ScriptedFactory());

		// Act / Assert
		_ = Assert.Throws<InvalidOperationException>(() => empty.AddRefusedLoginRetry());
		_ = Assert.Throws<InvalidOperationException>(() => keyed.AddRefusedLoginRetry());
	}

	/// <summary>Verifies that the management gateway is the first address of the subnet of the node's address.</summary>
	/// <param name="output">The output of <c>ip -4 -o addr show dev eth0</c>.</param>
	/// <param name="gateway">The expected gateway, or <see langword="null"/>.</param>
	[Theory]
	[InlineData("2: eth0    inet 172.20.20.5/24 brd 172.20.20.255 scope global eth0", "172.20.20.1")]
	[InlineData("2: eth0    inet 172.18.3.9/16 brd 172.18.255.255 scope global eth0", "172.18.0.1")]
	[InlineData("2: eth0    inet 10.0.0.1/32 scope global eth0", null)]
	[InlineData("", null)]
	public void DeriveGateway_FromTheManagementAddress_IsTheFirstAddressOfItsSubnet(string output, string? gateway)
	{
		// Act
		string? derived = FrrRouterLab.DeriveGateway(output);

		// Assert
		Assert.Equal(gateway, derived);
	}

	/// <summary>Verifies that the connection table count takes only established rows whose local port is the port asked for, in both address families.</summary>
	[Fact]
	public void CountEstablished_OfAConnectionTable_CountsOnlyEstablishedRowsOfThePort()
	{
		// Arrange
		string table = string.Join(
			'\n',
			[
				"  sl  local_address rem_address   st tx_queue rx_queue tr tm->when retrnsmt   uid  timeout inode",
				"   0: 00000000:0016 00000000:0000 0A 00000000:00000000 00:00000000 00000000     0        0 1001 1 0000000000000000 100 0 0 10 0",
				"   1: 0B0014AC:0016 010014AC:C350 01 00000000:00000000 02:000A8D10 00000000     0        0 1002 2 0000000000000000 20 4 30 10 -1",
				"   2: 0B0014AC:0016 010014AC:C351 06 00000000:00000000 03:00001773 00000000     0        0 0 3 0000000000000000",
				"   3: 0B0014AC:1F90 010014AC:C352 01 00000000:00000000 02:000A8D10 00000000     0        0 1003 2 0000000000000000 20 4 30 10 -1",
				"  sl  local_address                         remote_address                        st tx_queue rx_queue tr tm->when retrnsmt   uid  timeout inode",
				"   0: 0000000000000000FFFF00000B0014AC:0016 0000000000000000FFFF0000010014AC:C353 01 00000000:00000000 02:000A8D10 00000000     0        0 1004 2 0000000000000000 20 4 30 10 -1",
			]);

		// Act
		int count = TcpConnectionTable.CountEstablished(table, 22);

		// Assert
		Assert.Equal(2, count);
	}

	/// <summary>Verifies that an image present locally is used without a pull.</summary>
	[Fact]
	public async Task ResolveImage_PresentLocally_IsAvailableWithoutAPull()
	{
		// Arrange
		int pulls = 0;

		// Act
		LiveImageResolution resolution = await LiveImage.ResolveAsync(
			"example.com/vyos:1",
			static (_, _) => Task.FromResult(true),
			(_, _) =>
			{
				pulls++;
				return Task.FromResult(new LivePullResult(Succeeded: true, StatusCode: null, Error: null));
			},
			TestContext.Current.CancellationToken);

		// Assert
		Assert.True(resolution.IsAvailable);
		Assert.Equal(0, pulls);
	}

	/// <summary>Verifies that a pull the registry denies or does not know makes the image unavailable, with the registry's reason (the tests of the lab are skipped).</summary>
	/// <param name="statusCode">The status code of the refused pull.</param>
	/// <param name="error">The registry's text.</param>
	[Theory]
	[InlineData(404, "manifest for example.com/vyos:1 not found")]
	[InlineData(null, "pull access denied for example.com/vyos, repository does not exist")]
	public async Task ResolveImage_WhenThePullIsDeniedOrUnknown_IsUnavailableWithTheReason(int? statusCode, string error)
	{
		// Act
		LiveImageResolution resolution = await LiveImage.ResolveAsync(
			"example.com/vyos:1",
			static (_, _) => Task.FromResult(false),
			(_, _) => Task.FromResult(new LivePullResult(Succeeded: false, statusCode, error)),
			TestContext.Current.CancellationToken);

		// Assert
		Assert.False(resolution.IsAvailable);
		Assert.Contains(error, resolution.UnavailableReason, StringComparison.Ordinal);
	}

	/// <summary>Verifies that any other pull failure on an engine that answers is a failure, not a skip.</summary>
	[Fact]
	public async Task ResolveImage_WhenThePullFailsForAnotherReason_Throws()
	{
		// Act
		InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(() => LiveImage.ResolveAsync(
			"example.com/vyos:1",
			static (_, _) => Task.FromResult(false),
			static (_, _) => Task.FromResult(new LivePullResult(Succeeded: false, 500, "no space left on device")),
			TestContext.Current.CancellationToken));

		// Assert
		Assert.Contains("no space left on device", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that each Gated lab is one node of its vendor kind on a local tag (no registry host in it, since no registry serves the image), with the kind's own launch command, no added capability, and no peer and no link.
	/// </summary>
	/// <param name="family">The lab.</param>
	/// <param name="kind">The containerlab kind of the node.</param>
	[Theory]
	[InlineData("arista_eos", "arista_ceos")]
	[InlineData("cisco_ios", "cisco_iol")]
	public void Topology_OfAGatedLab_IsOneNodeOfTheVendorKindOnALocalTag(string family, string kind)
	{
		// Act
		ContainerLabNode node = TopologyOf(family).Nodes[RouterLab.NODE];

		// Assert
		Assert.Equal(kind, node.Kind);
		Assert.Matches(@"^nt-it-[a-z]+:[a-z0-9._-]+$", node.Image);
		Assert.Null(node.Cmd);
		Assert.Empty(node.CapAdd);
		Assert.Empty(TopologyOf(family).Links);
	}

	/// <summary>Verifies that the image of a Gated lab is the default local tag unless its environment variable names another, and that an unset or empty variable selects the default.</summary>
	/// <param name="lab">The lab: <c>ceos</c> or <c>iol</c>.</param>
	/// <param name="configured">The value of the variable, or <see langword="null"/> when it is not set.</param>
	[Theory]
	[InlineData("ceos", null)]
	[InlineData("ceos", "")]
	[InlineData("ceos", "example.com/ceos:4.99")]
	[InlineData("iol", null)]
	[InlineData("iol", "")]
	[InlineData("iol", "example.com/iol:17.99")]
	public void ResolveImageReference_OfAGatedLab_IsTheOverrideOrTheLocalDefault(string lab, string? configured)
	{
		// Arrange
		bool ceos = lab == "ceos";
		string variable = ceos ? CeosRouterLab.IMAGE_VARIABLE : IolRouterLab.IMAGE_VARIABLE;
		string defaultImage = ceos ? CeosRouterLab.DEFAULT_IMAGE : IolRouterLab.DEFAULT_IMAGE;
		string? asked = null;
		Func<Func<string, string?>, string> resolve = ceos ? CeosRouterLab.ResolveImageReference : IolRouterLab.ResolveImageReference;

		// Act
		string image = resolve(name =>
		{
			asked = name;
			return configured;
		});

		// Assert
		Assert.Equal(string.IsNullOrEmpty(configured) ? defaultImage : configured, image);
		Assert.Equal(variable, asked);
		Assert.Equal(["NETTILLER_IT_CEOS_IMAGE", "NETTILLER_IT_IOL_IMAGE"], new[] { CeosRouterLab.IMAGE_VARIABLE, IolRouterLab.IMAGE_VARIABLE });
	}

	/// <summary>Verifies that a local-only resolution uses an image that is present, and that one that is absent is unavailable with a reason that names the image and holds the instructions; the resolution has no way to pull.</summary>
	/// <param name="present">Whether the image is in the local store.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ResolveLocal_IsAvailableExactlyWhenTheImageIsPresent(bool present)
	{
		// Act
		LiveImageResolution resolution = await LiveImage.ResolveLocalAsync("nt-it-example:local", "Import it with docker import.", (_, _) => Task.FromResult(present), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(present, resolution.IsAvailable);
		Assert.Equal(present, resolution.UnavailableReason is null);
		if (!present)
		{
			Assert.Contains("'nt-it-example:local' is not in the local image store", resolution.UnavailableReason, StringComparison.Ordinal);
			Assert.Contains("never pulled", resolution.UnavailableReason, StringComparison.Ordinal);
			Assert.Contains("Import it with docker import.", resolution.UnavailableReason, StringComparison.Ordinal);
		}
	}

	/// <summary>
	/// Verifies the skip rule of a Gated lab: an image that is absent from the local store skips the tests of the class with the tag, the instructions to put the image there and the variable that names another tag, and the
	/// lab is never deployed.
	/// </summary>
	/// <param name="lab">The lab: <c>ceos</c> or <c>iol</c>.</param>
	/// <param name="instructions">A part of the instructions that the skip reason must hold.</param>
	[Theory]
	[InlineData("ceos", "docker import")]
	[InlineData("iol", "vrnetlab")]
	public async Task RequireAsync_OfAGatedLabWhoseImageIsAbsent_SkipsWithTheInstructionsAndNeverDeploys(string lab, string instructions)
	{
		// Arrange
		FakeEnvironment environment = new(_engine, OTHER_KERNEL, hostOverride: null);
		await using GatedRouterLab gated = GatedLab(lab, environment, imagePresent: false);

		// Act
		// Record.ExceptionAsync would hand the skip to the test runner, which would report this test as skipped: the skip is caught by its type.
		SkipException? skip = null;
		try
		{
			_ = await gated.RequireAsync();
		}
		catch (SkipException ex)
		{
			skip = ex;
		}

		// Assert
		Assert.NotNull(skip);
		Assert.Contains($"'{gated.Image}' is not in the local image store", skip.Message, StringComparison.Ordinal);
		Assert.Contains(instructions, skip.Message, StringComparison.Ordinal);
		Assert.Contains(gated.ImageVariable, skip.Message, StringComparison.Ordinal);
		Assert.Equal(0, environment.Deploys);
	}

	/// <summary>Verifies the other half of the rule: an image that is present but whose lab cannot be deployed fails every test of the class with the same failure, from one deploy, and is not a skip.</summary>
	/// <param name="lab">The lab: <c>ceos</c> or <c>iol</c>.</param>
	[Theory]
	[InlineData("ceos")]
	[InlineData("iol")]
	public async Task RequireAsync_OfAGatedLabWhoseImageIsPresentButDeployFails_FailsEveryCallFromOneDeploy(string lab)
	{
		// Arrange
		FakeEnvironment environment = new(_engine, OTHER_KERNEL, hostOverride: null);
		await using GatedRouterLab gated = GatedLab(lab, environment, imagePresent: true);

		// Act
		XunitException first = await Assert.ThrowsAsync<XunitException>(gated.RequireAsync);
		XunitException second = await Assert.ThrowsAsync<XunitException>(gated.RequireAsync);

		// Assert
		Assert.Same(first, second);
		Assert.Contains(FakeEnvironment.DEPLOY_FAILURE, first.Message, StringComparison.Ordinal);
		Assert.Equal(1, environment.Deploys);
		Assert.StartsWith("deploy clab-nt-live-", environment.Steps[1], StringComparison.Ordinal);
	}

	/// <summary>Verifies that no Docker engine skips a Gated lab before its image is even looked for.</summary>
	[Fact]
	public async Task RequireAsync_OfAGatedLabWhenNoEngineAnswers_SkipsWithoutLookingForTheImage()
	{
		// Arrange
		FakeEnvironment environment = new(_noEngine, OTHER_KERNEL, hostOverride: null);
		int lookups = 0;
		await using CeosRouterLab gated = new(environment.Build())
		{
			ImageExists = (_, _) =>
			{
				lookups++;
				return Task.FromResult(true);
			},
		};

		// Act
		SkipException? skip = null;
		try
		{
			_ = await gated.RequireAsync();
		}
		catch (SkipException ex)
		{
			skip = ex;
		}

		// Assert
		Assert.NotNull(skip);
		Assert.EndsWith(_noEngine.Reason!, skip.Message, StringComparison.Ordinal);
		Assert.Equal(0, lookups);
		Assert.Equal(0, environment.Deploys);
	}

	/// <summary>
	/// Verifies the shape of the two templated commands that the Gated rows read on the real nodes, on text that has the shape the templates of the Arista pack and of the Cisco pack describe: the records carry the lower-case field names the rows read
	/// (<c>hostname</c>; <c>interface</c>, <c>ip_address</c>, <c>status</c>, <c>proto</c>). The text is written here from the templates, not captured from a device.
	/// </summary>
	[Fact]
	public void Templates_OfTheGatedRows_ParseTextOfTheirShapeIntoTheFieldsTheRowsRead()
	{
		// Arrange
		ICliOutputParser parser = GatedRouterLab.Parser;
		string hostname = "Hostname: r1\nFQDN:     r1\n";
		string brief = "Interface              IP-Address      OK? Method Status                Protocol\nEthernet0/0            unassigned      YES unset  up                    up\nLoopback96             192.0.2.96      YES manual up                    up\n";

		// Act
		ParseOutcome hostnameOutcome = parser.TryParse(CeosRouterLab.DEVICE_TYPE, "show hostname", hostname, cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome briefOutcome = parser.TryParse(IolRouterLab.DEVICE_TYPE, "show ip interface brief", brief, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, hostnameOutcome.Status);
		Assert.Equal("r1", Assert.Single(hostnameOutcome.Records).Values["hostname"]);
		Assert.Equal(ParseStatus.Parsed, briefOutcome.Status);
		IReadOnlyDictionary<string, string> loopback = Assert.Single(briefOutcome.Records, static record => record.Values["interface"] == "Loopback96").Values;
		Assert.Equal(["192.0.2.96", "up", "up"], [loopback["ip_address"], loopback["status"], loopback["proto"]]);
	}

	private static GatedRouterLab GatedLab(string lab, FakeEnvironment environment, bool imagePresent)
	{
		Func<string, CancellationToken, Task<bool>> exists = (_, _) => Task.FromResult(imagePresent);
		return lab == "ceos" ? new CeosRouterLab(environment.Build()) { ImageExists = exists } : new IolRouterLab(environment.Build()) { ImageExists = exists };
	}

	private static DeviceConnectionOptions Connection() => LiveNode.ForLabRouter("mikrotik_routeros", "127.0.0.1", 22, "mikrotik_routeros", "admin", "secret", "/system resource print").Connection;

	private static ContainerLabTopology TopologyOf(string family) => family switch
	{
		"vyos" => VyosRouterLab.Topology("example.com/vyos:1"),
		"frr" => FrrRouterLab.Topology(),
		"mikrotik_routeros" => MikroTikRouterLab.Topology(MikroTikRouterLab.DEFAULT_IMAGE),
		"arista_eos" => CeosRouterLab.Topology(CeosRouterLab.DEFAULT_IMAGE),
		"cisco_ios" => IolRouterLab.Topology(IolRouterLab.DEFAULT_IMAGE),
		_ => SrlRouterLab.Topology(),
	};

	/// <summary>A session factory that fails as told: the n-th attempt throws the n-th exception, and the last exception is thrown again for every attempt after that.</summary>
	/// <param name="failures">The exceptions to throw, in order.</param>
	private sealed class ScriptedFactory(params Exception[] failures) : IDeviceSessionFactory
	{
		private int _attempts;

		/// <summary>Gets how many times a session was asked for.</summary>
		public int Attempts => Volatile.Read(ref _attempts);

		/// <inheritdoc/>
		public Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default)
		{
			int attempt = Interlocked.Increment(ref _attempts);
			return Task.FromException<DeviceSession>(failures[Math.Min(attempt, failures.Length) - 1]);
		}
	}

	/// <summary>An environment that answers as told and records what the fixture does with it; its deploy always fails.</summary>
	/// <param name="engine">The answer of the engine probe.</param>
	/// <param name="kernelRelease">The kernel release.</param>
	/// <param name="hostOverride">The value of the host override.</param>
	private sealed class FakeEnvironment(DockerEngineStatus engine, string? kernelRelease, string? hostOverride)
	{
		/// <summary>The message of the failed deploy.</summary>
		public const string DEPLOY_FAILURE = "the fake deploy failed";

		private readonly Lock _sync = new();

		private readonly List<string> _steps = [];

		/// <summary>Gets what the fixture did, in order.</summary>
		public IReadOnlyList<string> Steps
		{
			get
			{
				lock (_sync)
				{
					return [.. _steps];
				}
			}
		}

		/// <summary>Gets how many deploys were attempted.</summary>
		public int Deploys => Steps.Count(static step => step.StartsWith("deploy ", StringComparison.Ordinal));

		/// <summary>Builds the environment of a fixture.</summary>
		/// <returns>The environment.</returns>
		public RouterLabEnvironment Build() => new(
			_ => Task.FromResult(engine),
			() => kernelRelease,
			name => name == RouterLabPrecheck.HOST_OVERRIDE_VARIABLE ? hostOverride : null,
			async (deploy, _) =>
			{
				Record("serialize: enter");
				try
				{
					return await deploy();
				}
				finally
				{
					Record("serialize: leave");
				}
			},
			(topology, _) =>
			{
				Record($"deploy {topology.Name}");
				return Task.FromException<DeployedContainerLab>(new InvalidOperationException(DEPLOY_FAILURE));
			});

		private void Record(string step)
		{
			lock (_sync)
			{
				_steps.Add(step);
			}
		}
	}
}
