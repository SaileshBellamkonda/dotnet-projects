// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Drivers;
using GoldBull.NetTiller.TestKit.TestDoubles;

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// What opening a session on the ASA types, what it costs, and how it fails.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoAsaPreparationExchangeTests
{
	private static readonly string[] _withSecret =
		["enable", TestSessions.SECRET, "configure terminal", "terminal width 511", "end", "terminal pager 0"];

	private static readonly string[] _withLogin =
		["login", "netops", TestSessions.PASSWORD, "configure terminal", "terminal width 511", "end", "terminal pager 0"];

	private readonly CiscoAsaExchangeDevice _device = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task OpenAsync_WithASecret_TypesOnlyThePreparationLines()
	{
		// Act
		await using DeviceSession session = await OpenAsync(TestSessions.SECRET);

		// Assert
		Assert.Equal(_withSecret, _device.Lines);
		Assert.True(await session.IsEnabledAsync(Ct));
	}

	[Fact]
	public async Task OpenAsync_WithoutASecret_AnswersTheLoginExchangeOnce()
	{
		// Act
		await using DeviceSession session = await OpenAsync(secret: null);

		// Assert
		Assert.Equal(_withLogin, _device.Lines);
		Assert.True(await session.IsEnabledAsync(Ct));
	}

	[Theory]
	[InlineData(TestSessions.SECRET)]
	[InlineData(null)]
	public async Task OpenAsync_OnAFirewallThatAnswersAtOnce_CostsAtMostElevenQuietWindows(string? secret)
	{
		// Act
		await using DeviceSession session = await OpenAsync(secret);

		// Assert
		Assert.True(_device.Time.Elapsed <= TimeSpan.FromSeconds(2.2), $"The preparation cost {_device.Time.Elapsed}.");
	}

	[Fact]
	public async Task OpenAsync_WhenAQuestionIsDrawnTwice_AnswersItOnce()
	{
		// Arrange
		_device.Replies["login"] = [new ScriptChunk("login\r\nUsername: "), new ScriptChunk("\r\nUsername: ", TimeSpan.FromMilliseconds(50))];
		_device.Replies["netops"] = [new ScriptChunk("netops\r\nPassword: "), new ScriptChunk("\r\nPassword: ", TimeSpan.FromMilliseconds(50))];
		_device.Replies[TestSessions.PASSWORD] = [new ScriptChunk("\r\n" + CiscoAsaExchangeDevice.PRIVILEGED_PROMPT)];

		// Act
		await using DeviceSession session = await OpenAsync(secret: null);

		// Assert
		Assert.Equal(_withLogin, _device.Lines);
	}

	[Theory]
	[InlineData("\r\nPassword: ")]
	[InlineData("\r\nUsername: ")]
	[InlineData("\r\nciscoasa> ")]
	public async Task OpenAsync_WhenThePasswordIsNotAccepted_IsARefusalAndTypesEachCredentialOnce(string reply)
	{
		// Arrange
		_device.Replies[TestSessions.PASSWORD] = [new ScriptChunk(reply)];

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => OpenAsync(secret: null));

		// Assert
		Assert.True(failure.IsDeviceRefusal);
		Assert.Equal(["login", "netops", TestSessions.PASSWORD], _device.Lines);
	}

	[Fact]
	public async Task OpenAsync_WhenTheUserNameIsAskedAgain_IsARefusalAndTypesNoPassword()
	{
		// Arrange
		_device.Replies["netops"] = [new ScriptChunk("netops\r\nUsername: ")];

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => OpenAsync(secret: null));

		// Assert
		Assert.True(failure.IsDeviceRefusal);
		Assert.Equal(["login", "netops"], _device.Lines);
	}

	[Fact]
	public async Task OpenAsync_WhenNoPrivilegedPromptComesWithinFourReads_IsARefusal()
	{
		// Arrange: each notice ends like a prompt, names no firewall, and arrives after the quiet window of the read before
		_device.Replies[TestSessions.PASSWORD] = [.. Enumerable.Range(1, 12).Select(static second => new ScriptChunk("\r\n### ", TimeSpan.FromSeconds(second)))];

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => OpenAsync(secret: null));

		// Assert: the user name and the password took two of the four reads, the notices the other two
		Assert.True(failure.IsDeviceRefusal);
		Assert.InRange(_device.Time.Elapsed, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(3));
	}

	[Fact]
	public async Task OpenAsync_WhenTheFirewallNeedsAUserNameAndTheSessionHasNone_TypesNoAnswer()
	{
		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => OpenAsync(secret: null, username: null));

		// Assert
		Assert.False(failure.IsDeviceRefusal);
		Assert.Equal("login", _device.Lines[^1]);
	}

	[Fact]
	public async Task OpenAsync_WhenANoticeEndsLikeAPrompt_WaitsForThePromptOfTheFirewall()
	{
		// Arrange
		_device.Replies[TestSessions.PASSWORD] =
		[
			new ScriptChunk("\r\n*** authorized users only # "),
			new ScriptChunk("\r\n" + CiscoAsaExchangeDevice.PRIVILEGED_PROMPT, TimeSpan.FromSeconds(1)),
		];

		// Act
		await using DeviceSession session = await OpenAsync(secret: null);

		// Assert
		Assert.True(await session.IsEnabledAsync(Ct));
	}

	[Fact]
	public async Task OpenAsync_WhenTheAuthenticationServerIsSlow_WaitsBeyondTheReadTimeoutOfTheSession()
	{
		// Arrange: the session reads wait 10 seconds, the server takes 15
		_device.Replies[TestSessions.PASSWORD] = [new ScriptChunk("\r\n" + CiscoAsaExchangeDevice.PRIVILEGED_PROMPT, TimeSpan.FromSeconds(15))];

		// Act
		await using DeviceSession session = await OpenAsync(secret: null);

		// Assert
		Assert.True(await session.IsEnabledAsync(Ct));
	}

	[Theory]
	[InlineData("login", null)]
	[InlineData("netops", null)]
	[InlineData("terminal width 511", TestSessions.SECRET)]
	[InlineData("end", TestSessions.SECRET)]
	public async Task OpenAsync_WhenALineIsNotAnswered_FailsWithAReadTimeout(string line, string? secret)
	{
		// Arrange
		_device.Replies[line] = [];

		// Act / Assert
		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => OpenAsync(secret));
	}

	[Fact]
	public async Task OpenAsync_WhenTheEmptyLineIsNotAnswered_FailsWithNoPromptFound()
	{
		// Arrange
		_device.Replies[string.Empty] = [];

		// Act / Assert
		_ = await Assert.ThrowsAsync<DevicePromptNotFoundException>(() => OpenAsync(TestSessions.SECRET));
		Assert.Empty(_device.Lines);
	}

	[Fact]
	public async Task OpenAsync_WhenTheConfigurationModeIsRefused_OpensWithoutWideningTheConsole()
	{
		// Arrange
		_device.Replies["configure terminal"] = [new ScriptChunk("configure terminal\r\nERROR: Command authorization failed\r\n" + CiscoAsaExchangeDevice.PRIVILEGED_PROMPT)];

		// Act
		await using DeviceSession session = await OpenAsync(TestSessions.SECRET);

		// Assert
		Assert.DoesNotContain("terminal width 511", _device.Lines);
		Assert.True(await session.IsEnabledAsync(Ct));
	}

	[Fact]
	public async Task OpenAsync_WhenTheFirewallAsksAboutErrorReporting_FailsWithAReadTimeoutAndTypesNothingMore()
	{
		// Arrange
		_device.Replies["configure terminal"] =
			[new ScriptChunk("configure terminal\r\nWould you like to enable anonymous error reporting to help improve\r\nthe product? [Y]es, [N]o, [A]sk later: ")];

		// Act
		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => OpenAsync(TestSessions.SECRET));

		// Assert
		Assert.Equal("configure terminal\n", _device.Transport.Writes[^1]);
	}

	[Theory]
	[InlineData("login")]
	[InlineData("netops")]
	[InlineData(TestSessions.PASSWORD)]
	public async Task OpenAsync_WhenTheLoginExchangeExceedsTheOutputLimit_FailsAndAnswersNothingMore(string line)
	{
		// Arrange
		_device.Replies[line] = [new ScriptChunk(new string('x', 2000) + "\r\nUsername: ")];
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			Port = 22,
			DeviceType = "cisco_asa",
			Username = "netops",
			Password = TestSessions.PASSWORD,
			TimeProvider = _device.Time,
			MaxBufferedOutputLength = 1000,
			DriverRegistry = AllDrivers.Registry,
			Transport = TransportDescriptor.ForSshLike(),
		};

		// Act / Assert
		_ = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => DeviceSession.CreateAsync(_device.Transport, options, Ct));
		Assert.Equal(line, _device.Lines[^1]);
	}

	[Theory]
	[InlineData("one\r\ntwo")]
	[InlineData("one\r\r\ntwo")]
	[InlineData("one\n\rtwo")]
	[InlineData("one\r\n\rtwo")]
	[InlineData("one\r\r\n\rtwo")]
	[InlineData("one\rtwo")]
	public async Task SendCommandAsync_ForEachLineEnd_GivesOneLineBreak(string printed)
	{
		// Arrange
		_device.Replies["show clock"] = [new ScriptChunk("show clock\r\n" + printed + "\r\n" + CiscoAsaExchangeDevice.PRIVILEGED_PROMPT)];
		await using DeviceSession session = await OpenAsync(TestSessions.SECRET);

		// Act
		CommandResult result = await session.SendCommandAsync("show clock", null, Ct);

		// Assert
		Assert.Equal("one\ntwo", result.Output.ReplaceLineEndings("\n").TrimEnd('\n'));
	}

	[Theory]
	[InlineData("enable\r\nThe enable password is not set.  Please set it now.\r\nEnter  Password: ", "")]
	[InlineData("enable\r\nThe enable password is ", "not set.  Please set it now.\r\nEnter  Password: ")]
	[InlineData("enable\r\nThe enable password is not set.  Please set it now.\r\n", "Enter  Password: ")]
	[InlineData("enable\r\nThe enable password is not set.  Please set it now.\r\nciscoasa> ", "")]
	public async Task OpenAsync_WhenNoEnablePasswordIsSet_TypesNoSecretAndLeavesTheQuestion(string first, string second)
	{
		// Arrange
		_device.Replies["enable"] = [new ScriptChunk(first), new ScriptChunk(second, TimeSpan.FromSeconds(1))];
		_device.Replies["\u0003"] = [new ScriptChunk("\r\n" + CiscoAsaExchangeDevice.USER_PROMPT)];

		// Act
		DeviceModeException failure = await Assert.ThrowsAsync<DeviceModeException>(() => OpenAsync(TestSessions.SECRET));

		// Assert
		Assert.Equal(DeviceModeKind.Enable, failure.Kind);
		Assert.Equal(CiscoAsaPlatform.NO_ENABLE_PASSWORD_MESSAGE, failure.Message);
		Assert.Equal(["enable", "\u0003"], _device.Lines);
		Assert.Equal("\u0003", _device.Transport.Writes[^1]);
	}

	[Fact]
	public void Validate_ANoticeWithoutItsMessage_IsAViolation()
	{
		// Arrange
		PlatformDescriptor descriptor = CiscoAsaPlatform.Descriptor;

		// Act
		IReadOnlyList<PlatformViolation> violations = (descriptor with { Enable = descriptor.Enable! with { NoticeMessage = null } }).Validate();

		// Assert
		Assert.Contains(violations, static violation => violation.Path.EndsWith(nameof(EnableSpec.NoticeMessage), StringComparison.Ordinal));
		Assert.Empty(descriptor.Validate());
	}

	/// <summary>Verifies that a prompt the firewall draws again during the preparation, at once or late, is no part of the reply to the first command of the caller and does not end it.</summary>
	/// <param name="line">The line of the preparation after whose reply the prompt is drawn again; empty for every Enter.</param>
	/// <param name="milliseconds">How long after the reply.</param>
	/// <param name="verifiesEcho">Whether the session reads the echo of a command before its reply.</param>
	/// <param name="secret">The enable secret; without one the session logs in with <c>login</c>.</param>
	[Theory]
	[MemberData(nameof(LatePrompts))]
	public async Task SendCommandAsync_AfterAPromptDrawnAgainDuringPreparation_GetsItsOwnReply(string line, int milliseconds, bool verifiesEcho, string? secret)
	{
		// Arrange
		_device.DrawnAgain[line] = TimeSpan.FromMilliseconds(milliseconds);
		_device.Replies["show clock"] = [new ScriptChunk("show clock\r\n12:00:00\r\n" + CiscoAsaExchangeDevice.PRIVILEGED_PROMPT, TimeSpan.FromMilliseconds(100))];
		DeviceConnectionOptions options = TestSessions.Options("cisco_asa", _device.Time, secret: secret, verifyCommandEchoOverride: verifiesEcho);
		await using DeviceSession session = await DeviceSession.CreateAsync(_device.Transport, options, Ct);

		// Act: the preparation is over, so only what it left behind can still arrive
		_device.DrawnAgain.Clear();
		_device.Time.Advance(TimeSpan.FromSeconds(5));
		CommandResult result = await session.SendCommandAsync("show clock", null, Ct);

		// Assert
		Assert.Contains("12:00:00", result.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("ciscoasa", result.Output, StringComparison.Ordinal);
	}

	public static TheoryData<string, int, bool, string?> LatePrompts()
	{
		(string Line, string? Secret)[] places =
		[
			(string.Empty, TestSessions.SECRET),
			(TestSessions.SECRET, TestSessions.SECRET),
			(TestSessions.PASSWORD, null),
			("terminal pager 0", TestSessions.SECRET),
			("configure terminal", TestSessions.SECRET),
			("terminal width 511", TestSessions.SECRET),
			("end", TestSessions.SECRET),
		];
		TheoryData<string, int, bool, string?> rows = [];
		foreach ((string line, string? secret) in places)
		{
			foreach (int milliseconds in new[] { 50, 300, 1500 })
			{
				rows.Add(line, milliseconds, true, secret);
				rows.Add(line, milliseconds, false, secret);
			}
		}

		return rows;
	}

	[Fact]
	public async Task OpenAsync_AfterLeavingTheConfigurationMode_ReadsThePromptAgain()
	{
		// Act
		await using DeviceSession session = await OpenAsync(TestSessions.SECRET);

		// Assert: the prompt that ends the reply is not the last word, one more Enter asks the firewall
		int end = _device.Transport.Writes.ToList().IndexOf("end\n");
		Assert.Equal(["end\n", "\n"], _device.Transport.Writes.Skip(end).Take(2));
	}

	[Theory]
	[InlineData(TestSessions.SECRET)]
	[InlineData(null)]
	public async Task OpenAsync_AfterTheFirstPrompt_ProvesTheCommandLineWithAnEmptyLine(string? secret)
	{
		// Act
		await using DeviceSession session = await OpenAsync(secret);

		// Assert: nothing is shown before privilege, the first write is the Enter alone
		Assert.Equal("\n", _device.Transport.Writes[0]);
		Assert.DoesNotContain(_device.Lines, static line => line.StartsWith("show ", StringComparison.Ordinal));
	}

	[Fact]
	public async Task OpenAsync_WhenTheFirewallNeedsTheWholeExchange_ReachesPrivilegedModeAtTheFourthRead()
	{
		// Arrange: a notice that ends like a prompt takes the spare read
		_device.Replies[TestSessions.PASSWORD] =
		[
			new ScriptChunk("\r\n### "),
			new ScriptChunk("\r\n" + CiscoAsaExchangeDevice.PRIVILEGED_PROMPT, TimeSpan.FromSeconds(1)),
		];

		// Act
		await using DeviceSession session = await OpenAsync(secret: null);

		// Assert
		Assert.True(await session.IsEnabledAsync(Ct));
	}

	private Task<DeviceSession> OpenAsync(string? secret, string? username = "netops") =>
		DeviceSession.CreateAsync(_device.Transport, TestSessions.Options("cisco_asa", _device.Time, username: username, secret: secret), Ct);
}
