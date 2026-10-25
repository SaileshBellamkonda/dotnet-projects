// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Activities.Internal;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Unit tests for <see cref="NetTillerCommandActivities"/> over a <see cref="FakeNetTillerClient"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerCommandActivitiesTests
{
	private static CommandResult Result(string command, string output, string? prompt = "r1#")
		=> new() { Command = command, Output = output, Prompt = prompt, Duration = TimeSpan.FromMilliseconds(120) };

	private static async Task<DurableTaskFailureException> ThrowsFailureAsync(Func<Task> action)
		=> await Assert.ThrowsAsync<DurableTaskFailureException>(action).ConfigureAwait(true);

	#region SendCommandV2Async

	/// <summary>
	/// Verifies that the request is mapped to a Core call against the configured target, and the result is mapped back.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_Success_MapsRequestAndResult()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendCommand = (_, command, _) => Task.FromResult(Result(command, "Cisco IOS Software")) };
		NetTillerCommandActivities activities = TestHarness.Commands(client);
		DeviceCommandRequestV2 request = new("show version") { ReadTimeout = TimeSpan.FromSeconds(30), ExpectPattern = "#$" };

		// Act
		DeviceCommandResultV2 result = await activities.SendCommandV2Async(request).ConfigureAwait(true);

		// Assert
		Assert.Equal("show version", result.Command);
		Assert.Equal("Cisco IOS Software", result.Output);
		Assert.Equal("r1#", result.Prompt);
		Assert.False(result.OutputTruncated);
		Assert.Null(result.Parsed);
		Assert.True(result.IsSuccess());
		Assert.Equal(TimeSpan.FromMilliseconds(120), result.Duration);

		(DeviceTarget target, string command, CommandOptions? options) = Assert.Single(client.Commands);
		Assert.Equal(TestHarness.HOST, target.Host);
		Assert.Null(target.Port);
		Assert.Null(target.DeviceType);
		Assert.Null(target.Credentials);
		Assert.Equal("show version", command);
		Assert.Equal(TimeSpan.FromSeconds(30), options!.ReadTimeout);
		Assert.Equal("#$", options.ReplyEndPattern);
		Assert.False(options.ParseOutput);
	}

	/// <summary>
	/// Verifies that an allowed override redirects the call.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_WithOverride_TargetsOverriddenDevice()
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerCommandActivities activities = TestHarness.Commands(client);

		// Act
		await activities.SendCommandV2Async(new DeviceCommandRequestV2("show clock", new DeviceConnectionOverrideV2("sw9", 2222, "arista_eos"))).ConfigureAwait(true);

		// Assert
		DeviceTarget target = Assert.Single(client.Commands).Target;
		Assert.Equal("sw9", target.Host);
		Assert.Equal(2222, target.Port);
		Assert.Equal("arista_eos", target.DeviceType);
	}

	/// <summary>
	/// Verifies that a disabled override fails before any device call.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_OverrideDisabled_FailsWithoutCallingClient()
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerCommandActivities activities = TestHarness.Commands(client, activityOptions: TestHarness.ActivityOptions(o => o.AllowRequestConnectionOverride = false));

		// Act
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => activities.SendCommandV2Async(new DeviceCommandRequestV2("show clock", new DeviceConnectionOverrideV2("sw9")))).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Unsupported]", failure.Message, StringComparison.Ordinal);
		Assert.Empty(client.Commands);
	}

	/// <summary>
	/// Verifies the argument guards.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_InvalidRequests_Throw()
	{
		// Arrange
		NetTillerCommandActivities activities = TestHarness.Commands(new FakeNetTillerClient());

		// Act and Assert
		await Assert.ThrowsAsync<ArgumentNullException>(() => activities.SendCommandV2Async(null!)).ConfigureAwait(true);
		DurableTaskFailureException blank = await Assert.ThrowsAsync<DurableTaskFailureException>(() => activities.SendCommandV2Async(new DeviceCommandRequestV2(" "))).ConfigureAwait(true);
		Assert.Equal("[NT:Unsupported] The command must not be blank.", blank.Message);
		Assert.True(NetTillerFailure.IsNonRetriable(blank));
	}

	/// <summary>
	/// Verifies that SkipOutput suppresses the raw output on success.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_SkipOutput_OmitsOutput()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendCommand = (_, command, _) => Task.FromResult(Result(command, "lots of output")) };
		NetTillerCommandActivities activities = TestHarness.Commands(client);

		// Act
		DeviceCommandResultV2 result = await activities.SendCommandV2Async(new DeviceCommandRequestV2("show tech") { Options = DeviceCommandOptions.SkipOutput }).ConfigureAwait(true);

		// Assert
		Assert.Null(result.Output);
		Assert.True(result.IsSuccess());
	}

	/// <summary>
	/// Verifies that an error pattern match is reported in the result, and that OnErrorReturnOutput re-enables the output only for that failure.
	/// </summary>
	[Theory]
	[InlineData(DeviceCommandOptions.SkipOutput, false)]
	[InlineData(DeviceCommandOptions.SkipOutput | DeviceCommandOptions.OnErrorReturnOutput, true)]
	[InlineData(DeviceCommandOptions.None, true)]
	public async Task SendCommandV2Async_ErrorPatternMatch_ReportsRejection(DeviceCommandOptions options, bool expectOutput)
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendCommand = (_, command, _) => Task.FromResult(Result(command, "% Invalid input detected")) };
		NetTillerCommandActivities activities = TestHarness.Commands(client);

		// Act
		DeviceCommandResultV2 result = await activities.SendCommandV2Async(new DeviceCommandRequestV2("bogus") { Options = options, ErrorPattern = "^%" }).ConfigureAwait(true);

		// Assert
		Assert.False(result.IsSuccess());
		Assert.Equal(DeviceErrorCodes.COMMAND_REJECTED, result.ErrorCode);
		Assert.Equal(expectOutput, result.Output is not null);
	}

	/// <summary>
	/// Verifies that OnErrorRaiseException turns a rejection into a failure with the rejection code.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_ErrorPatternMatchWithRaise_Throws()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendCommand = (_, command, _) => Task.FromResult(Result(command, "% Invalid input")) };
		NetTillerCommandActivities activities = TestHarness.Commands(client);

		// Act
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => activities.SendCommandV2Async(
			new DeviceCommandRequestV2("bogus") { Options = DeviceCommandOptions.OnErrorRaiseException, ErrorPattern = "^%" })).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:CommandRejected]", failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
	}

	/// <summary>
	/// Verifies that output that does not match the error pattern is a success.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_ErrorPatternNoMatch_Succeeds()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendCommand = (_, command, _) => Task.FromResult(Result(command, "all good")) };
		NetTillerCommandActivities activities = TestHarness.Commands(client);

		// Act
		DeviceCommandResultV2 result = await activities.SendCommandV2Async(new DeviceCommandRequestV2("show clock") { ErrorPattern = "^%", Options = DeviceCommandOptions.OnErrorRaiseException }).ConfigureAwait(true);

		// Assert
		Assert.True(result.IsSuccess());
		Assert.Equal("all good", result.Output);
	}

	/// <summary>
	/// Verifies that an invalid error pattern fails as unsupported.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_InvalidErrorPattern_FailsUnsupported()
	{
		// Arrange
		NetTillerCommandActivities activities = TestHarness.Commands(new FakeNetTillerClient());

		// Act
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => activities.SendCommandV2Async(new DeviceCommandRequestV2("x") { ErrorPattern = "(" })).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Unsupported]", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that output over the limit is truncated and flagged.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_LongOutput_IsTruncated()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendCommand = (_, command, _) => Task.FromResult(Result(command, new string('x', 50))) };
		NetTillerCommandActivities activities = TestHarness.Commands(client, activityOptions: TestHarness.ActivityOptions(o => o.MaxOutputLength = 10));

		// Act
		DeviceCommandResultV2 result = await activities.SendCommandV2Async(new DeviceCommandRequestV2("show tech")).ConfigureAwait(true);

		// Assert
		Assert.Equal(new string('x', 10), result.Output);
		Assert.True(result.OutputTruncated);
	}

	/// <summary>
	/// Verifies that configured secrets never reach the result, in the output or the prompt.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_ScrubsSecretsFromOutputAndPrompt()
	{
		// Arrange
		FakeNetTillerClient client = new()
		{
			OnSendCommand = (_, command, _) => Task.FromResult(Result(command, $"user=automation pass={TestHarness.PASSWORD} enable={TestHarness.ENABLE_SECRET}", prompt: $"{TestHarness.PASSWORD}#")),
		};
		NetTillerCommandActivities activities = TestHarness.Commands(client);

		// Act
		DeviceCommandResultV2 result = await activities.SendCommandV2Async(new DeviceCommandRequestV2("show run")).ConfigureAwait(true);

		// Assert
		Assert.Equal("user=automation pass=*** enable=***", result.Output);
		Assert.Equal("***#", result.Prompt);
	}

	/// <summary>
	/// Verifies that a Core failure becomes a coded failure with no inner exception and no secret in any text.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_CoreFailure_BecomesCodedFailure()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendCommand = (_, _, _) => throw new DeviceAuthenticationException($"rejected {TestHarness.PASSWORD}") };
		NetTillerCommandActivities activities = TestHarness.Commands(client);

		// Act
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => activities.SendCommandV2Async(new DeviceCommandRequestV2("show clock"))).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:AuthFailed] rejected ***", failure.Message);
		Assert.Null(failure.InnerException);
		Assert.DoesNotContain(TestHarness.PASSWORD, failure.ToString(), StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
	}

	#endregion

	#region Parsing

	private static ParseOutcome Parsed()
		=> new(ParseStatus.Parsed,
		[
			new ParsedRecord(
				new Dictionary<string, string> { ["HOSTNAME"] = "r1", ["LEAK"] = TestHarness.PASSWORD },
				new Dictionary<string, IReadOnlyList<string>> { ["IPS"] = ["10.0.0.1", TestHarness.ENABLE_SECRET] }),
		]);

	/// <summary>
	/// Verifies that parsing runs in the activity, receives the device type and template, and maps values with scrubbing.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_ParseOutput_MapsRecords()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendCommand = (_, command, _) => Task.FromResult(Result(command, "raw text")) };
		FakeCliOutputParser parser = new((_, _, _, _) => Parsed());
		NetTillerCommandActivities activities = TestHarness.Commands(client, parser);

		// Act
		DeviceCommandResultV2 result = await activities.SendCommandV2Async(new DeviceCommandRequestV2("show version") { Options = DeviceCommandOptions.ParseOutput, TemplateName = "t" }).ConfigureAwait(true);

		// Assert
		(string platform, string command, string output, string? template) = Assert.Single(parser.Calls);
		Assert.Equal("cisco_ios", platform);
		Assert.Equal("show version", command);
		Assert.Equal("raw text", output);
		Assert.Equal("t", template);
		Assert.Equal("raw text", result.Output);
		DeviceParsedRecordV2 record = Assert.Single(result.Parsed!);
		Assert.Equal("r1", record.Values["HOSTNAME"]);
		Assert.Equal("***", record.Values["LEAK"]);
		Assert.Equal(["10.0.0.1", "***"], record.ListValues["IPS"]);
		Assert.False(client.Commands.Single().Options!.ParseOutput);
	}

	/// <summary>
	/// Verifies that ReturnParsedOnly implies parsing and omits the raw output on success.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_ReturnParsedOnly_OmitsRawOutput()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendCommand = (_, command, _) => Task.FromResult(Result(command, "raw text")) };
		NetTillerCommandActivities activities = TestHarness.Commands(client, new FakeCliOutputParser((_, _, _, _) => Parsed()));

		// Act
		DeviceCommandResultV2 result = await activities.SendCommandV2Async(new DeviceCommandRequestV2("show version") { Options = DeviceCommandOptions.ReturnParsedOnly }).ConfigureAwait(true);

		// Assert
		Assert.Null(result.Output);
		Assert.NotNull(result.Parsed);
		Assert.True(result.IsSuccess());
	}

	/// <summary>
	/// Verifies that an empty but successful parse is not a failure and still omits the raw output under ReturnParsedOnly.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_EmptyParse_IsNotAFailure()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendCommand = (_, command, _) => Task.FromResult(Result(command, "no rows")) };
		FakeCliOutputParser parser = new((_, _, _, _) => new ParseOutcome(ParseStatus.Parsed, []));
		NetTillerCommandActivities activities = TestHarness.Commands(client, parser);

		// Act
		DeviceCommandResultV2 result = await activities.SendCommandV2Async(new DeviceCommandRequestV2("show x") { Options = DeviceCommandOptions.ReturnParsedOnly }).ConfigureAwait(true);

		// Assert
		Assert.True(result.IsSuccess());
		Assert.Empty(result.Parsed!);
		Assert.Null(result.Output);
	}

	/// <summary>
	/// Verifies that an empty parse succeeds with no record, raises nothing under OnErrorRaiseException, and omits the raw output under ReturnParsedOnly as a parse with records does.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_EmptyOutcome_SucceedsWithNoRecordAndRaisesNothing()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendCommand = (_, command, _) => Task.FromResult(Result(command, "no rows")) };
		FakeCliOutputParser parser = new((_, _, _, _) => new ParseOutcome(ParseStatus.Empty, []));
		NetTillerCommandActivities activities = TestHarness.Commands(client, parser);

		// Act
		DeviceCommandResultV2 result = await activities.SendCommandV2Async(new DeviceCommandRequestV2("show x") { Options = DeviceCommandOptions.ReturnParsedOnly | DeviceCommandOptions.OnErrorRaiseException }).ConfigureAwait(true);

		// Assert
		Assert.True(result.IsSuccess());
		Assert.Null(result.ErrorCode);
		Assert.Null(result.Error);
		Assert.NotNull(result.Parsed);
		Assert.Empty(result.Parsed);
		Assert.False(result.ParsedTruncated);
		Assert.Null(result.Output);
	}

	/// <summary>
	/// Verifies the failure codes for a missing template and a template that did not match, and that raw output is kept for diagnosis.
	/// </summary>
	[Theory]
	[InlineData(ParseStatus.TemplateNotFound, DeviceErrorCodes.TEMPLATE_NOT_FOUND)]
	[InlineData(ParseStatus.Failed, "ParseFailedAfterChange")]
	public async Task SendCommandV2Async_ParseFailure_ReportsCodeAndKeepsOutput(ParseStatus status, string expectedCode)
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendCommand = (_, command, _) => Task.FromResult(Result(command, "raw text")) };
		FakeCliOutputParser parser = new((_, _, _, _) => new ParseOutcome(status, [], "parser said no"));
		NetTillerCommandActivities activities = TestHarness.Commands(client, parser);

		// Act
		DeviceCommandResultV2 result = await activities.SendCommandV2Async(new DeviceCommandRequestV2("show x") { Options = DeviceCommandOptions.ReturnParsedOnly }).ConfigureAwait(true);

		// Assert
		Assert.Equal(expectedCode, result.ErrorCode);
		Assert.Equal("parser said no", result.Error);
		Assert.Null(result.Parsed);
		Assert.Equal("raw text", result.Output);
	}

	/// <summary>
	/// Verifies that a parse failure raises with OnErrorRaiseException, and that a missing template is non-retriable.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_ParseFailureWithRaise_Throws()
	{
		// Arrange
		FakeNetTillerClient client = new();
		FakeCliOutputParser parser = new((_, _, _, _) => new ParseOutcome(ParseStatus.TemplateNotFound, []));
		NetTillerCommandActivities activities = TestHarness.Commands(client, parser);

		// Act
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => activities.SendCommandV2Async(
			new DeviceCommandRequestV2("show x") { Options = DeviceCommandOptions.ParseOutput | DeviceCommandOptions.OnErrorRaiseException })).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:TemplateNotFound]", failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
	}

	/// <summary>
	/// Verifies that a missing parser reports a missing template.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_ParseWithoutParser_ReportsTemplateNotFound()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendCommand = (_, command, _) => Task.FromResult(Result(command, "raw")) };
		NetTillerCommandActivities activities = TestHarness.Commands(client, parser: null);

		// Act
		DeviceCommandResultV2 result = await activities.SendCommandV2Async(new DeviceCommandRequestV2("show x") { Options = DeviceCommandOptions.ParseOutput }).ConfigureAwait(true);

		// Assert
		Assert.Equal(DeviceErrorCodes.TEMPLATE_NOT_FOUND, result.ErrorCode);
		Assert.Equal("raw", result.Output);
	}

	/// <summary>
	/// Verifies that the parser is not consulted when parsing was not requested.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_NoParseRequested_DoesNotCallParser()
	{
		// Arrange
		FakeCliOutputParser parser = new((_, _, _, _) => Parsed());
		NetTillerCommandActivities activities = TestHarness.Commands(new FakeNetTillerClient(), parser);

		// Act
		await activities.SendCommandV2Async(new DeviceCommandRequestV2("show x")).ConfigureAwait(true);

		// Assert
		Assert.Empty(parser.Calls);
	}

	#endregion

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
		NetTillerCommandActivities activities = TestHarness.Commands(client);

		// Act
		DeviceCommandBatchResultV2 result = await activities.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["a", "b", "c"]) { ReadTimeout = TimeSpan.FromSeconds(9) }).ConfigureAwait(true);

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
		NetTillerCommandActivities activities = TestHarness.Commands(client);

		// Act
		DeviceCommandBatchResultV2 result = await activities.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["a", "b", "c"]) { ErrorPattern = "^%" }).ConfigureAwait(true);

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
		NetTillerCommandActivities activities = TestHarness.Commands(client);

		// Act
		DeviceCommandBatchResultV2 result = await activities.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["a", "b", "c"]) { ErrorPattern = "^%" }).ConfigureAwait(true);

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
		NetTillerCommandActivities activities = TestHarness.Commands(client);

		// Act
		DeviceCommandBatchResultV2 result = await activities.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["a", "b", "c"]) { ErrorPattern = "^%", StopOnError = false }).ConfigureAwait(true);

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
		NetTillerCommandActivities activities = TestHarness.Commands(client);

		// Act
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => activities.SendCommandsV2Async(
			new DeviceCommandBatchRequestV2(["a", "b", "c"]) { ErrorPattern = "^%", Options = DeviceCommandOptions.OnErrorRaiseException })).ConfigureAwait(true);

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
		NetTillerCommandActivities activities = TestHarness.Commands(client);

		// Act
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => activities.SendCommandsV2Async(
			new DeviceCommandBatchRequestV2(["a", "b", "c"]) { ErrorPattern = "^%", StopOnError = false, Options = DeviceCommandOptions.OnErrorRaiseException })).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:CommandRejected]", failure.Message, StringComparison.Ordinal);
		Assert.Equal(3, client.Commands.Count);
	}

	/// <summary>
	/// Verifies that a command that cannot run at all fails the activity whatever StopOnError says.
	/// </summary>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SendCommandsV2Async_HardFailure_FailsActivity(bool stopOnError)
	{
		// Arrange
		FakeNetTillerClient client = new()
		{
			OnSendCommand = (_, command, _) => command == "b" ? throw new DeviceReadTimeoutException("no prompt") : Task.FromResult(Result(command, "ok")),
		};
		NetTillerCommandActivities activities = TestHarness.Commands(client);

		// Act
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => activities.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["a", "b", "c"]) { StopOnError = stopOnError })).ConfigureAwait(true);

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
		NetTillerCommandActivities activities = TestHarness.Commands(client, activityOptions: TestHarness.ActivityOptions(o => o.MaxBatchOutputLength = 25));

		// Act
		DeviceCommandBatchResultV2 result = await activities.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["a", "b", "c", "d", "e"]) { ErrorPattern = "^%", StopOnError = false }).ConfigureAwait(true);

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
		NetTillerCommandActivities activities = TestHarness.Commands(client, activityOptions: TestHarness.ActivityOptions(o =>
		{
			o.MaxOutputLength = 10;
			o.MaxBatchOutputLength = 15;
		}));

		// Act
		DeviceCommandBatchResultV2 result = await activities.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["a", "b", "c"])).ConfigureAwait(true);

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
		NetTillerCommandActivities within = TestHarness.Commands(client, activityOptions: TestHarness.ActivityOptions(o => o.MaxBatchOutputLength = 30));
		NetTillerCommandActivities skipped = TestHarness.Commands(client, activityOptions: TestHarness.ActivityOptions(o => o.MaxBatchOutputLength = 1));

		// Act
		DeviceCommandBatchResultV2 fits = await within.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["a", "b", "c"])).ConfigureAwait(true);
		DeviceCommandBatchResultV2 suppressed = await skipped.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["a", "b", "c"]) { Options = DeviceCommandOptions.SkipOutput }).ConfigureAwait(true);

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
		NetTillerCommandActivities activities = TestHarness.Commands(client, activityOptions: TestHarness.ActivityOptions(o => o.MaxBatchOutputLength = 2));

		// Act
		DeviceCommandBatchResultV2 result = await activities.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["a", "b"]) { ErrorPattern = "^%", StopOnError = false }).ConfigureAwait(true);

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
		NetTillerCommandActivities activities = TestHarness.Commands(client, activityOptions: TestHarness.ActivityOptions(o => o.MaxCommandsPerRequest = 2));

		// Act and Assert
		await Assert.ThrowsAsync<ArgumentNullException>(() => activities.SendCommandsV2Async(null!)).ConfigureAwait(true);
		await Assert.ThrowsAsync<ArgumentNullException>(() => activities.SendCommandsV2Async(new DeviceCommandBatchRequestV2(null!))).ConfigureAwait(true);
		DurableTaskFailureException empty = await Assert.ThrowsAsync<DurableTaskFailureException>(() => activities.SendCommandsV2Async(new DeviceCommandBatchRequestV2([]))).ConfigureAwait(true);
		DurableTaskFailureException nullElement = await Assert.ThrowsAsync<DurableTaskFailureException>(() => activities.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["a", null!]))).ConfigureAwait(true);
		Assert.Equal("[NT:Unsupported] At least one command must be supplied.", empty.Message);
		Assert.Equal("[NT:Unsupported] A command must not be null.", nullElement.Message);
		Assert.True(NetTillerFailure.IsNonRetriable(empty) && NetTillerFailure.IsNonRetriable(nullElement));
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => activities.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["a", "b", "c"]))).ConfigureAwait(true);
		Assert.StartsWith("[NT:Unsupported]", failure.Message, StringComparison.Ordinal);
		Assert.Empty(client.Commands);
	}

	#endregion

	#region TestConnectionV2Async

	/// <summary>
	/// Verifies that a successful probe maps every field and scrubs the prompt.
	/// </summary>
	[Fact]
	public async Task TestConnectionV2Async_Connected_MapsResult()
	{
		// Arrange
		FakeNetTillerClient client = new()
		{
			OnTestConnection = target => Task.FromResult(new DeviceProbeResult
			{
				Connected = true,
				Host = target.Host,
				Port = 22,
				DeviceType = "cisco_ios",
				Prompt = "r1#",
				ServerVersion = "SSH-2.0-Cisco-1.25",
				HostKeyName = "ssh-ed25519",
				HostKeyFingerprintSha256 = "abc123",
				Duration = TimeSpan.FromMilliseconds(80),
			}),
		};
		NetTillerCommandActivities activities = TestHarness.Commands(client);

		// Act
		DeviceProbeResultV2 result = await activities.TestConnectionV2Async(new DeviceProbeRequestV2()).ConfigureAwait(true);

		// Assert
		Assert.True(result.Connected);
		Assert.Equal(TestHarness.HOST, result.Host);
		Assert.Equal(22, result.Port);
		Assert.Equal("cisco_ios", result.DeviceType);
		Assert.Equal("r1#", result.Prompt);
		Assert.Equal("SSH-2.0-Cisco-1.25", result.ServerVersion);
		Assert.Equal("ssh-ed25519", result.HostKeyName);
		Assert.Equal("abc123", result.HostKeyFingerprintSha256);
		Assert.Null(result.ErrorCode);
		Assert.Equal(TimeSpan.FromMilliseconds(80), result.Duration);
	}

	/// <summary>
	/// Verifies that a failure Core reports in its result is mapped from the error kind, with the message scrubbed.
	/// </summary>
	[Fact]
	public async Task TestConnectionV2Async_CoreReportsFailure_MapsErrorKind()
	{
		// Arrange
		FakeNetTillerClient client = new()
		{
			OnTestConnection = target => Task.FromResult(new DeviceProbeResult
			{
				Connected = false,
				Host = target.Host,
				Port = 2200,
				ErrorKind = nameof(DeviceHostKeyException),
				Error = $"host key mismatch, pass {TestHarness.PASSWORD}",
				HostKeyFingerprintSha256 = "def456",
			}),
		};
		NetTillerCommandActivities activities = TestHarness.Commands(client);

		// Act
		DeviceProbeResultV2 result = await activities.TestConnectionV2Async(new DeviceProbeRequestV2()).ConfigureAwait(true);

		// Assert
		Assert.False(result.Connected);
		Assert.Equal(2200, result.Port);
		Assert.Equal(DeviceErrorCodes.HOST_KEY_REJECTED, result.ErrorCode);
		Assert.Equal("host key mismatch, pass ***", result.Error);
		Assert.Equal("def456", result.HostKeyFingerprintSha256);
	}

	/// <summary>
	/// Verifies that a transport failure the client throws is returned as a disconnected result, like the SSH probe.
	/// </summary>
	[Theory]
	[InlineData(typeof(DeviceConnectionException), DeviceErrorCodes.CONNECT_FAILED)]
	[InlineData(typeof(DeviceAuthenticationException), DeviceErrorCodes.AUTH_FAILED)]
	[InlineData(typeof(DeviceHostKeyException), DeviceErrorCodes.HOST_KEY_REJECTED)]
	[InlineData(typeof(DeviceConnectTimeoutException), DeviceErrorCodes.TIMEOUT)]
	[InlineData(typeof(DeviceBusyException), DeviceErrorCodes.DEVICE_BUSY)]
	public async Task TestConnectionV2Async_TransportFailureThrown_ReturnsDisconnectedResult(Type exceptionType, string expectedCode)
	{
		// Arrange
		FakeNetTillerClient client = new() { OnTestConnection = _ => throw (Exception)Activator.CreateInstance(exceptionType, "cannot connect")! };
		NetTillerCommandActivities activities = TestHarness.Commands(client);

		// Act
		DeviceProbeResultV2 result = await activities.TestConnectionV2Async(new DeviceProbeRequestV2(new DeviceConnectionOverrideV2(Port: 2222))).ConfigureAwait(true);

		// Assert
		Assert.False(result.Connected);
		Assert.Equal(TestHarness.HOST, result.Host);
		Assert.Equal(2222, result.Port);
		Assert.Equal("cisco_ios", result.DeviceType);
		Assert.Equal(expectedCode, result.ErrorCode);
		Assert.Equal("cannot connect", result.Error);
	}

	/// <summary>
	/// Verifies that a configuration-level failure still throws, as the SSH probe does.
	/// </summary>
	[Fact]
	public async Task TestConnectionV2Async_ConfigurationFailure_Throws()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnTestConnection = _ => throw new DeviceUnsupportedException("unknown device type") };
		NetTillerCommandActivities activities = TestHarness.Commands(client);

		// Act
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => activities.TestConnectionV2Async(new DeviceProbeRequestV2())).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Unsupported]", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a lease store that cannot be reached fails the probe activity and is not returned as a disconnected result: the device was never contacted, so the result must not say it is down.
	/// </summary>
	[Fact]
	public async Task TestConnectionV2Async_LeaseStoreUnavailable_Throws()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnTestConnection = _ => throw new DeviceLeaseStoreException("The lease store could not be reached, so no lease was granted.") };
		NetTillerCommandActivities activities = TestHarness.Commands(client);

		// Act
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => activities.TestConnectionV2Async(new DeviceProbeRequestV2())).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:LeaseStoreUnavailable]", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a disabled override throws rather than returning a disconnected result.
	/// </summary>
	[Fact]
	public async Task TestConnectionV2Async_OverrideDisabled_Throws()
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerCommandActivities activities = TestHarness.Commands(client, activityOptions: TestHarness.ActivityOptions(o => o.AllowRequestConnectionOverride = false));

		// Act
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => activities.TestConnectionV2Async(new DeviceProbeRequestV2(new DeviceConnectionOverrideV2("other")))).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Unsupported]", failure.Message, StringComparison.Ordinal);
		Assert.Empty(client.Probes);
	}

	#endregion

	#region DetectDeviceTypeV2Async

	/// <summary>
	/// Verifies that a successful detection maps the best match, accuracy, and ranked candidates.
	/// </summary>
	[Fact]
	public async Task DetectDeviceTypeV2Async_Success_MapsResult()
	{
		// Arrange
		FakeNetTillerClient client = new()
		{
			OnDetectDeviceType = _ => Task.FromResult(new DeviceTypeDetectionResult(
				[new DeviceTypeMatch("cisco_ios", 95), new DeviceTypeMatch("linux", 0)],
				"cisco_ios",
				95)),
		};
		NetTillerCommandActivities activities = TestHarness.Commands(client);

		// Act
		DeviceDetectResultV2 result = await activities.DetectDeviceTypeV2Async(new DeviceDetectRequestV2()).ConfigureAwait(true);

		// Assert
		Assert.True(result.Connected);
		Assert.Equal(TestHarness.HOST, result.Host);
		Assert.Equal("cisco_ios", result.BestMatch);
		Assert.Equal(95, result.BestAccuracy);
		Assert.NotNull(result.Candidates);
		Assert.Equal(2, result.Candidates.Count);
		Assert.Equal("cisco_ios", result.Candidates[0].DeviceType);
		Assert.Equal(95, result.Candidates[0].Accuracy);
		Assert.Null(result.ErrorCode);
		Assert.Single(client.Detections);
	}

	/// <summary>
	/// Verifies that a run with no matching candidate maps to a connected result with a <see langword="null"/> best match.
	/// </summary>
	[Fact]
	public async Task DetectDeviceTypeV2Async_NothingMatched_ReturnsConnectedWithNullBestMatch()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnDetectDeviceType = _ => Task.FromResult(new DeviceTypeDetectionResult([], null, 0)) };
		NetTillerCommandActivities activities = TestHarness.Commands(client);

		// Act
		DeviceDetectResultV2 result = await activities.DetectDeviceTypeV2Async(new DeviceDetectRequestV2()).ConfigureAwait(true);

		// Assert
		Assert.True(result.Connected);
		Assert.Null(result.BestMatch);
		Assert.Equal(0, result.BestAccuracy);
		Assert.Empty(result.Candidates!);
	}

	/// <summary>
	/// Verifies that a transport failure the client throws is returned as a disconnected result, like the SSH probe.
	/// </summary>
	[Theory]
	[InlineData(typeof(DeviceConnectionException), DeviceErrorCodes.CONNECT_FAILED)]
	[InlineData(typeof(DeviceAuthenticationException), DeviceErrorCodes.AUTH_FAILED)]
	[InlineData(typeof(DeviceHostKeyException), DeviceErrorCodes.HOST_KEY_REJECTED)]
	[InlineData(typeof(DeviceConnectTimeoutException), DeviceErrorCodes.TIMEOUT)]
	[InlineData(typeof(DeviceBusyException), DeviceErrorCodes.DEVICE_BUSY)]
	public async Task DetectDeviceTypeV2Async_TransportFailureThrown_ReturnsDisconnectedResult(Type exceptionType, string expectedCode)
	{
		// Arrange
		FakeNetTillerClient client = new() { OnDetectDeviceType = _ => throw (Exception)Activator.CreateInstance(exceptionType, "cannot connect")! };
		NetTillerCommandActivities activities = TestHarness.Commands(client);

		// Act
		DeviceDetectResultV2 result = await activities.DetectDeviceTypeV2Async(new DeviceDetectRequestV2(new DeviceConnectionOverrideV2(Port: 2222))).ConfigureAwait(true);

		// Assert
		Assert.False(result.Connected);
		Assert.Equal(TestHarness.HOST, result.Host);
		Assert.Equal(2222, result.Port);
		Assert.Equal(expectedCode, result.ErrorCode);
		Assert.Equal("cannot connect", result.Error);
		Assert.Null(result.BestMatch);
	}

	/// <summary>
	/// Verifies that a configuration-level failure still throws, as the SSH probe does.
	/// </summary>
	[Fact]
	public async Task DetectDeviceTypeV2Async_ConfigurationFailure_Throws()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnDetectDeviceType = _ => throw new DeviceUnsupportedException("unknown device type") };
		NetTillerCommandActivities activities = TestHarness.Commands(client);

		// Act
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => activities.DetectDeviceTypeV2Async(new DeviceDetectRequestV2())).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Unsupported]", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a lease store that cannot be reached fails the detection activity and is not returned as a disconnected result: the device was never contacted.
	/// </summary>
	[Fact]
	public async Task DetectDeviceTypeV2Async_LeaseStoreUnavailable_Throws()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnDetectDeviceType = _ => throw new DeviceLeaseStoreException("The lease store could not be reached, so no lease was granted.") };
		NetTillerCommandActivities activities = TestHarness.Commands(client);

		// Act
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => activities.DetectDeviceTypeV2Async(new DeviceDetectRequestV2())).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:LeaseStoreUnavailable]", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a disabled override throws rather than returning a disconnected result.
	/// </summary>
	[Fact]
	public async Task DetectDeviceTypeV2Async_OverrideDisabled_Throws()
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerCommandActivities activities = TestHarness.Commands(client, activityOptions: TestHarness.ActivityOptions(o => o.AllowRequestConnectionOverride = false));

		// Act
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => activities.DetectDeviceTypeV2Async(new DeviceDetectRequestV2(new DeviceConnectionOverrideV2("other")))).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Unsupported]", failure.Message, StringComparison.Ordinal);
		Assert.Empty(client.Detections);
	}

	/// <summary>
	/// Verifies that a <see langword="null"/> request throws <see cref="ArgumentNullException"/> before the client is called.
	/// </summary>
	[Fact]
	public async Task DetectDeviceTypeV2Async_NullRequest_ThrowsArgumentNullException()
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerCommandActivities activities = TestHarness.Commands(client);

		// Act & Assert
		await Assert.ThrowsAsync<ArgumentNullException>(() => activities.DetectDeviceTypeV2Async(null!)).ConfigureAwait(true);
		Assert.Empty(client.Detections);
	}

	#endregion
}
