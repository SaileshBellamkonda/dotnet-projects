// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ldap;

/// <summary>How a failure reads and whether it is tried again.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LdapFailureShapeTests
{
	[Fact]
	public async Task ARefusalOfThePolicy_IsNotTriedAgain()
	{
		using LdapStepsHost host = new();

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.GetAsync("cn=x,dc=other,dc=test"));

		Assert.True(failure.FailureDetails?.IsNonRetriable);
	}

	// One of the two puts the cap between the halves of a surrogate pair
	[Theory]
	[InlineData("")]
	[InlineData("a")]
	public async Task TheTextOfTheServer_IsNeverCutInsideACharacter(string offset)
	{
		using LdapStepsHost host = new();
		host.Directory.OnWrite = FakeDirectory.Reply(53, offset + string.Concat(Enumerable.Repeat("\U0001F600", 200)));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => host.CreateAsync("cn=new," + LdapStepsHost.BASE, ("cn", "new"), ("sn", "n")));

		Assert.DoesNotContain(failure.Message.EnumerateRunes(), static rune => rune == System.Text.Rune.ReplacementChar);
	}
}
