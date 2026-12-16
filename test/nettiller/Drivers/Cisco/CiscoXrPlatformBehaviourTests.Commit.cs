// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

public sealed partial class CiscoXrPlatformBehaviourTests
{
	/// <summary>
	/// Verifies that an empty reply to the commit line is a success, because a device without the line with the time prints nothing for a commit that worked.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithAnEmptyReply_Succeeds()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("commit\n", "commit\r\n" + PROMPT + "(config)#");

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.EndsWith("(config)#", output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the line with the time, on its own, is the reply of a commit that worked, whatever the zone the device names.
	/// </summary>
	/// <param name="timeLine">The line the device prints before its output.</param>
	[Theory]
	[InlineData("Mon Jan  1 00:00:00.000 UTC")]
	[InlineData("Fri Jan 14 11:07:12.221 UTC")]
	[InlineData("Tue Mar  4 11:38:15.617 CEST")]
	[InlineData("Sat Dec 31 23:59:59 +0100")]
	public async Task CommitAsync_WithTheTimeLineAlone_Succeeds(string timeLine)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("commit\n", "commit\r\n" + timeLine + "\r\n" + PROMPT + "(config)#");

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.Contains(timeLine, output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a reply that holds the line with the time and any other line is not a success, because the other line may be the device saying that the commit did not go through.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithAnotherLineBesideTheTimeLine_IsNotASuccess()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("commit\n", "commit\r\n" + TIME_LINE + "\r\n% The configuration was not applied completely\r\n" + PROMPT + "(config)#");

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Null(failure.MatchedError);
		Assert.DoesNotContain("not applied", failure.Message, StringComparison.Ordinal);
		Assert.Contains("not applied", failure.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a reply that is neither empty nor the line with the time is not a success, so an unexpected message never reads as a commit that worked.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithAnUnexpectedReply_IsNotASuccess()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("commit\n", "commit\r\nSomething the platform never printed before\r\n" + PROMPT + "(config)#");

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Null(failure.MatchedError);
		Assert.DoesNotContain("Something", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a failure text wins over the line with the time that precedes it: the commit is rejected, it is not retriable, and the exception names a marker.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithTheTimeLineAndAFailureText_FailsWithTheFailure()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("commit\n", "commit\r\n" + TIME_LINE + "\r\n% Failed to commit one or more configuration items\r\n" + PROMPT + "(config)#");

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Equal(NetTillerFailureKind.ConfigRejected, failure.FailureKind);
		Assert.False(failure.IsRetriable);
		Assert.Equal("Failed to", failure.MatchedError);
	}

	/// <summary>
	/// Verifies that a question the commit did not ask for is not answered: the replace question that a plain commit meets is left alone, and the read ends as an unknown outcome.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithAPlainCommitThatMeetsTheReplaceQuestion_DoesNotAnswerIt()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("commit\n", "commit\r\nThis commit will replace or remove the entire running configuration. This\r\noperation can be service affecting.\r\nProceed? [no]:");

		// Act
		Task<string> commit = session.CommitAsync(null, Ct);

		// Assert
		await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => commit);
		Assert.DoesNotContain("yes\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that the replace question is answered when it has ended and not before: the answer is typed after the last piece, here a second behind the sentence that opens the question.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithReplace_AnswersYesOnlyWhenTheQuestionHasEnded()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenAsync();
		await using DeviceSession scope = session;
		TimeSpan commitAt = TimeSpan.Zero;
		TimeSpan answerAt = TimeSpan.Zero;
		_ = transport.OnRegex(
			"^commit replace\n$",
			_ =>
			{
				commitAt = _time.Elapsed;
				return
				[
					new ScriptChunk("commit replace\r\nThis commit will replace or remove the entire running configuration. This\r\noperation can be service affecting.\r\n"),
					new ScriptChunk("Proceed? [no]:", TimeSpan.FromSeconds(1)),
				];
			});
		_ = transport.OnRegex(
			"^yes\n$",
			_ =>
			{
				answerAt = _time.Elapsed;
				return [new ScriptChunk("yes\r\n" + TIME_LINE + "\r\n" + PROMPT + "(config)#")];
			});
		CiscoXrDriver driver = Assert.IsType<CiscoXrDriver>(AllDrivers.Registry.Resolve("cisco_xr"));

		// Act
		_ = await driver.CommitAsync(session, new CiscoXrCommitOptions { Replace = true }, Ct);

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(1), answerAt - commitAt);
	}

	/// <summary>
	/// Verifies that the confirmation for a large configuration is answered when it has ended and not before.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheLargeConfigurationQuestionArrivesInPieces_AnswersYWhenItHasEnded()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenAsync();
		await using DeviceSession scope = session;
		TimeSpan commitAt = TimeSpan.Zero;
		TimeSpan answerAt = TimeSpan.Zero;
		_ = transport.OnRegex(
			"^commit\n$",
			_ =>
			{
				commitAt = _time.Elapsed;
				return
				[
					new ScriptChunk("commit\r\nThis could be a few minutes if your config is large.  Confirm? "),
					new ScriptChunk("[y/n][confirm]", TimeSpan.FromSeconds(1)),
				];
			});
		_ = transport.OnRegex(
			"^y\n$",
			_ =>
			{
				answerAt = _time.Elapsed;
				return [new ScriptChunk("y\r\n" + TIME_LINE + "\r\n" + PROMPT + "(config)#")];
			});

		// Act
		_ = await session.CommitAsync(null, Ct);

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(1), answerAt - commitAt);
	}

	/// <summary>
	/// Verifies that the confirmation for a large configuration is answered only when it is the last thing the device printed: the same words followed by more text are not a question that waits for an
	/// answer, so no answer is typed.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheLargeConfigurationQuestionIsFollowedByMoreText_DoesNotAnswerIt()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenAsync();
		await using DeviceSession scope = session;
		_ = transport.OnRegex(
			"^commit\n$",
			_ =>
			[
				new ScriptChunk("commit\r\nThis could be a few minutes if your config is large.  Confirm? [y/n][confirm]\r\n"),
				new ScriptChunk(TIME_LINE + "\r\n" + PROMPT + "(config)#", TimeSpan.FromSeconds(1)),
			]);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.IsType<DeviceConfigException>(failure);
		Assert.DoesNotContain("y\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that the question that leaving the configuration mode asks is answered when it has ended and not before.
	/// </summary>
	[Fact]
	public async Task ExitConfigModeAsync_WhenTheQuestionArrivesInPieces_AnswersNoWhenItHasEnded()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, XrScript device) = await OpenAsync();
		await using DeviceSession scope = session;
		_ = await session.SendConfigAsync([LINE_OK], null, Ct);
		TimeSpan endAt = TimeSpan.Zero;
		TimeSpan answerAt = TimeSpan.Zero;
		Func<string, IReadOnlyList<ScriptChunk>?> script = transport.Responder!;
		transport.Responder = data =>
		{
			IReadOnlyList<ScriptChunk> chunks = script(data)!;
			if (data == "no\n")
			{
				answerAt = _time.Elapsed;
			}

			if (data != "end\n")
			{
				return chunks;
			}

			// The device asks its question in two pieces, the second one a second behind the first.
			endAt = _time.Elapsed;
			string text = chunks[0].Text;
			int cut = text.LastIndexOf("[cancel]:", StringComparison.Ordinal);
			return [new ScriptChunk(text[..cut]), new ScriptChunk(text[cut..], TimeSpan.FromSeconds(1))];
		};

		// Act
		_ = await session.ExitConfigModeAsync(Ct);

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(1), answerAt - endAt);
		Assert.Empty(device.Candidate);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that the question that leaving the configuration mode asks is not answered when more text follows it: the same words with a line after them are not a question that waits for an answer, so no answer is
	/// typed, and the read ends in a timeout.
	/// </summary>
	[Fact]
	public async Task ExitConfigModeAsync_WhenTheQuestionIsFollowedByMoreText_DoesNotAnswerIt()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, XrScript device) = await OpenAsync();
		await using DeviceSession scope = session;
		_ = await session.SendConfigAsync([LINE_OK], null, Ct);
		transport.On("end\n", "end\r\nUncommitted changes found, commit them before exiting(yes/no/cancel)? [cancel]:\r\nmore text follows\r\n");

		// Act
		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.ExitConfigModeAsync(Ct));

		// Assert
		Assert.DoesNotContain("no\n", transport.Writes);
		Assert.Equal([LINE_OK], device.Candidate);
	}
}
