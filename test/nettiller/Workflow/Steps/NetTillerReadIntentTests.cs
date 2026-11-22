// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;
using System.Text.RegularExpressions;

using GoldBull.NetTiller.Workflow.Steps.Internal;

using Microsoft.Extensions.Options;

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// Tests of the read intent of the command steps and of the guard read of a configuration send: the declaration changes only whether a failure after a command was sent can be retried.
/// </summary>
/// <remarks>
/// The tests that judge a failure run over a real client (<c>AddNetTiller</c>, the SSH-like protocol, a scripted Cisco IOS device) and the real <see cref="SessionDeviceRunner"/>, because the library, not the step, decides what a failure after a command says.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerReadIntentTests : IDisposable
{
	private const string OWNER = "GoldBull.NetTiller.Workflow.Steps.Tests";

	private static readonly DeviceConfigGuardV2 _guard = new("show clock", SkipIfMatches: "never-matches");

	// Every outcome that a command step can put on a result or raise: its name, then the code and whether a retry policy repeats it, first for a command that may change the device and then for a declared read.
	private static readonly (string Outcome, string ChangeCode, bool ChangeRepeated, string ReadCode, bool ReadRepeated)[] _retryClasses =
	[
		// Found by the step itself, in the reply to a command that was sent.
		("error-pattern", "CommandRejected", false, "CommandRejected", false),
		("no-parser", "TemplateNotFound", false, "TemplateNotFound", false),
		("no-template", "TemplateNotFound", false, "TemplateNotFound", false),
		("parse-failed", "ParseFailedAfterChange", false, "ParseFailed", true),
		("parse-status-unknown", "ParseFailedAfterChange", false, "ParseFailed", true),

		// Refused by the step before anything is sent.
		("bad-pattern", "Unsupported", false, "Unsupported", false),

		// Worded by the library by what it was told about the command.
		("no-reply", "TimeoutAfterChange", false, "Timeout", true),
		("channel-closed", "ReadIncomplete", false, "ReadFailed", true),
		("write-lost", "ConnectionLostAfterChange", false, "ConnectFailed", true),
		("prompt-lost", "PromptLostAfterChange", false, "PromptNotFound", true),
		("pattern-timeout", "PatternTimeout", false, "ReadFailed", true),

		// Judged by the type of the failure, whatever the intent.
		("auth", "AuthFailed", false, "AuthFailed", false),
		("enable", "AuthFailed", false, "AuthFailed", false),
		("mode", "ConfigRejected", false, "ConfigRejected", false),
		("host-key", "HostKeyRejected", false, "HostKeyRejected", false),
		("unsupported", "Unsupported", false, "Unsupported", false),
		("output-limit", "OutputLimitExceeded", false, "OutputLimitExceeded", false),
		("busy", "DeviceBusy", true, "DeviceBusy", true),
		("lease-store", "LeaseStoreUnavailable", true, "LeaseStoreUnavailable", true),

		// They say nothing about what was sent: the step's own limit (also on a body that never lets go) and a failure that is a timeout or unknown. Not repeated for a command that may change the device.
		("step-timeout", "TimeoutAfterChange", false, "Timeout", true),
		("step-abandoned", "TimeoutAfterChange", false, "Timeout", true),
		("parser-throws", "UnknownAfterChange", false, "Unknown", true),
		("parser-times-out", "TimeoutAfterChange", false, "Timeout", true),
		("parser-cancels", "TimeoutAfterChange", false, "Timeout", true),
		("library-unclassified", "UnknownAfterChange", false, "Unknown", true),

		// The library says that these can be repeated, or that the device was not touched.
		("library-connect-timeout", "Timeout", true, "Timeout", true),
		("library-unclassified-repeatable", "Unknown", true, "Unknown", true),
		("library-unclassified-untouched", "Unknown", true, "Unknown", true),
	];

	// The outcomes that a result can carry; every other one only raises.
	private static readonly string[] _returnedOutcomes = ["error-pattern", "no-parser", "no-template", "parse-failed", "parse-status-unknown"];

	private readonly ManualTimeProvider _time = new();

	private readonly List<ServiceProvider> _providers = [];

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}
	}

	/// <summary>
	/// Verifies that the intent of a single command reaches the session, and that a value that is not the declaration of a read stays a command that may change the device.
	/// </summary>
	/// <param name="intent">The intent of the request.</param>
	/// <param name="expected">The intent that the library is given.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(DeviceCommandIntent.MayChange, CommandIntent.MayChange)]
	[InlineData(DeviceCommandIntent.ReadOnly, CommandIntent.ReadOnly)]
	[InlineData((DeviceCommandIntent)2, CommandIntent.MayChange)]
	public async Task SendCommandV2Async_PassesTheIntentToTheLibrary(DeviceCommandIntent intent, CommandIntent expected)
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerCommandSteps commands = new(client, new ClientDeviceRunner(client), TestHarness.Executor(), parser: null);

		// Act
		_ = await commands.SendCommandV2Async(new DeviceCommandRequestV2("show clock") { Intent = intent }, TestContext.Current.CancellationToken).ConfigureAwait(true);
		_ = await commands.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["show clock", "show version"]) { Intent = intent }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal([expected, expected, expected], client.Commands.Select(static call => call.Options!.Intent));
	}

	/// <summary>
	/// Verifies that the guard read of a configuration send is declared as a read to the library, whatever the request says.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigV2Async_DeclaresTheGuardReadAsARead()
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerConfigSteps configs = new(client, new ClientDeviceRunner(client), TestHarness.Executor());

		// Act
		_ = await configs.SendConfigV2Async(new DeviceConfigRequestV2(["ntp server 10.0.0.1"]) { Guard = _guard }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(CommandIntent.ReadOnly, Assert.Single(client.Commands).Options!.Intent);
		_ = Assert.Single(client.Configs);
	}

	/// <summary>
	/// Verifies what a channel that closes after a command says: a command declared as reading is an ordinary read failure that a retry policy repeats, and any other command is not.
	/// </summary>
	/// <param name="intent">The intent of the request.</param>
	/// <param name="batch">Whether the command is sent in a batch.</param>
	/// <param name="code">The code of the failure.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(DeviceCommandIntent.ReadOnly, false, "[NT:ReadFailed] ")]
	[InlineData(DeviceCommandIntent.ReadOnly, true, "[NT:ReadFailed] ")]
	[InlineData(DeviceCommandIntent.MayChange, false, "[NT:ReadIncomplete] ")]
	[InlineData(DeviceCommandIntent.MayChange, true, "[NT:ReadIncomplete] ")]
	public async Task SendCommandV2Async_WhenTheChannelClosesAfterTheCommand_ReportsByTheIntent(DeviceCommandIntent intent, bool batch, string code)
	{
		// Arrange
		Rig rig = Build(static (transport, data) =>
		{
			if (data != "show clock\n")
			{
				return null;
			}

			transport.Close();
			return [];
		});
		NetTillerCommandSteps commands = new(rig.Client, new SessionDeviceRunner(rig.Client), TestHarness.Executor(coreOptions: rig.Core), parser: null);

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => batch
			? (Task)commands.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["show clock"]) { Intent = intent }, TestContext.Current.CancellationToken)
			: commands.SendCommandV2Async(new DeviceCommandRequestV2("show clock") { Intent = intent }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith(code, failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a channel that closes on the guard read of a push is a read failure that a retry policy repeats, with no line of the change written.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigV2Async_WhenTheChannelClosesOnTheGuardRead_IsARetriableReadFailureAndNothingIsApplied()
	{
		// Arrange
		Rig rig = Build(static (transport, data) =>
		{
			if (data != "show clock\n")
			{
				return null;
			}

			transport.Close();
			return [];
		});
		NetTillerConfigSteps configs = new(rig.Client, new SessionDeviceRunner(rig.Client), TestHarness.Executor(coreOptions: rig.Core));

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => configs.SendConfigV2Async(new DeviceConfigRequestV2(["ntp server 10.0.0.1"]) { Guard = _guard }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:ReadFailed] ", failure.Message, StringComparison.Ordinal);
		Assert.False(NetTillerFailure.IsNonRetriable(failure));
		Assert.DoesNotContain("configure terminal\n", rig.Written);
	}

	/// <summary>
	/// Verifies that a failure before the first line, after a guard read that passed, is still one before anything changed: the guard read is not counted as a change.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigV2Async_AFailureBeforeTheFirstLineAfterTheGuard_IsNotOneAfterAChange()
	{
		// Arrange
		Rig rig = Build(static (_, data) => data == "configure terminal\n" ? throw new DeviceConnectionException("The connection was lost.") : null);
		CapturingRunner runner = new(new SessionDeviceRunner(rig.Client));
		NetTillerConfigSteps configs = new(rig.Client, runner, TestHarness.Executor(coreOptions: rig.Core));

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => configs.SendConfigV2Async(new DeviceConfigRequestV2(["ntp server 10.0.0.1"]) { Guard = _guard }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:ConnectFailed] ", failure.Message, StringComparison.Ordinal);
		Assert.Contains("show clock\n", rig.Written);
		Assert.True(Assert.IsType<DeviceConnectionException>(runner.Failure).IsRetriable);
	}

	/// <summary>
	/// Verifies what a reply that never comes says: a command declared as reading is a timeout that a retry policy repeats, and any other command is a timeout after a change, which it does not.
	/// </summary>
	/// <param name="intent">The intent of the request.</param>
	/// <param name="code">The code of the failure.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(DeviceCommandIntent.ReadOnly, "[NT:Timeout] ")]
	[InlineData(DeviceCommandIntent.MayChange, "[NT:TimeoutAfterChange] ")]
	public async Task SendCommandV2Async_WhenTheReplyNeverComes_ReportsByTheIntent(DeviceCommandIntent intent, string code)
	{
		// Arrange
		Rig rig = Build(static (_, data) => data == "show clock\n" ? [new ScriptChunk("show clock\r\n")] : null);
		NetTillerCommandSteps commands = new(rig.Client, new SessionDeviceRunner(rig.Client), TestHarness.Executor(coreOptions: rig.Core), parser: null);

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => commands.SendCommandV2Async(new DeviceCommandRequestV2("show clock") { Intent = intent }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith(code, failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the codes of a configuration send around its first line: a reply that never comes and a write that fails once a line was sent are failures after a change, and a mode that is never entered is a plain timeout.
	/// </summary>
	/// <param name="silent">The line of the send whose reply never comes, or <see langword="null"/>.</param>
	/// <param name="lost">The line of the send whose write fails, or <see langword="null"/>.</param>
	/// <param name="code">The code of the failure.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("ntp server 10.0.0.1", null, "[NT:TimeoutAfterChange] ")]
	[InlineData(null, "ntp server 10.0.0.2", "[NT:ConnectionLostAfterChange] ")]
	[InlineData("configure terminal", null, "[NT:Timeout] ")]
	public async Task SendConfigV2Async_ReportsATimeoutOrALostConnectionByWhatWasSent(string? silent, string? lost, string code)
	{
		// Arrange
		Rig rig = Build((_, data) =>
		{
			string line = data.TrimEnd('\n');
			if (line == lost)
			{
				throw new DeviceConnectionException("The connection was lost.");
			}

			return line == silent ? [new ScriptChunk(line + "\r\n")] : null;
		});
		NetTillerConfigSteps configs = new(rig.Client, new SessionDeviceRunner(rig.Client), TestHarness.Executor(coreOptions: rig.Core));

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => configs.SendConfigV2Async(new DeviceConfigRequestV2(["ntp server 10.0.0.1", "ntp server 10.0.0.2"]), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith(code, failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a save whose reply never comes, once the save command was sent, is a timeout after a change.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SaveConfigV2Async_WhenTheSaveNeverAnswers_IsATimeoutAfterAChange()
	{
		// Arrange
		Rig rig = Build(static (_, data) => data.StartsWith("write", StringComparison.Ordinal) || data.StartsWith("copy ", StringComparison.Ordinal) ? [new ScriptChunk(data.TrimEnd('\n') + "\r\n")] : null);
		NetTillerConfigSteps configs = new(rig.Client, new SessionDeviceRunner(rig.Client), TestHarness.Executor(coreOptions: rig.Core));

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => configs.SaveConfigV2Async(new DeviceConfigSaveRequestV2(), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:TimeoutAfterChange] ", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a batch whose reply holds output but never reaches the prompt is a timeout and never a result, whatever it declares; only the declared read is one that a retry policy repeats.
	/// </summary>
	/// <param name="intent">The intent of the request.</param>
	/// <param name="code">The code of the failure.</param>
	/// <param name="retriable">Whether a retry policy repeats it.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(DeviceCommandIntent.ReadOnly, "[NT:Timeout] ", true)]
	[InlineData(DeviceCommandIntent.MayChange, "[NT:TimeoutAfterChange] ", false)]
	public async Task SendCommandsV2Async_WhenTheReplyStopsBeforeThePrompt_IsNeverASuccess(DeviceCommandIntent intent, string code, bool retriable)
	{
		// Arrange
		Rig rig = Build(static (_, data) => data == "show clock\n" ? [new ScriptChunk("show clock\r\n12:00:00 UTC\r\n")] : null);
		NetTillerCommandSteps commands = new(rig.Client, new SessionDeviceRunner(rig.Client), TestHarness.Executor(coreOptions: rig.Core), parser: null);

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => commands.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["show clock"]) { Intent = intent }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith(code, failure.Message, StringComparison.Ordinal);
		Assert.Equal(retriable, !NetTillerFailure.IsNonRetriable(failure));
	}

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

		// Codes of configuration changes, file transfers and verifications.
		string[] notFromACommand = ["CommitOutcomeUnknown", "TransferFailed", "VerifyFailed"];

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

	private async Task<DeviceCommandResultV2> RunOutcomeAsync(string outcome, DeviceCommandIntent intent, bool batch, bool raise)
	{
		DeviceCommandOptions options = (outcome == "error-pattern" ? DeviceCommandOptions.None : DeviceCommandOptions.ParseOutput) | (raise ? DeviceCommandOptions.OnErrorRaiseException : DeviceCommandOptions.None);
		string? errorPattern = outcome switch { "error-pattern" => "12:00", "bad-pattern" => "(", _ => null };
		NetTillerCommandSteps commands = CommandsFor(outcome);
		if (!batch)
		{
			return await commands.SendCommandV2Async(new DeviceCommandRequestV2("show clock") { Options = options, ErrorPattern = errorPattern, Intent = intent }, TestContext.Current.CancellationToken).ConfigureAwait(true);
		}

		DeviceCommandBatchResultV2 results = await commands.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["show clock"]) { Options = options, ErrorPattern = errorPattern, Intent = intent }, TestContext.Current.CancellationToken).ConfigureAwait(true);
		return Assert.Single(results.Results);
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The providers that the rig builds are disposed with the test.")]
	private NetTillerCommandSteps CommandsFor(string outcome)
	{
		// A failure that the library words by the intent it is given: a real session over a scripted device.
		if (outcome is "no-reply" or "channel-closed" or "write-lost")
		{
			Rig rig = Build((transport, data) =>
			{
				if (data != "show clock\n")
				{
					return null;
				}

				if (outcome == "write-lost")
				{
					throw new DeviceConnectionException("The connection was lost.");
				}

				if (outcome == "channel-closed")
				{
					transport.Close();
					return [];
				}

				return [new ScriptChunk("show clock\r\n")];
			});
			return new NetTillerCommandSteps(rig.Client, new SessionDeviceRunner(rig.Client), TestHarness.Executor(coreOptions: rig.Core), parser: null);
		}

		FakeNetTillerClient client = new();
		client.OnSendCommand = (_, command, sent) => outcome switch
		{
			"step-timeout" => NeverAnswersAsync(client, command),
			"step-abandoned" => new TaskCompletionSource<CommandResult>().Task,
			"library-unclassified" => throw new NetTillerException("Failed."),
			"library-unclassified-repeatable" => throw new NetTillerException("Failed.") { IsRetriable = true },
			"library-unclassified-untouched" => throw new NetTillerException("Failed.") { DeviceStateImpact = DeviceStateImpact.None },
			"library-connect-timeout" => throw new DeviceConnectTimeoutException("Too slow."),

			// What the library reports for these depends on the intent it is given: not retriable once a command that may change the device was sent.
			"prompt-lost" => throw (sent!.Intent == CommandIntent.ReadOnly ? new DevicePromptNotFoundException("No prompt.") : new DevicePromptNotFoundException("No prompt.") { IsRetriable = false, DeviceStateImpact = DeviceStateImpact.Unknown }),
			"pattern-timeout" => throw new DeviceReadException("A pattern timed out.", new RegexMatchTimeoutException()) { IsRetriable = sent!.Intent == CommandIntent.ReadOnly },
			"auth" => throw new DeviceAuthenticationException("Refused."),
			"enable" => throw new DeviceModeException("Enable failed.") { Kind = DeviceModeKind.Enable },
			"mode" => throw new DeviceModeException("The mode was not entered.") { Kind = DeviceModeKind.Config },
			"host-key" => throw new DeviceHostKeyException("Not trusted."),
			"unsupported" => throw new DeviceUnsupportedException("Refused."),
			"output-limit" => throw new DeviceOutputLimitExceededException("Too much output."),
			"busy" => throw new DeviceBusyException("No slot."),
			"lease-store" => throw new DeviceLeaseStoreException("No lease."),
			_ => Task.FromResult(new CommandResult { Command = command, Output = "12:00:00 UTC" }),
		};
		ICliOutputParser? parser = outcome switch
		{
			"no-parser" => null,
			"no-template" => Answers(ParseStatus.TemplateNotFound),
			"parse-failed" => Answers(ParseStatus.Failed),
			"parse-status-unknown" => Answers((ParseStatus)99),
			"parser-throws" => new FakeCliOutputParser(static (_, _, _, _) => throw new InvalidOperationException("The parser failed.")),
			"parser-times-out" => new FakeCliOutputParser(static (_, _, _, _) => throw new TimeoutException("The parser gave up.")),
			"parser-cancels" => new FakeCliOutputParser(static (_, _, _, _) => throw new OperationCanceledException("The parser stopped.")),
			_ => Answers(ParseStatus.Empty),
		};
		NetTillerStepExecutor executor = outcome is "step-timeout" or "step-abandoned" ? ShortLimitExecutor() : TestHarness.Executor();
		return new NetTillerCommandSteps(client, new ClientDeviceRunner(client), executor, parser);

		static FakeCliOutputParser Answers(ParseStatus status) => new((_, _, _, _) => new ParseOutcome(status, [], status == ParseStatus.Empty ? null : "The parser said no."));
	}

	private static async Task<CommandResult> NeverAnswersAsync(FakeNetTillerClient client, string command)
	{
		await Task.Delay(Timeout.InfiniteTimeSpan, client.LastCommandToken).ConfigureAwait(false);
		return new CommandResult { Command = command, Output = string.Empty };
	}

	// A step limit and a grace for a body that does not let go that are both short.
	private static NetTillerStepExecutor ShortLimitExecutor() => TestHarness.Executor(
		TestHarness.StepOptions(static o => o.StepTimeout = TimeSpan.FromMilliseconds(100)),
		TestHarness.CoreOptions(static o => o.SessionCloseTimeout = TimeSpan.FromMilliseconds(100)));

	private Rig Build(Func<ScriptedDeviceTransport, string, IReadOnlyList<ScriptChunk>?> intercept, Action<IServiceCollection>? register = null)
	{
		NetTillerOptions core = TestHarness.CoreOptions(
			static options =>
			{
				options.PrivilegedModeSecret = null;
				options.MaxConcurrentSessionsPerDevice = 1;
				options.SessionAcquireTimeout = TimeSpan.Zero;
			});
		CiscoIosScript device = new("router", startPrivileged: true);
		device.ShowOutputs["show clock"] = ["12:00:00 UTC"];
		InterceptingFactory transports = new(_time, device, intercept);
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_time);
		_ = services.AddSingleton<IOptions<NetTillerOptions>>(Options.Create(core));
		register?.Invoke(services);
		_ = services.AddNetTillerWithDefaultDrivers().UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), transports);
		ServiceProvider provider = services.BuildServiceProvider();
		_providers.Add(provider);
		return new Rig(core, provider.GetRequiredService<INetTillerClient>(), transports);
	}

	private sealed record Rig(NetTillerOptions Core, INetTillerClient Client, InterceptingFactory Transports)
	{
		public IEnumerable<string> Written => Transports.Transports.SelectMany(static transport => transport.Writes);
	}

	// A transcript that cannot keep the text that holds the marker.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The recorder of the session owns and disposes the transcript it opens.")]
	private sealed class FailingTranscriptSink(string marker) : ISessionTranscriptSink
	{
		public ValueTask<ISessionTranscript> OpenAsync(TranscriptSessionInfo session, CancellationToken cancellationToken = default)
			=> ValueTask.FromResult<ISessionTranscript>(new Transcript(marker));

		private sealed class Transcript(string marker) : ISessionTranscript
		{
			public ValueTask AppendAsync(TranscriptEntry entry, CancellationToken cancellationToken = default)
				=> entry.Text?.Contains(marker, StringComparison.Ordinal) == true ? throw new IOException("The disk is full.") : ValueTask.CompletedTask;

			public ValueTask DisposeAsync() => ValueTask.CompletedTask;
		}
	}

	private sealed class CapturingRunner(IDeviceRunner inner) : IDeviceRunner
	{
		public NetTillerException? Failure { get; private set; }

		public async Task<T> RunAsync<T>(DeviceTarget target, Func<IDeviceOperations, CancellationToken, Task<T>> operation, CancellationToken cancellationToken)
		{
			try
			{
				return await inner.RunAsync(target, operation, cancellationToken).ConfigureAwait(false);
			}
			catch (NetTillerException failure)
			{
				Failure = failure;
				throw;
			}
		}
	}

	private sealed class InterceptingFactory(ManualTimeProvider time, CiscoIosScript device, Func<ScriptedDeviceTransport, string, IReadOnlyList<ScriptChunk>?> intercept) : IDeviceTransportFactory
	{
		public List<ScriptedDeviceTransport> Transports { get; } = [];

		public string Name => TestProtocols.SSH;

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session that receives the transport owns and disposes it.")]
		public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default)
		{
			ScriptedDeviceTransport transport = device.Attach(time);
			Func<string, IReadOnlyList<ScriptChunk>?> inner = transport.Responder!;
			transport.Responder = data => intercept(transport, data) ?? inner(data);
			Transports.Add(transport);
			return ValueTask.FromResult<IDeviceTransport>(transport);
		}
	}
}
