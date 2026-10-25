// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Activities.Internal;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Tests that a read failure of the library (<see cref="DeviceReadException"/>: the channel was closed by the device, a pattern of the driver could not be evaluated) has a code of its own,
/// <see cref="DeviceErrorCodes.READ_FAILED"/>, and is not reported as an unclassified defect.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerReadFailedCodeTests
{
	private const string OPERATION = NetTillerOperations.COMMAND_SEND;

	/// <summary>
	/// Gets the shapes of a read failure that is not a read timeout.
	/// </summary>
	public static TheoryData<DeviceReadException> ReadFailures =>
	[
		new DeviceReadException("The channel was closed by the remote device."),
		new DeviceReadException("The channel was closed by the remote device.", new IOException("closed")),
		new DeviceReadException("Regular expression evaluation timed out.", new RegexMatchTimeoutException()),
	];

	/// <summary>
	/// Verifies the wire value of the code, that the code is one of the defined codes, and that it is not final: the library says a read failure can be repeated.
	/// </summary>
	[Fact]
	public void ReadFailed_IsADefinedRetriableCodeWithTheWireValueOfTheFailureKind()
	{
		// Arrange
		string wireValue = DeviceErrorCodes.READ_FAILED;

		// Act
		bool known = DeviceErrorCodes.IsKnown(wireValue);
		bool nonRetriable = NetTillerFailure.IsNonRetriableCode(wireValue);

		// Assert
		Assert.Equal(nameof(NetTillerFailureKind.ReadFailed), wireValue);
		Assert.True(known);
		Assert.False(nonRetriable);
		Assert.False(NetTillerFailureMapper.IsTransportFailure(wireValue));
	}

	/// <summary>
	/// Verifies that every read failure that is not a timeout maps to the read failed code.
	/// </summary>
	/// <param name="exception">The read failure.</param>
	[Theory]
	[MemberData(nameof(ReadFailures))]
	public void CodeFor_AReadFailure_IsReadFailed(DeviceReadException exception)
	{
		// Act
		string code = NetTillerFailureMapper.CodeFor(exception);

		// Assert
		Assert.Equal(DeviceErrorCodes.READ_FAILED, code);
	}

	/// <summary>
	/// Verifies the pattern timeout code: a pattern timeout that Core reports as not retriable gets it, and it is a code a retry policy gives up on.
	/// </summary>
	[Fact]
	public void CodeFor_APatternTimeoutThatIsNotRetriable_IsTheNonRetriablePatternTimeoutCode()
	{
		// Arrange
		DeviceReadException timeout = new("Regular expression evaluation timed out.", new RegexMatchTimeoutException()) { IsRetriable = false };

		// Act
		string code = NetTillerFailureMapper.CodeFor(timeout);

		// Assert
		Assert.Equal("PatternTimeout", code);
		Assert.Equal(DeviceErrorCodes.PATTERN_TIMEOUT, code);
		Assert.True(DeviceErrorCodes.IsKnown(code));
		Assert.True(NetTillerFailure.IsNonRetriableCode(code));
		Assert.False(NetTillerFailureMapper.IsTransportFailure(code));
	}

	/// <summary>
	/// Verifies that a read failure that Core reports as not retriable for another reason than a pattern (a reply that stopped at a pager, a read that failed after something that changes the device was sent) gets a code of its own that a
	/// retry policy gives up on.
	/// </summary>
	[Fact]
	public void CodeFor_AReadFailureThatIsNotRetriable_IsReadIncomplete()
	{
		// Act
		string code = NetTillerFailureMapper.CodeFor(new DeviceReadException("The output stopped at the pager.") { IsRetriable = false });

		// Assert
		Assert.Equal("ReadIncomplete", code);
		Assert.Equal(DeviceErrorCodes.READ_INCOMPLETE, code);
		Assert.True(DeviceErrorCodes.IsKnown(code));
		Assert.True(NetTillerFailure.IsNonRetriableCode(code));
		Assert.False(NetTillerFailureMapper.IsTransportFailure(code));
	}

	/// <summary>
	/// Verifies that a timeout, a lost connection or a lost prompt that Core reports as not retriable, which it does after something that may change the device was sent, has a final code of its own, and that a failure that says it left the
	/// device untouched, a retriable one, and a refused login or host key keep the code of their type.
	/// </summary>
	[Fact]
	public void CodeFor_AFailureAfterAChange_HasItsOwnFinalCode()
	{
		// Arrange: the library marks a failure after a change as not retriable, and gives it an impact other than None.
		(Exception Failure, string Code)[] rows =
		[
			(new DeviceReadTimeoutException("The read timed out.") { IsRetriable = false, DeviceStateImpact = DeviceStateImpact.Unknown }, "TimeoutAfterChange"),
			(new DeviceConnectTimeoutException("The connection timed out.") { IsRetriable = false, DeviceStateImpact = DeviceStateImpact.Unknown }, "TimeoutAfterChange"),
			(new DeviceConnectionException("The connection was lost.") { IsRetriable = false, DeviceStateImpact = DeviceStateImpact.Changed }, "ConnectionLostAfterChange"),
			(new DevicePromptNotFoundException("No prompt.") { IsRetriable = false, DeviceStateImpact = DeviceStateImpact.Unknown }, "PromptLostAfterChange"),
			(new DeviceReadTimeoutException("The read timed out."), "Timeout"),
			(new DeviceConnectTimeoutException("The connection timed out."), "Timeout"),
			(new DeviceConnectionException("The connection was lost."), "ConnectFailed"),
			(new DevicePromptNotFoundException("No prompt."), "PromptNotFound"),
			(new DeviceConnectionException("Refused before anything was sent.") { IsRetriable = false, DeviceStateImpact = DeviceStateImpact.None }, "ConnectFailed"),
			(new DevicePromptNotFoundException("No prompt.") { IsRetriable = false, DeviceStateImpact = DeviceStateImpact.None }, "PromptNotFound"),
			(new DeviceAuthenticationException("Refused.") { DeviceStateImpact = DeviceStateImpact.Unknown }, "AuthFailed"),
			(new DeviceHostKeyException("Refused.") { DeviceStateImpact = DeviceStateImpact.Unknown }, "HostKeyRejected"),
		];

		// Act
		string[] codes = [.. rows.Select(static row => NetTillerFailureMapper.CodeFor(row.Failure))];

		// Assert
		Assert.Equal(rows.Select(static row => row.Code), codes);
		Assert.All(["TimeoutAfterChange", "ConnectionLostAfterChange", "PromptLostAfterChange"], static code =>
		{
			Assert.True(DeviceErrorCodes.IsKnown(code));
			Assert.True(NetTillerFailure.IsNonRetriableCode(code));
		});
	}

	/// <summary>
	/// Verifies that a read timeout, which is also a read failure, keeps the timeout code.
	/// </summary>
	[Fact]
	public void CodeFor_AReadTimeout_StaysTimeout()
	{
		// Act
		string code = NetTillerFailureMapper.CodeFor(new DeviceReadTimeoutException("The read timed out."));

		// Assert
		Assert.Equal(DeviceErrorCodes.TIMEOUT, code);
	}

	/// <summary>
	/// Verifies that the type name of a read failure that a probe result reports maps to the read failed code, with or without a namespace.
	/// </summary>
	/// <param name="typeName">The exception type name Core reports.</param>
	[Theory]
	[InlineData("DeviceReadException")]
	[InlineData("GoldBull.NetTiller.Core.DeviceReadException")]
	public void CodeForKind_TheTypeNameOfAReadFailure_IsReadFailed(string typeName)
	{
		// Act
		string code = NetTillerFailureMapper.CodeForKind(typeName);

		// Assert
		Assert.Equal(DeviceErrorCodes.READ_FAILED, code);
		Assert.Equal(DeviceFailureKind.ReadFailed, NetTillerFailureMapper.KindForTypeName(typeName));
	}

	/// <summary>
	/// Verifies that the failure data of a read failure is the data of the library: the read failed category, retriable.
	/// </summary>
	[Fact]
	public void Describe_AReadFailure_CarriesTheReadFailedCodeAndTheLibraryData()
	{
		// Arrange
		NetTillerActivityExecutor executor = TestHarness.Executor();

		// Act
		NetTillerFailureInfo info = executor.Describe(new DeviceReadException("The channel was closed by the remote device."));

		// Assert
		Assert.Equal(DeviceErrorCodes.READ_FAILED, info.Code);
		Assert.Equal(DeviceFailureKind.ReadFailed, info.Kind);
		Assert.True(info.IsRetriable);
	}

	/// <summary>
	/// Verifies that an activity that fails with a read failure raises the read failed code, which a retry policy repeats.
	/// </summary>
	[Fact]
	public async Task RunAsync_AReadFailure_FailsWithTheReadFailedCode()
	{
		// Arrange
		NetTillerActivityExecutor executor = TestHarness.Executor();

		// Act
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => executor.RunAsync<int>(OPERATION, "cisco_ios", _ => throw new DeviceReadException("The channel was closed by the remote device."))).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:ReadFailed] ", failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.TryGetCode(failure, out string? code));
		Assert.Equal(DeviceErrorCodes.READ_FAILED, code);
		Assert.False(NetTillerFailure.IsNonRetriable(failure));
	}

	/// <summary>
	/// Verifies that a read failure is logged as a classified failure, one line at Warning without the exception, and not as an unclassified defect at Error.
	/// </summary>
	[Fact]
	public async Task RunAsync_AReadFailure_LogsOneWarningLineAndNoError()
	{
		// Arrange
		CapturingLogger logger = new();
		NetTillerActivityExecutor executor = TestHarness.Executor(logger: logger);

		// Act
		_ = await Assert.ThrowsAsync<DurableTaskFailureException>(() => executor.RunAsync<int>(OPERATION, "cisco_ios", _ => throw new DeviceReadException("message-with-device-output-and-a-secret"))).ConfigureAwait(true);

		// Assert
		CapturedLog entry = Assert.Single(logger.Entries);
		Assert.Equal(LogLevel.Warning, entry.Level);
		Assert.Null(entry.Exception);
		Assert.Contains("Code=ReadFailed", entry.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("message-with-device-output-and-a-secret", logger.AllText, StringComparison.Ordinal);
	}
}
