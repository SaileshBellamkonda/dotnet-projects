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
public sealed partial class NetTillerReadIntentTests : IDisposable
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
}
