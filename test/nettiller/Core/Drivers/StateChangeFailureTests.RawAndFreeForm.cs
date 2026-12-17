// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

public sealed partial class StateChangeFailureTests
{
	#region Raw write and raw read

	/// <summary>
	/// Verifies that a raw write that fails is not retriable and counts as sent: the device may have received it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_WhenTheWriteFails_IsNotRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		_ = device.Transport.OnRegex("^reload\n$", static _ => throw new DeviceConnectionException("The connection was lost."));

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.WriteAsync("reload\n", Token));

		// Assert
		AssertFinal(failure, typeof(DeviceConnectionException));
		Assert.True(session.HasSentChanges);
	}

	/// <summary>
	/// Verifies that a pattern that runs out of match time in a raw read after a raw write is not retriable.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	[Trait("Category", "Slow")]
	public async Task ReadAsync_WhenAPatternRunsOutOfMatchTimeAfterARawWrite_IsNotRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device, SlowLineEnds());
		await session.WriteAsync("reload\n", Token);
		_ = device.Transport.Emit(_slowText);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.ReadAsync(Token));

		// Assert
		AssertFinal(failure, typeof(DeviceReadException));
	}

	/// <summary>
	/// Verifies that a channel that closes while the answer to a raw write is read is not retriable.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ReadAsync_WhenTheChannelClosesAfterARawWrite_IsNotRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		_ = device.Transport.OnRegex("^reload\n$", _ =>
		{
			device.Transport.Close();
			return [];
		});
		await session.WriteAsync("reload\n", Token);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.ReadAsync(Token));

		// Assert
		AssertFinal(failure, typeof(DeviceReadException));
	}

	/// <summary>
	/// Verifies that a raw read that follows no raw write stays retriable, after a command of the caller too: it only reads.
	/// </summary>
	/// <param name="rawWriteBeforeTheCommand">Whether a raw write came before the command, which another operation ends.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Category", "Slow")]
	public async Task ReadAsync_WhenAPatternRunsOutOfMatchTimeWithoutARawWrite_IsRetriable(bool rawWriteBeforeTheCommand)
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device, SlowLineEnds());
		if (rawWriteBeforeTheCommand)
		{
			await session.WriteAsync("\n", Token);
		}

		_ = await session.SendCommandAsync("show clock", null, Token);
		_ = device.Transport.Emit(_slowText);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.ReadAsync(Token));

		// Assert
		AssertRetriable(failure, typeof(DeviceReadException));
	}

	/// <summary>
	/// Verifies that a command that the write gate refuses after configuration lines or a raw write of the same session does not report that the device is untouched, while the lines do not count as commands of the caller.
	/// </summary>
	/// <param name="raw">Whether the change is a raw write rather than a configuration send.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendCommandAsync_RefusedAfterAChange_DoesNotReportAnUntouchedDevice(bool raw)
	{
		// Arrange
		CandidateDevice device = new(_time);
		DeviceConnectionOptions options = TestSessions.Options("candidate_test", _time, driverRegistry: DescriptorDriver.RegistryOf(CandidateDescriptors.Base()), writeGate: new DenyingGate("reload"));
		await using DeviceSession session = await TestSessions.OpenAsync(device.Transport, options);
		if (raw)
		{
			await session.WriteAsync("\n", Token);
		}
		else
		{
			_ = await session.SendConfigAsync(["set x"], new ConfigOptions { CommitAfter = true }, Token);
		}

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendCommandAsync("reload", null, Token));

		// Assert
		Assert.Equal(DeviceStateImpact.Unknown, refusal.DeviceStateImpact);
		Assert.True(session.HasSentChanges);
		Assert.False(session.HasSentCommands);
	}

	#endregion

	private static PlatformDescriptor SlowLineEnds()
	{
		PlatformDescriptor stock = CandidateDescriptors.Base();
		return stock with { Terminal = stock.Terminal with { LinefeedPattern = "(?:\r\n)|(?=a)(a+)+$" } };
	}

	#region Free-form paths

	/// <summary>
	/// Verifies that a read timeout of a command of the caller is not retriable: the command can be any command, and the device may have run it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenTheReplyOfACommandTimesOut_IsNotRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		Silence(device, "show clock");

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SendCommandAsync("show clock", null, Token));

		// Assert
		AssertFinal(failure, typeof(DeviceReadTimeoutException));
	}

	/// <summary>
	/// Verifies that a channel that closes after a command of the caller was written, here before its echo, is not retriable, for a command read to the prompt and for one read by time.
	/// </summary>
	/// <param name="readUntilQuiet">Whether the command is read by time and not to the prompt.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendCommandAsync_WhenTheChannelClosesAfterACommand_IsNotRetriable(bool readUntilQuiet)
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		_ = device.Transport.OnRegex("^reload\n$", _ =>
		{
			device.Transport.Close();
			return [];
		});

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SendCommandAsync("reload", new CommandOptions { ReadUntilQuiet = readUntilQuiet, VerifyCommandEcho = true }, Token));

		// Assert
		AssertFinal(failure, typeof(DeviceReadException));
	}

	/// <summary>
	/// Verifies what a command that is read by time says when the channel closes after its echo: a timed read ends when the traffic ends, so it returns what arrived and claims no match.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_TimedAndTheChannelClosesAfterTheEcho_ReturnsWhatArrived()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		_ = device.Transport.OnRegex("^reload\n$", _ =>
		{
			device.Transport.Close();
			return [new ScriptChunk("reload\r\n")];
		});

		// Act
		CommandResult result = await session.SendCommandAsync("reload", new CommandOptions { ReadUntilQuiet = true }, Token);

		// Assert
		Assert.False(result.Failed);
	}

	/// <summary>
	/// Verifies that a failure before the command is written, while the prompt is found, stays retriable.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenFindingThePromptFails_StaysRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		_ = device.Transport.OnRegex("^\n$", _ =>
		{
			device.Transport.Close();
			return [];
		});

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SendCommandAsync("show clock", null, Token));

		// Assert
		NetTillerException classified = Assert.IsAssignableFrom<NetTillerException>(failure);
		Assert.True(classified.IsRetriable);
		Assert.False(session.HasSentCommands);
	}

	/// <summary>
	/// Verifies that a read timeout of a driver's own operation after a write of it is not retriable: the session cannot know which write changes the device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task RunDriverAsync_WhenAReadTimesOutAfterAWrite_IsNotRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		Silence(device, "apply");

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.RunDriverAsync(static (context, token) => ApplyAsync(context, token), Token));

		// Assert
		AssertFinal(failure, typeof(DeviceReadTimeoutException));
	}

	#endregion
}
