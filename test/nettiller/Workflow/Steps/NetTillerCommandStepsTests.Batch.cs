// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

public sealed partial class NetTillerCommandStepsTests
{
	#region SendCommandsV2Async

	private static FakeNetTillerClient BatchClient(params IEnumerable<string> failingCommands)
		=> new() { OnSendCommand = (_, command, _) => Task.FromResult(Result(command, failingCommands.Contains(command) ? "% bad" : "ok")) };

	/// <summary>
	/// Verifies that every command runs in order and the aggregate reports completion.
	/// </summary>
	[Fact]
	public async Task SendCommandsV2Async_AllSucceed_RunsInOrder()
	{
		// Arrange
		FakeNetTillerClient client = BatchClient();
		NetTillerCommandSteps steps = TestHarness.Commands(client);

		// Act
		DeviceCommandBatchResultV2 result = await steps.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["a", "b", "c"]) { ReadTimeout = TimeSpan.FromSeconds(9) }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(["a", "b", "c"], client.Commands.Select(static c => c.Command));
		Assert.Equal(["a", "b", "c"], result.Results.Select(static r => r.Command));
		Assert.True(result.Completed);
		Assert.True(result.AllSucceeded());
		Assert.All(client.Commands, call => Assert.Equal(TimeSpan.FromSeconds(9), call.Options!.ReadTimeout));
	}

	/// <summary>
	/// Verifies that the default fail-fast behavior stops before running the commands after a rejected one.
	/// </summary>
	[Fact]
	public async Task SendCommandsV2Async_StopOnError_StopsAfterFirstFailure()
	{
		// Arrange
		FakeNetTillerClient client = BatchClient("b");
		NetTillerCommandSteps steps = TestHarness.Commands(client);

		// Act
		DeviceCommandBatchResultV2 result = await steps.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["a", "b", "c"]) { ErrorPattern = "^%" }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(["a", "b"], client.Commands.Select(static c => c.Command));
		Assert.Equal(2, result.Results.Count);
		Assert.Equal(DeviceErrorCodes.COMMAND_REJECTED, result.Results[1].ErrorCode);
		Assert.False(result.Completed);
		Assert.False(result.AllSucceeded());
	}

	/// <summary>
	/// Verifies that a failure of the last command still counts as a completed sequence.
	/// </summary>
	[Fact]
	public async Task SendCommandsV2Async_StopOnError_FailureOnLastCommand_IsCompleted()
	{
		// Arrange
		FakeNetTillerClient client = BatchClient("c");
		NetTillerCommandSteps steps = TestHarness.Commands(client);

		// Act
		DeviceCommandBatchResultV2 result = await steps.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["a", "b", "c"]) { ErrorPattern = "^%" }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(3, result.Results.Count);
		Assert.True(result.Completed);
		Assert.False(result.AllSucceeded());
	}

	/// <summary>
	/// Verifies that without StopOnError every command runs and each failure is reported in its own result.
	/// </summary>
	[Fact]
	public async Task SendCommandsV2Async_ContinueOnError_RunsEveryCommand()
	{
		// Arrange
		FakeNetTillerClient client = BatchClient("a", "c");
		NetTillerCommandSteps steps = TestHarness.Commands(client);

		// Act
		DeviceCommandBatchResultV2 result = await steps.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["a", "b", "c"]) { ErrorPattern = "^%", StopOnError = false }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(3, client.Commands.Count);
		Assert.Equal([DeviceErrorCodes.COMMAND_REJECTED, null, DeviceErrorCodes.COMMAND_REJECTED], result.Results.Select(static r => r.ErrorCode));
		Assert.True(result.Completed);
		Assert.False(result.AllSucceeded());
	}

	/// <summary>
	/// Verifies that with OnErrorRaiseException a stopping sequence raises right after the first failure.
	/// </summary>
	[Fact]
	public async Task SendCommandsV2Async_StopOnErrorWithRaise_ThrowsAfterFirstFailure()
	{
		// Arrange
		FakeNetTillerClient client = BatchClient("b");
		NetTillerCommandSteps steps = TestHarness.Commands(client);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendCommandsV2Async(
			new DeviceCommandBatchRequestV2(["a", "b", "c"]) { ErrorPattern = "^%", Options = DeviceCommandOptions.OnErrorRaiseException }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:CommandRejected]", failure.Message, StringComparison.Ordinal);
		Assert.Equal(2, client.Commands.Count);
	}

	/// <summary>
	/// Verifies that with OnErrorRaiseException a non-stopping sequence runs every command before raising.
	/// </summary>
	[Fact]
	public async Task SendCommandsV2Async_ContinueOnErrorWithRaise_RunsAllThenThrows()
	{
		// Arrange
		FakeNetTillerClient client = BatchClient("a");
		NetTillerCommandSteps steps = TestHarness.Commands(client);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendCommandsV2Async(
			new DeviceCommandBatchRequestV2(["a", "b", "c"]) { ErrorPattern = "^%", StopOnError = false, Options = DeviceCommandOptions.OnErrorRaiseException }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:CommandRejected]", failure.Message, StringComparison.Ordinal);
		Assert.Equal(3, client.Commands.Count);
	}

	/// <summary>
	/// Verifies that a command that cannot run at all fails the step whatever StopOnError says.
	/// </summary>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SendCommandsV2Async_HardFailure_FailsStep(bool stopOnError)
	{
		// Arrange
		FakeNetTillerClient client = new()
		{
			OnSendCommand = (_, command, _) => command == "b" ? throw new DeviceReadTimeoutException("no prompt") : Task.FromResult(Result(command, "ok")),
		};
		NetTillerCommandSteps steps = TestHarness.Commands(client);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["a", "b", "c"]) { StopOnError = stopOnError }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Timeout]", failure.Message, StringComparison.Ordinal);
		Assert.Equal(2, client.Commands.Count);
	}

	private static FakeNetTillerClient OutputClient(Func<string, string> outputOf)
		=> new() { OnSendCommand = (_, command, _) => Task.FromResult(Result(command, outputOf(command))) };

	/// <summary>
	/// Verifies that once the cumulative output of a batch reaches the limit, the output that crosses it is cut off and every later
	/// output is dropped and marked, while every command still runs and reports its status.
	/// </summary>
	[Fact]
	public async Task SendCommandsV2Async_OutputBeyondTheBatchLimit_IsCutThenDropped()
	{
		// Arrange
		FakeNetTillerClient client = OutputClient(static command => command == "d" ? "% bad" : new string(command[0], 10));
		NetTillerCommandSteps steps = TestHarness.Commands(client, stepOptions: TestHarness.StepOptions(o => o.MaxBatchOutputLength = 25));

		// Act
		DeviceCommandBatchResultV2 result = await steps.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["a", "b", "c", "d", "e"]) { ErrorPattern = "^%", StopOnError = false }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(["a", "b", "c", "d", "e"], client.Commands.Select(static call => call.Command));
		Assert.Equal(["aaaaaaaaaa", "bbbbbbbbbb", "ccccc", string.Empty, string.Empty], result.Results.Select(static r => r.Output));
		Assert.Equal([false, false, true, true, true], result.Results.Select(static r => r.OutputTruncated));
		Assert.Equal(DeviceErrorCodes.COMMAND_REJECTED, result.Results[3].ErrorCode);
		Assert.Null(result.Results[4].ErrorCode);
		Assert.True(result.Completed);
	}

	/// <summary>
	/// Verifies that the per-command limit still applies, and that the batch budget counts what is returned rather than what the device printed.
	/// </summary>
	[Fact]
	public async Task SendCommandsV2Async_CommandLimitAndBatchLimit_BothApply()
	{
		// Arrange
		FakeNetTillerClient client = OutputClient(static command => new string(command[0], 30));
		NetTillerCommandSteps steps = TestHarness.Commands(client, stepOptions: TestHarness.StepOptions(o =>
		{
			o.MaxOutputLength = 10;
			o.MaxBatchOutputLength = 15;
		}));

		// Act
		DeviceCommandBatchResultV2 result = await steps.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["a", "b", "c"]), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(["aaaaaaaaaa", "bbbbb", string.Empty], result.Results.Select(static r => r.Output));
		Assert.All(result.Results, static r => Assert.True(r.OutputTruncated));
	}

	/// <summary>
	/// Verifies that suppressed output is neither counted against the batch limit nor marked, and that a batch within the limit is untouched.
	/// </summary>
	[Fact]
	public async Task SendCommandsV2Async_SuppressedOutputAndOutputWithinTheLimit_AreNotMarked()
	{
		// Arrange
		FakeNetTillerClient client = OutputClient(static _ => new string('x', 10));
		NetTillerCommandSteps within = TestHarness.Commands(client, stepOptions: TestHarness.StepOptions(o => o.MaxBatchOutputLength = 30));
		NetTillerCommandSteps skipped = TestHarness.Commands(client, stepOptions: TestHarness.StepOptions(o => o.MaxBatchOutputLength = 1));

		// Act
		DeviceCommandBatchResultV2 fits = await within.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["a", "b", "c"]), TestContext.Current.CancellationToken).ConfigureAwait(true);
		DeviceCommandBatchResultV2 suppressed = await skipped.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["a", "b", "c"]) { Options = DeviceCommandOptions.SkipOutput }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.All(fits.Results, static r => Assert.Equal(10, r.Output!.Length));
		Assert.All(fits.Results, static r => Assert.False(r.OutputTruncated));
		Assert.All(suppressed.Results, static r => Assert.Null(r.Output));
		Assert.All(suppressed.Results, static r => Assert.False(r.OutputTruncated));
	}

	/// <summary>
	/// Verifies that the error pattern sees the full output of a command whose returned output is dropped.
	/// </summary>
	[Fact]
	public async Task SendCommandsV2Async_ErrorPatternOnOutputThatIsDropped_StillFailsTheCommand()
	{
		// Arrange
		FakeNetTillerClient client = OutputClient(static command => command == "b" ? new string('x', 40) + "\n% Invalid input" : "ok");
		NetTillerCommandSteps steps = TestHarness.Commands(client, stepOptions: TestHarness.StepOptions(o => o.MaxBatchOutputLength = 2));

		// Act
		DeviceCommandBatchResultV2 result = await steps.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["a", "b"]) { ErrorPattern = "^%", StopOnError = false }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("ok", result.Results[0].Output);
		Assert.Equal(DeviceErrorCodes.COMMAND_REJECTED, result.Results[1].ErrorCode);
		Assert.Equal(string.Empty, result.Results[1].Output);
		Assert.True(result.Results[1].OutputTruncated);
	}

	/// <summary>
	/// Verifies the request bounds and argument guards.
	/// </summary>
	[Fact]
	public async Task SendCommandsV2Async_InvalidRequests_Fail()
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerCommandSteps steps = TestHarness.Commands(client, stepOptions: TestHarness.StepOptions(o => o.MaxCommandsPerRequest = 2));

		// Act and Assert
		await Assert.ThrowsAsync<ArgumentNullException>(() => steps.SendCommandsV2Async(null!, TestContext.Current.CancellationToken)).ConfigureAwait(true);
		await Assert.ThrowsAsync<ArgumentNullException>(() => steps.SendCommandsV2Async(new DeviceCommandBatchRequestV2(null!), TestContext.Current.CancellationToken)).ConfigureAwait(true);
		StepFailureException empty = await Assert.ThrowsAsync<StepFailureException>(() => steps.SendCommandsV2Async(new DeviceCommandBatchRequestV2([]), TestContext.Current.CancellationToken)).ConfigureAwait(true);
		StepFailureException nullElement = await Assert.ThrowsAsync<StepFailureException>(() => steps.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["a", null!]), TestContext.Current.CancellationToken)).ConfigureAwait(true);
		Assert.Equal("[NT:Unsupported] At least one command must be supplied.", empty.Message);
		Assert.Equal("[NT:Unsupported] A command must not be null.", nullElement.Message);
		Assert.True(NetTillerFailure.IsNonRetriable(empty) && NetTillerFailure.IsNonRetriable(nullElement));
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["a", "b", "c"]), TestContext.Current.CancellationToken)).ConfigureAwait(true);
		Assert.StartsWith("[NT:Unsupported]", failure.Message, StringComparison.Ordinal);
		Assert.Empty(client.Commands);
	}

	#endregion
}
