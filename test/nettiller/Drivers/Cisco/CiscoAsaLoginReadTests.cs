// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of the login dialogue of the <c>cisco_asa</c> driver, which runs when the session has no enable secret: that the driver answers each question once, how
/// it behaves when the firewall asks only for a password or asks for a user name that is not configured, and how long it waits for a question.
/// </summary>
/// <remarks>
/// The firewall is the scripted one (<see cref="AsaScript"/>) with the login exchange replaced by a dialogue that accepts the password on a chosen attempt. A question that comes back
/// after its answer is a refusal, so a password that would be accepted only on a second attempt is never typed again.
/// The test that reads the base prompt that the session found is in the test project of the core.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoAsaLoginReadTests
{
	private const string USER_WRITE = "netops\n";

	private const string PASSWORD_WRITE = TestSessions.PASSWORD + "\n";

	private readonly ManualTimeProvider _time = new();

	private enum Shape
	{
		/// <summary>The user name and the password are asked in every round.</summary>
		EveryRound,

		/// <summary>Only the password is asked.</summary>
		PasswordOnly,

		/// <summary>The user name is asked once, then the password again and again.</summary>
		UserNameOnce,
	}

	/// <summary>Gets the dialogues that would accept the password only on the second attempt: the shape, the attempt that is accepted, and the answers typed before the driver gives up.</summary>
	public static TheoryData<string, int, int, int> SecondAttempts => new()
	{
		{ nameof(Shape.EveryRound), 2, 1, 1 },
		{ nameof(Shape.PasswordOnly), 2, 0, 1 },
		{ nameof(Shape.UserNameOnce), 2, 1, 1 },
	};

	/// <summary>
	/// Verifies that a question that comes back after its answer is a failed login: the driver types each credential once, gives up without waiting, and the transport is disposed.
	/// </summary>
	/// <param name="shape">The kind of dialogue.</param>
	/// <param name="acceptedAttempt">The attempt at which the device would accept the password.</param>
	/// <param name="userNames">The user names the driver types.</param>
	/// <param name="passwords">The passwords the driver types.</param>
	[Theory]
	[MemberData(nameof(SecondAttempts))]
	public async Task OpenAsync_WhenThePasswordWouldBeAcceptedOnlyOnTheSecondAttempt_ThrowsDeviceAuthenticationException(string shape, int acceptedAttempt, int userNames, int passwords)
	{
		// Arrange
		AsaScript device = new("ciscoasa", loginUser: "netops", loginPassword: TestSessions.PASSWORD);
		ScriptedDeviceTransport transport = AttachWithDialogue(device, Enum.Parse<Shape>(shape), acceptedAttempt, TimeSpan.Zero);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync(transport, TestSessions.Options("cisco_asa", _time, secret: null));

		// Assert
		DeviceAuthenticationException exception = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => open);
		Assert.Equal(NetTillerFailureKind.AuthenticationFailed, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.Equal(DeviceStateImpact.None, exception.DeviceStateImpact);
		Assert.Null(exception.InnerException);
		Assert.Equal(userNames, transport.Writes.Count(static write => write == USER_WRITE));
		Assert.Equal(passwords, transport.Writes.Count(static write => write == PASSWORD_WRITE));
		Assert.DoesNotContain(TestSessions.PASSWORD, exception.Message, StringComparison.Ordinal);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that a firewall that asks for a user name when none is configured fails the login at once, without typing a password.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheFirewallAsksForAUserNameAndNoneIsConfigured_ThrowsDeviceAuthenticationExceptionWithoutTypingAPassword()
	{
		// Arrange
		AsaScript device = new("ciscoasa", loginUser: "netops", loginPassword: TestSessions.PASSWORD);
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync(transport, TestSessions.Options("cisco_asa", _time, username: null, secret: null));

		// Assert
		DeviceAuthenticationException exception = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => open);
		Assert.Equal(NetTillerFailureKind.AuthenticationFailed, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.Equal(DeviceStateImpact.None, exception.DeviceStateImpact);
		Assert.DoesNotContain(transport.Writes, static write => write.Contains(TestSessions.PASSWORD, StringComparison.Ordinal));
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that a dialogue that asks only for a password works without a configured user name.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheFirewallAsksOnlyForAPasswordAndNoUserNameIsConfigured_Opens()
	{
		// Arrange
		AsaScript device = new("ciscoasa", loginUser: "netops", loginPassword: TestSessions.PASSWORD);
		ScriptedDeviceTransport transport = AttachWithDialogue(device, Shape.PasswordOnly, acceptedAttempt: 1, TimeSpan.Zero);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("cisco_asa", _time, username: null, secret: null));

		// Assert
		Assert.True(device.Privileged);
		Assert.Equal(1, transport.Writes.Count(static write => write == PASSWORD_WRITE));
		Assert.DoesNotContain(USER_WRITE, transport.Writes);
	}

	/// <summary>
	/// Verifies that a read of the dialogue that ends in the privileged prompt after a question is finished by the prompt: nothing is typed.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheReplyToLoginEndsInThePrivilegedPrompt_TypesNothing()
	{
		// Arrange
		AsaScript device = new("ciscoasa", loginUser: "netops", loginPassword: TestSessions.PASSWORD);
		ScriptedDeviceTransport transport = device.Attach(_time);
		transport.On("login\n", "login\r\nUsername: \r\nciscoasa# ");

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("cisco_asa", _time, secret: null));

		// Assert
		Assert.DoesNotContain(USER_WRITE, transport.Writes);
		Assert.DoesNotContain(PASSWORD_WRITE, transport.Writes);
	}

	/// <summary>Plays a firewall whose login exchange is a dialogue of the given shape that accepts the password at the given attempt.</summary>
	/// <param name="device">The scripted firewall that plays everything else.</param>
	/// <param name="shape">The kind of dialogue.</param>
	/// <param name="acceptedAttempt">The attempt at which the password is accepted.</param>
	/// <param name="firstQuestionDelay">The time between the <c>login</c> command and the first question.</param>
	/// <returns>The transport.</returns>
	private ScriptedDeviceTransport AttachWithDialogue(AsaScript device, Shape shape, int acceptedAttempt, TimeSpan firstQuestionDelay)
	{
		ScriptedDeviceTransport transport = device.Attach(_time);
		Func<string, IReadOnlyList<ScriptChunk>?> scripted = transport.Responder!;
		Dialogue dialogue = new(shape, acceptedAttempt, firstQuestionDelay, scripted);
		transport.Responder = data => dialogue.Respond(data) ?? scripted(data);
		return transport;
	}

	private sealed class Dialogue(Shape shape, int acceptedAttempt, TimeSpan firstQuestionDelay, Func<string, IReadOnlyList<ScriptChunk>?> firewall)
	{
		private bool _started;

		private bool _askedForUser;

		private bool _expectsUser;

		private bool _expectsPassword;

		private int _passwords;

		public IReadOnlyList<ScriptChunk>? Respond(string data)
		{
			string line = data.TrimEnd('\r', '\n');
			if (!_started)
			{
				if (line != "login")
				{
					return null;
				}

				_started = true;
				return Ask(line + "\r\n", firstQuestionDelay);
			}

			if (_expectsUser)
			{
				_expectsUser = false;
				_expectsPassword = true;
				return [new ScriptChunk(line + "\r\nPassword: ")];
			}

			if (!_expectsPassword)
			{
				return null;
			}

			_expectsPassword = false;
			_passwords++;
			if (_passwords == acceptedAttempt)
			{
				_ = firewall("login\n");
				_ = firewall("netops\n");
				return firewall(TestSessions.PASSWORD + "\n");
			}

			return Ask("\r\nAccess denied.\r\n", TimeSpan.Zero);
		}

		private List<ScriptChunk> Ask(string leading, TimeSpan delay)
		{
			bool user = shape == Shape.EveryRound || (shape == Shape.UserNameOnce && !_askedForUser);
			_askedForUser |= user;
			_expectsUser = user;
			_expectsPassword = !user;
			return [new ScriptChunk(leading + (user ? "Username: " : "Password: "), delay)];
		}
	}
}
