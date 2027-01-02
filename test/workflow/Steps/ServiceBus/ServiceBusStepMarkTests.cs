// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Testing;

namespace GoldBull.Workflow.Steps.ServiceBus;

/// <summary>Every step of the library declares its connection names and secrets.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServiceBusStepMarkTests
{
	[Fact]
	public async Task TheLibrary_GivesNoMarkViolation()
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(30));

		IReadOnlyList<string> violations = await StepMarkRules.FindAsync(
			static builder => builder.AddServiceBusSteps(), cancellationToken: limit.Token).ConfigureAwait(true);

		Assert.Empty(violations);
	}
}
