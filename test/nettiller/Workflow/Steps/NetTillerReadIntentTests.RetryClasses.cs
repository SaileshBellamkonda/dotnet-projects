// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;
using System.Text.RegularExpressions;

using GoldBull.NetTiller.Workflow.Steps.Internal;

using Microsoft.Extensions.Options;

namespace GoldBull.NetTiller.Workflow.Steps;

public sealed partial class NetTillerReadIntentTests
{
	/// <summary>
	/// Verifies, for every outcome that a command step can put on a result or raise, its code and whether a retry policy repeats it: for a command that may change the device (the default, and any value that is not the declaration of a read) and for a declared read.
	/// </summary>
	/// <param name="outcome">The outcome, a name of <see cref="_retryClasses"/>.</param>
	/// <param name="intent">The intent of the request.</param>
	/// <param name="batch">Whether the command is sent in a batch.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[MemberData(nameof(RetryClassCases))]
	public async Task SendCommandV2Async_GivesEachOutcomeItsCodeAndItsRetryClass(string outcome, DeviceCommandIntent intent, bool batch)
	{
		// Arrange
		(_, string changeCode, bool changeRepeated, string readCode, bool readRepeated) = Assert.Single(_retryClasses, row => row.Outcome == outcome);
		(string code, bool repeated) = intent == DeviceCommandIntent.ReadOnly ? (readCode, readRepeated) : (changeCode, changeRepeated);

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => RunOutcomeAsync(outcome, intent, batch, raise: true)).ConfigureAwait(true);

		// Assert
		Assert.True(NetTillerFailure.TryGetCode(failure, out string? raised));
		Assert.Equal(code, raised);
		Assert.Equal(repeated, !NetTillerFailure.IsNonRetriable(failure));
		Assert.NotNull(failure.FailureDetails);
		Assert.Equal(repeated, !failure.FailureDetails.IsNonRetriable);

