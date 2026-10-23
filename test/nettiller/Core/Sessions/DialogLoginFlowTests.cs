// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// Tests of the dialog login flow of the engine (<see cref="DeviceDriver.DialogLoginAsync"/>) against a platform made of a description, one clause of the login at a time: what ends the login, what is typed and how a line
/// ends, the questions, the refusals, the Enter key, the messages, and the transport the session is opened over.
/// </summary>
/// <remarks>
/// <para>
/// The scenarios of the older login dialog tests (<see cref="DialogLoginSafetyTests"/>, <see cref="DialogLoginStateMachineTests"/>) run the real platforms; this class pins the rules of the flow on a platform of its own
/// (<c>lab</c>, reached over a protocol that logs in with a dialog in the session) so that a change to the data of a real platform cannot hide a change to the flow.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DialogLoginFlowTests
{
	private const string LAB = "lab";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static PlatformDescriptor Lab(DialogLoginSpec? spec = null) =>
		CiscoDescriptors.Common with
		{
			Name = "lab",
			AcceptedLogins = [TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog],
			DialogLogin = spec ?? new DialogLoginSpec(),
		};

	private static DeviceDriverRegistry Registry(PlatformDescriptor descriptor) =>
		DeviceDriverRegistry.CreateBuilder().Add(LAB, () => new DescriptorDriver(descriptor)).Build();

	private static DeviceConnectionOptions Options(ManualTimeProvider time, PlatformDescriptor lab, TimeSpan? readTimeout = null, string? username = "netops") =>
		TestSessions.Options(LAB, time, username: username, readTimeout: readTimeout, driverRegistry: Registry(lab), protocol: TransportDescriptor.ForTelnetLike());

	// A device that asks for the user name, then for the password, and shows its prompt when both are right.
	private static ScriptedDeviceTransport LoginDevice(ManualTimeProvider time, string greeting = "Username: ")
	{
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, prompt: "router#");
		transport.Emit(greeting);
		bool loggedIn = false;
		transport.Responder = write =>
		{
			if (loggedIn)
			{
				return null;
			}

			string line = write.TrimEnd('\r', '\n');
			if (line == "netops")
			{
				return [new ScriptChunk("Password: ")];
			}

			if (line == TestSessions.PASSWORD)
			{
				loggedIn = true;
				return [new ScriptChunk("\r\nrouter#")];
			}

			return [];
		};
		return transport;
	}

	#region What ends the login

	/// <summary>
	/// Verifies that a device that shows its prompt at once is not answered at all: the login ends at the prompt and writes nothing, so the first write of the session is its own Enter key.
	/// </summary>
	[Fact]
	public async Task DialogLogin_WhenThePromptIsAlreadyShown_WritesNothing()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, prompt: "router#");
		transport.Emit("Welcome to the lab.\r\n\r\nrouter#");

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, Options(time, Lab()), Ct);

		// Assert
		Assert.Equal("\n", transport.Writes[0]);
		Assert.DoesNotContain(transport.Writes, static write => write.Contains("netops", StringComparison.Ordinal));
		Assert.DoesNotContain(transport.Writes, static write => write.Contains(TestSessions.PASSWORD, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies the whole exchange: the user name and the password are typed once each, in this order, each in answer to its prompt, and nothing else is written before the session's own Enter key.
	/// </summary>
	[Fact]
	public async Task DialogLogin_AnswersTheUserNameThenThePasswordOnce()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = LoginDevice(time);

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, Options(time, Lab()), Ct);

		// Assert
		Assert.Equal(["netops\r", TestSessions.PASSWORD + "\r", "\n"], transport.Writes.Take(3));
		Assert.Equal(1, transport.Writes.Count(static write => write.Contains(TestSessions.PASSWORD, StringComparison.Ordinal)));
	}

	/// <summary>
	/// Verifies that the data of the description decides how each answer ends: a null line end is the Enter key of the platform (a line feed, which the Telnet transport turns into a carriage return and a line feed on the wire), anything else is typed as it is.
	/// </summary>
	/// <param name="userNameTerminator">The line end of the user name.</param>
	/// <param name="passwordTerminator">The line end of the password.</param>
	/// <param name="expectedUserName">The text written for the user name.</param>
	/// <param name="expectedPassword">The text written for the password.</param>
	[Theory]
	[InlineData("\r", "\r", "netops\r", "login-p4ssword\r")]
	[InlineData(null, "\r", "netops\n", "login-p4ssword\r")]
	[InlineData("\r", null, "netops\r", "login-p4ssword\n")]
	[InlineData("\n", "\r\n", "netops\n", "login-p4ssword\r\n")]
	public async Task DialogLogin_EndsEachAnswerAsTheDescriptionSays(string? userNameTerminator, string? passwordTerminator, string expectedUserName, string expectedPassword)
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = LoginDevice(time);
		PlatformDescriptor lab = Lab(new DialogLoginSpec { UserNameTerminator = userNameTerminator, PasswordTerminator = passwordTerminator });

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, Options(time, lab), Ct);

		// Assert
		Assert.Equal([expectedUserName, expectedPassword], transport.Writes.Take(2));
	}

	/// <summary>
	/// Verifies that the prompt of the description, not the one of the platform, ends the login when the description names one.
	/// </summary>
	[Fact]
	public async Task DialogLogin_WithAPromptPattern_EndsAtThatPrompt()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, prompt: "router#");
		transport.Emit("Please wait #");
		transport.EmitAfter(TimeSpan.FromSeconds(2), " READY\r\n");
		TimeSpan? firstWriteAt = null;
		transport.Responder = _ =>
		{
			firstWriteAt ??= time.Elapsed;
			return null;
		};
		PlatformDescriptor lab = Lab(new DialogLoginSpec { PromptPattern = @"READY[ \t\r\n]*\z" });

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, Options(time, lab), Ct);

		// Assert
		Assert.Equal("\n", transport.Writes[0]);
		Assert.True(firstWriteAt >= TimeSpan.FromSeconds(2), "The login ended at the prompt of the platform, not at the one of the description.");
		Assert.DoesNotContain(transport.Writes, static write => write.Contains("netops", StringComparison.Ordinal));
	}

	#endregion

	#region Questions

	/// <summary>
	/// Verifies that a question of the description is answered once, with the Enter key of the transport after the answer, wherever it comes in the exchange, and that the login still ends at the prompt.
	/// </summary>
	[Fact]
	public async Task DialogLogin_AnswersAQuestionOfTheDescriptionOnce()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, prompt: "router#");
		transport.Emit("Username: ");
		bool loggedIn = false;
		transport.Responder = write =>
		{
			if (loggedIn)
			{
				return null;
			}

			string line = write.TrimEnd('\r', '\n');
			return line switch
			{
				"netops" => [new ScriptChunk("Password: ")],
				TestSessions.PASSWORD => [new ScriptChunk("\r\nYour password has expired. Change it now? [Y/N]: ")],
				"N" => Done(),
				_ => [],
			};

			IReadOnlyList<ScriptChunk> Done()
			{
				loggedIn = true;
				return [new ScriptChunk("\r\nrouter#")];
			}
		};
		PlatformDescriptor lab = Lab(new DialogLoginSpec { Questions = [new StartupQuestion { Pattern = @"Change it now\? \[Y/N\]:[ \t]*\z", Answer = "N" }] });

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, Options(time, lab), Ct);

		// Assert
		Assert.Equal(["netops\r", TestSessions.PASSWORD + "\r", "N\n"], transport.Writes.Take(3));
		Assert.Equal(1, transport.Writes.Count(static write => write.StartsWith('N')));
	}

	/// <summary>
	/// Verifies that a question that ends in the words of a prompt for the password is taken for the question, and not for a device that asks for the credentials again.
	/// </summary>
	[Fact]
	public async Task DialogLogin_AQuestionThatEndsLikeAPasswordPrompt_IsAnsweredAndNotTakenForARepeatedLogin()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, prompt: "router#");
		transport.Emit("Username: ");
		bool loggedIn = false;
		transport.Responder = write =>
		{
			if (loggedIn)
			{
				return null;
			}

			string line = write.TrimEnd('\r', '\n');
			if (line == "netops")
			{
				return [new ScriptChunk("Password: ")];
			}

			if (line == TestSessions.PASSWORD)
			{
				return [new ScriptChunk("\r\nSelect a password rule (Enter keeps it):")];
			}

			if (line == "N")
			{
				loggedIn = true;
				return [new ScriptChunk("\r\nrouter#")];
			}

			return [];
		};
		PlatformDescriptor lab = Lab(new DialogLoginSpec { Questions = [new StartupQuestion { Pattern = @"Select a password rule[^\r\n]*:[ \t]*\z", Answer = "N" }] });

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, Options(time, lab), Ct);

		// Assert
		Assert.Equal(["netops\r", TestSessions.PASSWORD + "\r", "N\n"], transport.Writes.Take(3));
	}

	/// <summary>
	/// Verifies that a question of the platform (the setup dialog of a router that was never configured) is answered during the login as well, before the prompt for the user name.
	/// </summary>
	[Fact]
	public async Task DialogLogin_AnswersAStartupQuestionOfThePlatform()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = LoginDevice(time, greeting: "Would you like to enter the initial configuration dialog? [yes/no]: ");
		transport.Responder = write =>
		{
			string line = write.TrimEnd('\r', '\n');
			return line switch
			{
				"no" => [new ScriptChunk("\r\nUsername: ")],
				"netops" => [new ScriptChunk("Password: ")],
				TestSessions.PASSWORD => [new ScriptChunk("\r\nrouter#")],
				_ => null,
			};
		};

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("cisco_ios", time, protocol: TransportDescriptor.ForTelnetLike()));

		// Assert
		Assert.Equal(["no\n", "netops\r", TestSessions.PASSWORD + "\r"], transport.Writes.Take(3));
	}

	#endregion

	#region Refusals

	/// <summary>
	/// Verifies that a refusal ends the login with the exception for rejected credentials, whether it comes after the user name or after the password, and that the password is not typed again.
	/// </summary>
	/// <param name="refusal">What the device prints.</param>
	/// <param name="afterThePassword">Whether the refusal follows the password (otherwise it follows the user name).</param>
	[Theory]
	[InlineData("\r\nLogin incorrect\r\n\r\nUsername: ", true)]
	[InlineData("\r\n% Authentication failed\r\n", true)]
	[InlineData("\r\n% Access denied\r\n", true)]
	[InlineData("\r\n% Bad passwords\r\n", true)]
	[InlineData("\r\nLOGIN INVALID\r\nUsername: ", false)]
	public async Task DialogLogin_ARefusalEndsTheLoginWithoutTypingThePasswordAgain(string refusal, bool afterThePassword)
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, prompt: "router#");
		transport.Emit("Username: ");
		transport.Responder = write =>
		{
			string line = write.TrimEnd('\r', '\n');
			if (line == "netops")
			{
				return [new ScriptChunk(afterThePassword ? "Password: " : refusal)];
			}

			return line == TestSessions.PASSWORD ? [new ScriptChunk(refusal)] : [];
		};

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(
			() => DeviceSession.CreateAsync(transport, Options(time, Lab()), Ct));

		// Assert
		Assert.Contains("refused the credentials", failure.Message, StringComparison.Ordinal);
		Assert.True(transport.Writes.Count(static write => write.Contains(TestSessions.PASSWORD, StringComparison.Ordinal)) <= 1);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that a banner which mentions a refusal before anything was typed is not a refusal: the login goes on and succeeds.
	/// </summary>
	[Fact]
	public async Task DialogLogin_ABannerThatMentionsARefusalBeforeAnythingWasTyped_IsNotARefusal()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = LoginDevice(time, greeting: "Access denied for unauthorized users. Login incorrect attempts are logged.\r\nUsername: ");

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, Options(time, Lab()), Ct);

		// Assert
		Assert.True(session.IsAlive);
		Assert.Equal(1, transport.Writes.Count(static write => write.Contains(TestSessions.PASSWORD, StringComparison.Ordinal)));
	}

	/// <summary>
	/// Verifies that a device which reports that the account has no password fails the login before anything is typed, with a fixed message.
	/// </summary>
	[Fact]
	public async Task DialogLogin_WhenTheDeviceHasNoPasswordForTheAccount_FailsBeforeTypingAnything()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time);
		transport.Emit("Username: ");
		transport.Responder = write => write.StartsWith("netops", StringComparison.Ordinal) ? [new ScriptChunk("Password required, but none set\r\n")] : [];

		PlatformDescriptor lab = Lab(new DialogLoginSpec { NoPasswordPattern = "password required, but none set" });

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(
			() => DeviceSession.CreateAsync(transport, Options(time, lab), Ct));

		// Assert
		Assert.Equal("Dialog login failed: the device reports that no password is configured for this account.", failure.Message);
		Assert.DoesNotContain(transport.Writes, static write => write.Contains(TestSessions.PASSWORD, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a second prompt for the user name after the password was typed is a failed login, and that a second prompt for the user name before it was typed is too: neither credential is ever typed twice.
	/// </summary>
	[Fact]
	public async Task DialogLogin_AUserNamePromptAfterThePassword_FailsWithoutTypingAnythingAgain()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time);
		transport.Emit("Username: ");
		transport.Responder = write =>
		{
			string line = write.TrimEnd('\r', '\n');
			return line == "netops" ? [new ScriptChunk("Password: ")] : line == TestSessions.PASSWORD ? [new ScriptChunk("\r\nUsername: ")] : [];
		};

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(
			() => DeviceSession.CreateAsync(transport, Options(time, Lab()), Ct));

		// Assert
		Assert.Equal("Dialog login failed: the device asked for the credentials again after the password was already sent once; it is never sent a second time, to avoid locking the account.", failure.Message);
		Assert.Equal(2, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that a prompt for the user name that comes back after the user name was typed is a failed login: the user name is typed once too, and the password is never typed to a device that did not accept it.
	/// </summary>
	[Fact]
	public async Task DialogLogin_AUserNamePromptAfterTheUserName_FailsWithoutTypingItAgain()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time);
		transport.Emit("Username: ");
		transport.Responder = write => write.StartsWith("netops", StringComparison.Ordinal) ? [new ScriptChunk("\r\nUsername: ")] : [];

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(
			() => DeviceSession.CreateAsync(transport, Options(time, Lab()), Ct));

		// Assert
		Assert.Equal("Dialog login failed: the device asked for the credentials again after the password was already sent once; it is never sent a second time, to avoid locking the account.", failure.Message);
		Assert.Equal(["netops\r"], transport.Writes);
	}

	/// <summary>
	/// Verifies that a failed login never carries the password, the user name or a line of the device in its message, even when the device echoes the password back before it refuses it.
	/// </summary>
	[Fact]
	public async Task DialogLogin_TheMessageOfAFailureIsFixedText()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time);
		transport.Emit("Username: ");
		transport.Responder = write =>
		{
			string line = write.TrimEnd('\r', '\n');
			return line == "netops"
				? [new ScriptChunk("Password: ")]
				: line == TestSessions.PASSWORD ? [new ScriptChunk(TestSessions.PASSWORD + "\r\nLogin incorrect for netops from 192.0.2.7\r\n")] : [];
		};

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(
			() => DeviceSession.CreateAsync(transport, Options(time, Lab()), Ct));

		// Assert
		Assert.Equal("Dialog login failed: the device refused the credentials.", failure.Message);
		Assert.Null(failure.InnerException);
	}

	#endregion

	#region The Enter key

	// The read timeout of the options of these tests, and a connection timeout that leaves room for several reads.
	private static readonly TimeSpan _readTimeout = TimeSpan.FromSeconds(2);

	private static readonly TimeSpan _connectionTimeout = TimeSpan.FromSeconds(30);

	private static DeviceConnectionOptions SilentOptions(ManualTimeProvider time, string? username = "netops") =>
		new()
		{
			Host = "device.example.com",
			Port = 22,
			DeviceType = LAB,
			Username = username,
			Password = TestSessions.PASSWORD,
			TimeProvider = time,
			ReadTimeout = _readTimeout,
			ConnectionTimeout = _connectionTimeout,
			DriverRegistry = Registry(Lab()),
			Transport = TransportDescriptor.ForTelnetLike(),
		};

	// A device that logs in as usual and also answers the waking key, noting when it came.
	private static ScriptedDeviceTransport WakeableDevice(ManualTimeProvider time, List<TimeSpan> wokenAt, string answerToWakeKey)
	{
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, prompt: "router#");
		bool loggedIn = false;
		transport.Responder = write =>
		{
			if (loggedIn)
			{
				return null;
			}

			if (write == "\r")
			{
				wokenAt.Add(time.Elapsed);
				return [new ScriptChunk(answerToWakeKey)];
			}

			string line = write.TrimEnd('\r', '\n');
			if (line == "netops")
			{
				return [new ScriptChunk("Password: ")];
			}

			loggedIn = line == TestSessions.PASSWORD;
			return loggedIn ? [new ScriptChunk("\r\nrouter#")] : [];
		};
		return transport;
	}

	/// <summary>
	/// Verifies that a device which is silent until a key is pressed, with or without a greeting before the silence, gets one carriage return after a whole read timeout of silence and then logs in.
	/// </summary>
	/// <param name="greeting">What the device prints before it goes silent.</param>
	[Theory]
	[InlineData("")]
	[InlineData("Connected to port 7.\r\nPress RETURN to get started.\r\n")]
	public async Task DialogLogin_ADeviceThatIsQuietAndThenPrompts_GetsOneCarriageReturnAndLogsIn(string greeting)
	{
		// Arrange
		ManualTimeProvider time = new();
		List<TimeSpan> wokenAt = [];
		ScriptedDeviceTransport transport = WakeableDevice(time, wokenAt, "\r\nUsername: ");
		if (!string.IsNullOrEmpty(greeting))
		{
			_ = transport.Emit(greeting);
		}

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, SilentOptions(time), Ct);

		// Assert
		Assert.Equal(["\r", "netops\r", TestSessions.PASSWORD + "\r"], transport.Writes.Take(3));
		Assert.True(Assert.Single(wokenAt) >= _readTimeout);
	}

	/// <summary>
	/// Verifies that a slow device, whose prompt arrives within the read timeout, and a device that is still sending, with pauses shorter than the read timeout, get no waking key.
	/// </summary>
	/// <param name="stillSending">Whether the device prints a banner over several read timeouts before its prompt.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task DialogLogin_ASlowOrStillSendingDevice_GetsNoWakingKey(bool stillSending)
	{
		// Arrange
		ManualTimeProvider time = new();
		List<TimeSpan> wokenAt = [];
		ScriptedDeviceTransport transport = WakeableDevice(time, wokenAt, "");
		if (stillSending)
		{
			for (int line = 1; line <= 5; line++)
			{
				_ = transport.EmitAfter(TimeSpan.FromSeconds(1.5 * line), "Notice line.\r\n");
			}

			_ = transport.EmitAfter(TimeSpan.FromSeconds(9), "Username: ");
		}
		else
		{
			_ = transport.EmitAfter(TimeSpan.FromSeconds(1.5), "Username: ");
		}

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, SilentOptions(time), Ct);

		// Assert
		Assert.Empty(wokenAt);
		Assert.Equal(["netops\r", TestSessions.PASSWORD + "\r"], transport.Writes.Take(2));
	}

	/// <summary>Verifies that a device which shows its prompt only when a key is pressed after the password gets one carriage return, after a whole read timeout.</summary>
	[Fact]
	public async Task DialogLogin_ADeviceThatIsQuietAfterThePassword_GetsOneCarriageReturn()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, prompt: "router#");
		_ = transport.Emit("Username: ");
		bool loggedIn = false;
		TimeSpan? passwordAt = null;
		TimeSpan? wokenAt = null;
		transport.Responder = write =>
		{
			if (loggedIn)
			{
				return null;
			}

			string line = write.TrimEnd('\r', '\n');
			if (write == "\r")
			{
				loggedIn = true;
				wokenAt = time.Elapsed;
				return [new ScriptChunk("\r\nrouter#")];
			}

			if (line == TestSessions.PASSWORD)
			{
				passwordAt = time.Elapsed;
				return [new ScriptChunk("\r\nWelcome.\r\n")];
			}

			return line == "netops" ? [new ScriptChunk("Password: ")] : [];
		};

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, SilentOptions(time), Ct);

		// Assert
		Assert.Equal(["netops\r", TestSessions.PASSWORD + "\r", "\r"], transport.Writes.Take(3));
		Assert.True(wokenAt - passwordAt >= _readTimeout);
	}

	/// <summary>
	/// Verifies that a login whose question for the password the patterns do not know (no colon) still opens: Enter is pressed after a whole read timeout of silence, and the password is never written.
	/// </summary>
	[Fact]
	public async Task DialogLogin_AQuestionThePatternsDoNotKnow_IsPassedWithEnterAndWithoutThePassword()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, prompt: "router#");
		_ = transport.Emit("Username: ");
		bool loggedIn = false;
		transport.Responder = write =>
		{
			if (loggedIn)
			{
				return null;
			}

			if (write.TrimEnd('\r', '\n') == "netops")
			{
				return [new ScriptChunk("Password")];
			}

			loggedIn = write == "\r";
			return loggedIn ? [new ScriptChunk("\r\nrouter#")] : [];
		};

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, SilentOptions(time), Ct);

		// Assert
		Assert.Equal(["netops\r", "\r"], transport.Writes.Take(2));
		Assert.DoesNotContain(transport.Writes, static write => write.Contains(TestSessions.PASSWORD, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a prompt for the user name on a connection without a user name gets no credential: nothing but Enter is written, and the login ends at the connection timeout.
	/// </summary>
	[Fact]
	public async Task DialogLogin_AUserNamePromptWithoutAUserName_GetsNoCredential()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time);
		_ = transport.Emit("Username: ");
		transport.Responder = _ => [];

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => DeviceSession.CreateAsync(transport, SilentOptions(time, username: null), Ct));

		// Assert
		Assert.Contains("connection timeout", failure.Message, StringComparison.Ordinal);
		Assert.All(transport.Writes, static write => Assert.Equal("\r", write));
	}

	/// <summary>Verifies that a device which stays silent gets a key after each whole read timeout, and the login ends at the connection timeout.</summary>
	[Fact]
	public async Task DialogLogin_ADeviceThatStaysSilent_GetsAKeyAfterEachReadTimeout()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time);
		List<TimeSpan> wokenAt = [];
		transport.Responder = _ =>
		{
			wokenAt.Add(time.Elapsed);
			return [];
		};

		// Act
		_ = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => DeviceSession.CreateAsync(transport, SilentOptions(time), Ct));

		// Assert
		Assert.All(transport.Writes, static write => Assert.Equal("\r", write));
		Assert.True(wokenAt.Count > 1);
		Assert.Equal([_readTimeout, _readTimeout * 2], wokenAt.Take(2));
	}

	/// <summary>
	/// Verifies that a channel which the device closes while it asks for nothing fails the login with the cause, before any key could have been sent.
	/// </summary>
	[Fact]
	public async Task DialogLogin_AClosedChannel_FailsWithTheCauseWithoutAKey()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time);
		_ = transport.Emit("Connection refused by the line.\r\n");
		transport.Close();

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => DeviceSession.CreateAsync(transport, SilentOptions(time), Ct));

		// Assert
		Assert.Equal("Dialog login failed: the device closed the connection before login completed.", failure.Message);
		_ = Assert.IsType<DeviceReadException>(failure.InnerException);
		Assert.False(failure.IsDeviceRefusal);
		Assert.Empty(transport.Writes);
	}

	#endregion

	#region Credentials the connection does not have, and input it must not trust

	/// <summary>
	/// Verifies that a prompt for the password on a connection without a password types nothing and fails the login with a fixed message: an empty answer to a password prompt can lock an account.
	/// </summary>
	[Fact]
	public async Task DialogLogin_APasswordPromptWithoutAConfiguredPassword_TypesNothing()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time);
		transport.Emit("Password: ");
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			Port = 22,
			DeviceType = LAB,
			Username = "netops",
			Password = null,
			TimeProvider = time,
			DriverRegistry = Registry(Lab()),
			Transport = TransportDescriptor.ForTelnetLike(),
		};

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => DeviceSession.CreateAsync(transport, options, Ct));

		// Assert
		Assert.Contains("none is configured", failure.Message, StringComparison.Ordinal);
		Assert.Empty(transport.Writes);
	}

	/// <summary>
	/// Verifies that a user name that holds a line break is refused before anything is written: the second line would be typed as a command.
	/// </summary>
	[Fact]
	public async Task DialogLogin_AUserNameWithALineBreak_IsRefusedBeforeAnythingIsWritten()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = LoginDevice(time);
		DeviceConnectionOptions options = Options(time, Lab(), username: "netops\r\nshow secrets");

		// Act
		ArgumentException failure = await Assert.ThrowsAnyAsync<ArgumentException>(() => DeviceSession.CreateAsync(transport, options, Ct));

		// Assert
		Assert.DoesNotContain("show secrets", failure.Message, StringComparison.Ordinal);
		Assert.Empty(transport.Writes);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that a banner larger than the output limit fails the login as an output limit failure, not as a device that closed the connection.
	/// </summary>
	[Fact]
	public async Task DialogLogin_ABannerOverTheOutputLimit_KeepsItsOwnFailure()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time);
		transport.Emit(new string('x', 5000));
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			Port = 22,
			DeviceType = LAB,
			Username = "netops",
			Password = TestSessions.PASSWORD,
			TimeProvider = time,
			DriverRegistry = Registry(Lab()),
			Transport = TransportDescriptor.ForTelnetLike(),
			MaxBufferedOutputLength = 1024,
		};

		// Act
		DeviceOutputLimitExceededException failure = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => DeviceSession.CreateAsync(transport, options, Ct));

		// Assert
		Assert.Equal(1024, failure.Limit);
		Assert.Empty(transport.Writes);
	}

	/// <summary>
	/// Verifies that the enable secret is not the login's business: the login types the user name and the password and no more, and the privileged mode that follows is entered as on any other transport, with the secret
	/// typed once, at the question that the <c>enable</c> command asks.
	/// </summary>
	[Fact]
	public async Task DialogLogin_ThePrivilegedModeSecretIsNotTypedByTheLogin_AndIsTypedOnceAtTheQuestionOfEnable()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, prompt: "router>");
		transport.Emit("Username: ");
		bool loggedIn = false;
		bool awaitingSecret = false;
		transport.Responder = write =>
		{
			string line = write.TrimEnd('\r', '\n');
			if (awaitingSecret)
			{
				awaitingSecret = false;
				transport.Prompt = "router#";
				return [new ScriptChunk("\r\nrouter#")];
			}

			if (!loggedIn)
			{
				if (line == "netops")
				{
					return [new ScriptChunk("Password: ")];
				}

				if (line == TestSessions.PASSWORD)
				{
					loggedIn = true;
					return [new ScriptChunk("\r\nrouter>")];
				}

				return [];
			}

			if (line == "enable")
			{
				awaitingSecret = true;
				return [new ScriptChunk("enable\r\nPassword: ")];
			}

			return null;
		};
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, Options(time, Lab()), Ct);
		int writesAfterLogin = transport.Writes.Count;
		bool secretTypedByTheLogin = transport.Writes.Any(static write => write.Contains(TestSessions.SECRET, StringComparison.Ordinal));

		// Act
		await session.EnableAsync(Ct);

		// Assert
		Assert.False(secretTypedByTheLogin);
		string[] afterLogin = [.. transport.Writes.Skip(writesAfterLogin)];
		Assert.Equal(1, afterLogin.Count(static write => write.Contains(TestSessions.SECRET, StringComparison.Ordinal)));
		Assert.Equal("enable\n", afterLogin[Array.FindIndex(afterLogin, static write => write.Contains(TestSessions.SECRET, StringComparison.Ordinal)) - 1]);
		Assert.True(await session.IsEnabledAsync(Ct));
		Assert.Equal(1, transport.Writes.Count(static write => write.Contains(TestSessions.PASSWORD, StringComparison.Ordinal)));
	}

	#endregion

	#region Cancellation and the transport

	/// <summary>
	/// Verifies that a cancelled login ends with the cancellation of the caller, never with a failed login, writes nothing, and leaves the transport closed.
	/// </summary>
	[Fact]
	public async Task DialogLogin_Cancelled_EndsWithTheCancellationAndClosesTheTransport()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time);
		using CancellationTokenSource cancellation = new();
		await cancellation.CancelAsync();

		// Act
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => DeviceSession.CreateAsync(transport, Options(time, Lab()), cancellation.Token));

		// Assert
		Assert.True(transport.Disposed);
		Assert.Empty(transport.Writes);
	}

	/// <summary>
	/// Verifies that the dialog login runs when the session protocol logs in with a dialog and the hook for the transport's own authentication runs when the transport authenticates, never both.
	/// </summary>
	/// <param name="dialog">Whether the session protocol logs in with a dialog in the session (the Telnet-like test protocol); otherwise the SSH-like one.</param>
	/// <param name="expected">The hook that must have run.</param>
	[Theory]
	[InlineData(true, "dialog")]
	[InlineData(false, "login")]
	public async Task OpenAsync_RunsTheLoginHookOfTheSessionProtocol(bool dialog, string expected)
	{
		// Arrange
		ManualTimeProvider time = new();
		List<string> hooks = [];
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateBuilder()
			.Add("lab", () => new HookRecordingDriver(Lab(), hooks))
			.Build();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, prompt: "router#");
		transport.Emit("router#");

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, TestSessions.Options("lab", time, driverRegistry: registry, protocol: dialog ? TransportDescriptor.ForTelnetLike() : TransportDescriptor.ForSshLike()), Ct);

		// Assert
		Assert.Equal([expected], hooks);
	}

	#endregion

	/// <summary>A driver that notes which login hook the session calls.</summary>
	/// <param name="descriptor">The description of the platform.</param>
	/// <param name="hooks">Where the hooks note themselves.</param>
	private sealed class HookRecordingDriver(PlatformDescriptor descriptor, List<string> hooks) : DeviceDriver(descriptor)
	{
		protected internal override ValueTask LoginAsync(DriverContext context, CancellationToken cancellationToken)
		{
			hooks.Add("login");
			return ValueTask.CompletedTask;
		}

		protected internal override ValueTask DialogLoginAsync(DriverContext context, CancellationToken cancellationToken)
		{
			hooks.Add("dialog");
			return base.DialogLoginAsync(context, cancellationToken);
		}
	}
}
