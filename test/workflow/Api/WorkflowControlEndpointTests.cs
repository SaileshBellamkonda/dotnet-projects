// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Api.Contracts;
using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Mvc.Testing;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves the control handlers reach the client with the right operation and arguments.
/// </summary>
/// <remarks>
/// These were untestable until <c>IWorkflowClient</c> was extracted — the client was sealed, so six handlers had
/// no seam and could be covered nowhere short of a live database.
/// </remarks>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WorkflowControlEndpointTests
{
	[Theory]
	[InlineData("suspend", "suspend")]
	[InlineData("resume", "resume")]
	[InlineData("terminate", "terminate")]
	[InlineData("rewind", "rewind")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ControlOperation_ReachesTheClient_AndIsAccepted(string route, string expectedOperation)
	{
		// 202 rather than 200 throughout: each is a queued message, and 200 would claim the instance has acted.
		FakeWorkflowClient client = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		// A rewind reads the instance first, so the hub needs a store that answers.
		WebApplicationFactory<Program> host = factory.WithStoreAndClient(new FakeWorkflowStore(), client);
		await using ConfiguredAsyncDisposable hostRelease = host.ConfigureAwait(true);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri($"/v1/api/default/workflows/inst-1/{route}", UriKind.Relative),
			new { reason = "because" },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
		Assert.Equal($"{expectedOperation}:inst-1:because", Assert.Single(client.Calls));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Entrypoint_ReportsSuspendResumeSupported()
	{
		// Unlike WORKFLOW_QUERY/WORKFLOW_PURGE/ENTITY_QUERY, this flag is not runtime-probed against the resolved
		// store's type - suspend/resume/raiseEvent route through MapControl, which only needs the
		// always-registered IWorkflowClient. A hardcoded false here would hide working, mapped, authorizing
		// routes from every caller that trusts this entrypoint over just trying the operation.
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using HttpClient http = factory.CreateClient();

		using HttpResponseMessage response = await http.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);

		using JsonDocument document = JsonDocument.Parse(
			await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));

		Assert.True(document.RootElement.GetProperty("features").GetProperty(WorkflowApiFeatures.WORKFLOW_SUSPEND_RESUME).GetBoolean());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Design", "CA1030:Use events where appropriate", Justification = "A test method name, not a CLR event.")]
	public async Task RaiseEvent_ForwardsTheEventNameAndThePayloadAsText()
	{
		// The payload goes to the client as TEXT, not as a JsonElement: the client serializes whatever it is given,
		// so handing it a parsed element would re-encode the caller's bytes on the way past.
		FakeWorkflowClient client = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithClient(client);
		using HttpClient http = host.CreateClient();

		using StringContent body = new("""{"n":123456789012345678901234567890}""", System.Text.Encoding.UTF8, "application/json");
		using HttpResponseMessage response = await http.PostAsync(
			new Uri("/v1/api/default/workflows/inst-1/raiseEvent/Approved", UriKind.Relative),
			body,
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
		Assert.Equal("""raise:Approved:inst-1:{"n":123456789012345678901234567890}""", Assert.Single(client.Calls));
	}

	[Theory]
	[InlineData("@counter@k")]
	[InlineData("@counter@tenant@1")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Design", "CA1030:Use events where appropriate", Justification = "A test method name, not a CLR event.")]
	public async Task RaiseEvent_ToAnEntityId_Is409_AndSendsNothing(string instanceId)
	{
		// An event raised at an entity is a signal: it creates the entity and chooses the operation, which the signal
		// policy guards, and this route has the raise-event policy only.
		FakeWorkflowClient client = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithClient(client);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri($"/v1/api/default/workflows/{instanceId}/raiseEvent/add", UriKind.Relative),
			new { n = 1 },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
		string problem = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Contains(WorkflowApiPolicies.ENTITIES_SIGNAL, problem, StringComparison.Ordinal);
		Assert.Contains("/entities/{entityName}/signal/{entityKey}", problem, StringComparison.Ordinal);
		Assert.Empty(client.Calls);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Design", "CA1030:Use events where appropriate", Justification = "A test method name, not a CLR event.")]
	public async Task RaiseEvent_WithOnlyTheRaiseEventPolicy_RefusesAnEntityIdAndStillAcceptsAWorkflowId()
	{
		// The refusal asks for no signal policy: a key holding only the raise-event scope is answered 409 for an entity,
		// not 403, and goes on raising events at workflows.
		Dictionary<string, string?> settings = WorkflowApiFactory.SecuredSettings();
		settings["WorkflowApi:Authentication:ApiKeys:0:Key"] = "secret-key";
		settings["WorkflowApi:Authentication:ApiKeys:0:Scopes"] = WorkflowApiPolicies.WORKFLOWS_RAISE_EVENT;
		FakeWorkflowClient client = new();
		using WorkflowApiFactory factory = new(settings);
		using WebApplicationFactory<Program> host = factory.WithClient(client);
		using HttpClient http = host.CreateClient();
		http.DefaultRequestHeaders.Add("X-API-Key", "secret-key");

		using HttpResponseMessage entity = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/workflows/@counter@k/raiseEvent/add", UriKind.Relative),
			new { n = 1 },
			TestContext.Current.CancellationToken).ConfigureAwait(true);
		using HttpResponseMessage workflow = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/workflows/inst-1/raiseEvent/add", UriKind.Relative),
			new { n = 1 },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Conflict, entity.StatusCode);
		Assert.Equal(HttpStatusCode.Accepted, workflow.StatusCode);
		Assert.StartsWith("raise:add:inst-1:", Assert.Single(client.Calls), StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartWorkflow_DuplicateInstanceId_Is409_NotAnUnhandled500()
	{
		FakeWorkflowClient client = new() { StartFailure = new WorkflowInstanceAlreadyExistsException("taken") };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithClient(client);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/workflows", UriKind.Relative),
			new { name = "W", instanceId = "taken" },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartWorkflow_WithTagsStartAtAndReuseIfStatus_ForwardsThemAsOptions()
	{
		FakeWorkflowClient client = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithClient(client);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/workflows", UriKind.Relative),
			new
			{
				name = "W",
				instanceId = "inst-1",
				tags = new Dictionary<string, string> { ["env"] = "prod" },
				startAt = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc),
				reuseIfStatus = "Failed",
			},
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Created, response.StatusCode);
		Assert.Equal("start:inst-1:<null>:tags=1:startAt=2026-06-01T00:00:00.0000000Z:reuseIfStatus=Failed", Assert.Single(client.Calls));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartWorkflow_WithReuseIfStatusAndNoInstanceId_Is400()
	{
		FakeWorkflowClient client = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithClient(client);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/workflows", UriKind.Relative),
			new { name = "W", reuseIfStatus = "Failed" },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Empty(client.Calls);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartWorkflow_InvalidOptions_Is400NotAnUnhandled500()
	{
		FakeWorkflowClient client = new() { StartFailure = new ArgumentException("Tag key 'bad:key' must be 1-128 characters and must not contain ':'.", "options") };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithClient(client);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/workflows", UriKind.Relative),
			new { name = "W", instanceId = "inst-1", tags = new Dictionary<string, string> { ["bad:key"] = "v" } },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartWorkflow_WithNoInstanceId_GeneratesOneAndStillPassesOptions()
	{
		FakeWorkflowClient client = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithClient(client);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/workflows", UriKind.Relative),
			new { name = "W", tags = new Dictionary<string, string> { ["env"] = "prod" } },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Created, response.StatusCode);
		string call = Assert.Single(client.Calls);
		Assert.StartsWith("start:", call, StringComparison.Ordinal);
		Assert.Contains("tags=1", call, StringComparison.Ordinal);
	}
}
