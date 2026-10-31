// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.TestDoubles;

namespace GoldBull.NetTiller.Drivers.Fortinet;

/// <summary>Tests of the questions a FortiOS device asks in the middle of a send: the session answers none of them and says what was asked.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FortinetQuestionTests
{
	private const string INTERRUPT = "\u0003";

	private const string CONFIRM_QUESTION = "Do you want to continue? (y/n)";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Token => TestSessions.Token;

	[Theory]
	[InlineData(FortinetSpecScript.PASSWORD_QUESTION)]
	[InlineData(CONFIRM_QUESTION)]
	[InlineData(CONFIRM_QUESTION + "  ")]
	[InlineData("This will change the mode.\r\n" + CONFIRM_QUESTION)]
	public async Task SendCommand_AtAQuestion_InterruptsAndQuotesIt(string reply)
	{
		ArgumentNullException.ThrowIfNull(reply);

		FortinetSpecScript device = new(_time);
		await using DeviceSession session = await device.OpenAsync();
		device.Replies.Add("delete admin2", reply);
		int before = device.Transport.Writes.Count;

		DeviceReadException failure = await Assert.ThrowsAsync<DeviceReadException>(() => session.SendCommandAsync("delete admin2", cancellationToken: Token));

		Assert.Contains(reply.Split("\r\n")[^1], failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("argument", failure.Message, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("Nothing was applied", failure.Message, StringComparison.OrdinalIgnoreCase);
		Assert.False(failure.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, failure.DeviceStateImpact);
		Assert.Equal(INTERRUPT, device.Transport.Writes[^1]);
		Assert.Equal(["delete admin2", INTERRUPT], device.Transport.Writes.Skip(before).Select(static write => write.TrimEnd('\n')).Where(static line => line.Length > 0));
		Assert.True(session.IsShellStateKnown);
	}

	[Theory]
	[InlineData(FortinetSpecScript.PASSWORD_QUESTION + "\r\nchanged")]
	[InlineData(CONFIRM_QUESTION + "\r\nnext row")]
	public async Task SendCommand_WhenTheTextOfAQuestionIsFollowedByOutput_ReturnsIt(string reply)
	{
		FortinetSpecScript device = new(_time);
		device.Replies.Add("show", reply + "\r\nlast row");
		await using DeviceSession session = await device.OpenAsync();

		CommandResult result = await session.SendCommandAsync("show", cancellationToken: Token);

		Assert.Contains("last row", result.Output, StringComparison.Ordinal);
		Assert.DoesNotContain(INTERRUPT, device.Transport.Writes);
	}

	[Fact]
	public async Task SendCommand_WithAnExpectPattern_LeavesTheQuestionToTheCaller()
	{
		FortinetSpecScript device = new(_time);
		device.Replies.Add("delete admin2", CONFIRM_QUESTION);
		await using DeviceSession session = await device.OpenAsync();

		CommandResult result = await session.SendCommandAsync("delete admin2", new CommandOptions { ReplyEndPattern = @"\(y/n\)" }, Token);

		Assert.Contains("(y/n)", result.Output, StringComparison.Ordinal);
		Assert.DoesNotContain(INTERRUPT, device.Transport.Writes);
	}

	[Fact]
	public async Task GetConfig_AtAQuestion_FailsWithAnUnknownImpact()
	{
		FortinetSpecScript device = new(_time);
		device.Replies.Add("show full-configuration", CONFIRM_QUESTION);
		await using DeviceSession session = await device.OpenAsync();

		DeviceReadException failure = await Assert.ThrowsAsync<DeviceReadException>(() => session.GetConfigAsync(cancellationToken: Token));

		Assert.Contains(CONFIRM_QUESTION, failure.Message, StringComparison.Ordinal);
		Assert.Equal(DeviceStateImpact.Unknown, failure.DeviceStateImpact);
	}

	[Fact]
	public async Task SendCommand_WhenTheInterruptBringsNoPrompt_NamesTheQuestion()
	{
		FortinetSpecScript device = new(_time) { AnswersInterrupt = false };
		device.Replies.Add("delete admin2", CONFIRM_QUESTION);
		await using DeviceSession session = await device.OpenAsync();

		DeviceReadTimeoutException failure = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.SendCommandAsync("delete admin2", cancellationToken: Token));

		Assert.Contains(CONFIRM_QUESTION, failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(FortinetSpecScript.PASSWORD_QUESTION)]
	[InlineData(CONFIRM_QUESTION)]
	public async Task SendConfig_AtAQuestion_RejectsTheLineAndLeavesTheBlock(string question)
	{
		FortinetSpecScript device = new(_time);
		await using DeviceSession session = await device.OpenAsync();
		device.Replies.Add("set password x", question);

		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["config system admin", "edit admin2", "set password x", "next"], cancellationToken: Token));

		Assert.Equal(question, failure.MatchedError);
		Assert.Equal(2, failure.LineIndex);
		Assert.Equal(0, failure.RetainedLineCount);
		Assert.Equal(["set password x", INTERRUPT, "abort"], device.Lines.TakeLast(3));
		Assert.True(session.IsShellStateKnown);
	}
}
