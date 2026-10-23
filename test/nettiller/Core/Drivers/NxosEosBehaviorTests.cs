// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// The behaviours that the engine proves for every platform, proved again on the two families that share the Cisco pieces with their own prompts: the question for the enable secret, the prompt that arrives
/// late or stale, the lines counted as sent, the messages that carry no device text, and the output that is cut at the limit.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NxosEosBehaviorTests
{
	private const string SECRET = "s3cret";

	private static readonly TimeSpan _questionDelay = TimeSpan.FromSeconds(2);

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private ScriptedDeviceTransport Attach(string deviceType) => deviceType switch
	{
		"cisco_nxos" => new NxosScript("host", startPrivileged: true).Attach(_time),
		"arista_eos" => new EosScript("host", startPrivileged: true).Attach(_time),
		_ => throw new ArgumentOutOfRangeException(nameof(deviceType), deviceType, "No script for this device type."),
	};

	/// <summary>
	/// Verifies that a line that mentions the password and ends in a colon, before the question itself, is not taken for the question. The secret is typed once, and only after the device asked for it at the
	/// end of its output. Fails on a question pattern that is anchored to the end of a line and not of the text.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("cisco_nxos")]
	[InlineData("arista_eos")]
	public async Task EnableAsync_WhenAnEarlierLineMentionsThePassword_TypesTheSecretOnlyAtTheQuestion(string deviceType)
	{
		// Arrange
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, "host>");
		TimeSpan? secretWrittenAt = null;
		bool privileged = false;
		transport.Responder = write =>
		{
			switch (write)
			{
				case "terminal width 511\n":
					return [new ScriptChunk("terminal width 511\r\nWidth set to 511 characters\r\nhost>")];
				case "terminal length 0\n":
					return [new ScriptChunk("terminal length 0\r\nPagination disabled.\r\nhost>")];
				case "enable\n":
					return
					[
						new ScriptChunk("enable\r\n% Notice: change the enable password every ninety days, and type it at the prompt:\r\n"),
						new ScriptChunk("Password: ", _questionDelay),
					];
				case SECRET + "\n":
					secretWrittenAt = _time.Elapsed;
					privileged = true;
					transport.Prompt = "host#";
					return [new ScriptChunk("\r\nhost#")];
				case "\n" when privileged:
					return [new ScriptChunk("\r\nhost#")];
				default:
					return null;
			}
		};
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, _time);
		TimeSpan askedAt = _time.Elapsed;

		// Act
		_ = await session.EnableAsync(Ct);

		// Assert
		Assert.Equal(1, transport.Writes.Count(static write => write == SECRET + "\n"));
		Assert.NotNull(secretWrittenAt);
		Assert.True(secretWrittenAt - askedAt >= _questionDelay, "The secret was typed before the device asked for it.");
		Assert.True(await session.IsEnabledAsync(Ct));
	}

	/// <summary>
	/// Verifies that a configuration prompt that is still buffered from an earlier command cannot answer the mode check. The buffer is cleared before the Enter key is written, so the device that answers the Enter key
	/// later than the settle time (400 ms against 200 ms) is read at its own prompt. Fails on a probe that does not clear the buffer first.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("cisco_nxos")]
	[InlineData("arista_eos")]
	public async Task IsInConfigModeAsync_WhenAStaleConfigurationPromptIsBuffered_AnswersFromTheNewPrompt(string deviceType)
	{
		// Arrange
		ScriptedDeviceTransport transport = Attach(deviceType);
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, _time);
		transport.Emit("\r\nhost(config)#");
		transport.On("\n", [new ScriptChunk("\r\nhost#", TimeSpan.FromMilliseconds(400))]);

		// Act
		bool inConfig = await session.IsInConfigModeAsync(Ct);

		// Assert
		Assert.False(inConfig);
	}

	/// <summary>
	/// Verifies that a prompt repainted a moment after the answer is part of it. The privileged prompt, repainted 150 ms behind a stale configuration prompt, is the last one and wins. Fails on a read that ends at the
	/// first prompt.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("cisco_nxos")]
	[InlineData("arista_eos")]
	public async Task IsInConfigModeAsync_WhenTheLastPromptArrivesAfterAShortGap_UsesTheLastOne(string deviceType)
	{
		// Arrange
		ScriptedDeviceTransport transport = Attach(deviceType);
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, _time);
		transport.On("\n", [new ScriptChunk("\r\nhost(config)#"), new ScriptChunk("\r\nhost#", TimeSpan.FromMilliseconds(150))]);

		// Act
		bool inConfig = await session.IsInConfigModeAsync(Ct);

		// Assert
		Assert.False(inConfig);
	}

	/// <summary>
	/// Verifies that a line counts as sent only once it was written. When the channel is gone before the second line, the count is the one line that went out and the second line is not written.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("cisco_nxos")]
	[InlineData("arista_eos")]
	public async Task SendConfigAsync_WhenTheChannelIsGoneBeforeALine_CountsOnlyTheLinesThatWereWritten(string deviceType)
	{
		// Arrange
		ScriptedDeviceTransport transport = Attach(deviceType);
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, _time);
		_ = transport.OnRegex(
			"^hostname a\n$",
			_ =>
			{
				transport.Close();
				return [new ScriptChunk("hostname a\r\nhost(config)#")];
			});

		// Act
		_ = await Assert.ThrowsAnyAsync<Exception>(() => session.SendConfigAsync(["hostname a", "hostname b"], null, Ct));

		// Assert
		Assert.Equal(1, session.ConfigLinesSent);
		Assert.DoesNotContain("hostname b\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that a send that cannot enter the configuration mode has written no line, and the count of the earlier send does not stay behind.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("cisco_nxos")]
	[InlineData("arista_eos")]
	public async Task SendConfigAsync_WhenTheConfigurationModeIsNotEntered_CountsNoLine(string deviceType)
	{
		// Arrange
		ScriptedDeviceTransport transport = Attach(deviceType);
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, _time);
		_ = await session.SendConfigAsync(["hostname a", "hostname b"], null, Ct);
		Assert.Equal(2, session.ConfigLinesSent);
		transport.On("configure terminal\n", "configure terminal\r\n% Configuration locked by another session\r\nhost#");

		// Act
		_ = await Assert.ThrowsAnyAsync<NetTillerException>(() => session.SendConfigAsync(["hostname c"], null, Ct));

		// Assert
		Assert.Equal(0, session.ConfigLinesSent);
		Assert.DoesNotContain("hostname c\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that a configuration line whose echo never arrives reports a timeout whose message and rendered form carry no text of the line, which can hold a secret.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("cisco_nxos")]
	[InlineData("arista_eos")]
	public async Task SendConfigAsync_WhenTheEchoNeverArrives_DoesNotLeakTheCommand(string deviceType)
	{
		// Arrange
		const string COMMAND = "username admin secret 0 Sup3r.S3cret";
		ScriptedDeviceTransport transport = Attach(deviceType);
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, _time);

		// The device swallows the line without echoing it.
		transport.On(COMMAND + "\n", string.Empty);

		// Act
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(
			() => session.SendConfigAsync([COMMAND], new ConfigOptions { ReadTimeout = TimeSpan.FromSeconds(2) }, Ct));

		// Assert
		Assert.DoesNotContain("Sup3r", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("Sup3r", exception.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a reply to the save that is longer than the limit is not judged: the save fails with the limit and the shell state is not declared known, so a truncated reply is never taken for a success. Fails on a
	/// save that judges the part of the reply that was read.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("cisco_nxos")]
	[InlineData("arista_eos")]
	public async Task SaveConfigAsync_WhenTheReplyExceedsTheOutputLimit_FailsInsteadOfJudgingATruncatedReply(string deviceType)
	{
		// Arrange
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			DriverRegistry = AllDrivers.Registry,
			Port = 22,
			DeviceType = deviceType,
			Transport = TransportDescriptor.ForSshLike(),
			Username = "netops",
			Password = TestSessions.PASSWORD,
			PrivilegedModeSecret = TestSessions.SECRET,
			TimeProvider = _time,
			MaxBufferedOutputLength = 400,
		};
		ScriptedDeviceTransport transport = Attach(deviceType);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, options);
		transport.On("copy running-config startup-config\n", "copy running-config startup-config\r\n" + new string('#', 2000) + "\r\nhost#");

		// Act
		DeviceOutputLimitExceededException exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => session.SaveConfigAsync(cancellationToken: Ct));
		session.NoteOperationFailure(exception);

		// Assert
		Assert.Equal(400, exception.Limit);
		Assert.False(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies, for a reply that floods after the echo of the command was read on its own: the read of the reply, which is the second read of the save, fails with the limit too. Fails on a save that stops
	/// checking the second read for the limit, which the test above cannot see because its echo and its flood arrive together.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("cisco_nxos")]
	[InlineData("arista_eos")]
	public async Task SaveConfigAsync_WhenTheFloodFollowsTheEchoInALaterChunk_FailsInsteadOfJudgingATruncatedReply(string deviceType)
	{
		// Arrange
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			DriverRegistry = AllDrivers.Registry,
			Port = 22,
			DeviceType = deviceType,
			Transport = TransportDescriptor.ForSshLike(),
			Username = "netops",
			Password = TestSessions.PASSWORD,
			PrivilegedModeSecret = TestSessions.SECRET,
			TimeProvider = _time,
			MaxBufferedOutputLength = 400,
		};
		ScriptedDeviceTransport transport = Attach(deviceType);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, options);
		transport.On(
			"copy running-config startup-config\n",
			[
				new ScriptChunk("copy running-config startup-config\r\n"),
				new ScriptChunk(new string('#', 2000) + "\r\nhost#", TimeSpan.FromMilliseconds(500)),
			]);

		// Act
		DeviceOutputLimitExceededException exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => session.SaveConfigAsync(cancellationToken: Ct));
		session.NoteOperationFailure(exception);

		// Assert
		Assert.Equal(400, exception.Limit);
		Assert.False(session.IsShellStateKnown);
	}
}
