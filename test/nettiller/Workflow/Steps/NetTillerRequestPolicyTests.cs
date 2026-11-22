// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// Unit tests for <see cref="NetTillerRequestPolicy"/>: override handling and the guarantee that request data never becomes credentials.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerRequestPolicyTests
{
	private static DeviceTarget Resolve(DeviceConnectionOverrideV2? connection, NetTillerStepOptions options, NetTillerOptions core, TransportDescriptor? transport = null) =>
		NetTillerRequestPolicy.ResolveTarget(connection, options, core, TestHarness.Endpoints(core, transport));

	private static void AssertFailure(string expectedCode, Action action)
	{
		StepFailureException exception = Assert.Throws<StepFailureException>(action);
		Assert.StartsWith($"[NT:{expectedCode}]", exception.Message, StringComparison.Ordinal);
	}

	#region ResolveTarget

	/// <summary>
	/// Verifies that without an override the target uses the configured host and leaves port and device type to Core.
	/// </summary>
	[Fact]
	public void ResolveTarget_WithoutOverride_UsesConfiguredHost()
	{
		// Act
		DeviceTarget target = Resolve(null, TestHarness.StepOptions(), TestHarness.CoreOptions());

		// Assert
		Assert.Equal(TestHarness.HOST, target.Host);
		Assert.Null(target.Port);
		Assert.Null(target.DeviceType);
	}

	/// <summary>
	/// Verifies that an allowed override replaces host, port, and device type.
	/// </summary>
	[Fact]
	public void ResolveTarget_WithAllowedOverride_AppliesEveryField()
	{
		// Arrange
		DeviceConnectionOverrideV2 connection = new("sw2.example.net", 2222, "arista_eos");

		// Act
		DeviceTarget target = Resolve(connection, TestHarness.StepOptions(), TestHarness.CoreOptions());

		// Assert
		Assert.Equal("sw2.example.net", target.Host);
		Assert.Equal(2222, target.Port);
		Assert.Equal("arista_eos", target.DeviceType);
	}

	/// <summary>
	/// Verifies that a partial override keeps the configured host.
	/// </summary>
	[Fact]
	public void ResolveTarget_WithPortOnlyOverride_KeepsConfiguredHost()
	{
		// Act
		DeviceTarget target = Resolve(new DeviceConnectionOverrideV2(Port: 830), TestHarness.StepOptions(), TestHarness.CoreOptions());

		// Assert
		Assert.Equal(TestHarness.HOST, target.Host);
		Assert.Equal(830, target.Port);
	}

	/// <summary>
	/// Verifies that a request carrying any override value is refused when overrides are disabled.
	/// </summary>
	[Theory]
	[InlineData("sw2.example.net", null, null)]
	[InlineData(null, 2222, null)]
	[InlineData(null, null, "juniper_junos")]
	public void ResolveTarget_OverrideDisabled_WithOverride_FailsUnsupported(string? host, int? port, string? deviceType)
	{
		// Arrange
		NetTillerStepOptions options = TestHarness.StepOptions(o => o.AllowRequestConnectionOverride = false);

		// Act and Assert
		AssertFailure(DeviceErrorCodes.UNSUPPORTED, () => Resolve(new DeviceConnectionOverrideV2(host, port, deviceType), options, TestHarness.CoreOptions()));
	}

	/// <summary>
	/// Verifies the override table with overrides disabled: a request value equal to the configuration is not an override
	/// (the host and device type without regard to case, the port against the configured port), a different one is refused with a
	/// message that names what differs, and a domain without a host cannot accept a host at all. Successful rows resolve to the
	/// configured host and leave port and device type to Core.
	/// </summary>
	/// <param name="requestHost">The request's host.</param>
	/// <param name="requestPort">The request's port.</param>
	/// <param name="requestType">The request's device type.</param>
	/// <param name="configuredHost">The configured host.</param>
	/// <param name="configuredPort">The configured port.</param>
	/// <param name="configuredType">The configured device type.</param>
	/// <param name="expectedFailure">A fragment of the failure message, or <see langword="null"/> when the request must be accepted.</param>
	[Theory]
	[InlineData("sw01.example.net", null, null, "sw01.example.net", 22, "cisco_ios", null)]
	[InlineData("SW01.Example.NET", null, null, "sw01.example.net", 22, "cisco_ios", null)]
	[InlineData("sw01.example.net", 22, null, "sw01.example.net", 22, "cisco_ios", null)]
	[InlineData("sw01.example.net", 2222, null, "sw01.example.net", 2222, "cisco_ios", null)]
	[InlineData("sw01.example.net", null, "cisco_ios", "sw01.example.net", 22, "cisco_ios", null)]
	[InlineData("sw01.example.net", null, "CISCO_IOS", "sw01.example.net", 22, "cisco_ios", null)]
	[InlineData("SW01.example.net", 2222, "Cisco_IOS", "sw01.example.net", 2222, "cisco_ios", null)]
	[InlineData(null, 22, "cisco_ios", "sw01.example.net", 22, "cisco_ios", null)]
	[InlineData("sw02.example.net", null, null, "sw01.example.net", 22, "cisco_ios", "different host")]
	[InlineData("sw01.example.net", 2222, null, "sw01.example.net", 22, "cisco_ios", "different port")]
	[InlineData("sw01.example.net", 22, null, "sw01.example.net", 2222, "cisco_ios", "different port")]
	[InlineData("sw01.example.net", null, "juniper_junos", "sw01.example.net", 22, "cisco_ios", "different device type")]
	[InlineData("sw01.example.net", null, "cisco_xe", "sw01.example.net", 22, "cisco_ios", "different device type")]
	[InlineData("sw02.example.net", 2222, null, "sw01.example.net", 22, "cisco_ios", "different host and port")]
	[InlineData("sw02.example.net", 2222, "juniper_junos", "sw01.example.net", 22, "cisco_ios", "different host, port, and device type")]
	[InlineData("sw01.example.net", null, "juniper_junos", "sw01.example.net", 22, null, "different device type")]
	[InlineData("sw01.example.net", null, null, null, 22, "cisco_ios", "no device host is configured")]
	[InlineData("sw01.example.net", 2222, null, null, 22, "cisco_ios", "cannot name a host")]
	[InlineData(null, 22, null, null, 22, "cisco_ios", "so no host can be resolved")]
	[InlineData(null, 2222, null, null, 22, "cisco_ios", "so no host can be resolved")]
	public void ResolveTarget_OverrideDisabled_Table(string? requestHost, int? requestPort, string? requestType, string? configuredHost, int configuredPort, string? configuredType, string? expectedFailure)
	{
		// Arrange
		NetTillerStepOptions options = TestHarness.StepOptions(o => o.AllowRequestConnectionOverride = false);
		NetTillerOptions core = TestHarness.CoreOptions(o =>
		{
			o.Host = configuredHost;
			o.Port = configuredPort;
			o.DeviceType = configuredType;
		});
		DeviceConnectionOverrideV2 connection = new(requestHost, requestPort, requestType);

		// Act
		if (expectedFailure is not null)
		{
			StepFailureException exception = Assert.Throws<StepFailureException>(() => Resolve(connection, options, core));

			// Assert
			Assert.StartsWith($"[NT:{DeviceErrorCodes.UNSUPPORTED}]", exception.Message, StringComparison.Ordinal);
			Assert.Contains(expectedFailure, exception.Message, StringComparison.Ordinal);
			return;
		}

		DeviceTarget target = Resolve(connection, options, core);

		// Assert
		Assert.Equal(configuredHost, target.Host);
		Assert.Null(target.Port);
		Assert.Null(target.DeviceType);
		Assert.Null(target.Credentials);
	}

	/// <summary>
	/// Verifies that a domain without a host, with overrides disabled, says so when the request names no host either.
	/// </summary>
	[Fact]
	public void ResolveTarget_OverrideDisabled_WithoutAnyHost_SaysThatNoHostIsConfigured()
	{
		// Arrange
		NetTillerStepOptions options = TestHarness.StepOptions(o => o.AllowRequestConnectionOverride = false);
		NetTillerOptions core = TestHarness.CoreOptions(o => o.Host = null);

		// Act
		StepFailureException exception = Assert.Throws<StepFailureException>(() => Resolve(null, options, core));

		// Assert
		Assert.StartsWith($"[NT:{DeviceErrorCodes.UNSUPPORTED}]", exception.Message, StringComparison.Ordinal);
		Assert.Contains("NetTillerOptions.Host is not set", exception.Message, StringComparison.Ordinal);
		Assert.Contains("AllowRequestConnectionOverride is false", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the failure never repeats what the request asked for.
	/// </summary>
	[Fact]
	public void ResolveTarget_OverrideDisabled_FailureDoesNotQuoteTheRequest()
	{
		// Arrange
		NetTillerStepOptions options = TestHarness.StepOptions(o => o.AllowRequestConnectionOverride = false);

		// Act
		StepFailureException exception = Assert.Throws<StepFailureException>(() =>
			Resolve(new DeviceConnectionOverrideV2("other-switch.example.net", 4711, "arista_eos"), options, TestHarness.CoreOptions()));

		// Assert
		Assert.DoesNotContain("other-switch", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("4711", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("arista", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an override in a Telnet domain is not judged here: whether the credential domain allows Telnet is the business of the Telnet package, which the client consults when it connects.
	/// </summary>
	[Fact]
	public void ResolveTarget_OverrideInATelnetDomain_IsLeftToTheClient()
	{
		// Act
		DeviceTarget target = Resolve(new DeviceConnectionOverrideV2(null, null, "cisco_xe"), TestHarness.StepOptions(), TestHarness.CoreOptions(), TransportDescriptor.ForTelnetLike());

		// Assert
		Assert.Equal("cisco_xe", target.DeviceType);
	}

	/// <summary>
	/// Verifies that a request naming an SSH device type is accepted as an override like any other.
	/// </summary>
	[Fact]
	public void ResolveTarget_OverrideToAnSshDeviceType_IsAccepted()
	{
		// Arrange
		NetTillerOptions core = TestHarness.CoreOptions();

		// Act
		DeviceTarget target = Resolve(new DeviceConnectionOverrideV2(null, null, "arista_eos"), TestHarness.StepOptions(), core);

		// Assert
		Assert.Equal("arista_eos", target.DeviceType);
	}

	/// <summary>
	/// Verifies that overrides disabled reports the generic "overrides disabled" failure in a Telnet domain, the same as for any other differing
	/// device type (see the table test above).
	/// </summary>
	[Fact]
	public void ResolveTarget_OverrideDisabled_InATelnetDomain_ReportsOverridesDisabledFirst()
	{
		// Arrange
		NetTillerStepOptions options = TestHarness.StepOptions(o => o.AllowRequestConnectionOverride = false);
		NetTillerOptions core = TestHarness.CoreOptions();

		// Act
		StepFailureException exception = Assert.Throws<StepFailureException>(() =>
			Resolve(new DeviceConnectionOverrideV2(null, null, "cisco_xe"), options, core, TransportDescriptor.ForTelnetLike()));

		// Assert
		Assert.Contains("AllowRequestConnectionOverride is false", exception.Message, StringComparison.Ordinal);
		Assert.Contains("device type", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a request that repeats the configured host in another spelling resolves to the configured spelling, also when overrides are allowed.
	/// </summary>
	[Fact]
	public void ResolveTarget_HostEqualToTheConfiguredOne_ResolvesToTheConfiguredSpelling()
	{
		// Arrange: Port is configured explicitly (NetTillerOptions.Port has no implicit default any more), so the request's port 22
		// really does repeat the configuration instead of merely repeating Core's SSH default.
		NetTillerOptions core = TestHarness.CoreOptions(o =>
		{
			o.Host = "sw01.example.net";
			o.Port = 22;
		});

		// Act
		DeviceTarget target = Resolve(new DeviceConnectionOverrideV2("SW01.EXAMPLE.NET", 22, "CISCO_IOS"), TestHarness.StepOptions(), core);

		// Assert
		Assert.Equal("sw01.example.net", target.Host);
		Assert.Null(target.Port);
		Assert.Null(target.DeviceType);
	}

	/// <summary>
	/// Verifies that a request naming the SSH default port (22) is not treated as an override when
	/// <see cref="NetTillerOptions.Port"/> is left unset, so overrides can stay disabled for a domain whose workflows always name a
	/// port (as they do) without configuring one explicitly.
	/// </summary>
	[Fact]
	public void ResolveTarget_OverrideDisabled_PortMatchesTheUnconfiguredSshDefault_Succeeds()
	{
		// Arrange: Port is left unset; the configured device type (cisco_ios) is SSH, so 22 is Core's own default.
		NetTillerStepOptions options = TestHarness.StepOptions(o => o.AllowRequestConnectionOverride = false);

		// Act
		DeviceTarget target = Resolve(new DeviceConnectionOverrideV2(Port: 22), options, TestHarness.CoreOptions());

		// Assert
		Assert.Null(target.Port);
	}

	/// <summary>
	/// Verifies that an empty override, or none, is fine when overrides are disabled.
	/// </summary>
	[Fact]
	public void ResolveTarget_OverrideDisabled_WithEmptyOverride_Succeeds()
	{
		// Arrange
		NetTillerStepOptions options = TestHarness.StepOptions(o => o.AllowRequestConnectionOverride = false);

		// Act
		DeviceTarget withEmpty = Resolve(new DeviceConnectionOverrideV2(), options, TestHarness.CoreOptions());
		DeviceTarget withNull = Resolve(null, options, TestHarness.CoreOptions());

		// Assert
		Assert.Equal(TestHarness.HOST, withEmpty.Host);
		Assert.Equal(TestHarness.HOST, withNull.Host);
	}

	/// <summary>
	/// Verifies that the target never carries credentials, whatever the options or the override contain.
	/// </summary>
	[Fact]
	public void ResolveTarget_NeverSetsCredentials()
	{
		// Arrange
		NetTillerOptions core = TestHarness.CoreOptions(o => o.PrivateKey = "-----BEGIN OPENSSH PRIVATE KEY-----");

		// Act
		DeviceTarget plain = Resolve(null, TestHarness.StepOptions(), core);
		DeviceTarget overridden = Resolve(new DeviceConnectionOverrideV2("h", 22, "linux"), TestHarness.StepOptions(), core);

		// Assert
		Assert.Null(plain.Credentials);
		Assert.Null(overridden.Credentials);
		Assert.Null(plain.Name);
	}

	/// <summary>
	/// Verifies that having no host anywhere fails as unsupported.
	/// </summary>
	[Fact]
	public void ResolveTarget_WithoutAnyHost_FailsUnsupported()
	{
		// Arrange
		NetTillerOptions core = TestHarness.CoreOptions(o => o.Host = null);

		// Act and Assert
		AssertFailure(DeviceErrorCodes.UNSUPPORTED, () => Resolve(null, TestHarness.StepOptions(), core));
		AssertFailure(DeviceErrorCodes.UNSUPPORTED, () => Resolve(new DeviceConnectionOverrideV2(Port: 22), TestHarness.StepOptions(), core));
	}

	/// <summary>
	/// Verifies that malformed overrides are refused.
	/// </summary>
	[Theory]
	[InlineData("", null, null)]
	[InlineData("bad host", null, null)]
	[InlineData("host\nwith-newline", null, null)]
	[InlineData(null, 0, null)]
	[InlineData(null, 65536, null)]
	[InlineData(null, -1, null)]
	[InlineData(null, null, "")]
	[InlineData(null, null, "cisco ios")]
	[InlineData(null, null, "cisco/ios")]
	public void ResolveTarget_MalformedOverride_FailsUnsupported(string? host, int? port, string? deviceType)
	{
		// Act and Assert
		AssertFailure(DeviceErrorCodes.UNSUPPORTED, () => Resolve(new DeviceConnectionOverrideV2(host, port, deviceType), TestHarness.StepOptions(), TestHarness.CoreOptions()));
	}

	/// <summary>
	/// Verifies that a host longer than a DNS name is refused, and the longest valid one is accepted.
	/// </summary>
	[Fact]
	public void ResolveTarget_HostLengthBoundary()
	{
		// Act
		DeviceTarget accepted = Resolve(new DeviceConnectionOverrideV2(new string('a', 253)), TestHarness.StepOptions(), TestHarness.CoreOptions());

		// Assert
		Assert.Equal(253, accepted.Host.Length);
		AssertFailure(DeviceErrorCodes.UNSUPPORTED, () => Resolve(new DeviceConnectionOverrideV2(new string('a', 254)), TestHarness.StepOptions(), TestHarness.CoreOptions()));
	}

	/// <summary>
	/// Verifies the argument guards.
	/// </summary>
	[Fact]
	public void ResolveTarget_NullOptions_Throws()
	{
		// Act and Assert
		Assert.Throws<ArgumentNullException>(() => NetTillerRequestPolicy.ResolveTarget(null, null!, TestHarness.CoreOptions(), null));
		Assert.Throws<ArgumentNullException>(() => NetTillerRequestPolicy.ResolveTarget(null, TestHarness.StepOptions(), null!, null));
	}

	#endregion

	#region Resolved values

	/// <summary>
	/// Verifies the Telnet default for a credential domain that selected Telnet: a request that names port 23 is not an override (23 is the port Core
	/// resolves to when the protocol of the domain is Telnet), and a request that names port 22 still is.
	/// </summary>
	[Fact]
	public void ResolveTarget_OverrideDisabled_PortMatchesTheUnconfiguredTelnetDefault_Succeeds()
	{
		// Arrange
		NetTillerOptions core = TestHarness.CoreOptions(o => o.DeviceType = "cisco_ios");
		NetTillerStepOptions options = TestHarness.StepOptions(o => o.AllowRequestConnectionOverride = false);
		TransportDescriptor telnet = TransportDescriptor.ForTelnetLike();

		// Act
		DeviceTarget matching = Resolve(new DeviceConnectionOverrideV2(Port: 23), options, core, telnet);

		// Assert
		Assert.Null(matching.Port);
		AssertFailure(DeviceErrorCodes.UNSUPPORTED, () => Resolve(new DeviceConnectionOverrideV2(Port: 22), options, core, telnet));
	}

	/// <summary>
	/// Verifies that an override is compared with the values the call will resolve to: the port is compared with the default port of the session protocol of the credential domain, so a request that names port 23
	/// is no override in a Telnet domain and is one in an SSH domain, and the other way round for port 22.
	/// </summary>
	[Fact]
	public void ResolveTarget_OverrideDisabled_ComparesThePortWithTheDefaultOfTheProtocolOfTheDomain()
	{
		// Arrange
		NetTillerOptions core = TestHarness.CoreOptions(o => o.DeviceType = "cisco_ios");
		NetTillerStepOptions options = TestHarness.StepOptions(o => o.AllowRequestConnectionOverride = false);
		DeviceConnectionOverrideV2 connection = new(TestHarness.HOST, 23, "cisco_ios");
		TransportDescriptor telnet = TransportDescriptor.ForTelnetLike();
		TransportDescriptor ssh = TransportDescriptor.ForSshLike();

		// Act
		DeviceTarget resolved = Resolve(connection, options, core, telnet);

		// Assert
		Assert.Equal(TestHarness.HOST, resolved.Host);
		Assert.Null(resolved.Port);
		Assert.Null(resolved.DeviceType);
		AssertFailure(DeviceErrorCodes.UNSUPPORTED, () => Resolve(connection, options, core, ssh));
		AssertFailure(DeviceErrorCodes.UNSUPPORTED, () => Resolve(connection, options, core));
		AssertFailure(DeviceErrorCodes.UNSUPPORTED, () => Resolve(connection with { Port = 22 }, options, core, telnet));
	}

	/// <summary>
	/// Verifies the same comparison for an override of the device type itself: the port is compared with the default of the protocol of the domain whatever device type the request names, so the port of a Telnet domain that
	/// is the default stays with Core, while the same request in an SSH domain carries the port as an override.
	/// </summary>
	[Fact]
	public void ResolveTarget_OverrideAllowed_PortOfAnOverriddenDeviceTypeIsComparedWithTheDefaultOfTheDomain()
	{
		// Arrange
		NetTillerOptions core = TestHarness.CoreOptions();
		NetTillerStepOptions options = TestHarness.StepOptions();
		DeviceConnectionOverrideV2 connection = new(null, 23, "cisco_xe");

		// Act
		DeviceTarget inTelnet = Resolve(connection, options, core, TransportDescriptor.ForTelnetLike());
		DeviceTarget inSsh = Resolve(connection, options, core, TransportDescriptor.ForSshLike());

		// Assert
		Assert.Equal("cisco_xe", inTelnet.DeviceType);
		Assert.Null(inTelnet.Port);
		Assert.Equal(23, inSsh.Port);
	}

	/// <summary>
	/// Verifies that the executor resolves targets and ports with the protocol of the credential domain it was created with, so the steps take every decision about a port from one descriptor.
	/// </summary>
	[Fact]
	public void ExecutorResolveTarget_UsesTheProtocolOfTheExecutor()
	{
		// Arrange
		NetTillerOptions core = TestHarness.CoreOptions(o => o.DeviceType = "cisco_ios");
		NetTillerStepOptions options = TestHarness.StepOptions(o => o.AllowRequestConnectionOverride = false);
		NetTillerStepExecutor telnet = TestHarness.Executor(options, core, transport: TransportDescriptor.ForTelnetLike());
		NetTillerStepExecutor withoutProtocol = TestHarness.Executor(options, core, endpoints: TestHarness.EndpointsWithoutProtocol(core));
		DeviceConnectionOverrideV2 connection = new(TestHarness.HOST, 23, "cisco_ios");

		// Act
		DeviceTarget target = telnet.ResolveTarget(connection);

		// Assert
		Assert.Equal(23, telnet.ReportedPort(target));
		Assert.Equal(0, withoutProtocol.ReportedPort(target));
		AssertFailure(DeviceErrorCodes.UNSUPPORTED, () => withoutProtocol.ResolveTarget(connection));
	}

	/// <summary>
	/// Verifies the whole path: a step of a worker in a Telnet domain accepts the request that names the Telnet default while overrides are
	/// disabled, and the client is addressed with the configured values.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_OverrideDisabled_AcceptsTheTelnetDefaultOfTheDomain()
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerCommandSteps steps = TestHarness.Commands(
			client,
			stepOptions: TestHarness.StepOptions(o => o.AllowRequestConnectionOverride = false),
			coreOptions: TestHarness.CoreOptions(o => o.DeviceType = "cisco_ios"),
			transport: TransportDescriptor.ForTelnetLike());

		// Act
		DeviceCommandResultV2 result = await steps.SendCommandV2Async(new DeviceCommandRequestV2("show version") { Connection = new DeviceConnectionOverrideV2(TestHarness.HOST, 23, "cisco_ios") }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.IsSuccess());
		DeviceTarget sent = Assert.Single(client.Commands).Target;
		Assert.Equal(TestHarness.HOST, sent.Host);
		Assert.Null(sent.Port);
		Assert.Null(sent.DeviceType);
	}


	/// <summary>
	/// Verifies that the default port the protocol option sets is the port a request is compared with: the descriptor of the domain carries the port of <c>DefaultPort</c> of the protocol options, so a request that names it is no
	/// override, and a request that names the constant of the protocol is one.
	/// </summary>
	[Fact]
	public void ResolveTarget_OverrideDisabled_ComparesThePortWithTheConfiguredDefaultPortOfTheProtocol()
	{
		// Arrange
		NetTillerOptions core = TestHarness.CoreOptions();
		NetTillerStepOptions options = TestHarness.StepOptions(o => o.AllowRequestConnectionOverride = false);
		TransportDescriptor configured = TransportDescriptor.ForSshLike() with { DefaultPort = 2222 };

		// Act
		DeviceTarget matching = Resolve(new DeviceConnectionOverrideV2(Port: 2222), options, core, configured);

		// Assert
		Assert.Null(matching.Port);
		AssertFailure(DeviceErrorCodes.UNSUPPORTED, () => Resolve(new DeviceConnectionOverrideV2(Port: 22), options, core, configured));
	}

	/// <summary>
	/// Verifies that <see cref="NetTillerOptions.Port"/> still wins over the default port of the protocol: a request is compared with the port of the options when it is set.
	/// </summary>
	[Fact]
	public void ResolveTarget_OverrideDisabled_ThePortOfTheOptionsWinsOverTheDefaultPortOfTheProtocol()
	{
		// Arrange
		NetTillerOptions core = TestHarness.CoreOptions(o => o.Port = 2200);
		NetTillerStepOptions options = TestHarness.StepOptions(o => o.AllowRequestConnectionOverride = false);
		TransportDescriptor configured = TransportDescriptor.ForSshLike() with { DefaultPort = 2222 };

		// Act
		DeviceTarget matching = Resolve(new DeviceConnectionOverrideV2(Port: 2200), options, core, configured);

		// Assert
		Assert.Null(matching.Port);
		AssertFailure(DeviceErrorCodes.UNSUPPORTED, () => Resolve(new DeviceConnectionOverrideV2(Port: 2222), options, core, configured));
	}

	/// <summary>
	/// Verifies that a protocol without a default port gives a request nothing to match when no port is configured: any port the request names is an override, so it is refused while overrides are disabled and carried
	/// to Core when they are allowed, and the port of the options is matched as usual.
	/// </summary>
	[Fact]
	public void ResolveTarget_WithAProtocolWithoutADefaultPort_TreatsAnyRequestedPortAsAnOverride()
	{
		// Arrange
		NetTillerOptions core = TestHarness.CoreOptions();
		NetTillerStepOptions disabled = TestHarness.StepOptions(o => o.AllowRequestConnectionOverride = false);
		TransportDescriptor custom = TransportDescriptor.ForCustom("acme-link");

		// Act
		DeviceTarget carried = Resolve(new DeviceConnectionOverrideV2(Port: 22), TestHarness.StepOptions(), core, custom);
		DeviceTarget matched = Resolve(new DeviceConnectionOverrideV2(Port: 2200), disabled, TestHarness.CoreOptions(o => o.Port = 2200), custom);

		// Assert
		Assert.Equal(22, carried.Port);
		Assert.Null(matched.Port);
		AssertFailure(DeviceErrorCodes.UNSUPPORTED, () => Resolve(new DeviceConnectionOverrideV2(Port: 22), disabled, core, custom));
	}

	/// <summary>
	/// Verifies that a credential domain without a session protocol gives a request nothing to match either, and that the layer does not assume SSH: the port 22 is an override like any other port.
	/// </summary>
	[Fact]
	public void ResolveTarget_WithoutAProtocol_DoesNotAssumeTheSshDefault()
	{
		// Arrange
		NetTillerOptions core = TestHarness.CoreOptions();
		NetTillerStepOptions disabled = TestHarness.StepOptions(o => o.AllowRequestConnectionOverride = false);
		DeviceConnectionOverrideV2 connection = new(Port: 22);

		// Act
		DeviceTarget carried = NetTillerRequestPolicy.ResolveTarget(connection, TestHarness.StepOptions(), core, TestHarness.EndpointsWithoutProtocol(core));

		// Assert
		Assert.Equal(22, carried.Port);
		AssertFailure(DeviceErrorCodes.UNSUPPORTED, () => NetTillerRequestPolicy.ResolveTarget(connection, disabled, core, TestHarness.EndpointsWithoutProtocol(core)));
		AssertFailure(DeviceErrorCodes.UNSUPPORTED, () => NetTillerRequestPolicy.ResolveTarget(connection, disabled, core, null));
	}

	/// <summary>
	/// Verifies that the policy asks the endpoint resolver for the port of the configured target, which names no host, port or device type so that the options of the domain supply them, and believes the answer: a request that
	/// names the port the resolver answers is no override, and a request that names the SSH default is one.
	/// </summary>
	[Fact]
	public void ResolveTarget_AsksTheEndpointResolverForTheConfiguredTarget()
	{
		// Arrange
		FixedEndpoints endpoints = new(4242);
		NetTillerStepOptions options = TestHarness.StepOptions(o => o.AllowRequestConnectionOverride = false);
		NetTillerOptions core = TestHarness.CoreOptions();

		// Act
		DeviceTarget matching = NetTillerRequestPolicy.ResolveTarget(new DeviceConnectionOverrideV2(Port: 4242), options, core, endpoints);

		// Assert
		Assert.Null(matching.Port);
		AssertFailure(DeviceErrorCodes.UNSUPPORTED, () => NetTillerRequestPolicy.ResolveTarget(new DeviceConnectionOverrideV2(Port: 22), options, core, endpoints));
		DeviceTarget asked = endpoints.Asked[0];
		Assert.Equal(string.Empty, asked.Host);
		Assert.Null(asked.Port);
		Assert.Null(asked.DeviceType);
	}

	/// <summary>
	/// Verifies that the resolver is not asked when the request names no port: there is nothing to compare.
	/// </summary>
	[Fact]
	public void ResolveTarget_WithoutARequestedPort_DoesNotAskTheEndpointResolver()
	{
		// Arrange
		FixedEndpoints endpoints = new(4242);

		// Act
		DeviceTarget target = NetTillerRequestPolicy.ResolveTarget(new DeviceConnectionOverrideV2(TestHarness.HOST), TestHarness.StepOptions(), TestHarness.CoreOptions(), endpoints);

		// Assert
		Assert.Null(target.Port);
		Assert.Empty(endpoints.Asked);
	}

	private sealed class FixedEndpoints(int port) : IDeviceEndpointResolver
	{
		public List<DeviceTarget> Asked { get; } = [];

		public bool TryResolve(DeviceTarget target, [NotNullWhen(true)] out DeviceEndpoint? endpoint)
		{
			Asked.Add(target);
			endpoint = new DeviceEndpoint(TestHarness.HOST, port);
			return true;
		}
	}
	#endregion
}
