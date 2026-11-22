// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow;

/// <summary>
/// Unit tests for <see cref="NetTillerFailure"/> and <see cref="DeviceErrorCodes"/>: reason formatting, code parsing
/// across the exception shapes the workflow engine surfaces, and retriability classification.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerFailureTests
{
	private static readonly string[] _allCodes =
	[
		DeviceErrorCodes.AUTH_FAILED,
		DeviceErrorCodes.CONNECT_FAILED,
		DeviceErrorCodes.HOST_KEY_REJECTED,
		DeviceErrorCodes.TIMEOUT,
		DeviceErrorCodes.PROMPT_NOT_FOUND,
		DeviceErrorCodes.CONFIG_REJECTED,
		DeviceErrorCodes.COMMAND_REJECTED,
		DeviceErrorCodes.DEVICE_BUSY,
		DeviceErrorCodes.UNSUPPORTED,
		DeviceErrorCodes.TEMPLATE_NOT_FOUND,
		DeviceErrorCodes.PARSE_FAILED,
		DeviceErrorCodes.TRANSFER_FAILED,
		DeviceErrorCodes.VERIFY_FAILED,
		DeviceErrorCodes.UNKNOWN,
		DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN,
		DeviceErrorCodes.OUTPUT_LIMIT_EXCEEDED,
		DeviceErrorCodes.READ_FAILED,
		DeviceErrorCodes.LEASE_STORE_UNAVAILABLE,
		DeviceErrorCodes.PATTERN_TIMEOUT,
		DeviceErrorCodes.READ_INCOMPLETE,
		DeviceErrorCodes.TIMEOUT_AFTER_CHANGE,
		DeviceErrorCodes.CONNECTION_LOST_AFTER_CHANGE,
		DeviceErrorCodes.PROMPT_LOST_AFTER_CHANGE,
		"ParseFailedAfterChange",
		"UnknownAfterChange",
	];

	private static StepFailedException StepFailed(string reason, FailureDetails? details = null) => new(0, "NetTiller/Command/Send", "V2", reason, details);

	#region FormatReason

	/// <summary>
	/// Verifies that a reason is formatted as <c>[NT:Code] message</c>.
	/// </summary>
	[Fact]
	public void FormatReason_WithMessage_PrefixesCode()
	{
		// Act
		string reason = NetTillerFailure.FormatReason(DeviceErrorCodes.AUTH_FAILED, "Authentication rejected.");

		// Assert
		Assert.Equal("[NT:AuthFailed] Authentication rejected.", reason);
	}

	/// <summary>
	/// Verifies that a <see langword="null"/> or empty message yields only the prefix.
	/// </summary>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	public void FormatReason_WithoutMessage_ReturnsPrefixOnly(string? message)
	{
		// Act
		string reason = NetTillerFailure.FormatReason(DeviceErrorCodes.TIMEOUT, message);

		// Assert
		Assert.Equal("[NT:Timeout]", reason);
	}

	/// <summary>
	/// Verifies that a code that could break the prefix grammar is rejected.
	/// </summary>
	[Theory]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData("Auth Failed")]
	[InlineData("Auth]Failed")]
	[InlineData("Code1")]
	public void FormatReason_WithInvalidCode_Throws(string code)
	{
		// Act
		ArgumentException exception = Assert.ThrowsAny<ArgumentException>(() => NetTillerFailure.FormatReason(code, "x"));

		// Assert
		Assert.Equal("code", exception.ParamName);
	}

	/// <summary>
	/// Verifies that text of a message that looks like a code or a token of the convention is neutralized, so a caller cannot forge one through the message.
	/// </summary>
	[Fact]
	public void FormatReason_MessageThatCarriesACodeMarker_IsNeutralized()
	{
		// Act
		string reason = NetTillerFailure.FormatReason(DeviceErrorCodes.CONFIG_REJECTED, "device said [NT:AuthFailed] and [NT:Rollback=RolledBack]");

		// Assert
		Assert.Equal("[NT:ConfigRejected] device said [NT.AuthFailed] and [NT.Rollback=RolledBack]", reason);
	}

	/// <summary>
	/// Verifies that the overload that writes a rollback token neutralizes a token in the message too, and keeps the tokens it writes itself.
	/// </summary>
	[Fact]
	public void FormatReason_WithARollbackOutcomeAndAForgedTokenInTheMessage_NeutralizesOnlyTheMessage()
	{
		// Act
		string reason = NetTillerFailure.FormatReason(DeviceErrorCodes.TIMEOUT, "x [NT:Rollback=RolledBack] y", NetTillerRollbackOutcome.Unknown, partiallyApplied: true);

		// Assert
		Assert.Equal("[NT:Timeout] [NT:Rollback=Unknown] [NT:Partial=Yes] x [NT.Rollback=RolledBack] y", reason);
	}

	/// <summary>
	/// Verifies that <see cref="NetTillerFailure.NeutralizeMarkers"/> rewrites every <c>[NT:</c>, keeps <see langword="null"/>, and is idempotent.
	/// </summary>
	[Fact]
	public void NeutralizeMarkers_RewritesEveryMarker_KeepsNull_AndIsIdempotent()
	{
		// Act
		string? once = NetTillerFailure.NeutralizeMarkers("[NT:A] x [NT:Rollback=Failed]");
		string? twice = NetTillerFailure.NeutralizeMarkers(once);

		// Assert
		Assert.Equal("[NT.A] x [NT.Rollback=Failed]", once);
		Assert.Equal(once, twice);
		Assert.Null(NetTillerFailure.NeutralizeMarkers(null));
		Assert.Equal("no marker [NT]", NetTillerFailure.NeutralizeMarkers("no marker [NT]"));
	}

	/// <summary>
	/// Verifies that a failure created with a message that forges a rollback token or a partial-change token states neither: the tokens are read back as not needed and not partial.
	/// </summary>
	[Fact]
	public void Create_MessageThatForgesTheTokens_DoesNotChangeWhatTheFailureStates()
	{
		// Act
		StepFailureException failure = NetTillerFailure.Create(DeviceErrorCodes.CONFIG_REJECTED, "x [NT:Rollback=RolledBack] [NT:Partial=Yes] [NT:AuthFailed]");

		// Assert
		Assert.DoesNotContain("[NT:Rollback", failure.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.False(NetTillerFailure.IsPartiallyApplied(failure));
		Assert.True(NetTillerFailure.TryGetCode(failure, out string? code));
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, code);
	}

	#endregion

	#region Create

	/// <summary>
	/// Verifies that <see cref="NetTillerFailure.Create(string, string?, string?)"/> builds a failure whose reason parses back to the same code.
	/// </summary>
	[Fact]
	public void Create_RoundTripsThroughTryGetCode()
	{
		// Act
		StepFailureException failure = NetTillerFailure.Create(DeviceErrorCodes.DEVICE_BUSY, "All sessions are in use.");

		// Assert
		Assert.Equal("[NT:DeviceBusy] All sessions are in use.", failure.Message);
		Assert.True(NetTillerFailure.TryGetCode(failure, out string? code));
		Assert.Equal(DeviceErrorCodes.DEVICE_BUSY, code);
	}

	/// <summary>
	/// Verifies that the cause type name supplied to <see cref="NetTillerFailure.Create(string, string?, string?)"/> flows through as
	/// <see cref="FailureDetails.ErrorType"/>. The workflow engine has no separate opaque "details" string beside the structured failure details, as the failure exception of the Durable Task layer had;
	/// the cause type name is exactly what such a string carried.
	/// </summary>
	[Fact]
	public void Create_WithCauseTypeName_KeepsItAsTheErrorType()
	{
		// Act
		StepFailureException failure = NetTillerFailure.Create(DeviceErrorCodes.UNKNOWN, "boom", "System.InvalidOperationException");

		// Assert
		Assert.Equal("System.InvalidOperationException", failure.FailureDetails!.ErrorType);
	}

	#endregion

	#region TryParseReason

	/// <summary>
	/// Verifies that every defined code is recognized in a formatted reason.
	/// </summary>
	[Fact]
	public void TryParseReason_EveryKnownCode_IsRecognized()
	{
		foreach (string expected in _allCodes)
		{
			// Arrange
			string reason = NetTillerFailure.FormatReason(expected, "message");

			// Act
			bool parsed = NetTillerFailure.TryParseReason(reason, out string? code);

			// Assert
			Assert.True(parsed);
			Assert.Equal(expected, code);
		}
	}

	/// <summary>
	/// Verifies that text without a recognized code is not classified.
	/// </summary>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("plain failure")]
	[InlineData("[NT:Bogus] unknown code")]
	[InlineData("[NT:] empty")]
	[InlineData("NT:AuthFailed without brackets")]
	public void TryParseReason_WithoutKnownCode_ReturnsFalse(string? reason)
	{
		// Act
		bool parsed = NetTillerFailure.TryParseReason(reason, out string? code);

		// Assert
		Assert.False(parsed);
		Assert.Null(code);
	}

	/// <summary>
	/// Verifies where the reader finds the code: the first known code wins wherever it stands (after tokens, after unknown codes, after a broken prefix, in the middle of
	/// text), a token or a malformed prefix is skipped, and only ASCII letters make a code. The reference is the regular expression the reader replaced
	/// (<c>\[NT:(?&lt;code&gt;[A-Za-z]+)\]</c>, a linear scan now), whose answer it must keep on every input.
	/// </summary>
	/// <param name="reason">The reason.</param>
	/// <param name="expected">The expected code, or <see langword="null"/> for none.</param>
	[Theory]
	[InlineData("[NT:Timeout] [NT:Rollback=Applied] [NT:Partial=Yes] no prompt", "Timeout")]
	[InlineData("[NT:Bogus] [NT:Timeout] second", "Timeout")]
	[InlineData("[NT:[NT:Timeout]", "Timeout")]
	[InlineData("[NT:Time[NT:AuthFailed]", "AuthFailed")]
	[InlineData("text before [NT:Unsupported] text after", "Unsupported")]
	[InlineData("[NT:Timeout", null)]
	[InlineData("[NT:Timeout ]", null)]
	[InlineData("[NT:Time out]", null)]
	[InlineData("[NT:Tim1eout]", null)]
	[InlineData("[NT:Timeouté]", null)]
	[InlineData("[NT:Ünsupported]", null)]
	[InlineData("[nt:Timeout]", null)]
	[InlineData("[NT:timeout]", null)]
	[InlineData("[NT:", null)]
	[InlineData("[NT", null)]
	[InlineData("]", null)]
	public void TryParseReason_Position_MatchesTheReferenceExpression(string reason, string? expected)
	{
		// Arrange
		Regex reference = new(@"\[NT:(?<code>[A-Za-z]+)\]", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, Regex.InfiniteMatchTimeout);
		string? referenceCode = reference.Matches(reason).Select(static match => match.Groups["code"].Value).FirstOrDefault(static candidate => DeviceErrorCodes.IsKnown(candidate));

		// Act
		bool parsed = NetTillerFailure.TryParseReason(reason, out string? code);

		// Assert
		Assert.Equal(expected, referenceCode);
		Assert.Equal(expected is not null, parsed);
		Assert.Equal(expected, code);
	}

	/// <summary>
	/// Verifies that the reader is linear and never gives up: an enormous reason (which a workflow reads on every replay, so a wall-clock limit on the read would
	/// make the answer depend on the machine) yields the same answer as a short one, whether the code stands at its end or there is none, and text full of broken prefixes
	/// costs no more than a pass over it.
	/// </summary>
	[Fact]
	public void TryParseReason_EnormousReasons_AreReadInFull()
	{
		// Arrange
		string noise = string.Concat(Enumerable.Repeat("[NT:aaaaaaaaaaaaaaaa", 200_000));
		string codeAtTheEnd = noise + "[NT:Timeout] tail";
		string unterminated = "[NT:" + new string('a', 4_000_000);

		// Act
		bool foundAtTheEnd = NetTillerFailure.TryParseReason(codeAtTheEnd, out string? code);
		bool foundInNoise = NetTillerFailure.TryParseReason(noise, out string? noiseCode);
		bool foundInUnterminated = NetTillerFailure.TryParseReason(unterminated, out string? unterminatedCode);

		// Assert
		Assert.True(foundAtTheEnd);
		Assert.Equal(DeviceErrorCodes.TIMEOUT, code);
		Assert.False(foundInNoise);
		Assert.Null(noiseCode);
		Assert.False(foundInUnterminated);
		Assert.Null(unterminatedCode);
	}

	/// <summary>
	/// Verifies that the reader keeps no regular expression: a match timeout is a wall-clock decision, so a reason that one replay of a workflow reads as
	/// "no code" (the timeout fired) could be read as a code by another, and the retry predicate that is built on it (<c>ShouldRetry = !IsNonRetriable</c>) would decide
	/// differently between two replays of the same history.
	/// </summary>
	[Fact]
	public void NetTillerFailure_HasNoRegularExpressionWithAWallClockTimeout()
	{
		// Act
		FieldInfo[] expressions = [.. typeof(NetTillerFailure)
			.GetFields(BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
			.Where(static field => typeof(Regex).IsAssignableFrom(field.FieldType) && ((Regex?)field.GetValue(null))?.MatchTimeout != Regex.InfiniteMatchTimeout)];

		// Assert
		Assert.Empty(expressions);
	}

	#endregion

	#region TryGetCode

	// The failure exception of the Durable Task layer carried an extra opaque "Details" string beside its structured
	// failure details, and a test there proved that the reader finds a code that appears ONLY in that string, not in
	// the message. StepFailureException, StepFailedException, and SubWorkflowFailedException have no such separate
	// field -- only FailureDetails.ErrorType/ErrorMessage/InnerFailure -- so that scenario has no shape here to test;
	// TryGetCode_FailureDetails_ReadsErrorMessageAndInnerFailure below already covers the "code only in
	// FailureDetails" case through the field that still exists.

	/// <summary>
	/// Verifies the shape used by a step: the reason of the failure exception.
	/// </summary>
	[Fact]
	public void TryGetCode_FailureException_ReadsMessage()
	{
		// Arrange
		StepFailureException exception = new("[NT:HostKeyRejected] Host key mismatch.", (FailureDetails?)null);

		// Act
		bool found = NetTillerFailure.TryGetCode(exception, out string? code);

		// Assert
		Assert.True(found);
		Assert.Equal(DeviceErrorCodes.HOST_KEY_REJECTED, code);
	}

	/// <summary>
	/// Verifies the shape a workflow receives: a <see cref="StepFailedException"/> whose message is the step's reason.
	/// </summary>
	[Fact]
	public void TryGetCode_StepFailedException_ReadsMessage()
	{
		// Arrange
		StepFailedException exception = StepFailed("[NT:Timeout] Step timed out.");

		// Act
		bool found = NetTillerFailure.TryGetCode(exception, out string? code);

		// Assert
		Assert.True(found);
		Assert.Equal(DeviceErrorCodes.TIMEOUT, code);
	}

	/// <summary>
	/// Verifies the structured shape: the code only present in <see cref="FailureDetails"/>, including an inner failure.
	/// </summary>
	[Fact]
	public void TryGetCode_FailureDetails_ReadsErrorMessageAndInnerFailure()
	{
		// Arrange
		FailureDetails inner = new("System.Exception", "[NT:ConfigRejected] Line rejected.", null, null, isNonRetriable: false);
		FailureDetails outer = new("System.Exception", "The step failed.", null, inner, isNonRetriable: false);
		StepFailedException exception = StepFailed("The step failed.", outer);

		// Act
		bool found = NetTillerFailure.TryGetCode(exception, out string? code);

		// Assert
		Assert.True(found);
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, code);
	}

	/// <summary>
	/// Verifies that the inner-exception chain is searched.
	/// </summary>
	[Fact]
	public void TryGetCode_InnerExceptionChain_ReadsNestedFailure()
	{
		// Arrange
		InvalidOperationException exception = new("outer", new ArgumentException("middle", new StepFailureException("[NT:ConnectFailed] Refused.", (FailureDetails?)null)));

		// Act
		bool found = NetTillerFailure.TryGetCode(exception, out string? code);

		// Assert
		Assert.True(found);
		Assert.Equal(DeviceErrorCodes.CONNECT_FAILED, code);
	}

	/// <summary>
	/// Verifies that the members of an <see cref="AggregateException"/> are searched.
	/// </summary>
	[Fact]
	public void TryGetCode_AggregateException_ReadsMembers()
	{
		// Arrange
		AggregateException exception = new(new InvalidOperationException("a"), new StepFailureException("[NT:DeviceBusy] Busy.", (FailureDetails?)null));

		// Act
		bool found = NetTillerFailure.TryGetCode(exception, out string? code);

		// Assert
		Assert.True(found);
		Assert.Equal(DeviceErrorCodes.DEVICE_BUSY, code);
	}

	/// <summary>
	/// Verifies that <see langword="null"/>, an unrelated exception, and an unknown code are all reported as no code.
	/// </summary>
	[Fact]
	public void TryGetCode_WithoutRecognizedCode_ReturnsFalse()
	{
		// Act and Assert
		Assert.False(NetTillerFailure.TryGetCode(null, out string? nullCode));
		Assert.Null(nullCode);
		Assert.False(NetTillerFailure.TryGetCode(new InvalidOperationException("nothing here"), out _));
		Assert.False(NetTillerFailure.TryGetCode(new StepFailureException("[NT:Bogus] nope", (FailureDetails?)null), out _));
	}

	/// <summary>
	/// Verifies that an over-deep inner-exception chain terminates without a stack overflow and without a false match.
	/// </summary>
	[Fact]
	public void TryGetCode_VeryDeepChain_TerminatesWithoutCode()
	{
		// Arrange
		Exception exception = new StepFailureException("[NT:AuthFailed] at the very bottom", (FailureDetails?)null);
		for (int i = 0; i < 64; i++)
		{
			exception = new InvalidOperationException("level", exception);
		}

		// Act
		bool found = NetTillerFailure.TryGetCode(exception, out _);

		// Assert
		Assert.False(found);
	}

	#endregion

	#region IsNonRetriable

	/// <summary>
	/// Verifies the retriability classification of every code. An unknown commit outcome is one of
	/// them, because a blind retry could apply the change twice; a workflow verifies the device state first.
	/// </summary>
	[Theory]
	[InlineData(DeviceErrorCodes.AUTH_FAILED, true)]
	[InlineData(DeviceErrorCodes.HOST_KEY_REJECTED, true)]
	[InlineData(DeviceErrorCodes.UNSUPPORTED, true)]
	[InlineData(DeviceErrorCodes.CONFIG_REJECTED, true)]
	[InlineData(DeviceErrorCodes.COMMAND_REJECTED, true)]
	[InlineData(DeviceErrorCodes.TEMPLATE_NOT_FOUND, true)]
	[InlineData(DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, true)]
	[InlineData(DeviceErrorCodes.OUTPUT_LIMIT_EXCEEDED, true)]
	[InlineData(DeviceErrorCodes.PATTERN_TIMEOUT, true)]
	[InlineData(DeviceErrorCodes.READ_INCOMPLETE, true)]
	[InlineData("TimeoutAfterChange", true)]
	[InlineData("ConnectionLostAfterChange", true)]
	[InlineData("PromptLostAfterChange", true)]
	[InlineData("ParseFailedAfterChange", true)]
	[InlineData("UnknownAfterChange", true)]
	[InlineData(DeviceErrorCodes.CONNECT_FAILED, false)]
	[InlineData(DeviceErrorCodes.TIMEOUT, false)]
	[InlineData(DeviceErrorCodes.DEVICE_BUSY, false)]
	[InlineData(DeviceErrorCodes.TRANSFER_FAILED, false)]
	[InlineData(DeviceErrorCodes.READ_FAILED, false)]
	[InlineData(DeviceErrorCodes.LEASE_STORE_UNAVAILABLE, false)]
	[InlineData(DeviceErrorCodes.PROMPT_NOT_FOUND, false)]
	[InlineData(DeviceErrorCodes.PARSE_FAILED, false)]
	[InlineData(DeviceErrorCodes.VERIFY_FAILED, false)]
	[InlineData(DeviceErrorCodes.UNKNOWN, false)]
	public void IsNonRetriable_ByCode_MatchesClassification(string code, bool expected)
	{
		// Arrange
		StepFailedException exception = StepFailed(NetTillerFailure.FormatReason(code, "x"));

		// Act
		bool codeResult = NetTillerFailure.IsNonRetriableCode(code);
		bool exceptionResult = NetTillerFailure.IsNonRetriable(exception);

		// Assert
		Assert.Equal(expected, codeResult);
		Assert.Equal(expected, exceptionResult);
	}

	/// <summary>
	/// Verifies that an exception carrying no code is never classified as non-retriable, so a retry policy still applies.
	/// </summary>
	[Fact]
	public void IsNonRetriable_WithoutCode_ReturnsFalse()
	{
		// Act and Assert
		Assert.False(NetTillerFailure.IsNonRetriable(null));
		Assert.False(NetTillerFailure.IsNonRetriable(new InvalidOperationException("no code")));
		Assert.False(NetTillerFailure.IsNonRetriableCode(null));
		Assert.False(NetTillerFailure.IsNonRetriableCode("NotACode"));
	}

	#endregion

	#region DeviceErrorCodes

	/// <summary>
	/// Verifies that every code constant is recognized as known and unknown values are not.
	/// </summary>
	[Fact]
	public void IsKnown_RecognizesEveryDefinedCodeOnly()
	{
		// Act and Assert
		Assert.All(_allCodes, code => Assert.True(DeviceErrorCodes.IsKnown(code)));
		Assert.False(DeviceErrorCodes.IsKnown(null));
		Assert.False(DeviceErrorCodes.IsKnown("authfailed"));
		Assert.False(DeviceErrorCodes.IsKnown("Bogus"));
	}

	/// <summary>
	/// Verifies the value of the unknown-commit-outcome code, that it round-trips through a formatted reason, and that
	/// retry-policy classification sees it as non-retriable through every exception shape.
	/// </summary>
	[Fact]
	public void CommitOutcomeUnknown_HasTheDocumentedValueAndRoundTrips()
	{
		// Arrange
		StepFailureException failure = NetTillerFailure.Create(DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, "The commit was sent, but the device did not report its outcome.");

		// Act
		bool parsed = NetTillerFailure.TryGetCode(failure, out string? code);

		// Assert
		Assert.Equal("CommitOutcomeUnknown", DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN);
		Assert.StartsWith("[NT:CommitOutcomeUnknown] ", failure.Message, StringComparison.Ordinal);
		Assert.True(parsed);
		Assert.Equal(DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, code);
		Assert.True(DeviceErrorCodes.IsKnown("CommitOutcomeUnknown"));
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
	}

	/// <summary>
	/// Verifies that the constants are exactly the documented PascalCase values.
	/// </summary>
	[Fact]
	public void Constants_HaveDocumentedValues()
	{
		// Act
		string[] values = [.. typeof(DeviceErrorCodes)
			.GetFields(BindingFlags.Public | BindingFlags.Static)
			.Where(static field => field.IsLiteral)
			.Select(static field => (string)field.GetRawConstantValue()!)
			.Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal([.. _allCodes.Order(StringComparer.Ordinal)], values);
	}

	#endregion

	#region Rollback token

	/// <summary>
	/// Verifies the reason format with a rollback token: right after the code, before the message, and unchanged when nothing needs undoing; a rollback that was sent and did not succeed writes the failed token.
	/// </summary>
	/// <param name="rollback">What is left on the device.</param>
	/// <param name="attempted">Whether rollback lines were sent and did not succeed.</param>
	/// <param name="expected">The expected reason.</param>
	[Theory]
	[InlineData(NetTillerRollbackOutcome.NotNeeded, false, "[NT:Timeout] no prompt")]
	[InlineData(NetTillerRollbackOutcome.RolledBack, false, "[NT:Timeout] [NT:Rollback=RolledBack] no prompt")]
	[InlineData(NetTillerRollbackOutcome.Unknown, false, "[NT:Timeout] [NT:Rollback=Unknown] no prompt")]
	[InlineData(NetTillerRollbackOutcome.Unknown, true, "[NT:Timeout] [NT:Rollback=Failed] no prompt")]
	public void FormatReason_WithARollbackOutcome_PutsTheTokenRightAfterTheCode(NetTillerRollbackOutcome rollback, bool attempted, string expected)
	{
		// Act
		string reason = NetTillerFailure.FormatReason(DeviceErrorCodes.TIMEOUT, "no prompt", rollback, partiallyApplied: false, rollbackAttempted: attempted);

		// Assert
		Assert.Equal(expected, reason);
	}

	/// <summary>
	/// Verifies that an attempt flag has no effect on the outcomes that need none: a rollback in effect is an attempt by definition, and nothing is attempted when nothing needs undoing.
	/// </summary>
	/// <param name="rollback">What is left on the device.</param>
	/// <param name="expected">The expected reason.</param>
	[Theory]
	[InlineData(NetTillerRollbackOutcome.NotNeeded, "[NT:Timeout] no prompt")]
	[InlineData(NetTillerRollbackOutcome.RolledBack, "[NT:Timeout] [NT:Rollback=RolledBack] no prompt")]
	public void FormatReason_WithAnAttemptFlagOnAnOutcomeThatNeedsNone_IgnoresIt(NetTillerRollbackOutcome rollback, string expected)
		=> Assert.Equal(expected, NetTillerFailure.FormatReason(DeviceErrorCodes.TIMEOUT, "no prompt", rollback, partiallyApplied: false, rollbackAttempted: true));

	/// <summary>
	/// Verifies that a reason without a message still gets its token, and that an undefined outcome is refused.
	/// </summary>
	[Fact]
	public void FormatReason_WithoutAMessageOrWithAnUndefinedOutcome_BehavesAsDocumented()
	{
		// Act & Assert
		Assert.Equal("[NT:Timeout] [NT:Rollback=Unknown]", NetTillerFailure.FormatReason(DeviceErrorCodes.TIMEOUT, null, NetTillerRollbackOutcome.Unknown));
		Assert.Throws<ArgumentOutOfRangeException>(() => NetTillerFailure.FormatReason(DeviceErrorCodes.TIMEOUT, "x", (NetTillerRollbackOutcome)9));
		Assert.Throws<ArgumentException>(() => NetTillerFailure.FormatReason("Bad Code", "x", NetTillerRollbackOutcome.RolledBack));
	}

	/// <summary>
	/// Verifies that the token does not disturb the code: a reader that predates the token, and <see cref="NetTillerFailure.TryGetCode"/>, still find the code and the retry class.
	/// </summary>
	[Fact]
	public void TryGetCode_ReasonWithARollbackToken_StillFindsTheCode()
	{
		// Arrange
		StepFailureException failure = NetTillerFailure.Create(DeviceErrorCodes.CONFIG_REJECTED, "rejected", NetTillerRollbackOutcome.RolledBack, "System.Exception");

		// Act
		bool found = NetTillerFailure.TryGetCode(failure, out string? code);

		// Assert
		Assert.True(found);
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, code);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
		Assert.False(NetTillerFailure.TryParseReason("[NT:Rollback=RolledBack] only a token", out _));
		Assert.Equal("System.Exception", failure.FailureDetails!.ErrorType);
	}

	/// <summary>
	/// Verifies that the rollback outcome is read from every shape a failure takes: the message, the structured failure details with an inner failure, a step
	/// failure exception, an aggregate, and an inner exception.
	/// </summary>
	[Fact]
	public void GetRollbackOutcome_ReadsEveryShapeOfAFailure()
	{
		// Arrange
		string rolledBack = NetTillerFailure.FormatReason(DeviceErrorCodes.TIMEOUT, "x", NetTillerRollbackOutcome.RolledBack);
		string failed = NetTillerFailure.FormatReason(DeviceErrorCodes.TIMEOUT, "x", NetTillerRollbackOutcome.Unknown, partiallyApplied: false, rollbackAttempted: true);
		FailureDetails inner = new("System.Exception", failed, null, null, isNonRetriable: false);
		FailureDetails outer = new("System.Exception", "The step failed.", null, inner, isNonRetriable: false);

		// Act & Assert
		Assert.Equal(NetTillerRollbackOutcome.RolledBack, NetTillerFailure.GetRollbackOutcome(StepFailed(rolledBack)));
		Assert.Equal(NetTillerRollbackOutcome.Unknown, NetTillerFailure.GetRollbackOutcome(StepFailed("plain", outer)));
		Assert.Equal(NetTillerRollbackOutcome.RolledBack, NetTillerFailure.GetRollbackOutcome(new StepFailureException(rolledBack, (FailureDetails?)null)));
		Assert.Equal(NetTillerRollbackOutcome.Unknown, NetTillerFailure.GetRollbackOutcome(new AggregateException(new InvalidOperationException("no"), StepFailed(failed))));
		Assert.Equal(NetTillerRollbackOutcome.RolledBack, NetTillerFailure.GetRollbackOutcome(new InvalidOperationException("outer", StepFailed(rolledBack))));
	}

	/// <summary>
	/// Verifies that a failure without a token, a null exception, and a reason that quotes the token's words without its exact shape all read as nothing to undo, and that the cautious token wins when a reason
	/// carries several: failed over unknown over rolled back, so a reason is never read as a rollback in effect when it also says that one failed.
	/// </summary>
	[Fact]
	public void GetRollbackOutcome_WithoutAToken_IsNotNeeded_AndTheMostCautiousTokenWins()
	{
		// Act & Assert
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(null));
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(StepFailed("[NT:Timeout] no prompt")));
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(StepFailed("[NT:Timeout] Rollback=RolledBack without brackets")));
		Assert.Equal(NetTillerRollbackOutcome.Unknown, NetTillerFailure.GetRollbackOutcome(StepFailed("[NT:Timeout] [NT:Rollback=RolledBack] [NT:Rollback=Failed] both")));
		Assert.Equal(NetTillerRollbackOutcome.Unknown, NetTillerFailure.GetRollbackOutcome(StepFailed("[NT:Timeout] [NT:Rollback=RolledBack] [NT:Rollback=Unknown] both")));
	}

	/// <summary>
	/// Verifies that the token of the earlier contract version, which reported a successful rollback as <c>Applied</c>, is not recognized: such a reason reads as nothing to undo and as no attempt, never
	/// as a rollback in effect, so a history written under that version is not mistaken for one written under the current three-state contract.
	/// </summary>
	[Fact]
	public void GetRollbackOutcome_WithTheLegacyAppliedToken_IsNotRecognized()
	{
		// Arrange
		StepFailedException legacy = StepFailed("[NT:Timeout] [NT:Rollback=Applied] no prompt");

		// Act & Assert
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(legacy));
		Assert.False(NetTillerFailure.IsRollbackAttempted(legacy));
		Assert.True(NetTillerFailure.TryGetCode(legacy, out string? code));
		Assert.Equal(DeviceErrorCodes.TIMEOUT, code);
	}

	/// <summary>
	/// Verifies, for every shape of a failure, that an attempt is told from the other cases: a rollback in effect and one that was sent and failed are attempts, one that was never sent and a failure without a token are not.
	/// </summary>
	/// <param name="rollback">What is left on the device.</param>
	/// <param name="attempted">Whether rollback lines were sent and did not succeed.</param>
	/// <param name="expected">Whether the failure reads as an attempt.</param>
	[Theory]
	[InlineData(NetTillerRollbackOutcome.RolledBack, false, true)]
	[InlineData(NetTillerRollbackOutcome.Unknown, true, true)]
	[InlineData(NetTillerRollbackOutcome.Unknown, false, false)]
	[InlineData(NetTillerRollbackOutcome.NotNeeded, false, false)]
	public void IsRollbackAttempted_SaysWhetherRollbackLinesWereSent(NetTillerRollbackOutcome rollback, bool attempted, bool expected)
	{
		// Arrange
		StepFailureException failure = NetTillerFailure.Create(DeviceErrorCodes.TIMEOUT, "x", rollback, partiallyApplied: false, rollbackAttempted: attempted);

		// Act & Assert
		Assert.Equal(expected, NetTillerFailure.IsRollbackAttempted(failure));
		Assert.Equal(expected, NetTillerFailure.IsRollbackAttempted(StepFailed(failure.Message)));
		Assert.False(NetTillerFailure.IsRollbackAttempted(null));
	}

	/// <summary>
	/// Verifies that the rollback outcome of a failure is one of three states that tell the cases apart which two booleans could not, and that each survives the reason format. Nothing had been applied
	/// (<see cref="NetTillerRollbackOutcome.NotNeeded"/>), the rollback is in effect (<see cref="NetTillerRollbackOutcome.RolledBack"/>), and the device state could not be established
	/// (<see cref="NetTillerRollbackOutcome.Unknown"/>, whether a rollback was sent and failed or none was possible). The step layer fills the states from what the library reports; the same cases run through the
	/// steps in the step tests.
	/// </summary>
	/// <param name="rollback">The outcome written into the reason.</param>
	/// <param name="attempted">Whether rollback lines were sent.</param>
	[Theory]
	[InlineData(NetTillerRollbackOutcome.NotNeeded, false)]
	[InlineData(NetTillerRollbackOutcome.RolledBack, true)]
	[InlineData(NetTillerRollbackOutcome.Unknown, true)]
	[InlineData(NetTillerRollbackOutcome.Unknown, false)]
	public void RollbackOutcome_ThreeState_SurvivesTheReasonFormat(NetTillerRollbackOutcome rollback, bool attempted)
	{
		// Arrange
		StepFailureException failure = NetTillerFailure.Create(DeviceErrorCodes.CONFIG_REJECTED, "rejected", rollback, partiallyApplied: rollback == NetTillerRollbackOutcome.Unknown, rollbackAttempted: attempted);

		// Act
		NetTillerRollbackOutcome read = NetTillerFailure.GetRollbackOutcome(StepFailed(failure.Message));

		// Assert
		Assert.Equal(rollback, read);
		Assert.Equal(rollback == NetTillerRollbackOutcome.Unknown, NetTillerFailure.IsPartiallyApplied(failure));
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, NetTillerFailure.TryGetCode(failure, out string? code) ? code : null);
	}

	#endregion

	#region Output limit code

	/// <summary>
	/// Verifies the additive code for a read that hit the worker's buffer limit: its PascalCase value, that it is a known code, that it is non-retriable,
	/// and that a reason that carries it is read back as such in every shape a failure takes.
	/// </summary>
	[Fact]
	public void OutputLimitExceeded_IsAKnownNonRetriableCode()
	{
		// Arrange
		StepFailureException failure = NetTillerFailure.Create(DeviceErrorCodes.OUTPUT_LIMIT_EXCEEDED, "The device sent more than 16777216 characters.");

		// Act
		bool found = NetTillerFailure.TryGetCode(failure, out string? code);

		// Assert
		Assert.Equal("OutputLimitExceeded", DeviceErrorCodes.OUTPUT_LIMIT_EXCEEDED);
		Assert.True(DeviceErrorCodes.IsKnown("OutputLimitExceeded"));
		Assert.True(found);
		Assert.Equal(DeviceErrorCodes.OUTPUT_LIMIT_EXCEEDED, code);
		Assert.True(NetTillerFailure.IsNonRetriableCode(code));
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
		Assert.True(NetTillerFailure.IsNonRetriable(StepFailed("[NT:OutputLimitExceeded] flood")));
	}

	#endregion

	#region Partial token

	/// <summary>
	/// Verifies the reason format with the partial token: after the rollback token, before the message, and exactly the older formats when the flag is off.
	/// </summary>
	[Theory]
	[InlineData(NetTillerRollbackOutcome.NotNeeded, false, false, "[NT:Timeout] no prompt")]
	[InlineData(NetTillerRollbackOutcome.NotNeeded, true, false, "[NT:Timeout] [NT:Partial=Yes] no prompt")]
	[InlineData(NetTillerRollbackOutcome.RolledBack, false, false, "[NT:Timeout] [NT:Rollback=RolledBack] no prompt")]
	[InlineData(NetTillerRollbackOutcome.RolledBack, true, false, "[NT:Timeout] [NT:Rollback=RolledBack] [NT:Partial=Yes] no prompt")]
	[InlineData(NetTillerRollbackOutcome.Unknown, true, true, "[NT:Timeout] [NT:Rollback=Failed] [NT:Partial=Yes] no prompt")]
	[InlineData(NetTillerRollbackOutcome.Unknown, true, false, "[NT:Timeout] [NT:Rollback=Unknown] [NT:Partial=Yes] no prompt")]
	public void FormatReason_WithThePartialFlag_PutsTheTokenAfterTheRollbackToken(NetTillerRollbackOutcome rollback, bool partiallyApplied, bool attempted, string expected)
	{
		// Act
		string reason = NetTillerFailure.FormatReason(DeviceErrorCodes.TIMEOUT, "no prompt", rollback, partiallyApplied, attempted);

		// Assert
		Assert.Equal(expected, reason);
		Assert.Equal(NetTillerFailure.FormatReason(DeviceErrorCodes.TIMEOUT, "no prompt", rollback), NetTillerFailure.FormatReason(DeviceErrorCodes.TIMEOUT, "no prompt", rollback, partiallyApplied: false));
	}

	/// <summary>
	/// Verifies that a reason that is only tokens, a null message, and the argument guards behave as documented.
	/// </summary>
	[Fact]
	public void FormatReason_WithThePartialFlagAndNoMessageOrABadArgument_BehavesAsDocumented()
	{
		// Act & Assert
		Assert.Equal("[NT:Timeout] [NT:Partial=Yes]", NetTillerFailure.FormatReason(DeviceErrorCodes.TIMEOUT, null, NetTillerRollbackOutcome.NotNeeded, partiallyApplied: true));
		Assert.Throws<ArgumentOutOfRangeException>(() => NetTillerFailure.FormatReason(DeviceErrorCodes.TIMEOUT, "x", (NetTillerRollbackOutcome)9, partiallyApplied: true));
		Assert.Throws<ArgumentException>(() => NetTillerFailure.FormatReason("Bad Code", "x", NetTillerRollbackOutcome.RolledBack, partiallyApplied: true));
	}

	/// <summary>
	/// Verifies that the token does not disturb the code, the retry class, the rollback outcome, or the error type, and that a reader that predates it still finds them.
	/// </summary>
	[Fact]
	public void Create_WithThePartialFlag_KeepsTheCodeTheRollbackAndTheErrorType()
	{
		// Act
		StepFailureException failure = NetTillerFailure.Create(DeviceErrorCodes.CONFIG_REJECTED, "rejected", NetTillerRollbackOutcome.Unknown, partiallyApplied: true, rollbackAttempted: true, "System.Exception");

		// Assert
		Assert.True(NetTillerFailure.TryGetCode(failure, out string? code));
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, code);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
		Assert.Equal(NetTillerRollbackOutcome.Unknown, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.True(NetTillerFailure.IsRollbackAttempted(failure));
		Assert.True(NetTillerFailure.IsPartiallyApplied(failure));
		Assert.Equal("System.Exception", failure.FailureDetails!.ErrorType);
		Assert.False(NetTillerFailure.TryParseReason("[NT:Partial=Yes] only a token", out _));
		Assert.False(NetTillerFailure.IsPartiallyApplied(NetTillerFailure.Create(DeviceErrorCodes.CONFIG_REJECTED, "rejected", NetTillerRollbackOutcome.Unknown)));
	}

	/// <summary>
	/// Verifies that the flag is read from every shape a failure takes: the message, the structured failure details with an inner failure, a step failure
	/// exception, an aggregate, and an inner exception.
	/// </summary>
	[Fact]
	public void IsPartiallyApplied_ReadsEveryShapeOfAFailure()
	{
		// Arrange
		string partial = NetTillerFailure.FormatReason(DeviceErrorCodes.TIMEOUT, "x", NetTillerRollbackOutcome.Unknown, partiallyApplied: true, rollbackAttempted: true);
		FailureDetails inner = new("System.Exception", partial, null, null, isNonRetriable: false);
		FailureDetails outer = new("System.Exception", "The step failed.", null, inner, isNonRetriable: false);

		// Act & Assert
		Assert.True(NetTillerFailure.IsPartiallyApplied(StepFailed(partial)));
		Assert.True(NetTillerFailure.IsPartiallyApplied(StepFailed("plain", outer)));
		Assert.True(NetTillerFailure.IsPartiallyApplied(new StepFailureException(partial, (FailureDetails?)null)));
		Assert.True(NetTillerFailure.IsPartiallyApplied(new AggregateException(new InvalidOperationException("no"), StepFailed(partial))));
		Assert.True(NetTillerFailure.IsPartiallyApplied(new InvalidOperationException("outer", StepFailed(partial))));
	}

	/// <summary>
	/// Verifies that no token, a null exception, and a reason that quotes the token's words without its exact shape all read as not partial (the absence of
	/// the token is not a statement about the device).
	/// </summary>
	[Fact]
	public void IsPartiallyApplied_WithoutAToken_IsFalse()
	{
		// Act & Assert
		Assert.False(NetTillerFailure.IsPartiallyApplied(null));
		Assert.False(NetTillerFailure.IsPartiallyApplied(StepFailed("[NT:Timeout] no prompt")));
		Assert.False(NetTillerFailure.IsPartiallyApplied(StepFailed("[NT:Timeout] Partial=Yes without brackets")));
		Assert.False(NetTillerFailure.IsPartiallyApplied(new InvalidOperationException("[NT:Timeout] [NT:Rollback=Failed] rolled back")));
	}

	#endregion
}
