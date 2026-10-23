// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the prompt probe that <see cref="DeviceSession.SendCommandAsync"/> runs before a command, and of the fallback when it finds nothing: how long the probe waits, which prompt the command is then read to,
/// and what <see cref="DeviceSession.FindPromptAsync"/> accepts as a prompt.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceSessionPromptProbeTests
{
	private const string COMMAND = "show x";

	private static readonly TimeSpan _oneSecond = TimeSpan.FromSeconds(1);

	private static readonly TimeSpan _tenSeconds = TimeSpan.FromSeconds(10);

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private async Task<(DeviceSession Session, ScriptedDeviceTransport Transport)> OpenAsync(TimeSpan? readTimeout = null, TimeSpan? readTimeoutOverride = null)
	{
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("cisco_ios", _time, readTimeout: readTimeout, readTimeoutOverride: readTimeoutOverride));
		return (session, transport);
	}

	private static void AnswerCommand(ScriptedDeviceTransport transport, string ending = "router#") =>
		transport.On(COMMAND + "\n", "show x\r\nline one\r\n" + ending);

	private async Task<TimeSpan> SpentAsync(Func<Task> action)
	{
		TimeSpan before = _time.Elapsed;
		await action();
		return _time.Elapsed - before;
	}

	#region The fallback

	/// <summary>
	/// Verifies that a device which does not answer the probe still gets its command: the command is written after the probe wait, and its output is read to the prompt line of the base prompt.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheProbeIsNotAnswered_RunsTheCommandAfterTheProbeWait()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("\n", string.Empty);
		AnswerCommand(transport);
		int writesAfterOpen = transport.Writes.Count;
		CommandResult? result = null;

		// Act
		TimeSpan spent = await SpentAsync(async () => result = await session.SendCommandAsync(COMMAND, null, Ct));

		// Assert
		Assert.Equal(["\n", "show x\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Equal("line one", result!.Output);
		Assert.StartsWith("router", result.Prompt, StringComparison.Ordinal);
		Assert.InRange(spent, _tenSeconds, _tenSeconds + _oneSecond);
		Assert.Equal("router", session.BasePrompt);
	}

	/// <summary>
	/// Verifies how long the unanswered probe waits: the read timeout of the connection or its override, never the timeout of the call.
	/// </summary>
	/// <param name="connectionSeconds">The read timeout of the connection in seconds, or zero for the default.</param>
	/// <param name="callSeconds">The timeout of the call in seconds, or zero for none.</param>
	/// <param name="overrideSeconds">The override of the connection in seconds, or zero for none.</param>
	/// <param name="expectedSeconds">The time the probe waits.</param>
	[Theory]
	[InlineData(0, 0, 0, 10)]
	[InlineData(4, 2, 0, 4)]
	[InlineData(0, 2, 0, 10)]
	[InlineData(0, 0, 6, 6)]
	public async Task SendCommandAsync_WhenTheProbeIsNotAnswered_WaitsForTheReadTimeoutOfTheConnection(int connectionSeconds, int callSeconds, int overrideSeconds, int expectedSeconds)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync(
			connectionSeconds == 0 ? null : TimeSpan.FromSeconds(connectionSeconds),
			overrideSeconds == 0 ? null : TimeSpan.FromSeconds(overrideSeconds));
		await using DeviceSession scope = session;
		transport.On("\n", string.Empty);
		AnswerCommand(transport);
		CommandOptions options = new() { ReadTimeout = callSeconds == 0 ? null : TimeSpan.FromSeconds(callSeconds) };

		// Act
		TimeSpan spent = await SpentAsync(async () => _ = await session.SendCommandAsync(COMMAND, options, Ct));

		// Assert
		TimeSpan expected = TimeSpan.FromSeconds(expectedSeconds);
		Assert.InRange(spent, expected, expected + _oneSecond);
	}

	/// <summary>
	/// Verifies that an answer to the probe which does not look like a prompt is no better than none: the probe waits out its time and the command then runs.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheProbeIsAnsweredWithPlainText_FallsBackAfterTheProbeWait()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("\n", "just text");
		AnswerCommand(transport);
		CommandResult? result = null;

		// Act
		TimeSpan spent = await SpentAsync(async () => result = await session.SendCommandAsync(COMMAND, null, Ct));

		// Assert
		Assert.Equal("line one", result!.Output);
		Assert.StartsWith("router", result.Prompt, StringComparison.Ordinal);
		Assert.InRange(spent, _tenSeconds, _tenSeconds + _oneSecond);
	}

	/// <summary>
	/// Verifies that an answer to the probe within the probe wait is used at once, and that one after the wait is too late: the probe then ends at its limit.
	/// </summary>
	/// <param name="answerSeconds">When the device answers the probe.</param>
	/// <param name="expectedSeconds">When the command is written.</param>
	[Theory]
	[InlineData(3, 3)]
	[InlineData(11, 10)]
	public async Task SendCommandAsync_WhenTheProbeIsAnsweredLater_WritesTheCommandAtTheAnswerOrAtTheLimit(int answerSeconds, int expectedSeconds)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("\n", [new ScriptChunk("\r\nrouter#", TimeSpan.FromSeconds(answerSeconds))]);
		AnswerCommand(transport);
		CommandResult? result = null;

		// Act
		TimeSpan spent = await SpentAsync(async () => result = await session.SendCommandAsync(COMMAND, null, Ct));

		// Assert
		Assert.Equal("line one", result!.Output);
		Assert.StartsWith("router", result.Prompt, StringComparison.Ordinal);
		TimeSpan expected = TimeSpan.FromSeconds(expectedSeconds);
		Assert.InRange(spent, expected, expected + _oneSecond);
	}

	/// <summary>
	/// Verifies that the prompt the probe found is the one the command is read to: a device that answers the probe with another prompt and ends the command output with its real one never ends the read.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheProbeFindsAnotherPrompt_ReadsToThatPromptAndTimesOut()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("\n", "\r\nother-host#");
		AnswerCommand(transport);

		// Act
		DeviceReadTimeoutException failure = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.SendCommandAsync(COMMAND, null, Ct));

		// Assert
		Assert.Contains("line one", failure.PartialOutput, StringComparison.Ordinal);
		Assert.Equal(NetTillerFailureKind.ReadTimeout, failure.FailureKind);
	}

	/// <summary>
	/// Verifies which text ends the read of a command once the probe found nothing: a line that starts with the base prompt, may carry a mode suffix after it, and ends in a terminator ends it; text that merely
	/// mentions the base prompt does not.
	/// </summary>
	/// <param name="ending">The text the device prints after the output.</param>
	/// <param name="endsTheRead">Whether the read ends.</param>
	[Theory]
	[InlineData("router#", true)]
	[InlineData("router>", true)]
	[InlineData("router(config)#", true)]
	[InlineData("router-2#", true)]
	[InlineData("router #", true)]
	[InlineData("routers#", true)]
	[InlineData("router.lab#", true)]
	[InlineData("router[x]#", true)]
	[InlineData("router#  ", true)]
	[InlineData("xrouter#", false)]
	[InlineData("foo router#", false)]
	[InlineData("Router#", false)]
	[InlineData("router", false)]
	[InlineData("router#x", false)]
	[InlineData("router\r\nfoo#", false)]
	[InlineData("router# ", false)]
	public async Task SendCommandAsync_AfterAnUnansweredProbe_EndsTheReadAtALineOfTheBasePromptOnly(string ending, bool endsTheRead)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("\n", string.Empty);
		AnswerCommand(transport, ending);

		// Act
		Task<CommandResult> send = session.SendCommandAsync(COMMAND, null, Ct);

		// Assert
		if (endsTheRead)
		{
			CommandResult result = await send;
			Assert.Equal("line one", result.Output);
		}
		else
		{
			_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => send);
		}
	}

	#endregion

	#region FindPromptAsync

	/// <summary>
	/// Verifies what the prompt search returns: the last line, trimmed, with its terminator, whatever came before it on the screen.
	/// </summary>
	/// <param name="reply">The text the device prints for the Enter key.</param>
	/// <param name="expected">The prompt.</param>
	[Theory]
	[InlineData("\r\nrouter# ", "router#")]
	[InlineData("\r\nrouter#", "router#")]
	[InlineData("\r\nlast login: yesterday\r\nrouter>", "router>")]
	[InlineData("\r\nrouter(config)#", "router(config)#")]
	public async Task FindPromptAsync_ReturnsTheTrimmedLastLine(string reply, string expected)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("\n", reply);
		string baseBefore = session.BasePrompt;

		// Act
		string prompt = await session.FindPromptAsync(Ct);

		// Assert
		Assert.Equal(expected, prompt);
		Assert.Equal(baseBefore, session.BasePrompt);
	}

	/// <summary>
	/// Verifies that text which does not end in a prompt is not found as one within the read timeout: a line break after the prompt, blanks only, nothing, and text without a terminator all fail the same way.
	/// </summary>
	/// <param name="reply">The text the device prints for the Enter key.</param>
	[Theory]
	[InlineData("\r\nrouter#\r\n")]
	[InlineData("   ")]
	[InlineData("")]
	[InlineData("\r\nno terminator in this text")]
	public async Task FindPromptAsync_WithoutAPromptAtTheEnd_FailsAfterTheReadTimeout(string reply)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("\n", reply);
		string baseBefore = session.BasePrompt;
		TimeSpan before = _time.Elapsed;

		// Act
		DevicePromptNotFoundException failure = await Assert.ThrowsAsync<DevicePromptNotFoundException>(() => session.FindPromptAsync(Ct));

		// Assert
		Assert.Equal(NetTillerFailureKind.PromptNotFound, failure.FailureKind);
		Assert.True(failure.IsRetriable);
		Assert.Equal(DeviceStateImpact.None, failure.DeviceStateImpact);
		Assert.False(string.IsNullOrWhiteSpace(failure.Message));
		Assert.DoesNotContain("in this text", failure.Message, StringComparison.Ordinal);
		Assert.InRange(_time.Elapsed - before, _tenSeconds, _tenSeconds + _oneSecond);
		Assert.Equal(baseBefore, session.BasePrompt);
	}

	#endregion
}
