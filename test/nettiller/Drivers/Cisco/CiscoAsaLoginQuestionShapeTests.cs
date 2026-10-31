// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of the shape of the questions of the <c>login</c> dialogue of the <c>cisco_asa</c> driver, judged by what the driver writes and how the open ends: a question that has the exact shape is answered, and a text that differs from it by one character is not a
/// question, so the open ends on the read timeout of the dialogue with nothing typed for it.
/// </summary>
/// <remarks>
/// The firewall is the scripted one (<see cref="AsaScript"/>) with the question of the dialogue replaced by the text of the row. The wait of a read of the dialogue is thirty seconds and the quiet window that follows an answered question is two hundred milliseconds, so
/// the open of a refused question ends after the time of the windows that came before it and the thirty seconds. The patterns themselves are tested in <see cref="CiscoAsaQuestionPatternTests"/>.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoAsaLoginQuestionShapeTests
{
	private const string USER_WRITE = "netops\n";

	private const string PASSWORD_WRITE = TestSessions.PASSWORD + "\n";

	private readonly ManualTimeProvider _time = new();

	/// <summary>
	/// Verifies that a question for the user name that ends in a tab, or in no blank at all, is answered like the one with a blank: the user name and the password are typed once, and the session opens.
	/// </summary>
	/// <param name="question">The text that ends the reply to the <c>login</c> command.</param>
	[Theory]
	[InlineData("Username:")]
	[InlineData("Username:\t")]
	[InlineData("Username: \t ")]
	public async Task OpenAsync_WhenTheUserNameQuestionHasTheExactShape_TypesTheUserNameOnce(string question)
	{
		// Arrange
		AsaScript device = new("ciscoasa", loginUser: "netops", loginPassword: TestSessions.PASSWORD);
		ScriptedDeviceTransport transport = Attach(device, question, "Password: ");

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("cisco_asa", _time, secret: null));

		// Assert
		Assert.Equal(1, transport.Writes.Count(static write => write == USER_WRITE));
		Assert.Equal(1, transport.Writes.Count(static write => write == PASSWORD_WRITE));
		Assert.True(device.Privileged);
	}

	/// <summary>
	/// Verifies that a text that is not the exact question for the user name is not answered: text in front of the word on the line, a blank in front of it, or text after the colon leaves the dialogue waiting, the open fails with a read timeout after the quiet
	/// window of the first prompt search and the thirty seconds of the read, and no user name and no password are typed.
	/// </summary>
	/// <param name="question">The text that ends the reply to the <c>login</c> command.</param>
	[Theory]
	[InlineData("Enter Username: ")]
	[InlineData(" Username: ")]
	[InlineData("Username: x")]
	public async Task OpenAsync_WhenTheUserNameQuestionDiffersByOneCharacter_FailsWithAReadTimeoutAndTypesNothing(string question)
	{
		// Arrange
		AsaScript device = new("ciscoasa", loginUser: "netops", loginPassword: TestSessions.PASSWORD);
		ScriptedDeviceTransport transport = Attach(device, question, "Password: ");

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync(transport, TestSessions.Options("cisco_asa", _time, secret: null));

		// Assert
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => open);
		Assert.Equal(NetTillerFailureKind.ReadTimeout, exception.FailureKind);
		Assert.Equal(TimeSpan.FromMilliseconds(30200), _time.Elapsed);
		Assert.DoesNotContain(USER_WRITE, transport.Writes);
		Assert.DoesNotContain(PASSWORD_WRITE, transport.Writes);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that a question for the password that ends in a tab, or in no blank at all, is answered like the one with a blank: the password is typed once and the session opens.
	/// </summary>
	/// <param name="question">The text that ends the reply to the user name.</param>
	[Theory]
	[InlineData("Password:")]
	[InlineData("Password:\t")]
	[InlineData("Password: \t ")]
	public async Task OpenAsync_WhenThePasswordQuestionHasTheExactShape_TypesThePasswordOnce(string question)
	{
		// Arrange
		AsaScript device = new("ciscoasa", loginUser: "netops", loginPassword: TestSessions.PASSWORD);
		ScriptedDeviceTransport transport = Attach(device, "Username: ", question);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("cisco_asa", _time, secret: null));

		// Assert
		Assert.Equal(1, transport.Writes.Count(static write => write == USER_WRITE));
		Assert.Equal(1, transport.Writes.Count(static write => write == PASSWORD_WRITE));
		Assert.True(device.Privileged);
	}

	/// <summary>
	/// Verifies that a text that is not the exact question for the password is not answered: text in front of the word on the line, a blank in front of it, or text after the colon leaves the dialogue waiting, the open fails with a read timeout after the user name
	/// was typed, its quiet window and the thirty seconds of the read, and the password is never typed.
	/// </summary>
	/// <param name="question">The text that ends the reply to the user name.</param>
	[Theory]
	[InlineData("Enter Password: ")]
	[InlineData(" Password: ")]
	[InlineData("Password: x")]
	public async Task OpenAsync_WhenThePasswordQuestionDiffersByOneCharacter_FailsWithAReadTimeoutAndTypesNoPassword(string question)
	{
		// Arrange
		AsaScript device = new("ciscoasa", loginUser: "netops", loginPassword: TestSessions.PASSWORD);
		ScriptedDeviceTransport transport = Attach(device, "Username: ", question);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync(transport, TestSessions.Options("cisco_asa", _time, secret: null));

		// Assert
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => open);
		Assert.Equal(NetTillerFailureKind.ReadTimeout, exception.FailureKind);
		Assert.Equal(TimeSpan.FromMilliseconds(30400), _time.Elapsed);
		Assert.Equal(1, transport.Writes.Count(static write => write == USER_WRITE));
		Assert.DoesNotContain(PASSWORD_WRITE, transport.Writes);
		Assert.True(transport.Disposed);
	}

	// Plays the firewall with the two questions of its login exchange replaced by the given texts.
	private ScriptedDeviceTransport Attach(AsaScript device, string userNameQuestion, string passwordQuestion)
	{
		ScriptedDeviceTransport transport = device.Attach(_time);
		Func<string, IReadOnlyList<ScriptChunk>?> script = transport.Responder!;
		transport.Responder = data =>
		{
			IReadOnlyList<ScriptChunk> chunks = script(data)!;
			return [new ScriptChunk(chunks[0].Text.Replace("Username: ", userNameQuestion, StringComparison.Ordinal).Replace("Password: ", passwordQuestion, StringComparison.Ordinal))];
		};
		return transport;
	}
}
