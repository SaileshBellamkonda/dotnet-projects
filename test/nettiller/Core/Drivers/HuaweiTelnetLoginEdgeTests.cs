// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Core.HuaweiDialogue;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the edges of the Telnet login of the <c>huawei</c> driver that read the base prompt of the session, which is internal to the core: the user-name question, a password question that is not recognised,
/// and a first text that is already a prompt.
/// </summary>
/// <remarks>
/// The device is a scripted dialogue (<see cref="HuaweiDialogue"/>): the first text is printed at once and each later text after the write that answers the one before. The other tests of the Telnet login are in the test
/// project of the driver package.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HuaweiTelnetLoginEdgeTests
{
	private const string USER_WRITE = "netops\n";

	private const string PASSWORD_WRITE = TestSessions.PASSWORD + "\n";

	private const string PASSWORD_QUESTION = "Password: ";

	private readonly ManualTimeProvider _time = new();

	/// <summary>
	/// Verifies that these user-name questions are recognised in any letter case: the user name is written with the Enter key of the platform.
	/// </summary>
	/// <param name="question">The question the device prints.</param>
	[Theory]
	[InlineData("\r\nUsername: ")]
	[InlineData("\r\nLogin: ")]
	[InlineData("\r\nlogin:")]
	[InlineData("\r\nUser name: ")]
	[InlineData("\r\nUSERNAME:")]
	public async Task OpenAsync_WithARecognisedUserNameQuestion_WritesTheUserName(string question)
	{
		// Arrange
		ScriptedDeviceTransport transport = Attach(_time, new HuaweiScript(), Say(question), Say(PASSWORD_QUESTION), Say(PROMPT));

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, _time, TransportDescriptor.ForTelnetLike());

		// Assert
		Assert.Equal([USER_WRITE, PASSWORD_WRITE], transport.Writes.Take(2));
		Assert.Equal("HUAWEI", session.BasePrompt);
	}

	/// <summary>
	/// Verifies that a password question without a colon, or a banner line that only contains the word with a colon, is not recognised: the password is never written and the open ends
	/// only through the Enter presses of the driver, after about twenty seconds.
	/// </summary>
	/// <param name="question">The text the device prints after the user name.</param>
	[Theory]
	[InlineData("Password")]
	[InlineData("Please enter your password ")]
	[InlineData("\r\nThe password: is checked at once\r\n")]
	public async Task OpenAsync_WithAnUnrecognisedPasswordQuestion_OpensThroughTheEnterPressesWithoutWritingThePassword(string question)
	{
		// Arrange
		ScriptedDeviceTransport transport = Attach(_time, new HuaweiScript(), Say("\r\nUsername: "), Say(question), Say(PROMPT));

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, _time, TransportDescriptor.ForTelnetLike());

		// Assert
		Assert.DoesNotContain(PASSWORD_WRITE, transport.Writes);
		Assert.Equal("HUAWEI", session.BasePrompt);
		Assert.InRange(_time.Elapsed, TimeSpan.FromSeconds(19), TimeSpan.FromSeconds(23));
	}

	/// <summary>
	/// Verifies that a first text that is already the prompt writes no credentials.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheFirstTextIsThePrompt_WritesNoCredentials()
	{
		// Arrange
		ScriptedDeviceTransport transport = Attach(_time, new HuaweiScript(), Say(PROMPT));

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, _time, TransportDescriptor.ForTelnetLike());

		// Assert
		Assert.DoesNotContain(USER_WRITE, transport.Writes);
		Assert.DoesNotContain(PASSWORD_WRITE, transport.Writes);
		Assert.Equal("HUAWEI", session.BasePrompt);
	}
}
