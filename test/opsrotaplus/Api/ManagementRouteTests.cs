// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

using GoldBull.OpsRotaPlus.Api.Client;

using Microsoft.AspNetCore.Authorization;

namespace GoldBull.OpsRotaPlus.Api;

/// <summary>
/// The routes of users, groups, assignment groups, shifts, escalation levels, automation rules and on-call over a fake
/// store: what each needs, what reaches the store and what a failure answers.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ManagementRouteTests
{
	private const string ALL_SCOPES = "opsrotaplus.read opsrotaplus.respond opsrotaplus.manage opsrotaplus.admin";

	private const string READ = OpsRotaPlusApiPolicyNames.READ;

	private const string MANAGE = OpsRotaPlusApiPolicyNames.MANAGE;

	private const string ADMIN = OpsRotaPlusApiPolicyNames.ADMIN;

	private readonly Fake<IOpsRotaPlusDataOperations> _data = Fake<IOpsRotaPlusDataOperations>.New();

	public static TheoryData<string, string> RoutePolicies
	{
		get
		{
			TheoryData<string, string> routes = [];

			foreach ((string resource, string write) in new[] { ("users", ADMIN), ("groups", MANAGE), ("assignment-groups", MANAGE), ("shifts", MANAGE), ("escalation-levels", MANAGE) })
			{
				routes.Add($"GET {resource}", READ);
				routes.Add($"GET {resource}/{{id:guid}}", READ);
				routes.Add($"POST {resource}", write);
				routes.Add($"PATCH {resource}/{{id:guid}}", write);
				routes.Add($"DELETE {resource}/{{id:guid}}", write);
			}

			// A rule can start an automation and its settings can hold anything, so even reading one needs the admin scope.
			routes.Add("GET automation-rules", ADMIN);
			routes.Add("GET automation-rules/{id:guid}", ADMIN);
			routes.Add("POST automation-rules", ADMIN);
			routes.Add("PATCH automation-rules/{id:guid}", ADMIN);
			routes.Add("DELETE automation-rules/{id:guid}", ADMIN);

			routes.Add("GET groups/{id:guid}/users", READ);
			routes.Add("PUT groups/{id:guid}/users/{userId:guid}", MANAGE);
			routes.Add("DELETE groups/{id:guid}/users/{userId:guid}", MANAGE);
			routes.Add("GET oncall", READ);
			return routes;
		}
	}

	[Theory]
	[MemberData(nameof(RoutePolicies))]
	public async Task ARoute_NamesItsPolicy(string route, string policy)
	{
		ArgumentNullException.ThrowIfNull(route);
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		string[] parts = route.Split(' ');

		RouteEndpoint endpoint = Assert.Single(host.Endpoints(), candidate =>
			candidate.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods[0] == parts[0]
			&& candidate.RoutePattern.RawText!.TrimEnd('/') == $"/opsrotaplus/v1/{parts[1]}");

		Assert.Equal([policy], endpoint.Metadata.OfType<IAuthorizeData>().Select(static data => data.Policy));
	}

	[Fact]
	public async Task AList_IsPagedInAStableOrder_WithTheTotalCount()
	{
		_data.Returns(nameof(IOpsRotaPlusDataOperations.GetActiveUsersAsync),
			new[] { Samples.User("carol"), Samples.User("alice"), Samples.User("bob") });
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client("alice", ALL_SCOPES);

		ListResponse<UserResponse>? page = await client
			.GetFromJsonAsync<ListResponse<UserResponse>>("/opsrotaplus/v1/users?skip=1&take=1", TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(3, page!.TotalCount);
		Assert.Equal("bob", Assert.Single(page.Items).UserId);
	}

	[Theory]
	[InlineData("users?take=0")]
	[InlineData("users?take=501")]
	[InlineData("users?skip=-1")]
	[InlineData("oncall?skip=-1")]
	[InlineData("shifts")]
	[InlineData("shifts?from=2026-03-02T00:00:00Z&to=2026-03-03T00:00:00Z")]
	[InlineData("shifts?assignmentGroupId=11111111-2222-3333-4444-555555555555&from=2026-03-03T00:00:00Z&to=2026-03-02T00:00:00Z")]
	public async Task AQueryOutOfRange_IsRefused(string path)
		=> await AssertRefusedAsync(HttpMethod.Get, path, null).ConfigureAwait(true);

	[Theory]
	[InlineData("POST", "users", """{"userId":"a","email":"a@example.com","isAdmin":true}""")]
	[InlineData("POST", "users", """{"userId":" ","email":"a@example.com"}""")]
	[InlineData("POST", "users", """{"userId":"a","email":"nobody"}""")]
	[InlineData("POST", "users", """{"email":"a@example.com"}""")]
	[InlineData("POST", "groups", """{"name":""}""")]
	[InlineData("PATCH", "groups/11111111-2222-3333-4444-555555555555", """{"name":" "}""")]
	[InlineData("POST", "assignment-groups", """{"groupId":"g","groupName":""}""")]
	[InlineData("POST", "shifts", """{"assignmentGroupId":"00000000-0000-0000-0000-000000000000","userId":"11111111-2222-3333-4444-555555555555","startTime":"2026-03-01T00:00:00Z","endTime":"2026-03-02T00:00:00Z"}""")]
	[InlineData("POST", "shifts", """{"assignmentGroupId":"11111111-2222-3333-4444-555555555555","userId":"11111111-2222-3333-4444-555555555555","startTime":"2026-03-02T00:00:00Z","endTime":"2026-03-02T00:00:00Z"}""")]
	[InlineData("POST", "escalation-levels", """{"assignmentGroupId":"11111111-2222-3333-4444-555555555555"}""")]
	[InlineData("POST", "escalation-levels", """{"assignmentGroupId":"11111111-2222-3333-4444-555555555555","targetOnCall":true,"targetUserId":"11111111-2222-3333-4444-555555555555"}""")]
	[InlineData("POST", "escalation-levels", """{"assignmentGroupId":"11111111-2222-3333-4444-555555555555","targetOnCall":true,"level":0}""")]
	[InlineData("POST", "escalation-levels", """{"assignmentGroupId":"11111111-2222-3333-4444-555555555555","targetOnCall":true,"delaySeconds":0}""")]
	[InlineData("POST", "escalation-levels", """{"assignmentGroupId":"11111111-2222-3333-4444-555555555555","targetOnCall":true,"action":"1"}""")]
	[InlineData("POST", "escalation-levels", """{"assignmentGroupId":"11111111-2222-3333-4444-555555555555","targetOnCall":true,"notificationType":"Pigeon"}""")]
	[InlineData("POST", "automation-rules", """{"tool":"Shell"}""")]
	[InlineData("POST", "automation-rules", """{"tool":null}""")]
	[InlineData("POST", "automation-rules", """{"tool":"Workflow","toolConfig":[1]}""")]
	public async Task ABodyThatIsNotValid_IsRefused(string method, string path, string body)
		=> await AssertRefusedAsync(new HttpMethod(method), path, body).ConfigureAwait(true);

	[Fact]
	public async Task ACreate_ReachesTheStoreWithTheCallerAsActor_AndAnswers201WithTheLocation()
	{
		_data.Returns(nameof(IOpsRotaPlusDataOperations.CreateEscalationMatrixAsync), Samples.Id);
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client("alice", ALL_SCOPES);

		using HttpResponseMessage response = await client.PostAsJsonAsync(
			"/opsrotaplus/v1/escalation-levels",
			new CreateEscalationLevelRequest { AssignmentGroupId = Samples.Id, TargetOnCall = true, NotificationType = "sms" },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Created, response.StatusCode);
		Assert.Equal($"/opsrotaplus/v1/escalation-levels/{Samples.Id}", response.Headers.Location!.ToString());
		FakeCall call = Assert.Single(_data.Calls);
		Assert.Equal("alice", call.Actor);
		EscalationMatrixCreateRequest request = Assert.IsType<EscalationMatrixCreateRequest>(call.Arguments[0]);
		Assert.True(request.TargetOnCall);
		Assert.Equal(NotificationType.Sms, request.NotificationType);
		Assert.Equal("""{"true":[]}""", request.Conditions.ToJsonString());
	}

	[Theory]
	[InlineData("users")]
	[InlineData("groups")]
	[InlineData("assignment-groups")]
	[InlineData("shifts")]
	[InlineData("escalation-levels")]
	[InlineData("automation-rules")]
	public async Task AnUnknownIdentifier_Answers404_ForGetPatchAndDelete(string resource)
	{
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client("alice", ALL_SCOPES);
		Uri path = new($"/opsrotaplus/v1/{resource}/{Samples.Id}", UriKind.Relative);
		using StringContent body = new("{}", Encoding.UTF8, "application/json");

		using HttpResponseMessage get = await client.GetAsync(path, TestContext.Current.CancellationToken).ConfigureAwait(true);
		using HttpResponseMessage patch = await client.PatchAsync(path, body, TestContext.Current.CancellationToken).ConfigureAwait(true);
		using HttpResponseMessage delete = await client.DeleteAsync(path, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
		Assert.Equal(HttpStatusCode.NotFound, patch.StatusCode);
		Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
		Assert.All(_data.Calls.Where(static call => !call.Name.StartsWith("Get", StringComparison.Ordinal)), static call => Assert.Equal("alice", call.Actor));
	}

	[Theory]
	[InlineData("23505", HttpStatusCode.Conflict)]
	[InlineData("23503", HttpStatusCode.Conflict)]
	[InlineData("23P01", HttpStatusCode.Conflict)]
	[InlineData("23514", HttpStatusCode.BadRequest)]
	[InlineData("22001", HttpStatusCode.BadRequest)]
	public async Task AConstraintViolation_BecomesAProblemThatQuotesNoSql(string sqlState, HttpStatusCode expected)
	{
		_data.Returns(nameof(IOpsRotaPlusDataOperations.CreateGroupAsync), _ => throw FakeDbException.WithState(sqlState));
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client("alice", ALL_SCOPES);

		using HttpResponseMessage response = await client
			.PostAsJsonAsync("/opsrotaplus/v1/groups", new CreateGroupRequest { Name = "ops" }, TestContext.Current.CancellationToken).ConfigureAwait(true);
		string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(expected, response.StatusCode);
		Assert.Equal("application/problem+json", response.Content.Headers.ContentType!.MediaType);
		Assert.DoesNotContain("secret", body, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("INSERT", body, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	public async Task OnCall_ListsWhoTheStoreNames_WithTheShiftThatPutsThemThere()
	{
		_data.Returns(nameof(IOpsRotaPlusDataOperations.GetActiveAssignmentGroupsAsync), new[] { Samples.AssignmentGroup() });
		_data.Returns(nameof(IOpsRotaPlusDataOperations.GetShiftRostersByAssignmentGroupAsync),
			new[] { Samples.Shift(Samples.OtherId, 1), Samples.Shift(Samples.Id, 5) });
		Fake<IOpsRotaPlusOverrideStore> overrides = Fake<IOpsRotaPlusOverrideStore>.New()
			.Returns(nameof(IOpsRotaPlusOverrideStore.GetOnCallAsync), new[] { Samples.Id });
		using ApiHost host = await ApiHost.StartAsync(configureBuilder: builder => builder.Services
			.AddSingleton(_data.Instance)
			.AddSingleton(overrides.Instance)).ConfigureAwait(true);
		using HttpClient client = host.Client("alice", READ);

		ListResponse<OnCallResponse>? onCall = await client
			.GetFromJsonAsync<ListResponse<OnCallResponse>>("/opsrotaplus/v1/oncall?at=2026-03-01T10:00:00%2B02:00", TestContext.Current.CancellationToken).ConfigureAwait(true);

		OnCallResponse entry = Assert.Single(onCall!.Items);
		Assert.Equal(Samples.Id, entry.UserId);
		Assert.Equal(Samples.Id, entry.ShiftId);
		Assert.Equal(5, entry.Priority);
		Assert.Null(entry.OverrideId);
		Assert.Equal(new DateTime(2026, 3, 1, 8, 0, 0, DateTimeKind.Utc), overrides.Calls.Single(static call => call.Name == nameof(IOpsRotaPlusOverrideStore.GetOnCallAsync)).Arguments[1]);
		FakeCall shifts = _data.Calls.Single(static call => call.Name == nameof(IOpsRotaPlusDataOperations.GetShiftRostersByAssignmentGroupAsync));

		// The window the store is asked for holds only the instant: a shift that starts exactly then is on call.
		Assert.Equal(new DateTime(2026, 3, 1, 8, 0, 0, DateTimeKind.Utc), shifts.Arguments[1]);
		Assert.Equal(new DateTime(2026, 3, 1, 8, 0, 0, DateTimeKind.Utc).AddTicks(10), shifts.Arguments[2]);
	}

	private Task<ApiHost> StartAsync()
		=> ApiHost.StartAsync(configureBuilder: builder => builder.Services.AddSingleton(_data.Instance));

	private async Task AssertRefusedAsync(HttpMethod method, string path, string? body)
	{
		using ApiHost host = await StartAsync().ConfigureAwait(false);
		using HttpClient client = host.Client("alice", ALL_SCOPES);
		using HttpRequestMessage request = new(method, $"/opsrotaplus/v1/{path}");

		if (body is not null)
		{
			request.Content = new StringContent(body, Encoding.UTF8, "application/json");
		}

		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.DoesNotContain(_data.Calls, static call => !call.Name.StartsWith("Get", StringComparison.Ordinal));
	}
}
