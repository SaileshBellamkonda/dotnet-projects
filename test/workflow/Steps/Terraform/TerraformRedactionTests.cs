// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Terraform.Internal;

namespace GoldBull.Workflow.Steps.Terraform;

/// <summary>What the program writes of a secret, and a refusal that stays.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TerraformRedactionTests
{
	[Fact]
	public void ASecretOfShortLines_EchoedWithCrlf_IsTakenOut()
		=> Assert.Equal("a [redacted] b", new TerraformRedaction(["ab12\ncd34"]).Apply("a ab12\r\ncd34 b"));

	[Fact]
	public async Task AWorkspaceThatIsNotConfigured_IsNotTriedAgain()
	{
		using TerraformStepsHost host = new();

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => host.Steps.PlanV1Async(new TerraformPlanRequestV1("missing"), context: null, TestContext.Current.CancellationToken));

		Assert.True(failure.FailureDetails?.IsNonRetriable);
	}
}
