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
public sealed partial class NetTillerFailureTests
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
		DeviceErrorCodes.AUTHORIZATION_DENIED,
		DeviceErrorCodes.PROTOCOL_ERROR,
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
}
