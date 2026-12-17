// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

public sealed partial class DialogLoginStateMachineTests
{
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
}
