// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Juniper;

public sealed partial class JunosCommitEdgeTests
{
	#region Waiting for the reply

	/// <summary>
	/// Verifies that the default wait for the reply to a commit is 120 seconds from the commit line: a reply up to that time is a success and a later one is an unknown outcome.
	/// </summary>
	/// <param name="seconds">The time after the commit line at which the reply arrives.</param>
	[Theory]
	[InlineData(118)]
	[InlineData(119)]
	[InlineData(120)]
	public async Task CommitAsync_WhenTheReplyArrivesWithinTheDefaultWait_Succeeds(int seconds)
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		JuniperJunosDriver driver = new();
		ReplyToCommitAfter(transport, "commit", COMPLETE, TimeSpan.FromSeconds(seconds));

		// Act
		string output = await driver.CommitAsync(session, new JuniperJunosCommitOptions(), Ct);

		// Assert
		Assert.Contains(COMPLETE, output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a reply that arrives after the default wait is an unknown outcome: the exception wraps the read timeout, is not retriable and says that the device state
	/// is unknown.
	/// </summary>
	/// <param name="seconds">The time after the commit line at which the reply arrives.</param>
	[Theory]
	[InlineData(121)]
	[InlineData(125)]
	public async Task CommitAsync_WhenTheReplyArrivesAfterTheDefaultWait_ThrowsDeviceCommitOutcomeUnknownException(int seconds)
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		JuniperJunosDriver driver = new();
		ReplyToCommitAfter(transport, "commit", COMPLETE, TimeSpan.FromSeconds(seconds));

		// Act
		Task<string> commit = driver.CommitAsync(session, new JuniperJunosCommitOptions(), Ct);

		// Assert
		DeviceCommitOutcomeUnknownException exception = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => commit);
		Assert.Equal(NetTillerFailureKind.CommitOutcomeUnknown, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, exception.DeviceStateImpact);
		Assert.IsType<DeviceReadTimeoutException>(exception.InnerException);
	}

	/// <summary>
	/// Verifies that the wait follows the read timeout of the options: a reply at 29 seconds is a success and one at 31 seconds is an unknown outcome with a 30 second wait.
	/// </summary>
	/// <param name="seconds">The time after the commit line at which the reply arrives.</param>
	/// <param name="succeeds">Whether the commit is a success.</param>
	[Theory]
	[InlineData(29, true)]
	[InlineData(31, false)]
	public async Task CommitAsync_WithAReadTimeoutOfThirtySeconds_WaitsThirtySeconds(int seconds, bool succeeds)
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		JuniperJunosDriver driver = new();
		ReplyToCommitAfter(transport, "commit", COMPLETE, TimeSpan.FromSeconds(seconds));

		// Act
		Task<string> commit = driver.CommitAsync(session, new JuniperJunosCommitOptions { ReadTimeout = TimeSpan.FromSeconds(30) }, Ct);

		// Assert
		if (succeeds)
		{
			Assert.Contains(COMPLETE, await commit, StringComparison.Ordinal);
		}
		else
		{
			await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => commit);
		}
	}

	/// <summary>
	/// Verifies that a commit through the session waits as long as the default of the options, not the shorter read timeout of configuration lines (15 seconds in these options).
	/// </summary>
	[Fact]
	public async Task CommitAsync_ThroughTheSession_WaitsLongerThanTheConfigurationReadTimeout()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		ReplyToCommitAfter(transport, "commit", COMPLETE, TimeSpan.FromSeconds(100));

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.Contains(COMPLETE, output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a plain commit that gets no reply at all is an unknown outcome, because the device may have applied it.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenAPlainCommitGetsNoReply_ThrowsDeviceCommitOutcomeUnknownException()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		JuniperJunosDriver driver = new();
		transport.On("commit\n", "commit\r\n");

		// Act
		Task<string> commit = driver.CommitAsync(session, new JuniperJunosCommitOptions { ReadTimeout = TimeSpan.FromSeconds(20) }, Ct);

		// Assert
		DeviceCommitOutcomeUnknownException exception = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => commit);
		Assert.IsType<DeviceReadTimeoutException>(exception.InnerException);
	}

	#endregion
}
