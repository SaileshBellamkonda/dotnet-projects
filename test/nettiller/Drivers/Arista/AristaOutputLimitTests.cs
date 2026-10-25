// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Arista;

/// <summary>
/// Tests of the limit on the text that a read of the <c>arista_eos</c> driver may hold: each read that the description of the platform makes (the first prompt search, the width and paging steps of the setup, the prompt search after the setup, the entry to the configuration mode and the exit from it, and the save) fails with the limit when the text that it gets is longer, and no write follows the failed read.
/// </summary>
/// <remarks>
/// <para>
/// A flow never draws a conclusion from truncated text, so none of the reads takes the part that was read for the whole text. The long text replaces the answer of the scripted device to one write only, and every other answer is the one of the device, so the failure
/// is the failure of that read. The limit is 300 characters and the long text 2000.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AristaOutputLimitTests
{
	private const int LIMIT = 300;

	private readonly ManualTimeProvider _time = new();

	private static string LongText => "\r\n" + new string('x', 2000) + "arista1#";

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that a first text longer than the limit fails the open with the limit: the first read, which waits for a prompt, does not take the beginning of the text for a prompt, and nothing is written.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheFirstTextExceedsTheOutputLimit_FailsWithTheLimitAndWritesNothing()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		_ = transport.ReadAvailable();
		_ = transport.Emit(LongText);

		// Act
		DeviceOutputLimitExceededException exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => TestSessions.OpenAsync(transport, OptionsWithLimit()));

		// Assert
		Assert.Equal(LIMIT, exception.Limit);
		Assert.DoesNotContain("terminal width 511\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that an answer to the width command, the last setup step, longer than the limit fails the open with the limit, and that the Enter key that reads the base prompt is not written: the read of the width step does not take the part it read for the whole answer.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheWidthAnswerExceedsTheOutputLimit_FailsWithTheLimitAndWritesNoMoreEnter()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		_ = transport.On("terminal width 511\n", LongText);

		// Act
		DeviceOutputLimitExceededException exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => TestSessions.OpenAsync(transport, OptionsWithLimit()));

		// Assert
		Assert.Equal(LIMIT, exception.Limit);
		Assert.Equal("terminal width 511\n", transport.Writes[^1]);
	}

	/// <summary>
	/// Verifies that an answer to the paging command longer than the limit fails the open with the limit, and that the width command is not written: the read of the paging step does not take the part it read for the whole answer.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenThePagingAnswerExceedsTheOutputLimit_FailsWithTheLimitAndWritesNoWidthCommand()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		_ = transport.On("terminal length 0\n", LongText);

		// Act
		DeviceOutputLimitExceededException exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => TestSessions.OpenAsync(transport, OptionsWithLimit()));

		// Assert
		Assert.Equal(LIMIT, exception.Limit);
		Assert.Equal("terminal length 0\n", transport.Writes[^1]);
	}

	/// <summary>
	/// Verifies that the text that follows the Enter key after the setup, when it is longer than the limit, fails the open with the limit: the search for the base prompt does not take a part of the text for the prompt.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenThePromptSearchAfterTheSetupExceedsTheOutputLimit_FailsWithTheLimit()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		Func<string, IReadOnlyList<ScriptChunk>?> inner = transport.Responder!;
		int enters = 0;
		transport.Responder = write => write == "\n" && ++enters == 2 ? [new ScriptChunk(LongText)] : inner(write);

		// Act
		DeviceOutputLimitExceededException exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => TestSessions.OpenAsync(transport, OptionsWithLimit()));

		// Assert
		Assert.Equal(LIMIT, exception.Limit);
		Assert.Equal(["\n", "terminal length 0\n", "terminal width 511\n", "\n"], transport.Writes);
	}

	/// <summary>
	/// Verifies that an answer to <c>configure terminal</c> longer than the limit fails the entry to the configuration mode with the limit: the read to the configuration prompt does not take a part of the text for the prompt.
	/// </summary>
	[Fact]
	public async Task EnterConfigModeAsync_WhenTheAnswerExceedsTheOutputLimit_FailsWithTheLimit()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, OptionsWithLimit());
		_ = transport.On("configure terminal\n", LongText);

		// Act
		DeviceOutputLimitExceededException exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => session.EnterConfigModeAsync(null, Ct));

		// Assert
		Assert.Equal(LIMIT, exception.Limit);
	}

	/// <summary>
	/// Verifies that an answer to <c>end</c> longer than the limit fails the exit from the configuration mode with the limit.
	/// </summary>
	[Fact]
	public async Task ExitConfigModeAsync_WhenTheAnswerExceedsTheOutputLimit_FailsWithTheLimit()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, OptionsWithLimit());
		_ = await session.EnterConfigModeAsync(null, Ct);
		_ = transport.On("end\n", LongText);

		// Act
		DeviceOutputLimitExceededException exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => session.ExitConfigModeAsync(Ct));

		// Assert
		Assert.Equal(LIMIT, exception.Limit);
	}

	/// <summary>
	/// Verifies that an answer to the copy command of the save longer than the limit fails the save with the limit: the read of the reply does not take a part of the text for the whole reply, and the save is not counted as done.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheAnswerToTheSaveExceedsTheOutputLimit_FailsWithTheLimit()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, OptionsWithLimit());
		_ = transport.On("copy running-config startup-config\n", LongText);

		// Act
		DeviceOutputLimitExceededException exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => session.SendConfigAsync(["vlan 100"], new ConfigOptions { SaveAfter = true }, Ct));

		// Assert
		Assert.Equal(LIMIT, exception.Limit);
		Assert.Equal(0, device.SaveCount);
	}

	private DeviceConnectionOptions OptionsWithLimit() =>
		new()
		{
			Host = "device.example.com",
			DriverRegistry = AllDrivers.Registry,
			Port = 22,
			DeviceType = "arista_eos",
			Transport = TransportDescriptor.ForSshLike(),
			Username = "netops",
			Password = TestSessions.PASSWORD,
			PrivilegedModeSecret = TestSessions.SECRET,
			TimeProvider = _time,
			MaxBufferedOutputLength = LIMIT,
		};
}
