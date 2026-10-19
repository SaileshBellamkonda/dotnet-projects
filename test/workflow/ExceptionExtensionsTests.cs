// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Proves <see cref="ExceptionExtensions.GetFailureDetails(Exception)"/> reaches the right
/// <see cref="FailureDetails"/> for a plain exception and for each of the two wrapper exceptions that already
/// carry one.
/// </summary>
public sealed class ExceptionExtensionsTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void GetFailureDetails_NullException_Throws()
		=> Assert.Throws<ArgumentNullException>(() => ExceptionExtensions.GetFailureDetails(null!));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void GetFailureDetails_APlainException_FallsBackToFromException()
	{
		InvalidOperationException exception = new("boom");

		FailureDetails details = exception.GetFailureDetails();

		Assert.Equal(typeof(InvalidOperationException).FullName, details.ErrorType);
		Assert.Equal("boom", details.ErrorMessage);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void GetFailureDetails_AStepFailedExceptionWithDetails_ReturnsTheSameInstance()
	{
		FailureDetails attached = new("Vendor.TransientError", "please retry", stackTrace: null, innerFailure: null, isNonRetriable: false);
		StepFailedException exception = new(scheduleId: 1, name: "DoWork", version: "1.0", reason: "please retry", failureDetails: attached);

		Assert.Same(attached, exception.GetFailureDetails());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void GetFailureDetails_AStepFailedExceptionWithNoDetails_FallsBackToFromException()
	{
		StepFailedException exception = new(scheduleId: 1, name: "DoWork", version: "1.0", reason: "boom", failureDetails: null);

		FailureDetails details = exception.GetFailureDetails();

		Assert.Equal(typeof(StepFailedException).FullName, details.ErrorType);
		Assert.Equal("boom", details.ErrorMessage);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void GetFailureDetails_ASubWorkflowFailedExceptionWithDetails_ReturnsTheSameInstance()
	{
		FailureDetails attached = new("Vendor.TransientError", "please retry", stackTrace: null, innerFailure: null, isNonRetriable: false);
		SubWorkflowFailedException exception = new(scheduleId: 1, name: "ChildWorkflow", version: "1.0", reason: "please retry", failureDetails: attached);

		Assert.Same(attached, exception.GetFailureDetails());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void GetFailureDetails_ASubWorkflowFailedExceptionWithNoDetails_FallsBackToFromException()
	{
		SubWorkflowFailedException exception = new(scheduleId: 1, name: "ChildWorkflow", version: "1.0", reason: "boom", failureDetails: null);

		FailureDetails details = exception.GetFailureDetails();

		Assert.Equal(typeof(SubWorkflowFailedException).FullName, details.ErrorType);
		Assert.Equal("boom", details.ErrorMessage);
	}
}
