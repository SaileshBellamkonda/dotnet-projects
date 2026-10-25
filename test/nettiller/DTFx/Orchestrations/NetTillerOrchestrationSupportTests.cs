// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

/// <summary>
/// Unit tests for <see cref="NetTillerOrchestrationSupport"/>: retry options, failure mapping, and the credential-free connection.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerOrchestrationSupportTests
{
	private static DurableTaskFailedException Failure(string reason) => new(0, 0, "NetTiller/Command/SendBatch", "V2", reason, null!);

	#region CreateRetryOptions

	/// <summary>
	/// Verifies that the default policy retries three times from a five-second delay that doubles, capped at a minute.
	/// </summary>
	[Fact]
	public void CreateRetryOptions_DefaultPolicy_MapsTheDocumentedDefaults()
	{
		// Act
		RetryOptions? options = NetTillerOrchestrationSupport.CreateRetryOptions(null);

		// Assert
		Assert.NotNull(options);
		Assert.Equal(3, options.MaxNumberOfAttempts);
		Assert.Equal(TimeSpan.FromSeconds(5), options.FirstRetryInterval);
		Assert.Equal(2.0, options.BackoffCoefficient);
		Assert.Equal(TimeSpan.FromMinutes(1), options.MaxRetryInterval);
	}

	/// <summary>
	/// Verifies that a policy of one attempt (or less) means no retry wrapper at all.
	/// </summary>
	[Theory]
	[InlineData(1)]
	[InlineData(0)]
	public void CreateRetryOptions_SingleAttempt_ReturnsNull(int maxAttempts)
	{
		// Act & Assert
		Assert.Null(NetTillerOrchestrationSupport.CreateRetryOptions(new DeviceRetryPolicyV2 { MaxAttempts = maxAttempts }));
	}

	/// <summary>
	/// Verifies that the retry predicate retries a failure without a code, and retriable codes, but never a non-retriable code.
	/// </summary>
	[Theory]
	[InlineData("[NT:ConnectFailed] x", true)]
	[InlineData("[NT:Timeout] x", true)]
	[InlineData("[NT:DeviceBusy] x", true)]
	[InlineData("[NT:Unknown] x", true)]
	[InlineData("no code at all", true)]
	[InlineData("[NT:AuthFailed] x", false)]
	[InlineData("[NT:HostKeyRejected] x", false)]
	[InlineData("[NT:Unsupported] x", false)]
	[InlineData("[NT:ConfigRejected] x", false)]
	[InlineData("[NT:CommandRejected] x", false)]
	[InlineData("[NT:TemplateNotFound] x", false)]
	[InlineData("[NT:CommitOutcomeUnknown] x", false)]
	[InlineData("[NT:OutputLimitExceeded] x", false)]
	[InlineData("[NT:OutputLimitExceeded] [NT:Partial=Yes] x", false)]
	public void CreateRetryOptions_Handle_RetriesEverythingExceptNonRetriableCodes(string reason, bool expectedRetry)
	{
		// Arrange
		RetryOptions options = NetTillerOrchestrationSupport.CreateRetryOptions(null)!;

		// Act & Assert
		Assert.Equal(expectedRetry, options.Handle(Failure(reason)));
	}

	#endregion

	#region IsRepeatableRead

	/// <summary>
	/// Verifies, for every code that there is, which failures of a read of the orchestration's own are made again: a pattern that ran out of match time, a reply that came back incomplete, and the after-change codes of a command.
	/// </summary>
	[Fact]
	public void IsRepeatableRead_OfEveryCode_IsTrueOnlyForTheCodesThatTheOwnReadsRepeat()
	{
		// Arrange
		string[] codes = [.. typeof(DeviceErrorCodes).GetFields(BindingFlags.Public | BindingFlags.Static).Where(static field => field.IsLiteral).Select(static field => (string)field.GetRawConstantValue()!)];

		// Act
		string[] repeated = [.. codes.Where(static code => NetTillerOrchestrationSupport.IsRepeatableRead(Failure($"[NT:{code}] x"))).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["ConnectionLostAfterChange", "ParseFailedAfterChange", "PatternTimeout", "PromptLostAfterChange", "ReadIncomplete", "TimeoutAfterChange", "UnknownAfterChange"], repeated);
		Assert.False(NetTillerOrchestrationSupport.IsRepeatableRead(Failure("no code at all")));
	}

	#endregion

	#region Describe

	/// <summary>
	/// Verifies that a coded failure yields its code and message, and an uncoded one yields Unknown.
	/// </summary>
	[Fact]
	public void Describe_ReadsTheCodeOrFallsBackToUnknown()
	{
		// Act
		(string code, string message) = NetTillerOrchestrationSupport.Describe(Failure("[NT:HostKeyRejected] The host key was rejected."));
		(string unknownCode, _) = NetTillerOrchestrationSupport.Describe(new InvalidOperationException("boom"));

		// Assert
		Assert.Equal(DeviceErrorCodes.HOST_KEY_REJECTED, code);
		Assert.Equal("[NT:HostKeyRejected] The host key was rejected.", message);
		Assert.Equal(DeviceErrorCodes.UNKNOWN, unknownCode);
	}

	/// <summary>
	/// Verifies that a long message is cut to the bound.
	/// </summary>
	[Fact]
	public void Describe_BoundsTheMessage()
	{
		// Act
		(_, string message) = NetTillerOrchestrationSupport.Describe(Failure("[NT:Timeout] " + new string('x', 5000)));

		// Assert
		Assert.Equal(NetTillerOrchestrationSupport.MAX_ERROR_LENGTH, message.Length);
	}

	/// <summary>
	/// Verifies that a child orchestration failure yields the code from its message.
	/// </summary>
	[Fact]
	public void CodeOf_SubOrchestrationFailure_ReadsTheCode()
	{
		// Arrange
		SubOrchestrationFailedException exception = new(1, 2, "NetTiller/Config/Push", "V2", "[NT:ConnectFailed] The connection failed.", null!);

		// Act & Assert
		Assert.Equal(DeviceErrorCodes.CONNECT_FAILED, NetTillerOrchestrationSupport.CodeOf(exception));
		Assert.Equal(DeviceErrorCodes.UNKNOWN, NetTillerOrchestrationSupport.CodeOf(new SubOrchestrationFailedException(1, 2, "x", "V2", "no code", null!)));
	}

	#endregion

	#region FirstFailureCode

	/// <summary>
	/// Verifies that the first failed command's code is reported, and Unknown when a failed command carries none.
	/// </summary>
	[Fact]
	public void FirstFailureCode_ReportsTheFirstFailedCommand()
	{
		// Arrange
		DeviceCommandBatchResultV2 batch = new([new DeviceCommandResultV2("a"), new DeviceCommandResultV2("b", ErrorCode: DeviceErrorCodes.COMMAND_REJECTED), new DeviceCommandResultV2("c", ErrorCode: DeviceErrorCodes.TIMEOUT)], Completed: false);

		// Act & Assert
		Assert.Equal(DeviceErrorCodes.COMMAND_REJECTED, NetTillerOrchestrationSupport.FirstFailureCode(batch));
		Assert.Equal(DeviceErrorCodes.UNKNOWN, NetTillerOrchestrationSupport.FirstFailureCode(new DeviceCommandBatchResultV2([new DeviceCommandResultV2("a")], Completed: false)));
	}


	/// <summary>
	/// Verifies that the first failed command is returned whole (its code, kind and retry data stay with it), and that a batch of successes has none.
	/// </summary>
	[Fact]
	public void FirstFailure_ReturnsTheFirstFailedCommandOrNull()
	{
		// Arrange
		DeviceCommandResultV2 failed = new("b", ErrorCode: DeviceErrorCodes.COMMAND_REJECTED) { FailureKind = DeviceFailureKind.ConfigRejected, IsRetriable = false };
		DeviceCommandBatchResultV2 batch = new([new DeviceCommandResultV2("a"), failed, new DeviceCommandResultV2("c", ErrorCode: DeviceErrorCodes.TIMEOUT)], Completed: false);

		// Act & Assert
		Assert.Same(failed, NetTillerOrchestrationSupport.FirstFailure(batch));
		Assert.Null(NetTillerOrchestrationSupport.FirstFailure(new DeviceCommandBatchResultV2([new DeviceCommandResultV2("a")], Completed: true)));
		Assert.Throws<ArgumentNullException>(static () => NetTillerOrchestrationSupport.FirstFailure(null!));
	}

	#endregion

	#region IsRetriable

	/// <summary>
	/// Verifies the rule that decides whether a failure reported by a result is repeated: the flag the activity reported wins when the failure has a category; a failure of the library that no category covers
	/// is not trusted to be final, because the library does not call it retriable and the orchestrations retry what they cannot classify; a result that reports no flag is decided by its code. Nothing reads a message.
	/// </summary>
	/// <param name="isRetriable">The reported flag, or <see langword="null"/>.</param>
	/// <param name="kind">The reported category, or <see langword="null"/>.</param>
	/// <param name="code">The reported code, or <see langword="null"/>.</param>
	/// <param name="expected">Whether the failure is repeated.</param>
	[Theory]
	[InlineData(false, DeviceFailureKind.ConnectFailed, DeviceErrorCodes.CONNECT_FAILED, false)]
	[InlineData(true, DeviceFailureKind.AuthenticationFailed, DeviceErrorCodes.AUTH_FAILED, true)]
	[InlineData(true, null, null, true)]
	[InlineData(false, null, DeviceErrorCodes.TIMEOUT, false)]
	[InlineData(false, DeviceFailureKind.Unknown, DeviceErrorCodes.TIMEOUT, true)]
	[InlineData(false, DeviceFailureKind.Unknown, null, true)]
	[InlineData(false, DeviceFailureKind.Unknown, DeviceErrorCodes.AUTH_FAILED, false)]
	[InlineData(true, DeviceFailureKind.Unknown, DeviceErrorCodes.AUTH_FAILED, false)]
	[InlineData(null, DeviceFailureKind.ConnectTimeout, DeviceErrorCodes.TIMEOUT, true)]
	[InlineData(null, DeviceFailureKind.ActivityTimeout, DeviceErrorCodes.TIMEOUT, true)]
	[InlineData(null, null, DeviceErrorCodes.AUTH_FAILED, false)]
	[InlineData(null, null, DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, false)]
	[InlineData(null, null, null, true)]
	public void IsRetriable_Table_FollowsTheReportedFlagThenTheCode(bool? isRetriable, DeviceFailureKind? kind, string? code, bool expected)
	{
		// Act & Assert
		Assert.Equal(expected, NetTillerOrchestrationSupport.IsRetriable(isRetriable, kind, code));
	}

	/// <summary>
	/// Verifies that the probe and command overloads read the failure data of their own result, and reject a missing one.
	/// </summary>
	[Fact]
	public void IsRetriable_Results_ReadTheirOwnFailureData()
	{
		// Arrange
		DeviceProbeResultV2 finalProbe = new(false, "r1", 22, ErrorCode: DeviceErrorCodes.CONNECT_FAILED) { FailureKind = DeviceFailureKind.ConnectFailed, IsRetriable = false };
		DeviceProbeResultV2 codeOnlyProbe = new(false, "r1", 22, ErrorCode: DeviceErrorCodes.AUTH_FAILED);
		DeviceCommandResultV2 retriableCommand = new("show version", ErrorCode: DeviceErrorCodes.COMMAND_REJECTED) { FailureKind = DeviceFailureKind.DeviceBusy, IsRetriable = true };
		DeviceCommandResultV2 codeOnlyCommand = new("show version", ErrorCode: DeviceErrorCodes.TIMEOUT);

		// Act & Assert
		Assert.False(NetTillerOrchestrationSupport.IsRetriable(finalProbe));
		Assert.False(NetTillerOrchestrationSupport.IsRetriable(codeOnlyProbe));
		Assert.True(NetTillerOrchestrationSupport.IsRetriable(retriableCommand));
		Assert.True(NetTillerOrchestrationSupport.IsRetriable(codeOnlyCommand));
		Assert.Throws<ArgumentNullException>(static () => NetTillerOrchestrationSupport.IsRetriable((DeviceProbeResultV2)null!));
		Assert.Throws<ArgumentNullException>(static () => NetTillerOrchestrationSupport.IsRetriable((DeviceCommandResultV2)null!));
	}

	#endregion

	#region ToConnection

	/// <summary>
	/// Verifies that the connection override carries the host, port, and device type of the target and nothing else, in particular no credential domain.
	/// </summary>
	[Fact]
	public void ToConnection_CopiesOnlyHostPortAndDeviceType()
	{
		// Arrange
		DeviceTargetV2 target = new("edge1", "10.0.0.5", 2222, "cisco_ios", ServiceKey: "prod-core", Site: "ams", Role: "edge");

		// Act
		DeviceConnectionOverrideV2 connection = NetTillerOrchestrationSupport.ToConnection(target);

		// Assert
		Assert.Equal(new DeviceConnectionOverrideV2("10.0.0.5", 2222, "cisco_ios"), connection);
		Assert.Throws<ArgumentNullException>(() => NetTillerOrchestrationSupport.ToConnection(null!));
	}

	#endregion

	#region Require

	/// <summary>
	/// Verifies that a list of problems becomes one argument exception that carries every problem, and that an empty list passes.
	/// </summary>
	[Fact]
	public void Require_ThrowsOnceWithEveryProblem_AndPassesAnEmptyList()
	{
		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => NetTillerOrchestrationSupport.Require(["Bad input.", "Worse input."], "input"));

		// Assert
		Assert.StartsWith("Bad input.; Worse input.", exception.Message, StringComparison.Ordinal);
		Assert.Equal("input", exception.ParamName);
		NetTillerOrchestrationSupport.Require([], "input");
	}

	/// <summary>
	/// Verifies that the message of the exception is bounded like the other validation messages, so that a badly broken input cannot produce an unbounded failure reason.
	/// </summary>
	[Fact]
	public void Require_ManyLongProblems_ThrowsABoundedMessage()
	{
		// Arrange
		string[] problems = [.. Enumerable.Repeat(new string('x', 200), NetTillerDTFxConstants.MAX_VALIDATION_MESSAGES)];

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => NetTillerOrchestrationSupport.Require(problems, "input"));

		// Assert
		Assert.StartsWith(new string('x', 200), exception.Message, StringComparison.Ordinal);
		Assert.Contains("...", exception.Message, StringComparison.Ordinal);
		Assert.True(exception.Message.Length <= NetTillerDTFxConstants.MAX_VALIDATION_TEXT_LENGTH + " (Parameter 'input')".Length, $"The message has {exception.Message.Length} characters.");
	}

	/// <summary>
	/// Verifies that a missing list of problems is a programming error, not a valid input.
	/// </summary>
	[Fact]
	public void Require_NullProblems_Throws()
	{
		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => NetTillerOrchestrationSupport.Require(null!, "input"));
	}

	#endregion
}
