// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of how a configuration retrieval that fails is classified and what it leaves behind: a retrieval is a read, so it writes no configuration line and a flood of output is never retried.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceSessionConfigRetrievalTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private async Task<(DeviceSession Session, CiscoIosScript Device)> OpenIosAsync(int outputLimit = 1_000_000)
	{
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
			MaxBufferedOutputLength = outputLimit,
		};

		return (await TestSessions.OpenAsync(transport, options), device);
	}

	/// <summary>
	/// Verifies that a configuration longer than the output limit fails with the limit, not as a timeout and not with a truncated configuration; the failure is not retriable (a second read would flood the same way),
	/// its message holds none of the output, and the session no longer claims to know where the shell is. Fails when a retrieval returns what it read before the limit.
	/// </summary>
	[Fact]
	public async Task OutputLimit_NonRetriable_WhenTheConfigurationIsLongerThanTheLimit()
	{
		// Arrange
		(DeviceSession session, CiscoIosScript device) = await OpenIosAsync(outputLimit: 400);
		await using DeviceSession scope = session;
		device.ShowOutputs["show running-config"] = [.. Enumerable.Range(0, 200).Select(static index => $"description FLOODLINE{index}")];

		// Act
		DeviceOutputLimitExceededException failure = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => session.GetConfigAsync(ConfigSource.Running, Ct));
		session.NoteOperationFailure(failure);

		// Assert
		Assert.Equal(400, failure.Limit);
		Assert.False(failure.IsRetriable);
		Assert.DoesNotContain("FLOODLINE", failure.Message, StringComparison.Ordinal);
		Assert.False(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies, for a retrieval: a retrieval that the device rejects has written no configuration line, so the count of lines the session has sent stays at zero.
	/// </summary>
	[Fact]
	public async Task GetConfig_WhenTheDeviceRejectsTheCommand_CountsNoConfigurationLine()
	{
		// Arrange
		(DeviceSession session, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.ShowOutputs["show running-config"] = ["            ^", "% Invalid input detected at '^' marker."];

		// Act
		await Assert.ThrowsAsync<DeviceConfigException>(() => session.GetConfigAsync(ConfigSource.Running, Ct));

		// Assert
		Assert.Equal(0, session.ConfigLinesSent);
	}
}
