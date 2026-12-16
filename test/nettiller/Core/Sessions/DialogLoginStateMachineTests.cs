// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// More login dialog state-machine tests against <see cref="ScriptedDeviceTransport"/> and <see cref="ManualTimeProvider"/> (no socket),
/// complementing <see cref="DialogLoginSafetyTests"/> (read that class first: it covers the hard safety rules — the password sent at most
/// once, EOF with nothing sent, "no password configured", the connection timeout, the optional user name, session-log masking, the Huawei
/// password-change decline, and the terminal-server no-op). This class covers what that one does not: every registered <c>_telnet</c>
/// driver family reaching a working prompt, the alternate prompt terminator, a login banner the loop must tolerate, the exchange arriving
/// in several delayed chunks, case-insensitive prompt matching, cancellation distinguished from the internal connection timeout, a
/// device that goes quiet for a while before answering, and a device that answers the user name slowly or in pieces (the Enter nudge must
/// never land in a password prompt that is still on its way: see the region "A device that answers the user name slowly").
/// </summary>
/// <remarks>
/// <para>
/// <b>Rewiring a platform simulator for Telnet.</b> The family smoke tests reuse the same transcript simulators the SSH driver tests use
/// (<c>NxosScript</c>, <c>XrScript</c>, <c>EosScript</c>, <c>JunosScript</c>) through <see cref="RequireDialogLogin"/>: each simulator's
/// <c>Attach</c> method eagerly emits its login banner and prompt the instant it is called (an SSH shell is already authenticated when it
/// opens), so this helper captures that banner, replaces it with a Telnet-style <c>Username:</c>/<c>Password:</c> exchange, and replays the
/// captured banner verbatim only once the password is accepted — after which every further write is handed to the simulator's own
/// responder unchanged, so the rest of session preparation runs exactly as the matching SSH driver test verifies it does.
/// </para>
/// <para>
/// <b>A device type that needs Telnet is refused before a connection is attempted</b> by <see cref="Transport.DeviceConnectionBuilder"/>,
/// <see cref="NetTillerClient"/> and <see cref="Transport.DeviceSessionFactory"/> (see <c>NetTillerTelnetRejectionTests</c> and
/// <c>DeviceConnectionBuilderTelnetTests</c>); like <see cref="DialogLoginSafetyTests"/>, this class tests the login exchange itself by
/// calling <see cref="DeviceSession.CreateAsync"/> directly with a <c>_telnet</c> device type.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class DialogLoginStateMachineTests
{
	private const string CISCO_IOS = "cisco_ios";

	private const string HUAWEI = "huawei";

	private const string GENERIC_TERMSERVER = "generic_termserver";

	private static readonly TransportDescriptor _telnet = TransportDescriptor.ForTelnetLike();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	#region Alternate prompt terminator

	/// <summary>Verifies that a device prompt ending in the alternate terminator (<c>&gt;</c>, not <c>#</c>) also ends login successfully.</summary>
	[Fact]
	public async Task DialogLoginAsync_DevicePromptEndsInTheAlternateTerminator_CompletesLoginSuccessfully()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, prompt: "lab-1>");
		transport.Emit("Username: ");
		bool loggedIn = false;
		transport.Responder = write =>
		{
			if (write.Contains(TestSessions.PASSWORD, StringComparison.Ordinal))
			{
				loggedIn = true;
				return [new ScriptChunk("\r\nlab-1>")];
			}

			if (!loggedIn && write.TrimEnd('\r', '\n').Equals("netops", StringComparison.Ordinal))
			{
				return [new ScriptChunk("Password: ")];
			}

			return loggedIn ? null : [];
		};
		DeviceConnectionOptions options = TestSessions.Options(CISCO_IOS, time, protocol: _telnet);

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, options, Ct);

		// Assert
		Assert.True(session.IsAlive);
		Assert.Equal("lab-1", session.BasePrompt);
	}

	#endregion

	#region Login banner tolerance and chunked delivery

	/// <summary>Verifies that a login banner (an authorized-access notice) arriving before the user name prompt is skipped past, not mistaken for the prompt.</summary>
	[Fact]
	public async Task DialogLoginAsync_LoginBannerBeforeUsernamePrompt_IsSkippedPastSuccessfully()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, prompt: "lab-1#");
		transport.Emit("*** Authorized access only ***\r\nAll activity is monitored and reported.\r\n\r\nUsername: ");
		bool loggedIn = false;
		transport.Responder = write =>
		{
			if (write.Contains(TestSessions.PASSWORD, StringComparison.Ordinal))
			{
				loggedIn = true;
				return [new ScriptChunk("\r\nlab-1#")];
			}

			if (!loggedIn && write.TrimEnd('\r', '\n').Equals("netops", StringComparison.Ordinal))
			{
				return [new ScriptChunk("Password: ")];
			}

			return loggedIn ? null : [];
		};
		DeviceConnectionOptions options = TestSessions.Options(CISCO_IOS, time, protocol: _telnet);

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, options, Ct);

		// Assert
		Assert.True(session.IsAlive);
		Assert.DoesNotContain(transport.Writes, w => w.TrimEnd('\r', '\n').Equals("*** Authorized access only ***", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a login banner split across several small delayed <see cref="ScriptedDeviceTransport.EmitAfter"/> chunks (not
	/// everything in one <see cref="ScriptedDeviceTransport.Emit"/>) still assembles and matches correctly: proves the loop's read/wait
	/// cadence across genuinely separate arrivals, not just single-shot text. The chunk boundaries here keep each recognized keyword whole;
	/// a keyword split across chunks is covered by <see cref="DialogLoginAsync_UserNamePromptSplitMidKeyword_IsAssembledAndAnsweredWithoutAnEnterInBetween"/>
	/// and <see cref="DialogLoginAsync_PasswordPromptSplitMidKeywordAfterTheUserName_SendsThePasswordOnceAndNoEnterBeforeIt"/>, because
	/// The login accumulates text across chunks until the channel is quiet.
	/// </summary>
	[Fact]
	public async Task DialogLoginAsync_LoginBannerSplitAcrossSeveralDelayedChunks_StillAssemblesAndCompletesLogin()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, prompt: "lab-1#");
		transport.EmitAfter(TimeSpan.FromMilliseconds(5), "\r\n");
		transport.EmitAfter(TimeSpan.FromMilliseconds(15), "Welcome to the lab.\r\n");
		transport.EmitAfter(TimeSpan.FromMilliseconds(25), "Username: ");
		bool loggedIn = false;
		transport.Responder = write =>
		{
			if (write.Contains(TestSessions.PASSWORD, StringComparison.Ordinal))
			{
				loggedIn = true;
				return [new ScriptChunk("\r\nlab-1#")];
			}

			if (!loggedIn && write.TrimEnd('\r', '\n').Equals("netops", StringComparison.Ordinal))
			{
				return [new ScriptChunk("Password: ")];
			}

			return loggedIn ? null : [];
		};
		DeviceConnectionOptions options = TestSessions.Options(CISCO_IOS, time, protocol: _telnet);

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, options, Ct);

		// Assert
		Assert.True(session.IsAlive);
		Assert.Equal("lab-1", session.BasePrompt);
		Assert.Equal(1, transport.Writes.Count(w => w.Contains(TestSessions.PASSWORD, StringComparison.Ordinal)));
	}

	/// <summary>
	/// Verifies the contrast with the base loop: the Huawei override reads with <c>ReadUntilPatternAsync</c>, which accumulates across
	/// reads (and never nudges between them), so even a prompt split in the middle of a keyword (<c>User</c> / <c>name: </c>, and later
	/// <c>Pr</c> / <c>ompt: &lt;lab-1&gt;</c>) still assembles correctly.
	/// </summary>
	[Fact]
	public async Task HuaweiDriver_DialogLoginAsync_PromptSplitMidKeywordAcrossChunks_StillCompletesLogin()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, prompt: "<lab-1>");
		transport.EmitAfter(TimeSpan.FromMilliseconds(5), "User");
		transport.EmitAfter(TimeSpan.FromMilliseconds(15), "name: ");
		bool loggedIn = false;
		transport.Responder = write =>
		{
			if (write.Contains(TestSessions.PASSWORD, StringComparison.Ordinal))
			{
				loggedIn = true;
				return [new ScriptChunk("Pr", TimeSpan.FromMilliseconds(5)), new ScriptChunk("ompt: <lab-1>", TimeSpan.FromMilliseconds(15))];
			}

			if (!loggedIn && write.TrimEnd('\r', '\n').Equals("netops", StringComparison.Ordinal))
			{
				return [new ScriptChunk("Pass", TimeSpan.FromMilliseconds(5)), new ScriptChunk("word:", TimeSpan.FromMilliseconds(15))];
			}

			return loggedIn ? null : [];
		};
		DeviceConnectionOptions options = TestSessions.Options(HUAWEI, time, protocol: _telnet);

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, options, Ct);

		// Assert
		Assert.True(session.IsAlive);
		Assert.Equal(1, transport.Writes.Count(w => w.Contains(TestSessions.PASSWORD, StringComparison.Ordinal)));
	}

	#endregion

	#region Case-insensitive pattern matching

	/// <summary>Verifies that an uppercase, non-standard user name prompt (<c>LOGIN:</c> instead of <c>Username:</c>) still matches, and an uppercase password prompt still matches too.</summary>
	[Fact]
	public async Task DialogLoginAsync_UppercaseLoginAndPasswordPrompts_StillMatchCaseInsensitively()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, prompt: "lab-1#");
		transport.Emit("LOGIN: ");
		bool loggedIn = false;
		transport.Responder = write =>
		{
			if (write.Contains(TestSessions.PASSWORD, StringComparison.Ordinal))
			{
				loggedIn = true;
				return [new ScriptChunk("\r\nlab-1#")];
			}

			if (!loggedIn && write.TrimEnd('\r', '\n').Equals("netops", StringComparison.Ordinal))
			{
				return [new ScriptChunk("PASSWORD: ")];
			}

			return loggedIn ? null : [];
		};
		DeviceConnectionOptions options = TestSessions.Options(CISCO_IOS, time, protocol: _telnet);

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, options, Ct);

		// Assert
		Assert.True(session.IsAlive);
	}

	/// <summary>Verifies that the "no password configured" message is detected regardless of its letter case.</summary>
	[Fact]
	public async Task DialogLoginAsync_UppercaseNoCredentialsConfiguredMessage_StillDetected()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time);
		transport.Emit("PASSWORD REQUIRED, BUT NONE SET\r\n");
		DeviceConnectionOptions options = TestSessions.Options(CISCO_IOS, time, protocol: _telnet);

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(
			() => DeviceSession.CreateAsync(transport, options, Ct));

		// Assert
		Assert.Contains("no password is configured", failure.Message, StringComparison.Ordinal);
	}

	#endregion

	#region Cancellation is distinguished from the internal connection timeout

	/// <summary>
	/// Verifies that cancelling the caller's own <see cref="CancellationToken"/> in the middle of login surfaces as
	/// <see cref="OperationCanceledException"/> (the caller asked to stop), not <see cref="DeviceAuthenticationException"/> (the internal
	/// connection-timeout source expiring): see the <c>when (!cancellationToken.IsCancellationRequested)</c> guard in
	/// <c>DeviceDriver.DialogLoginAsync</c>. The password is never sent.
	/// </summary>
	[Fact]
	public async Task DialogLoginAsync_CallerCancellationDuringLogin_ThrowsOperationCanceledExceptionAndNeverSendsThePassword()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time);
		transport.Emit("Username: ");
		using CancellationTokenSource cancellation = new();
		transport.Responder = write =>
		{
			if (write.TrimEnd('\r', '\n').Equals("netops", StringComparison.Ordinal))
			{
				// The caller cancels the instant the user name is submitted, before a password prompt ever arrives.
				cancellation.Cancel();
			}

			return [];
		};
		DeviceConnectionOptions options = TestSessions.Options(CISCO_IOS, time, protocol: _telnet);

		// Act
		await Assert.ThrowsAnyAsync<OperationCanceledException>(
			() => DeviceSession.CreateAsync(transport, options, cancellation.Token));

		// Assert
		Assert.DoesNotContain(transport.Writes, w => w.Contains(TestSessions.PASSWORD, StringComparison.Ordinal));
	}

	/// <summary>Verifies the same distinction when the caller's token is already cancelled before any login data ever arrives.</summary>
	[Fact]
	public async Task DialogLoginAsync_CallerCancellationBeforeAnyDataArrives_ThrowsOperationCanceledException()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time);
		DeviceConnectionOptions options = TestSessions.Options(CISCO_IOS, time, protocol: _telnet);
		using CancellationTokenSource cancellation = new();
		await cancellation.CancelAsync();

		// Act & Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(
			() => DeviceSession.CreateAsync(transport, options, cancellation.Token));
	}

	#endregion

	#region A device that stays quiet for a while before answering

	#endregion

	#region Password sent at most once, without a configured user name

	/// <summary>
	/// Verifies the "password sent at most once" safety rule on a password-only login (no user name configured), complementing
	/// <see cref="DialogLoginSafetyTests.DialogLoginAsync_PasswordPromptReappearsAfterItWasSent_ThrowsWithoutResending"/>, which always has a
	/// user name configured. The device keeps re-showing the password prompt (in direct answer to the rejected password, and again on every
	/// later nudge) exactly as a real device that never accepts the credential would, so the loop is certain to see it reappear on a fresh
	/// top-of-loop read and raise the safety exception rather than resend the password.
	/// </summary>
	[Fact]
	public async Task DialogLoginAsync_NoUsernameConfigured_PasswordPromptReappearsAfterItWasSent_ThrowsWithoutResending()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time);
		transport.Emit("Password: ");
		transport.Responder = write =>
			write.Contains(TestSessions.PASSWORD, StringComparison.Ordinal) || write == "\n"
				? [new ScriptChunk("Password: ")]
				: [];
		DeviceConnectionOptions options = TestSessions.Options(CISCO_IOS, time, protocol: _telnet, username: null);

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(
			() => DeviceSession.CreateAsync(transport, options, Ct));

		// Assert
		Assert.Contains("asked for the credentials again", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(TestSessions.PASSWORD, failure.Message, StringComparison.Ordinal);
		Assert.Equal(1, transport.Writes.Count(w => w.Contains(TestSessions.PASSWORD, StringComparison.Ordinal)));
	}

	#endregion

	#region EOF variants

	#endregion

	/// <summary>
	/// Creates a scripted Telnet device that models a real login program: it prints a user name prompt, answers the user name with
	/// <paramref name="answerToUserName"/>, and takes whatever line is typed after that as the password attempt (an Enter typed ahead of the password
	/// prompt is an empty password). A wrong attempt is answered with <c>Login incorrect</c> and a new user name prompt.
	/// </summary>
	/// <param name="time">The fake clock.</param>
	/// <param name="answerToUserName">The device output that follows the user name, with its delays.</param>
	/// <param name="greeting">The initial output (the user name prompt), or <see langword="null"/> when the test emits its own.</param>
	/// <returns>The scripted transport.</returns>
	private static ScriptedDeviceTransport NewSlowLoginDevice(ManualTimeProvider time, IReadOnlyList<ScriptChunk> answerToUserName, string? greeting = "login: ")
	{
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, prompt: "lab-1#");
		if (greeting is not null)
		{
			transport.Emit(greeting);
		}

		bool userNameTyped = false;
		bool loggedIn = false;
		transport.Responder = write =>
		{
			if (loggedIn)
			{
				return null;
			}

			string line = write.TrimEnd('\r', '\n');
			if (!userNameTyped)
			{
				userNameTyped = line == "netops";
				return userNameTyped ? answerToUserName : [];
			}

			if (line == TestSessions.PASSWORD)
			{
				loggedIn = true;
				return [new ScriptChunk("\r\nlab-1#")];
			}

			// Like a real login program, which pauses before it refuses (and which keeps the fake clock moving, so a loop that keeps failing ends at the connection timeout).
			userNameTyped = false;
			return [new ScriptChunk("\r\nLogin incorrect\r\nlogin: ", TimeSpan.FromSeconds(2))];
		};
		return transport;
	}

	/// <summary>Asserts that the login wrote the user name, then the password exactly once, and nothing (no Enter) before the password.</summary>
	/// <param name="transport">The scripted device that the login ran against.</param>
	private static void AssertOnlyTheUserNameWasWrittenBeforeTheSinglePassword(ScriptedDeviceTransport transport)
	{
		List<string> writes = [.. transport.Writes];
		int passwordIndex = writes.FindIndex(static w => w.Contains(TestSessions.PASSWORD, StringComparison.Ordinal));
		Assert.True(passwordIndex >= 0, "The password was never written.");
		Assert.Equal(1, writes.Count(static w => w.Contains(TestSessions.PASSWORD, StringComparison.Ordinal)));
		Assert.Equal("netops\r", Assert.Single(writes.Take(passwordIndex)));
	}

	/// <summary>
	/// Rewires an already-attached scripted transport (whose banner and command exchange are supplied by one of the platform
	/// transcript simulators, for example <see cref="NxosScript"/>) to require a Telnet Username/Password exchange first, exactly like a
	/// real Telnet device: the simulator's own eager banner (normally visible the instant an SSH shell opens) is captured and replayed only
	/// once the password is accepted, and every write after that is handed to the simulator unchanged. See the class remarks.
	/// </summary>
	/// <param name="transport">The transport returned by a platform simulator's <c>Attach</c> method.</param>
	/// <param name="username">The user name the login prompt accepts.</param>
	/// <param name="password">The password the login prompt accepts.</param>
	private static void RequireDialogLogin(ScriptedDeviceTransport transport, string username, string password)
	{
		string banner = transport.ReadAvailable();
		Func<string, IReadOnlyList<ScriptChunk>?>? deviceResponder = transport.Responder;
		bool loggedIn = false;
		transport.Emit("Username: ");
		transport.Responder = write =>
		{
			if (loggedIn)
			{
				return deviceResponder?.Invoke(write);
			}

			if (write.Contains(password, StringComparison.Ordinal))
			{
				loggedIn = true;
				return [new ScriptChunk(banner)];
			}

			if (write.TrimEnd('\r', '\n').Equals(username, StringComparison.Ordinal))
			{
				return [new ScriptChunk("Password: ")];
			}

			return [];
		};
	}
}
