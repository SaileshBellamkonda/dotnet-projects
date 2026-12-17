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
}
