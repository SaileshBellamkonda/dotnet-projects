// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Workflow.Steps.Testing;

using Microsoft.Extensions.Configuration;

namespace GoldBull.Workflow.Steps.GitLab;

/// <summary>Every published step declares its connection marks, so that a definition may call it.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GitLabStepMarkTests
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
				builder.AddGitLabSteps();
			},
			new StepMarkExpectations
			{
				Connections =
				[
					"GitLab/CreateIssue@V1:request.connection",
					"GitLab/GetIssue@V1:request.connection",
					"GitLab/UpdateIssue@V1:request.connection",
					"GitLab/AddNote@V1:request.connection",
					"GitLab/CreateMergeRequest@V1:request.connection",
					"GitLab/GetMergeRequest@V1:request.connection",
					"GitLab/GetFile@V1:request.connection",
					"GitLab/CommitFile@V1:request.connection",
					"GitLab/RunPipeline@V1:request.connection",
					"GitLab/GetPipeline@V1:request.connection",
				],
			},
			limit.Token).ConfigureAwait(true);

		Assert.Empty(violations);
	}
}
