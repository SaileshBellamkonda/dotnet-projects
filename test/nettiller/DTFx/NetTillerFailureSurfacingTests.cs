// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Unit tests for how an activity failure looks to the orchestration after it has crossed the DTFx engine, as measured
/// on the real engine, and that <see cref="NetTillerFailure"/> reads the codes from those shapes.
/// </summary>
/// <remarks>
/// On the LLL EFCore backend an activity that throws <c>TaskFailureException("[NT:Code] ...", details)</c> reaches the
/// orchestration as a <c>TaskFailedException</c> whose message is the reason, with no inner exception and no failure
/// details; inside <c>RetryOptions.Handle</c> it is the same exception. A child orchestration that fails reaches its
/// parent as a <c>SubOrchestrationFailedException</c> whose message is the reason and whose failure details carry the
/// wrapped task failure. The engine-level behavior is covered by the orchestration tests; these tests pin the shapes.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerFailureSurfacingTests
{
	/// <summary>
	/// Verifies that the shape a retry predicate receives (a task-failed exception whose message is the reason and that has no inner exception or details) yields the code and the retry decision.
	/// </summary>
	[Fact]
	public void TaskFailedException_AsSeenByRetryHandle_YieldsCodeAndClassification()
	{
		// Arrange
		DurableTaskFailedException retriable = new(0, 0, "NetTiller/Command/SendBatch", "V2", "[NT:ConnectFailed] device said no", null!);
		DurableTaskFailedException fatal = new(0, 0, "NetTiller/Command/SendBatch", "V2", "[NT:AuthFailed] device said no", null!);

		// Act & Assert
		Assert.True(NetTillerFailure.TryGetCode(retriable, out string? retriableCode));
		Assert.Equal(DeviceErrorCodes.CONNECT_FAILED, retriableCode);
		Assert.False(NetTillerFailure.IsNonRetriable(retriable));
		Assert.True(NetTillerFailure.IsNonRetriable(fatal));
	}

	/// <summary>
	/// Verifies that the shape a parent receives from a failed child (a sub-orchestration failure carrying the reason and the wrapped task failure) yields the code.
	/// </summary>
	[Fact]
	public void SubOrchestrationFailedException_AsSeenByAParent_YieldsTheCode()
	{
		// Arrange
		FailureDetails inner = new(typeof(DurableTaskFailedException).FullName!, "Task 'NetTiller/Config/Send' (#0) failed with an unhandled exception: [NT:Timeout] The device did not answer.", null, null, isNonRetriable: false);
		SubOrchestrationFailedException exception = new(1, 2, "NetTiller/Config/Push", "V2", "[NT:Timeout] The device did not answer.", null!) { FailureDetails = inner };

		// Act & Assert
		Assert.True(NetTillerFailure.TryGetCode(exception, out string? code));
		Assert.Equal(DeviceErrorCodes.TIMEOUT, code);
		Assert.False(NetTillerFailure.IsNonRetriable(exception));
	}

	/// <summary>
	/// Verifies that a failure without a code (for example the argument exception an activity raises for an invalid request) maps to no code, which the orchestrations report as Unknown and treat as retriable.
	/// </summary>
	[Fact]
	public void FailureWithoutCode_HasNoCodeAndIsNotNonRetriable()
	{
		// Arrange
		DurableTaskFailedException exception = new(0, 0, "NetTiller/Command/SendBatch", "V2", "The value cannot be null. (Parameter 'request')", null!);

		// Act & Assert
		Assert.False(NetTillerFailure.TryGetCode(exception, out _));
		Assert.False(NetTillerFailure.IsNonRetriable(exception));
	}
}
