// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="DeviceSessionRawExtensions.HasSecret"/> and <see cref="DeviceSessionRawExtensions.WritePasswordAsync"/>, the credential
/// primitives drivers use to answer a login exchange without access to the credentials themselves.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class DeviceSessionCredentialsTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private DeviceConnectionOptions Create(string? password) =>
		new()
		{
			Host = "device.example.com",
			DriverRegistry = AllDrivers.Registry,
			Port = 22,
			DeviceType = "generic",
			Transport = TransportDescriptor.ForSshLike(),
			Username = "netops",
			Password = password,
			TimeProvider = _time,
		};

	#region HasSecret

	/// <summary>
	/// Verifies that the flag reflects whether a non-empty enable secret was supplied, and never exposes the secret.
	/// </summary>
	[Theory]
	[InlineData("s3cret", true)]
	[InlineData("", false)]
	[InlineData(null, false)]
	public async Task HasSecret_ReflectsTheConnectionSecret(string? secret, bool expected)
	{
		// Arrange
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, string.Empty);
		DeviceConnectionOptions options = TestSessions.Options("generic", _time, secret: secret);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(transport, options);

		// Assert
		Assert.Equal(expected, session.HasSecret());
	}

	#endregion

	#region WritePasswordAsync

	/// <summary>
	/// Verifies that the login password is written followed by the Enter key of the device type, over either session protocol.
	/// </summary>
	[Theory]
	[InlineData("generic", "\n", false)]
	[InlineData("generic", "\n", true)]
	public async Task WritePasswordAsync_WritesThePasswordFollowedByEnter(string deviceType, string enter, bool telnet)
	{
		// Arrange
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, string.Empty);
		DeviceConnectionOptions options = TestSessions.Options(deviceType, _time, protocol: telnet ? TransportDescriptor.ForTelnetLike() : null);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, options);

		// Act
		await session.WritePasswordAsync(cancellationToken: Ct);

		// Assert
		Assert.Equal(TestSessions.PASSWORD + enter, transport.Writes[^1]);
	}

	/// <summary>
	/// Verifies that a connection without a password types nothing for a password prompt, and says so with a fixed message: an empty answer
	/// to a password prompt can lock an account. The only write is the Enter key the session sends when it starts.
	/// </summary>
	[Fact]
	public async Task WritePasswordAsync_WithoutPassword_WritesOnlyEnter()
	{
		// Arrange
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, string.Empty);
		DeviceConnectionOptions options = Create(null);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, options);

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => session.WritePasswordAsync(cancellationToken: Ct));

		// Assert
		Assert.Equal("\n", Assert.Single(transport.Writes));
		Assert.Contains("none is configured", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a password with trailing white space is sent unchanged (the password followed by a carriage return).
	/// </summary>
	[Fact]
	public async Task WritePasswordAsync_WithTrailingWhiteSpace_KeepsIt()
	{
		// Arrange
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, string.Empty);
		DeviceConnectionOptions options = Create("pass word ");
		await using DeviceSession session = await TestSessions.OpenAsync(transport, options);

		// Act
		await session.WritePasswordAsync(cancellationToken: Ct);

		// Assert
		Assert.Equal("pass word \n", transport.Writes[^1]);
	}

	/// <summary>
	/// Verifies that the password never reaches the session log, even when writes are recorded.
	/// </summary>
	[Fact]
	public async Task WritePasswordAsync_WhenWritesAreRecorded_MasksThePasswordInTheTranscript()
	{
		// Arrange
		using StringWriter log = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, string.Empty);
		DeviceConnectionOptions options = TestSessions.Options("generic", _time, transcriptWriter: log, transcriptRecordsWrites: true);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, options);

		// Act
		await session.WritePasswordAsync(cancellationToken: Ct);

		// Assert
		string text = log.ToString();
		Assert.Contains("********", text, StringComparison.Ordinal);
		Assert.DoesNotContain(TestSessions.PASSWORD, text, StringComparison.Ordinal);
	}

	#endregion
}
