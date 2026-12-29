// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Workflow.Steps.Testing;

using Microsoft.Extensions.Configuration;

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>Every published step declares its connection marks, so that a definition may call it.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JiraStepMarkTests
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
				builder.AddJiraSteps().AddJiraServiceDeskSteps();
			},
			new StepMarkExpectations
			{
				Connections =
				[
					"Jira/CreateIssue@V1:request.connection",
					"Jira/GetIssue@V1:request.connection",
					"Jira/UpdateIssue@V1:request.connection",
					"Jira/SearchIssues@V1:request.connection",
					"Jira/AddComment@V1:request.connection",
					"Jira/ListTransitions@V1:request.connection",
					"Jira/Transition@V1:request.connection",
					"JiraServiceDesk/CreateRequest@V1:request.connection",
					"JiraServiceDesk/GetRequest@V1:request.connection",
					"JiraServiceDesk/AddComment@V1:request.connection",
					"JiraServiceDesk/Transition@V1:request.connection",
				],

				// The name holds "token", but it only asks for the next page of a search
				NotSecret = ["Jira/SearchIssues@V1:request.nextPageToken"],
			},
			limit.Token).ConfigureAwait(true);

		Assert.Empty(violations);
	}
}
