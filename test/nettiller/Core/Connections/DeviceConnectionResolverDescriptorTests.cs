// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests that <see cref="DeviceConnectionResolver"/> judges the credentials by the descriptor of the session protocol of its credential domain and not by the transport kind of the device type: every case here pairs a device type of
/// one kind with a descriptor that asks for something else, so that only the descriptor can explain the result.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceConnectionResolverDescriptorTests : IDisposable
{
	private const string USER_NAME_REQUIRED = "The device user name is not configured. Set NetTillerOptions.Username, supply DeviceTarget.Credentials, or register an IDeviceCredentialProvider.";

	private const string PASSWORD_REQUIRED = "Device authentication is not configured. Set NetTillerOptions.Password, supply DeviceTarget.Credentials, or register an IDeviceCredentialProvider.";

	private const string KEY_REQUIRED = "Device authentication is not configured. Provide a private key or a private key path.";

	private const string PASSWORD_OR_KEY_REQUIRED = "Device authentication is not configured. Provide a private key, a private key path, or a password.";

	private const string KEY_REFUSED = "Key-based authentication is not supported by the session protocol of this credential domain. Use a password instead, or select a protocol that accepts a private key with the matching Use...Protocol verb.";

	private const string PASSWORD_REFUSED = "Password authentication is not supported by the session protocol of this credential domain. Use a private key instead, or select a protocol that accepts a password with the matching Use...Protocol verb.";

	private static readonly DeviceDriverRegistry _registry = MultiProtocolLinux.Registry();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private readonly TelemetryMeterFactory _meters = new();

	private readonly ManualTimeProvider _time = new();

	/// <inheritdoc/>
	public void Dispose() => _meters.Dispose();

	private static NetTillerOptions Options(Action<NetTillerOptions>? configure = null)
	{
		NetTillerOptions options = new() { Host = "default.example.com", DeviceType = "linux", Username = "options-user", Password = "options-p4ss", Port = 4000 };
		configure?.Invoke(options);
		return options;
	}

	private DeviceConnectionResolver Resolver(NetTillerOptions options, TransportDescriptor? descriptor) =>
		new(options, _registry, credentialProvider: null, _time, logger: null, outputParser: null, new NetTillerTelemetry(_meters, _time), transport: descriptor);

	private static async Task<DeviceConnectionOptions> ConnectionAsync(DeviceConnectionResolver resolver, string deviceType)
	{
		DeviceTarget target = new("h.example.com", DeviceType: deviceType);
		return await resolver.ResolveConnectionAsync(resolver.ResolveTarget(target), target, Ct);
	}

	/// <summary>
	/// Verifies that a protocol that needs a user name gets the refusal of a missing one whatever the device type is: the requirement comes from the descriptor.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("linux")]
	[InlineData(CustomTransport.KEY)]
	public async Task ResolveConnectionAsync_WhenTheDescriptorRequiresAUserName_RefusesABlankOne(string deviceType)
	{
		// Arrange
		TransportDescriptor descriptor = TransportDescriptor.ForCustom(CustomTransport.NAME) with { RequiresUsername = true };
		DeviceConnectionResolver resolver = Resolver(Options(static o => o.Username = "  "), descriptor);

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => ConnectionAsync(resolver, deviceType));

		// Assert
		Assert.Equal(USER_NAME_REQUIRED, failure.Message);
	}

	/// <summary>
	/// Verifies that a protocol that does not need a user name accepts a missing one, also for a device type that is usually asked for one.
	/// </summary>
	[Fact]
	public async Task ResolveConnectionAsync_WhenTheDescriptorNeedsNoUserName_AcceptsAMissingOne()
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(Options(static o => o.Username = null), TransportDescriptor.ForTelnetLike());

		// Act
		DeviceConnectionOptions connection = await ConnectionAsync(resolver, "linux");

		// Assert
		Assert.Null(connection.Username);
		Assert.Equal("options-p4ss", connection.Password);
	}

	/// <summary>
	/// Verifies the secret rules of a protocol that takes a password only, for a device type that is usually reached over SSH: a private key or a key path is refused with the fixed text and the exception of an unsupported request, from the
	/// options and from the credentials of a target, and a missing password is a failure of the authentication with the fixed text.
	/// </summary>
	[Fact]
	public async Task ResolveConnectionAsync_ForAPasswordOnlyDescriptor_RefusesKeysAndRequiresAPassword()
	{
		// Arrange
		TransportDescriptor descriptor = TransportDescriptor.ForTelnetLike();
		DeviceConnectionResolver fromKeyPath = Resolver(Options(static o => o.PrivateKeyPath = "/keys/id"), descriptor);
		DeviceConnectionResolver fromKeyText = Resolver(Options(), descriptor);
		DeviceConnectionResolver withoutPassword = Resolver(Options(static o => o.Password = null), descriptor);
		DeviceTarget withKey = new("h.example.com", DeviceType: "linux", Credentials: new DeviceCredentials("u", "p", PrivateKey: "key"));

		// Act
		DeviceUnsupportedException first = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => ConnectionAsync(fromKeyPath, "linux"));
		DeviceUnsupportedException second = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await fromKeyText.ResolveConnectionAsync(fromKeyText.ResolveTarget(withKey), withKey, Ct));
		DeviceAuthenticationException missing = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => ConnectionAsync(withoutPassword, "linux"));

		// Assert
		Assert.Equal(KEY_REFUSED, first.Message);
		Assert.Equal(KEY_REFUSED, second.Message);
		Assert.Equal(PASSWORD_REQUIRED, missing.Message);
	}

	/// <summary>
	/// Verifies the secret rules of a protocol that takes a private key only, for a device type that is usually reached over Telnet: a password is refused and a missing key is a failure of the authentication, each with its fixed text; a key
	/// path is enough.
	/// </summary>
	[Fact]
	public async Task ResolveConnectionAsync_ForAKeyOnlyDescriptor_RefusesPasswordsAndRequiresAKey()
	{
		// Arrange
		TransportDescriptor descriptor = TransportDescriptor.ForSshLike() with { AcceptedSecrets = TransportSecretKinds.PrivateKey };
		DeviceConnectionResolver withPassword = Resolver(Options(static o => o.PrivateKey = "key-text"), descriptor);
		DeviceConnectionResolver withoutKey = Resolver(Options(static o => o.Password = null), descriptor);
		DeviceConnectionResolver withKeyPath = Resolver(Options(static o =>
		{
			o.Password = null;
			o.PrivateKeyPath = "/keys/id";
		}), descriptor);

		// Act
		DeviceUnsupportedException refused = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => ConnectionAsync(withPassword, "linux"));
		DeviceAuthenticationException missing = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => ConnectionAsync(withoutKey, "linux"));
		DeviceConnectionOptions pathOnly = await ConnectionAsync(withKeyPath, "linux");

		// Assert
		Assert.Equal(PASSWORD_REFUSED, refused.Message);
		Assert.Equal(KEY_REQUIRED, missing.Message);
		Assert.Equal("/keys/id", pathOnly.PrivateKeyPath);
	}

	/// <summary>
	/// Verifies that a protocol that takes a password or a private key is satisfied by either and refuses a configuration with neither, with one fixed text.
	/// </summary>
	[Fact]
	public async Task ResolveConnectionAsync_ForADescriptorThatTakesBoth_NeedsOneOfThem()
	{
		// Arrange
		TransportDescriptor descriptor = TransportDescriptor.ForSshLike();
		DeviceConnectionResolver neither = Resolver(Options(static o => o.Password = null), descriptor);
		DeviceConnectionResolver password = Resolver(Options(), descriptor);

		// Act
		DeviceAuthenticationException missing = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => ConnectionAsync(neither, "linux"));
		DeviceConnectionOptions connection = await ConnectionAsync(password, "linux");

		// Assert
		Assert.Equal(PASSWORD_OR_KEY_REQUIRED, missing.Message);
		Assert.Equal("options-p4ss", connection.Password);
	}

	/// <summary>
	/// Verifies that a descriptor which makes no statement about the secrets and the user name leaves the credentials unjudged, for every device type.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("linux")]
	[InlineData(CustomTransport.KEY)]
	public async Task ResolveConnectionAsync_WhenNothingIsRequired_DoesNotJudgeTheCredentials(string deviceType)
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(Options(static o =>
		{
			o.Username = null;
			o.Password = null;
		}), TransportDescriptor.ForCustom(CustomTransport.NAME));

		// Act
		DeviceConnectionOptions connection = await ConnectionAsync(resolver, deviceType);

		// Assert
		Assert.Null(connection.Username);
		Assert.Null(connection.Password);
	}

	/// <summary>
	/// Verifies that the fixed texts name no protocol, no package and no device type spelling, so that the same text serves every protocol.
	/// </summary>
	[Fact]
	public void TheFixedTexts_NameNoProtocolAndNoPackage()
	{
		// Arrange
		string[] texts = [USER_NAME_REQUIRED, PASSWORD_REQUIRED, KEY_REQUIRED, PASSWORD_OR_KEY_REQUIRED, KEY_REFUSED, PASSWORD_REFUSED];

		// Act and Assert
		foreach (string text in texts)
		{
			Assert.DoesNotContain("SSH", text, StringComparison.OrdinalIgnoreCase);
			Assert.DoesNotContain("Telnet", text, StringComparison.OrdinalIgnoreCase);
			Assert.DoesNotContain("_ssh", text, StringComparison.OrdinalIgnoreCase);
		}
	}
}
