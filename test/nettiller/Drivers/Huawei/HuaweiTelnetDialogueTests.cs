// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Drivers.Huawei.HuaweiScriptedDialogue;

namespace GoldBull.NetTiller.Drivers.Huawei;

/// <summary>
/// Tests of the edges of the Telnet login of the <c>huawei</c> driver: which password questions it recognises and answers, that it answers no other question, what it does when the
/// user-name question comes back or the device falls silent.
/// </summary>
/// <remarks>
/// The device is a scripted dialogue (<see cref="HuaweiScriptedDialogue"/>): the first text is printed at once and each later text after the write that answers the one before. The tests that read the base prompt of the session,
/// which is internal to the core, are in the test project of the core.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HuaweiTelnetDialogueTests
{
	private const string USER_WRITE = "netops\n";

	private const string PASSWORD_WRITE = TestSessions.PASSWORD + "\n";

	private const string PASSWORD_QUESTION = "Password: ";

	private readonly ManualTimeProvider _time = new();

	/// <summary>
	/// Verifies that these password questions are recognised in any letter case and with trailing blanks: the password is written with the Enter key of the platform.
	/// </summary>
	/// <param name="question">The question the device prints.</param>
	[Theory]
	[InlineData("Password: ")]
	[InlineData("password:")]
	[InlineData("PASSWORD:   ")]
	[InlineData("\r\nThe password: expires in three days\r\nPassword: ")]
	public async Task OpenAsync_WithARecognisedPasswordQuestion_WritesThePassword(string question)
	{
		// Arrange
		ScriptedDeviceTransport transport = Attach(_time, new HuaweiScript(), Say("\r\nUsername: "), Say(question), Say(PROMPT));

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, _time, TransportDescriptor.ForTelnetLike());

		// Assert
		Assert.Equal([USER_WRITE, PASSWORD_WRITE], transport.Writes.Take(2));
	}

	/// <summary>
	/// Verifies that a yes-or-no question asked after the password is not answered and fails the open.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithAQuestionAfterThePassword_AnswersNothingAndFailsTheOpen()
	{
		// Arrange
		ScriptedDeviceTransport transport = Attach(_time, new HuaweiScript(), Say("\r\nUsername: "), Say(PASSWORD_QUESTION), Say("\r\nRead the sample notice? [Y/N]:"), Say(SILENCE));

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("huawei", transport, _time, TransportDescriptor.ForTelnetLike());

		// Assert
		await Assert.ThrowsAnyAsync<NetTillerException>(() => open);
		Assert.DoesNotContain("N\n", transport.Writes);
		Assert.Equal(1, transport.Writes.Count(static write => write == PASSWORD_WRITE));
	}

	/// <summary>
	/// Verifies that a user-name question that comes back after the password was written fails the login at once as an authentication failure that is not retriable.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheUserNameQuestionComesBackAfterThePassword_ThrowsDeviceAuthenticationException()
	{
		// Arrange
		ScriptedDeviceTransport transport = Attach(_time, new HuaweiScript(), Say("\r\nUsername: "), Say(PASSWORD_QUESTION), Say("\r\nUsername: "));

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("huawei", transport, _time, TransportDescriptor.ForTelnetLike());

		// Assert
		DeviceAuthenticationException exception = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => open);
		Assert.Equal(NetTillerFailureKind.AuthenticationFailed, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.Equal(DeviceStateImpact.None, exception.DeviceStateImpact);
		Assert.DoesNotContain(TestSessions.PASSWORD, exception.Message, StringComparison.Ordinal);
		Assert.Equal(1, transport.Writes.Count(static write => write == PASSWORD_WRITE));
	}

	/// <summary>
	/// Verifies that a device that stays silent after the password fails the open, with the password written once.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheDeviceIsSilentAfterThePassword_FailsTheOpen()
	{
		// Arrange
		ScriptedDeviceTransport transport = Attach(_time, new HuaweiScript(), Say("\r\nUsername: "), Say(PASSWORD_QUESTION), Say(SILENCE));

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("huawei", transport, _time, TransportDescriptor.ForTelnetLike());

		// Assert
		await Assert.ThrowsAnyAsync<NetTillerException>(() => open);
		Assert.Equal(1, transport.Writes.Count(static write => write == PASSWORD_WRITE));
	}
}
