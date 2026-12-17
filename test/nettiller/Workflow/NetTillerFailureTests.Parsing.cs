// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow;

public sealed partial class NetTillerFailureTests
{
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
	[InlineData(DeviceErrorCodes.AUTHORIZATION_DENIED, true)]
	[InlineData(DeviceErrorCodes.PROTOCOL_ERROR, true)]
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
}
