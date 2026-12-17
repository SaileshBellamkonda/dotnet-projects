// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

public sealed partial class DialogLoginFlowTests
{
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
}
