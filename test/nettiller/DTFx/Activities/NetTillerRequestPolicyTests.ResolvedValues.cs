// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Activities.Internal;

namespace GoldBull.NetTiller.DTFx.Activities;

public sealed partial class NetTillerRequestPolicyTests
{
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
		NetTillerActivityOptions options = TestHarness.ActivityOptions(o => o.AllowRequestConnectionOverride = false);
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
		NetTillerActivityOptions options = TestHarness.ActivityOptions(o => o.AllowRequestConnectionOverride = false);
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
		NetTillerActivityOptions options = TestHarness.ActivityOptions();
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
	/// Verifies that the executor resolves targets and ports with the protocol of the credential domain it was created with, so the activities take every decision about a port from one descriptor.
	/// </summary>
	[Fact]
	public void ExecutorResolveTarget_UsesTheProtocolOfTheExecutor()
	{
		// Arrange
		NetTillerOptions core = TestHarness.CoreOptions(o => o.DeviceType = "cisco_ios");
		NetTillerActivityOptions options = TestHarness.ActivityOptions(o => o.AllowRequestConnectionOverride = false);
		NetTillerActivityExecutor telnet = TestHarness.Executor(options, core, transport: TransportDescriptor.ForTelnetLike());
		NetTillerActivityExecutor withoutProtocol = TestHarness.Executor(options, core, endpoints: TestHarness.EndpointsWithoutProtocol(core));
		DeviceConnectionOverrideV2 connection = new(TestHarness.HOST, 23, "cisco_ios");

		// Act
		DeviceTarget target = telnet.ResolveTarget(connection);

		// Assert
		Assert.Equal(23, telnet.ReportedPort(target));
		Assert.Equal(0, withoutProtocol.ReportedPort(target));
		AssertFailure(DeviceErrorCodes.UNSUPPORTED, () => withoutProtocol.ResolveTarget(connection));
	}

	/// <summary>
	/// Verifies the whole path: an activity of a worker in a Telnet domain accepts the request that names the Telnet default while overrides are
	/// disabled, and the client is addressed with the configured values.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_OverrideDisabled_AcceptsTheTelnetDefaultOfTheDomain()
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerCommandActivities activities = TestHarness.Commands(
			client,
			activityOptions: TestHarness.ActivityOptions(o => o.AllowRequestConnectionOverride = false),
			coreOptions: TestHarness.CoreOptions(o => o.DeviceType = "cisco_ios"),
			transport: TransportDescriptor.ForTelnetLike());

		// Act
		DeviceCommandResultV2 result = await activities.SendCommandV2Async(new DeviceCommandRequestV2("show version") { Connection = new DeviceConnectionOverrideV2(TestHarness.HOST, 23, "cisco_ios") }).ConfigureAwait(true);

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
		NetTillerActivityOptions options = TestHarness.ActivityOptions(o => o.AllowRequestConnectionOverride = false);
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
		NetTillerActivityOptions options = TestHarness.ActivityOptions(o => o.AllowRequestConnectionOverride = false);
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
		NetTillerActivityOptions disabled = TestHarness.ActivityOptions(o => o.AllowRequestConnectionOverride = false);
		TransportDescriptor custom = TransportDescriptor.ForCustom("acme-link");

		// Act
		DeviceTarget carried = Resolve(new DeviceConnectionOverrideV2(Port: 22), TestHarness.ActivityOptions(), core, custom);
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
		NetTillerActivityOptions disabled = TestHarness.ActivityOptions(o => o.AllowRequestConnectionOverride = false);
		DeviceConnectionOverrideV2 connection = new(Port: 22);

		// Act
		DeviceTarget carried = NetTillerRequestPolicy.ResolveTarget(connection, TestHarness.ActivityOptions(), core, TestHarness.EndpointsWithoutProtocol(core));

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
		NetTillerActivityOptions options = TestHarness.ActivityOptions(o => o.AllowRequestConnectionOverride = false);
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
		DeviceTarget target = NetTillerRequestPolicy.ResolveTarget(new DeviceConnectionOverrideV2(TestHarness.HOST), TestHarness.ActivityOptions(), TestHarness.CoreOptions(), endpoints);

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
