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

	#region Every registered _telnet family reaches a working prompt

	/// <summary>Verifies that <c>cisco_nxos_telnet</c> completes the Telnet login and the NX-OS session preparation that follows it.</summary>
	[Fact]
	public async Task DialogLoginAsync_CiscoNxosTelnet_CompletesLoginAndReachesThePrompt()
	{
		// Arrange
		ManualTimeProvider time = new();
		NxosScript device = new("switch", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(time);
		RequireDialogLogin(transport, "netops", TestSessions.PASSWORD);
		DeviceConnectionOptions options = TestSessions.Options("cisco_nxos", time, protocol: TransportDescriptor.ForTelnetLike());

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, options, Ct);

		// Assert
		Assert.Equal("CiscoNxosDriver", session.Driver.GetType().Name);
		Assert.True(session.IsAlive);
		Assert.Equal("switch", session.BasePrompt);
	}

	/// <summary>Verifies that <c>cisco_xr_telnet</c> completes the Telnet login and the IOS-XR session preparation that follows it.</summary>
	[Fact]
	public async Task DialogLoginAsync_CiscoXrTelnet_CompletesLoginAndReachesThePrompt()
	{
		// Arrange
		ManualTimeProvider time = new();
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(time);
		RequireDialogLogin(transport, "netops", TestSessions.PASSWORD);
		DeviceConnectionOptions options = TestSessions.Options("cisco_xr", time, protocol: TransportDescriptor.ForTelnetLike());

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, options, Ct);

		// Assert
		Assert.Equal("CiscoXrDriver", session.Driver.GetType().Name);
		Assert.True(session.IsAlive);
		Assert.Equal("RP/0/RP0/CPU0:router", session.BasePrompt);
	}

	/// <summary>Verifies that <c>arista_eos_telnet</c> completes the Telnet login and the Arista session preparation that follows it.</summary>
	[Fact]
	public async Task DialogLoginAsync_AristaEosTelnet_CompletesLoginAndReachesThePrompt()
	{
		// Arrange
		ManualTimeProvider time = new();
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(time);
		RequireDialogLogin(transport, "netops", TestSessions.PASSWORD);
		DeviceConnectionOptions options = TestSessions.Options("arista_eos", time, protocol: TransportDescriptor.ForTelnetLike());

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, options, Ct);

		// Assert
		Assert.Equal("AristaDriver", session.Driver.GetType().Name);
		Assert.Equal("GoldBull.NetTiller.Drivers.Arista", session.Driver.GetType().Assembly.GetName().Name);
		Assert.True(session.IsAlive);
		Assert.Equal("arista1", session.BasePrompt);
	}

	/// <summary>Verifies that <c>juniper_junos_telnet</c> completes the Telnet login and the Junos session preparation that follows it.</summary>
	[Fact]
	public async Task DialogLoginAsync_JuniperJunosTelnet_CompletesLoginAndReachesThePrompt()
	{
		// Arrange
		ManualTimeProvider time = new();
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(time);
		RequireDialogLogin(transport, "netops", TestSessions.PASSWORD);
		DeviceConnectionOptions options = TestSessions.Options("juniper_junos", time, protocol: TransportDescriptor.ForTelnetLike());

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, options, Ct);

		// Assert
		Assert.Equal("JuniperJunosDriver", session.Driver.GetType().Name);
		Assert.True(session.IsAlive);
		Assert.Equal("netops@junos1", session.BasePrompt);
	}

	/// <summary>
	/// Verifies that a PAN-OS firewall that is still starting answers the password of a Telnet login with its own text: that is a retriable connection failure and no failed login.
	/// </summary>
	[Fact]
	public async Task DialogLoginAsync_PaloAltoPanosStillStarting_ThrowsARetriableConnectionFailure()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, prompt: "admin@PA-VM> ");
		transport.Emit("Username: ");
		transport.Responder = write =>
		{
			if (!write.Contains(TestSessions.PASSWORD, StringComparison.Ordinal))
			{
				return [new ScriptChunk("Password: ")];
			}

			transport.Close();
			return [new ScriptChunk("\r\nCannot connect to management server\r\n")];
		};

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("paloalto_panos", transport, time, TransportDescriptor.ForTelnetLike());

		// Assert
		DeviceConnectionException exception = await Assert.ThrowsAsync<DeviceConnectionException>(() => open);
		Assert.True(exception.IsRetriable);
		Assert.Contains("still starting", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that <c>paloalto_panos_telnet</c> ends the Telnet login at the first prompt, and that the three setup commands that follow are each answered with an echo and a prompt.
	/// </summary>
	[Fact]
	public async Task DialogLoginAsync_PaloAltoPanosTelnet_CompletesLoginAndReachesThePrompt()
	{
		// Arrange
		const string PROMPT = "admin@PA-VM> ";
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, prompt: PROMPT);
		bool loggedIn = false;
		transport.Emit("Username: ");
		transport.Responder = write =>
		{
			if (loggedIn)
			{
				string line = write.TrimEnd('\r', '\n');
				if (line.Length == 0)
				{
					return [new ScriptChunk("\r\n" + PROMPT)];
				}

				if (line is "set cli scripting-mode on" or "set cli pager off" or "set cli terminal width 500")
				{
					return [new ScriptChunk(line + "\r\n" + PROMPT)];
				}

				return [new ScriptChunk(line + "\r\n" + PROMPT)];
			}

			if (write.Contains(TestSessions.PASSWORD, StringComparison.Ordinal))
			{
				loggedIn = true;
				return [new ScriptChunk("\r\n" + PROMPT)];
			}

			if (write.TrimEnd('\r', '\n').Equals("netops", StringComparison.Ordinal))
			{
				return [new ScriptChunk("Password: ")];
			}

			return [];
		};
		DeviceConnectionOptions options = TestSessions.Options("paloalto_panos", time, protocol: TransportDescriptor.ForTelnetLike());

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, options, Ct);

		// Assert
		Assert.Equal("PaloAltoPanosDriver", session.Driver.GetType().Name);
		Assert.True(session.IsAlive);
		Assert.Equal("admin@PA-VM", session.BasePrompt);
	}

	/// <summary>Verifies that <c>generic_termserver_telnet</c> (the alternate spelling of the terminal-server driver's Telnet key) also writes nothing during login.</summary>
	[Fact]
	public async Task DialogLoginAsync_GenericTermserverTelnet_AlsoUsesTerminalServerDriverAndWritesNothing()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time);
		DeviceConnectionOptions options = TestSessions.Options(GENERIC_TERMSERVER, time, protocol: _telnet);

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, options, Ct);

		// Assert
		Assert.IsType<TerminalServerDriver>(session.Driver);
		Assert.True(session.IsAlive);
		Assert.Equal(string.Empty, session.BasePrompt);
		string write = Assert.Single(transport.Writes);
		Assert.Equal("\n", write);
	}

	#endregion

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

	#region A device that answers the user name slowly (the Enter must not land in the password prompt)

	/// <summary>
	/// Verifies the race this region exists for: the device echoes the user name at once and prints the <c>Password:</c> prompt only after a gap
	/// (a real <c>login</c> program asks PAM first). The echo alone matches nothing, but it is not a quiet channel either, so the login must keep
	/// waiting and answer the prompt with the real password. Before the fix the loop sent an Enter right after the echo, which a real device takes as an
	/// empty password (the scripted device does the same). The gaps cover a gap shorter than the quiet period, a gap longer than it, and a gap near
	/// the read timeout.
	/// </summary>
	/// <param name="gapMilliseconds">The fake time between the user name echo and the password prompt.</param>
	[Theory]
	[InlineData(300)]
	[InlineData(1500)]
	[InlineData(4000)]
	public async Task DialogLoginAsync_PasswordPromptTrailsTheUserNameEchoByAGap_SendsThePasswordOnceAndNoEnterBeforeIt(int gapMilliseconds)
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = NewSlowLoginDevice(
			time,
			[
				new ScriptChunk("netops\r\n"),
				new ScriptChunk("Password: ", TimeSpan.FromMilliseconds(gapMilliseconds)),
			]);
		DeviceConnectionOptions options = TestSessions.Options(CISCO_IOS, time, protocol: _telnet);

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, options, Ct);

		// Assert
		Assert.True(session.IsAlive);
		AssertOnlyTheUserNameWasWrittenBeforeTheSinglePassword(transport);
	}

	/// <summary>
	/// Verifies that a user name echo that arrives in pieces, with a pause between the pieces longer than the quiet period, is still recognized as
	/// the echo (each piece is a prefix of the user name, then the whole name) so the login keeps waiting for the password prompt instead of nudging.
	/// </summary>
	[Fact]
	public async Task DialogLoginAsync_UserNameEchoArrivesInPiecesWithPausesBeforeThePasswordPrompt_SendsThePasswordOnceAndNoEnterBeforeIt()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = NewSlowLoginDevice(
			time,
			[
				new ScriptChunk("net"),
				new ScriptChunk("ops\r\n", TimeSpan.FromMilliseconds(800)),
				new ScriptChunk("Password: ", TimeSpan.FromMilliseconds(1600)),
			]);
		DeviceConnectionOptions options = TestSessions.Options(CISCO_IOS, time, protocol: _telnet);

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, options, Ct);

		// Assert
		Assert.True(session.IsAlive);
		AssertOnlyTheUserNameWasWrittenBeforeTheSinglePassword(transport);
	}

	/// <summary>
	/// Verifies that a password prompt split in the middle of its keyword (<c>Pass</c> and <c>word: </c> a moment apart) is assembled before the
	/// loop decides that nothing matched; the first piece alone is neither the password prompt nor the user name echo, so only reading on until the
	/// channel is quiet keeps the loop from sending an Enter into the half-printed prompt.
	/// </summary>
	[Fact]
	public async Task DialogLoginAsync_PasswordPromptSplitMidKeywordAfterTheUserName_SendsThePasswordOnceAndNoEnterBeforeIt()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = NewSlowLoginDevice(
			time,
			[
				new ScriptChunk("netops\r\nPass"),
				new ScriptChunk("word: ", TimeSpan.FromMilliseconds(200)),
			]);
		DeviceConnectionOptions options = TestSessions.Options(CISCO_IOS, time, protocol: _telnet);

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, options, Ct);

		// Assert
		Assert.True(session.IsAlive);
		AssertOnlyTheUserNameWasWrittenBeforeTheSinglePassword(transport);
	}

	/// <summary>
	/// Verifies the same for the very first prompt: a user name prompt split in the middle of its keyword (<c>Usern</c> and <c>ame: </c>) is
	/// assembled and answered once, with no Enter sent in between (the Enter would be taken as an empty user name).
	/// </summary>
	[Fact]
	public async Task DialogLoginAsync_UserNamePromptSplitMidKeyword_IsAssembledAndAnsweredWithoutAnEnterInBetween()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = NewSlowLoginDevice(time, [new ScriptChunk("netops\r\nPassword: ")], greeting: null);
		transport.Emit("Usern").EmitAfter(TimeSpan.FromMilliseconds(200), "ame: ");
		DeviceConnectionOptions options = TestSessions.Options(CISCO_IOS, time, protocol: _telnet);

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, options, Ct);

		// Assert
		Assert.True(session.IsAlive);
		AssertOnlyTheUserNameWasWrittenBeforeTheSinglePassword(transport);
	}

	/// <summary>
	/// Verifies the same after the password: the device echoes the line break and prints its banner and prompt a moment later (shorter than the
	/// quiet period). The loop must wait for them and not nudge the device in between.
	/// </summary>
	[Fact]
	public async Task DialogLoginAsync_PromptTrailsThePasswordByLessThanTheQuietPeriod_DoesNotNudgeBeforeThePrompt()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, prompt: "lab-1#");
		transport.Emit("login: ");
		TimeSpan? promptDue = null;
		List<string> writesBeforeThePrompt = [];
		transport.Responder = write =>
		{
			if (promptDue is not null && time.Elapsed >= promptDue)
			{
				return null;
			}

			string line = write.TrimEnd('\r', '\n');
			if (promptDue is not null)
			{
				writesBeforeThePrompt.Add(write);
				return [];
			}

			if (line == "netops")
			{
				return [new ScriptChunk("netops\r\nPassword: ")];
			}

			if (line == TestSessions.PASSWORD)
			{
				promptDue = time.Elapsed + TimeSpan.FromMilliseconds(300);
				return [new ScriptChunk("\r\n"), new ScriptChunk("Last login: Fri Oct  9 10:00:00 2026\r\nlab-1#", TimeSpan.FromMilliseconds(300))];
			}

			return [];
		};
		DeviceConnectionOptions options = TestSessions.Options(CISCO_IOS, time, protocol: _telnet);

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, options, Ct);

		// Assert
		Assert.True(session.IsAlive);
		Assert.Empty(writesBeforeThePrompt);
	}

	/// <summary>
	/// Verifies that a banner line that merely mentions <c>login</c> (<c>Last login: ...</c>) and arrives before the prompt, with the prompt trailing it
	/// by more than the quiet period, is not mistaken for the device asking for the credentials again: only the last line of the text can be the question.
	/// </summary>
	[Fact]
	public async Task DialogLoginAsync_LastLoginBannerTrailsThePasswordAndThePromptComesLater_IsNotMistakenForARepeatedLoginPrompt()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, prompt: "lab-1#");
		transport.Emit("login: ");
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
				return [new ScriptChunk("netops\r\nPassword: ")];
			}

			if (line == TestSessions.PASSWORD)
			{
				loggedIn = true;
				return [new ScriptChunk("\r\nLast login: Fri Oct  9 10:00:00 2026 from 192.0.2.1\r\n"), new ScriptChunk("lab-1#", TimeSpan.FromMilliseconds(1200))];
			}

			return [];
		};
		DeviceConnectionOptions options = TestSessions.Options(CISCO_IOS, time, protocol: _telnet);

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, options, Ct);

		// Assert
		Assert.True(session.IsAlive);
		Assert.Equal(1, transport.Writes.Count(w => w.Contains(TestSessions.PASSWORD, StringComparison.Ordinal)));
	}

	/// <summary>
	/// Verifies that the password is never sent a second time because of a notice that merely mentions it: after the password was sent, a line such as
	/// <c>Your password will expire in 3 days</c> above the banner is not the question (only the last line can be), and it must not be answered with the password again either.
	/// </summary>
	[Fact]
	public async Task DialogLoginAsync_NoticeMentioningThePasswordTrailsThePassword_NeverSendsThePasswordASecondTime()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, prompt: "lab-1#");
		transport.Emit("login: ");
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
				return [new ScriptChunk("netops\r\nPassword: ")];
			}

			if (line == TestSessions.PASSWORD)
			{
				loggedIn = true;
				return [new ScriptChunk("\r\nYour password will expire in 3 days.\r\nWelcome to lab-1\r\n"), new ScriptChunk("lab-1#", TimeSpan.FromMilliseconds(1200))];
			}

			return [];
		};
		DeviceConnectionOptions options = TestSessions.Options(CISCO_IOS, time, protocol: _telnet);

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, options, Ct);

		// Assert
		Assert.True(session.IsAlive);
		Assert.Equal(1, transport.Writes.Count(w => w.Contains(TestSessions.PASSWORD, StringComparison.Ordinal)));
	}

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
