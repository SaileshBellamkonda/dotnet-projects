// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the limits and the less travelled paths of a command: the output limit and the read budget, redaction, echo verification of timing reads, a prompt that is only a terminator, and a device that redraws without end.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceSessionCommandFlowTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private async Task<(DeviceSession Session, ScriptedDeviceTransport Transport)> OpenIosAsync(bool? verifyCommandEchoOverride = null)
	{
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("cisco_ios", _time, verifyCommandEchoOverride: verifyCommandEchoOverride));
		return (session, transport);
	}

	private async Task<(DeviceSession Session, ScriptedDeviceTransport Transport)> OpenBarePromptAsync()
	{
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenIosAsync();
		transport.On("\n", "\r\n#");
		_ = await session.RunDriverAsync((context, token) => context.RebasePromptAsync(token), Ct);
		return (session, transport);
	}

	/// <summary>
	/// Verifies that on a device whose prompt is only a terminator a line of the output that starts with it does not end the reply and is not taken for the prompt.
	/// </summary>
	/// <returns>A task that completes when the output was asserted.</returns>
	[Fact]
	public async Task SendCommandAsync_WithABareTerminatorPrompt_KeepsALineThatStartsWithTheTerminator()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenBarePromptAsync();
		await using DeviceSession scope = session;
		transport.On("show x\n", [new ScriptChunk("show x\r\n# a comment"), new ScriptChunk("\r\nend\r\n#", TimeSpan.FromSeconds(1))]);

		// Act
		CommandResult result = await session.SendCommandAsync("show x", null, Ct);
		string stripped = session.StripPrompt("out\n# a comment");

		// Assert
		Assert.Equal("# a comment\nend", result.Output);
		Assert.Equal("out\n# a comment", stripped);
	}

	/// <summary>
	/// Verifies that a device which redraws the echo line over and over is cleaned up without copying the rest of the output for every redraw.
	/// </summary>
	/// <returns>A task that completes when the output and the allocation were asserted.</returns>
	[Fact]
	public async Task SendCommandAsync_WithThousandsOfRedrawnLines_DoesNotCopyTheRestForEachOne()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenIosAsync();
		await using DeviceSession scope = session;
		string redrawn = string.Concat(Enumerable.Repeat("router# show x\r\n", 10_000));
		transport.On("show x\n", "show x\r\n" + redrawn + "out\r\nrouter#");
		long before = GC.GetAllocatedBytesForCurrentThread();

		// Act
		Task<CommandResult> send = session.SendCommandAsync("show x", null, Ct);
		bool onThisThread = send.IsCompleted;
		long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
		CommandResult result = await send;

		// Assert
		Assert.True(onThisThread, "The measurement needs a send that completes on the calling thread.");
		Assert.Equal("out", result.Output);
		Assert.True(allocated < 200_000_000, $"{allocated} bytes were allocated.");
	}

	/// <summary>
	/// Verifies that a reply over the output limit fails the command when the echo alone was within it.
	/// </summary>
	/// <returns>A task that completes when the failure was asserted.</returns>
	[Fact]
	public async Task SendCommandAsync_WithAReplyOverTheLimitAfterTheEcho_Throws()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenIosAsync();
		await using DeviceSession scope = session;
		transport.On("show x\n", [new ScriptChunk("show x\r\n"), new ScriptChunk(new string('a', 100) + "\r\nrouter#", TimeSpan.FromSeconds(1))]);

		// Act
		Task<CommandResult> send = session.SendCommandAsync("show x", new CommandOptions { MaxBufferedOutputLength = 50 }, Ct);

		// Assert
		DeviceOutputLimitExceededException failure = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => send);
		Assert.Equal(50, failure.Limit);
	}

	/// <summary>
	/// Verifies that an echo that uses up the read timeout ends the call, also when the whole reply arrived with it.
	/// </summary>
	/// <returns>A task that completes when the failure was asserted.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenTheEchoUsesUpTheReadTimeout_Throws()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenIosAsync();
		await using DeviceSession scope = session;
		transport.On("show x\n", [new ScriptChunk("show x\r\nout\r\nrouter#", TimeSpan.FromSeconds(5))]);

		// Act
		Task<CommandResult> send = session.SendCommandAsync("show x", new CommandOptions { ReadTimeout = TimeSpan.FromSeconds(5) }, Ct);

		// Assert
		DeviceReadTimeoutException failure = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => send);
		Assert.Contains("end of the reply", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a redacting session masks a last line that the reply pattern cut off before it ended.
	/// </summary>
	/// <returns>A task that completes when the output was asserted.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenRedactingAndTheReplyStopsInsideALine_MasksThatLine()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenIosAsync();
		await using DeviceSession scope = session;
		session.RedactOutputWith(ConfigRedaction.Default);
		transport.On("show x\n", "show x\r\nhostname r1\r\nvalue CUT and more");

		// Act
		CommandResult result = await session.SendCommandAsync("show x", new CommandOptions { ReplyEndPattern = "CUT" }, Ct);

		// Assert
		Assert.Equal("hostname r1\n" + ConfigRedactor.MASK, result.Output);
	}

	/// <summary>
	/// Verifies that the verification setting of the connection also decides for a timing read, in both directions.
	/// </summary>
	/// <param name="verifyOverride">The setting of the connection.</param>
	/// <returns>A task that completes when the outcome was asserted.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SendCommandAsync_InTimingMode_FollowsTheVerificationSettingOfTheConnection(bool verifyOverride)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenIosAsync(verifyOverride);
		await using DeviceSession scope = session;
		transport.On("show x\n", "no echo\r\nrouter#");

		// Act
		Task<CommandResult> send = session.SendCommandAsync("show x", new CommandOptions { ReadUntilQuiet = true, VerifyCommandEcho = !verifyOverride }, Ct);

		// Assert
		if (verifyOverride)
		{
			_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => send);
		}
		else
		{
			Assert.Equal("no echo", (await send).Output);
		}
	}
}