		if (_returnedOutcomes.Contains(outcome))
		{
			DeviceCommandResultV2 result = await RunOutcomeAsync(outcome, intent, batch, raise: false).ConfigureAwait(true);
			Assert.Equal(code, result.ErrorCode);
			Assert.Equal(repeated, result.IsRetriable);
		}
		else
		{
			// Every other outcome is raised, with the same code, whether or not the request asks for failures to be raised.
			StepFailureException unasked = await Assert.ThrowsAsync<StepFailureException>(() => RunOutcomeAsync(outcome, intent, batch, raise: false)).ConfigureAwait(true);
			Assert.True(NetTillerFailure.TryGetCode(unasked, out string? same));
			Assert.Equal(code, same);
		}
	}

	/// <summary>
	/// Verifies what the failure data of a command that may change the device says when the code is the one that is not repeated: the category and the impact are those of the failure, and the retry flag follows the code.
	/// </summary>
	/// <param name="limit">Whether the step limit ends the operation, else an exception that nothing classifies.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task RunAsync_ForCommandsThatMayChange_KeepsTheCategoryAndTheImpactOfTheFailure(bool limit)
	{
		// Arrange
		NetTillerStepExecutor executor = ShortLimitExecutor();
		NetTillerFailureInfo? seen = null;

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => executor.RunAsync<int>(
			NetTillerOperations.COMMAND_SEND,
			"cisco_ios",
			async token =>
			{
				if (!limit)
				{
					throw new InvalidOperationException("Odd.");
				}

				await Task.Delay(Timeout.InfiniteTimeSpan, token).ConfigureAwait(false);
				return 0;
			},
			TestContext.Current.CancellationToken,
			rollbackFor: info =>
			{
				seen = info;
				return NetTillerRollbackOutcome.NotNeeded;
			},
			commandMayChange: true)).ConfigureAwait(true);

		// Assert
		Assert.NotNull(seen);
		Assert.Equal(limit ? "TimeoutAfterChange" : "UnknownAfterChange", seen.Code);
		Assert.Equal(limit ? DeviceFailureKind.StepTimeout : DeviceFailureKind.Unknown, seen.Kind);
		Assert.Equal(DeviceStateImpact.Unknown, seen.Impact);
		Assert.False(seen.IsRetriable);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
	}

	/// <summary>
	/// Verifies that a send that ignores its token is abandoned and is not one to repeat, because it may still be running: a repeat would send the command beside it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandV2Async_WhenTheSendIsAbandonedAndStillRunning_IsNotRepeated()
	{
		// Arrange
		TaskCompletionSource<CommandResult> reply = new(TaskCreationOptions.RunContinuationsAsynchronously);
		FakeNetTillerClient client = new() { OnSendCommand = (_, _, _) => reply.Task };
		NetTillerCommandSteps commands = new(client, new ClientDeviceRunner(client), ShortLimitExecutor(), parser: null);

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => commands.SendCommandV2Async(new DeviceCommandRequestV2("clear counters"), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.False(reply.Task.IsCompleted);
		Assert.StartsWith("[NT:TimeoutAfterChange] ", failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
		_ = Assert.Single(client.Commands);
	}

	/// <summary>
	/// Verifies that the steps of the same class that send no command of the caller keep their timeout at the step limit: a probe and a detection still return a result that says it can be repeated.
	/// </summary>
	/// <param name="detect">Whether the step detects the device type instead of probing the connection.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ProbeAndDetect_AtTheStepLimit_StillReturnATimeoutThatCanBeRepeated(bool detect)
	{
		// Arrange
		FakeNetTillerClient client = new()
		{
			OnTestConnection = static _ => new TaskCompletionSource<DeviceProbeResult>().Task,
			OnDetectDeviceType = static _ => new TaskCompletionSource<DeviceTypeDetectionResult>().Task,
		};
		NetTillerCommandSteps commands = new(client, new ClientDeviceRunner(client), ShortLimitExecutor(), parser: null);

		// Act
		string? code;
		bool? retriable;
		if (detect)
		{
			DeviceDetectResultV2 detected = await commands.DetectDeviceTypeV2Async(new DeviceDetectRequestV2(), TestContext.Current.CancellationToken).ConfigureAwait(true);
			(code, retriable) = (detected.ErrorCode, detected.IsRetriable);
		}
		else
		{
			DeviceProbeResultV2 probed = await commands.TestConnectionV2Async(new DeviceProbeRequestV2(), TestContext.Current.CancellationToken).ConfigureAwait(true);
			(code, retriable) = (probed.ErrorCode, probed.IsRetriable);
		}

		// Assert
		Assert.Equal("Timeout", code);
		Assert.True(retriable);
	}

	/// <summary>
	/// Verifies that a configuration read at the step limit keeps its timeout, which a retry policy repeats.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task GetConfigV2Async_AtTheStepLimit_KeepsTheTimeoutThatIsRepeated()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnGetConfig = static (_, _) => new TaskCompletionSource<string>().Task };
		NetTillerConfigSteps configs = new(client, new ClientDeviceRunner(client), ShortLimitExecutor());

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => configs.GetConfigV2Async(new DeviceGetConfigRequestV2(), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Timeout] ", failure.Message, StringComparison.Ordinal);
		Assert.False(NetTillerFailure.IsNonRetriable(failure));
	}

	/// <summary>
	/// Verifies a batch whose connection fails after one command was answered and before the next one is written: the library marks the failure by what the batch had already sent.
	/// </summary>
	/// <param name="intent">The intent of the request.</param>
	/// <param name="code">The code of the failure.</param>
	/// <param name="retriable">Whether a retry policy repeats it.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(DeviceCommandIntent.ReadOnly, "[NT:ConnectFailed] ", true)]
	[InlineData(DeviceCommandIntent.MayChange, "[NT:ConnectionLostAfterChange] ", false)]
	public async Task SendCommandsV2Async_WhenTheConnectionFailsBeforeTheNextCommandIsWritten_RepeatsByWhatWasSent(DeviceCommandIntent intent, string code, bool retriable)
	{
		// Arrange: the first command is answered, and the write that finds the prompt for the second one fails.
		bool answered = false;
		Rig rig = Build((_, data) =>
		{
			if (answered && data == "\n")
			{
				throw new DeviceConnectionException("The connection was lost.");
			}

			answered |= data == "show clock\n";
			return null;
		});
		NetTillerCommandSteps commands = new(rig.Client, new SessionDeviceRunner(rig.Client), TestHarness.Executor(coreOptions: rig.Core), parser: null);

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => commands.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["show clock", "show version"]) { Intent = intent }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith(code, failure.Message, StringComparison.Ordinal);
		Assert.Equal(retriable, !NetTillerFailure.IsNonRetriable(failure));
		Assert.Contains("show clock\n", rig.Written);
		Assert.DoesNotContain("show version\n", rig.Written);
	}

	/// <summary>
	/// Verifies a plain failure of the library after a command was sent (a transcript that cannot be kept): its code says nothing about the device, so it follows the intent.
	/// </summary>
	/// <param name="intent">The intent of the request.</param>
	/// <param name="batch">Whether the command is sent in a batch.</param>
	/// <param name="code">The code of the failure.</param>
	/// <param name="retriable">Whether a retry policy repeats it.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(DeviceCommandIntent.ReadOnly, false, "[NT:Unknown] ", true)]
	[InlineData(DeviceCommandIntent.ReadOnly, true, "[NT:Unknown] ", true)]
	[InlineData(DeviceCommandIntent.MayChange, false, "[NT:UnknownAfterChange] ", false)]
	[InlineData(DeviceCommandIntent.MayChange, true, "[NT:UnknownAfterChange] ", false)]
	public async Task SendCommandV2Async_WhenTheTranscriptFailsOnTheReply_FollowsTheIntent(DeviceCommandIntent intent, bool batch, string code, bool retriable)
	{
		// Arrange
		Rig rig = Build(static (_, _) => null, static services => services.AddSingleton<ISessionTranscriptSink>(new FailingTranscriptSink("12:00:00 UTC")));
		NetTillerCommandSteps commands = new(rig.Client, new SessionDeviceRunner(rig.Client), TestHarness.Executor(coreOptions: rig.Core), parser: null);

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => batch
			? (Task)commands.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["show clock"]) { Intent = intent }, TestContext.Current.CancellationToken)
			: commands.SendCommandV2Async(new DeviceCommandRequestV2("show clock") { Intent = intent }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith(code, failure.Message, StringComparison.Ordinal);
		Assert.Equal(retriable, !NetTillerFailure.IsNonRetriable(failure));
		Assert.Contains("show clock\n", rig.Written);
	}

	/// <summary>
	/// Verifies that a parser of the host that times out over a real session, where the batch runs it inside the session, is not repeated for a command that may change the device.
	/// </summary>
	/// <param name="batch">Whether the command is sent in a batch.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendCommandV2Async_WhenTheParserTimesOutOverARealSession_IsNotRepeated(bool batch)
	{
		// Arrange
		Rig rig = Build(static (_, _) => null);
		FakeCliOutputParser parser = new(static (_, _, _, _) => throw new TimeoutException("The parser gave up."));
		NetTillerCommandSteps commands = new(rig.Client, new SessionDeviceRunner(rig.Client), TestHarness.Executor(coreOptions: rig.Core), parser);

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => batch
			? (Task)commands.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["show clock"]) { Options = DeviceCommandOptions.ParseOutput }, TestContext.Current.CancellationToken)
			: commands.SendCommandV2Async(new DeviceCommandRequestV2("show clock") { Options = DeviceCommandOptions.ParseOutput }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:TimeoutAfterChange] ", failure.Message, StringComparison.Ordinal);
		_ = Assert.Single(parser.Calls);
	}

	/// <summary>
	/// Verifies the fact that the codes above rest on: with the defaults, waiting for a session and connecting end well before the step limit, so a connect that is too slow stays the library's timeout, which is repeated.
	/// </summary>
	[Fact]
	public void TheDefaultStepLimit_IsAboveTheDefaultTimeToGetASessionAndConnect()
	{
		// Arrange
		NetTillerStepOptions step = new();
		NetTillerOptions core = new();

		// Act
		TimeSpan beforeAnyCommand = core.SessionAcquireTimeout + core.ConnectionTimeout;

		// Assert
		Assert.Equal(TimeSpan.FromMinutes(5), step.StepTimeout);
		Assert.Equal(TimeSpan.FromSeconds(60), beforeAnyCommand);
		Assert.Equal(TimeSpan.FromSeconds(30), core.ConnectionTimeout);
	}

	/// <summary>
	/// Verifies that the matrix names every code: a code that is added has to be given a row, or be listed as one that no command step reports.
	/// </summary>
	[Fact]
	public void TheRetryClassMatrix_NamesEveryCodeThatACommandReports()
	{
		// Arrange
		string[] defined = [.. typeof(DeviceErrorCodes)
			.GetFields(BindingFlags.Public | BindingFlags.Static)
			.Where(static field => field.IsLiteral)
			.Select(static field => (string)field.GetRawConstantValue()!)
			.Order(StringComparer.Ordinal)];

		// Codes of configuration changes, file transfers and verifications, and the two that no producer raises yet.
		string[] notFromACommand = ["AuthorizationDenied", "CommitOutcomeUnknown", "ProtocolError", "TransferFailed", "VerifyFailed"];

		// Act
		string[] named = [.. _retryClasses.SelectMany(static row => (string[])[row.ChangeCode, row.ReadCode]).Concat(notFromACommand).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(defined, named);
	}

	/// <summary>
	/// Gets every outcome under both intents and a value that is neither, alone and in a batch.
	/// </summary>
	/// <returns>The cases.</returns>
	public static TheoryData<string, DeviceCommandIntent, bool> RetryClassCases()
	{
		TheoryData<string, DeviceCommandIntent, bool> cases = [];
		DeviceCommandIntent[] intents = [DeviceCommandIntent.MayChange, DeviceCommandIntent.ReadOnly, (DeviceCommandIntent)2];
		foreach (string outcome in _retryClasses.Select(static row => row.Outcome))
		{
			foreach (DeviceCommandIntent intent in intents)
			{
				cases.Add(outcome, intent, false);
				cases.Add(outcome, intent, true);
			}
		}

		return cases;
	}
}
