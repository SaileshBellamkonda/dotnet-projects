// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Fortinet;

/// <summary>
/// Tests of the edges of the FortiOS session preparation: how the virtual domain and release replies are read, which console output rows are accepted, where an
/// unanswered <c>end</c> fails the open, the post-login banner, the cleanup when a restore step gets no answer, and the default error pattern.
/// </summary>
/// <remarks>
/// The replies of the probes are replaced by the text under test, each with its echo and the prompt, so a failure is a verdict on the text and never a read timeout of
/// the harness.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FortinetOpenPreparationTests
{
	private const string PROMPT = "FGT-01 # ";

	private const string VDOM_PROBE = "get system status | grep Virtual";

	private const string VERSION_PROBE = "get system status | grep Version";

	private const string CONSOLE_CONFIG_READ = "show full-configuration system console";

	private const string REJECTED = "set bogus 1";

	private static CancellationToken Ct => TestSessions.Token;

	private static readonly TimeSpan _matchTimeout = TimeSpan.FromSeconds(1);

	private readonly ManualTimeProvider _time = new();

	/// <summary>Gets the rows of the virtual domain reply: the text of the status line and whether the open uses the global scope.</summary>
	public static TheoryData<string, bool> VirtualDomainLines => new()
	{
		{ "Virtual domain configuration: multiple", true },
		{ "Virtual domain configuration: enable", true },
		{ "Virtual domain configuration: split-task", true },
		{ "Virtual domain configuration: multiple   ", true },
		{ "   Virtual domain configuration: multiple", true },
		{ "notice Virtual domain configuration: multiple", false },
		{ "Virtual domain configuration: disable", false },
		{ "Virtual domain configuration: other", true },
		{ string.Empty, false },
		{ "virtual domain configuration: multiple", false },
		{ "Virtual domain configuration: Multiple", true },
		{ "Virtual domain configuration: Disable", true },
		{ "Virtual domain configuration : multiple", false },
		{ "Virtual domain configuration:multiple", true },
	};

	/// <summary>Gets the restore steps that can get no answer at close: whether the device has virtual domains, the write that is not answered, and the commands that are then written.</summary>
	public static TheoryData<bool, string, string[]> UnansweredRestoreSteps => new()
	{
		{ false, "config system console\n", ["config system console\n", "exit\n"] },
		{ false, "set output more\n", ["config system console\n", "set output more\n", "exit\n"] },
		{ false, "end\n", ["config system console\n", "set output more\n", "end\n", "exit\n"] },
		{ true, "config global\n", ["config global\n", "exit\n"] },
		{ true, "config system console\n", ["config global\n", "config system console\n", "exit\n"] },
		{ true, "set output more\n", ["config global\n", "config system console\n", "set output more\n", "exit\n"] },
	};

	#region Virtual domains

	/// <summary>
	/// Verifies which texts of the virtual domain reply switch the open to the global scope: the three enabled values are found anywhere in the text, and a disabled value, a missing line or a different letter case or spacing are not. The assertions read only
	/// what the driver wrote and what the device holds; the test project of the core plays the same rows and also checks the driver that the session holds, which only it can see.
	/// </summary>
	/// <param name="statusLine">The line the device prints.</param>
	/// <param name="usesTheGlobalScope">Whether the open enters the global scope.</param>
	[Theory]
	[MemberData(nameof(VirtualDomainLines))]
	public async Task OpenAsync_WithAVirtualDomainLine_UsesTheGlobalScopeOnlyForTheEnabledForms(string statusLine, bool usesTheGlobalScope)
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		Answer(transport, VDOM_PROBE, statusLine);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		Assert.Equal(usesTheGlobalScope, transport.Writes.Contains("config global\n"));
		Assert.Equal("standard", device.OutputMode);
	}

	#endregion

	#region Release generation

	/// <summary>
	/// Verifies that a release line the driver cannot place ends the open before anything is read or changed: an unsupported generation, a token without the lower-case
	/// <c>v</c>, a single digit or the dot, and a reply without the release text.
	/// </summary>
	/// <param name="versionLine">The line the device prints.</param>
	[Theory]
	[InlineData("Version: FortiGate-VM64 v10.0.0,build0304,220222 (GA)")]
	[InlineData("Version: FortiGate-VM64 v9.1.0,build0304,220222 (GA)")]
	[InlineData("Version: FortiGate-VM64 v3.0.0,build0304,220222 (GA)")]
	[InlineData("Version: FortiGate-VM64 v4.0.0,build0304,220222 (GA)")]
	[InlineData("Version: FortiGate-VM64 v5.6.13,build0304,220222 (GA)")]
	[InlineData("Version: FortiGate-VM64 v6.4.9 v5.0.5")]
	[InlineData("Version: FortiGate-VM64 v2.80,build0304,220222 (GA)")]
	[InlineData("Version: FortiGate-VM64 v7,build0304,220222 (GA)")]
	[InlineData("Version: FortiGate-VM64 6.4.9,build0304,220222 (GA)")]
	[InlineData("Version: FortiGate-VM64 V7.0.5,build0304,220222 (GA)")]
	[InlineData("Hostname: FGT-01")]
	[InlineData("")]
	public async Task OpenAsync_WithAnUnplacedReleaseLine_ThrowsDeviceUnsupportedExceptionBeforeAnyChange(string versionLine)
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		Answer(transport, VERSION_PROBE, versionLine);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		DeviceUnsupportedException exception = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => open);
		Assert.Equal(NetTillerFailureKind.Unsupported, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.Equal(DeviceStateImpact.None, exception.DeviceStateImpact);
		Assert.Equal(2, CommandsOf(transport).Length);
		Assert.Equal("more", device.OutputMode);
	}

	/// <summary>
	/// Verifies that a release line that names releases 6, 7 or 8 only opens, and that the console mode is read from the configuration.
	/// </summary>
	/// <param name="versionLine">The line the device prints.</param>
	[Theory]
	[InlineData("Version: FortiGate-VM64 v7.10.12,build0304,220222 (GA)")]
	[InlineData("Version: FortiGate-VM64 v7.2.5-beta,build0304,220222 (GA)")]
	[InlineData("Version: v7.0.5")]
	[InlineData("Version: FortiGate-VM64 v6.4.9,build0304 v7.0.5 (GA)")]
	[InlineData("Version: FortiGate-VM64 v8.0.3,build0304 v6.4.9 (GA)")]
	[InlineData("Version: FortiGate-VM64 v6.0.0,build0304,220222 (GA)")]
	public async Task OpenAsync_WithASupportedReleaseLine_ReadsTheConsoleConfiguration(string versionLine)
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		Answer(transport, VERSION_PROBE, versionLine);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		Assert.Contains(CONSOLE_CONFIG_READ + "\n", transport.Writes);
		Assert.DoesNotContain("get system console\n", transport.Writes);
		Assert.Equal("standard", device.OutputMode);
	}

	#endregion

	#region Console output mode

	/// <summary>
	/// Verifies that the console mode is read, and switched, when the session keeps the carriage returns that the device prints (line-feed normalization is off): every row of the reply then ends in a carriage return, which the reading of the row removes before it
	/// compares the value in the console configuration.
	/// </summary>
	/// <param name="version">The release the device reports.</param>
	[Theory]
	[InlineData("v7.0.5")]
	[InlineData("v6.4.9")]
	public async Task OpenAsync_WhenTheSessionKeepsTheCarriageReturnsOfTheDevice_ReadsTheConsoleModeAndSwitchesIt(string version)
	{
		// Arrange
		FortinetScript device = new(version: version);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceConnectionOptions options = TestSessions.Options("fortinet", _time, normalizeLineEndings: false);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(transport, options);

		// Assert
		Assert.Equal("standard", device.OutputMode);
		Assert.Contains("config system console\n", transport.Writes);
		Assert.Contains("set output standard\n", transport.Writes);
	}

	/// <summary>
	/// Verifies the rows of the console configuration that name the mode: the row needs an indent of blanks or a tab, more padding may stand before the value and at the end, and the mode decides whether
	/// the open changes the device. A row that names the standard mode writes nothing after the read. The assertions read only what the driver wrote; the test project of the core plays rows of its own and also reads the restore flag of the driver that the session holds.
	/// </summary>
	/// <param name="modeRow">The row the device prints.</param>
	/// <param name="mode">The mode the row names.</param>
	[Theory]
	[InlineData("    set output more", "more")]
	[InlineData("\tset output more", "more")]
	[InlineData("\t\tset output more", "more")]
	[InlineData("  set output more   ", "more")]
	[InlineData("    set output \tmore", "more")]
	[InlineData("    set output more\t", "more")]
	[InlineData("    set output standard", "standard")]
	[InlineData("\tset output standard   ", "standard")]
	public async Task OpenAsync_WithAnAcceptedConsoleConfigurationRow_ChangesTheDeviceOnlyForMore(string modeRow, string mode)
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		Answer(transport, CONSOLE_CONFIG_READ, "config system console", modeRow, "end");

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		string[] commands = CommandsOf(transport);
		Assert.Equal(mode == "more", commands.Contains("config system console\n"));
		Assert.Equal(mode == "more", commands.Contains("set output standard\n"));
		Assert.Equal(CONSOLE_CONFIG_READ + "\n", commands[2]);
		if (mode == "standard")
		{
			Assert.Equal(3, commands.Length);
		}
	}

	/// <summary>
	/// Verifies that a configuration reply without a recognisable mode row fails the open as a failed mode change without an inner exception, writes nothing that changes the device and does not log out: no indent, two blanks between the words, another
	/// letter case, another word, an empty value, the keyed form of another command, no row at all, and a row whose indent or end is a no-break space, which is not a blank or a tab, so it is never trimmed away.
	/// </summary>
	/// <param name="modeRow">The row the device prints.</param>
	[Theory]
	[InlineData("    set output MORE")]
	[InlineData("    set output Standard")]
	[InlineData("    set output brief")]
	[InlineData("    set output ")]
	[InlineData("set output more")]
	[InlineData("    set  output more")]
	[InlineData("    output              : standard")]
	[InlineData("    set login enable")]
	[InlineData("")]
	[InlineData("\u00A0set output more")]
	[InlineData("    set output\u00A0more")]
	[InlineData("    set output more\u00A0")]
	public async Task OpenAsync_WithAnUnrecognisedConsoleConfigurationRow_ThrowsDeviceModeExceptionWithoutChangingTheDevice(string modeRow)
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		Answer(transport, CONSOLE_CONFIG_READ, "config system console", modeRow, "end");

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => open);
		AssertUnrecognisedModeFailure(exception);
		Assert.DoesNotContain("config system console\n", transport.Writes);
		Assert.DoesNotContain("exit\n", transport.Writes);
		Assert.True(transport.Disposed);
		Assert.Equal("more", device.OutputMode);
	}

	#endregion

	#region Unanswered end

	/// <summary>
	/// Verifies that the open fails as a failed mode change, wrapping the read timeout, when the <c>end</c> that leaves the global scope after the read gets no answer:
	/// nothing was changed, so the transport is disposed without a logout and without a restore.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheEndThatLeavesTheScopeAfterTheReadGetsNoAnswer_ThrowsDeviceModeExceptionWithTheReadTimeout()
	{
		// Arrange
		FortinetScript device = new(virtualDomains: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		IgnoreTheNthEnd(transport, 1);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => open);
		Assert.Equal(DeviceModeKind.Unknown, exception.Kind);
		Assert.Equal(NetTillerFailureKind.ModeChangeFailed, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, exception.DeviceStateImpact);
		Assert.IsType<DeviceReadTimeoutException>(exception.InnerException);
		Assert.DoesNotContain("config system console\n", transport.Writes);
		Assert.DoesNotContain("exit\n", transport.Writes);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that the open fails with the plain read timeout, without a wrapper, when the <c>end</c> that closes the console block gets no answer: the change was not
	/// applied, and the transport is disposed without a logout and without a restore.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheEndThatClosesTheConsoleBlockGetsNoAnswer_ThrowsDeviceReadTimeoutException()
	{
		// Arrange
		FortinetScript device = new(virtualDomains: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		IgnoreTheNthEnd(transport, 2);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => open);
		Assert.Equal(NetTillerFailureKind.ReadTimeout, exception.FailureKind);
		Assert.True(exception.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, exception.DeviceStateImpact);
		Assert.Equal("end\n", transport.Writes[^1]);
		Assert.DoesNotContain("set output more\n", transport.Writes);
		Assert.DoesNotContain("exit\n", transport.Writes);
		Assert.True(transport.Disposed);
		Assert.Equal("more", device.OutputMode);
	}

	/// <summary>
	/// Verifies that the open fails as a failed mode change, wrapping the read timeout, when the <c>end</c> that leaves the global scope after the switch gets no answer,
	/// and that the recovery of the driver puts the console mode back and logs out before the exception leaves.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheEndThatLeavesTheScopeAfterTheSwitchGetsNoAnswer_ThrowsDeviceModeExceptionAfterRestoringTheMode()
	{
		// Arrange
		FortinetScript device = new(virtualDomains: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		IgnoreTheNthEnd(transport, 3);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => open);
		Assert.Equal(DeviceModeKind.Unknown, exception.Kind);
		Assert.Equal(NetTillerFailureKind.ModeChangeFailed, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.IsType<DeviceReadTimeoutException>(exception.InnerException);
		Assert.Equal("exit\n", transport.Writes[^1]);
		Assert.Contains("abort\n", transport.Writes);
		Assert.Equal("more", device.OutputMode);
		Assert.True(device.LoggedOut);
		Assert.True(transport.Disposed);
	}

	#endregion

	#region Exact sequences with virtual domains

	/// <summary>
	/// Verifies the commands of a generation 6 device with virtual domains: the configuration read and the switch each run in their own global scope.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithVirtualDomainsOnGeneration6_ReadsTheConfigurationInTheGlobalScope()
	{
		// Arrange
		FortinetScript device = new(version: "v6.4.9", virtualDomains: true);
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		string[] commands = CommandsOf(transport);
		Assert.Equal(
			["config global\n", "show full-configuration system console\n", "end\n", "config global\n", "config system console\n", "set output standard\n", "end\n", "end\n"],
			commands[2..]);
		Assert.Equal("standard", device.OutputMode);
	}

	#endregion

	#region Post-login banner

	/// <summary>
	/// Verifies that a question whose words to accept are in upper case is not recognised: nothing is answered and the open fails on the read timeout.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithTheAcceptWordsInUpperCase_DoesNotAnswerAndThrowsDeviceReadTimeoutException()
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = AttachWithBanner(device, "\r\n(Press 'a' To ACCEPT):", promptFollowsTheAnswer: true);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => open);
		Assert.Equal(NetTillerFailureKind.ReadTimeout, exception.FailureKind);
		Assert.DoesNotContain("a\r", transport.Writes);
	}

	/// <summary>
	/// Verifies that a banner that is answered but followed by no prompt fails the open on the read timeout.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenNoPromptFollowsTheBannerAnswer_ThrowsDeviceReadTimeoutException()
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = AttachWithBanner(device, "\r\n(Press 'a' to accept):", promptFollowsTheAnswer: false);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => open);
		Assert.True(exception.IsRetriable);
		Assert.Equal(1, transport.Writes.Count(static write => write == "a\r"));
	}

	/// <summary>
	/// Verifies that a banner question that a prompt follows in the same read is not answered, because the text no longer ends with the question, and that the open goes on.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithAPromptAfterTheBannerInTheFirstRead_WritesNoAnswer()
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		_ = transport.Emit("\r\n(Press 'a' to accept):\r\n" + PROMPT);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		Assert.DoesNotContain("a\r", transport.Writes);
		Assert.Equal("standard", device.OutputMode);
	}

	/// <summary>
	/// Verifies that the first prompt of a login is waited for as long as the preparation allows, which is longer than the read timeout of the session: the answer to the first Enter comes after 15 seconds on the clock of the test, between the 10 seconds of a
	/// read and the 20 seconds of the preparation, and the session still opens.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheFirstPromptComesAfterMoreThanTheReadTimeout_WaitsAsLongAsThePreparationAllows()
	{
		// Arrange
		TimeSpan late = TimeSpan.FromSeconds(15);
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		_ = transport.ReadAvailable();
		Func<string, IReadOnlyList<ScriptChunk>?> scripted = transport.Responder!;
		int enters = 0;
		transport.Responder = data => data == "\n" && enters++ == 0 ? [.. scripted(data)!.Select(chunk => chunk with { Delay = late })] : scripted(data);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		Assert.True(_time.Elapsed >= late);
		Assert.Equal("standard", device.OutputMode);
	}

	/// <summary>
	/// Verifies that the prompt that follows the answer to a banner is waited for as long as the preparation allows: the device shows its prompt after 15 seconds on the clock of the test, between the 10 seconds of a read and the 20 seconds of the preparation,
	/// and the session opens after the one answer.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenThePromptAfterTheBannerAnswerComesAfterMoreThanTheReadTimeout_WaitsAsLongAsThePreparationAllows()
	{
		// Arrange
		TimeSpan late = TimeSpan.FromSeconds(15);
		FortinetScript device = new(postLoginBanner: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		Func<string, IReadOnlyList<ScriptChunk>?> scripted = transport.Responder!;
		transport.Responder = data => data.StartsWith('a') ? [.. scripted(data)!.Select(chunk => chunk with { Delay = late })] : scripted(data);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		Assert.True(_time.Elapsed >= late);
		Assert.Equal(1, transport.Writes.Count(static write => write == "a\r"));
		Assert.Equal("standard", device.OutputMode);
	}

	#endregion

	#region Output limit

	/// <summary>
	/// Verifies that an answer longer than the output limit of the session fails the read it belongs to with the limit, at each of the reads that the driver judges: the first prompt of a login, the prompt after the answer to a banner, the echo of a command of the
	/// preparation, the reply to such a command, and the reply to the <c>abort</c> that the next send writes first. A flow never draws a conclusion from truncated text, so none of them takes the part that was read for the whole answer.
	/// </summary>
	/// <param name="site">The read that gets the long answer.</param>
	[Theory]
	[InlineData("FirstPrompt")]
	[InlineData("PromptAfterTheBannerAnswer")]
	[InlineData("EchoOfACommand")]
	[InlineData("ReplyToACommand")]
	[InlineData("ReplyToTheAbort")]
	public async Task Reads_WhenTheAnswerExceedsTheOutputLimit_FailWithTheLimit(string site)
	{
		// Arrange
		const int LIMIT = 300;
		string longText = new('x', 2000);
		FortinetScript device = new(postLoginBanner: site == "PromptAfterTheBannerAnswer");
		device.RejectedConfig.Add(REJECTED);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			DriverRegistry = AllDrivers.Registry,
			Port = 22,
			DeviceType = "fortinet",
			Transport = TransportDescriptor.ForSshLike(),
			Username = "netops",
			Password = TestSessions.PASSWORD,
			TimeProvider = _time,
			MaxBufferedOutputLength = LIMIT,
		};

		// Act
		DeviceOutputLimitExceededException exception;
		switch (site)
		{
			case "FirstPrompt":
				_ = transport.ReadAvailable();
				_ = transport.Emit(longText + "\r\n" + PROMPT);
				exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => TestSessions.OpenAsync(transport, options));
				break;

			case "PromptAfterTheBannerAnswer":
				Func<string, IReadOnlyList<ScriptChunk>?> scripted = transport.Responder!;
				transport.Responder = data => data.StartsWith('a') ? [new ScriptChunk(longText + "\r\n" + PROMPT)] : scripted(data);
				exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => TestSessions.OpenAsync(transport, options));
				break;

			case "EchoOfACommand":
				_ = transport.On(VDOM_PROBE + "\n", longText + "\r\n" + VDOM_PROBE + "\r\n" + PROMPT);
				exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => TestSessions.OpenAsync(transport, options));
				break;

			case "ReplyToACommand":
				// The echo comes first and the long text a second later, so the read of the echo is complete and the read of the reply is the one that is cut.
				_ = transport.On(VDOM_PROBE + "\n", [new ScriptChunk(VDOM_PROBE + "\r\n"), new ScriptChunk(longText + "\r\n" + PROMPT, TimeSpan.FromSeconds(1))]);
				exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => TestSessions.OpenAsync(transport, options));
				break;

			default:
				await using (DeviceSession session = await TestSessions.OpenAsync(transport, options))
				{
					await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["config system interface", "edit port1", REJECTED], new ConfigOptions { ErrorPattern = "command parse error", ExitConfigMode = false }, Ct));
					_ = transport.On("abort\n", "abort\r\n" + longText + "\r\nFGT-01 (port1) # ");
					exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => session.SendConfigAsync(["config system dns", "end"], null, Ct));
				}

				break;
		}

		// Assert
		Assert.Equal(LIMIT, exception.Limit);
	}

	#endregion

	#region Cancellation

	/// <summary>
	/// Verifies that the preparation stops when the caller cancels while the device keeps an answer waiting, at each read that the driver makes: the first prompt of a login, the prompt after the answer to a banner, the echo of a command, and the reply to a command.
	/// The answer comes after 15 seconds on the clock of the test and the caller cancels after 3, so the open ends with the cancellation, well before the answer, and not with a read timeout.
	/// </summary>
	/// <param name="site">The read that waits.</param>
	[Theory]
	[InlineData("FirstPrompt")]
	[InlineData("PromptAfterTheBannerAnswer")]
	[InlineData("EchoOfACommand")]
	[InlineData("ReplyToACommand")]
	public async Task OpenAsync_WhenTheCallerCancelsWhileTheDeviceKeepsAnAnswerWaiting_StopsWithTheCancellation(string site)
	{
		// Arrange
		TimeSpan late = TimeSpan.FromSeconds(15);
		FortinetScript device = new(postLoginBanner: site == "PromptAfterTheBannerAnswer");
		ScriptedDeviceTransport transport = device.Attach(_time);
		Func<string, IReadOnlyList<ScriptChunk>?> scripted = transport.Responder!;
		int enters = 0;
		switch (site)
		{
			case "FirstPrompt":
				_ = transport.ReadAvailable();
				transport.Responder = data => data == "\n" && enters++ == 0 ? [.. scripted(data)!.Select(chunk => chunk with { Delay = late })] : scripted(data);
				break;

			case "PromptAfterTheBannerAnswer":
				transport.Responder = data => data.StartsWith('a') ? [.. scripted(data)!.Select(chunk => chunk with { Delay = late })] : scripted(data);
				break;

			case "EchoOfACommand":
				transport.Responder = data => data == VDOM_PROBE + "\n" ? [.. scripted(data)!.Select(chunk => chunk with { Delay = late })] : scripted(data);
				break;

			default:
				_ = transport.On(VDOM_PROBE + "\n", [new ScriptChunk(VDOM_PROBE + "\r\n"), new ScriptChunk("Virtual domain configuration: disable\r\n" + PROMPT, late)]);
				break;
		}

		using CancellationTokenSource cancellation = new(TimeSpan.FromSeconds(3), _time);

		// Act
		Task<DeviceSession> open = DeviceSession.CreateAsync(transport, TestSessions.Options("fortinet", _time), cancellation.Token);

		// Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => open);
		Assert.True(_time.Elapsed < late);
	}

	#endregion

	#region Cleanup

	/// <summary>
	/// Verifies that a restore step that gets no answer ends the restore, that the logout is still written and the transport disposed, and that the close stays inside its
	/// bound.
	/// </summary>
	/// <param name="virtualDomains">Whether the device has virtual domains.</param>
	/// <param name="unanswered">The write that gets no answer during the close.</param>
	/// <param name="expectedCommands">The commands the close writes.</param>
	[Theory]
	[MemberData(nameof(UnansweredRestoreSteps))]
	public async Task DisposeAsync_WhenARestoreStepGetsNoAnswer_StopsTheRestoreAndStillLogsOut(bool virtualDomains, string unanswered, string[] expectedCommands)
	{
		// Arrange
		FortinetScript device = new(virtualDomains: virtualDomains);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		int writesAfterOpen = transport.Writes.Count;
		transport.On(unanswered, string.Empty);
		TimeSpan before = _time.Elapsed;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(expectedCommands, CommandsOf(transport.Writes.Skip(writesAfterOpen)));
		Assert.True(device.LoggedOut);
		Assert.True(transport.Disposed);
		Assert.True(_time.Elapsed - before <= TimeSpan.FromSeconds(10) + TimeSpan.FromSeconds(2), "The close was not bounded by the close timeout.");
	}

	/// <summary>
	/// Verifies that a device that ignores the logout does not hold the close: the transport is disposed after the restore and a short quiet wait.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheLogoutGetsNoAnswer_ReturnsQuicklyAndDisposesTheTransport()
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		transport.On("exit\n", string.Empty);
		TimeSpan before = _time.Elapsed;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.True(transport.Disposed);
		Assert.True(_time.Elapsed - before <= TimeSpan.FromSeconds(2), "The close waited for the answer to the logout.");
	}

	#endregion

	#region Restore flag

	/// <summary>
	/// Verifies that a driver that has not prepared a session does not claim to restore a device setting.
	/// </summary>
	[Fact]
	public void CleanupRestoresDeviceSettings_OnANewDriver_IsFalse()
	{
		// Arrange
		FortinetDriver driver = new();

		// Act
		bool restores = driver.CleanupRestoresDeviceSettings;

		// Assert
		Assert.False(restores);
	}

	/// <summary>
	/// Verifies that no other built-in driver reports a restore before it has prepared a session.
	/// </summary>
	[Fact]
	public void CleanupRestoresDeviceSettings_OnAnyOtherNewBuiltInDriver_IsFalse()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act & Assert
		Assert.All(registry.DeviceTypes, deviceType => Assert.False(registry.Resolve(deviceType).CleanupRestoresDeviceSettings, deviceType));
	}

	#endregion

	#region Error pattern

	/// <summary>
	/// Verifies the rejection texts at the edge of the default error pattern: the unknown-action text matches without its number, and other letter cases or texts that
	/// only look like a rejection do not.
	/// </summary>
	/// <param name="text">The reply.</param>
	/// <param name="expected">Whether the pattern matches it.</param>
	[Theory]
	[InlineData("Unknown action\r\n", true)]
	[InlineData("unknown action 0\r\n", false)]
	[InlineData("COMMAND FAIL. Return code 1\r\n", false)]
	[InlineData("object check error\r\n", false)]
	[InlineData("entry not found\r\n", false)]
	public void DefaultErrorPattern_WithTheEdgeTexts_MatchesOnlyTheRejections(string text, bool expected)
	{
		// Arrange
		FortinetDriver driver = new();
		Regex pattern = new(driver.DefaultErrorPattern, RegexOptions.Multiline, _matchTimeout);

		// Act
		bool matched = pattern.IsMatch(text);

		// Assert
		Assert.Equal(expected, matched);
	}

	#endregion

	#region Helpers

	/// <summary>Gets the commands among the writes: every write except a bare Enter. A key press such as <c>a</c> followed by a carriage return is kept.</summary>
	/// <param name="writes">The writes of the transport.</param>
	/// <returns>The commands, in order.</returns>
	private static string[] CommandsOf(IEnumerable<string> writes) => [.. writes.Where(static write => write != "\n")];

	private static string[] CommandsOf(ScriptedDeviceTransport transport) => CommandsOf(transport.Writes);

	/// <summary>Makes the device answer a command with the given lines in place of its own reply: the echo, the lines and the prompt.</summary>
	/// <param name="transport">The transport of the scripted device.</param>
	/// <param name="command">The command without its line end.</param>
	/// <param name="lines">The lines the device prints; an empty line is left out.</param>
	private static void Answer(ScriptedDeviceTransport transport, string command, params IEnumerable<string> lines)
	{
		string body = string.Concat(lines.Where(static line => line.Length > 0).Select(static line => line + "\r\n"));
		transport.On(command + "\n", command + "\r\n" + body + PROMPT);
	}

	/// <summary>Makes the device ignore the n-th <c>end</c> it is sent: the device prints nothing and does not act on it.</summary>
	/// <param name="transport">The transport of the scripted device.</param>
	/// <param name="nth">The position of the <c>end</c>, counted from one.</param>
	private static void IgnoreTheNthEnd(ScriptedDeviceTransport transport, int nth)
	{
		Func<string, IReadOnlyList<ScriptChunk>?> device = transport.Responder!;
		int ends = 0;
		transport.Responder = data => data == "end\n" && ++ends == nth ? [] : device(data);
	}

	/// <summary>Plays a device that opens with a banner question: the question replaces the first prompt, and the prompt follows the answer unless the test says otherwise.</summary>
	/// <param name="device">The scripted device.</param>
	/// <param name="firstRead">What the device prints first.</param>
	/// <param name="promptFollowsTheAnswer">Whether the device prints its prompt after the answer; when it does not, it stays silent.</param>
	/// <returns>The transport.</returns>
	private ScriptedDeviceTransport AttachWithBanner(FortinetScript device, string firstRead, bool promptFollowsTheAnswer)
	{
		ScriptedDeviceTransport transport = device.Attach(_time);
		string prompt = transport.ReadAvailable();
		Func<string, IReadOnlyList<ScriptChunk>?> scripted = transport.Responder!;
		bool answered = false;
		transport.Responder = data =>
		{
			if (!answered && data.StartsWith('a'))
			{
				answered = true;
				return promptFollowsTheAnswer ? [new ScriptChunk(prompt)] : [];
			}

			return answered && promptFollowsTheAnswer ? scripted(data) : [];
		};
		transport.Emit(firstRead);
		return transport;
	}

	private static void AssertUnrecognisedModeFailure(DeviceModeException exception)
	{
		Assert.Equal(DeviceModeKind.Unknown, exception.Kind);
		Assert.Equal(NetTillerFailureKind.ModeChangeFailed, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, exception.DeviceStateImpact);
		Assert.Null(exception.InnerException);
		Assert.False(string.IsNullOrWhiteSpace(exception.Message));
		Assert.DoesNotContain(PROMPT.Trim(), exception.Message, StringComparison.Ordinal);
	}

	#endregion
}
