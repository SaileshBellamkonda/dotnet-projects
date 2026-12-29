// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Workflow.Steps.Testing;

using Microsoft.Extensions.Configuration;

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>Every published step declares its connection marks, so that a definition may call it.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GitHubStepMarkTests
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
				builder.AddGitHubSteps();
			},
			new StepMarkExpectations
			{
				Connections =
				[
					"GitHub/CreateIssue@V1:request.connection",
					"GitHub/GetIssue@V1:request.connection",
					"GitHub/UpdateIssue@V1:request.connection",
					"GitHub/AddComment@V1:request.connection",
					"GitHub/CreatePullRequest@V1:request.connection",
					"GitHub/GetPullRequest@V1:request.connection",
					"GitHub/GetFile@V1:request.connection",
					"GitHub/PutFile@V1:request.connection",
					"GitHub/DispatchWorkflow@V1:request.connection",
					"GitHub/GetWorkflowRun@V1:request.connection",
				],
			},
			limit.Token).ConfigureAwait(true);

		Assert.Empty(violations);
	}
}
