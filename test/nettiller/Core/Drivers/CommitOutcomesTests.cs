// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of how a failed step after a written commit line is reported: as an unknown outcome when the commit can have taken effect, and unchanged when the line only asked the device to check.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CommitOutcomesTests
{
	private static CommitPlan Plan(CommitVariant variant) => new() { Line = "commit", Variant = variant, Timeout = TimeSpan.FromSeconds(30) };

	private static Exception FailureOf(string kind) => kind switch
	{
		"read-timeout" => new DeviceReadTimeoutException("The read timed out.") { PartialOutput = "tail-of-the-read" },
		"unknown-outcome" => new DeviceCommitOutcomeUnknownException("The outcome is unknown.") { PartialOutput = "tail-of-the-earlier-send" },
		_ => new InvalidOperationException("Something else failed."),
	};

	/// <summary>
	/// Verifies that a step that fails after the commit completed is reported as an unknown outcome with the commit confirmed, that the failure is kept as the inner exception, and that the output a
	/// failure carries (a read timeout, an earlier unknown outcome) is kept and any other failure carries none.
	/// </summary>
	/// <param name="kind">The kind of the later failure.</param>
	/// <param name="expectedOutput">The output the report is expected to carry.</param>
	[Theory]
	[InlineData("read-timeout", "tail-of-the-read")]
	[InlineData("unknown-outcome", "tail-of-the-earlier-send")]
	[InlineData("other", null)]
	public void CommitCompletedButLaterStepFailed_WithAFailure_ConfirmsTheCommitAndKeepsTheOutputOfTheFailure(string kind, string? expectedOutput)
	{
		// Arrange
		Exception failure = FailureOf(kind);

		// Act
		DeviceCommitOutcomeUnknownException report = CommitOutcomes.CommitCompletedButLaterStepFailed(failure, "leaving configuration mode");

		// Assert
		Assert.True(report.CommitConfirmed);
		Assert.Same(failure, report.InnerException);
		Assert.Equal(expectedOutput, report.PartialOutput);
		Assert.StartsWith("The commit completed but a later step failed (leaving configuration mode). The change is on the device", report.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the report refuses a missing failure and a step that names nothing.
	/// </summary>
	[Fact]
	public void CommitCompletedButLaterStepFailed_WithoutAFailureOrAStep_Throws()
	{
		// Act
		ArgumentNullException withoutFailure = Assert.Throws<ArgumentNullException>(() => CommitOutcomes.CommitCompletedButLaterStepFailed(null!, "leaving configuration mode"));
		ArgumentException withoutStep = Assert.ThrowsAny<ArgumentException>(() => CommitOutcomes.CommitCompletedButLaterStepFailed(new InvalidOperationException(), " "));

		// Assert
		Assert.Equal("failure", withoutFailure.ParamName);
		Assert.Equal("step", withoutStep.ParamName);
	}

	/// <summary>
	/// Verifies that a step after a commit that can have taken effect reports its failure as an unknown outcome, so a caller does not retry a commit that may have been applied.
	/// </summary>
	/// <param name="variant">The variant of the commit line.</param>
	[Theory]
	[InlineData(CommitVariant.Plain)]
	[InlineData(CommitVariant.Confirmed)]
	public async Task AfterCommitAsync_WhenTheCommitHasAnEffect_ReportsAFailedStepAsAnUnknownOutcome(CommitVariant variant)
	{
		// Arrange
		DeviceModeException failure = new("The mode could not be left.");

		// Act
		DeviceCommitOutcomeUnknownException report = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(
			() => DescriptorFlows.AfterCommitAsync<string>(Plan(variant), () => throw failure).AsTask());

		// Assert
		Assert.False(report.CommitConfirmed);
		Assert.Same(failure, report.InnerException);
	}

	/// <summary>
	/// Verifies that a step after a commit that only checked changes nothing about its failure: there is no outcome to be unsure of.
	/// </summary>
	[Fact]
	public async Task AfterCommitAsync_WhenTheCommitOnlyChecks_LetsAFailedStepThrowAsItIs()
	{
		// Arrange
		DeviceModeException failure = new("The mode could not be left.");

		// Act
		DeviceModeException thrown = await Assert.ThrowsAsync<DeviceModeException>(
			() => DescriptorFlows.AfterCommitAsync<string>(Plan(CommitVariant.Check), () => throw failure).AsTask());

		// Assert
		Assert.Same(failure, thrown);
	}

	/// <summary>
	/// Verifies that the result of a step that succeeds is returned whatever the variant of the commit.
	/// </summary>
	/// <param name="variant">The variant of the commit line.</param>
	[Theory]
	[InlineData(CommitVariant.Plain)]
	[InlineData(CommitVariant.Check)]
	public async Task AfterCommitAsync_WhenTheStepSucceeds_ReturnsItsResult(CommitVariant variant)
	{
		// Act
		string result = await DescriptorFlows.AfterCommitAsync(Plan(variant), static () => ValueTask.FromResult("left-the-mode"));

		// Assert
		Assert.Equal("left-the-mode", result);
	}
}
