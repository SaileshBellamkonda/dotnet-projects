// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

public sealed partial class ConfigEchoBypassTests
{
	#region Timeouts

	/// <summary>
	/// Verifies how long a swallowed line is waited for: the timeout of the call, the connection read timeout for configuration, the default of fifteen seconds, and the override of the connection over all of them.
	/// </summary>
	/// <param name="perCallSeconds">The timeout of the call in seconds, or zero for none.</param>
	/// <param name="connectionSeconds">The configuration read timeout of the connection in seconds, or zero for the default.</param>
	/// <param name="overrideSeconds">The override of the connection in seconds, or zero for none.</param>
	/// <param name="expectedSeconds">The time the call takes to fail.</param>
	[Theory]
	[InlineData(0, 0, 0, 15)]
	[InlineData(7, 0, 0, 7)]
	[InlineData(30, 0, 0, 30)]
	[InlineData(3, 0, 0, 3)]
	[InlineData(0, 5, 0, 5)]
	[InlineData(0, 40, 0, 40)]
	[InlineData(30, 0, 5, 5)]
	public async Task SendConfigAsync_WithASwallowedLine_FailsAfterTheConfigurationReadTimeout(int perCallSeconds, int connectionSeconds, int overrideSeconds, int expectedSeconds)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenAsync(
			readTimeoutOverride: overrideSeconds == 0 ? null : TimeSpan.FromSeconds(overrideSeconds),
			configReadTimeout: connectionSeconds == 0 ? null : TimeSpan.FromSeconds(connectionSeconds));
		await using DeviceSession scope = session;
		ConfigOptions options = new() { ReadTimeout = perCallSeconds == 0 ? null : TimeSpan.FromSeconds(perCallSeconds) };

		// Act
		TimeSpan spent = await SendExpectingEchoTimeoutAsync(session, transport, [ORDINARY_LINE], [ORDINARY_LINE], options);

		// Assert
		TimeSpan expected = TimeSpan.FromSeconds(expectedSeconds);
		Assert.InRange(spent, expected, expected + _oneSecond);
	}

	/// <summary>
	/// Verifies that a connection built without a configuration read timeout waits fifteen seconds, and that a session options object built the same way carries the same default.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnAConnectionWithTheDefaultTimeouts_FailsAfterFifteenSeconds()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			DriverRegistry = AllDrivers.Registry,
			Port = 22,
			DeviceType = "cisco_ios",
			Transport = TransportDescriptor.ForSshLike(),
			Username = "netops",
			Password = TestSessions.PASSWORD,
			PrivilegedModeSecret = TestSessions.SECRET,
			TimeProvider = _time,
		};
		await using DeviceSession session = await TestSessions.OpenAsync(transport, options);

		// Act
		TimeSpan spent = await SendExpectingEchoTimeoutAsync(session, transport, [ORDINARY_LINE], [ORDINARY_LINE], DefaultOptions);

		// Assert
		Assert.Equal(_defaultTimeout, new NetTillerOptions().ConfigReadTimeout);
		Assert.Equal(_defaultTimeout, options.ConfigReadTimeout);
		Assert.InRange(spent, _defaultTimeout, _defaultTimeout + _oneSecond);
	}

	/// <summary>
	/// Verifies that a timeout of zero, on the call or on the connection, is no limit: a swallowed line is waited for until the clock of the test double runs out, instead of failing at a timeout.
	/// </summary>
	/// <param name="onTheCall">Whether the zero is the timeout of the call, otherwise the configuration read timeout of the connection.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SendConfigAsync_WithAConfigurationReadTimeoutOfZero_NeverTimesOut(bool onTheCall)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenAsync(configReadTimeout: onTheCall ? null : TimeSpan.Zero);
		await using DeviceSession scope = session;
		Swallow(transport, ORDINARY_LINE);
		ConfigOptions options = new() { ReadTimeout = onTheCall ? TimeSpan.Zero : null };
		TimeSpan before = _time.Elapsed;

		// Act
		_ = await Assert.ThrowsAnyAsync<Exception>(() => session.SendConfigAsync([ORDINARY_LINE], options, Ct));

		// Assert
		Assert.True(_time.Elapsed - before > TimeSpan.FromHours(5));
	}

	/// <summary>
	/// Verifies that an echo that comes after the timeout is too late.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithAnEchoSixteenSecondsLate_FailsAtFifteenSeconds()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On(Written(ORDINARY_LINE), [new ScriptChunk(ORDINARY_LINE + "\r\n" + CONFIG_PROMPT, TimeSpan.FromSeconds(16))]);
		TimeSpan before = _time.Elapsed;

		// Act
		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.SendConfigAsync([ORDINARY_LINE], DefaultOptions, Ct));

		// Assert
		Assert.InRange(_time.Elapsed - before, _defaultTimeout, _defaultTimeout + _oneSecond);
	}

	/// <summary>
	/// Verifies that entering configuration mode is not read with the configuration timeout: a device that stays silent there fails after the ordinary read timeout of ten seconds.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheDeviceIsSilentAtConfigurationModeEntry_FailsAfterTheOrdinaryReadTimeout()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("configure terminal\n", string.Empty);
		TimeSpan before = _time.Elapsed;

		// Act
		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.SendConfigAsync([ORDINARY_LINE], null, Ct));

		// Assert
		TimeSpan ten = TimeSpan.FromSeconds(10);
		Assert.InRange(_time.Elapsed - before, ten, ten + _oneSecond);
	}

	#endregion
}
