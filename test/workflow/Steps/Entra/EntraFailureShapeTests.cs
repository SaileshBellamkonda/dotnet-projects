// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Entra;

/// <summary>How a failure reads and whether it is tried again.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EntraFailureShapeTests
{
	[Fact]
	public async Task ARefusalOfThePolicy_IsNotTriedAgain()
	{
		using EntraStepsHost host = new();

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.GetAsync("ann@other.test"));

		Assert.True(failure.FailureDetails?.IsNonRetriable);
	}

	// One of the two puts the cap between the halves of a surrogate pair
	[Theory]
	[InlineData("")]
	[InlineData("a")]
	public async Task TheTextOfTheService_IsNeverCutInsideACharacter(string offset)
	{
		using EntraStepsHost host = new();
		string said = offset + string.Concat(Enumerable.Repeat("\U0001F600", 200));
		host.Graph.Answer = _ => new GraphAnswer(400, $$$"""{"error":{"code":"Bad","message":"{{{said}}}"}}""");

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.GetAsync());

		Assert.DoesNotContain(failure.Message.EnumerateRunes(), static rune => rune == System.Text.Rune.ReplacementChar);
	}
}
