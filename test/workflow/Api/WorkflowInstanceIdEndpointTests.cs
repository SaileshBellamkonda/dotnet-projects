// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Mvc.Testing;

using Refit;

namespace GoldBull.Workflow.Api;

/// <summary>
/// The API accepts an instance id, an entity name or an entity key only when it follows <see cref="InstanceIdRule"/>:
/// the routes that create an instance or address an entity answer <c>400</c>, name the field and reach no client, and
/// an id that follows the rule is accepted.
/// </summary>
/// <remarks>
/// The ids of an instance's own routes are not checked, so an id that predates the rule stays readable. A segment of one
/// or two dots cannot reach the server in an address (the client removes it first), so those two ids are tried where the
/// id travels in the body, and a key or name of dots in the middle stands for them on the entity routes.
/// </remarks>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowInstanceIdEndpointTests
{
	[Theory]
	[InlineData(".")]
	[InlineData("..")]
	[InlineData("a.b")]
	[InlineData("a/b")]
	[InlineData("a\\b")]
	[InlineData("a%2Fb")]
	[InlineData("a b")]
	[InlineData("a\tb")]
	[InlineData("a/.")]
	[InlineData("a%2E")]
	public async Task AStartWithAnIdOutsideTheRule_IsRefused_AndStartsNothing(string instanceId)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		FakeWorkflowClient fakeClient = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndClient(new FakeWorkflowStore(), fakeClient);
		using HttpClient http = host.CreateClient();

		using ApiResponse<StartWorkflowResponse> response = await WorkflowApiClientFactory.Create(http)
			.StartWorkflowAsync("default", new StartWorkflowRequest { Name = "Sample", InstanceId = instanceId }, cancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Contains("InstanceId", Assert.IsAssignableFrom<ApiException>(response.Error).Content, StringComparison.Ordinal);
		Assert.Empty(fakeClient.Calls);
	}

	[Fact]
	public async Task AStartWithAnIdOf256Characters_IsRefused_AndStartsNothing()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		FakeWorkflowClient fakeClient = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndClient(new FakeWorkflowStore(), fakeClient);
		using HttpClient http = host.CreateClient();

		using ApiResponse<StartWorkflowResponse> response = await WorkflowApiClientFactory.Create(http)
			.StartWorkflowAsync("default", new StartWorkflowRequest { Name = "Sample", InstanceId = new string('a', 256) }, cancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Contains("InstanceId", Assert.IsAssignableFrom<ApiException>(response.Error).Content, StringComparison.Ordinal);
		Assert.Empty(fakeClient.Calls);
	}

	[Theory]
	[InlineData("Заказ")]
	[InlineData("order:2026_07-1@x")]
	public async Task AStartWithAnIdInsideTheRule_IsAccepted(string instanceId)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		FakeWorkflowClient fakeClient = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndClient(new FakeWorkflowStore(), fakeClient);
		using HttpClient http = host.CreateClient();

		using ApiResponse<StartWorkflowResponse> response = await WorkflowApiClientFactory.Create(http)
			.StartWorkflowAsync("default", new StartWorkflowRequest { Name = "Sample", InstanceId = instanceId }, cancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Created, response.StatusCode);
		Assert.Equal(instanceId, response.Content?.InstanceId);
	}

	[Fact]
	public async Task AStartWithAnIdOf255Characters_IsAccepted()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string instanceId = new('a', 255);
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndClient(new FakeWorkflowStore(), new FakeWorkflowClient());
		using HttpClient http = host.CreateClient();

		using ApiResponse<StartWorkflowResponse> response = await WorkflowApiClientFactory.Create(http)
			.StartWorkflowAsync("default", new StartWorkflowRequest { Name = "Sample", InstanceId = instanceId }, cancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Created, response.StatusCode);
		Assert.Equal(instanceId, response.Content?.InstanceId);
	}

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	public async Task AStartWithABlankId_GetsAGeneratedOne(string instanceId)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		FakeWorkflowClient fakeClient = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndClient(new FakeWorkflowStore(), fakeClient);
		using HttpClient http = host.CreateClient();

		using ApiResponse<StartWorkflowResponse> response = await WorkflowApiClientFactory.Create(http)
			.StartWorkflowAsync("default", new StartWorkflowRequest { Name = "Sample", InstanceId = instanceId }, cancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Created, response.StatusCode);
		Assert.Equal(32, response.Content?.InstanceId.Length);
	}

	[Fact]
	public async Task ARefusedId_IsNeverRepeatedInTheProblem()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndClient(new FakeWorkflowStore(), new FakeWorkflowClient());
		using HttpClient http = host.CreateClient();
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);

		using ApiResponse<StartWorkflowResponse> start = await api
			.StartWorkflowAsync("default", new StartWorkflowRequest { Name = "Sample", InstanceId = "x/SECRETTOKEN" }, cancellationToken)
			.ConfigureAwait(true);
		using ApiResponse<string> signal = await api
			.SignalEntityAsync("default", "counter", "x.SECRETTOKEN", new SignalEntityRequest { Operation = "add" }, cancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, start.StatusCode);
		Assert.DoesNotContain("SECRETTOKEN", Assert.IsAssignableFrom<ApiException>(start.Error).Content, StringComparison.Ordinal);
		Assert.Equal(HttpStatusCode.BadRequest, signal.StatusCode);
		Assert.DoesNotContain("SECRETTOKEN", Assert.IsAssignableFrom<ApiException>(signal.Error).Content, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(".")]
	[InlineData("..")]
	[InlineData("a.b")]
	[InlineData("a/b")]
	[InlineData("a\\b")]
	[InlineData("a%2Fb")]
	[InlineData("a b")]
	[InlineData("a\tb")]
	public async Task ARestartWithANewIdOutsideTheRule_IsRefused_AndStartsNothing(string newInstanceId)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		FakeWorkflowClient fakeClient = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndClient(new FakeWorkflowStore(), fakeClient);
		using HttpClient http = host.CreateClient();

		using ApiResponse<StartWorkflowResponse> response = await WorkflowApiClientFactory.Create(http)
			.RestartWorkflowAsync("default", "source", new RestartWorkflowRequest { NewInstanceId = newInstanceId }, cancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Contains("NewInstanceId", Assert.IsAssignableFrom<ApiException>(response.Error).Content, StringComparison.Ordinal);
		Assert.Empty(fakeClient.Calls);
	}

	[Fact]
	public async Task ARestartWithANewIdOf256Characters_IsRefused_AndStartsNothing()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		FakeWorkflowClient fakeClient = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndClient(new FakeWorkflowStore(), fakeClient);
		using HttpClient http = host.CreateClient();

		using ApiResponse<StartWorkflowResponse> response = await WorkflowApiClientFactory.Create(http)
			.RestartWorkflowAsync("default", "source", new RestartWorkflowRequest { NewInstanceId = new string('a', 256) }, cancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Contains("NewInstanceId", Assert.IsAssignableFrom<ApiException>(response.Error).Content, StringComparison.Ordinal);
		Assert.Empty(fakeClient.Calls);
	}

	[Theory]
	[InlineData("a.b", "entityKey")]
	[InlineData("a/b", "entityKey")]
	[InlineData("a\\b", "entityKey")]
	[InlineData("a%2Fb", "entityKey")]
	[InlineData("a b", "entityKey")]
	[InlineData("a\tb", "entityKey")]
	[InlineData("a..", "entityKey")]
	public async Task AnEntityRouteWithAKeyOutsideTheRule_Is400NamingTheKey_AndReachesNoClient(string entityKey, string field)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		FakeWorkflowClient fakeClient = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndClient(new FakeWorkflowStore(), fakeClient);
		using HttpClient http = host.CreateClient();
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);

		using ApiResponse<StartWorkflowResponse> call = await api
			.CallEntityAsync("default", "counter", entityKey, new CallEntityRequest { Operation = "add" }, cancellationToken).ConfigureAwait(true);
		using ApiResponse<string> signal = await api
			.SignalEntityAsync("default", "counter", entityKey, new SignalEntityRequest { Operation = "add" }, cancellationToken).ConfigureAwait(true);
		using ApiResponse<string> release = await api
			.ForceReleaseEntityLockAsync("default", "counter", entityKey, new ControlRequest(), cancellationToken).ConfigureAwait(true);

		AssertRefused(field, call.StatusCode, call.Error);
		AssertRefused(field, signal.StatusCode, signal.Error);
		AssertRefused(field, release.StatusCode, release.Error);
		Assert.Empty(fakeClient.Calls);
	}

	[Fact]
	public async Task AnEntityRouteWithAKeyOf256Characters_Is400NamingTheKey_AndReachesNoClient()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		FakeWorkflowClient fakeClient = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndClient(new FakeWorkflowStore(), fakeClient);
		using HttpClient http = host.CreateClient();

		using ApiResponse<string> signal = await WorkflowApiClientFactory.Create(http)
			.SignalEntityAsync("default", "counter", new string('k', 256), new SignalEntityRequest { Operation = "add" }, cancellationToken)
			.ConfigureAwait(true);

		AssertRefused("entityKey", signal.StatusCode, signal.Error);
		Assert.Empty(fakeClient.Calls);
	}

	[Theory]
	[InlineData("a.b")]
	[InlineData("a b")]
	[InlineData("a%2Fb")]
	public async Task AnEntityRouteWithANameOutsideTheRule_Is400NamingTheName_AndReachesNoClient(string entityName)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		FakeWorkflowClient fakeClient = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndClient(new FakeWorkflowStore(), fakeClient);
		using HttpClient http = host.CreateClient();
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);

		using ApiResponse<StartWorkflowResponse> call = await api
			.CallEntityAsync("default", entityName, "k", new CallEntityRequest { Operation = "add" }, cancellationToken).ConfigureAwait(true);
		using ApiResponse<string> signal = await api
			.SignalEntityAsync("default", entityName, "k", new SignalEntityRequest { Operation = "add" }, cancellationToken).ConfigureAwait(true);
		using ApiResponse<string> release = await api
			.ForceReleaseEntityLockAsync("default", entityName, "k", new ControlRequest(), cancellationToken).ConfigureAwait(true);

		AssertRefused("entityName", call.StatusCode, call.Error);
		AssertRefused("entityName", signal.StatusCode, signal.Error);
		AssertRefused("entityName", release.StatusCode, release.Error);
		Assert.Empty(fakeClient.Calls);
	}

	[Theory]
	[InlineData("a.b")]
	[InlineData("a/b")]
	[InlineData("a b")]
	public async Task TheEntityReadRoutesWithAKeyOutsideTheRule_Are400NamingTheKey(string entityKey)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndClient(new FakeWorkflowStore(), new FakeWorkflowClient());
		using HttpClient http = host.CreateClient();
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);

		using ApiResponse<EntityResponse> entity = await api.GetEntityAsync("default", "counter", entityKey, includeState: null, cancellationToken).ConfigureAwait(true);
		using ApiResponse<IReadOnlyList<EntityBacklogMessageResponse>> backlog = await api.GetEntityBacklogAsync("default", "counter", entityKey, limit: null, cancellationToken).ConfigureAwait(true);

		AssertRefused("entityKey", entity.StatusCode, entity.Error);
		AssertRefused("entityKey", backlog.StatusCode, backlog.Error);
	}

	[Theory]
	[InlineData("Заказ")]
	[InlineData("order:2026_07-1@x")]
	public async Task ASignalWithAKeyInsideTheRule_ReachesTheClient(string entityKey)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		FakeWorkflowClient fakeClient = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndClient(new FakeWorkflowStore(), fakeClient);
		using HttpClient http = host.CreateClient();

		using ApiResponse<string> signal = await WorkflowApiClientFactory.Create(http)
			.SignalEntityAsync("default", "counter", entityKey, new SignalEntityRequest { Operation = "add" }, cancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Accepted, signal.StatusCode);
		Assert.StartsWith($"signal:add:@counter@{entityKey}:", Assert.Single(fakeClient.Calls), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("a.b")]
	[InlineData("a b")]
	[InlineData("a%2Fb")]
	[InlineData("a\\b")]
	[InlineData("@@k")]
	[SuppressMessage("Design", "CA1030:Use events where appropriate", Justification = "A test method name, not a CLR event.")]
	public async Task ARaiseEventForAnIdOutsideTheRule_Is400NamingTheField_AndReachesNoClient(string instanceId)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		FakeWorkflowClient fakeClient = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndClient(new FakeWorkflowStore(), fakeClient);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri($"/v1/api/default/workflows/{Uri.EscapeDataString(instanceId)}/raiseEvent/Approved", UriKind.Relative),
			new { n = 1 },
			cancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Contains("instanceId", await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(true), StringComparison.Ordinal);
		Assert.Empty(fakeClient.Calls);
	}

	[Theory]
	[InlineData("Заказ")]
	[InlineData("order:1_a-b@c")]
	[SuppressMessage("Design", "CA1030:Use events where appropriate", Justification = "A test method name, not a CLR event.")]
	public async Task ARaiseEventForAnIdInsideTheRule_IsAccepted(string instanceId)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		FakeWorkflowClient fakeClient = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndClient(new FakeWorkflowStore(), fakeClient);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri($"/v1/api/default/workflows/{Uri.EscapeDataString(instanceId)}/raiseEvent/Approved", UriKind.Relative),
			new { n = 1 },
			cancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
		Assert.StartsWith($"raise:Approved:{instanceId}:", Assert.Single(fakeClient.Calls), StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Design", "CA1030:Use events where appropriate", Justification = "A test method name, not a CLR event.")]
	public async Task ARaiseEventThroughTheRealClient_IsRefusedAs400_NotAServerFault_AndQueuesNothing()
	{
		// No fake client is registered here, so the route uses the engine's own WorkflowClient over the store, which
		// throws for an id outside the rule: the route has to have answered before that.
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage refused = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/workflows/a.b/raiseEvent/Approved", UriKind.Relative), new { n = 1 }, cancellationToken).ConfigureAwait(true);
		Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
		Assert.Null(store.LastSentMessages);

		using HttpResponseMessage accepted = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/workflows/order:1_a-b/raiseEvent/Approved", UriKind.Relative), new { n = 1 }, cancellationToken).ConfigureAwait(true);
		Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
		Assert.Equal("order:1_a-b", Assert.Single(store.LastSentMessages!).TargetInstanceId);
	}

	private static void AssertRefused(string field, HttpStatusCode? status, ApiExceptionBase? error)
	{
		Assert.Equal(HttpStatusCode.BadRequest, status);
		Assert.Contains(field, Assert.IsAssignableFrom<ApiException>(error).Content, StringComparison.Ordinal);
	}
}
