// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// Unit tests for <see cref="NetTillerStepExecutor"/>: failure mapping, pass-through, scrubbing, timeout, engine cancellation, and telemetry.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class NetTillerStepExecutorTests
{
	private const string OPERATION = NetTillerOperations.COMMAND_SEND;

	private static async Task<StepFailureException> CaptureFailureAsync(
		NetTillerStepExecutor executor,
		Func<CancellationToken, Task<int>> body,
		Func<Exception, string?>? classify = null,
		CancellationToken cancellationToken = default)
		=> await Assert.ThrowsAsync<StepFailureException>(() => executor.RunAsync(OPERATION, "cisco_ios", body, cancellationToken, classify: classify)).ConfigureAwait(true);

	#region Success

	/// <summary>
	/// Verifies that the body's result is returned.
	/// </summary>
	[Fact]
	public async Task RunAsync_Success_ReturnsResult()
	{
		// Arrange
		NetTillerStepExecutor executor = TestHarness.Executor();

		// Act
		int result = await executor.RunAsync(OPERATION, "cisco_ios", _ => Task.FromResult(42), CancellationToken.None).ConfigureAwait(true);

		// Assert
		Assert.Equal(42, result);
	}

	/// <summary>
	/// Verifies the argument guards.
	/// </summary>
	[Fact]
	public async Task RunAsync_InvalidArguments_Throw()
	{
		// Arrange
		NetTillerStepExecutor executor = TestHarness.Executor();

		// Act and Assert
		await Assert.ThrowsAsync<ArgumentNullException>(() => executor.RunAsync<int>(OPERATION, null, null!, CancellationToken.None)).ConfigureAwait(true);
		await Assert.ThrowsAsync<ArgumentException>(() => executor.RunAsync(" ", null, _ => Task.FromResult(1), CancellationToken.None)).ConfigureAwait(true);
	}

	#endregion

	#region Failure mapping

	/// <summary>
	/// Verifies that a failure the operation raised itself passes through as the same instance, never re-wrapped.
	/// </summary>
	[Fact]
	public async Task RunAsync_StepFailure_PassesThroughUnchanged()
	{
		// Arrange
		NetTillerStepExecutor executor = TestHarness.Executor();
		StepFailureException original = NetTillerFailure.Create(DeviceErrorCodes.VERIFY_FAILED, "precondition");

		// Act
		StepFailureException failure = await CaptureFailureAsync(executor, _ => throw original, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Same(original, failure);
	}

	/// <summary>
	/// Verifies that each Core exception becomes a failure with the matching code prefix.
	/// </summary>
	[Theory]
	[InlineData(typeof(DeviceAuthenticationException), DeviceErrorCodes.AUTH_FAILED)]
	[InlineData(typeof(DeviceHostKeyException), DeviceErrorCodes.HOST_KEY_REJECTED)]
	[InlineData(typeof(DeviceConnectionException), DeviceErrorCodes.CONNECT_FAILED)]
	[InlineData(typeof(DeviceConnectTimeoutException), DeviceErrorCodes.TIMEOUT)]
	[InlineData(typeof(DeviceReadTimeoutException), DeviceErrorCodes.TIMEOUT)]
	[InlineData(typeof(DeviceConfigException), DeviceErrorCodes.CONFIG_REJECTED)]
	[InlineData(typeof(DeviceBusyException), DeviceErrorCodes.DEVICE_BUSY)]
	[InlineData(typeof(DeviceUnsupportedException), DeviceErrorCodes.UNSUPPORTED)]
	[InlineData(typeof(DeviceFileTransferException), DeviceErrorCodes.TRANSFER_FAILED)]
	[InlineData(typeof(DevicePromptNotFoundException), DeviceErrorCodes.PROMPT_NOT_FOUND)]
	[InlineData(typeof(InvalidOperationException), DeviceErrorCodes.UNKNOWN)]
	public async Task RunAsync_MapsExceptionToCode(Type exceptionType, string expectedCode)
	{
		// Arrange
		NetTillerStepExecutor executor = TestHarness.Executor();
		Exception thrown = (Exception)Activator.CreateInstance(exceptionType, "device said no")!;

		// Act
		StepFailureException failure = await CaptureFailureAsync(executor, _ => throw thrown, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.StartsWith($"[NT:{expectedCode}] ", failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.TryGetCode(failure, out string? code));
		Assert.Equal(expectedCode, code);
		Assert.Contains("device said no", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the raw exception is not attached, since it can carry device output, and only its type name is kept.
	/// </summary>
	[Fact]
	public async Task RunAsync_Failure_HasNoInnerExceptionAndKeepsTypeNameAsDetails()
	{
		// Arrange
		NetTillerStepExecutor executor = TestHarness.Executor();

		// Act
		StepFailureException failure = await CaptureFailureAsync(
			executor,
			_ => throw new DeviceReadTimeoutException("timed out") { PartialOutput = "secret partial output" }, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Null(failure.InnerException);
		Assert.Equal(typeof(DeviceReadTimeoutException).FullName, failure.FailureDetails?.ErrorType);
		Assert.DoesNotContain("secret partial output", failure.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a configuration rejection names the offending line in the failure.
	/// </summary>
	[Fact]
	public async Task RunAsync_ConfigException_NamesOffendingLine()
	{
		// Arrange
		NetTillerStepExecutor executor = TestHarness.Executor();

		// Act
		StepFailureException failure = await CaptureFailureAsync(
			executor,
			_ => throw new DeviceConfigException("x") { Command = "bogus command", MatchedError = "% Invalid" }, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:ConfigRejected] The device rejected the configuration line 'bogus command': % Invalid", failure.Message);
	}

	/// <summary>
	/// Verifies that an operation-specific classifier is consulted before the default mapping, and can defer to it.
	/// </summary>
	[Fact]
	public async Task RunAsync_Classifier_OverridesAndDefers()
	{
		// Arrange
		NetTillerStepExecutor executor = TestHarness.Executor();
		Func<Exception, string?> classify = static exception => exception is IOException ? DeviceErrorCodes.TRANSFER_FAILED : null;

		// Act
		StepFailureException io = await CaptureFailureAsync(executor, _ => throw new IOException("disk"), classify, TestContext.Current.CancellationToken).ConfigureAwait(true);
		StepFailureException other = await CaptureFailureAsync(executor, _ => throw new DeviceBusyException("busy"), classify, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:TransferFailed]", io.Message, StringComparison.Ordinal);
		Assert.StartsWith("[NT:DeviceBusy]", other.Message, StringComparison.Ordinal);
	}

	#endregion

	#region Scrubbing and bounding

	/// <summary>
	/// Verifies that a configured secret is removed from the failure everywhere, including <c>ToString</c>.
	/// </summary>
	[Fact]
	public async Task RunAsync_Failure_ScrubsConfiguredSecrets()
	{
		// Arrange
		NetTillerStepExecutor executor = TestHarness.Executor();

		// Act
		StepFailureException failure = await CaptureFailureAsync(
			executor,
			_ => throw new DeviceAuthenticationException($"login failed for password {TestHarness.PASSWORD} and enable {TestHarness.ENABLE_SECRET}"), cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:AuthFailed] login failed for password *** and enable ***", failure.Message);
		Assert.DoesNotContain(TestHarness.PASSWORD, failure.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(TestHarness.ENABLE_SECRET, failure.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(TestHarness.PASSWORD, failure.FailureDetails?.ErrorType ?? string.Empty, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the secrets that the secrets contributors of the credential domain supply (those of the jump host of an SSH protocol, for example) are scrubbed from a failure too.
	/// </summary>
	[Fact]
	public async Task RunAsync_Failure_ScrubsTheSecretsOfTheContributors()
	{
		// Arrange
		FixedSecretsContributor contributor = new("jump-password-1", null, "jump-passphrase-1");
		NetTillerStepExecutor executor = TestHarness.Executor(secretsContributors: [contributor]);

		// Act
		StepFailureException failure = await CaptureFailureAsync(
			executor,
			_ => throw new DeviceAuthenticationException("bastion rejected jump-password-1 and jump-passphrase-1"), cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:AuthFailed] bastion rejected *** and ***", failure.Message);
		Assert.DoesNotContain("jump-password-1", failure.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain("jump-passphrase-1", failure.ToString(), StringComparison.Ordinal);
		Assert.Equal(1, contributor.Calls);
	}

	/// <summary>
	/// Verifies that a long message is bounded and collapsed to one line.
	/// </summary>
	[Fact]
	public async Task RunAsync_LongMessage_IsBoundedToOneLine()
	{
		// Arrange
		NetTillerStepExecutor executor = TestHarness.Executor();
		string message = "line one\r\nline two " + new string('x', 5_000);

		// Act
		StepFailureException failure = await CaptureFailureAsync(executor, _ => throw new DeviceReadTimeoutException(message), cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		string reason = failure.Message["[NT:Timeout] ".Length..];
		Assert.Equal(NetTillerStepExecutor.MAX_FAILURE_MESSAGE_LENGTH, reason.Length);
		Assert.DoesNotContain('\n', reason);
		Assert.StartsWith("line one line two ", reason, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the diagnostic helpers used by the steps.
	/// </summary>
	[Fact]
	public void SafeMessage_And_CreateFailure_ScrubAndBound()
	{
		// Arrange
		NetTillerStepExecutor executor = TestHarness.Executor();

		// Act
		string message = executor.SafeMessage($"a {TestHarness.PASSWORD}\nb");
		StepFailureException failure = executor.CreateFailure(DeviceErrorCodes.VERIFY_FAILED, $"x {TestHarness.ENABLE_SECRET}");

		// Assert
		Assert.Equal("a *** b", message);
		Assert.Equal("[NT:VerifyFailed] x ***", failure.Message);
	}

	/// <summary>
	/// Verifies that text that carries a code or a rollback token of the failure convention (it can come from a device, through a rejected line or a
	/// matched error) is neutralized in a message, so device text cannot pass for the code or the rollback outcome that the reason's own prefix states.
	/// </summary>
	[Fact]
	public void SafeMessage_TextThatLooksLikeACodeOrARollbackToken_IsNeutralized()
	{
		// Arrange
		NetTillerStepExecutor executor = TestHarness.Executor();

		// Act
		string message = executor.SafeMessage("% [NT:AuthFailed] [NT:Rollback=RolledBack] from the device");
		StepFailureException failure = executor.CreateFailure(DeviceErrorCodes.CONFIG_REJECTED, "the device printed [NT:Rollback=RolledBack]");

		// Assert
		Assert.DoesNotContain("[NT:", message, StringComparison.Ordinal);
		Assert.Equal("% [NT.AuthFailed] [NT.Rollback=RolledBack] from the device", message);
		Assert.True(NetTillerFailure.TryGetCode(failure, out string? code));
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, code);
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(failure));
	}

	/// <summary>
	/// Verifies that every control character of device-derived text is neutralized in a message, not only the code look-alike and the line breaks: an escape
	/// or operating-system-command sequence, a bell, a NUL, and the C1 controls become spaces, so nothing in a failure reason or a log line is interpreted by a
	/// terminal, and the bound on the length still holds.
	/// </summary>
	[Fact]
	public void SafeMessage_ControlCharactersOfDeviceText_AreNeutralizedAndTheBoundHolds()
	{
		// Arrange
		NetTillerStepExecutor executor = TestHarness.Executor();
		string evil = "\u001b]0;hijacked\u0007\u001b[31m% Invalid\0input\u009b2J\r\nforged: [NT:Timeout]\u2028";

		// Act
		string message = executor.SafeMessage(evil);
		string bounded = executor.SafeMessage(string.Concat(Enumerable.Repeat("\u001b[2Jx", 2_000)));

		// Assert
		Assert.Equal(" ]0;hijacked  [31m% Invalid input 2J forged: [NT.Timeout] ", message);
		Assert.DoesNotContain(message, static character => char.IsControl(character) || character is '\u2028' or '\u2029');
		Assert.Equal(NetTillerStepExecutor.MAX_FAILURE_MESSAGE_LENGTH, bounded.Length);
		Assert.EndsWith("...", bounded, StringComparison.Ordinal);
		Assert.DoesNotContain(bounded, static character => char.IsControl(character));
	}

	/// <summary>
	/// Verifies the device-derived fields of the failure that reaches a workflow: the matched error of a rejected line, the line itself, and the message
	/// of an exception, each with ESC, NUL, BEL and OSC sequences, come out as printable text in the reason and the log line.
	/// </summary>
	[Fact]
	public async Task RunAsync_DeviceTextWithControlCharacters_IsPrintableInTheFailureAndTheLog()
	{
		// Arrange
		CapturingLogger logger = new();
		NetTillerStepExecutor executor = LoggingExecutor(logger);
		DeviceConfigException rejected = new("x")
		{
			Command = "interface Gi0/1",
			MatchedError = "\u001b]0;pwned\u0007% Invalid\0 input\u001b[31m detected\r\n^",
		};

		// Act
		StepFailureException failure = await CaptureFailureAsync(executor, _ => throw rejected, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);
		StepFailureException other = await CaptureFailureAsync(executor, _ => throw new DeviceBusyException("busy\u001b[2J\u0007now"), cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:ConfigRejected] The device rejected the configuration line 'interface Gi0/1':  ]0;pwned % Invalid  input [31m detected ^", failure.Message);
		Assert.Equal("[NT:DeviceBusy] busy [2J now", other.Message);
		Assert.DoesNotContain(failure.Message + other.Message + logger.AllText, static character => char.IsControl(character) && character is not '\r' and not '\n');
	}

	/// <summary>
	/// Verifies that a failure raised from inside an operation through <see cref="NetTillerStepExecutor.CreateLoggedFailure"/> is reported once in the
	/// failure log like a failure the executor classified (Warning without an exception for a code, Error with the exception for an unknown one), and
	/// carries the rollback token only when a rollback ran.
	/// </summary>
	[Fact]
	public void CreateLoggedFailure_LogsOnceAndCarriesTheRollbackOutcome()
	{
		// Arrange
		CapturingLogger logger = new();
		NetTillerStepExecutor executor = LoggingExecutor(logger);
		DeviceTarget target = new("sw01.example.net");
		InvalidOperationException defect = new("defect");

		// Act
		StepFailureException classified = executor.CreateLoggedFailure(OPERATION, "cisco_ios", target, DeviceErrorCodes.TIMEOUT, "lost prompt", new DeviceReadTimeoutException("x"), NetTillerRollbackOutcome.Unknown, rollbackAttempted: true);
		StepFailureException unknown = executor.CreateLoggedFailure(OPERATION, "cisco_ios", target, DeviceErrorCodes.UNKNOWN, "odd", defect);
		StepFailureException withoutCause = executor.CreateLoggedFailure(OPERATION, "cisco_ios", target, DeviceErrorCodes.CONFIG_REJECTED, "rejected");

		// Assert
		Assert.Equal("[NT:Timeout] [NT:Rollback=Failed] lost prompt", classified.Message);
		Assert.Equal(typeof(DeviceReadTimeoutException).FullName, classified.FailureDetails?.ErrorType);
		Assert.Equal("[NT:Unknown] odd", unknown.Message);
		Assert.Equal("[NT:ConfigRejected] rejected", withoutCause.Message);
		Assert.Equal(3, logger.Entries.Count);
		Assert.Equal([LogLevel.Warning, LogLevel.Error, LogLevel.Warning], logger.Entries.Select(static entry => entry.Level));
		Assert.Same(defect, logger.Entries[1].Exception);
		Assert.Null(logger.Entries[0].Exception);
		Assert.Null(logger.Entries[2].Exception);
		Assert.All(logger.Entries, entry => Assert.Contains("Device=sw01.example.net:22", entry.Message, StringComparison.Ordinal));
	}

	#endregion

	#region Timeout

	/// <summary>
	/// Verifies that the step timeout cancels the operation's token and yields the timeout code, without any real waiting, while the
	/// engine's own token stays healthy throughout.
	/// </summary>
	[Fact]
	public async Task RunAsync_StepTimeout_FailsWithTimeoutCode()
	{
		// Arrange
		ManualTimeProvider time = new();
		NetTillerStepExecutor executor = TestHarness.Executor(TestHarness.StepOptions(o => o.StepTimeout = TimeSpan.FromMinutes(5)), timeProvider: time);
		CancellationToken observed = default;

		// Act
		Task<int> running = executor.RunAsync<int>(OPERATION, null, async token =>
		{
			observed = token;
			await Task.Delay(Timeout.Infinite, token).ConfigureAwait(true);
			return 0;
		}, CancellationToken.None);
		Assert.False(running.IsCompleted);
		time.Advance(TimeSpan.FromMinutes(4));
		Assert.False(running.IsCompleted);
		time.Advance(TimeSpan.FromMinutes(1));
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => running).ConfigureAwait(true);

		// Assert
		Assert.True(observed.IsCancellationRequested);
		Assert.StartsWith("[NT:Timeout] The step exceeded its timeout of 00:05:00.", failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.TryGetCode(failure, out string? code));
		Assert.Equal(DeviceErrorCodes.TIMEOUT, code);
	}

	/// <summary>
	/// Verifies that the timeout timer is released when the operation finishes first.
	/// </summary>
	[Fact]
	public async Task RunAsync_CompletesBeforeTimeout_DisposesTimer()
	{
		// Arrange
		ManualTimeProvider time = new();
		NetTillerStepExecutor executor = TestHarness.Executor(timeProvider: time);

		// Act
		int result = await executor.RunAsync(OPERATION, null, _ => Task.FromResult(7), CancellationToken.None).ConfigureAwait(true);

		// Assert
		Assert.Equal(7, result);
		Assert.Equal(0, time.LiveTimerCount);
	}

	/// <summary>
	/// Verifies that a cancellation the operation raises on its own (not through the engine token or the step deadline) is also reported as a timeout.
	/// </summary>
	[Fact]
	public async Task RunAsync_UnrelatedCancellation_IsTimeout()
	{
		// Arrange
		NetTillerStepExecutor executor = TestHarness.Executor();

		// Act
		StepFailureException failure = await CaptureFailureAsync(executor, _ => throw new OperationCanceledException("inner"), cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Timeout] ", failure.Message, StringComparison.Ordinal);
	}

	#endregion

	#region Engine cancellation

	/// <summary>
	/// Verifies the two sources of cancellation: the engine injects a real <c>cancellationToken</c> that observes a lost lease or a worker
	/// shutdown, cooperatively, and is never itself a deadline. When that token — not the step's own timeout — is what stopped the operation,
	/// the failure must reach <c>StepDispatcher</c> as a genuine <see cref="OperationCanceledException"/> carrying the engine's token, so the
	/// work item is redelivered instead of recorded as a real (and non-retriable-looking) step failure.
	/// </summary>
	[Fact]
	public async Task RunAsync_EngineTokenCancels_RethrowsFreshOperationCanceledCarryingTheEngineToken()
	{
		// Arrange
		NetTillerStepExecutor executor = TestHarness.Executor();
		using CancellationTokenSource engine = new();
		TaskCompletionSource running = new(TaskCreationOptions.RunContinuationsAsynchronously);

		// Act
		Task<int> task = executor.RunAsync<int>(OPERATION, null, async token =>
		{
			running.TrySetResult();
			await Task.Delay(Timeout.Infinite, token).ConfigureAwait(true);
			return 0;
		}, engine.Token);
		await running.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken).ConfigureAwait(true);
		await engine.CancelAsync().ConfigureAwait(true);
		OperationCanceledException canceled = await Assert.ThrowsAsync<OperationCanceledException>(() => task).ConfigureAwait(true);

		// Assert
		Assert.Equal(engine.Token, canceled.CancellationToken);
		Assert.IsNotType<StepFailureException>(canceled);
	}

	/// <summary>
	/// Verifies that the engine token still stops the operation even when the step's own timeout is far away: the linked token source must
	/// observe both, not only its own deadline.
	/// </summary>
	[Fact]
	public async Task RunAsync_EngineTokenCancels_StopsTheOperationBeforeItsOwnTimeout()
	{
		// Arrange
		ManualTimeProvider time = new();
		NetTillerStepExecutor executor = TestHarness.Executor(TestHarness.StepOptions(o => o.StepTimeout = TimeSpan.FromHours(1)), timeProvider: time);
		using CancellationTokenSource engine = new();
		CancellationToken observed = default;
		TaskCompletionSource running = new(TaskCreationOptions.RunContinuationsAsynchronously);

		// Act
		Task<int> task = executor.RunAsync<int>(OPERATION, null, async token =>
		{
			observed = token;
			running.TrySetResult();
			await Task.Delay(Timeout.Infinite, token).ConfigureAwait(true);
			return 0;
		}, engine.Token);
		await running.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken).ConfigureAwait(true);
		await engine.CancelAsync().ConfigureAwait(true);
		await Assert.ThrowsAsync<OperationCanceledException>(() => task).ConfigureAwait(true);

		// Assert
		Assert.True(observed.IsCancellationRequested);
	}

	#endregion

	#region Logging

	private static NetTillerStepExecutor LoggingExecutor(CapturingLogger logger, ManualTimeProvider? time = null)
		=> TestHarness.Executor(timeProvider: time, logger: logger);

	/// <summary>
	/// Verifies that a classified failure is logged as exactly one line at Warning, without an exception object, naming the code, the
	/// operation, and the device type, and never the failure message (which can quote a configuration line or device output).
	/// </summary>
	[Theory]
	[InlineData(typeof(DeviceAuthenticationException), DeviceErrorCodes.AUTH_FAILED)]
	[InlineData(typeof(DeviceHostKeyException), DeviceErrorCodes.HOST_KEY_REJECTED)]
	[InlineData(typeof(DeviceConnectionException), DeviceErrorCodes.CONNECT_FAILED)]
	[InlineData(typeof(DeviceConnectTimeoutException), DeviceErrorCodes.TIMEOUT)]
	[InlineData(typeof(DeviceReadTimeoutException), DeviceErrorCodes.TIMEOUT)]
	[InlineData(typeof(DeviceCommitOutcomeUnknownException), DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN)]
	[InlineData(typeof(DevicePromptNotFoundException), DeviceErrorCodes.PROMPT_NOT_FOUND)]
	[InlineData(typeof(DeviceConfigException), DeviceErrorCodes.CONFIG_REJECTED)]
	[InlineData(typeof(DeviceModeException), DeviceErrorCodes.CONFIG_REJECTED)]
	[InlineData(typeof(DeviceBusyException), DeviceErrorCodes.DEVICE_BUSY)]
	[InlineData(typeof(DeviceUnsupportedException), DeviceErrorCodes.UNSUPPORTED)]
	[InlineData(typeof(DeviceFileTransferException), DeviceErrorCodes.TRANSFER_FAILED)]
	[InlineData(typeof(TimeoutException), DeviceErrorCodes.TIMEOUT)]
	[InlineData(typeof(OperationCanceledException), DeviceErrorCodes.TIMEOUT)]
	public async Task RunAsync_ClassifiedFailure_LogsOneWarningLineWithoutTheException(Type exceptionType, string expectedCode)
	{
		// Arrange
		CapturingLogger logger = new();
		NetTillerStepExecutor executor = LoggingExecutor(logger);
		Exception thrown = (Exception)Activator.CreateInstance(exceptionType, "message-with-device-output-and-a-secret")!;

		// Act
		await CaptureFailureAsync(executor, _ => throw thrown, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		CapturedLog entry = Assert.Single(logger.Entries);
		Assert.Equal(LogLevel.Warning, entry.Level);
		Assert.Null(entry.Exception);
		Assert.Contains($"Code={expectedCode}", entry.Message, StringComparison.Ordinal);
		Assert.Contains(OPERATION, entry.Message, StringComparison.Ordinal);
		Assert.Contains("DeviceType=cisco_ios", entry.Message, StringComparison.Ordinal);
		Assert.Contains("Device=unspecified", entry.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("message-with-device-output-and-a-secret", logger.AllText, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a call site that passes the target gets the device's host and port in the line, with the configured port when the
	/// target names none, for a classified failure and for an unclassified one.
	/// </summary>
	[Theory]
	[InlineData(830, "Device=sw01.example.net:830")]
	[InlineData(null, "Device=sw01.example.net:22")]
	public async Task RunAsync_WithATarget_NamesTheDeviceInTheLogLines(int? port, string expected)
	{
		// Arrange
		CapturingLogger logger = new();
		NetTillerStepExecutor executor = LoggingExecutor(logger);
		DeviceTarget target = new("sw01.example.net", port);

		// Act
		await Assert.ThrowsAsync<StepFailureException>(() => executor.RunAsync<int>(OPERATION, "cisco_ios", _ => throw new DeviceConnectionException("refused"), CancellationToken.None, target: target)).ConfigureAwait(true);
		await Assert.ThrowsAsync<StepFailureException>(() => executor.RunAsync<int>(OPERATION, "cisco_ios", _ => throw new InvalidOperationException("defect"), CancellationToken.None, target: target)).ConfigureAwait(true);

		// Assert
		Assert.Equal(2, logger.Entries.Count);
		Assert.All(logger.Entries, entry => Assert.Contains(expected, entry.Message, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a failure no code describes is logged as an error with its exception, once.
	/// </summary>
	[Fact]
	public async Task RunAsync_UnknownFailure_LogsOneErrorWithTheException()
	{
		// Arrange
		CapturingLogger logger = new();
		NetTillerStepExecutor executor = LoggingExecutor(logger);
		InvalidOperationException thrown = new("defect");

		// Act
		await CaptureFailureAsync(executor, _ => throw thrown, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		CapturedLog entry = Assert.Single(logger.Entries);
		Assert.Equal(LogLevel.Error, entry.Level);
		Assert.Same(thrown, entry.Exception);
		Assert.Contains("Code=Unknown", entry.Message, StringComparison.Ordinal);
		Assert.Contains(OPERATION, entry.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an operation-specific classification also logs one Warning line, with the classified code.
	/// </summary>
	[Fact]
	public async Task RunAsync_ClassifiedByTheOperation_LogsOneWarningLineWithThatCode()
	{
		// Arrange
		CapturingLogger logger = new();
		NetTillerStepExecutor executor = LoggingExecutor(logger);

		// Act
		await CaptureFailureAsync(executor, _ => throw new InvalidOperationException("defect"), classify: _ => DeviceErrorCodes.VERIFY_FAILED, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		CapturedLog entry = Assert.Single(logger.Entries);
		Assert.Equal(LogLevel.Warning, entry.Level);
		Assert.Null(entry.Exception);
		Assert.Contains($"Code={DeviceErrorCodes.VERIFY_FAILED}", entry.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a step timeout is one Warning line, and that a timeout during a commit is logged with its own code.
	/// </summary>
	/// <param name="commitRequested">Whether the operation may commit.</param>
	/// <param name="expectedCode">The expected code.</param>
	[Theory]
	[InlineData(false, DeviceErrorCodes.TIMEOUT)]
	[InlineData(true, DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN)]
	public async Task RunAsync_StepTimeout_LogsOneWarningLine(bool commitRequested, string expectedCode)
	{
		// Arrange
		CapturingLogger logger = new();
		ManualTimeProvider time = new();
		NetTillerStepExecutor executor = LoggingExecutor(logger, time);

		// Act
		Task<int> running = executor.RunAsync<int>(OPERATION, "cisco_ios", async token =>
		{
			await Task.Delay(Timeout.Infinite, token).ConfigureAwait(true);
			return 0;
		}, CancellationToken.None, commitRequested: commitRequested);
		time.Advance(TimeSpan.FromMinutes(5));
		await Assert.ThrowsAsync<StepFailureException>(() => running).ConfigureAwait(true);

		// Assert
		CapturedLog entry = Assert.Single(logger.Entries);
		Assert.Equal(LogLevel.Warning, entry.Level);
		Assert.Null(entry.Exception);
		Assert.Contains($"Code={expectedCode}", entry.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a transport failure that is converted into a result is still logged once, and that the device type tag stays bounded.
	/// </summary>
	[Theory]
	[InlineData(null, "DeviceType=unspecified")]
	[InlineData("cisco_ios", "DeviceType=cisco_ios")]
	[InlineData("10.0.0.1 with spaces", "DeviceType=other")]
	public async Task RunAsync_TransportFailureConvertedToAResult_LogsOneWarningWithABoundedDeviceType(string? deviceType, string expected)
	{
		// Arrange
		CapturingLogger logger = new();
		NetTillerStepExecutor executor = LoggingExecutor(logger);

		// Act
		int result = await executor.RunAsync<int>(
			OPERATION,
			deviceType,
			_ => throw new DeviceConnectionException("refused"),
			CancellationToken.None,
			onTransportFailure: _ => -1).ConfigureAwait(true);

		// Assert
		Assert.Equal(-1, result);
		CapturedLog entry = Assert.Single(logger.Entries);
		Assert.Equal(LogLevel.Warning, entry.Level);
		Assert.Contains(expected, entry.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a success and a failure the operation raised itself (a deterministic answer to a malformed request) log nothing.
	/// </summary>
	[Fact]
	public async Task RunAsync_SuccessAndPassThroughFailure_LogNothing()
	{
		// Arrange
		CapturingLogger logger = new();
		NetTillerStepExecutor executor = LoggingExecutor(logger);

		// Act
		await executor.RunAsync(OPERATION, "cisco_ios", _ => Task.FromResult(1), CancellationToken.None).ConfigureAwait(true);
		await CaptureFailureAsync(executor, _ => throw NetTillerFailure.Create(DeviceErrorCodes.UNSUPPORTED, "not allowed"), cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Empty(logger.Entries);
	}

	#endregion

	#region Transport failures

	/// <summary>
	/// Verifies that a transport failure is converted into a result when the caller asks for that, and only then.
	/// </summary>
	[Fact]
	public async Task RunAsync_TransportFailure_ConvertedToResultWhenRequested()
	{
		// Arrange
		NetTillerStepExecutor executor = TestHarness.Executor();

		// Act
		string result = await executor.RunAsync<string>(
			OPERATION,
			null,
			_ => throw new DeviceAuthenticationException($"bad {TestHarness.PASSWORD}"),
			CancellationToken.None,
			onTransportFailure: info => $"{info.Code}:{info.Message}").ConfigureAwait(true);

		// Assert
		Assert.Equal("AuthFailed:bad ***", result);
	}

	/// <summary>
	/// Verifies that a non-transport failure, and a failure the operation raised itself, still throw when a converter is supplied.
	/// </summary>
	[Fact]
	public async Task RunAsync_NonTransportFailure_StillThrowsWithConverter()
	{
		// Arrange
		NetTillerStepExecutor executor = TestHarness.Executor();

		// Act
		StepFailureException unsupported = await Assert.ThrowsAsync<StepFailureException>(() => executor.RunAsync<string>(
			OPERATION, null, _ => throw new DeviceUnsupportedException("nope"), CancellationToken.None, onTransportFailure: _ => "converted")).ConfigureAwait(true);
		StepFailureException own = await Assert.ThrowsAsync<StepFailureException>(() => executor.RunAsync<string>(
			OPERATION, null, _ => throw NetTillerFailure.Create(DeviceErrorCodes.AUTH_FAILED, "already shaped"), CancellationToken.None, onTransportFailure: _ => "converted")).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Unsupported]", unsupported.Message, StringComparison.Ordinal);
		Assert.Equal("[NT:AuthFailed] already shaped", own.Message);
	}

	#endregion

	#region Helpers

	/// <summary>
	/// Verifies the device type and port resolution helpers.
	/// </summary>
	[Fact]
	public void ResolveDeviceType_And_ReportedPort_FallBackToCoreOptions()
	{
		// Arrange
		NetTillerStepExecutor executor = TestHarness.Executor(coreOptions: TestHarness.CoreOptions(o =>
		{
			o.DeviceType = "linux";
			o.Port = 2200;
		}));

		// Act and Assert
		Assert.Equal("linux", executor.ResolveDeviceType(new DeviceTarget("h")));
		Assert.Equal("arista_eos", executor.ResolveDeviceType(new DeviceTarget("h", DeviceType: "arista_eos")));
		Assert.Equal(2200, executor.ReportedPort(new DeviceTarget("h")));
		Assert.Equal(830, executor.ReportedPort(new DeviceTarget("h", 830)));
	}

	#endregion

	#region Telemetry

	/// <summary>
	/// Verifies that the instruments carry only the bounded tags, count runs and failures, and never see the host.
	/// </summary>
	[Fact]
	public async Task RunAsync_Telemetry_UsesOnlyBoundedTags()
	{
		// Arrange
		using TestMeterFactory factory = new();
		NetTillerStepTelemetry telemetry = new(factory);
		NetTillerStepExecutor executor = TestHarness.Executor(telemetry: telemetry);
		List<(string Instrument, double Value, Dictionary<string, object?> Tags)> measurements = [];

		using MeterListener listener = new();
		listener.InstrumentPublished = (instrument, meterListener) =>
		{
			if (factory.Meters.Contains(instrument.Meter))
			{
				meterListener.EnableMeasurementEvents(instrument);
			}
		};
		listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) => measurements.Add((instrument.Name, value, tags.ToArray().ToDictionary(static t => t.Key, static t => t.Value))));
		listener.SetMeasurementEventCallback<double>((instrument, value, tags, _) => measurements.Add((instrument.Name, value, tags.ToArray().ToDictionary(static t => t.Key, static t => t.Value))));
		listener.Start();

		// Act
		await executor.RunAsync(OPERATION, "cisco_ios", _ => Task.FromResult(1), CancellationToken.None).ConfigureAwait(true);
		await Assert.ThrowsAsync<StepFailureException>(() => executor.RunAsync<int>(OPERATION, "10.0.0.1 weird host name!", _ => throw new DeviceBusyException("busy"), CancellationToken.None)).ConfigureAwait(true);

		// Assert
		string[] allowedKeys = ["device.type", "operation", "outcome"];
		Assert.NotEmpty(measurements);
		Assert.All(measurements, measurement => Assert.All(measurement.Tags.Keys, key => Assert.Contains(key, allowedKeys)));
		Assert.All(measurements.SelectMany(static m => m.Tags.Values), value => Assert.DoesNotContain("10.0.0.1", value?.ToString() ?? string.Empty, StringComparison.Ordinal));

		string prefix = $"step.nettiller.{OPERATION}";
		Assert.Equal(2, measurements.Count(m => m.Instrument == $"{prefix}.runs"));
		Assert.Single(measurements, m => m.Instrument == $"{prefix}.failures");
		Assert.Contains(measurements, m => m.Instrument == $"{prefix}.runs" && (string?)m.Tags["outcome"] == "success" && (string?)m.Tags["device.type"] == "cisco_ios");
		Assert.Contains(measurements, m => m.Instrument == $"{prefix}.runs" && (string?)m.Tags["outcome"] == "failure" && (string?)m.Tags["device.type"] == "other");
		Assert.Equal(2, measurements.Count(m => m.Instrument == $"{prefix}.duration"));

		double active = measurements.Where(m => m.Instrument == $"{prefix}.active").Sum(static m => m.Value);
		Assert.Equal(0, active);
	}

	/// <summary>
	/// Verifies the device type tag normalization.
	/// </summary>
	[Theory]
	[InlineData(null, "unspecified")]
	[InlineData("", "unspecified")]
	[InlineData("  ", "unspecified")]
	[InlineData("cisco_ios", "cisco_ios")]
	[InlineData("a-b_c9", "a-b_c9")]
	[InlineData("10.0.0.1", "other")]
	[InlineData("has space", "other")]
	[InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "other")]
	public void NormalizeDeviceType_BoundsTagValues(string? deviceType, string expected)
	{
		// Act and Assert
		Assert.Equal(expected, NetTillerStepTelemetry.NormalizeDeviceType(deviceType));
	}

	#endregion
}
