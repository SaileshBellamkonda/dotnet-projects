// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core.Exceptions;

/// <summary>
/// Tests that drive each place of the Core library that raises a <see cref="DeviceAuthenticationException"/> and pin whether it is a refusal by the device (<see cref="DeviceAuthenticationException.IsDeviceRefusal"/>):
/// a login that the device refused counts, a secret or configuration problem of this side, a login that did not finish, a device that closed the connection, and an expired password do not.
/// </summary>
/// <remarks>The sites outside Core (the SSH library mapping and the SSH credential checks) are driven by the tests of <c>NetTiller.Protocol.Ssh</c>; the inventory test of this folder makes sure no site is left unclassified.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceAuthenticationRefusalSiteTests : IDisposable
{
	private const string LAB = "lab";

	private readonly TelemetryMeterFactory _meters = new();

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public void Dispose() => _meters.Dispose();

	private static PlatformDescriptor Lab() =>
		CiscoDescriptors.Common with
		{
			Name = LAB,
			AcceptedLogins = [TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog],
			DialogLogin = new DialogLoginSpec { NoPasswordPattern = "password required, but none set" },
		};

	private DeviceConnectionOptions TelnetOptions() =>
		TestSessions.Options(
			LAB,
			_time,
			driverRegistry: DeviceDriverRegistry.CreateBuilder().Add(LAB, () => new DescriptorDriver(Lab())).Build(),
			protocol: TransportDescriptor.ForTelnetLike());

	private ScriptedDeviceTransport UserNameThenPasswordDevice(string afterPassword, string afterUserName = "Password: ")
	{
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time);
		transport.Emit("Username: ");
		transport.Responder = write =>
		{
			string line = write.TrimEnd('\r', '\n');
			return line == "netops" ? [new ScriptChunk(afterUserName)] : line == TestSessions.PASSWORD ? [new ScriptChunk(afterPassword)] : [];
		};
		return transport;
	}

	private DeviceConnectionResolver Resolver(SecretDecoders? decoders = null)
	{
		NetTillerOptions options = new() { Host = "default.example.com", DeviceType = "linux", Username = "options-user", Password = "options-p4ss-fake" };
		return new(options, MultiProtocolLinux.Registry(), credentialProvider: null, _time, logger: null, outputParser: null, new NetTillerTelemetry(_meters, _time), transcriptSink: null, secretDecoders: decoders, transport: TransportDescriptor.ForSshLike());
	}

	private static async Task<DeviceConnectionOptions> ConnectAsync(DeviceConnectionResolver resolver, DeviceTarget target) =>
		await resolver.ResolveConnectionAsync(resolver.ResolveTarget(target), target, Ct);

	#region A refusal by the device

	/// <summary>
	/// Verifies that a refusal the device prints after the password was typed is a refusal by the device.
	/// </summary>
	[Fact]
	public async Task DialogLogin_ARefusalAfterThePassword_IsADeviceRefusal()
	{
		// Arrange
		ScriptedDeviceTransport transport = UserNameThenPasswordDevice(afterPassword: "\r\n% Authentication failed\r\n");

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => DeviceSession.CreateAsync(transport, TelnetOptions(), Ct));

		// Assert
		Assert.Contains("refused the credentials", failure.Message, StringComparison.Ordinal);
		Assert.True(failure.IsDeviceRefusal);
		Assert.Equal(NetTillerFailureKind.AuthenticationFailed, failure.FailureKind);
	}

	/// <summary>
	/// Verifies that a prompt for the password that comes back after the password was typed is a refusal by the device.
	/// </summary>
	[Fact]
	public async Task DialogLogin_ThePasswordPromptAfterThePassword_IsADeviceRefusal()
	{
		// Arrange
		ScriptedDeviceTransport transport = UserNameThenPasswordDevice(afterPassword: "Password: ");

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => DeviceSession.CreateAsync(transport, TelnetOptions(), Ct));

		// Assert
		Assert.Contains("asked for the credentials again", failure.Message, StringComparison.Ordinal);
		Assert.True(failure.IsDeviceRefusal);
	}

	/// <summary>
	/// Verifies that a prompt for the user name that comes back after the password was typed is a refusal by the device.
	/// </summary>
	[Fact]
	public async Task DialogLogin_TheUserNamePromptAfterThePassword_IsADeviceRefusal()
	{
		// Arrange
		ScriptedDeviceTransport transport = UserNameThenPasswordDevice(afterPassword: "\r\nUsername: ");

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => DeviceSession.CreateAsync(transport, TelnetOptions(), Ct));

		// Assert
		Assert.Contains("asked for the credentials again", failure.Message, StringComparison.Ordinal);
		Assert.True(failure.IsDeviceRefusal);
	}

	/// <summary>
	/// Verifies that a prompt for the user name that comes back after the user name was typed is a refusal by the device.
	/// </summary>
	[Fact]
	public async Task DialogLogin_TheUserNamePromptAfterTheUserName_IsADeviceRefusal()
	{
		// Arrange
		ScriptedDeviceTransport transport = UserNameThenPasswordDevice(afterPassword: string.Empty, afterUserName: "\r\nUsername: ");

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => DeviceSession.CreateAsync(transport, TelnetOptions(), Ct));

		// Assert
		Assert.Contains("asked for the credentials again", failure.Message, StringComparison.Ordinal);
		Assert.True(failure.IsDeviceRefusal);
	}

	/// <summary>
	/// Verifies that the privileged login dialogue of the firewall that ends without the privileged prompt is a refusal by the device.
	/// </summary>
	[Fact]
	public async Task CiscoAsaLogin_WhenTheDialogueIsNotAccepted_IsADeviceRefusal()
	{
		// Arrange
		AsaScript device = new("ciscoasa", loginUser: "netops", loginPassword: TestSessions.PASSWORD) { RejectLogin = true };
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => TestSessions.OpenAsync(transport, TestSessions.Options("cisco_asa", _time, secret: null)));

		// Assert
		Assert.True(failure.IsDeviceRefusal);
	}

	#endregion

	#region Not a refusal by the device

	/// <summary>
	/// Verifies that a device that says the account has no password is not a refusal of the credentials that were given: nothing was typed.
	/// </summary>
	[Fact]
	public async Task DialogLogin_WhenTheAccountHasNoPassword_IsNotADeviceRefusal()
	{
		// Arrange
		ScriptedDeviceTransport transport = UserNameThenPasswordDevice(afterPassword: string.Empty, afterUserName: "Password required, but none set\r\n");

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => DeviceSession.CreateAsync(transport, TelnetOptions(), Ct));

		// Assert
		Assert.Contains("no password is configured", failure.Message, StringComparison.Ordinal);
		Assert.False(failure.IsDeviceRefusal);
	}

	/// <summary>
	/// Verifies that a device that closes the connection during the login is not a refusal.
	/// </summary>
	[Fact]
	public async Task DialogLogin_WhenTheDeviceClosesTheConnection_IsNotADeviceRefusal()
	{
		// Arrange
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time);
		transport.Responder = _ =>
		{
			transport.Close();
			return [];
		};

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => DeviceSession.CreateAsync(transport, TelnetOptions(), Ct));

		// Assert
		Assert.Contains("closed the connection", failure.Message, StringComparison.Ordinal);
		Assert.False(failure.IsDeviceRefusal);
	}

	/// <summary>
	/// Verifies that a login that does not finish within the connection timeout is not a refusal.
	/// </summary>
	[Fact]
	public async Task DialogLogin_WhenTheLoginDoesNotFinishInTime_IsNotADeviceRefusal()
	{
		// Arrange
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time);
		transport.Responder = _ => [];
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			DriverRegistry = AllDrivers.Registry,
			Port = 22,
			DeviceType = "cisco_ios",
			Username = "netops",
			Password = TestSessions.PASSWORD,
			TimeProvider = _time,
			ConnectionTimeout = TimeSpan.FromSeconds(5),
			ReadTimeout = TimeSpan.FromSeconds(1),
			Transport = TransportDescriptor.ForTelnetLike(),
		};

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => DeviceSession.CreateAsync(transport, options, Ct));

		// Assert
		Assert.Contains("did not complete within the connection timeout", failure.Message, StringComparison.Ordinal);
		Assert.False(failure.IsDeviceRefusal);
	}

	/// <summary>
	/// Verifies that a firewall that asks for a user name the session does not have is not a refusal: no credential was typed.
	/// </summary>
	[Fact]
	public async Task CiscoAsaLogin_WhenNoUserNameIsConfigured_IsNotADeviceRefusal()
	{
		// Arrange
		AsaScript device = new("ciscoasa", loginUser: "netops", loginPassword: TestSessions.PASSWORD);
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => TestSessions.OpenAsync(transport, TestSessions.Options("cisco_asa", _time, username: null, secret: null)));

		// Assert
		Assert.False(failure.IsDeviceRefusal);
	}

	/// <summary>
	/// Verifies that a password that has expired, which the device reports instead of a prompt, is not a refusal of the credentials.
	/// </summary>
	[Fact]
	public async Task Open_WhenThePasswordHasExpired_IsNotADeviceRefusal()
	{
		// Arrange
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, "nettiller@linux01:~$ ");
		_ = transport.On("\n", [new ScriptChunk(ExpiredPasswordSamples.LAB_OUTPUT)]);

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => TestSessions.OpenAsync("linux", transport, _time));

		// Assert
		Assert.Equal(ExpiredPasswordMarkers.MESSAGE, failure.Message);
		Assert.False(failure.IsDeviceRefusal);
		Assert.False(ExpiredPasswordMarkers.Failure().IsDeviceRefusal);
	}

	/// <summary>
	/// Verifies that a secret reference nothing can decode is a failure of this side, not a refusal by the device.
	/// </summary>
	[Fact]
	public async Task SecretDecoders_WhenTheReferenceCannotBeDecoded_IsNotADeviceRefusal()
	{
		// Arrange
		SecretDecoders decoders = SecretDecoders.Create([]);

		// Act
		DeviceAuthenticationException unavailable = await Assert.ThrowsAsync<DeviceAuthenticationException>(async () => await decoders.ResolveAsync("secret:vault:kv/fake/ref-0001", SecretMember.Password, Ct));
		DeviceAuthenticationException noValue = await Assert.ThrowsAsync<DeviceAuthenticationException>(async () =>
			await SecretDecoders.Create([RecordingSecretDecoder.Table("vault", new Dictionary<string, string>(StringComparer.Ordinal))]).ResolveAsync("secret:vault:missing", SecretMember.Password, Ct));

		// Assert
		Assert.False(unavailable.IsDeviceRefusal);
		Assert.False(noValue.IsDeviceRefusal);
	}

	/// <summary>
	/// Verifies that credentials that cannot be used for the protocol, a missing user name and a missing secret, are failures of this side, not refusals by the device.
	/// </summary>
	[Fact]
	public async Task ResolveConnection_WhenTheCredentialsAreIncomplete_IsNotADeviceRefusal()
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver();
		DeviceTarget noUser = new("h.example.com", Credentials: new DeviceCredentials(Password: "p4ss-fake"));
		DeviceTarget noSecret = new("h.example.com", Credentials: new DeviceCredentials("netops"));

		// Act
		DeviceAuthenticationException missingUser = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => ConnectAsync(resolver, noUser));
		DeviceAuthenticationException missingSecret = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => ConnectAsync(resolver, noSecret));

		// Assert
		Assert.False(missingUser.IsDeviceRefusal);
		Assert.False(missingSecret.IsDeviceRefusal);
	}

	/// <summary>
	/// Verifies that a reference that no decoder serves, found while the connection is resolved, is a failure of this side, not a refusal by the device.
	/// </summary>
	[Fact]
	public async Task ResolveConnection_WhenAReferenceHasNoDecoder_IsNotADeviceRefusal()
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(SecretDecoders.Create([]));
		DeviceTarget reference = new("h.example.com", Credentials: new DeviceCredentials("netops", "secret:vault:pw-ref-fake"));

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => ConnectAsync(resolver, reference));

		// Assert
		Assert.False(failure.IsDeviceRefusal);
	}

	/// <summary>
	/// Verifies that asking for a secret the session does not hold is a failure of this side, not a refusal by the device: nothing is typed.
	/// </summary>
	[Fact]
	public void SecretSet_WhenTheSecretToTypeIsNotConfigured_IsNotADeviceRefusal()
	{
		// Arrange
		SecretSet secrets = new(password: null, enableSecret: null);

		// Act
		DeviceAuthenticationException password = Assert.Throws<DeviceAuthenticationException>(() => secrets.TextToType(DriverSecret.Password, "\r"));
		DeviceAuthenticationException enable = Assert.Throws<DeviceAuthenticationException>(() => secrets.TextToType(DriverSecret.PrivilegedModeSecret, "\r"));

		// Assert
		Assert.False(password.IsDeviceRefusal);
		Assert.False(enable.IsDeviceRefusal);
	}

	#endregion
}
