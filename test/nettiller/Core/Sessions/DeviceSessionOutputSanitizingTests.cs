// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of how <see cref="DeviceSession.SendCommandAsync"/> and <see cref="DeviceSession.StripPrompt"/> clean the text of a reply: which first line counts as the echo of the command, which last line counts as the
/// prompt, what happens to a first line that was repainted when a search pattern was given, and how the context lines of a platform are treated.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceSessionOutputSanitizingTests
{
	private const string CONTEXT_LINE = @"^[ \t]*\[edit[^\]\r\n]*\][ \t\r]*$";

	private static readonly CommandOptions _noChecks = new() { VerifyCommandEcho = false, RefreshPrompt = false };

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private async Task<(DeviceSession Session, ScriptedDeviceTransport Transport)> OpenIosAsync()
	{
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		return (session, transport);
	}

	private Task<DeviceSession> OpenModalAsync(PlatformDescriptor descriptor) => DescriptorDriver.OpenAsync(descriptor, new ModalDevice(_time).Transport, _time);

	#region Taking the echo off the first line

	/// <summary>
	/// Verifies that the echo leaves the output only when asked, and that a line of data that mentions the command stays.
	/// </summary>
	/// <param name="strip">Whether the echo is stripped.</param>
	/// <param name="expected">The expected output.</param>
	/// <returns>A task that completes when the output was asserted.</returns>
	[Theory]
	[InlineData(true, "notes about show x\nshow x")]
	[InlineData(false, "show x\nnotes about show x\nshow x")]
	public async Task SendCommandAsync_RemovesTheEchoLineOnlyWhenAsked(bool strip, string expected)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenIosAsync();
		await using DeviceSession scope = session;
		transport.On("show x\n", "show x\r\nnotes about show x\r\nshow x\r\nrouter#");

		// Act
		CommandResult result = await session.SendCommandAsync("show x", new CommandOptions { StripCommandEcho = strip }, Ct);

		// Assert
		Assert.Equal(expected, result.Output);
	}

	/// <summary>
	/// Verifies that without echo verification only an echo line is removed: a first line of data that mentions the command stays.
	/// </summary>
	/// <param name="reply">What the device prints.</param>
	/// <param name="expected">The expected output.</param>
	/// <returns>A task that completes when the output was asserted.</returns>
	[Theory]
	[InlineData("the show x command\r\nrouter#", "the show x command")]
	[InlineData("show x is not supported\r\nrouter#", "show x is not supported")]
	[InlineData("router# show x\r\ndata\r\nrouter#", "data")]
	[InlineData("show x\r\ndata\r\nrouter#", "data")]
	public async Task SendCommandAsync_WithoutVerification_RemovesOnlyAnEchoLine(string reply, string expected)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenIosAsync();
		await using DeviceSession scope = session;
		transport.On("show x\n", reply);

		// Act
		CommandResult result = await session.SendCommandAsync("show x", _noChecks, Ct);

		// Assert
		Assert.Equal(expected, result.Output);
	}

	/// <summary>
	/// Verifies that only the echo of the command ends the wait for it: the echo of a longer command and the prompts in front of it are dropped, and what follows the echo is kept.
	/// </summary>
	/// <returns>A task that completes when the output was asserted.</returns>
	[Fact]
	public async Task SendCommandAsync_WithLeftOverTextInFrontOfTheEcho_ReturnsOnlyTheReplyToTheCommand()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenIosAsync();
		await using DeviceSession scope = session;
		transport.On("show x\n", "router# show xy\r\nstale\r\nrouter#show x\r\nfresh\r\nrouter#");

		// Act
		CommandResult result = await session.SendCommandAsync("show x", null, Ct);

		// Assert
		Assert.Equal("fresh", result.Output);
	}

	#endregion

	#region Taking the prompt off the last line

	/// <summary>
	/// Verifies that only a prompt line of this device is taken off the end of a text.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="expected">The text without its prompt.</param>
	/// <returns>A task that completes when the text was asserted.</returns>
	[Theory]
	[InlineData("a\nrouter#", "a")]
	[InlineData("a\nrouter(config-if)# ", "a")]
	[InlineData("router#", "")]
	[InlineData("a\nuses router#", "a\nuses router#")]
	[InlineData("a\nrouter#x", "a\nrouter#x")]
	[InlineData("a\nswitch#", "a\nswitch#")]
	[InlineData("a\nrouter# show x", "a\nrouter# show x")]
	[InlineData("a\nb", "a\nb")]
	public async Task StripPrompt_TakesOffThePromptLineOnly(string text, string expected)
	{
		// Arrange
		(DeviceSession session, _) = await OpenIosAsync();
		await using DeviceSession scope = session;

		// Act
		string result = session.StripPrompt(text);

		// Assert
		Assert.Equal(expected, result);
	}

	/// <summary>
	/// Verifies that on a platform without a base prompt the prompt of the device is still taken off the output.
	/// </summary>
	/// <returns>A task that completes when the output was asserted.</returns>
	[Fact]
	public async Task SendCommandAsync_OnAPlatformWithoutABasePrompt_TakesOffThePromptTheDeviceHas()
	{
		// Arrange
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, "host$ ");
		transport.On("\n", "\r\nhost$ ");
		transport.On("show x\n", "show x\r\nout\r\nhost$ ");
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("generic", _time));

		// Act
		CommandResult result = await session.SendCommandAsync("show x", null, Ct);

		// Assert
		Assert.Equal(string.Empty, session.BasePrompt);
		Assert.Equal("out", result.Output);
	}

	/// <summary>
	/// Verifies that a platform that takes every prompt line off removes the lines that begin with the prompt and keeps the lines that only mention the base prompt.
	/// </summary>
	/// <returns>A task that completes when the text was asserted.</returns>
	[Fact]
	public async Task StripPrompt_WithEveryPromptLine_KeepsTheLinesThatOnlyMentionTheBasePrompt()
	{
		// Arrange
		PlatformDescriptor ios = VendorDescriptors.CiscoIos();
		CiscoIosScript device = new("router", startPrivileged: true);
		await using DeviceSession session = await DescriptorDriver.OpenAsync(ios with { Prompt = ios.Prompt with { StripsEveryPromptLine = true } }, device.Attach(_time), _time);

		// Act
		string result = session.StripPrompt("a\nuses router here\nrouter# show x\nc\nsee router#\nrouter(config)# end\nrouter uptime is 1 week\nrouter#");

		// Assert
		Assert.Equal("a\nuses router here\nc\nsee router#\nrouter uptime is 1 week", result);
	}

	/// <summary>
	/// Verifies that white space in front of the terminator belongs to the base prompt, and that the reply and the output still end at the prompt in every mode.
	/// </summary>
	/// <returns>A task that completes when the output was asserted.</returns>
	[Fact]
	public async Task SendCommandAsync_WithASpaceBeforeTheTerminator_KeepsItInTheBasePrompt()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenIosAsync();
		await using DeviceSession scope = session;
		transport.On("\n", "\r\nHOST-1 # ");
		transport.On("show x\n", "show x\r\nout\r\nHOST-1 (config) # ");
		_ = await session.RunDriverAsync((context, token) => context.RebasePromptAsync(token), Ct);

		// Act
		CommandResult result = await session.SendCommandAsync("show x", null, Ct);

		// Assert
		Assert.Equal("HOST-1 ", session.BasePrompt);
		Assert.Equal("out", result.Output);
		Assert.Equal("HOST-1 (config) #", result.Prompt);
	}

	#endregion

	#region A search pattern and a repainted first line

	/// <summary>
	/// Verifies that a redrawn echo line leaves neither a prompt nor control characters in the output, and that later lines stay as printed.
	/// </summary>
	/// <param name="reply">What the device prints.</param>
	/// <returns>A task that completes when the output was asserted.</returns>
	[Theory]
	[InlineData("show long command\b\b\b\brouter#\r\nab\bc\r\nrouter#")]
	[InlineData("show long command\rrouter# show long command\r\nab\bc\r\nrouter#")]
	[InlineData("show long command\r\r\rrouter# show long command\r\nab\bc\r\nrouter#")]
	[InlineData("show long comm \r\nand\r\nab\bc\r\nrouter#")]
	[InlineData("show long\b command\r\nab\bc\r\nrouter#")]
	public async Task SendCommandAsync_WithARedrawnEchoLine_ReturnsTheOutputOnly(string reply)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenIosAsync();
		await using DeviceSession scope = session;
		transport.On("show long command\n", reply);

		// Act
		CommandResult result = await session.SendCommandAsync("show long command", null, Ct);

		// Assert
		Assert.Equal("ab\bc", result.Output);
	}

	/// <summary>
	/// Verifies that a prompt that is repainted on the echo line does not end the reply, also when the output arrives later.
	/// </summary>
	/// <returns>A task that completes when the output was asserted.</returns>
	[Fact]
	public async Task SendCommandAsync_WithAPromptRepaintedOnTheEchoLine_WaitsForThePromptAfterTheOutput()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenIosAsync();
		await using DeviceSession scope = session;
		transport.On("show x\n", [new ScriptChunk("show x\b\b\brouter#"), new ScriptChunk("\r\nline\r\nrouter#", TimeSpan.FromSeconds(1))]);

		// Act
		CommandResult result = await session.SendCommandAsync("show x", null, Ct);

		// Assert
		Assert.Equal("line", result.Output);
	}

	#endregion

	#region The prompt the reply ends at

	/// <summary>
	/// Verifies that the reply ends at the prompt the device has when the command is sent, also after a change the session did not make.
	/// </summary>
	/// <returns>A task that completes when the result was asserted.</returns>
	[Fact]
	public async Task SendCommandAsync_AfterTheNameChanged_EndsAtTheNewPrompt()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenIosAsync();
		await using DeviceSession scope = session;
		transport.On("\n", "\r\nrenamed#");
		transport.On("show x\n", "show x\r\nout\r\nrenamed# ");

		// Act
		CommandResult result = await session.SendCommandAsync("show x", null, Ct);

		// Assert
		Assert.Equal("out", result.Output);
		Assert.Equal("renamed#", result.Prompt);
	}

	/// <summary>
	/// Verifies that commands that change the mode end at the prompt of the mode they enter.
	/// </summary>
	/// <returns>A task that completes when the prompts were asserted.</returns>
	[Fact]
	public async Task SendCommandAsync_EnteringAndLeavingAMode_EndsAtThePromptOfEachMode()
	{
		// Arrange
		(DeviceSession session, _) = await OpenIosAsync();
		await using DeviceSession scope = session;

		// Act
		CommandResult entered = await session.SendCommandAsync("configure terminal", null, Ct);
		CommandResult left = await session.SendCommandAsync("end", null, Ct);

		// Assert
		Assert.Equal("router(config)#", entered.Prompt);
		Assert.Equal("router#", left.Prompt);
	}

	/// <summary>
	/// Verifies that with the prompt refresh off, or with a pattern of the caller, nothing but the command is written.
	/// </summary>
	/// <param name="refresh">The refresh option.</param>
	/// <param name="replyEnd">The pattern of the caller, or <see langword="null"/>.</param>
	/// <returns>A task that completes when the writes were asserted.</returns>
	[Theory]
	[InlineData(false, null)]
	[InlineData(true, "router#")]
	public async Task SendCommandAsync_WithoutARefresh_WritesOnlyTheCommand(bool refresh, string? replyEnd)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenIosAsync();
		await using DeviceSession scope = session;
		transport.On("show x\n", "show x\r\nout\r\nrouter#");
		int writesAfterOpen = transport.Writes.Count;

		// Act
		_ = await session.SendCommandAsync("show x", new CommandOptions { RefreshPrompt = refresh, ReplyEndPattern = replyEnd }, Ct);

		// Assert
		Assert.Equal(["show x\n"], transport.Writes.Skip(writesAfterOpen));
	}

	/// <summary>
	/// Verifies that nothing is written before a command that changes the context, and that the new prompt is learned after it.
	/// </summary>
	/// <returns>A task that completes when the writes were asserted.</returns>
	[Fact]
	public async Task SendCommandAsync_WithAContextCommand_LearnsThePromptAfterIt()
	{
		// Arrange
		PlatformDescriptor ios = VendorDescriptors.CiscoIos();
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await DescriptorDriver.OpenAsync(ios with { Prompt = ios.Prompt with { ContextSwitchPattern = "^changeto " } }, transport, _time);
		transport.On("changeto x\n", "changeto x\r\nother#");
		transport.On("\n", "\r\nother#");
		int writesAfterOpen = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync("changeto x", null, Ct);

		// Assert
		Assert.Equal(["changeto x\n", "\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Equal("other#", result.Prompt);
		Assert.Equal("other", session.BasePrompt);
		Assert.Equal(string.Empty, result.Output);
	}

	/// <summary>
	/// Verifies that a pager is left with its quit key, that the call fails, and that the session stays usable.
	/// </summary>
	/// <returns>A task that completes when the failure was asserted.</returns>
	[Fact]
	public async Task SendCommandAsync_AtAPager_QuitsItAndThrows()
	{
		// Arrange
		PlatformDescriptor ios = VendorDescriptors.CiscoIos();
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await DescriptorDriver.OpenAsync(ios with { Prompt = ios.Prompt with { PagerPattern = @"--More--[ ]*\z" } }, transport, _time);
		transport.On("show x\n", "show x\r\npage\r\n--More-- ");
		transport.On("q", "\r\nrouter#");
		int writesAfterOpen = transport.Writes.Count;

		// Act
		DeviceReadException failure = await Assert.ThrowsAsync<DeviceReadException>(() => session.SendCommandAsync("show x", null, Ct));

		// Assert
		Assert.False(failure.IsRetriable);
		Assert.True(session.IsShellStateKnown);
		Assert.Equal(["\n", "show x\n", "q"], transport.Writes.Skip(writesAfterOpen));
	}

	/// <summary>
	/// Verifies that a device whose prompt is only a terminator stays usable.
	/// </summary>
	/// <returns>A task that completes when the output was asserted.</returns>
	[Fact]
	public async Task SendCommandAsync_WithABareTerminatorPrompt_ReturnsTheOutput()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenIosAsync();
		await using DeviceSession scope = session;
		transport.On("\n", "\r\n#");
		transport.On("show x\n", "show x\r\nout\r\n#");
		_ = await session.RunDriverAsync((context, token) => context.RebasePromptAsync(token), Ct);

		// Act
		CommandResult result = await session.SendCommandAsync("show x", null, Ct);

		// Assert
		Assert.Equal("#", session.BasePrompt);
		Assert.Equal("out", result.Output);
	}

	/// <summary>
	/// Verifies that a suffix rule that takes the whole name leaves the session usable.
	/// </summary>
	/// <returns>A task that completes when both commands were asserted.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenTheSuffixRuleIsTheWholeName_StillEndsAtThePrompt()
	{
		// Arrange
		PlatformDescriptor ios = VendorDescriptors.CiscoIos();
		CiscoIosScript device = new("router", startPrivileged: true);
		device.ShowOutputs["show x"] = ["out"];
		await using DeviceSession session = await DescriptorDriver.OpenAsync(ios with { Prompt = ios.Prompt with { BasePromptStrip = "router" } }, device.Attach(_time), _time);

		// Act
		CommandResult first = await session.SendCommandAsync("show x", null, Ct);
		CommandResult second = await session.SendCommandAsync("show x", null, Ct);

		// Assert
		Assert.Equal(string.Empty, session.BasePrompt);
		Assert.StartsWith("out", first.Output, StringComparison.Ordinal);
		Assert.Equal(first.Output, second.Output);
	}

	#endregion

	#region Context lines and repeated prompt lines

	/// <summary>
	/// Verifies the edges of the context line a platform prints above its prompt: it goes with the prompt line, one line only, with an indent and with a carriage return before the line break, and a last line that is
	/// a context line goes without a prompt line after it; another prompt line takes nothing off.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="expected">The text without the prompt.</param>
	[Theory]
	[InlineData("a\r\n[edit]\r\nrouter>", "a\r")]
	[InlineData("a\n  [edit]\nrouter>", "a")]
	[InlineData("[edit]\n[edit]\nrouter>", "[edit]")]
	[InlineData("a\n[edit]", "a")]
	[InlineData("a\n[edit]\nswitch>", "a\n[edit]\nswitch>")]
	public async Task StripPrompt_WithAContextLinePattern_TakesOffOneContextLineWithThePrompt(string text, string expected)
	{
		// Arrange
		PlatformDescriptor ios = VendorDescriptors.CiscoIos();
		await using DeviceSession session = await OpenModalAsync(ios with { Prompt = ios.Prompt with { ContextLinePattern = CONTEXT_LINE } });

		// Act
		string result = session.StripPrompt(text);

		// Assert
		Assert.Equal(expected, result);
	}

	#endregion
}
