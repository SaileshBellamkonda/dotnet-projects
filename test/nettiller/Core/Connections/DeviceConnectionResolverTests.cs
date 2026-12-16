// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of <see cref="DeviceConnectionResolver"/>: where a call goes, which credentials it uses, and that a problem is reported with fixed text before anything is opened.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class DeviceConnectionResolverTests : IDisposable
{
	private const string OPTIONS_PASSWORD = "options-p4ss";

	private const string TARGET_PASSWORD = "target-p4ss";

	private const string PROVIDER_PASSWORD = "provider-p4ss";

	private static readonly DeviceDriverRegistry _registry = MultiProtocolLinux.Registry();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private readonly TelemetryMeterFactory _meters = new();

	private readonly ManualTimeProvider _time = new();

	/// <inheritdoc/>
	public void Dispose() => _meters.Dispose();

	private static NetTillerOptions Options(Action<NetTillerOptions>? configure = null)
	{
		NetTillerOptions options = new() { Host = "default.example.com", DeviceType = "linux", Username = "options-user", Password = OPTIONS_PASSWORD };
		configure?.Invoke(options);
		return options;
	}

	private DeviceConnectionResolver Resolver(NetTillerOptions options, IDeviceCredentialProvider? provider = null, ICliOutputParser? parser = null, TransportDescriptor? transport = null) =>
		new(options, _registry, provider, _time, logger: null, parser, new NetTillerTelemetry(_meters, _time), transport: transport ?? TransportDescriptor.ForSshLike());

	private static async Task<DeviceConnectionOptions> ConnectionAsync(DeviceConnectionResolver resolver, DeviceTarget target) =>
		await resolver.ResolveConnectionAsync(resolver.ResolveTarget(target), target, Ct);

	#region ResolveTarget

	/// <summary>
	/// Verifies that the host, port and device type of the target win over the defaults of the options, and that the endpoint is the identity.
	/// </summary>
	[Fact]
	public void ResolveTarget_PrefersTheTargetOverTheOptions()
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(Options(static o => o.Port = 2200));

		// Act
		ResolvedDevice device = resolver.ResolveTarget(new DeviceTarget("  target.example.com ", Port: 2222, DeviceType: " linux "));

		// Assert
		Assert.Equal("target.example.com", device.Host);
		Assert.Equal(2222, device.Port);
		Assert.Equal("linux", device.DeviceType);
		Assert.Equal("ssh", device.TransportName);
		Assert.Null(device.DeviceKey);
		Assert.Equal("target.example.com:2222", device.Identity);
	}

	/// <summary>
	/// Verifies that a blank host, port or device type of the target falls back to the options.
	/// </summary>
	[Fact]
	public void ResolveTarget_FallsBackToTheOptions()
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(Options(static o => o.Port = 2200));

		// Act
		ResolvedDevice device = resolver.ResolveTarget(new DeviceTarget("   "));

		// Assert
		Assert.Equal("default.example.com", device.Host);
		Assert.Equal(2200, device.Port);
		Assert.Equal("linux", device.DeviceType);
		Assert.Equal("default.example.com:2200", device.Identity);
	}

	/// <summary>
	/// Verifies that without a port anywhere the default is the one that the descriptor of the session protocol of the credential domain declares, and that the transport is the one of the protocol of the domain.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="telnet">Whether the credential domain selected the Telnet-like protocol; otherwise the SSH-like one.</param>
	/// <param name="expectedPort">The default port.</param>
	/// <param name="expectedTransport">The transport name.</param>
	[Theory]
	[InlineData("linux", false, 22, "ssh")]
	[InlineData("cisco_ios", false, 22, "ssh")]
	[InlineData("cisco_ios", true, 23, "telnet")]
	public void ResolveTarget_WithoutAPort_UsesTheDefaultPortOfTheDescriptor(string deviceType, bool telnet, int expectedPort, string expectedTransport)
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(Options(), transport: telnet ? TransportDescriptor.ForTelnetLike() : TransportDescriptor.ForSshLike());

		// Act
		ResolvedDevice device = resolver.ResolveTarget(new DeviceTarget("h.example.com", DeviceType: deviceType));

		// Assert
		Assert.Equal(expectedPort, device.Port);
		Assert.Equal(expectedTransport, device.TransportName);
	}

	/// <summary>
	/// Verifies that a port outside 1-65535 is refused with a message that carries the number and nothing else.
	/// </summary>
	/// <param name="port">The port.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	[InlineData(65536)]
	public void ResolveTarget_WithAPortOutOfRange_Throws(int port)
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(Options());

		// Act
		DeviceConnectionException failure = Assert.Throws<DeviceConnectionException>(() => resolver.ResolveTarget(new DeviceTarget("h.example.com", Port: port)));

		// Assert
		Assert.Equal($"The device port {port} is out of range (1-65535).", failure.Message);
	}

	/// <summary>
	/// Verifies that the bounds of the port range are accepted.
	/// </summary>
	/// <param name="port">The port.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(65535)]
	public void ResolveTarget_AcceptsTheBoundsOfThePortRange(int port)
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(Options());

		// Act and Assert
		Assert.Equal(port, resolver.ResolveTarget(new DeviceTarget("h.example.com", Port: port)).Port);
	}

	/// <summary>
	/// Verifies that a call without any host is refused.
	/// </summary>
	[Fact]
	public void ResolveTarget_WithoutAHost_Throws()
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(Options(static o => o.Host = null));

		// Act
		DeviceConnectionException failure = Assert.Throws<DeviceConnectionException>(() => resolver.ResolveTarget(new DeviceTarget(" ")));

		// Assert
		Assert.Contains("host is not configured", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a call without any device type is refused.
	/// </summary>
	[Fact]
	public void ResolveTarget_WithoutADeviceType_Throws()
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(Options(static o => o.DeviceType = null));

		// Act
		DeviceUnsupportedException failure = Assert.Throws<DeviceUnsupportedException>(() => resolver.ResolveTarget(new DeviceTarget("h.example.com")));

		// Assert
		Assert.Contains("device type is not configured", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a device type the registry does not know is refused, and that the message points at the registry.
	/// </summary>
	[Fact]
	public void ResolveTarget_WithAnUnregisteredDeviceType_Throws()
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(Options());

		// Act
		DeviceUnsupportedException failure = Assert.Throws<DeviceUnsupportedException>(() => resolver.ResolveTarget(new DeviceTarget("h.example.com", DeviceType: "no_such_os")));

		// Assert
		Assert.Contains("Unsupported device type 'no_such_os'", failure.Message, StringComparison.Ordinal);
		Assert.Contains(nameof(DeviceDriverRegistry.DeviceTypes), failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the device key is the identity when the target has one, trimmed, and that two addresses with one key are one device.
	/// </summary>
	[Fact]
	public void ResolveTarget_WithADeviceKey_UsesItAsTheIdentity()
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(Options());

		// Act
		ResolvedDevice first = resolver.ResolveTarget(new DeviceTarget("10.0.0.1", DeviceKey: " cmdb-17 "));
		ResolvedDevice second = resolver.ResolveTarget(new DeviceTarget("10.0.0.2", DeviceKey: "cmdb-17"));

		// Assert
		Assert.Equal("cmdb-17", first.DeviceKey);
		Assert.Equal("cmdb-17", first.Identity);
		Assert.Equal(first.Identity, second.Identity);
	}

	/// <summary>
	/// Verifies that a blank device key is refused rather than ignored, so a typo cannot silently drop the shared limit.
	/// </summary>
	[Fact]
	public void ResolveTarget_WithABlankDeviceKey_Throws()
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(Options());

		// Act and Assert
		_ = Assert.Throws<ArgumentException>(() => resolver.ResolveTarget(new DeviceTarget("h.example.com", DeviceKey: "  ")));
	}

	/// <summary>
	/// Verifies that the argument is checked.
	/// </summary>
	[Fact]
	public void ResolveTarget_WithoutATarget_Throws()
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(Options());

		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(() => resolver.ResolveTarget(null!));
	}

	#endregion

	#region Abandoned close

	/// <summary>
	/// Verifies that the callback the session gets counts an abandoned close with the bounded device type as its only tag.
	/// </summary>
	[Fact]
	public async Task ResolveConnectionAsync_TheAbandonedCloseCallback_CountsTheDeviceType()
	{
		// Arrange
		using MeterObservation observation = MeterObservation.Of(_meters);
		DeviceConnectionResolver resolver = Resolver(Options());
		DeviceConnectionOptions connection = await ConnectionAsync(resolver, new DeviceTarget("h.example.com"));

		// Act
		connection.OnSessionCloseAbandoned!("Linux");

		// Assert
		ObservedMeasurement counted = Assert.Single(observation.Of("nettiller.session.dispose.abandoned"));
		Assert.Equal(1, counted.Value);
		Assert.Equal(["device.type"], counted.Tags.Keys);
		Assert.Equal("linux", counted.Tags["device.type"]);
	}

	#endregion

	private sealed class NoParser : ICliOutputParser
	{
		public ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default) =>
			new(ParseStatus.TemplateNotFound, []);
	}

	private sealed class TokenProvider : IDeviceCredentialProvider
	{
		public CancellationToken Seen { get; private set; }

		public ValueTask<DeviceCredentials?> GetCredentialsAsync(DeviceTarget target, CancellationToken cancellationToken = default)
		{
			Seen = cancellationToken;
			return ValueTask.FromResult<DeviceCredentials?>(null);
		}
	}
}
