// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests that pin every field of the plan that the engine builds from the description of a platform for the request of a commit (Junos): the line, the variant, the wait, the markers, the questions and what the engine does around the line. The drivers build their plans
/// from the description of the platform, so a change to how a plan is assembled shows here.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CommitPlanFieldsTests
{
	private static readonly TimeSpan _wait = TimeSpan.FromSeconds(45);

	/// <summary>
	/// Verifies, for each kind of commit that the request of the session can express on Junos, every field of the plan that the engine builds from the description of the platform: the line, the variant, the wait of the request, the marker of success of the
	/// kind, and the flags of the commit. The driver of the platform builds the same plan from its own options, which the tests of the Juniper package pin with the same literals.
	/// </summary>
	/// <param name="comment">The comment, or <see langword="null"/>.</param>
	/// <param name="confirmMinutes">The delay of a trial commit in minutes, or <see langword="null"/> for none.</param>
	/// <param name="check">Whether the commit is a check.</param>
	/// <param name="line">The commit line.</param>
	/// <param name="variant">The variant of the commit.</param>
	/// <param name="success">The marker of success of the variant.</param>
	[Theory]
	[InlineData(null, null, false, "commit", CommitVariant.Plain, "commit complete")]
	[InlineData("nightly", null, false, "commit comment \"nightly\"", CommitVariant.Plain, "commit complete")]
	[InlineData(null, 5, false, "commit confirmed 5", CommitVariant.Confirmed, @"commit confirmed will be automatically rolled back in \d+ minutes")]
	[InlineData(null, 1, false, "commit confirmed 1", CommitVariant.Confirmed, @"commit confirmed will be automatically rolled back in \d+ minutes")]
	[InlineData(null, null, true, "commit check", CommitVariant.Check, "configuration check succeeds")]
	public void JunosPlanCommit_ForEveryKindOfRequest_HasEveryFieldOfTheDescription(string? comment, int? confirmMinutes, bool check, string line, CommitVariant variant, string success)
	{
		// Arrange
		PlatformDescriptor descriptor = AllDrivers.Registry.Resolve("juniper_junos").Platform;
		CommitRequest request = new() { Comment = comment, ConfirmDelay = confirmMinutes is { } minutes ? TimeSpan.FromMinutes(minutes) : null, Check = check, Timeout = _wait };

		// Act
		CommitPlan plan = DescriptorFlows.PlanCommit(descriptor, request);

		// Assert
		Assert.Equal(line, plan.Line);
		Assert.Equal(variant, plan.Variant);
		Assert.Equal(_wait, plan.Timeout);
		Assert.Equal([success], plan.SuccessPatterns);
		Assert.False(plan.EmptyReplyIsSuccess);
		Assert.Empty(plan.Questions);
		Assert.False(plan.ProbePromptFirst);
		Assert.False(plan.LeavesMode);
	}
}
