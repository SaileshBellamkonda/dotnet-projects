// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Web.WorkflowDemo.Support;

/// <summary>Tickets and new customers run end to end by the demo's own worker.</summary>
[Trait("Category", "Docker")]
[Collection(DemoCollection.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SupportScenarioTests(DemoFixture fixture)
{
	[Fact]
	public async Task ATicketNobodyTakesInTime_IsEscalatedByItsTimer()
	{
		using DemoHubDriver support = new(fixture.Demo, DemoHubs.SUPPORT);
		string id = DemoHubDriver.NewId();
		await support.StartAsync(TicketEscalationWorkflow.NAME, id, new TicketInput { TicketId = id, AcknowledgeWithinSeconds = 1, FollowUpAfterSeconds = 1 });

		await support.UntilStageAsync(id, "\"escalated\":true");
		await support.Client.RaiseEventAsync(id, TicketEscalationWorkflow.ACKNOWLEDGED_EVENT, new Acknowledgement("lead"), TestContext.Current.CancellationToken);
		TicketResult result = await support.ResultAsync<TicketResult>(id);

		Assert.True(result.Escalated);
		Assert.Equal("lead", result.AcknowledgedBy);
	}

	[Fact]
	public async Task ATicketTakenInTime_IsNotEscalated()
	{
		using DemoHubDriver support = new(fixture.Demo, DemoHubs.SUPPORT);
		string id = DemoHubDriver.NewId();
		await support.StartAsync(TicketEscalationWorkflow.NAME, id, new TicketInput { TicketId = id, FollowUpAfterSeconds = 1 });
		await support.UntilStageAsync(id, TicketEscalationWorkflow.ACKNOWLEDGED_EVENT);

		await support.Client.RaiseEventAsync(id, TicketEscalationWorkflow.ACKNOWLEDGED_EVENT, new Acknowledgement("sam"), TestContext.Current.CancellationToken);
		TicketResult result = await support.ResultAsync<TicketResult>(id);

		Assert.False(result.Escalated);
		Assert.Equal("sam", result.AcknowledgedBy);
	}

	[Fact]
	public async Task ASuspendedTicket_TakesTheAcknowledgementOnlyAfterItIsResumed()
	{
		using DemoHubDriver support = new(fixture.Demo, DemoHubs.SUPPORT);
		string id = DemoHubDriver.NewId();
		await support.StartAsync(TicketEscalationWorkflow.NAME, id, new TicketInput { TicketId = id, FollowUpAfterSeconds = 1 });
		await support.UntilStageAsync(id, TicketEscalationWorkflow.ACKNOWLEDGED_EVENT);

		await support.Client.SuspendAsync(id, "lunch", TestContext.Current.CancellationToken);
		await support.UntilStatusAsync(id, WorkflowStatus.Suspended);
		await support.Client.RaiseEventAsync(id, TicketEscalationWorkflow.ACKNOWLEDGED_EVENT, new Acknowledgement("sam"), TestContext.Current.CancellationToken);
		// Long enough for the worker to have read the event, had the instance not been suspended.
		await Task.Delay(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken);
		Assert.Equal(WorkflowStatus.Suspended, (await support.Client.GetStateAsync(id, cancellationToken: TestContext.Current.CancellationToken))!.Status);

		await support.Client.ResumeAsync(id, "back", TestContext.Current.CancellationToken);

		Assert.Equal("sam", (await support.ResultAsync<TicketResult>(id)).AcknowledgedBy);
	}

	[Fact]
	public async Task ATerminatedTicket_Ends()
	{
		using DemoHubDriver support = new(fixture.Demo, DemoHubs.SUPPORT);
		string id = DemoHubDriver.NewId();
		await support.StartAsync(TicketEscalationWorkflow.NAME, id, new TicketInput { TicketId = id });
		await support.UntilStageAsync(id, TicketEscalationWorkflow.ACKNOWLEDGED_EVENT);

		await support.Client.TerminateAsync(id, "duplicate", TestContext.Current.CancellationToken);

		await support.UntilStatusAsync(id, WorkflowStatus.Terminated);
	}

	[Fact]
	public async Task OnboardingACustomer_ListsTheWelcomeBesideItAndKeepsTheTags()
	{
		using DemoHubDriver support = new(fixture.Demo, DemoHubs.SUPPORT);
		string id = DemoHubDriver.NewId();
		await support.StartAsync(
			OnboardCustomerWorkflow.NAME,
			id,
			new CustomerInput { Name = "Ada", Email = "ada@example.com", Plan = CustomerPlan.Pro },
			new StartWorkflowOptions { Tags = new Dictionary<string, string> { ["region"] = "eu" } });

		CustomerAccount account = await support.ResultAsync<CustomerAccount>(id);
		WorkflowInstanceResponse welcome = Assert.Single(await support.ChildrenAsync(id, 1));

		Assert.Equal("account-ada", account.AccountId);
		Assert.True(account.Welcomed);
		// The list as the screens first ask for it, without the hidden ones.
		using ApiResponse<WorkflowPageResponse> listed = await support.Api.ListWorkflowsAsync(DemoHubs.SUPPORT, instanceIdPrefix: welcome.InstanceId, cancellationToken: TestContext.Current.CancellationToken);
		Assert.Equal(WelcomeCustomerWorkflow.NAME, Assert.Single(listed.Content!.Instances).Name);
		using ApiResponse<WorkflowInstanceResponse> instance = await support.Api.GetWorkflowAsync(DemoHubs.SUPPORT, id, TestContext.Current.CancellationToken);
		Assert.Equal("eu", instance.Content!.Tags!["region"]);
	}

	[Fact]
	public async Task TheStartScreen_IsToldWhatANewCustomerIsMadeOf()
	{
		using DemoHubDriver support = new(fixture.Demo, DemoHubs.SUPPORT);

		using ApiResponse<IReadOnlyList<DefinitionResponse>> definitions = await support.Api.ListDefinitionsAsync(DemoHubs.SUPPORT, TestContext.Current.CancellationToken);

		DefinitionResponse onboarding = Assert.Single(definitions.Content!, static definition => definition.Name == OnboardCustomerWorkflow.NAME);
		JsonElement properties = onboarding.InputSchema!.Value.GetProperty("properties");
		Assert.Equal(["name", "email", "plan", "seats", "sendWelcome"], properties.EnumerateObject().Select(static property => property.Name));
	}
}
