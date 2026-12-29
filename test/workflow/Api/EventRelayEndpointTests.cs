// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Api.Security;

namespace GoldBull.Workflow.Api;

/// <summary>
/// The built-in event relay sends an event to whatever instance its input names, so no route starts it, runs it again or
/// lists it as a definition, whoever asks. A caller restricted to names is answered as for any name outside the patterns,
/// even by patterns that would otherwise match it.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EventRelayEndpointTests
{
	private const string UNRESTRICTED = "*";
	private const string RESTRICTED = "Workflow/*";

	private static readonly string[] _controlAndCreate = [WorkflowApiPolicies.WORKFLOWS_CONTROL, WorkflowApiPolicies.WORKFLOWS_CREATE];
	private static readonly string[] _readAndControl = [WorkflowApiPolicies.WORKFLOWS_READ, WorkflowApiPolicies.WORKFLOWS_CONTROL];

	[Theory]
	[InlineData(UNRESTRICTED)]
	[InlineData(RESTRICTED)]
	public async Task Start_OfTheRelay_Is400_AndStartsNothing(string pattern)
	{
		FakeWorkflowClient client = new();
		using WorkflowNameTestHost host = new(new FakeWorkflowStore(), new FakeWorkflowNameAuthorizer(pattern), client: client);

		using HttpResponseMessage response = await host
			.PostAsync("default/workflows", WorkflowApiPolicies.WORKFLOWS_CREATE, """{"name":"Workflow/EventRelay","input":{"instanceId":"order-1","eventName":"paid"}}""")
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Null(client.LastStart);
	}

	[Theory]
	[InlineData(UNRESTRICTED, HttpStatusCode.Conflict)]
	[InlineData(RESTRICTED, HttpStatusCode.NotFound)]
	public async Task Restart_OfARelay_IsRefused_AndStartsNothing(string pattern, HttpStatusCode expected)
	{
		FakeWorkflowClient client = new();
		using WorkflowNameTestHost host = new(Relayed(), new FakeWorkflowNameAuthorizer(pattern), client: client);

		using HttpResponseMessage response = await host
			.PostAsync("default/workflows/relay-1/restart", _controlAndCreate, """{"overrideInput":true,"input":{"instanceId":"order-2","eventName":"paid"}}""")
			.ConfigureAwait(true);

		Assert.Equal(expected, response.StatusCode);
		Assert.Null(client.LastStart);
	}

	[Theory]
	[InlineData(UNRESTRICTED, HttpStatusCode.Conflict)]
	[InlineData(RESTRICTED, HttpStatusCode.NotFound)]
	public async Task RerunPreview_OfARelay_IsRefused_AndNothingIsPlanned(string pattern, HttpStatusCode expected)
	{
		FakeWorkflowClient client = new() { SupportsRerun = true };
		using WorkflowNameTestHost host = new(Relayed(), new FakeWorkflowNameAuthorizer(pattern), client: client);

		using HttpResponseMessage response = await host
			.GetAsync("default/workflows/relay-1/rerun/preview?expectedExecutionId=e-1&sequenceNumber=3", _readAndControl)
			.ConfigureAwait(true);

		Assert.Equal(expected, response.StatusCode);
		Assert.Empty(client.Calls);
	}

	[Theory]
	[InlineData(UNRESTRICTED, HttpStatusCode.Conflict)]
	[InlineData(RESTRICTED, HttpStatusCode.NotFound)]
	public async Task Rerun_OfARelay_IsRefused_AndNothingIsSent(string pattern, HttpStatusCode expected)
	{
		FakeWorkflowClient client = new() { SupportsRerun = true };
		using WorkflowNameTestHost host = new(Relayed(), new FakeWorkflowNameAuthorizer(pattern), client: client);

		using HttpResponseMessage response = await host
			.PostAsync("default/workflows/relay-1/rerun", WorkflowApiPolicies.WORKFLOWS_CONTROL, """{"expectedExecutionId":"e-1","sequenceNumber":3}""")
			.ConfigureAwait(true);

		Assert.Equal(expected, response.StatusCode);
		Assert.Empty(client.Calls);
	}

	// A rewind repeats the input the trusted starter gave, so it stays as for other workflows: only a restricted caller is
	// kept out. A relay that failed before it sent its event sends it then.
	[Fact]
	public async Task Rewind_OfARelay_ByAnUnrestrictedCaller_IsAllowed()
	{
		FakeWorkflowClient client = new();
		using WorkflowNameTestHost host = new(Relayed(), new FakeWorkflowNameAuthorizer(UNRESTRICTED), client: client);

		using HttpResponseMessage response = await host
			.PostAsync("default/workflows/relay-1/rewind", WorkflowApiPolicies.WORKFLOWS_CONTROL, """{"reason":"again"}""")
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
		Assert.Equal("rewind:relay-1:again", Assert.Single(client.Calls));
	}

	[Fact]
	public async Task Rewind_OfARelay_ByARestrictedCaller_IsAnsweredAsAMissingInstance()
	{
		FakeWorkflowClient client = new();
		using WorkflowNameTestHost host = new(Relayed(), new FakeWorkflowNameAuthorizer(RESTRICTED), client: client);

		using HttpResponseMessage response = await host
			.PostAsync("default/workflows/relay-1/rewind", WorkflowApiPolicies.WORKFLOWS_CONTROL, """{"reason":"again"}""")
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		Assert.Empty(client.Calls);
	}

	[Theory]
	[InlineData(UNRESTRICTED, "Orders Workflow/Other")]
	[InlineData(RESTRICTED, "Workflow/Other")]
	public async Task Definitions_LeaveOutTheRelay(string pattern, string expected)
	{
		FakeWorkerRegistryWorkflowStore store = new()
		{
			Workers =
			[
				FakeWorkerRegistryWorkflowStore.Worker("w-1", definitions: [Workflow("Orders"), Workflow("Workflow/Other"), Workflow("Workflow/EventRelay")]),
			],
		};
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(pattern));

		using HttpResponseMessage response = await host.GetAsync("default/definitions", WorkflowApiPolicies.WORKFLOWS_CREATE).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		using JsonDocument definitions = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Equal(expected, string.Join(' ', definitions.RootElement.EnumerateArray().Select(static definition => definition.GetProperty("name").GetString())));
	}

	private static FakeWorkflowStore Relayed()
		=> new() { Snapshot = RunFixtures.Snapshot(WorkflowStatus.Completed, "relay-1") with { Name = "Workflow/EventRelay" } };

	private static WorkflowDefinitionDescriptor Workflow(string name)
		=> new() { Kind = WorkflowDefinitionKind.Workflow, Name = name, Version = "V1" };
}
