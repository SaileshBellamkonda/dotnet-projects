// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of <see cref="IDeviceEndpointResolver"/> as <see cref="DeviceConnectionResolver"/> implements it: the endpoint of a target is decided by the one port rule of the resolver (the port of the target, the port of the options, the
/// default port of the descriptor of the protocol of the credential domain), and never by the device type or the driver.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceConnectionResolverEndpointTests : IDisposable
{
	private static readonly DeviceTarget _portless = new("device.example.com", DeviceType: "linux");

	private readonly TelemetryMeterFactory _meters = new();

	private readonly ManualTimeProvider _time = new();

	/// <inheritdoc/>
	public void Dispose() => _meters.Dispose();

	private DeviceConnectionResolver Resolver(TransportDescriptor? transport, int? optionsPort = null, string? optionsHost = null) =>
		new(
			new NetTillerOptions { Host = optionsHost, DeviceType = "linux", Username = "options-user", Password = "options-p4ss", Port = optionsPort },
			MultiProtocolLinux.Registry(),
			credentialProvider: null,
			_time,
			logger: null,
			outputParser: null,
			new NetTillerTelemetry(_meters, _time),
			transport: transport);

	/// <summary>
	/// Verifies that the port of the target wins over the port of the options, which wins over the default port of the descriptor, and that the host is the one of the target.
	/// </summary>
	/// <param name="targetPort">The port of the target, or zero for none.</param>
	/// <param name="optionsPort">The port of the options, or zero for none.</param>
	/// <param name="expected">The port of the endpoint.</param>
	[Theory]
	[InlineData(2222, 0, 2222)]
	[InlineData(2222, 3333, 2222)]
	[InlineData(0, 3333, 3333)]
	[InlineData(0, 0, 4000)]
	public void TryResolve_AppliesThePrecedenceOfTheTargetTheOptionsAndTheDescriptor(int targetPort, int optionsPort, int expected)
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(TransportDescriptor.ForCustom(CustomTransport.NAME) with { DefaultPort = 4000 }, optionsPort == 0 ? null : optionsPort);
		DeviceTarget target = _portless with { Port = targetPort == 0 ? null : targetPort };

		// Act
		bool resolved = resolver.TryResolve(target, out DeviceEndpoint? endpoint);

		// Assert
		Assert.True(resolved);
		Assert.NotNull(endpoint);
		Assert.Equal(new DeviceEndpoint("device.example.com", expected), endpoint);
	}

	/// <summary>
	/// Verifies that a target without a port gets the default port of the descriptor of the protocol of the credential domain, whatever the device type names.
	/// </summary>
	/// <param name="deviceType">The device type of the target.</param>
	/// <param name="telnet">Whether the credential domain selected the Telnet-like protocol.</param>
	/// <param name="expected">The default port of the protocol.</param>
	[Theory]
	[InlineData("linux", false, 22)]
	[InlineData("linux", true, 23)]
	[InlineData("cisco_ios", false, 22)]
	[InlineData("cisco_ios", true, 23)]
	public void TryResolve_WithoutAPort_FollowsTheDescriptorOfTheDomain(string deviceType, bool telnet, int expected)
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(telnet ? TransportDescriptor.ForTelnetLike() : TransportDescriptor.ForSshLike());

		// Act
		bool resolved = resolver.TryResolve(_portless with { DeviceType = deviceType }, out DeviceEndpoint? endpoint);

		// Assert
		Assert.True(resolved);
		Assert.Equal(expected, endpoint?.Port);
	}

	/// <summary>
	/// Verifies that a protocol without a default port leaves the endpoint unresolved when no port is given, and that the port of the options resolves it.
	/// </summary>
	[Fact]
	public void TryResolve_WithoutAPortAndWithoutADefaultPort_IsNotResolved_UntilThePortIsConfigured()
	{
		// Arrange
		TransportDescriptor custom = TransportDescriptor.ForCustom(CustomTransport.NAME);

		// Act
		bool without = Resolver(custom).TryResolve(_portless, out DeviceEndpoint? missing);
		bool configured = Resolver(custom, optionsPort: 3333).TryResolve(_portless, out DeviceEndpoint? found);

		// Assert
		Assert.False(without);
		Assert.Null(missing);
		Assert.True(configured);
		Assert.Equal(3333, found?.Port);
	}

	/// <summary>
	/// Verifies that a credential domain that selected no protocol has no default port, and that a port the target or the options name still resolves.
	/// </summary>
	[Fact]
	public void TryResolve_WithoutAProtocol_ResolvesOnlyAPortThatIsNamed()
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(transport: null);

		// Act
		bool unnamed = resolver.TryResolve(_portless, out DeviceEndpoint? missing);
		bool named = resolver.TryResolve(_portless with { Port = 2222 }, out DeviceEndpoint? found);

		// Assert
		Assert.False(unnamed);
		Assert.Null(missing);
		Assert.True(named);
		Assert.Equal(2222, found?.Port);
	}

	/// <summary>
	/// Verifies that the host is the trimmed host of the target, else the trimmed host of the options, and that an endpoint without a host is not resolved.
	/// </summary>
	[Fact]
	public void TryResolve_TakesTheHostFromTheTargetThenFromTheOptions()
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(TransportDescriptor.ForSshLike(), optionsHost: "  options.example.com ");

		// Act
		bool named = resolver.TryResolve(new DeviceTarget("  device.example.com  "), out DeviceEndpoint? fromTarget);
		bool blank = resolver.TryResolve(new DeviceTarget(string.Empty), out DeviceEndpoint? fromOptions);
		bool none = Resolver(TransportDescriptor.ForSshLike()).TryResolve(new DeviceTarget(" "), out DeviceEndpoint? missing);

		// Assert
		Assert.True(named);
		Assert.Equal(new DeviceEndpoint("device.example.com", 22), fromTarget);
		Assert.True(blank);
		Assert.Equal(new DeviceEndpoint("options.example.com", 22), fromOptions);
		Assert.False(none);
		Assert.Null(missing);
	}

	/// <summary>
	/// Verifies that a port outside 1 to 65535, whichever source it comes from, leaves the endpoint unresolved instead of throwing.
	/// </summary>
	/// <param name="targetPort">The port of the target, or zero for none.</param>
	/// <param name="optionsPort">The port of the options, or zero for none.</param>
	[Theory]
	[InlineData(0, -1)]
	[InlineData(65536, 0)]
	[InlineData(-5, 0)]
	[InlineData(0, 70000)]
	public void TryResolve_WithAPortOutOfRange_IsNotResolved(int targetPort, int optionsPort)
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(TransportDescriptor.ForSshLike(), optionsPort == 0 ? null : optionsPort);
		DeviceTarget target = _portless with { Port = targetPort == 0 ? null : targetPort };

		// Act
		bool resolved = resolver.TryResolve(target, out DeviceEndpoint? endpoint);

		// Assert
		Assert.False(resolved);
		Assert.Null(endpoint);
	}

	/// <summary>
	/// Verifies that the endpoint does not depend on the device type or on the driver: a device type that is missing, that is not registered, or that the protocol of the domain does not serve has the same endpoint.
	/// </summary>
	/// <param name="deviceType">The device type of the target, or <see langword="null"/> for none.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("not_a_registered_type")]
	[InlineData("cisco_ios_ssh")]
	[InlineData(CustomTransport.KEY)]
	public void TryResolve_DoesNotJudgeTheDeviceType(string? deviceType)
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(TransportDescriptor.ForSshLike());

		// Act
		bool resolved = resolver.TryResolve(_portless with { DeviceType = deviceType }, out DeviceEndpoint? endpoint);

		// Assert
		Assert.True(resolved);
		Assert.Equal(new DeviceEndpoint("device.example.com", 22), endpoint);
	}

	/// <summary>
	/// Verifies that the endpoint and <see cref="DeviceConnectionResolver.ResolveTarget"/> apply one rule: whatever port a target resolves to, the endpoint reports the same.
	/// </summary>
	/// <param name="targetPort">The port of the target, or zero for none.</param>
	/// <param name="optionsPort">The port of the options, or zero for none.</param>
	/// <param name="telnet">Whether the credential domain selected the Telnet-like protocol.</param>
	[Theory]
	[InlineData(0, 0, false)]
	[InlineData(0, 0, true)]
	[InlineData(0, 2200, true)]
	[InlineData(830, 2200, false)]
	public void TryResolve_ReportsThePortThatResolveTargetUses(int targetPort, int optionsPort, bool telnet)
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(telnet ? TransportDescriptor.ForTelnetLike() : TransportDescriptor.ForSshLike(), optionsPort == 0 ? null : optionsPort);
		DeviceTarget target = _portless with { Port = targetPort == 0 ? null : targetPort };

		// Act
		ResolvedDevice device = resolver.ResolveTarget(target);
		bool resolved = resolver.TryResolve(target, out DeviceEndpoint? endpoint);

		// Assert
		Assert.True(resolved);
		Assert.Equal(device.Port, endpoint?.Port);
		Assert.Equal(device.Host, endpoint?.Host);
	}

	/// <summary>
	/// Verifies that a missing target is refused.
	/// </summary>
	[Fact]
	public void TryResolve_WithANullTarget_Throws()
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(TransportDescriptor.ForSshLike());

		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(() => resolver.TryResolve(null!, out _));
	}
}
