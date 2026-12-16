// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Fortinet;

public sealed partial class FortinetOpenPreparationTests
{
	#region Post-login banner

	/// <summary>
	/// Verifies that a question whose words to accept are in upper case is not recognised: nothing is answered and the open fails on the read timeout.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithTheAcceptWordsInUpperCase_DoesNotAnswerAndThrowsDeviceReadTimeoutException()
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = AttachWithBanner(device, "\r\n(Press 'a' To ACCEPT):", promptFollowsTheAnswer: true);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => open);
		Assert.Equal(NetTillerFailureKind.ReadTimeout, exception.FailureKind);
		Assert.DoesNotContain("a\r", transport.Writes);
	}

	/// <summary>
	/// Verifies that a banner that is answered but followed by no prompt fails the open on the read timeout.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenNoPromptFollowsTheBannerAnswer_ThrowsDeviceReadTimeoutException()
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = AttachWithBanner(device, "\r\n(Press 'a' to accept):", promptFollowsTheAnswer: false);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => open);
		Assert.True(exception.IsRetriable);
		Assert.Equal(1, transport.Writes.Count(static write => write == "a\r"));
	}

	/// <summary>
	/// Verifies that a banner question that a prompt follows in the same read is not answered, because the text no longer ends with the question, and that the open goes on.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithAPromptAfterTheBannerInTheFirstRead_WritesNoAnswer()
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		_ = transport.Emit("\r\n(Press 'a' to accept):\r\n" + PROMPT);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		Assert.DoesNotContain("a\r", transport.Writes);
		Assert.Equal("standard", device.OutputMode);
	}

	/// <summary>
	/// Verifies that the first prompt of a login is waited for as long as the preparation allows, which is longer than the read timeout of the session: the answer to the first Enter comes after 15 seconds on the clock of the test, between the 10 seconds of a
	/// read and the 20 seconds of the preparation, and the session still opens.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheFirstPromptComesAfterMoreThanTheReadTimeout_WaitsAsLongAsThePreparationAllows()
	{
		// Arrange
		TimeSpan late = TimeSpan.FromSeconds(15);
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		_ = transport.ReadAvailable();
		Func<string, IReadOnlyList<ScriptChunk>?> scripted = transport.Responder!;
		int enters = 0;
		transport.Responder = data => data == "\n" && enters++ == 0 ? [.. scripted(data)!.Select(chunk => chunk with { Delay = late })] : scripted(data);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		Assert.True(_time.Elapsed >= late);
		Assert.Equal("standard", device.OutputMode);
	}

	/// <summary>
	/// Verifies that the prompt that follows the answer to a banner is waited for as long as the preparation allows: the device shows its prompt after 15 seconds on the clock of the test, between the 10 seconds of a read and the 20 seconds of the preparation,
	/// and the session opens after the one answer.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenThePromptAfterTheBannerAnswerComesAfterMoreThanTheReadTimeout_WaitsAsLongAsThePreparationAllows()
	{
		// Arrange
		TimeSpan late = TimeSpan.FromSeconds(15);
		FortinetScript device = new(postLoginBanner: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		Func<string, IReadOnlyList<ScriptChunk>?> scripted = transport.Responder!;
		transport.Responder = data => data.StartsWith('a') ? [.. scripted(data)!.Select(chunk => chunk with { Delay = late })] : scripted(data);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		Assert.True(_time.Elapsed >= late);
		Assert.Equal(1, transport.Writes.Count(static write => write == "a\r"));
		Assert.Equal("standard", device.OutputMode);
	}

	#endregion

	#region Output limit

	/// <summary>
	/// Verifies that an answer longer than the output limit of the session fails the read it belongs to with the limit, at each of the reads that the driver judges: the first prompt of a login, the prompt after the answer to a banner, the echo of a command of the
	/// preparation, the reply to such a command, and the reply to the <c>abort</c> that the next send writes first. A flow never draws a conclusion from truncated text, so none of them takes the part that was read for the whole answer.
	/// </summary>
	/// <param name="site">The read that gets the long answer.</param>
	[Theory]
	[InlineData("FirstPrompt")]
	[InlineData("PromptAfterTheBannerAnswer")]
	[InlineData("EchoOfACommand")]
	[InlineData("ReplyToACommand")]
	[InlineData("ReplyToTheAbort")]
	public async Task Reads_WhenTheAnswerExceedsTheOutputLimit_FailWithTheLimit(string site)
	{
		// Arrange
		const int LIMIT = 300;
		string longText = new('x', 2000);
		FortinetScript device = new(postLoginBanner: site == "PromptAfterTheBannerAnswer");
		device.RejectedConfig.Add(REJECTED);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			DriverRegistry = AllDrivers.Registry,
			Port = 22,
			DeviceType = "fortinet",
			Transport = TransportDescriptor.ForSshLike(),
			Username = "netops",
			Password = TestSessions.PASSWORD,
			TimeProvider = _time,
			MaxBufferedOutputLength = LIMIT,
		};

		// Act
		DeviceOutputLimitExceededException exception;
		switch (site)
		{
			case "FirstPrompt":
				_ = transport.ReadAvailable();
				_ = transport.Emit(longText + "\r\n" + PROMPT);
				exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => TestSessions.OpenAsync(transport, options));
				break;

			case "PromptAfterTheBannerAnswer":
				Func<string, IReadOnlyList<ScriptChunk>?> scripted = transport.Responder!;
				transport.Responder = data => data.StartsWith('a') ? [new ScriptChunk(longText + "\r\n" + PROMPT)] : scripted(data);
				exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => TestSessions.OpenAsync(transport, options));
				break;

			case "EchoOfACommand":
				_ = transport.On(VDOM_PROBE + "\n", longText + "\r\n" + VDOM_PROBE + "\r\n" + PROMPT);
				exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => TestSessions.OpenAsync(transport, options));
				break;

			case "ReplyToACommand":
				// The echo comes first and the long text a second later, so the read of the echo is complete and the read of the reply is the one that is cut.
				_ = transport.On(VDOM_PROBE + "\n", [new ScriptChunk(VDOM_PROBE + "\r\n"), new ScriptChunk(longText + "\r\n" + PROMPT, TimeSpan.FromSeconds(1))]);
				exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => TestSessions.OpenAsync(transport, options));
				break;

			default:
				await using (DeviceSession session = await TestSessions.OpenAsync(transport, options))
				{
					await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["config system interface", "edit port1", REJECTED], new ConfigOptions { ErrorPattern = "command parse error", ExitConfigMode = false }, Ct));
					_ = transport.On("abort\n", "abort\r\n" + longText + "\r\nFGT-01 (port1) # ");
					exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => session.SendConfigAsync(["config system dns", "end"], null, Ct));
				}

				break;
		}

		// Assert
		Assert.Equal(LIMIT, exception.Limit);
	}

	#endregion

	#region Cancellation

	/// <summary>
	/// Verifies that the preparation stops when the caller cancels while the device keeps an answer waiting, at each read that the driver makes: the first prompt of a login, the prompt after the answer to a banner, the echo of a command, and the reply to a command.
	/// The answer comes after 15 seconds on the clock of the test and the caller cancels after 3, so the open ends with the cancellation, well before the answer, and not with a read timeout.
	/// </summary>
	/// <param name="site">The read that waits.</param>
	[Theory]
	[InlineData("FirstPrompt")]
	[InlineData("PromptAfterTheBannerAnswer")]
	[InlineData("EchoOfACommand")]
	[InlineData("ReplyToACommand")]
	public async Task OpenAsync_WhenTheCallerCancelsWhileTheDeviceKeepsAnAnswerWaiting_StopsWithTheCancellation(string site)
	{
		// Arrange
		TimeSpan late = TimeSpan.FromSeconds(15);
		FortinetScript device = new(postLoginBanner: site == "PromptAfterTheBannerAnswer");
		ScriptedDeviceTransport transport = device.Attach(_time);
		Func<string, IReadOnlyList<ScriptChunk>?> scripted = transport.Responder!;
		int enters = 0;
		switch (site)
		{
			case "FirstPrompt":
				_ = transport.ReadAvailable();
				transport.Responder = data => data == "\n" && enters++ == 0 ? [.. scripted(data)!.Select(chunk => chunk with { Delay = late })] : scripted(data);
				break;

			case "PromptAfterTheBannerAnswer":
				transport.Responder = data => data.StartsWith('a') ? [.. scripted(data)!.Select(chunk => chunk with { Delay = late })] : scripted(data);
				break;

			case "EchoOfACommand":
				transport.Responder = data => data == VDOM_PROBE + "\n" ? [.. scripted(data)!.Select(chunk => chunk with { Delay = late })] : scripted(data);
				break;

			default:
				_ = transport.On(VDOM_PROBE + "\n", [new ScriptChunk(VDOM_PROBE + "\r\n"), new ScriptChunk("Virtual domain configuration: disable\r\n" + PROMPT, late)]);
				break;
		}

		using CancellationTokenSource cancellation = new(TimeSpan.FromSeconds(3), _time);

		// Act
		Task<DeviceSession> open = DeviceSession.CreateAsync(transport, TestSessions.Options("fortinet", _time), cancellation.Token);

		// Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => open);
		Assert.True(_time.Elapsed < late);
	}

	#endregion
}
