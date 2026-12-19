// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// Tests of the failure data of <see cref="NetTillerException"/>: the classification table, the values derived from the data an exception carries, the override at a throw site, and the
/// completeness of the table.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class FailureClassificationTests
{
	/// <summary>Creates the exception a type name stands for, with the constructors the throw sites use.</summary>
	/// <param name="typeName">The simple type name.</param>
	/// <returns>A new exception.</returns>
	private static NetTillerException Create(string typeName) => typeName switch
	{
		nameof(NetTillerException) => new NetTillerException("unclassified"),
		nameof(DeviceAuthenticationException) => new DeviceAuthenticationException("auth"),
		nameof(DeviceBusyException) => new DeviceBusyException("busy"),
		nameof(DeviceCommitOutcomeUnknownException) => new DeviceCommitOutcomeUnknownException("commit"),
		nameof(DeviceConfigException) => new DeviceConfigException("config"),
		nameof(DeviceConnectionException) => new DeviceConnectionException("connection"),
		nameof(DeviceConnectTimeoutException) => new DeviceConnectTimeoutException("connect timeout"),
		nameof(DeviceFileTransferException) => new DeviceFileTransferException("transfer"),
		nameof(DeviceHostKeyException) => new DeviceHostKeyException("host key"),
		nameof(DeviceModeException) => new DeviceModeException("mode"),
		nameof(DeviceOutputLimitExceededException) => new DeviceOutputLimitExceededException("limit"),
		nameof(DevicePromptNotFoundException) => new DevicePromptNotFoundException("prompt"),
		nameof(DeviceReadException) => new DeviceReadException("read"),
		nameof(DeviceReadTimeoutException) => new DeviceReadTimeoutException("read timeout"),
		nameof(DeviceUnsupportedException) => new DeviceUnsupportedException("unsupported"),
		nameof(DeviceLeaseStoreException) => new DeviceLeaseStoreException("lease store"),
		nameof(DeviceAuthorizationException) => new DeviceAuthorizationException("authorization"),
		nameof(DeviceProtocolException) => new DeviceProtocolException("protocol"),
		_ => throw new ArgumentOutOfRangeException(nameof(typeName), typeName, "No factory for this exception type."),
	};

	/// <summary>
	/// Verifies the classification of every exception type: its kind, whether repeating can succeed, and what it did to the device.
	/// </summary>
	[Theory]
	[InlineData(nameof(NetTillerException), NetTillerFailureKind.Unknown, false, DeviceStateImpact.Unknown)]
	[InlineData(nameof(DeviceAuthenticationException), NetTillerFailureKind.AuthenticationFailed, false, DeviceStateImpact.None)]
	[InlineData(nameof(DeviceBusyException), NetTillerFailureKind.DeviceBusy, true, DeviceStateImpact.None)]
	[InlineData(nameof(DeviceCommitOutcomeUnknownException), NetTillerFailureKind.CommitOutcomeUnknown, false, DeviceStateImpact.Unknown)]
	[InlineData(nameof(DeviceConfigException), NetTillerFailureKind.ConfigRejected, false, DeviceStateImpact.Unknown)]
	[InlineData(nameof(DeviceConnectionException), NetTillerFailureKind.ConnectFailed, true, DeviceStateImpact.Unknown)]
	[InlineData(nameof(DeviceConnectTimeoutException), NetTillerFailureKind.ConnectTimeout, true, DeviceStateImpact.None)]
	[InlineData(nameof(DeviceFileTransferException), NetTillerFailureKind.FileTransferFailed, true, DeviceStateImpact.Unknown)]
	[InlineData(nameof(DeviceHostKeyException), NetTillerFailureKind.HostKeyRejected, false, DeviceStateImpact.None)]
	[InlineData(nameof(DeviceModeException), NetTillerFailureKind.ModeChangeFailed, false, DeviceStateImpact.Unknown)]
	[InlineData(nameof(DeviceOutputLimitExceededException), NetTillerFailureKind.OutputLimitExceeded, false, DeviceStateImpact.Unknown)]
	[InlineData(nameof(DevicePromptNotFoundException), NetTillerFailureKind.PromptNotFound, true, DeviceStateImpact.None)]
	[InlineData(nameof(DeviceReadException), NetTillerFailureKind.ReadFailed, true, DeviceStateImpact.Unknown)]
	[InlineData(nameof(DeviceReadTimeoutException), NetTillerFailureKind.ReadTimeout, true, DeviceStateImpact.Unknown)]
	[InlineData(nameof(DeviceUnsupportedException), NetTillerFailureKind.Unsupported, false, DeviceStateImpact.None)]
	[InlineData(nameof(DeviceLeaseStoreException), NetTillerFailureKind.LeaseStoreUnavailable, true, DeviceStateImpact.None)]
	[InlineData(nameof(DeviceAuthorizationException), NetTillerFailureKind.AuthorizationDenied, false, DeviceStateImpact.None)]
	[InlineData(nameof(DeviceProtocolException), NetTillerFailureKind.ProtocolError, false, DeviceStateImpact.Unknown)]
	public void Properties_OfEachExceptionType_FollowTheTable(string typeName, NetTillerFailureKind kind, bool retriable, DeviceStateImpact impact)
	{
		// Arrange
		NetTillerException exception = Create(typeName);

		// Act / Assert
		Assert.Equal(kind, exception.FailureKind);
		Assert.Equal(retriable, exception.IsRetriable);
		Assert.Equal(impact, exception.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that every theory row above exists for exactly the types of the table, so a type cannot be added to the table without a row here.
	/// </summary>
	[Fact]
	public void Theory_CoversExactlyTheClassifiedTypes()
	{
		// Arrange
		string source = File.ReadAllText(Path.Combine(ContractSources.TestsDirectory, "Contracts", nameof(FailureClassificationTests) + ".cs"));

		// Act
		string[] rows = [.. NetTillerFailureTable.ClassifiedTypeNames.Where(name => source.Contains($"[InlineData(nameof({name}), ", StringComparison.Ordinal))];

		// Assert
		Assert.Equal(NetTillerFailureTable.ClassifiedTypeNames.Order(StringComparer.Ordinal), rows.Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies that the table names exactly the exception classes declared in the Exceptions folder: a new exception class without a row fails here.
	/// </summary>
	[Fact]
	public void ClassifiedTypeNames_MatchTheExceptionClassesOfTheExceptionsFolder()
	{
		// Arrange
		string folder = Path.Combine(ContractSources.ProductDirectory, "Exceptions");

		// Act
		string[] declared =
		[
			.. Directory.EnumerateFiles(folder, "*.cs")
				.SelectMany(static file => ExceptionClass().Matches(File.ReadAllText(file)).Select(static match => match.Groups["name"].Value))
				.Order(StringComparer.Ordinal),
		];

		// Assert
		Assert.Equal(declared, NetTillerFailureTable.ClassifiedTypeNames.Order(StringComparer.Ordinal));
		Assert.Equal(18, declared.Length);
	}

	/// <summary>
	/// Verifies that each classified type has its own arm in the table, by checking that the arm is spelled out in the source of the table.
	/// </summary>
	[Fact]
	public void Table_HasAnArmForEveryClassifiedTypeExceptTheFallback()
	{
		// Arrange
		string table = ContractSources.ReadProduct("Exceptions/NetTillerFailureTable.cs");

		// Act
		string[] withoutArm = [.. NetTillerFailureTable.ClassifiedTypeNames.Where(name => name != nameof(NetTillerException) && !table.Contains($"\t\t\t{name} ", StringComparison.Ordinal) && !table.Contains($"\t\t\t{name} {{", StringComparison.Ordinal))];

		// Assert
		Assert.Empty(withoutArm);
	}

	/// <summary>
	/// Verifies that a data property set after construction is taken into account, because the table is read when a property is read.
	/// </summary>
	[Fact]
	public void Impact_OfAConfigRejection_FollowsTheRetainedLineCount()
	{
		// Arrange
		DeviceConfigException unknown = new("config");
		DeviceConfigException none = new("config") { RetainedLineCount = 0 };
		DeviceConfigException changed = new("config") { RetainedLineCount = 3 };
		DeviceConfigException recorded = new("config");

		// No driver reports fewer than no lines; a caller can set it, and it says nothing about the device.
		DeviceConfigException negative = new("config") { RetainedLineCount = -1 };

		// Act
		recorded.RecordRetainedLineCount(2);

		// Assert
		Assert.Equal(DeviceStateImpact.Unknown, unknown.DeviceStateImpact);
		Assert.Equal(DeviceStateImpact.None, none.DeviceStateImpact);
		Assert.Equal(DeviceStateImpact.Changed, changed.DeviceStateImpact);
		Assert.Equal(DeviceStateImpact.Changed, recorded.DeviceStateImpact);
		Assert.Equal(DeviceStateImpact.Unknown, negative.DeviceStateImpact);
		DeviceConfigException[] all = [unknown, none, changed, recorded, negative];
		Assert.All(all, static exception => Assert.Equal(NetTillerFailureKind.ConfigRejected, exception.FailureKind));
	}

	/// <summary>
	/// Verifies that a commit that completed and was followed by a failing step is a known change, and that one whose outcome is not known stays unknown, and neither is retriable.
	/// </summary>
	[Fact]
	public void Impact_OfACommitOutcome_IsChangedOnlyWhenTheCommitWasConfirmed()
	{
		// Arrange
		DeviceCommitOutcomeUnknownException unknown = new("commit");
		DeviceCommitOutcomeUnknownException confirmed = new("commit") { CommitConfirmed = true };

		// Assert
		Assert.Equal(DeviceStateImpact.Unknown, unknown.DeviceStateImpact);
		Assert.Equal(DeviceStateImpact.Changed, confirmed.DeviceStateImpact);
		Assert.False(unknown.IsRetriable);
		Assert.False(confirmed.IsRetriable);
		Assert.Equal(NetTillerFailureKind.CommitOutcomeUnknown, confirmed.FailureKind);
	}

	/// <summary>
	/// Verifies that a failed enable mode is an authentication failure that is never retried (a retry can lock the account), and that a failed configuration mode is a mode failure.
	/// </summary>
	[Fact]
	public void Kind_OfAModeFailure_DependsOnTheModeThatFailed()
	{
		// Arrange
		DeviceModeException enable = new("mode") { Kind = DeviceModeKind.Enable };
		DeviceModeException config = new("mode") { Kind = DeviceModeKind.Config };

		// Assert
		Assert.Equal(NetTillerFailureKind.AuthenticationFailed, enable.FailureKind);
		Assert.False(enable.IsRetriable);
		Assert.Equal(DeviceStateImpact.None, enable.DeviceStateImpact);
		Assert.Equal(NetTillerFailureKind.ModeChangeFailed, config.FailureKind);
		Assert.False(config.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, config.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that a throw site that knows more than the type says can override each value, and that an override does not leak to other values.
	/// </summary>
	[Fact]
	public void Override_AtTheThrowSite_ReplacesOnlyTheValueItSets()
	{
		// Act
		DeviceConnectionException beforeAnythingWasSent = new("closed before the banner") { DeviceStateImpact = DeviceStateImpact.None };
		DeviceReadTimeoutException afterAWrite = new("read timeout") { IsRetriable = false, FailureKind = NetTillerFailureKind.CommitOutcomeUnknown };

		// Assert
		Assert.Equal(DeviceStateImpact.None, beforeAnythingWasSent.DeviceStateImpact);
		Assert.True(beforeAnythingWasSent.IsRetriable);
		Assert.Equal(NetTillerFailureKind.ConnectFailed, beforeAnythingWasSent.FailureKind);
		Assert.False(afterAWrite.IsRetriable);
		Assert.Equal(NetTillerFailureKind.CommitOutcomeUnknown, afterAWrite.FailureKind);
		Assert.Equal(DeviceStateImpact.Unknown, afterAWrite.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that an exception type outside the table (a subclass in another assembly) takes the row of its nearest listed base type, and that a direct subclass of the base is unclassified.
	/// </summary>
	[Fact]
	public void Subclass_OutsideTheTable_TakesTheRowOfItsNearestListedBase()
	{
		// Arrange
		ThirdPartyReadFailure read = new();
		ThirdPartyFailure plain = new();

		// Assert
		Assert.Equal(NetTillerFailureKind.ReadFailed, read.FailureKind);
		Assert.True(read.IsRetriable);
		Assert.Equal(NetTillerFailureKind.Unknown, plain.FailureKind);
		Assert.False(plain.IsRetriable);
	}

	/// <summary>
	/// Verifies the documented consumer rule: a read timeout is retriable and has an unknown impact, so a caller that repeats non-idempotent operations must check both.
	/// </summary>
	[Fact]
	public void ReadTimeout_IsRetriableButNotSafeToRepeatBlindly()
	{
		// Arrange
		DeviceReadTimeoutException timeout = new("timeout");

		// Assert
		Assert.True(timeout.IsRetriable);
		Assert.NotEqual(DeviceStateImpact.None, timeout.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies the rules for retriability as data: output beyond the limit and an unknown commit outcome are not retried, a connect timeout and a busy device are.
	/// </summary>
	[Fact]
	public void Retriability_FollowsTheRules()
	{
		// Assert
		Assert.False(new DeviceOutputLimitExceededException("limit").IsRetriable);
		Assert.False(new DeviceCommitOutcomeUnknownException("commit").IsRetriable);
		Assert.False(new DeviceAuthenticationException("auth").IsRetriable);
		Assert.False(new DeviceHostKeyException("host key").IsRetriable);
		Assert.True(new DeviceConnectTimeoutException("timeout").IsRetriable);
		Assert.True(new DeviceBusyException("busy").IsRetriable);
		Assert.True(new DeviceConnectionException("closed before the banner").IsRetriable);
	}

	/// <summary>
	/// Verifies that reading the failure data does not change what the exception says: the message stays the fixed text of the throw site.
	/// </summary>
	[Fact]
	public void Properties_DoNotChangeTheMessage()
	{
		// Arrange
		DeviceReadTimeoutException exception = new("The device did not answer in time.");

		// Act
		_ = exception.FailureKind;
		_ = exception.IsRetriable;
		_ = exception.DeviceStateImpact;

		// Assert
		Assert.Equal("The device did not answer in time.", exception.Message);
	}

	/// <summary>
	/// Verifies that the numeric values of the three small enumerations stay fixed, because callers store them (for example in the history of a workflow).
	/// </summary>
	[Fact]
	public void Enumerations_KeepTheirNumericValues()
	{
		// Assert
		Assert.Equal(0, (int)NetTillerFailureKind.Unknown);
		Assert.Equal(0, (int)DeviceStateImpact.None);
		Assert.Equal(1, (int)DeviceStateImpact.Unknown);
		Assert.Equal(2, (int)DeviceStateImpact.Changed);
		Assert.Equal(0, (int)VerifyOutcome.Verified);
		Assert.Equal(1, (int)VerifyOutcome.Unverifiable);
		Assert.Equal(2, (int)VerifyOutcome.Mismatch);
	}

	[GeneratedRegex(@"^public (?:sealed |abstract )?class (?<name>\w+Exception)\b", RegexOptions.Multiline | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 5000)]
	private static partial Regex ExceptionClass();

	[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "A test double that proves that classification follows the nearest listed base type.")]
	[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "A test double that proves that classification follows the nearest listed base type.")]
	private sealed class ThirdPartyReadFailure : DeviceReadException;

	[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "A test double that proves that an unlisted direct subclass is unclassified.")]
	[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "A test double that proves that an unlisted direct subclass is unclassified.")]
	private sealed class ThirdPartyFailure : NetTillerException;
}
