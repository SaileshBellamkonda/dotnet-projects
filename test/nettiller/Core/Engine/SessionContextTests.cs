// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Tests of what a driver hook can do to a session through its context: one write per line, secrets typed without the hook seeing them, and reads that are bounded and scrubbed.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SessionContextTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private static SessionContext NewContext(ScriptedDeviceTransport transport, ManualTimeProvider time, string deviceType = "cisco_ios", Action<DeviceConnectionOptions>? tune = null, PlatformDescriptor? descriptor = null)
	{
		DeviceConnectionOptions options = TestSessions.Options(deviceType, time);
		tune?.Invoke(options);
		return new SessionContext(transport, options, descriptor ?? VendorDescriptors.CiscoIos(), new SecretSet(TestSessions.PASSWORD, TestSessions.SECRET), new PatternCache());
	}

	/// <summary>
	/// Verifies that a line is written as one transport write, without trailing blanks and with the Enter sequence of the platform.
	/// </summary>
	[Fact]
	public async Task WriteLineAsync_WritesOneLineAsOneWrite()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time);
		SessionContext context = NewContext(transport, time);

		// Act
		await context.WriteLineAsync("show version   ", Token);

		// Assert
		Assert.Equal(["show version\n"], transport.Writes);
	}

	/// <summary>
	/// Verifies that a session ends a line with the Enter sequence of the platform whatever the transport is, a Telnet one included (the Telnet transport turns the line feed into a carriage return and a line feed itself), and
	/// that the connection can override the Enter sequence.
	/// </summary>
	[Fact]
	public async Task WriteLineAsync_UsesTheEnterSequenceOfThePlatform_ForEveryDeviceType()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport telnet = new(time);
		await using ScriptedDeviceTransport overridden = new(time);
		SessionContext telnetContext = NewContext(telnet, time, "cisco_ios");
		SessionContext overrideContext = NewContext(overridden, time, tune: static options => { });
		SessionContext custom = new(overridden, new DeviceConnectionOptions { Host = "h", Port = 22, DeviceType = "cisco_ios", Transport = TransportDescriptor.ForSshLike(), EnterSequence = "\r", TimeProvider = time }, VendorDescriptors.CiscoIos(), new SecretSet(null, null), new PatternCache());

		// Act
		await telnetContext.WriteLineAsync("show clock", Token);
		await custom.WriteLineAsync("show clock", Token);

		// Assert
		Assert.Equal(["show clock\n"], telnet.Writes);
		Assert.Equal(["show clock\r"], overridden.Writes);
		Assert.Equal("\n", overrideContext.EnterSequence);
	}

	/// <summary>
	/// Verifies that a line with a line break is refused before anything is written, and that the message does not quote it.
	/// </summary>
	[Fact]
	public async Task WriteLineAsync_WithALineBreak_WritesNothing()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time);
		SessionContext context = NewContext(transport, time);

		// Act
		ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(async () => await context.WriteLineAsync("first\nsecond-line-text", Token));

		// Assert
		Assert.Empty(transport.Writes);
		Assert.DoesNotContain("second-line-text", error.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a secret is typed in one write with the Enter sequence, and that the hook that asked for it never sees the text.
	/// </summary>
	[Fact]
	public async Task WriteSecretAsync_TypesTheSecretInOneWrite()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time);
		SessionContext context = NewContext(transport, time);

		// Act
		await context.WriteSecretAsync(DriverSecret.Password, Token);
		await context.WriteSecretAsync(DriverSecret.PrivilegedModeSecret, Token);

		// Assert
		Assert.Equal([TestSessions.PASSWORD + "\n", TestSessions.SECRET + "\n"], transport.Writes);
	}

	/// <summary>
	/// Verifies that a secret that is not configured is not typed as an empty answer, which could lock an account.
	/// </summary>
	[Fact]
	public async Task WriteSecretAsync_WithoutAConfiguredSecret_TypesNothing()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time);
		SessionContext context = new(transport, new DeviceConnectionOptions { Host = "h", Port = 22, DeviceType = "cisco_ios", Transport = TransportDescriptor.ForSshLike(), TimeProvider = time }, VendorDescriptors.CiscoIos(), new SecretSet(null, null), new PatternCache());

		// Act
		DeviceAuthenticationException error = await Assert.ThrowsAsync<DeviceAuthenticationException>(async () => await context.WriteSecretAsync(DriverSecret.PrivilegedModeSecret, Token));

		// Assert
		Assert.Empty(transport.Writes);
		Assert.Contains("enable secret", error.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a read request without a pattern and without the prompt is refused, and that the refusal comes before any wait.
	/// </summary>
	[Fact]
	public async Task ReadUntilAsync_WithAnInvalidRequest_Throws()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time);
		SessionContext context = NewContext(transport, time);

		// Act
		ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(async () => await context.ReadUntilAsync(new DriverRead(), Token));

		// Assert
		Assert.Contains("not valid", error.Message, StringComparison.Ordinal);
		Assert.Equal(TimeSpan.Zero, time.Elapsed);
	}

	/// <summary>
	/// Verifies that a read ends at the prompt of the platform and records the prompt and its mode.
	/// </summary>
	[Fact]
	public async Task ReadUntilAsync_AtThePrompt_RecordsThePromptAndTheMode()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time);
		_ = transport.Emit("banner line\r\nrouter(config)#");
		SessionContext context = NewContext(transport, time);

		// Act
		DriverReadResult result = await context.ReadUntilAsync(DriverRead.ToPrompt(), Token);

		// Assert
		Assert.False(result.TimedOut);
		Assert.Equal("router(config)#", context.CurrentPrompt);
		Assert.Equal(PlatformMode.Config, context.Mode);
		Assert.StartsWith("banner line", result.Text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a read that times out throws a timeout whose partial output has the secrets masked, and that a request that opts out of the throw gets the flag instead.
	/// </summary>
	[Fact]
	public async Task ReadUntilAsync_OnATimeout_MasksTheSecretsAndCanOptOutOfTheThrow()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time);
		_ = transport.Emit("typed " + TestSessions.PASSWORD + " and no prompt");
		SessionContext context = NewContext(transport, time);

		// Act
		DeviceReadTimeoutException error = await Assert.ThrowsAsync<DeviceReadTimeoutException>(async () => await context.ReadUntilAsync(DriverRead.ToPrompt(TimeSpan.FromSeconds(2)), Token));
		DriverReadResult soft = await context.ReadUntilAsync(new DriverRead { EndsAtPrompt = true, Timeout = TimeSpan.FromSeconds(1), ThrowOnTimeout = false }, Token);

		// Assert
		Assert.Contains("typed " + SecretSet.MASK + " and no prompt", error.PartialOutput, StringComparison.Ordinal);
		Assert.DoesNotContain(TestSessions.PASSWORD, error.PartialOutput, StringComparison.Ordinal);
		Assert.True(soft.TimedOut);
	}

	/// <summary>
	/// Verifies that a read stops at the output limit and says so, instead of buffering without bound.
	/// </summary>
	[Fact]
	public async Task ReadUntilAsync_AtTheOutputLimit_IsTruncated()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time);
		_ = transport.Emit(new string('x', 5000));
		SessionContext context = NewContext(transport, time);
		context.Limit = 1000;

		// Act
		DriverReadResult result = await context.ReadUntilAsync(DriverRead.ToPrompt(TimeSpan.FromSeconds(5)), Token);

		// Assert
		Assert.True(result.Truncated);
		Assert.True(result.Text.Length <= 1000 + 64);
	}

	/// <summary>
	/// Verifies that a read which ended because the transport reached its own limit is reported with the message and the limit of the transport: the limit of the connection can be lower than the one of the
	/// operation, and the device did not send more than the limit of the operation. The failure of the transport is the inner exception, and a note of the caller is appended.
	/// </summary>
	[Fact]
	public async Task LimitExceeded_WhenTheTransportReachedItsOwnLimit_CarriesTheMessageAndTheLimitOfTheTransport()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using OverflowingTransport transport = new();
		SessionContext context = new(transport, TestSessions.Options("cisco_ios", time), VendorDescriptors.CiscoIos(), new SecretSet(TestSessions.PASSWORD, TestSessions.SECRET), new PatternCache())
		{
			Limit = 1_000_000
		};
		DriverReadResult read = await context.ReadUntilAsync(DriverRead.ToPrompt(TimeSpan.FromSeconds(5)), Token);

		// Act
		DeviceOutputLimitExceededException failure = context.LimitExceeded("Two lines had been written.");

		// Assert
		Assert.True(read.Truncated);
		Assert.Equal(OverflowingTransport.LIMIT, failure.Limit);
		Assert.StartsWith(OverflowingTransport.MESSAGE, failure.Message, StringComparison.Ordinal);
		Assert.EndsWith("Two lines had been written.", failure.Message, StringComparison.Ordinal);
		Assert.NotNull(failure.InnerException);
		Assert.DoesNotContain("1000000", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the failure of the transport is reported once: the next limit that is reached without the transport is named by the limit of the operation.
	/// </summary>
	[Fact]
	public async Task LimitExceeded_AfterTheFailureOfTheTransportWasReported_NamesTheLimitOfTheOperation()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using OverflowingTransport transport = new();
		SessionContext context = new(transport, TestSessions.Options("cisco_ios", time), VendorDescriptors.CiscoIos(), new SecretSet(TestSessions.PASSWORD, TestSessions.SECRET), new PatternCache())
		{
			Limit = 4096
		};
		_ = await context.ReadUntilAsync(DriverRead.ToPrompt(TimeSpan.FromSeconds(5)), Token);
		_ = context.LimitExceeded();

		// Act
		DeviceOutputLimitExceededException second = context.LimitExceeded();

		// Assert
		Assert.Equal(4096, second.Limit);
		Assert.Contains("4096", second.Message, StringComparison.Ordinal);
		Assert.Null(second.InnerException);
	}

	/// <summary>
	/// Verifies that a read which ended at the limit of the operation, with a healthy transport, names that limit.
	/// </summary>
	[Fact]
	public async Task LimitExceeded_WhenTheReadEndedAtItsOwnLimit_NamesTheLimitOfTheOperation()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time);
		_ = transport.Emit(new string('x', 5000));
		SessionContext context = NewContext(transport, time);
		context.Limit = 1000;
		_ = await context.ReadUntilAsync(DriverRead.ToPrompt(TimeSpan.FromSeconds(5)), Token);

		// Act
		DeviceOutputLimitExceededException failure = context.LimitExceeded();

		// Assert
		Assert.Equal(1000, failure.Limit);
		Assert.Contains("1000", failure.Message, StringComparison.Ordinal);
		Assert.Null(failure.InnerException);
	}

	/// <summary>A transport whose inbox overflowed, so that every read of it fails with its own limit.</summary>
	private sealed class OverflowingTransport : IDeviceTransport
	{
		public const int LIMIT = 1000;

		public const string MESSAGE = "The device sent more output than the session can buffer (1000 characters) while it was not being read.";

		public bool IsAlive => true;

		public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public string ReadAvailable() => throw new DeviceOutputLimitExceededException(MESSAGE) { Limit = LIMIT };

		public ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	/// <summary>
	/// Verifies that the read timeout of the connection overrides the timeout a request asks for, and that zero means without a limit.
	/// </summary>
	[Fact]
	public async Task ResolveTimeout_AppliesTheOverrideAndTheNoLimitRule()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time);
		SessionContext plain = NewContext(transport, time);
		SessionContext overridden = new(transport, new DeviceConnectionOptions { Host = "h", Port = 22, DeviceType = "cisco_ios", Transport = TransportDescriptor.ForSshLike(), ReadTimeoutOverride = TimeSpan.FromSeconds(3), TimeProvider = time }, VendorDescriptors.CiscoIos(), new SecretSet(null, null), new PatternCache());

		// Act
		// Assert
		Assert.Equal(TimeSpan.FromSeconds(7), plain.ResolveTimeout(TimeSpan.FromSeconds(7)));
		Assert.Equal(TimeSpan.FromDays(365), plain.ResolveTimeout(TimeSpan.Zero));
		Assert.Equal(TimeSpan.FromSeconds(3), overridden.ResolveTimeout(TimeSpan.FromSeconds(7)));
	}

	/// <summary>
	/// Verifies that finding the prompt writes one Enter, that the base prompt is set only when asked, and that a device that shows no prompt is reported without any of its text.
	/// </summary>
	[Fact]
	public async Task FindPromptAsync_WritesOneEnter_AndRebasesOnRequest()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time, "lab-router#");
		SessionContext context = NewContext(transport, time);

		// Act
		string observed = await context.FindPromptAsync(clear: true, rebase: false, Token);
		string baseBefore = context.BasePrompt;
		_ = await context.FindPromptAsync(clear: true, rebase: true, Token);

		// Assert
		Assert.Equal("lab-router#", observed);
		Assert.Equal(string.Empty, baseBefore);
		Assert.Equal("lab-router", context.BasePrompt);
		Assert.Equal(["\n", "\n"], transport.Writes);
	}

	/// <summary>
	/// Verifies that a device that never shows a prompt is reported as a prompt that was not found, without any of the text it did send.
	/// </summary>
	[Fact]
	public async Task FindPromptAsync_WithoutAPrompt_ThrowsWithoutTheDeviceText()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time) { Responder = static _ => [new ScriptChunk("secret banner text without a prompt")] };
		SessionContext context = NewContext(transport, time);

		// Act
		DevicePromptNotFoundException error = await Assert.ThrowsAsync<DevicePromptNotFoundException>(async () => await context.FindPromptAsync(clear: true, rebase: false, Token));

		// Assert
		Assert.Equal(NetTillerFailureKind.PromptNotFound, error.FailureKind);
		Assert.False(string.IsNullOrWhiteSpace(error.Message));
		Assert.DoesNotContain("secret banner", error.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the probe sends one Enter and answers the mode the prompt shows.
	/// </summary>
	[Fact]
	public async Task ProbePromptAsync_ReturnsTheModeOfThePrompt()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time, "router#");
		SessionContext context = NewContext(transport, time);

		// Act
		PlatformMode mode = await context.ProbePromptAsync(Token);

		// Assert
		Assert.Equal(PlatformMode.Enable, mode);
		Assert.Equal(["\n"], transport.Writes);
	}

	/// <summary>
	/// Verifies that a prompt which is already waiting does not answer the probe: the probe drops what arrived before its Enter key and reads the prompt that the Enter key brings.
	/// </summary>
	[Fact]
	public async Task ProbePromptAsync_WhenAStalePromptIsWaiting_ReadsThePromptOfTheEnterKey()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time, "router#");
		SessionContext context = NewContext(transport, time);
		_ = transport.Emit("\r\nrouter(config)#");
		_ = transport.On("\n", [new ScriptChunk("\r\nrouter#", TimeSpan.FromMilliseconds(400))]);

		// Act
		PlatformMode mode = await context.ProbePromptAsync(Token);

		// Assert
		Assert.Equal(PlatformMode.Enable, mode);
		Assert.Equal("router#", context.CurrentPrompt);
	}

	/// <summary>
	/// Verifies that a hook's read hands the settle time of each pattern to the engine: under the setup settle of the session the question with a zero settle ends at once, and the prompt of the
	/// same request keeps the window of the session.
	/// </summary>
	[Fact]
	public async Task ReadUntilAsync_WithAPatternThatNamesAZeroSettle_EndsAtItAndThePromptKeepsTheWindow()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time);
		SessionContext context = NewContext(transport, time);
		DriverRead request = new() { Patterns = [new ReadPattern { Pattern = @"Password:[ \t]*\z", Settle = TimeSpan.Zero }], EndsAtPrompt = true };
		_ = transport.Emit("enable\r\nPassword: ");

		// Act
		DriverReadResult question = await context.ReadUntilAsync(request, Token);
		TimeSpan afterQuestion = time.Elapsed;
		_ = transport.Emit("\r\nrouter#");
		DriverReadResult prompt = await context.ReadUntilAsync(request, Token);

		// Assert
		Assert.Equal(ReadPatternRole.Expect, question.Matched!.Role);
		Assert.Equal(TimeSpan.Zero, afterQuestion);
		Assert.Equal(ReadPatternRole.Prompt, prompt.Matched!.Role);
		Assert.Equal(TimeSpan.FromMilliseconds(200), time.Elapsed);
	}

	/// <summary>
	/// Verifies that the text a timeout carries is the last part of the output only, so a flood of output cannot make an exception huge.
	/// </summary>
	[Fact]
	public async Task TimeoutOf_CapsThePartialOutputAndScrubsIt()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time);
		SessionContext context = NewContext(transport, time);
		string flood = new string('a', 20_000) + " " + TestSessions.SECRET;

		// Act
		DeviceReadTimeoutException error = context.TimeoutOf(flood, TimeSpan.FromSeconds(4));

		// Assert
		Assert.True(error.PartialOutput!.Length <= 8192 + SecretSet.MASK.Length);
		Assert.EndsWith(SecretSet.MASK, error.PartialOutput, StringComparison.Ordinal);
		Assert.Matches(@"(?<!\d)4(?!\d)", error.Message);
	}
}
