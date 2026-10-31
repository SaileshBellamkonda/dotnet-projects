// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of the Cisco ASA description that the driver tests do not cover: the rejection that does not start with a percent sign, the questions of the login and of <c>enable</c> that are answered only
/// when they are the last thing the firewall printed, the save and the configuration lines judged from their own reply, the messages that name no text of the firewall, and the commands
/// that move the session into another context, and the carriage return that no line-end sequence of the platform takes.
/// </summary>
/// <remarks>
/// The tests that read the base prompt, the save entry point or the line-feed normalization of the session are in the test project of the core.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoAsaPlatformBehaviourTests
{
	private const string HOST = "ciscoasa";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that the platform is a Cisco platform with an enable step, a save, a pager command, and no commit model, that it accepts the transport-authenticated login only, and that it recognises the commands of the
	/// contexts.
	/// </summary>
	[Fact]
	public void Descriptor_IsValidAndDescribesTheFirewall()
	{
		// Arrange
		PlatformDescriptor descriptor = CiscoAsaPlatform.Descriptor;

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		Assert.Empty(violations);
		Assert.NotNull(descriptor.Enable);
		Assert.Equal("write mem", descriptor.Save?.Command);
		Assert.Equal(CommitModel.Immediate, descriptor.Commit.Model);
		Assert.Equal("terminal pager 0", Assert.Single(descriptor.Setup).Command);
		Assert.NotNull(descriptor.Prompt.ContextSwitchPattern);
		Assert.False(descriptor.Prompt.BasePromptAfterSetup);
		Assert.Equal([TransportLoginStyle.TransportAuthenticated], descriptor.AcceptedLogins);
	}

	/// <summary>
	/// Verifies where the rejection is: an <c>ERROR:</c> that starts a line, after white space at most, so that the word inside a line of the output (a log line, a banner) is not taken for a rejection and
	/// the percent sign of the shared pattern, which the firewall prints after the <c>ERROR:</c>, is not needed.
	/// </summary>
	/// <param name="text">The text the firewall printed.</param>
	/// <param name="expected">Whether the text holds a rejection.</param>
	[Theory]
	[InlineData("ERROR: % Invalid input detected at '^' marker.", true)]
	[InlineData("ERROR: Command authorization failed", true)]
	[InlineData("  ERROR: indented", true)]
	[InlineData("first line\r\nERROR: second line", true)]
	[InlineData("% Invalid input detected at '^' marker.", false)]
	[InlineData("note: ERROR: inside a line", false)]
	[InlineData("NOERROR: glued to a word", false)]
	[InlineData("error: another case", false)]
	public void Rejection_MatchesAnErrorThatStartsALine(string text, bool expected)
	{
		// Arrange
		ErrorPattern rejection = CiscoAsaPlatform.Rejection;

		// Act
		bool matches = Regex.IsMatch(text, rejection.Pattern, rejection.Options);

		// Assert
		Assert.Equal(expected, matches);
	}

	/// <summary>
	/// Verifies which commands move the session into another context: <c>changeto</c> with an argument at the start of the command, and no other command, so that a command that holds the word is read as
	/// any other.
	/// </summary>
	/// <param name="command">The command.</param>
	/// <param name="expected">Whether the command moves the session.</param>
	[Theory]
	[InlineData("changeto context ctx1", true)]
	[InlineData("changeto system", true)]
	[InlineData("  changeto context ctx1", true)]
	[InlineData("changeto", false)]
	[InlineData("show running-config | include changeto context", false)]
	[InlineData("no changeto context ctx1", false)]
	public void ContextSwitch_MatchesTheChangetoCommandOnly(string command, bool expected)
	{
		// Arrange
		PromptSpec prompt = CiscoAsaPlatform.Descriptor.Prompt;

		// Act
		bool matches = Regex.IsMatch(command, prompt.ContextSwitchPattern!, prompt.ContextSwitchPatternOptions);

		// Assert
		Assert.Equal(expected, matches);
	}

	/// <summary>
	/// Verifies that a configuration line the firewall rejects with <c>ERROR:</c> is found by the platform's own pattern, with no pattern from the caller, and that the message names neither the line
	/// nor the text the firewall printed.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithTheDefaultPatterns_ReportsARejectedLine()
	{
		// Arrange
		AsaScript device = new(HOST, startPrivileged: true);
		device.RejectedConfig.Add("bogus command");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["description uplink", "bogus command", "description never sent"], cancellationToken: Ct));

		// Assert
		Assert.Equal("bogus command", failure.Command);
		Assert.Equal("ERROR:", failure.MatchedError);
		Assert.DoesNotContain("bogus command", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("Invalid input", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("description never sent\n", transport.Writes);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that the word <c>ERROR:</c> inside a line of the reply is not a rejection, so a firewall that prints it in a log line or a description still takes the line.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheWordIsInsideALine_TakesTheLine()
	{
		// Arrange
		AsaScript device = new(HOST, startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);
		transport.On("description uplink\n", "description uplink\r\nnote: ERROR: none\r\n" + HOST + "(config)#");

		// Act
		ConfigResult result = await session.SendConfigAsync(["description uplink"], cancellationToken: Ct);

		// Assert
		Assert.False(result.ErrorDetected);
		Assert.Contains("note: ERROR: none", result.Output, StringComparison.Ordinal);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies, for the login: a line of the banner that holds the word <c>password</c> followed by a colon is not the question for it, because the question is the text the firewall ends its reply
	/// with. The password is typed once, after the user name.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheLoginPrintsAPasswordNotice_TypesThePasswordOnlyForTheQuestion()
	{
		// Arrange
		AsaScript device = new(HOST, loginUser: "netops", loginPassword: TestSessions.PASSWORD);
		ScriptedDeviceTransport transport = device.Attach(_time);
		Func<string, IReadOnlyList<ScriptChunk>?> script = transport.Responder!;
		transport.Responder = data =>
		{
			IReadOnlyList<ScriptChunk> chunks = script(data)!;
			return data == "login\n"
				? [new ScriptChunk(chunks[0].Text.Replace("login\r\n", "login\r\nThe password: policy is enforced on this firewall.\r\n", StringComparison.Ordinal))]
				: chunks;
		};
		DeviceConnectionOptions options = TestSessions.Options("cisco_asa", _time, secret: null);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(transport, options);

		// Assert
		int login = transport.Writes.ToList().IndexOf("login\n");
		Assert.Equal(["login\n", "netops\n", TestSessions.PASSWORD + "\n"], transport.Writes.Skip(login).Take(3));
		Assert.Equal(1, transport.Writes.Count(static write => write == TestSessions.PASSWORD + "\n"));
		Assert.True(device.Privileged);
	}

	/// <summary>
	/// Verifies that a session with no user name does not answer the question for one: the open fails with an authentication failure whose message names no text of the firewall, and no password is typed.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheFirewallAsksForAUserNameAndThereIsNone_FailsWithoutTypingAPassword()
	{
		// Arrange
		AsaScript device = new(HOST);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceConnectionOptions options = TestSessions.Options("cisco_asa", _time, username: null, secret: null);

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => TestSessions.OpenAsync(transport, options));

		// Assert
		Assert.Contains("user name", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("Username", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(TestSessions.PASSWORD + "\n", transport.Writes);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies, for the login: a login the firewall never accepts is reported with a fixed message that names neither the text the firewall printed nor a credential.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheLoginIsNeverAccepted_NamesNoTextOfTheFirewall()
	{
		// Arrange
		AsaScript device = new(HOST, loginUser: "netops", loginPassword: TestSessions.PASSWORD) { RejectLogin = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceConnectionOptions options = TestSessions.Options("cisco_asa", _time, secret: null);

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => TestSessions.OpenAsync(transport, options));

		// Assert
		Assert.DoesNotContain("Authentication failed", failure.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(TestSessions.PASSWORD, failure.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies, for <c>enable</c>: a firewall that asks for the secret again after it was typed ends the flow with an enable failure, because the secret is typed once, and the failure names neither
	/// the secret nor the text the firewall printed.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheFirewallAsksForTheSecretAgain_TypesItOnce()
	{
		// Arrange
		AsaScript device = new(HOST);
		ScriptedDeviceTransport transport = device.Attach(_time);
		transport.On(TestSessions.SECRET + "\n", "\r\nPassword: ");

		// Act
		DeviceModeException failure = await Assert.ThrowsAsync<DeviceModeException>(() => TestSessions.OpenAsync("cisco_asa", transport, _time));

		// Assert
		Assert.Equal(DeviceModeKind.Enable, failure.Kind);
		Assert.Equal(1, transport.Writes.Count(static write => write == TestSessions.SECRET + "\n"));
		Assert.DoesNotContain(TestSessions.SECRET, failure.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain("Password", failure.Message, StringComparison.Ordinal);
		Assert.True(transport.Disposed);
	}
}
