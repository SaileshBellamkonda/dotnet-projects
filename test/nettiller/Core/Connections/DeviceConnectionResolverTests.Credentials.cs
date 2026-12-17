// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

public sealed partial class DeviceConnectionResolverTests
{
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
}
