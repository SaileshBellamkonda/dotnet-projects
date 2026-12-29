// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Json;
using System.Text;

using GoldBull.OpsRotaPlus.Api.Client;

using Microsoft.AspNetCore.Authorization;

namespace GoldBull.OpsRotaPlus.Api;

/// <summary>
/// The SLA target routes over a fake store: reading needs the read scope and changing the manage scope, and what the
/// deadlines cannot work with is refused.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SlaTargetRouteTests
{
	private const string ALL_SCOPES = "opsrotaplus.read opsrotaplus.manage";

	private const string BASE = "/opsrotaplus/v1/sla-targets";

	private readonly Fake<IOpsRotaPlusSlaStore> _sla = Fake<IOpsRotaPlusSlaStore>.New();

	[Theory]
	[InlineData("GET", "", OpsRotaPlusApiPolicyNames.READ)]
	[InlineData("GET", "/{id:guid}", OpsRotaPlusApiPolicyNames.READ)]
	[InlineData("POST", "", OpsRotaPlusApiPolicyNames.MANAGE)]
	[InlineData("PATCH", "/{id:guid}", OpsRotaPlusApiPolicyNames.MANAGE)]
	[InlineData("DELETE", "/{id:guid}", OpsRotaPlusApiPolicyNames.MANAGE)]
	public async Task ARoute_NamesItsPolicy(string method, string suffix, string policy)
	{
		using ApiHost host = await StartAsync().ConfigureAwait(true);

		RouteEndpoint endpoint = Assert.Single(host.Endpoints(), candidate =>
			candidate.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods[0] == method
			&& candidate.RoutePattern.RawText!.TrimEnd('/') == BASE + suffix);

		Assert.Equal([policy], endpoint.Metadata.OfType<IAuthorizeData>().Select(static data => data.Policy));
	}

	[Fact]
	public async Task AList_IsPagedAndNamesTheSeverity()
	{
		_sla.Returns(nameof(IOpsRotaPlusSlaStore.ListAsync), new[] { Target(AlertSeverity.High), Target(AlertSeverity.Low) });
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client("alice", ALL_SCOPES);

		ListResponse<SlaTargetResponse>? page = await client
			.GetFromJsonAsync<ListResponse<SlaTargetResponse>>($"{BASE}?assignmentGroupId={Samples.Id}", TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(["Low", "High"], page!.Items.Select(static target => target.Severity));
		Assert.Equal(Samples.Id, _sla.Calls[0].Arguments[0]);
	}

	[Fact]
	public async Task ACreate_ReachesTheStoreWithTheCallerAsActor()
	{
		_sla.Returns(nameof(IOpsRotaPlusSlaStore.CreateAsync), Samples.Id);
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client("alice", ALL_SCOPES);

		using HttpResponseMessage response = await client.PostAsJsonAsync(
			BASE,
			new CreateSlaTargetRequest { AssignmentGroupId = Samples.Id, Severity = "critical", ResolveMinutes = 1, WarnPercent = 99 },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Created, response.StatusCode);
		Assert.Equal($"{BASE}/{Samples.Id}", response.Headers.Location!.ToString());
		FakeCall call = Assert.Single(_sla.Calls, static call => call.Name == nameof(IOpsRotaPlusSlaStore.CreateAsync));
		Assert.Equal("alice", call.Actor);
		Assert.Equal(AlertSeverity.Critical, Assert.IsType<SlaTargetCreateRequest>(call.Arguments[0]).Severity);
	}

	[Theory]
	[InlineData("""{"assignmentGroupId":"11111111-2222-3333-4444-555555555555","severity":"High","resolveMinutes":0}""")]
	[InlineData("""{"assignmentGroupId":"11111111-2222-3333-4444-555555555555","severity":"High","resolveMinutes":10,"warnPercent":0}""")]
	[InlineData("""{"assignmentGroupId":"11111111-2222-3333-4444-555555555555","severity":"High","resolveMinutes":10,"warnPercent":100}""")]
	[InlineData("""{"assignmentGroupId":"11111111-2222-3333-4444-555555555555","severity":"Urgent","resolveMinutes":10}""")]
	[InlineData("""{"assignmentGroupId":"11111111-2222-3333-4444-555555555555","severity":"3","resolveMinutes":10}""")]
	[InlineData("""{"assignmentGroupId":"00000000-0000-0000-0000-000000000000","severity":"High","resolveMinutes":10}""")]
	[InlineData("""{"assignmentGroupId":"11111111-2222-3333-4444-555555555555","severity":"High","resolveMinutes":10,"deadline":"2026-01-01"}""")]
	[InlineData("""{"assignmentGroupId":"11111111-2222-3333-4444-555555555555","severity":null,"resolveMinutes":10}""")]
	[InlineData("""{"assignmentGroupId":"11111111-2222-3333-4444-555555555555","severity":null,"resolveMinutes":10,"isActive":false}""")]
	public async Task ACreateThatIsNotValid_IsRefused(string body)
	{
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client("alice", ALL_SCOPES);
		using StringContent content = new(body, Encoding.UTF8, "application/json");

		using HttpResponseMessage response = await client.PostAsync(new Uri(BASE, UriKind.Relative), content, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.DoesNotContain(_sla.Calls, static call => call.Name == nameof(IOpsRotaPlusSlaStore.CreateAsync));
	}

	[Theory]
	[InlineData("""{"resolveMinutes":0}""")]
	[InlineData("""{"warnPercent":100}""")]
	[InlineData("""{"severity":"Low"}""")]
	public async Task AChangeThatIsNotValid_IsRefused(string body)
	{
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client("alice", ALL_SCOPES);
		using StringContent content = new(body, Encoding.UTF8, "application/json");

		using HttpResponseMessage response = await client.PatchAsync(new Uri($"{BASE}/{Samples.Id}", UriKind.Relative), content, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Empty(_sla.Calls);
	}

	[Fact]
	public async Task ASecondActiveTarget_OfAGroupAndSeverity_IsRefused()
	{
		_sla.Returns(nameof(IOpsRotaPlusSlaStore.FindActiveAsync), Target(AlertSeverity.High));
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client("alice", ALL_SCOPES);
		CreateSlaTargetRequest request = new() { AssignmentGroupId = Samples.Id, Severity = "High", ResolveMinutes = 5 };

		using HttpResponseMessage second = await client.PostAsJsonAsync(BASE, request, TestContext.Current.CancellationToken).ConfigureAwait(true);
		using HttpResponseMessage inactive = await client.PostAsJsonAsync(BASE, request with { IsActive = false }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
		Assert.Equal(HttpStatusCode.Created, inactive.StatusCode);
		Assert.Single(_sla.Calls, static call => call.Name == nameof(IOpsRotaPlusSlaStore.CreateAsync));
	}

	// Two callers can pass the check together, and a change can activate a second target: the store then refuses.
	[Theory]
	[InlineData("POST", "")]
	[InlineData("PATCH", "/11111111-2222-3333-4444-555555555555")]
	public async Task ASecondActiveTarget_TheStoreRefuses_Answers409(string method, string suffix)
	{
		static object? Refuse(object?[] arguments) => throw new InvalidOperationException("The group already has an active SLA target for the severity.");
		_sla.Returns(nameof(IOpsRotaPlusSlaStore.CreateAsync), Refuse).Returns(nameof(IOpsRotaPlusSlaStore.UpdateAsync), Refuse);
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client("alice", ALL_SCOPES);
		using HttpRequestMessage request = new(new HttpMethod(method), BASE + suffix)
		{
			Content = new StringContent(
				method == "POST" ? """{"assignmentGroupId":"11111111-2222-3333-4444-555555555555","severity":"High","resolveMinutes":5}""" : """{"isActive":true}""",
				Encoding.UTF8,
				"application/json")
		};

		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
	}

	[Fact]
	public async Task AnUnknownTarget_Answers404()
	{
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client("alice", ALL_SCOPES);
		Uri path = new($"{BASE}/{Samples.Id}", UriKind.Relative);
		using StringContent content = new("{}", Encoding.UTF8, "application/json");

		using HttpResponseMessage get = await client.GetAsync(path, TestContext.Current.CancellationToken).ConfigureAwait(true);
		using HttpResponseMessage patch = await client.PatchAsync(path, content, TestContext.Current.CancellationToken).ConfigureAwait(true);
		using HttpResponseMessage delete = await client.DeleteAsync(path, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
		Assert.Equal(HttpStatusCode.NotFound, patch.StatusCode);
		Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
	}

	private static SlaTarget Target(AlertSeverity severity)
		=> new() { Id = Samples.Id, AssignmentGroupId = Samples.Id, Severity = severity, ResolveMinutes = 30, IsActive = true, CreatedAt = Samples.Time, UpdatedAt = Samples.Time };

	private Task<ApiHost> StartAsync()
		=> ApiHost.StartAsync(configureBuilder: builder => builder.Services.AddSingleton(_sla.Instance));
}
