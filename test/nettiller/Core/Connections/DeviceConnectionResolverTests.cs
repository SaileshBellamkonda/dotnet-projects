// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of <see cref="DeviceConnectionResolver"/>: where a call goes, which credentials it uses, and that a problem is reported with fixed text before anything is opened.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceConnectionResolverTests : IDisposable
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

	#region ResolveConnectionAsync credentials

	/// <summary>
	/// Verifies that the options supply the credentials when there is no target credential and no provider, and that the session options carry the limits of the domain.
	/// </summary>
	[Fact]
	public async Task ResolveConnectionAsync_UsesTheOptions_AndCarriesTheLimitsOfTheDomain()
	{
		// Arrange
		NetTillerOptions options = Options(o =>
		{
			o.Username = "  options-user  ";
			o.PrivilegedModeSecret = "options-secret";
			o.ConnectionTimeout = TimeSpan.FromSeconds(7);
			o.SessionCloseTimeout = TimeSpan.FromSeconds(8);
			o.ReadTimeout = TimeSpan.FromSeconds(9);
			o.ConfigReadTimeout = TimeSpan.FromSeconds(11);
			o.MaxBufferedOutputLength = 12345;
		});
		DeviceConnectionResolver resolver = Resolver(options);

		// Act
		DeviceConnectionOptions connection = await ConnectionAsync(resolver, new DeviceTarget("target.example.com", Port: 2222));

		// Assert
		Assert.Equal("target.example.com", connection.Host);
		Assert.Equal(2222, connection.Port);
		Assert.Equal("linux", connection.DeviceType);
		Assert.Equal("options-user", connection.Username);
		Assert.Equal(OPTIONS_PASSWORD, connection.Password);
		Assert.Equal("options-secret", connection.PrivilegedModeSecret);
		Assert.Equal(TimeSpan.FromSeconds(7), connection.ConnectionTimeout);
		Assert.Equal(TimeSpan.FromSeconds(8), connection.SessionCloseTimeout);
		Assert.Equal(TimeSpan.FromSeconds(9), connection.ReadTimeout);
		Assert.Equal(TimeSpan.FromSeconds(11), connection.ConfigReadTimeout);
		Assert.Equal(12345, connection.MaxBufferedOutputLength);
		Assert.Same(_time, connection.TimeProvider);
		Assert.Same(_registry, connection.DriverRegistry);
		Assert.NotNull(connection.OnSessionCloseAbandoned);
	}

	/// <summary>
	/// Verifies that the output parser of the domain reaches the session.
	/// </summary>
	[Fact]
	public async Task ResolveConnectionAsync_PassesTheOutputParser()
	{
		// Arrange
		ICliOutputParser parser = new NoParser();
		DeviceConnectionResolver resolver = Resolver(Options(), parser: parser);

		// Act
		DeviceConnectionOptions connection = await ConnectionAsync(resolver, new DeviceTarget("h.example.com"));

		// Assert
		Assert.Same(parser, connection.OutputParser);
	}

	/// <summary>
	/// Verifies that the credentials of the target replace the options entirely: the user name of one source is never combined with the password, key or secret of another.
	/// </summary>
	[Fact]
	public async Task ResolveConnectionAsync_TargetCredentialsReplaceTheOptionsEntirely()
	{
		// Arrange
		NetTillerOptions options = Options(static o =>
		{
			o.PrivilegedModeSecret = "options-secret";
			o.PrivateKey = "options-key";
			o.PrivateKeyPath = "/keys/options";
			o.PrivateKeyPassphrase = "options-passphrase";
		});
		DeviceConnectionResolver resolver = Resolver(options);
		DeviceTarget target = new("h.example.com", Credentials: new DeviceCredentials(Username: "target-user", Password: TARGET_PASSWORD));

		// Act
		DeviceConnectionOptions connection = await ConnectionAsync(resolver, target);

		// Assert
		Assert.Equal("target-user", connection.Username);
		Assert.Equal(TARGET_PASSWORD, connection.Password);
		Assert.Null(connection.PrivilegedModeSecret);
		Assert.Null(connection.PrivateKey);
		Assert.Null(connection.PrivateKeyPath);
		Assert.Null(connection.PrivateKeyPassphrase);
	}

	/// <summary>
	/// Verifies that a target without a password keeps the options' password out: a user name with no secret of its own fails rather than borrowing the password of another source.
	/// </summary>
	[Fact]
	public async Task ResolveConnectionAsync_TargetUserNameAlone_DoesNotBorrowThePasswordOfTheOptions()
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(Options());
		DeviceTarget target = new("h.example.com", Credentials: new DeviceCredentials(Username: "target-user"));

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => ConnectionAsync(resolver, target));

		// Assert
		Assert.Contains("authentication is not configured", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(OPTIONS_PASSWORD, failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a private key path of the options is never combined with the credentials of another source, but the key text of that source is used.
	/// </summary>
	[Fact]
	public async Task ResolveConnectionAsync_PrivateKeyOfTheTarget_IsUsedAndThePathOfTheOptionsIsNot()
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(Options(static o => o.PrivateKeyPath = "/keys/options"));
		DeviceTarget target = new("h.example.com", Credentials: new DeviceCredentials("target-user", PrivateKey: "target-key", PrivateKeyPassphrase: "target-pass"));

		// Act
		DeviceConnectionOptions connection = await ConnectionAsync(resolver, target);

		// Assert
		Assert.Equal("target-key", connection.PrivateKey);
		Assert.Equal("target-pass", connection.PrivateKeyPassphrase);
		Assert.Null(connection.PrivateKeyPath);
		Assert.Null(connection.Password);
	}

	/// <summary>
	/// Verifies that the provider is asked when the target has no credentials, that its answer replaces the options entirely, and that it sees the target.
	/// </summary>
	[Fact]
	public async Task ResolveConnectionAsync_ProviderCredentialsReplaceTheOptionsEntirely()
	{
		// Arrange
		RecordingCredentialProvider provider = new(new DeviceCredentials(Username: "provider-user", Password: PROVIDER_PASSWORD));
		DeviceConnectionResolver resolver = Resolver(Options(static o => o.PrivilegedModeSecret = "options-secret"), provider);
		DeviceTarget target = new("h.example.com");

		// Act
		DeviceConnectionOptions connection = await ConnectionAsync(resolver, target);

		// Assert
		Assert.Equal("provider-user", connection.Username);
		Assert.Equal(PROVIDER_PASSWORD, connection.Password);
		Assert.Null(connection.PrivilegedModeSecret);
		Assert.Same(target, Assert.Single(provider.Requests));
	}

	/// <summary>
	/// Verifies that the provider is not asked when the target carries credentials, so a secret store is not queried for nothing.
	/// </summary>
	[Fact]
	public async Task ResolveConnectionAsync_WhenTheTargetHasCredentials_DoesNotAskTheProvider()
	{
		// Arrange
		RecordingCredentialProvider provider = new(new DeviceCredentials(Username: "provider-user", Password: PROVIDER_PASSWORD));
		DeviceConnectionResolver resolver = Resolver(Options(), provider);
		DeviceTarget target = new("h.example.com", Credentials: new DeviceCredentials(Username: "target-user", Password: TARGET_PASSWORD));

		// Act
		DeviceConnectionOptions connection = await ConnectionAsync(resolver, target);

		// Assert
		Assert.Equal("target-user", connection.Username);
		Assert.Empty(provider.Requests);
	}

	/// <summary>
	/// Verifies that a provider with nothing for the device falls back to the options.
	/// </summary>
	[Fact]
	public async Task ResolveConnectionAsync_WhenTheProviderHasNothing_UsesTheOptions()
	{
		// Arrange
		RecordingCredentialProvider provider = new(credentials: null);
		DeviceConnectionResolver resolver = Resolver(Options(), provider);

		// Act
		DeviceConnectionOptions connection = await ConnectionAsync(resolver, new DeviceTarget("h.example.com"));

		// Assert
		Assert.Equal("options-user", connection.Username);
		Assert.Equal(OPTIONS_PASSWORD, connection.Password);
		Assert.Single(provider.Requests);
	}

	/// <summary>
	/// Verifies that the cancellation token reaches the provider.
	/// </summary>
	[Fact]
	public async Task ResolveConnectionAsync_PassesTheTokenToTheProvider()
	{
		// Arrange
		using CancellationTokenSource source = new();
		TokenProvider provider = new();
		DeviceConnectionResolver resolver = Resolver(Options(), provider);
		DeviceTarget target = new("h.example.com");

		// Act
		_ = await resolver.ResolveConnectionAsync(resolver.ResolveTarget(target), target, source.Token);

		// Assert
		Assert.Equal(source.Token, provider.Seen);
	}

	/// <summary>
	/// Verifies that SSH needs a user name, and that the message names the sources and carries no secret.
	/// </summary>
	[Fact]
	public async Task ResolveConnectionAsync_WithoutAUserName_Throws()
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(Options(static o => o.Username = "  "));

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => ConnectionAsync(resolver, new DeviceTarget("h.example.com")));

		// Assert
		Assert.Contains("user name is not configured", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(OPTIONS_PASSWORD, failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that SSH needs a password, a key or a key path.
	/// </summary>
	[Fact]
	public async Task ResolveConnectionAsync_WithoutAnyCredential_Throws()
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(Options(static o => o.Password = null));

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => ConnectionAsync(resolver, new DeviceTarget("h.example.com")));

		// Assert
		Assert.Contains("authentication is not configured", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a key, or a key path, is enough for SSH without a password.
	/// </summary>
	/// <param name="key">The key text.</param>
	/// <param name="path">The key path.</param>
	[Theory]
	[InlineData("key-text", null)]
	[InlineData(null, "/keys/id")]
	public async Task ResolveConnectionAsync_AKeyIsEnoughForSsh(string? key, string? path)
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(Options(o =>
		{
			o.Password = null;
			o.PrivateKey = key;
			o.PrivateKeyPath = path;
		}));

		// Act
		DeviceConnectionOptions connection = await ConnectionAsync(resolver, new DeviceTarget("h.example.com"));

		// Assert
		Assert.Equal(key, connection.PrivateKey);
		Assert.Equal(path, connection.PrivateKeyPath);
	}

	/// <summary>
	/// Verifies the rules of a protocol that takes a password and needs no user name (the Telnet-like descriptor): a password is required, a user name is optional.
	/// </summary>
	[Fact]
	public async Task ResolveConnectionAsync_ForAPasswordOnlyProtocol_RequiresAPasswordAndAllowsNoUserName()
	{
		// Arrange
		DeviceConnectionResolver withPassword = Resolver(Options(static o => o.Username = null), transport: TransportDescriptor.ForTelnetLike());
		DeviceConnectionResolver withoutPassword = Resolver(Options(static o => o.Password = null), transport: TransportDescriptor.ForTelnetLike());
		DeviceTarget target = new("h.example.com", DeviceType: "linux");

		// Act
		DeviceConnectionOptions connection = await ConnectionAsync(withPassword, target);
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => ConnectionAsync(withoutPassword, target));

		// Assert
		Assert.Null(connection.Username);
		Assert.Equal(OPTIONS_PASSWORD, connection.Password);
		Assert.Equal("Device authentication is not configured. Set NetTillerOptions.Password, supply DeviceTarget.Credentials, or register an IDeviceCredentialProvider.", failure.Message);
	}

	/// <summary>
	/// Verifies that key-based authentication is refused by a protocol that takes a password only (the Telnet-like descriptor) instead of being ignored, from the options and from the credentials of a target.
	/// </summary>
	[Fact]
	public async Task ResolveConnectionAsync_ForAPasswordOnlyProtocol_RefusesKeys()
	{
		// Arrange
		DeviceConnectionResolver fromKeyPath = Resolver(Options(static o => o.PrivateKeyPath = "/keys/id"), transport: TransportDescriptor.ForTelnetLike());
		DeviceConnectionResolver fromKeyText = Resolver(Options(), transport: TransportDescriptor.ForTelnetLike());
		DeviceTarget plain = new("h.example.com", DeviceType: "linux");
		DeviceTarget withKey = new("h.example.com", DeviceType: "linux", Credentials: new DeviceCredentials("u", "p", PrivateKey: "key"));

		// Act
		DeviceUnsupportedException first = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => ConnectionAsync(fromKeyPath, plain));
		DeviceUnsupportedException second = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => ConnectionAsync(fromKeyText, withKey));

		// Assert
		Assert.Contains("Key-based authentication is not supported by the session protocol", first.Message, StringComparison.Ordinal);
		Assert.Contains("Key-based authentication is not supported by the session protocol", second.Message, StringComparison.Ordinal);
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
