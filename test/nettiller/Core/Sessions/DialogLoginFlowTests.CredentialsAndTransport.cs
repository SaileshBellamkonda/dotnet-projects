// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

public sealed partial class DialogLoginFlowTests
{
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
}
