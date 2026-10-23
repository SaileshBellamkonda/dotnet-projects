// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the login dialogue of the <c>cisco_asa</c> driver that need the internals of the core: the dialogue of each shape whose password is accepted the first time, which is checked through the base prompt that the session found.
/// </summary>
/// <remarks>
/// The tests of the dialogue that read nothing of the internals of the core are in the test project of the Cisco package.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoAsaLoginDialogueTests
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

	/// <summary>Gets the dialogues that accept the password the first time: the shape, and the user names and passwords typed.</summary>
	public static TheoryData<string, int, int> PassingDialogues => new()
	{
		{ nameof(Shape.EveryRound), 1, 1 },
		{ nameof(Shape.PasswordOnly), 0, 1 },
		{ nameof(Shape.UserNameOnce), 1, 1 },
	};

	/// <summary>
	/// Verifies that a password accepted the first time opens the session, with each credential typed once.
	/// </summary>
	/// <param name="shape">The kind of dialogue.</param>
	/// <param name="userNames">The user names the driver types.</param>
	/// <param name="passwords">The passwords the driver types.</param>
	[Theory]
	[MemberData(nameof(PassingDialogues))]
	public async Task OpenAsync_WhenThePasswordIsAcceptedTheFirstTime_Opens(string shape, int userNames, int passwords)
	{
		// Arrange
		AsaScript device = new("ciscoasa", loginUser: "netops", loginPassword: TestSessions.PASSWORD);
		ScriptedDeviceTransport transport = AttachWithDialogue(device, Enum.Parse<Shape>(shape), acceptedAttempt: 1, TimeSpan.Zero);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("cisco_asa", _time, secret: null));

		// Assert
		Assert.True(device.Privileged);
		Assert.Equal(userNames, transport.Writes.Count(static write => write == USER_WRITE));
		Assert.Equal(passwords, transport.Writes.Count(static write => write == PASSWORD_WRITE));
		Assert.Equal("ciscoasa", session.BasePrompt);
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
