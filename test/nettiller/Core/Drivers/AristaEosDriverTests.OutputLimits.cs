// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

public sealed partial class AristaEosDriverTests
{
	#region Enable question and output limits

	/// <summary>
	/// Verifies the wordings of the enable question that are recognised and answered with the secret: the word in any letter case, any text between it and the colon, blanks after the colon, and a line before the question.
	/// </summary>
	/// <param name="question">The text that the device prints after the <c>enable</c> command.</param>
	[Theory]
	[InlineData("Password:")]
	[InlineData("password: ")]
	[InlineData("PASSWORD:\t")]
	[InlineData("Enable Password:")]
	[InlineData("Password for admin:")]
	[InlineData("Password :")]
	[InlineData("Last login: Mon Jan  1\r\nPassword:")]
	public async Task EnableAsync_WithARecognisedQuestion_WritesTheSecretOnce(string question)
	{
		// Arrange
		EosScript device = new("arista1");
		ScriptedDeviceTransport transport = AttachWithEnableQuestion(device, question);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);

		// Act
		await session.EnableAsync(Ct);

		// Assert
		Assert.Equal(1, transport.Writes.Count(static write => write == "s3cret\n"));
		Assert.True(device.Privileged);
		Assert.True(await session.IsEnabledAsync(Ct));
	}

	/// <summary>
	/// Verifies the wordings that are not the enable question and are not answered: no colon, text after the colon, a line end between the word and the colon, and another word: the call fails and the secret is not written.
	/// </summary>
	/// <param name="question">The text that the device prints after the <c>enable</c> command.</param>
	[Theory]
	[InlineData("Password")]
	[InlineData("Password?")]
	[InlineData("Password: x")]
	[InlineData("Password:\r\narista1>")]
	[InlineData("password\r\n:")]
	[InlineData("Pass word:")]
	[InlineData("Secret:")]
	public async Task EnableAsync_WithAnUnrecognisedQuestion_FailsAndWritesNoSecret(string question)
	{
		// Arrange
		EosScript device = new("arista1");
		ScriptedDeviceTransport transport = AttachWithEnableQuestion(device, question);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);

		// Act
		Task<string> enable = session.EnableAsync(Ct);

		// Assert
		_ = await Assert.ThrowsAnyAsync<NetTillerException>(() => enable);
		Assert.DoesNotContain("s3cret\n", transport.Writes);
		Assert.False(device.Privileged);
	}

	/// <summary>
	/// Verifies how long the driver waits for the privileged prompt after the secret: the read timeout of the session, so a prompt that comes within it is taken and a prompt that comes later fails the enable exchange.
	/// </summary>
	/// <param name="delaySeconds">The time the device takes to print the prompt after the secret.</param>
	/// <param name="enabled">Whether the enable exchange ends with the privilege.</param>
	[Theory]
	[InlineData(5, true)]
	[InlineData(9, true)]
	[InlineData(11, false)]
	public async Task EnableAsync_WhenThePromptFollowsTheSecretLate_WaitsTheReadTimeoutOfTheSession(int delaySeconds, bool enabled)
	{
		// Arrange
		EosScript device = new("arista1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		Func<string, IReadOnlyList<ScriptChunk>?> inner = transport.Responder!;
		transport.Responder = write => write == "s3cret\n" ? [new ScriptChunk(string.Concat((inner(write) ?? []).Select(static chunk => chunk.Text)), TimeSpan.FromSeconds(delaySeconds))] : inner(write);
		DeviceConnectionOptions options = TestSessions.Options("arista_eos", _time, readTimeout: TimeSpan.FromSeconds(10));
		await using DeviceSession session = await TestSessions.OpenAsync(transport, options);

		// Act
		Task<string> enable = session.EnableAsync(Ct);

		// Assert
		if (enabled)
		{
			_ = await enable;
			Assert.True(device.Privileged);
		}
		else
		{
			_ = await Assert.ThrowsAnyAsync<NetTillerException>(() => enable);
		}
	}

	/// <summary>
	/// Verifies that an answer to the <c>enable</c> command longer than the limit fails the call with the limit, and that the secret is not written: the read of the question does not take the beginning of the text for the question.
	/// </summary>
	[Fact]
	public async Task EnableAsync_WhenTheAnswerExceedsTheOutputLimit_FailsWithTheLimitAndWritesNoSecret()
	{
		// Arrange
		EosScript device = new("arista1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, OptionsWithLimit());
		_ = transport.On("enable\n", LongText);

		// Act
		DeviceOutputLimitExceededException exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => session.EnableAsync(Ct));

		// Assert
		Assert.Equal(LIMIT, exception.Limit);
		Assert.DoesNotContain("s3cret\n", transport.Writes);
		Assert.False(device.Privileged);
	}

	/// <summary>
	/// Verifies that an answer to the secret longer than the limit fails the call with the limit: the read that follows the secret does not take a part of the text for the privileged prompt, and the Enter key that confirms the mode is not written.
	/// </summary>
	[Fact]
	public async Task EnableAsync_WhenTheAnswerToTheSecretExceedsTheOutputLimit_FailsWithTheLimit()
	{
		// Arrange
		EosScript device = new("arista1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, OptionsWithLimit());
		_ = transport.On("s3cret\n", LongText);

		// Act
		DeviceOutputLimitExceededException exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => session.EnableAsync(Ct));

		// Assert
		Assert.Equal(LIMIT, exception.Limit);
		Assert.Equal("s3cret\n", transport.Writes[^1]);
	}

	/// <summary>
	/// Verifies that an answer to <c>disable</c> longer than the limit fails the call with the limit.
	/// </summary>
	[Fact]
	public async Task ExitEnableModeAsync_WhenTheAnswerExceedsTheOutputLimit_FailsWithTheLimit()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, OptionsWithLimit());
		_ = transport.On("disable\n", LongText);

		// Act
		DeviceOutputLimitExceededException exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => session.ExitEnableModeAsync(Ct));

		// Assert
		Assert.Equal(LIMIT, exception.Limit);
	}

	/// <summary>
	/// Verifies that text longer than the limit fails the search for the prompt with the limit: the read does not take the part it read for the prompt.
	/// </summary>
	[Fact]
	public async Task FindPromptAsync_WhenTheTextExceedsTheOutputLimit_FailsWithTheLimit()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, OptionsWithLimit());
		_ = transport.On("\n", LongText);

		// Act
		DeviceOutputLimitExceededException exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => session.FindPromptAsync(Ct));

		// Assert
		Assert.Equal(LIMIT, exception.Limit);
	}

	/// <summary>
	/// Verifies that an answer to the copy command of the save longer than the limit fails the save with the limit: the read of the reply does not take a part of the text for the whole reply, and the save is not counted as done.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_WhenTheAnswerExceedsTheOutputLimit_FailsWithTheLimit()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, OptionsWithLimit());
		_ = transport.On("copy running-config startup-config\n", LongText);

		// Act
		DeviceOutputLimitExceededException exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => session.SaveConfigAsync(cancellationToken: Ct));

		// Assert
		Assert.Equal(LIMIT, exception.Limit);
		Assert.Equal(0, device.SaveCount);
	}

	#endregion

	/// <summary>Asserts that the session runs the driver of the platform: the driver is read by its platform name and its type name only, because its type is internal to the driver package.</summary>
	/// <param name="session">The session.</param>
	/// <param name="platform">The expected platform name.</param>
	/// <param name="driverName">The expected simple name of the driver class.</param>
	private static void AssertRunsTheDriver(DeviceSession session, string platform, string driverName)
	{
		Assert.Equal(platform, session.Driver.Platform.Name);
		Assert.Equal(driverName, session.Driver.GetType().Name);
	}

	private static string LongText => "\r\n" + new string('x', 2000) + "arista1#";

	private ScriptedDeviceTransport AttachWithEnableQuestion(EosScript device, string question)
	{
		// The device handles the enable command itself, so it waits for the secret; only the text that it prints for the command is the text of the row.
		ScriptedDeviceTransport transport = device.Attach(_time);
		Func<string, IReadOnlyList<ScriptChunk>?> inner = transport.Responder!;
		transport.Responder = write =>
		{
			IReadOnlyList<ScriptChunk>? reply = inner(write);
			return write == "enable\n" ? [new ScriptChunk("enable\r\n" + question)] : reply;
		};
		return transport;
	}

	private DeviceConnectionOptions OptionsWithLimit() =>
		new()
		{
			Host = "device.example.com",
			DriverRegistry = AllDrivers.Registry,
			Port = 22,
			DeviceType = "arista_eos",
			Transport = TransportDescriptor.ForSshLike(),
			Username = "netops",
			Password = TestSessions.PASSWORD,
			PrivilegedModeSecret = TestSessions.SECRET,
			TimeProvider = _time,
			MaxBufferedOutputLength = LIMIT,
		};
}
