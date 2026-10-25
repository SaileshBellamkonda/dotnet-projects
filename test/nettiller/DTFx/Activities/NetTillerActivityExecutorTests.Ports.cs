// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Activities.Internal;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// The port the executor reports: the one the endpoint resolver of the credential domain resolves, and zero when it resolves none.
/// </summary>
public sealed partial class NetTillerActivityExecutorTests
{
	/// <summary>
	/// Verifies that <see cref="NetTillerActivityExecutor.ReportedPort"/> is the port the endpoint resolver of the credential domain resolves for the target &#8212; the default port of the session protocol
	/// of the domain when neither the target nor <see cref="NetTillerOptions.Port"/> names one, whatever device type the target names &#8212; so that the value the executor reports (for example in
	/// <c>DeviceProbeResultV2.Port</c>) matches the port Core itself connects on.
	/// </summary>
	[Fact]
	public void ReportedPort_WithNoConfiguredPort_IsTheDefaultOfTheProtocolOfTheDomain()
	{
		// Arrange
		NetTillerOptions core = TestHarness.CoreOptions(o => o.DeviceType = "cisco_ios");
		NetTillerActivityExecutor ssh = TestHarness.Executor(coreOptions: core, transport: TransportDescriptor.ForSshLike());
		NetTillerActivityExecutor telnet = TestHarness.Executor(coreOptions: core, transport: TransportDescriptor.ForTelnetLike());
		NetTillerActivityExecutor configured = TestHarness.Executor(coreOptions: core, transport: TransportDescriptor.ForSshLike() with { DefaultPort = 2222 });
		NetTillerActivityExecutor ordinary = TestHarness.Executor(coreOptions: core);

		// Act and Assert
		Assert.Equal(22, ssh.ReportedPort(new DeviceTarget("h")));
		Assert.Equal(23, telnet.ReportedPort(new DeviceTarget("h")));
		Assert.Equal(23, telnet.ReportedPort(new DeviceTarget("h", DeviceType: "juniper_junos")));
		Assert.Equal(2222, configured.ReportedPort(new DeviceTarget("h")));
		Assert.Equal(22, ordinary.ReportedPort(new DeviceTarget("h")));
	}

	/// <summary>
	/// Verifies that a port the target or <see cref="NetTillerOptions.Port"/> names wins over the default port of the protocol, in that order.
	/// </summary>
	[Fact]
	public void ReportedPort_PrefersThePortOfTheTargetThenThePortOfTheOptions()
	{
		// Arrange
		NetTillerActivityExecutor withOptionsPort = TestHarness.Executor(coreOptions: TestHarness.CoreOptions(o => o.Port = 2200), transport: TransportDescriptor.ForTelnetLike());

		// Act and Assert
		Assert.Equal(830, withOptionsPort.ReportedPort(new DeviceTarget("h", 830)));
		Assert.Equal(2200, withOptionsPort.ReportedPort(new DeviceTarget("h")));
	}

	/// <summary>
	/// Verifies that a port nobody names and no protocol supplies is reported as zero, the value of an unresolved port in the failure results, and not as the SSH default.
	/// </summary>
	[Fact]
	public void ReportedPort_WhenThePortIsNotResolved_IsZero()
	{
		// Arrange
		NetTillerOptions core = TestHarness.CoreOptions();
		NetTillerActivityExecutor withoutDefault = TestHarness.Executor(coreOptions: core, transport: TransportDescriptor.ForCustom("acme-link"));
		NetTillerActivityExecutor withoutProtocol = TestHarness.Executor(coreOptions: core, endpoints: TestHarness.EndpointsWithoutProtocol(core));
		NetTillerActivityExecutor withoutResolver = new(TestHarness.ActivityOptions(), core, registry: AllDrivers.Registry);

		// Act and Assert
		Assert.Equal(0, withoutDefault.ReportedPort(new DeviceTarget("h")));
		Assert.Equal(0, withoutProtocol.ReportedPort(new DeviceTarget("h")));
		Assert.Equal(0, withoutResolver.ReportedPort(new DeviceTarget("h")));
		Assert.Equal(830, withoutDefault.ReportedPort(new DeviceTarget("h", 830)));
	}

	/// <summary>
	/// Verifies that the executor takes the port from the resolver it was given, and from nothing else: a resolver that answers a port no protocol declares is believed.
	/// </summary>
	[Fact]
	public void ReportedPort_AsksTheEndpointResolver()
	{
		// Arrange
		RecordingEndpoints endpoints = new(4242);
		NetTillerActivityExecutor executor = TestHarness.Executor(endpoints: endpoints);
		DeviceTarget target = new("h", DeviceType: "linux");

		// Act
		int port = executor.ReportedPort(target);

		// Assert
		Assert.Equal(4242, port);
		Assert.Same(target, Assert.Single(endpoints.Asked));
	}

	private sealed class RecordingEndpoints(int? port) : IDeviceEndpointResolver
	{
		public List<DeviceTarget> Asked { get; } = [];

		public bool TryResolve(DeviceTarget target, [NotNullWhen(true)] out DeviceEndpoint? endpoint)
		{
			Asked.Add(target);
			endpoint = port is { } value ? new DeviceEndpoint(target.Host, value) : null;
			return endpoint is not null;
		}
	}
}
