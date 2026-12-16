// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// Unit tests for <see cref="NetTillerCommandSteps"/> over a <see cref="FakeNetTillerClient"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class NetTillerCommandStepsTests
{
	private static CommandResult Result(string command, string output, string? prompt = "r1#")
		=> new() { Command = command, Output = output, Prompt = prompt, Duration = TimeSpan.FromMilliseconds(120) };

	private static async Task<StepFailureException> ThrowsFailureAsync(Func<Task> action)
		=> await Assert.ThrowsAsync<StepFailureException>(action).ConfigureAwait(true);

	#region SendCommandV2Async

	/// <summary>
	/// Verifies that the request is mapped to a Core call against the configured target, and the result is mapped back.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_Success_MapsRequestAndResult()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendCommand = (_, command, _) => Task.FromResult(Result(command, "Cisco IOS Software")) };
		NetTillerCommandSteps steps = TestHarness.Commands(client);
		DeviceCommandRequestV2 request = new("show version") { ReadTimeout = TimeSpan.FromSeconds(30), ExpectPattern = "#$" };

		// Act
		DeviceCommandResultV2 result = await steps.SendCommandV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);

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
		NetTillerCommandSteps steps = TestHarness.Commands(client);

		// Act
		await steps.SendCommandV2Async(new DeviceCommandRequestV2("show clock", new DeviceConnectionOverrideV2("sw9", 2222, "arista_eos")), TestContext.Current.CancellationToken).ConfigureAwait(true);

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
		NetTillerCommandSteps steps = TestHarness.Commands(client, stepOptions: TestHarness.StepOptions(o => o.AllowRequestConnectionOverride = false));

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendCommandV2Async(new DeviceCommandRequestV2("show clock", new DeviceConnectionOverrideV2("sw9")), TestContext.Current.CancellationToken)).ConfigureAwait(true);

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
		NetTillerCommandSteps steps = TestHarness.Commands(new FakeNetTillerClient());

		// Act and Assert
		await Assert.ThrowsAsync<ArgumentNullException>(() => steps.SendCommandV2Async(null!, TestContext.Current.CancellationToken)).ConfigureAwait(true);
		StepFailureException blank = await Assert.ThrowsAsync<StepFailureException>(() => steps.SendCommandV2Async(new DeviceCommandRequestV2(" "), TestContext.Current.CancellationToken)).ConfigureAwait(true);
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
		NetTillerCommandSteps steps = TestHarness.Commands(client);

		// Act
		DeviceCommandResultV2 result = await steps.SendCommandV2Async(new DeviceCommandRequestV2("show tech") { Options = DeviceCommandOptions.SkipOutput }, TestContext.Current.CancellationToken).ConfigureAwait(true);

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
		NetTillerCommandSteps steps = TestHarness.Commands(client);

		// Act
		DeviceCommandResultV2 result = await steps.SendCommandV2Async(new DeviceCommandRequestV2("bogus") { Options = options, ErrorPattern = "^%" }, TestContext.Current.CancellationToken).ConfigureAwait(true);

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
		NetTillerCommandSteps steps = TestHarness.Commands(client);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendCommandV2Async(
			new DeviceCommandRequestV2("bogus") { Options = DeviceCommandOptions.OnErrorRaiseException, ErrorPattern = "^%" }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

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
		NetTillerCommandSteps steps = TestHarness.Commands(client);

		// Act
		DeviceCommandResultV2 result = await steps.SendCommandV2Async(new DeviceCommandRequestV2("show clock") { ErrorPattern = "^%", Options = DeviceCommandOptions.OnErrorRaiseException }, TestContext.Current.CancellationToken).ConfigureAwait(true);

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
		NetTillerCommandSteps steps = TestHarness.Commands(new FakeNetTillerClient());

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendCommandV2Async(new DeviceCommandRequestV2("x") { ErrorPattern = "(" }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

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
		NetTillerCommandSteps steps = TestHarness.Commands(client, stepOptions: TestHarness.StepOptions(o => o.MaxOutputLength = 10));

		// Act
		DeviceCommandResultV2 result = await steps.SendCommandV2Async(new DeviceCommandRequestV2("show tech"), TestContext.Current.CancellationToken).ConfigureAwait(true);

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
		NetTillerCommandSteps steps = TestHarness.Commands(client);

		// Act
		DeviceCommandResultV2 result = await steps.SendCommandV2Async(new DeviceCommandRequestV2("show run"), TestContext.Current.CancellationToken).ConfigureAwait(true);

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
		NetTillerCommandSteps steps = TestHarness.Commands(client);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendCommandV2Async(new DeviceCommandRequestV2("show clock"), TestContext.Current.CancellationToken)).ConfigureAwait(true);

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
	/// Verifies that parsing runs in the step, receives the device type and template, and maps values with scrubbing.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_ParseOutput_MapsRecords()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendCommand = (_, command, _) => Task.FromResult(Result(command, "raw text")) };
		FakeCliOutputParser parser = new((_, _, _, _) => Parsed());
		NetTillerCommandSteps steps = TestHarness.Commands(client, parser);

		// Act
		DeviceCommandResultV2 result = await steps.SendCommandV2Async(new DeviceCommandRequestV2("show version") { Options = DeviceCommandOptions.ParseOutput, TemplateName = "t" }, TestContext.Current.CancellationToken).ConfigureAwait(true);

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
		NetTillerCommandSteps steps = TestHarness.Commands(client, new FakeCliOutputParser((_, _, _, _) => Parsed()));

		// Act
		DeviceCommandResultV2 result = await steps.SendCommandV2Async(new DeviceCommandRequestV2("show version") { Options = DeviceCommandOptions.ReturnParsedOnly }, TestContext.Current.CancellationToken).ConfigureAwait(true);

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
		NetTillerCommandSteps steps = TestHarness.Commands(client, parser);

		// Act
		DeviceCommandResultV2 result = await steps.SendCommandV2Async(new DeviceCommandRequestV2("show x") { Options = DeviceCommandOptions.ReturnParsedOnly }, TestContext.Current.CancellationToken).ConfigureAwait(true);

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
		NetTillerCommandSteps steps = TestHarness.Commands(client, parser);

		// Act
		DeviceCommandResultV2 result = await steps.SendCommandV2Async(new DeviceCommandRequestV2("show x") { Options = DeviceCommandOptions.ReturnParsedOnly | DeviceCommandOptions.OnErrorRaiseException }, TestContext.Current.CancellationToken).ConfigureAwait(true);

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
		NetTillerCommandSteps steps = TestHarness.Commands(client, parser);

		// Act
		DeviceCommandResultV2 result = await steps.SendCommandV2Async(new DeviceCommandRequestV2("show x") { Options = DeviceCommandOptions.ReturnParsedOnly }, TestContext.Current.CancellationToken).ConfigureAwait(true);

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
		NetTillerCommandSteps steps = TestHarness.Commands(client, parser);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendCommandV2Async(
			new DeviceCommandRequestV2("show x") { Options = DeviceCommandOptions.ParseOutput | DeviceCommandOptions.OnErrorRaiseException }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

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
		NetTillerCommandSteps steps = TestHarness.Commands(client, parser: null);

		// Act
		DeviceCommandResultV2 result = await steps.SendCommandV2Async(new DeviceCommandRequestV2("show x") { Options = DeviceCommandOptions.ParseOutput }, TestContext.Current.CancellationToken).ConfigureAwait(true);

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
		NetTillerCommandSteps steps = TestHarness.Commands(new FakeNetTillerClient(), parser);

		// Act
		await steps.SendCommandV2Async(new DeviceCommandRequestV2("show x"), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Empty(parser.Calls);
	}

	#endregion
}
