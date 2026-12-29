// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Workflow.Steps.Testing;

using Microsoft.Extensions.Configuration;

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>Every published step declares its connection marks, so that a definition may call it.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AzureDevOpsStepMarkTests
{
	[Fact]
	public async Task TheLibrary_GivesNoMarkViolation()
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(30));

		IReadOnlyList<string> violations = await StepMarkRules.FindAsync(
			static builder =>
			{
				IConfigurationRoot configuration = new ConfigurationBuilder().Build();
				builder.Services.AddSingleton<IConfiguration>(configuration);
				builder.Services.AddConnections(configuration);
				builder.AddAzureDevOpsSteps();
			},
			new StepMarkExpectations
			{
				Connections =
				[
					"AzureDevOps/CreateWorkItem@V1:request.connection",
					"AzureDevOps/GetWorkItem@V1:request.connection",
					"AzureDevOps/UpdateWorkItem@V1:request.connection",
					"AzureDevOps/AddWorkItemComment@V1:request.connection",
					"AzureDevOps/CreatePullRequest@V1:request.connection",
					"AzureDevOps/GetPullRequest@V1:request.connection",
					"AzureDevOps/AddPullRequestThread@V1:request.connection",
					"AzureDevOps/GetFile@V1:request.connection",
					"AzureDevOps/PushFile@V1:request.connection",
					"AzureDevOps/RunPipeline@V1:request.connection",
					"AzureDevOps/GetPipelineRun@V1:request.connection",
				],
			},
			limit.Token).ConfigureAwait(true);

		Assert.Empty(violations);
	}
}
