// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Drivers.Arista.AristaScriptedDialogue;

namespace GoldBull.NetTiller.Drivers.Arista;

/// <summary>
/// Tests of the login in the session that the <c>arista_eos</c> driver reads over Telnet: which user-name and password questions it recognises and answers, what it writes after the login (the Enter key of the platform and the setup commands), and what it does when the
/// device refuses the login or falls silent, and the limit on the text that a read of the login may hold.
/// </summary>
/// <remarks>
/// The device is a scripted dialogue (<see cref="AristaScriptedDialogue"/>): the first text is printed at once and each later text after the write that answers the one before. The answers to the questions are written with a carriage return, which the platform description sets for
/// both, and the setup of the session follows once the prompt is read.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AristaTelnetDialogueTests
{
	private const string USER_WRITE = "netops\r";

	private const string PASSWORD_WRITE = TestSessions.PASSWORD + "\r";

	private const string USER_QUESTION = "\r\nlogin: ";

	private const string PASSWORD_QUESTION = "Password: ";

	private readonly ManualTimeProvider _time = new();

	/// <summary>
	/// Verifies that these user-name questions are recognised in any letter case, with or without a space inside the word, with text between the word and the colon, with trailing blanks, and after a banner whose own line mentions the last login: the user name is written with a
	/// carriage return.
	/// </summary>
	/// <param name="question">The question the device prints.</param>
	[Theory]
	[InlineData("\r\nlogin: ")]
	[InlineData("\r\nLogin:")]
	[InlineData("\r\nUsername: ")]
	[InlineData("\r\nUSERNAME:   ")]
	[InlineData("\r\nUser name: ")]
	[InlineData("\r\nUser Name:")]
	[InlineData("\r\nuser: ")]
	[InlineData("\r\nUsername (admin): ")]
	[InlineData("\r\nLast login: Mon Jan  1 00:00:00 2030 from 10.0.0.1\r\nUsername: ")]
	public async Task OpenAsync_WithARecognisedUserNameQuestion_WritesTheUserName(string question)
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = Attach(_time, device, Say(question), Say(PASSWORD_QUESTION), Say(PROMPT));

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time, TransportDescriptor.ForTelnetLike());

		// Assert
		Assert.Equal([USER_WRITE, PASSWORD_WRITE], transport.Writes.Take(2));
	}

	/// <summary>
	/// Verifies that these password questions are recognised in any letter case, for a word that is <c>password</c> or <c>passcode</c>, with text between the word and the colon and trailing blanks: the password is written with a carriage return.
	/// </summary>
	/// <param name="question">The question the device prints.</param>
	[Theory]
	[InlineData("Password: ")]
	[InlineData("password:")]
	[InlineData("PASSWORD:   ")]
	[InlineData("Passcode: ")]
	[InlineData("Password for netops: ")]
	[InlineData("\r\nThe password: expires in three days\r\nPassword: ")]
	public async Task OpenAsync_WithARecognisedPasswordQuestion_WritesThePassword(string question)
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = Attach(_time, device, Say(USER_QUESTION), Say(question), Say(PROMPT));

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time, TransportDescriptor.ForTelnetLike());

		// Assert
		Assert.Equal([USER_WRITE, PASSWORD_WRITE], transport.Writes.Take(2));
	}

	/// <summary>
	/// Verifies the writes of a login over Telnet and of the setup that follows it: the user name, the password, the Enter key that asks for the prompt, the two setup commands each with the Enter key of the platform, and the Enter key that reads the prompt after the setup.
	/// </summary>
	[Fact]
	public async Task OpenAsync_OverTelnetWithTheDialogLogin_WritesTheAnswersThenTheSetupSequence()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = Attach(_time, device, Say(USER_QUESTION), Say(PASSWORD_QUESTION), Say(PROMPT));

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time, TransportDescriptor.ForTelnetLike());

		// Assert
		Assert.Equal([USER_WRITE, PASSWORD_WRITE, "\n", "terminal length 0\n", "terminal width 511\n", "\n"], transport.Writes);
	}

	/// <summary>
	/// Verifies that each of the four refusals of the platform fails the login at once as an authentication failure that is not retriable, in any letter case, without the password in the message and with the password written once.
	/// </summary>
	/// <param name="refusal">The text that the device prints after the password.</param>
	[Theory]
	[InlineData("\r\nLogin incorrect\r\nlogin: ")]
	[InlineData("\r\nlogin  invalid\r\nlogin: ")]
	[InlineData("\r\nLOGIN FAILED\r\nlogin: ")]
	[InlineData("\r\n% Authentication failed\r\nlogin: ")]
	[InlineData("\r\nauthentication failure\r\nlogin: ")]
	[InlineData("\r\nAuthentication fail\r\nlogin: ")]
	[InlineData("\r\nAccess denied\r\nlogin: ")]
	[InlineData("\r\nBad passwords\r\nlogin: ")]
	[InlineData("\r\nBad secrets\r\nlogin: ")]
	public async Task OpenAsync_WhenTheDeviceRefusesTheLogin_ThrowsDeviceAuthenticationException(string refusal)
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = Attach(_time, device, Say(USER_QUESTION), Say(PASSWORD_QUESTION), Say(refusal));

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("arista_eos", transport, _time, TransportDescriptor.ForTelnetLike());

		// Assert
		DeviceAuthenticationException exception = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => open);
		Assert.Equal(NetTillerFailureKind.AuthenticationFailed, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.DoesNotContain(TestSessions.PASSWORD, exception.Message, StringComparison.Ordinal);
		Assert.Equal(1, transport.Writes.Count(static write => write == PASSWORD_WRITE));
	}

	/// <summary>
	/// Verifies that a user-name question that comes back after the password was written fails the login at once as an authentication failure that is not retriable.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheUserNameQuestionComesBackAfterThePassword_ThrowsDeviceAuthenticationException()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = Attach(_time, device, Say(USER_QUESTION), Say(PASSWORD_QUESTION), Say(USER_QUESTION));

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("arista_eos", transport, _time, TransportDescriptor.ForTelnetLike());

		// Assert
		DeviceAuthenticationException exception = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => open);
		Assert.Equal(NetTillerFailureKind.AuthenticationFailed, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.Equal(1, transport.Writes.Count(static write => write == PASSWORD_WRITE));
	}

	/// <summary>
	/// Verifies that the platform names no message of a missing password: the question for the user name that follows the notice is what fails the login, as a refusal, without the password written.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheDeviceAsksForTheUserNameAgain_IsARefusalAndWritesNoPassword()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = Attach(_time, device, Say(USER_QUESTION), Say("\r\nPassword required, but none set\r\nlogin: "));

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("arista_eos", transport, _time, TransportDescriptor.ForTelnetLike());

		// Assert
		DeviceAuthenticationException exception = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => open);
		Assert.Equal(NetTillerFailureKind.AuthenticationFailed, exception.FailureKind);
		Assert.True(exception.IsDeviceRefusal);
		Assert.DoesNotContain(PASSWORD_WRITE, transport.Writes);
	}

	/// <summary>
	/// Verifies that a device that stays silent after the password fails the login at the connection timeout as an authentication failure that the device did not refuse, with the password written once: the login dialog ends only at the prompt, so its wait is bounded by the
	/// connection timeout and a silent device is not a read timeout.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheDeviceIsSilentAfterThePassword_ThrowsDeviceAuthenticationExceptionAtTheConnectionTimeout()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = Attach(_time, device, Say(USER_QUESTION), Say(PASSWORD_QUESTION), Say(SILENCE));

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("arista_eos", transport, _time, TransportDescriptor.ForTelnetLike());

		// Assert
		DeviceAuthenticationException exception = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => open);
		Assert.Equal(NetTillerFailureKind.AuthenticationFailed, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.False(exception.IsDeviceRefusal);
		Assert.Contains("did not complete within the connection timeout", exception.Message, StringComparison.Ordinal);
		Assert.Equal(1, transport.Writes.Count(static write => write == PASSWORD_WRITE));
	}

	/// <summary>
	/// Verifies that a text longer than the output limit of the session fails the read that holds it with the limit, at each read of the login: the wait for the question for the user name, the wait for the question for the password after the user name was written, and the
	/// wait for the prompt after the password was written. A flow never draws a conclusion from truncated text, so none of them takes the question or the prompt at the end of the long text for the one it waits for, and nothing more is written for it.
	/// </summary>
	/// <param name="site">The read that gets the long text.</param>
	/// <param name="userWrites">How many times the user name is written before the read fails.</param>
	/// <param name="passwordWrites">How many times the password is written before the read fails.</param>
	[Theory]
	[InlineData("FirstRead", 0, 0)]
	[InlineData("AfterTheUserName", 1, 0)]
	[InlineData("AfterThePassword", 1, 1)]
	public async Task OpenAsync_WhenAReadOfTheLoginExceedsTheOutputLimit_FailsWithTheLimitAndWritesNoMore(string site, int userWrites, int passwordWrites)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(site);
		const int LIMIT = 300;
		string filler = "\r\n" + new string('x', 2000);
		(string Text, TimeSpan Delay)[] stages = site switch
		{
			"FirstRead" => [Say(filler + USER_QUESTION)],
			"AfterTheUserName" => [Say(USER_QUESTION), Say(filler + PASSWORD_QUESTION)],
			_ => [Say(USER_QUESTION), Say(PASSWORD_QUESTION), Say(filler + PROMPT)],
		};
		ScriptedDeviceTransport transport = Attach(_time, new EosScript("arista1", startPrivileged: true), stages);
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			DriverRegistry = AllDrivers.Registry,
			Port = 23,
			DeviceType = "arista_eos",
			Transport = TransportDescriptor.ForTelnetLike(),
			Username = "netops",
			Password = TestSessions.PASSWORD,
			TimeProvider = _time,
			MaxBufferedOutputLength = LIMIT,
		};

		// Act
		DeviceOutputLimitExceededException exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => TestSessions.OpenAsync(transport, options));

		// Assert
		Assert.Equal(LIMIT, exception.Limit);
		Assert.Equal(userWrites, transport.Writes.Count(static write => write == USER_WRITE));
		Assert.Equal(passwordWrites, transport.Writes.Count(static write => write == PASSWORD_WRITE));
		Assert.Equal(userWrites + passwordWrites, transport.Writes.Count);
	}
}
