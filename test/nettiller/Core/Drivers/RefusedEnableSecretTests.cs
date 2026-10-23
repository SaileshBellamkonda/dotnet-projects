// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of what the privileged-mode flow does with a question for the secret that gets no answer, because the device refused the secret and asks again or because the session has none: it leaves the question with the interrupt key, so
/// that the next command and the close are not typed into it, and reports the failure.
/// </summary>
/// <remarks>The flow is shared by every platform with a privileged mode, so it is run on a Linux shell whose <c>sudo</c> asks again and on the generic modal device.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RefusedEnableSecretTests
{
	private const string INTERRUPT = "\u0003";

	private const string USER_PROMPT = "nettiller@linux01:~$ ";

	private const string REQUEST = "[sudo] password for nettiller: ";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that after a refused <c>sudo</c> password the interrupt key is written, the password was written once, and the next command runs at the user prompt.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task EnableAsync_WhenSudoAsksAgain_LeavesTheQuestionAndTheNextCommandRunsAtTheUserPrompt()
	{
		// Arrange
		ScriptedDeviceTransport transport = NewSudo(leavesOnInterrupt: true);
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		DeviceModeException failure = await Assert.ThrowsAsync<DeviceModeException>(() => session.EnableAsync(Ct));
		string[] elevation = [.. transport.Writes.Skip(writesAfterOpen)];
		CommandResult next = await session.SendCommandAsync("uname -r", null, Ct);

		// Assert
		Assert.Equal(DeviceModeKind.Enable, failure.Kind);
		Assert.Equal(["\n", "sudo -s\n", TestSessions.SECRET + "\n", INTERRUPT], elevation);
		Assert.Equal("6.8.0-generic", next.Output);
		Assert.Equal("nettiller@linux01:~$", next.Prompt);
		Assert.Single(transport.Writes, static write => write == TestSessions.SECRET + "\n");
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a question the interrupt key does not leave still ends as the mode failure, not as the timeout of the wait for the prompt, and that the session is given up: a later command and the close write nothing into the
	/// question.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task EnableAsync_WhenTheQuestionCannotBeLeft_StillReportsTheModeFailure()
	{
		// Arrange
		ScriptedDeviceTransport transport = NewSudo(leavesOnInterrupt: false);
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		DeviceModeException failure = await Assert.ThrowsAsync<DeviceModeException>(() => session.EnableAsync(Ct));

		// Assert
		Assert.Equal(DeviceModeKind.Enable, failure.Kind);
		Assert.Null(failure.InnerException);
		Assert.False(session.IsShellStateKnown);
		await Assert.ThrowsAsync<DeviceConnectionException>(() => session.SendCommandAsync("uname -r", null, Ct));
		await Assert.ThrowsAsync<DeviceConnectionException>(() => session.WriteAsync("uname -r\n", Ct));
		await session.DisposeAsync();
		Assert.Equal(["\n", "sudo -s\n", TestSessions.SECRET + "\n", INTERRUPT], transport.Writes.Skip(writesAfterOpen));
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that the same holds on a platform with an enable command of its own: the question is left, the secret was typed once, and the session goes on in the unprivileged mode.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task EnableAsync_WhenAnotherPlatformAsksAgain_LeavesTheQuestion()
	{
		// Arrange
		ModalDevice device = new(_time);
		await using DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, _time, secret: "wrong-secret");

		// Act
		_ = await Assert.ThrowsAsync<DeviceModeException>(() => session.EnableAsync(Ct));
		bool enabled = await session.IsEnabledAsync(Ct);

		// Assert
		Assert.False(enabled);
		Assert.Contains(INTERRUPT, device.Transport.Writes);
		Assert.Equal(1, device.SecretsTyped);
	}

	/// <summary>
	/// Verifies that a session without a secret types nothing into the question of <c>sudo</c>: after the interrupt key, the next command and the logout are written at the user prompt, or, when the key does not bring the prompt back,
	/// not at all.
	/// </summary>
	/// <param name="leavesOnInterrupt">Whether the interrupt key brings the prompt back.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task EnableAsync_WithoutASecret_TypesNothingIntoTheQuestion(bool leavesOnInterrupt)
	{
		// Arrange
		List<string> typedIntoQuestion = [];
		ScriptedDeviceTransport transport = NewSudo(leavesOnInterrupt, typedIntoQuestion);
		DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("linux", _time, secret: null));

		// Act
		_ = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => session.EnableAsync(Ct));
		Exception? next = await Record.ExceptionAsync(() => session.SendCommandAsync("uname -r", null, Ct));
		await session.DisposeAsync();

		// Assert
		Assert.Empty(typedIntoQuestion);
		Assert.Equal(leavesOnInterrupt ? null : typeof(DeviceConnectionException), next?.GetType());
		Assert.Equal(leavesOnInterrupt ? "exit\n" : INTERRUPT, transport.Writes[^1]);
		Assert.Contains(INTERRUPT, transport.Writes);
	}

	/// <summary>
	/// Verifies that the same holds on a platform with an enable command of its own when the session has no secret.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task EnableAsync_OnAnotherPlatformWithoutASecret_TypesNothingIntoTheQuestion()
	{
		// Arrange
		ModalDevice device = new(_time);
		DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, _time, secret: null);

		// Act
		_ = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => session.EnableAsync(Ct));
		_ = await session.SendCommandAsync("show clock", null, Ct);
		await session.DisposeAsync();

		// Assert: the device counts every line it gets while it asks, other than the interrupt key, as a secret.
		Assert.Equal(0, device.SecretsTyped);
		Assert.Contains(INTERRUPT, device.Transport.Writes);
		Assert.Contains("show clock\n", device.Transport.Writes);
	}

	/// <summary>
	/// Verifies that when the transport fails the write of the interrupt key, the caller still gets the failure of the elevation and not the one of the transport, and that nothing more is written on the session.
	/// </summary>
	/// <param name="secret">The secret of the session, or <see langword="null"/> for none.</param>
	/// <param name="failureType">The failure the elevation ends with.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData(TestSessions.SECRET, typeof(DeviceModeException))]
	[InlineData(null, typeof(DeviceAuthenticationException))]
	public async Task EnableAsync_WhenTheInterruptCannotBeWritten_ReportsTheFailureAndWritesNothingMore(string? secret, Type failureType)
	{
		// Arrange
		ScriptedDeviceTransport transport = NewSudo(leavesOnInterrupt: false, interruptFails: true);
		DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("linux", _time, secret: secret));

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.EnableAsync(Ct));
		int writes = transport.Writes.Count;
		Exception? next = await Record.ExceptionAsync(() => session.SendCommandAsync("uname -r", null, Ct));
		await session.DisposeAsync();

		// Assert: the transport notes the write it failed, so the interrupt key is the last one.
		Assert.IsType(failureType, failure);
		Assert.IsType<DeviceConnectionException>(next);
		Assert.False(session.IsShellStateKnown);
		Assert.Equal(INTERRUPT, transport.Writes[^1]);
		Assert.Equal(writes, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies on a platform with an enable command that when the device does not react to the interrupt key, nothing is written after it, neither a later command nor anything of the close, so no further attempt is made at the
	/// password question.
	/// </summary>
	/// <param name="secret">The secret of the session, or <see langword="null"/> for none.</param>
	/// <param name="failureType">The failure the elevation ends with.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("wrong-secret", typeof(DeviceModeException))]
	[InlineData(null, typeof(DeviceAuthenticationException))]
	public async Task EnableAsync_WhenAnotherPlatformIgnoresTheInterrupt_WritesNothingMoreAndDoesNotLogOut(string? secret, Type failureType)
	{
		// Arrange
		bool asking = false;
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, "router>");
		_ = transport.Emit("router>");
		transport.Responder = write =>
		{
			string line = write.TrimEnd('\r', '\n');
			if (asking)
			{
				return line == INTERRUPT ? [] : [new ScriptChunk("\r\nPassword: ")];
			}

			asking = line == "enable";
			return [new ScriptChunk(line + "\r\n" + (asking ? "Password: " : "router>"))];
		};
		DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("cisco_ios", _time, secret: secret));

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.EnableAsync(Ct));
		int writes = transport.Writes.Count;
		Exception? next = await Record.ExceptionAsync(() => session.SendCommandAsync("show clock", null, Ct));
		await session.DisposeAsync();

		// Assert
		Assert.IsType(failureType, failure);
		Assert.IsType<DeviceConnectionException>(next);
		Assert.False(session.IsShellStateKnown);
		Assert.Equal(INTERRUPT, transport.Writes[^1]);
		Assert.Equal(writes, transport.Writes.Count);
	}

	// A shell whose sudo asks again after every password; while it asks, only the interrupt key can bring the prompt back. Every other line it gets while it asks is noted.
	private ScriptedDeviceTransport NewSudo(bool leavesOnInterrupt, List<string>? typedIntoQuestion = null, bool interruptFails = false)
	{
		bool asking = false;
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, USER_PROMPT);
		_ = transport.Emit(USER_PROMPT);
		transport.Responder = write =>
		{
			string line = write.TrimEnd('\r', '\n');
			if (asking)
			{
				if (line != INTERRUPT)
				{
					typedIntoQuestion?.Add(line);
					return [new ScriptChunk("\r\nSorry, try again.\r\n" + REQUEST)];
				}

				if (interruptFails)
				{
					throw new IOException("The scripted write failed.");
				}

				asking = !leavesOnInterrupt;
				return leavesOnInterrupt ? [new ScriptChunk("^C\r\nsudo: 1 incorrect password attempt\r\n" + USER_PROMPT)] : [];
			}

			asking = line == "sudo -s";
			string output = line switch
			{
				"sudo -s" => REQUEST,
				"uname -r" => "6.8.0-generic\r\n" + USER_PROMPT,
				_ => USER_PROMPT,
			};
			return [new ScriptChunk(line + "\r\n" + output)];
		};
		return transport;
	}
}
