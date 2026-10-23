// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the wait for the echo of a command: a fixed ten seconds, shortened to the read timeout the command runs under, so that
/// <see cref="CommandOptions.ReadTimeout"/> also bounds a device that never echoes. All durations are fake time.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceSessionEchoWaitTests
{
	private const string COMMAND = "show slow";

	private static readonly TimeSpan _oneSecond = TimeSpan.FromSeconds(1);

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>Opens a privileged IOS session whose device swallows <see cref="COMMAND"/> without echoing it.</summary>
	private async Task<DeviceSession> OpenDeafAsync(TimeSpan? readTimeoutOverride = null)
	{
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		transport.On(COMMAND + "\n", string.Empty);
		return await TestSessions.OpenAsync(transport, TestSessions.Options("cisco_ios", _time, readTimeoutOverride: readTimeoutOverride));
	}

	private async Task<TimeSpan> TimeTheFailureAsync(DeviceSession session, CommandOptions options)
	{
		TimeSpan before = _time.Elapsed;
		DeviceReadTimeoutException failure = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.SendCommandAsync(COMMAND, options, Ct));
		Assert.Contains("echo", failure.Message, StringComparison.Ordinal);
		return _time.Elapsed - before;
	}

	#region Pattern mode

	/// <summary>
	/// Verifies the fix: a short read timeout also bounds the wait for an echo that never comes, so the call fails at about the read timeout with a
	/// <see cref="DeviceReadTimeoutException"/> and not after the fixed ten seconds.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithAShortReadTimeoutAndADeviceThatNeverEchoes_FailsAtTheReadTimeout()
	{
		// Arrange
		await using DeviceSession session = await OpenDeafAsync();

		// Act
		TimeSpan spent = await TimeTheFailureAsync(session, new CommandOptions { ReadTimeout = TimeSpan.FromSeconds(3) });

		// Assert
		Assert.InRange(spent, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(3) + _oneSecond);
	}

	/// <summary>
	/// Verifies that the default is unchanged: the connection's read timeout (ten seconds) and the fixed echo wait (ten seconds) coincide.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithTheDefaultReadTimeoutAndADeviceThatNeverEchoes_FailsAfterTenSeconds()
	{
		// Arrange
		await using DeviceSession session = await OpenDeafAsync();

		// Act
		TimeSpan spent = await TimeTheFailureAsync(session, new CommandOptions());

		// Assert
		Assert.InRange(spent, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10) + _oneSecond);
	}

	/// <summary>
	/// Verifies that a read timeout longer than ten seconds does not lengthen the echo wait: it stays ten seconds.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithALongReadTimeoutAndADeviceThatNeverEchoes_FailsAfterTenSeconds()
	{
		// Arrange
		await using DeviceSession session = await OpenDeafAsync();

		// Act
		TimeSpan spent = await TimeTheFailureAsync(session, new CommandOptions { ReadTimeout = TimeSpan.FromMinutes(2) });

		// Assert
		Assert.InRange(spent, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10) + _oneSecond);
	}

	/// <summary>
	/// Verifies that a zero read timeout (no limit on the output) leaves the echo wait at ten seconds instead of making it unbounded.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithNoReadTimeoutAndADeviceThatNeverEchoes_FailsAfterTenSeconds()
	{
		// Arrange
		await using DeviceSession session = await OpenDeafAsync();

		// Act
		TimeSpan spent = await TimeTheFailureAsync(session, new CommandOptions { ReadTimeout = TimeSpan.Zero });

		// Assert
		Assert.InRange(spent, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10) + _oneSecond);
	}

	/// <summary>
	/// Verifies that the connection-wide read timeout is honoured when the command names none: a short session default shortens the echo wait as well.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithAShortConnectionReadTimeoutAndADeviceThatNeverEchoes_FailsAtTheConnectionReadTimeout()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		transport.On(COMMAND + "\n", string.Empty);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("cisco_ios", _time, readTimeout: TimeSpan.FromSeconds(4)));

		// Act
		TimeSpan spent = await TimeTheFailureAsync(session, new CommandOptions());

		// Assert
		Assert.InRange(spent, TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(4) + _oneSecond);
	}

	/// <summary>
	/// Verifies that the connection's read timeout override still replaces the value, as it does for every other read.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithAReadTimeoutOverride_UsesTheOverrideForTheEchoWait()
	{
		// Arrange
		await using DeviceSession session = await OpenDeafAsync(readTimeoutOverride: TimeSpan.FromSeconds(5));

		// Act
		TimeSpan spent = await TimeTheFailureAsync(session, new CommandOptions { ReadTimeout = TimeSpan.FromSeconds(60) });

		// Assert
		Assert.InRange(spent, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5) + _oneSecond);
	}

	/// <summary>
	/// Verifies that a device that echoes late but within the read timeout is unaffected: the output is returned as before.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheEchoArrivesBeforeAShortReadTimeout_ReturnsTheOutput()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		transport.On(COMMAND + "\n", [new ScriptChunk(COMMAND + "\r\n", TimeSpan.FromSeconds(1)), new ScriptChunk("slow output\r\nrouter#", TimeSpan.FromSeconds(2))]);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);

		// Act
		CommandResult result = await session.SendCommandAsync(COMMAND, new CommandOptions { ReadTimeout = TimeSpan.FromSeconds(4) }, Ct);

		// Assert
		Assert.Equal("slow output", result.Output);
	}

	#endregion

	#region Timing mode

	/// <summary>
	/// Verifies that the echo wait of a timing-mode command with echo verification is bounded by a short read timeout too.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_InTimingModeWithAShortReadTimeout_FailsAtTheReadTimeout()
	{
		// Arrange
		await using DeviceSession session = await OpenDeafAsync();

		// Act
		TimeSpan spent = await TimeTheFailureAsync(session, new CommandOptions { ReadUntilQuiet = true, VerifyCommandEcho = true, ReadTimeout = TimeSpan.FromSeconds(2) });

		// Assert
		Assert.InRange(spent, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2) + _oneSecond);
	}

	/// <summary>
	/// Verifies that the timing-mode default read timeout (120 seconds) leaves the echo wait at ten seconds.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_InTimingModeWithTheDefaultReadTimeout_FailsAfterTenSeconds()
	{
		// Arrange
		await using DeviceSession session = await OpenDeafAsync();

		// Act
		TimeSpan spent = await TimeTheFailureAsync(session, new CommandOptions { ReadUntilQuiet = true, VerifyCommandEcho = true });

		// Assert
		Assert.InRange(spent, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10) + _oneSecond);
	}

	#endregion
}
