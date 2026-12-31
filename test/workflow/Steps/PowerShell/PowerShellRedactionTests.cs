// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.PowerShell.Internal;

namespace GoldBull.Workflow.Steps.PowerShell;

/// <summary>What a script writes of a secret, and a refusal that stays.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PowerShellRedactionTests
{
	[Theory]
	[InlineData("pa\\\"ss\\\\word-9911")]
	[InlineData("pa\\u0022ss\\\\word-9911")]
	public void ASecretInAJsonText_IsTakenOut(string printed)
	{
		(string text, bool cut) = new PowerShellRedaction(["pa\"ss\\word-9911"]).Apply(printed, cut: false, static value => value, 100);

		Assert.Equal(("[redacted]", false), (text, cut));
	}

	[Fact]
	public async Task AScriptThatIsNotConfigured_IsNotTriedAgain()
	{
		using PowerShellStepsHost host = new();

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.InvokeAsync(new PowerShellInvokeRequestV1("missing")));

		Assert.True(failure.FailureDetails?.IsNonRetriable);
	}
}
