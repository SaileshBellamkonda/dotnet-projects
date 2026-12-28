// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Testing;

namespace GoldBull.Workflow.Steps.Data;

/// <summary>
/// Every published Database step declares its marks, except the ones that run a command text from their input. A definition could build that text from the input of
/// a run, so a definition may not call them.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DatabaseStepMarkTests
{
	[Fact]
	public async Task TheLibrary_GivesNoMarkViolation()
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(30));
		StepMarkExpectations expectations = new()
		{
			Unmarked = ["Database/Query@V2", "Database/NonQuery@V2", "Database/Scalar@V2", "Database/Transaction@V1", "Database/Export@V1"],
		};

		IReadOnlyList<string> violations = await StepMarkRules.FindAsync(
			static builder => builder.AddDatabaseSteps(), expectations, limit.Token).ConfigureAwait(true);

		Assert.Empty(violations);
	}
}
