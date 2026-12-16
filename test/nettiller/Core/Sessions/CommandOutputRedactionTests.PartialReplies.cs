// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Core.Sessions;

public sealed partial class CommandOutputRedactionTests
{
	#region Replies that are not whole

	/// <summary>
	/// Verifies that a quiet-period read that ends inside a line has that line masked, that the session then counts the reply as open, and that such a session is not reused.
	/// </summary>
	[Fact]
	public async Task ATimingReadThatEndsInsideALine_MasksThatLineAndLeavesTheReplyOpen()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Cisco(time);
		AnswerPartially(transport);
		await using DeviceSession session = await RedactedSessionAsync(time, transport, ConfigRedaction.Default);

		// Act
		CommandResult result = await session.SendCommandAsync("show part", new CommandOptions { ReadUntilQuiet = true }, Ct);

		// Assert
		Assert.Equal("hostname r1\n<redacted>", Normalized(result.Output));
		Assert.True(session.IsReplyOpen);
		Assert.False(session.IsReusable);
	}

	/// <summary>
	/// Verifies that without redaction such a read changes nothing about the session.
	/// </summary>
	[Fact]
	public async Task ATimingReadThatEndsInsideALine_WithoutRedaction_LeavesTheSessionAsItWas()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Cisco(time);
		AnswerPartially(transport);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, time);

		// Act
		CommandResult result = await session.SendCommandAsync("show part", new CommandOptions { ReadUntilQuiet = true }, Ct);

		// Assert
		Assert.Equal("hostname r1\ntoken-value PARTIAL4", Normalized(result.Output));
		Assert.False(session.IsReplyOpen);
		Assert.True(session.IsReusable);
	}

	/// <summary>
	/// Verifies that the reply after one that was not whole is masked whole, because the rest of that one is in it without the words that came before, and that the reply after it is not.
	/// </summary>
	[Fact]
	public async Task TheReplyAfterOneThatWasNotWhole_IsMaskedWhole()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Cisco(time);
		AnswerPartially(transport);
		_ = transport.OnRegex("^show next", static _ => [new ScriptChunk("show next\r\n SECRETTAIL\r\nhostname r2\r\nrouter#")]);
		await using DeviceSession session = await RedactedSessionAsync(time, transport, ConfigRedaction.Default);
		_ = await session.SendCommandAsync("show part", new CommandOptions { ReadUntilQuiet = true }, Ct);

		// Act
		CommandResult next = await session.SendCommandAsync("show next", cancellationToken: Ct);
		CommandResult after = await session.SendCommandAsync("show host", cancellationToken: Ct);

		// Assert
		AssertAllMasked(next.Output);
		Assert.Equal("hostname r3", Normalized(after.Output));
		Assert.False(session.IsReplyOpen);
	}

	/// <summary>
	/// Verifies that a key block that a read split between two lines does not show its body in the next reply, which has no marker of the block.
	/// </summary>
	[Fact]
	public async Task TheRestOfABlockThatWasSplitAtALineEnd_IsMasked()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Cisco(time);
		_ = transport.OnRegex("^show key", static _ => [new ScriptChunk("show key\r\n-----BEGIN RSA PRIVATE KEY-----\r\nAAAAKEYBODY\r\n")]);
		_ = transport.OnRegex("^show next", static _ => [new ScriptChunk("show next\r\nBBBBKEYBODY\r\nrouter#")]);
		await using DeviceSession session = await RedactedSessionAsync(time, transport, ConfigRedaction.Default);

		// Act
		CommandResult first = await session.SendCommandAsync("show key", new CommandOptions { ReadUntilQuiet = true }, Ct);
		CommandResult next = await session.SendCommandAsync("show next", cancellationToken: Ct);

		// Assert
		Assert.DoesNotContain("KEYBODY", first.Output, StringComparison.Ordinal);
		AssertAllMasked(next.Output);
	}

	/// <summary>
	/// Verifies that the output of a configuration send that follows a reply that was not whole is masked.
	/// </summary>
	[Fact]
	public async Task AConfigSendAfterAReplyThatWasNotWhole_IsMaskedWhole()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Cisco(time);
		AnswerPartially(transport);
		await using DeviceSession session = await RedactedSessionAsync(time, transport, ConfigRedaction.Default);
		_ = await session.EnterConfigModeAsync(cancellationToken: Ct);
		_ = await session.SendCommandAsync("show part", new CommandOptions { ReadUntilQuiet = true }, Ct);

		// Act
		ConfigResult result = await session.SendConfigAsync(["snmp-server location lab"], new ConfigOptions { EnterConfigMode = false, ExitConfigMode = false }, Ct);

		// Assert
		AssertAllMasked(result.Output);
		Assert.False(session.IsReplyOpen);
	}

	/// <summary>
	/// Verifies that the exception of a line that the device refuses after a reply that was not whole carries a masked output.
	/// </summary>
	[Fact]
	public async Task ARefusalAfterAReplyThatWasNotWhole_CarriesAMaskedOutput()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Cisco(time, static script => script.RejectedConfig.Add("snmp-server location lab"));
		AnswerPartially(transport);
		await using DeviceSession session = await RedactedSessionAsync(time, transport, ConfigRedaction.Default);
		_ = await session.EnterConfigModeAsync(cancellationToken: Ct);
		_ = await session.SendCommandAsync("show part", new CommandOptions { ReadUntilQuiet = true }, Ct);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(async () => await session.SendConfigAsync(["snmp-server location lab"], new ConfigOptions { EnterConfigMode = false, ExitConfigMode = false }, Ct));

		// Assert
		AssertAllMasked(failure.Output!);
		Assert.Equal("<redacted>", failure.MatchedError);
	}

	/// <summary>
	/// Verifies that the other verbs that hand out a reply follow the same rule.
	/// </summary>
	[Fact]
	public async Task GetConfigAndEnterConfigModeAfterAReplyThatWasNotWhole_AreMaskedWhole()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Cisco(time);
		AnswerPartially(transport);
		await using DeviceSession session = await RedactedSessionAsync(time, transport, ConfigRedaction.Default);

		// Act
		_ = await session.SendCommandAsync("show part", new CommandOptions { ReadUntilQuiet = true }, Ct);
		string config = await session.GetConfigAsync(ConfigSource.Running, new ConfigRetrievalOptions { Command = "show host" }, Ct);
		_ = await session.SendCommandAsync("show part", new CommandOptions { ReadUntilQuiet = true }, Ct);
		string entered = await session.EnterConfigModeAsync(cancellationToken: Ct);

		// Assert
		AssertAllMasked(config);
		AssertAllMasked(entered);
		Assert.False(session.IsReplyOpen);
	}

	/// <summary>
	/// Verifies that an open reply masks every text of a reply that the context hands out, and that only a reply that holds something closes it.
	/// </summary>
	[Fact]
	public async Task AnOpenReply_MasksEveryReplyTextAndIsClosedByAReplyOnly()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time);
		SessionContext context = NewContext(transport, time);
		context.LeaveReplyOpen();
		bool openWithoutRedaction = context.ReplyOpen;
		context.OutputRedaction = ConfigRedaction.Default;
		context.LeaveReplyOpen();

		// Act
		string nothing = context.TakeReply(string.Empty);
		bool stillOpen = context.ReplyOpen;
		string exceptionOutput = context.ScrubReply("hostname r1");
		string? partial = context.TimeoutOf("hostname r1\n", TimeSpan.FromSeconds(1)).PartialOutput;
		string reply = context.TakeReply("hostname r1");
		string next = context.TakeReply("hostname r1");

		// Assert
		Assert.False(openWithoutRedaction);
		Assert.Equal(string.Empty, nothing);
		Assert.True(stillOpen);
		Assert.Equal("<redacted>", exceptionOutput);
		Assert.Equal("<redacted>\n", partial);
		Assert.Equal("<redacted>", reply);
		Assert.Equal("hostname r1", next);
	}

	/// <summary>
	/// Verifies that a raw write leaves the reply open, and that the line written is remembered, so a later repetition of it behind a prompt is masked.
	/// </summary>
	[Fact]
	public async Task WriteAsync_LeavesTheReplyOpenAndRemembersTheLine()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Cisco(time, static script => script.ShowOutputs["show history"] = ["  1 router#acme-badge WRITESECRET"]);
		await using DeviceSession session = await RedactedSessionAsync(time, transport, new ConfigRedaction(expressions: [new Regex(@"^acme-badge (?<secret>\S+)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))]));

		// Act
		await session.WriteAsync("acme-badge WRITESECRET\n", Ct);
		bool open = session.IsReplyOpen;
		CommandResult first = await session.SendCommandAsync("show host", cancellationToken: Ct);
		CommandResult history = await session.SendCommandAsync("show history", cancellationToken: Ct);

		// Assert
		Assert.True(open);
		AssertAllMasked(first.Output);
		Assert.Equal("  1 router#acme-badge <redacted>", Normalized(history.Output));
	}

	/// <summary>
	/// Verifies that a failure that can leave a reply unread leaves it open, and that one that leaves the shell at its prompt does not.
	/// </summary>
	[Fact]
	public async Task AFailedOperation_LeavesTheReplyOpenUnlessTheShellIsAtItsPrompt()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using DeviceSession session = await RedactedSessionAsync(time, Cisco(time), ConfigRedaction.Default);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await session.RunDriverAsync<string>(static (_, _) => throw new DeviceUnsupportedException("not here"), Ct));
		bool afterARefusal = session.IsReplyOpen;
		_ = await Assert.ThrowsAsync<IOException>(async () => await session.RunDriverAsync<string>(static (_, _) => throw new IOException("gone"), Ct));

		// Assert
		Assert.False(afterARefusal);
		Assert.True(session.IsReplyOpen);
	}

	#endregion

	#region Redaction that fails

	/// <summary>
	/// Verifies that a rule that throws after a configuration was written masks the output instead of failing the send, so the change is not reported as not made.
	/// </summary>
	[Fact]
	public async Task AThrowingRuleAfterASend_MasksTheOutput()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using DeviceSession session = await RedactedSessionAsync(time, Cisco(time), Throwing());

		// Act
		ConfigResult result = await session.SendConfigAsync(["snmp-server location lab"], cancellationToken: Ct);

		// Assert
		AssertAllMasked(result.Output);
		Assert.Equal(1, session.ConfigLinesSent);
	}

	/// <summary>
	/// Verifies that a rule that throws while a timeout is reported leaves the timeout what it is, with a masked partial output.
	/// </summary>
	[Fact]
	public async Task AThrowingRuleDuringATimeout_KeepsTheTimeout()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time);
		SessionContext context = NewContext(transport, time);
		context.OutputRedaction = Throwing();

		// Act
		DeviceReadTimeoutException timeout = context.TimeoutOf("hostname r1\r\nmore", TimeSpan.FromSeconds(1));

		// Assert
		Assert.Equal("<redacted>\r\n<redacted>", timeout.PartialOutput);
	}

	#endregion
}
