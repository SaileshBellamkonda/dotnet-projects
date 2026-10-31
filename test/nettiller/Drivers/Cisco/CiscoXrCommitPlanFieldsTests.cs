// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests that pin every field of the plan that the IOS XR driver builds from its own commit options (<see cref="CiscoXrCommitOptions"/>): the line, the variant, the wait, the markers, the questions and what the engine does around the line. The driver builds its plan
/// from the description of the platform, so a change to how a plan is assembled shows here.
/// </summary>
/// <remarks>
/// The options and the entry point that builds the plan are internal to the package, so these tests belong to the test project of the package. The test was part of the plan tests of the core before the Cisco drivers moved out of it; the answers of the questions are
/// written out as literals here, next to the fields it compares with the description.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoXrCommitPlanFieldsTests
{
	private static readonly TimeSpan _wait = TimeSpan.FromSeconds(45);

	/// <summary>
	/// Verifies, for a plain, a labelled, a trial and a replacing IOS XR commit, every field of the plan: only the replace carries the third question.
	/// </summary>
	[Fact]
	public void XrPlanOf_ForEveryKindOfCommit_HasEveryFieldOfTheDescription()
	{
		// Arrange
		CiscoXrDriver driver = new();
		CommitSpec spec = CiscoXrPlatform.Descriptor.Commit;

		// Act
		CommitPlan plain = driver.PlanOf(new CiscoXrCommitOptions { Comment = "c 1", ReadTimeout = _wait });
		CommitPlan trial = driver.PlanOf(new CiscoXrCommitOptions { Label = "nightly", ConfirmDelay = 60, ReadTimeout = _wait });
		CommitPlan replace = driver.PlanOf(new CiscoXrCommitOptions { Replace = true, Label = "nightly", Comment = "c 1", ReadTimeout = _wait });

		// Assert
		AssertFields(plain, spec, "commit comment c 1", CommitVariant.Plain, _wait, spec.SuccessPatterns, spec.Questions);
		AssertFields(trial, spec, "commit label nightly confirmed 60", CommitVariant.Confirmed, _wait, spec.SuccessPatterns, spec.Questions);
		AssertFields(replace, spec, "commit replace label nightly comment c 1", CommitVariant.Plain, _wait, spec.SuccessPatterns, [.. spec.Questions, CiscoXrPlatform.Replace]);
		Assert.Equal(["y", "n"], plain.Questions.Select(static question => question.Answer));
		Assert.Equal(["y", "n"], trial.Questions.Select(static question => question.Answer));
		Assert.Equal(["y", "n", "yes"], replace.Questions.Select(static question => question.Answer));
		Assert.Equal([false, true, false], replace.Questions.Select(static question => question.Aborts));
	}

	/// <summary>
	/// Verifies that the plan the driver builds from its own options for a comment or a trial commit is the line, the variant and the questions below, which the tests of the core pin for the plan the engine builds from the description for the same request with the same
	/// literals, so the options of the device and the description do not drift apart.
	/// </summary>
	/// <param name="comment">The comment, or <see langword="null"/>.</param>
	/// <param name="seconds">The delay in seconds, or <see langword="null"/>.</param>
	/// <param name="expected">The commit line.</param>
	/// <param name="variant">The variant of the commit.</param>
	[Theory]
	[InlineData(null, null, "commit", CommitVariant.Plain)]
	[InlineData("Nightly change", null, "commit comment Nightly change", CommitVariant.Plain)]
	[InlineData(null, 60, "commit confirmed 60", CommitVariant.Confirmed)]
	public void PlanOf_WithACommentOrADelay_IsTheLineOfTheDescription(string? comment, int? seconds, string expected, CommitVariant variant)
	{
		// Arrange
		CiscoXrDriver driver = new();

		// Act
		CommitPlan fromOptions = driver.PlanOf(new CiscoXrCommitOptions { Comment = comment, ConfirmDelay = seconds });

		// Assert
		Assert.Equal(expected, fromOptions.Line);
		Assert.Equal(variant, fromOptions.Variant);
		Assert.Equal(CiscoXrPlatform.Descriptor.Commit.SuccessPatterns, fromOptions.SuccessPatterns);
		Assert.True(fromOptions.EmptyReplyIsSuccess);
		Assert.Equal(["y", "n"], fromOptions.Questions.Select(static question => question.Answer));
		Assert.Equal([false, true], fromOptions.Questions.Select(static question => question.Aborts));
	}

	/// <summary>
	/// Verifies that a trial commit is judged by the markers of a trial when the description declares them, and by those of a plain commit when it does not, as in the plan the engine builds. A plain commit never takes the markers of a trial.
	/// </summary>
	/// <param name="declared">Whether the description declares a marker of a trial.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void PlanOf_ForATrialCommit_TakesTheMarkersOfATrialWhenTheDescriptionDeclaresThem(bool declared)
	{
		// Arrange
		PlatformDescriptor stock = CiscoXrPlatform.Descriptor;
		CiscoXrDriver driver = new(stock with { Commit = stock.Commit with { SuccessPatterns = ["committed"], ConfirmedSuccessPatterns = declared ? ["trial armed"] : [] } });

		// Act
		CommitPlan trial = driver.PlanOf(new CiscoXrCommitOptions { ConfirmDelay = 60 });
		CommitPlan plain = driver.PlanOf(new CiscoXrCommitOptions());

		// Assert
		string[] ofATrial = declared ? ["trial armed"] : ["committed"];
		Assert.Equal(ofATrial, trial.SuccessPatterns);
		Assert.Equal(["committed"], plain.SuccessPatterns);
	}

	private static void AssertFields(CommitPlan plan, CommitSpec spec, string line, CommitVariant variant, TimeSpan timeout, IReadOnlyList<string> successPatterns, IReadOnlyList<CommitQuestion> questions)
	{
		Assert.Equal(line, plan.Line);
		Assert.Equal(variant, plan.Variant);
		Assert.Equal(timeout, plan.Timeout);
		Assert.Equal(successPatterns, plan.SuccessPatterns);
		Assert.Equal(spec.EmptyReplyIsSuccess, plan.EmptyReplyIsSuccess);
		Assert.Equal(questions, plan.Questions);
		Assert.Equal(spec.ProbePromptFirst, plan.ProbePromptFirst);
		Assert.Equal(spec.LeavesModeAfterCommit, plan.LeavesMode);
	}
}
