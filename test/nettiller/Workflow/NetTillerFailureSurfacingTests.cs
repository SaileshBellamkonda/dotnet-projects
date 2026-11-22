// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow;

/// <summary>
/// Unit tests for how a step failure looks to the workflow after it has crossed the engine, as measured on the real
/// engine, and that <see cref="NetTillerFailure"/> reads the codes from those shapes.
/// </summary>
/// <remarks>
/// A step that throws <c>StepFailureException("[NT:Code] ...", details)</c> reaches the workflow as a
/// <see cref="StepFailedException"/> whose message is the reason and whose <see cref="StepFailedException.FailureDetails"/>
/// carries the step's own details; inside <see cref="StepRetryPolicy.ShouldRetry"/> it is the same exception. A
/// sub-workflow that fails reaches its parent as a <see cref="SubWorkflowFailedException"/> whose message is the
/// reason and whose failure details carry the wrapped step failure. The engine-level behavior is covered by the
/// workflow tests; these tests pin the shapes.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerFailureSurfacingTests
{
	/// <summary>
	/// Verifies that the shape a retry predicate receives (a step-failed exception whose message is the reason) yields the code and the retry decision.
	/// </summary>
	[Fact]
	public void StepFailedException_AsSeenByRetryShouldRetry_YieldsCodeAndClassification()
	{
		// Arrange
		StepFailedException retriable = new(0, "NetTiller/Command/SendBatch", "V2", "[NT:ConnectFailed] device said no", null);
		StepFailedException fatal = new(0, "NetTiller/Command/SendBatch", "V2", "[NT:AuthFailed] device said no", null);

		// Act & Assert
		Assert.True(NetTillerFailure.TryGetCode(retriable, out string? retriableCode));
		Assert.Equal(DeviceErrorCodes.CONNECT_FAILED, retriableCode);
		Assert.False(NetTillerFailure.IsNonRetriable(retriable));
		Assert.True(NetTillerFailure.IsNonRetriable(fatal));
	}

	/// <summary>
	/// Verifies that the shape a parent receives from a failed sub-workflow (a sub-workflow failure carrying the reason and the wrapped step failure) yields the code.
	/// </summary>
	[Fact]
	public void SubWorkflowFailedException_AsSeenByAParent_YieldsTheCode()
	{
		// Arrange
		FailureDetails inner = new(typeof(StepFailedException).FullName!, "Step 'NetTiller/Config/Send' (#0) failed with an unhandled exception: [NT:Timeout] The device did not answer.", null, null, isNonRetriable: false);
		SubWorkflowFailedException exception = new(1, "NetTiller/Config/Push", "V2", "[NT:Timeout] The device did not answer.", inner);

		// Act & Assert
		Assert.True(NetTillerFailure.TryGetCode(exception, out string? code));
		Assert.Equal(DeviceErrorCodes.TIMEOUT, code);
		Assert.False(NetTillerFailure.IsNonRetriable(exception));
	}

	/// <summary>
	/// Verifies that a failure without a code (for example the argument exception a step raises for an invalid request) maps to no code, which the workflows report as Unknown and treat as retriable.
	/// </summary>
	[Fact]
	public void FailureWithoutCode_HasNoCodeAndIsNotNonRetriable()
	{
		// Arrange
		StepFailedException exception = new(0, "NetTiller/Command/SendBatch", "V2", "The value cannot be null. (Parameter 'request')", null);

		// Act & Assert
		Assert.False(NetTillerFailure.TryGetCode(exception, out _));
		Assert.False(NetTillerFailure.IsNonRetriable(exception));
	}
}
