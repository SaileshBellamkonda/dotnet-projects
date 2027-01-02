// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Testing;

namespace GoldBull.Workflow.Steps.AzureBlob;

/// <summary>Every step of the library declares its connection names and secrets.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AzureBlobStepMarkTests
{
	[Fact]
	public async Task TheLibrary_GivesNoMarkViolation()
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(30));

		// A continuation token says where a listing goes on; it gives no access.
		IReadOnlyList<string> violations = await StepMarkRules.FindAsync(
			static builder => builder.AddAzureBlobSteps(),
			new StepMarkExpectations
			{
				NotSecret = ["AzureBlob/List@V1:request.continuationToken"],
				Connections =
				[
					"AzureBlob/Put@V1:request.connection", "AzureBlob/Get@V1:request.connection", "AzureBlob/List@V1:request.connection", "AzureBlob/Delete@V1:request.connection", "AzureBlob/SignedLink@V1:request.connection",
				],
			},
			cancellationToken: limit.Token).ConfigureAwait(true);

		Assert.Empty(violations);
	}
}
