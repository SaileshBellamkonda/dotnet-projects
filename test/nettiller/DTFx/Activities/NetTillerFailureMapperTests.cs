// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Activities.Internal;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Unit tests for <see cref="NetTillerFailureMapper"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerFailureMapperTests
{
	// The messages of exceptions that a test raises itself: the tests assert how the mapper maps the exception, not a sentence.
	private const string MODE_PROBLEM = "mode problem";
	private const string PATTERN_TIMEOUT = "pattern timeout";

	#region CodeFor

	/// <summary>
	/// Verifies the mapping of every Core exception, with derived types resolved before their bases.
	/// </summary>
	[Fact]
	public void CodeFor_MapsExceptionTypes()
	{
		// Arrange
		(Exception Exception, string Code)[] cases =
		[
			(new DeviceAuthenticationException("x"), DeviceErrorCodes.AUTH_FAILED),
			(new DeviceHostKeyException("x"), DeviceErrorCodes.HOST_KEY_REJECTED),
			(new DeviceConnectTimeoutException("x"), DeviceErrorCodes.TIMEOUT),
			(new DeviceConnectionException("x"), DeviceErrorCodes.CONNECT_FAILED),
			(new DeviceReadTimeoutException("x"), DeviceErrorCodes.TIMEOUT),
			(new DeviceCommitOutcomeUnknownException("x"), DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN),
			(new DevicePromptNotFoundException("x"), DeviceErrorCodes.PROMPT_NOT_FOUND),
			(new DeviceConfigException("x"), DeviceErrorCodes.CONFIG_REJECTED),
			(new DeviceBusyException("x"), DeviceErrorCodes.DEVICE_BUSY),
			(new DeviceUnsupportedException("x"), DeviceErrorCodes.UNSUPPORTED),
			(new DeviceFileTransferException("x"), DeviceErrorCodes.TRANSFER_FAILED),
			(new DeviceLeaseStoreException("x"), DeviceErrorCodes.LEASE_STORE_UNAVAILABLE),
			(new DeviceAuthorizationException("x"), DeviceErrorCodes.AUTHORIZATION_DENIED),
			(new DeviceProtocolException("x"), DeviceErrorCodes.PROTOCOL_ERROR),
			(new TimeoutException("x"), DeviceErrorCodes.TIMEOUT),
			(new OperationCanceledException("x"), DeviceErrorCodes.TIMEOUT),
			(new TaskCanceledException("x"), DeviceErrorCodes.TIMEOUT),
			(new DeviceReadException("x"), DeviceErrorCodes.READ_FAILED),
			(new DeviceReadException("x", new IOException("closed")), DeviceErrorCodes.READ_FAILED),
			(new DeviceReadException("Regular expression evaluation timed out.", new RegexMatchTimeoutException()), DeviceErrorCodes.READ_FAILED),
			(new DeviceOutputLimitExceededException("flood") { Limit = 1_000 }, DeviceErrorCodes.OUTPUT_LIMIT_EXCEEDED),
			(new DeviceCommitOutcomeUnknownException("x", new DeviceOutputLimitExceededException("flood")) { CommitConfirmed = true }, DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN),
			(new NetTillerRequestException("The error pattern is not a valid regular expression."), DeviceErrorCodes.UNSUPPORTED),
			(new ArgumentException("x"), DeviceErrorCodes.UNKNOWN),
			(new ArgumentOutOfRangeException("commitTimeout", "x"), DeviceErrorCodes.UNKNOWN),
			(new ArgumentNullException("commands"), DeviceErrorCodes.UNKNOWN),
			(new DeviceModeException("x"), DeviceErrorCodes.CONFIG_REJECTED),
			(new DeviceModeException("x") { Kind = DeviceModeKind.Enable }, DeviceErrorCodes.AUTH_FAILED),
			(new DeviceModeException("x") { Kind = DeviceModeKind.Config }, DeviceErrorCodes.CONFIG_REJECTED),
			(new DeviceModeException("x") { Kind = DeviceModeKind.Unknown }, DeviceErrorCodes.CONFIG_REJECTED),
			(new NetTillerException("x"), DeviceErrorCodes.UNKNOWN),
			(new InvalidOperationException("x"), DeviceErrorCodes.UNKNOWN),
		];

		foreach ((Exception exception, string expected) in cases)
		{
			// Act
			string code = NetTillerFailureMapper.CodeFor(exception);

			// Assert
			Assert.True(expected == code, $"{exception.GetType().Name} mapped to {code}, expected {expected}.");
		}
	}

	/// <summary>
	/// Verifies that a regular expression that timed out on a pattern the activity did not convert (the driver's, the prompt's) is an ordinary read failure:
	/// it is not blamed on the request, so its message is the fixed driver message (no pattern, no output, no advice to simplify a pattern the request never
	/// supplied), its code is <c>ReadFailed</c> (a classified read failure), and a read failure with another cause keeps its own message.
	/// </summary>
	[Fact]
	public void MessageFor_RegexTimeoutOfADriverPattern_IsAnOrdinaryReadFailureNotTheRequestsFault()
	{
		// Arrange
		DeviceReadException timeout = new("Regular expression evaluation timed out.", new RegexMatchTimeoutException("S3cr3t input", "S3cr3t(a+)+$", TimeSpan.FromSeconds(5)));
		DeviceReadException other = new("The channel was closed by the device.", new IOException("closed"));

		// Act
		string message = NetTillerFailureMapper.MessageFor(timeout);

		// Assert
		Assert.Equal(NetTillerFailureMapper.DRIVER_REGEX_TIMEOUT_MESSAGE, message);
		Assert.DoesNotContain("S3cr3t", message, StringComparison.Ordinal);
		Assert.DoesNotContain("request's", message.Replace("The request's own patterns are not the cause.", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
		Assert.Equal(DeviceErrorCodes.READ_FAILED, NetTillerFailureMapper.CodeFor(timeout));
		Assert.False(NetTillerFailure.IsNonRetriableCode(NetTillerFailureMapper.CodeFor(timeout)));
		Assert.Equal("The channel was closed by the device.", NetTillerFailureMapper.MessageFor(other));
	}

	/// <summary>
	/// Verifies that a read timeout (which is also a read failure) that wraps a regular expression timeout keeps its own code and message: it is a timeout.
	/// </summary>
	[Fact]
	public void MessageFor_ReadTimeoutWrappingARegexTimeout_KeepsItsOwnMessage()
	{
		// Arrange
		DeviceReadTimeoutException timeout = new(PATTERN_TIMEOUT, new RegexMatchTimeoutException());

		// Act and Assert
		Assert.Equal(PATTERN_TIMEOUT, NetTillerFailureMapper.MessageFor(timeout));
		Assert.Equal(DeviceErrorCodes.TIMEOUT, NetTillerFailureMapper.CodeFor(timeout));
	}

	/// <summary>
	/// Verifies that a read that hit the buffer limit is non-retriable (the same command floods the same buffer again), is not a transport failure, and is
	/// reported with a fixed message that names the limit and holds no device output, whatever the exception's own message says.
	/// </summary>
	[Fact]
	public void MessageFor_OutputLimitExceeded_NamesTheLimitAndNoOutput()
	{
		// Arrange
		DeviceOutputLimitExceededException flood = new("The device sent more than 1000 characters: S3cr3t-Output") { Limit = 1_000 };

		// Act
		string code = NetTillerFailureMapper.CodeFor(flood);
		string message = NetTillerFailureMapper.MessageFor(flood);

		// Assert
		Assert.Equal("OutputLimitExceeded", code);
		Assert.True(NetTillerFailure.IsNonRetriableCode(code));
		Assert.False(NetTillerFailureMapper.IsTransportFailure(code));
		Assert.Contains("more than 1000 characters", message, StringComparison.Ordinal);
		Assert.Contains("MaxBufferedOutputLength", message, StringComparison.Ordinal);
		Assert.DoesNotContain("S3cr3t", message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an exception that does not say its limit is reported without a made-up number.
	/// </summary>
	[Fact]
	public void MessageFor_OutputLimitExceededWithoutALimit_DoesNotInventANumber()
	{
		// Act
		string message = NetTillerFailureMapper.MessageFor(new DeviceOutputLimitExceededException("flood"));

		// Assert
		Assert.Contains("more characters than the buffer limit allows", message, StringComparison.Ordinal);
		Assert.DoesNotContain("more than 0 characters", message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a flood that surfaced while a commit was in flight stays an unknown commit outcome (that is what decides how the caller must proceed),
	/// with the fixed message for a confirmed commit, and never the output-limit code.
	/// </summary>
	[Fact]
	public void CodeFor_OutputLimitInsideACommit_StaysCommitOutcomeUnknown()
	{
		// Arrange
		DeviceCommitOutcomeUnknownException exception = new("The commit completed but collecting the output failed.", new DeviceOutputLimitExceededException("flood") { Limit = 10 }) { CommitConfirmed = true };

		// Act and Assert
		Assert.Equal(DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, NetTillerFailureMapper.CodeFor(exception));
		Assert.Equal(NetTillerFailureMapper.COMMIT_CONFIRMED_MESSAGE, NetTillerFailureMapper.MessageFor(exception));
	}

	/// <summary>
	/// Verifies that every mode failure maps deterministically to a non-retriable code: a failure to enter enable mode (a wrong
	/// or missing enable secret) is an authentication failure, so a retry cannot lock the account; other mode failures are configuration rejections.
	/// </summary>
	/// <param name="kind">The mode that failed.</param>
	/// <param name="expected">The expected code.</param>
	[Theory]
	[InlineData(DeviceModeKind.Enable, DeviceErrorCodes.AUTH_FAILED)]
	[InlineData(DeviceModeKind.Config, DeviceErrorCodes.CONFIG_REJECTED)]
	[InlineData(DeviceModeKind.Unknown, DeviceErrorCodes.CONFIG_REJECTED)]
	public void CodeFor_ModeFailure_IsDeterministicAndNonRetriable(DeviceModeKind kind, string expected)
	{
		// Arrange
		DeviceModeException exception = new(MODE_PROBLEM) { Kind = kind };

		// Act
		string code = NetTillerFailureMapper.CodeFor(exception);
		DurableTaskFailureException failure = NetTillerFailure.Create(code, exception.Message);

		// Assert
		Assert.Equal(expected, code);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
	}

	/// <summary>
	/// Verifies that an unknown commit outcome maps to its own non-retriable code, distinct from the retriable read timeout it
	/// replaces, and is not a transport failure (so it can never be converted into a result).
	/// </summary>
	[Fact]
	public void CodeFor_CommitOutcomeUnknown_IsNonRetriableAndNotATransportFailure()
	{
		// Arrange
		DeviceCommitOutcomeUnknownException exception = new("The commit was sent, but the device did not report its outcome.") { PartialOutput = "device banner" };

		// Act
		string code = NetTillerFailureMapper.CodeFor(exception);
		string message = NetTillerFailureMapper.MessageFor(exception);

		// Assert
		Assert.Equal("CommitOutcomeUnknown", code);
		Assert.NotEqual(NetTillerFailureMapper.CodeFor(new DeviceReadTimeoutException("x")), code);
		Assert.True(NetTillerFailure.IsNonRetriableCode(code));
		Assert.False(NetTillerFailureMapper.IsTransportFailure(code));
		Assert.Equal("The commit was sent, but the device did not report its outcome.", message);
		Assert.DoesNotContain("device banner", message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that <see cref="RegexMatchTimeoutException"/> is treated as a timeout.
	/// </summary>
	[Fact]
	public void CodeFor_RegexMatchTimeout_IsTimeout()
	{
		// Act
		string code = NetTillerFailureMapper.CodeFor(new RegexMatchTimeoutException());

		// Assert
		Assert.Equal(DeviceErrorCodes.TIMEOUT, code);
	}

	/// <summary>
	/// Verifies the argument guard.
	/// </summary>
	[Fact]
	public void CodeFor_Null_Throws()
	{
		// Act and Assert
		Assert.Throws<ArgumentNullException>(() => NetTillerFailureMapper.CodeFor(null!));
	}

	#endregion

	#region CodeForKind

	/// <summary>
	/// Verifies the mapping of the exception type names Core reports on a probe result.
	/// </summary>
	[Theory]
	[InlineData(null, DeviceErrorCodes.CONNECT_FAILED)]
	[InlineData("", DeviceErrorCodes.CONNECT_FAILED)]
	[InlineData("DeviceAuthenticationException", DeviceErrorCodes.AUTH_FAILED)]
	[InlineData("GoldBull.NetTiller.Core.Exceptions.DeviceHostKeyException", DeviceErrorCodes.HOST_KEY_REJECTED)]
	[InlineData("DeviceConnectTimeoutException", DeviceErrorCodes.TIMEOUT)]
	[InlineData("DeviceConnectionException", DeviceErrorCodes.CONNECT_FAILED)]
	[InlineData("DeviceReadTimeoutException", DeviceErrorCodes.TIMEOUT)]
	[InlineData("DeviceOutputLimitExceededException", DeviceErrorCodes.OUTPUT_LIMIT_EXCEEDED)]
	[InlineData("OutputLimitExceeded", DeviceErrorCodes.OUTPUT_LIMIT_EXCEEDED)]
	[InlineData("DeviceCommitOutcomeUnknownException", DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN)]
	[InlineData("CommitOutcomeUnknown", DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN)]
	[InlineData("DevicePromptNotFoundException", DeviceErrorCodes.PROMPT_NOT_FOUND)]
	[InlineData("DeviceModeException", DeviceErrorCodes.AUTH_FAILED)]
	[InlineData("DeviceBusyException", DeviceErrorCodes.DEVICE_BUSY)]
	[InlineData("DeviceUnsupportedException", DeviceErrorCodes.UNSUPPORTED)]
	[InlineData("DeviceLeaseStoreException", DeviceErrorCodes.LEASE_STORE_UNAVAILABLE)]
	[InlineData("DeviceAuthorizationException", DeviceErrorCodes.AUTHORIZATION_DENIED)]
	[InlineData("DeviceProtocolException", DeviceErrorCodes.PROTOCOL_ERROR)]
	[InlineData("TimeoutException", DeviceErrorCodes.TIMEOUT)]
	[InlineData("Timeout", DeviceErrorCodes.TIMEOUT)]
	[InlineData("SomethingElseException", DeviceErrorCodes.UNKNOWN)]
	public void CodeForKind_MapsTypeNames(string? kind, string expected)
	{
		// Act
		string code = NetTillerFailureMapper.CodeForKind(kind);

		// Assert
		Assert.Equal(expected, code);
	}

	#endregion

	#region IsTransportFailure

	/// <summary>
	/// Verifies which codes count as transport-level failures. A lease store that cannot be reached is not one: the device was never contacted, so a probe or a detection must raise the failure and not report the device as down.
	/// </summary>
	[Theory]
	[InlineData(DeviceErrorCodes.AUTH_FAILED, true)]
	[InlineData(DeviceErrorCodes.HOST_KEY_REJECTED, true)]
	[InlineData(DeviceErrorCodes.CONNECT_FAILED, true)]
	[InlineData(DeviceErrorCodes.TIMEOUT, true)]
	[InlineData(DeviceErrorCodes.DEVICE_BUSY, true)]
	[InlineData(DeviceErrorCodes.PROMPT_NOT_FOUND, true)]
	[InlineData(DeviceErrorCodes.LEASE_STORE_UNAVAILABLE, false)]
	[InlineData(DeviceErrorCodes.AUTHORIZATION_DENIED, false)]
	[InlineData(DeviceErrorCodes.PROTOCOL_ERROR, false)]
	[InlineData(DeviceErrorCodes.UNSUPPORTED, false)]
	[InlineData(DeviceErrorCodes.CONFIG_REJECTED, false)]
	[InlineData(DeviceErrorCodes.UNKNOWN, false)]
	[InlineData(DeviceErrorCodes.TRANSFER_FAILED, false)]
	[InlineData(DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, false)]
	[InlineData(DeviceErrorCodes.OUTPUT_LIMIT_EXCEEDED, false)]
	public void IsTransportFailure_ByCode(string code, bool expected)
	{
		// Act and Assert
		Assert.Equal(expected, NetTillerFailureMapper.IsTransportFailure(code));
	}

	#endregion

	#region MessageFor

	/// <summary>
	/// Verifies that a configuration rejection names the offending line and the matched error.
	/// </summary>
	[Fact]
	public void MessageFor_ConfigException_NamesLineAndMatch()
	{
		// Arrange
		DeviceConfigException exception = new("generic") { Command = "bogus command", MatchedError = "% Invalid input" };

		// Act
		string message = NetTillerFailureMapper.MessageFor(exception);

		// Assert
		Assert.Equal("The device rejected the configuration line 'bogus command': % Invalid input", message);
	}

	/// <summary>
	/// Verifies that a configuration rejection without a matched error still names the line.
	/// </summary>
	[Fact]
	public void MessageFor_ConfigExceptionWithoutMatch_NamesLine()
	{
		// Act
		string message = NetTillerFailureMapper.MessageFor(new DeviceConfigException("generic") { Command = "bogus" });

		// Assert
		Assert.Equal("The device rejected the configuration line 'bogus'.", message);
	}

	/// <summary>
	/// Verifies that other exceptions use their own message, and the type name when the message is empty.
	/// </summary>
	[Fact]
	public void MessageFor_OtherExceptions_UseMessageOrTypeName()
	{
		// Act and Assert
		Assert.Equal("boom", NetTillerFailureMapper.MessageFor(new DeviceBusyException("boom")));
		Assert.Equal(nameof(InvalidOperationException), NetTillerFailureMapper.MessageFor(new InvalidOperationException(string.Empty)));
		Assert.Equal("generic", NetTillerFailureMapper.MessageFor(new DeviceConfigException("generic")));
	}

	#endregion

	#region Request validation

	/// <summary>
	/// Verifies the split of duties for a request that no retry can fix. An <see cref="ArgumentException"/> is not mapped (one that escapes is a defect, for example a driver
	/// factory of the host that throws, and is logged with its exception as <c>Unknown</c>), so the checks of the activities must never let a bad request become one: each is raised as
	/// <c>[NT:Unsupported]</c>, which the retry policy of the orchestrations (<c>Handle = !IsNonRetriable</c>) does not repeat, and its message names the option only, never a value.
	/// </summary>
	[Fact]
	public void RequestValidation_RefusedRequests_AreUnsupportedNonRetriableAndNameNoValues()
	{
		// Arrange
		string[] secretLines = ["set secret S3cr3t-Value"];
		DeviceConfigOptions discard = DeviceConfigOptions.DiscardCandidateOnError;
		Action[] refusals =
		[
			() => NetTillerRequestValidation.RequireCommandBatch(new DeviceCommandBatchRequestV2([]), 10),
			() => NetTillerRequestValidation.RequireCommandBatch(new DeviceCommandBatchRequestV2(["a", null!]), 10),
			() => NetTillerRequestValidation.RequireDownload(new DeviceFileDownloadRequestV2(" ", "local")),
			() => NetTillerRequestValidation.RequireConfig(new DeviceConfigRequestV2(["a"]) { Guard = new DeviceConfigGuardV2(" ") }, 10),
			() => NetTillerRequestValidation.RequireConfig(new DeviceConfigRequestV2(["a"]) { Options = discard, ErrorPattern = "S3cr3t-Value" }, 10),
			() => NetTillerRequestValidation.RequireConfig(new DeviceConfigRequestV2(["a"]) { Options = discard | DeviceConfigOptions.CommitAfter | DeviceConfigOptions.StayInConfigMode, ErrorPattern = "S3cr3t-Value" }, 10),
			() => NetTillerRequestValidation.RequireConfig(new DeviceConfigRequestV2(["a"]) { Options = discard | DeviceConfigOptions.CommitAfter }, 10),
			() => NetTillerRequestValidation.RequireConfig(new DeviceConfigRequestV2([.. secretLines.Select(static line => line + "\n" + line)]), 10),
			() => NetTillerRequestValidation.RequireConfig(new DeviceConfigRequestV2(["a"]) { ConfirmedCommitMinutes = 5 }, 10),
		];

		foreach (Action refusal in refusals)
		{
			// Act
			DurableTaskFailureException failure = Assert.Throws<DurableTaskFailureException>(refusal);

			// Assert
			Assert.StartsWith("[NT:Unsupported] ", failure.Message, StringComparison.Ordinal);
			Assert.True(NetTillerFailure.IsNonRetriable(failure));
			Assert.DoesNotContain("S3cr3t", failure.Message, StringComparison.Ordinal);
		}

		Assert.Equal(DeviceErrorCodes.UNKNOWN, NetTillerFailureMapper.CodeFor(new ArgumentException("A driver factory of the host refused its arguments.", "factory")));
	}

	/// <summary>
	/// Verifies that the options that make <see cref="DeviceConfigOptions.DiscardCandidateOnError"/> workable pass the validation (and that a request without the flag is
	/// never held to them), so the refusals above are exactly the missing options.
	/// </summary>
	[Fact]
	public void RequestValidation_DiscardWithItsOptions_Passes()
	{
		// Act and Assert
		NetTillerRequestValidation.RequireConfig(new DeviceConfigRequestV2(["a"]) { Options = DeviceConfigOptions.DiscardCandidateOnError | DeviceConfigOptions.CommitAfter, ErrorPattern = "^error" }, 10);
		NetTillerRequestValidation.RequireConfig(new DeviceConfigRequestV2(["a"]), 10);
		NetTillerRequestValidation.RequireConfig(new DeviceConfigRequestV2(["a"]) { Options = DeviceConfigOptions.StayInConfigMode | DeviceConfigOptions.SaveAfter, ErrorPattern = string.Empty }, 10);
	}

	/// <summary>
	/// Verifies that a request with several problems is refused once, with all of them, and that the worker's own refusal (a confirmed commit) is one of them: the caller learns
	/// the whole request at once instead of one problem per attempt.
	/// </summary>
	[Fact]
	public void RequestValidation_SeveralProblems_AreOneFailureThatHoldsAllOfThem()
	{
		// Arrange
		DeviceConfigRequestV2 request = new([]) { ReadTimeout = TimeSpan.FromSeconds(-1), ConfirmedCommitMinutes = 5, Connection = new DeviceConnectionOverrideV2(Port: 0) };

		// Act
		DurableTaskFailureException failure = Assert.Throws<DurableTaskFailureException>(() => NetTillerRequestValidation.RequireConfig(request, 10));

		// Assert
		Assert.StartsWith("[NT:Unsupported] ", failure.Message, StringComparison.Ordinal);
		Assert.Contains("At least one command must be supplied.", failure.Message, StringComparison.Ordinal);
		Assert.Contains("The read timeout must not be negative", failure.Message, StringComparison.Ordinal);
		Assert.Contains("The overridden port must be between 1 and 65535.", failure.Message, StringComparison.Ordinal);
		Assert.Contains(NetTillerRequestValidation.CONFIRMED_COMMIT_MESSAGE, failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
	}

	/// <summary>
	/// Verifies that a valid request passes and that a list of problems that is empty raises nothing.
	/// </summary>
	[Fact]
	public void RequestValidation_AValidRequest_Passes()
	{
		// Act and Assert
		NetTillerRequestValidation.RequireCommand(new DeviceCommandRequestV2("show version"));
		NetTillerRequestValidation.RequireCommandBatch(new DeviceCommandBatchRequestV2(["show version"]), 10);
		NetTillerRequestValidation.RequireCommit(new DeviceConfigCommitRequestV2());
		NetTillerRequestValidation.RequireUpload(new DeviceFileUploadRequestV2("flash:/a") { LocalPath = "a.txt" }, 0);
		NetTillerRequestValidation.RequireConnection(null);
		NetTillerRequestValidation.Require([]);
	}

	#endregion
}
