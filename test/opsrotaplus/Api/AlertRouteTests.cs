// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;

using GoldBull.OpsRotaPlus.Api.Client;

using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;

namespace GoldBull.OpsRotaPlus.Api;

/// <summary>
/// The alert routes over a fake alert service and fake queries: which right each needs, who the actor is, and what each
/// answer of the service becomes.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AlertRouteTests
{
	private const string ALL_SCOPES = "opsrotaplus.read opsrotaplus.respond opsrotaplus.manage";

	private const string BASE = "/opsrotaplus/v1/alerts";

	private static readonly string _one = $"{BASE}/{Samples.Id}";

	private readonly Fake<IOpsRotaPlusAlertService> _service = Fake<IOpsRotaPlusAlertService>.New();

	private readonly Fake<IOpsRotaPlusAlertQueries> _queries = Fake<IOpsRotaPlusAlertQueries>.New();

	private readonly Fake<IOpsRotaPlusDataOperations> _data = Fake<IOpsRotaPlusDataOperations>.New();

	public AlertRouteTests()
	{
		_data.Returns(nameof(IOpsRotaPlusDataOperations.GetUserByExternalIdAsync), Samples.User("alice", Samples.OtherId));
		_data.Returns(nameof(IOpsRotaPlusDataOperations.GetAssignmentGroupByIdAsync), Samples.AssignmentGroup());
	}

	[Theory]
	[InlineData("GET", "", OpsRotaPlusApiPolicyNames.READ)]
	[InlineData("GET", "/{id:guid}", OpsRotaPlusApiPolicyNames.READ)]
	[InlineData("POST", "", OpsRotaPlusApiPolicyNames.RESPOND)]
	[InlineData("POST", "/{id:guid}/acknowledge", OpsRotaPlusApiPolicyNames.RESPOND)]
	[InlineData("POST", "/{id:guid}/resolve", OpsRotaPlusApiPolicyNames.RESPOND)]
	[InlineData("POST", "/{id:guid}/reassign", OpsRotaPlusApiPolicyNames.RESPOND)]
	[InlineData("POST", "/{id:guid}/refresh-deadline", OpsRotaPlusApiPolicyNames.RESPOND)]
	[InlineData("POST", "/{id:guid}/ticket", OpsRotaPlusApiPolicyNames.MANAGE)]
	public async Task ARoute_NamesItsPolicy(string method, string suffix, string policy)
	{
		using ApiHost host = await StartAsync().ConfigureAwait(true);

		RouteEndpoint endpoint = Assert.Single(host.Endpoints(), candidate =>
			candidate.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods[0] == method
			&& candidate.RoutePattern.RawText!.TrimEnd('/') == BASE + suffix);

		Assert.Equal([policy], endpoint.Metadata.OfType<IAuthorizeData>().Select(static data => data.Policy));
	}

	[Fact]
	public async Task NoRoute_SetsADeadline()
	{
		using ApiHost host = await StartAsync().ConfigureAwait(true);

		Assert.Equal(
			["refresh-deadline"],
			host.Endpoints().Select(static endpoint => endpoint.RoutePattern.RawText!).Where(static route => route.Contains("deadline", StringComparison.Ordinal))
				.Select(static route => route[(route.LastIndexOf('/') + 1)..]));
	}

	[Fact]
	public async Task AList_PassesItsFiltersOn()
	{
		_queries.Returns(nameof(IOpsRotaPlusAlertQueries.ListAsync), new AlertPage { Alerts = [Alert()], ContinuationToken = "next" });
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client("alice", ALL_SCOPES);

		AlertPageResponse? page = await client.GetFromJsonAsync<AlertPageResponse>(
			$"{BASE}?status=open&status=Unacknowledged&severity=critical&assignmentGroupId={Samples.Id}&openedFrom=2026-03-01T02:00:00%2B02:00&pageSize=2&continuationToken=abc",
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal("next", page!.ContinuationToken);
		AlertResponse alert = Assert.Single(page.Alerts);
		Assert.Equal(("Open", "High"), (alert.Status, alert.Severity));
		AlertQuery query = Assert.IsType<AlertQuery>(_queries.Calls[0].Arguments[0]);
		Assert.Equal([AlertStatus.Open, AlertStatus.Unacknowledged], query.Statuses);
		Assert.Equal([AlertSeverity.Critical], query.Severities);
		Assert.Equal(Samples.Id, query.AssignmentGroupId);
		Assert.Equal(new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc), query.OpenedFrom);
		Assert.Equal((2, "abc"), (query.PageSize, query.ContinuationToken));
	}

	[Theory]
	[InlineData("?pageSize=0")]
	[InlineData("?pageSize=501")]
	[InlineData("?status=Closed")]
	[InlineData("?severity=2")]
	public async Task AListWithABadFilter_IsRefused(string query)
	{
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client("alice", ALL_SCOPES);

		using HttpResponseMessage response = await client.GetAsync(new Uri(BASE + query, UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Empty(_queries.Calls);
	}

	// The caller learns only that the request is not valid, so the log has to say where the refusal came from.
	[Fact]
	public async Task AnArgumentThatTheStoreRefuses_IsLoggedByTypeAndRoute_WithNothingOfTheRequest()
	{
		_queries.Returns(nameof(IOpsRotaPlusAlertQueries.ListAsync), _ => throw new ArgumentOutOfRangeException("continuationToken", "bad S3CRET"));
		using CapturedLogs logs = new();
		using ApiHost host = await ApiHost.StartAsync(configureBuilder: builder =>
		{
			builder.Logging.AddProvider(logs);
			builder.Services.AddSingleton(_service.Instance).AddSingleton(_queries.Instance).AddSingleton(_data.Instance);
		}).ConfigureAwait(true);
		using HttpClient client = host.Client("alice", ALL_SCOPES);

		using HttpResponseMessage response = await client
			.GetAsync(new Uri($"{BASE}?continuationToken=S3CRET", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		(_, LogLevel level, string text) = Assert.Single(logs.Entries, static entry => entry.Category.StartsWith("GoldBull", StringComparison.Ordinal));
		Assert.Equal(LogLevel.Warning, level);
		Assert.Contains(nameof(ArgumentOutOfRangeException), text, StringComparison.Ordinal);
		Assert.Contains("/opsrotaplus/v1/alerts", text, StringComparison.Ordinal);
		Assert.DoesNotContain("S3CRET", text, StringComparison.Ordinal);
	}

	[Fact]
	public async Task AContinuationTokenNoPageReturned_IsRefused()
	{
		_queries.Returns(nameof(IOpsRotaPlusAlertQueries.ListAsync), _ => throw new ArgumentException("bad token"));
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client("alice", ALL_SCOPES);

		using HttpResponseMessage response = await client.GetAsync(new Uri($"{BASE}?continuationToken=x", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
	}

	[Fact]
	public async Task AGet_AnswersTheAlertWithItsSeverityDeadlineAndHistory()
	{
		_queries.Returns(nameof(IOpsRotaPlusAlertQueries.GetDetailsAsync), new AlertDetails
		{
			Alert = Alert() with { Deadline = new AlertDeadline { ResolveBy = Samples.Time, Origin = AlertDeadlineOrigin.SlaTarget } },
			History = [new AlertHistoryEntry { Event = new AlertEvent { AlertId = Samples.Id, RunNumber = 1, Kind = AlertEventKind.Opened }, RecordedAt = Samples.Time }]
		});
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client("alice", ALL_SCOPES);

		AlertDetailsResponse? details = await client.GetFromJsonAsync<AlertDetailsResponse>(_one, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal("High", details!.Alert.Severity);
		Assert.Equal((Samples.Time, "SlaTarget"), (details.Alert.Deadline.ResolveBy!.Value, details.Alert.Deadline.Origin));
		Assert.Equal("Opened", Assert.Single(details.History).Kind);
	}

	[Theory]
	[InlineData(true, HttpStatusCode.Created)]
	[InlineData(false, HttpStatusCode.OK)]
	public async Task AnOpen_GoesThroughTheAlertService_WithTheCallerAsActor(bool created, HttpStatusCode expected)
	{
		_service.Returns(nameof(IOpsRotaPlusAlertService.OpenAsync), new AlertOpenResult { Alert = Alert(), Created = created });
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client("alice", ALL_SCOPES);

		using HttpResponseMessage response = await client.PostAsJsonAsync(
			BASE,
			new OpenAlertRequest { AssignmentGroupId = Samples.Id, DedupKey = "disk:web-1", Data = new JsonObject { ["host"] = "web-1" }, Severity = "low" },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(expected, response.StatusCode);
		FakeCall call = Assert.Single(_service.Calls);
		Assert.Equal("alice", call.Actor);
		AlertOpenRequest request = Assert.IsType<AlertOpenRequest>(call.Arguments[0]);
		Assert.Equal((AlertSeverity.Low, "disk:web-1", null), (request.Severity, request.DedupKey, request.TicketReference));
	}

	[Theory]
	[InlineData("""{"assignmentGroupId":"00000000-0000-0000-0000-000000000000","dedupKey":"k"}""")]
	[InlineData("""{"assignmentGroupId":"11111111-2222-3333-4444-555555555555","dedupKey":" "}""")]
	[InlineData("""{"assignmentGroupId":"11111111-2222-3333-4444-555555555555","dedupKey":null}""")]
	[InlineData("""{"assignmentGroupId":"11111111-2222-3333-4444-555555555555","dedupKey":"k","data":[1]}""")]
	[InlineData("""{"assignmentGroupId":"11111111-2222-3333-4444-555555555555","dedupKey":"k","severity":"Urgent"}""")]
	// Linking a ticket needs the manage scope and has its own route.
	[InlineData("""{"assignmentGroupId":"11111111-2222-3333-4444-555555555555","dedupKey":"k","ticketReference":"INC1"}""")]
	// The service reports its own failures under these keys, so a caller could otherwise take such a report in.
	[InlineData("""{"assignmentGroupId":"11111111-2222-3333-4444-555555555555","dedupKey":"intake:alertmanager:failed:2026-03-01"}""")]
	[InlineData("""{"assignmentGroupId":"11111111-2222-3333-4444-555555555555","dedupKey":"Intake:x"}""")]
	public async Task AnOpenThatIsNotValid_IsRefused(string body)
	{
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client("alice", ALL_SCOPES);
		using StringContent content = new(body, Encoding.UTF8, "application/json");

		using HttpResponseMessage response = await client.PostAsync(new Uri(BASE, UriKind.Relative), content, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Empty(_service.Calls);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task AnAlert_ForAGroupThatCannotBePaged_IsRefused(bool missing)
	{
		_data.Returns(nameof(IOpsRotaPlusDataOperations.GetAssignmentGroupByIdAsync), missing ? null : Samples.AssignmentGroup(active: false));
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client("alice", ALL_SCOPES);

		using HttpResponseMessage open = await client.PostAsJsonAsync(
			BASE, new OpenAlertRequest { AssignmentGroupId = Samples.Id, DedupKey = "k" }, TestContext.Current.CancellationToken).ConfigureAwait(true);
		using HttpResponseMessage reassign = await client.PostAsJsonAsync(
			$"{_one}/reassign", new ReassignAlertRequest { AssignmentGroupId = Samples.Id }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, open.StatusCode);
		Assert.Equal(HttpStatusCode.BadRequest, reassign.StatusCode);
		Assert.Empty(_service.Calls);
	}

	[Theory]
	[InlineData("acknowledge", AlertStatus.Open, HttpStatusCode.OK)]
	[InlineData("acknowledge", AlertStatus.Acknowledged, HttpStatusCode.OK)]
	[InlineData("acknowledge", AlertStatus.Resolved, HttpStatusCode.Conflict)]
	[InlineData("acknowledge", null, HttpStatusCode.NotFound)]
	[InlineData("resolve", AlertStatus.Open, HttpStatusCode.OK)]
	[InlineData("resolve", AlertStatus.Resolved, HttpStatusCode.OK)]
	[InlineData("resolve", null, HttpStatusCode.NotFound)]
	public async Task AStatusChange_IsMadeByTheCallerAndAnswersWhatItFound(string action, AlertStatus? before, HttpStatusCode expected)
	{
		_service.Returns(nameof(IOpsRotaPlusAlertService.AcknowledgeAsync), before).Returns(nameof(IOpsRotaPlusAlertService.ResolveAsync), before);
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client("alice", ALL_SCOPES);

		using HttpResponseMessage response = await client.PostAsync(new Uri($"{_one}/{action}", UriKind.Relative), null, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(expected, response.StatusCode);
		FakeCall call = Assert.Single(_service.Calls);
		Assert.Equal("alice", call.Actor);
		Assert.Equal(new AlertActor { UserId = Samples.OtherId, Name = "alice" }, call.Arguments[1]);

		if (expected == HttpStatusCode.OK)
		{
			AlertStatusChangeResponse? change = await response.Content.ReadFromJsonAsync<AlertStatusChangeResponse>(TestContext.Current.CancellationToken).ConfigureAwait(true);
			Assert.Equal(before.ToString(), change!.PreviousStatus);
		}
	}

	[Fact]
	public async Task ACallerWithoutAUserRecord_ActsUnderTheNameOfTheClaim()
	{
		_data.Returns(nameof(IOpsRotaPlusDataOperations.GetUserByExternalIdAsync), value: null);
		_service.Returns(nameof(IOpsRotaPlusAlertService.ResolveAsync), (AlertStatus?)AlertStatus.Open);
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client(new string('a', 64), ALL_SCOPES);

		using HttpResponseMessage response = await client.PostAsync(new Uri($"{_one}/resolve", UriKind.Relative), null, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(new AlertActor { Name = new string('a', 64) }, _service.Calls[0].Arguments[1]);
	}

	[Theory]
	[InlineData("reassign", """{"assignmentGroupId":"11111111-2222-3333-4444-555555555555"}""", nameof(IOpsRotaPlusAlertService.ReassignAsync))]
	[InlineData("ticket", """{"ticketReference":"INC0001"}""", nameof(IOpsRotaPlusAlertService.LinkTicketAsync))]
	[InlineData("refresh-deadline", null, nameof(IOpsRotaPlusAlertService.RefreshDeadlineAsync))]
	public async Task AChange_AnswersNoContent_OrWhyNothingChanged(string action, string? body, string member)
	{
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client("alice", ALL_SCOPES);

		async Task<HttpStatusCode> PostAsync()
		{
			using StringContent content = new(body ?? string.Empty, Encoding.UTF8, "application/json");
			using HttpResponseMessage response = await client.PostAsync(new Uri($"{_one}/{action}", UriKind.Relative), content, TestContext.Current.CancellationToken).ConfigureAwait(false);
			return response.StatusCode;
		}

		_service.Returns(member, value: true);
		Assert.Equal(HttpStatusCode.NoContent, await PostAsync().ConfigureAwait(true));
		Assert.Equal("alice", _service.Calls[0].Actor);

		_service.Returns(member, value: false);
		Assert.Equal(HttpStatusCode.NotFound, await PostAsync().ConfigureAwait(true));

		// The service says only false for a resolved alert too, so the alert is read to tell the two apart.
		_queries.Returns(nameof(IOpsRotaPlusAlertQueries.GetDetailsAsync),
			new AlertDetails { Alert = Alert() with { Status = AlertStatus.Resolved }, History = [] });
		Assert.Equal(HttpStatusCode.Conflict, await PostAsync().ConfigureAwait(true));
	}

	[Theory]
	[InlineData("""{"ticketReference":" "}""")]
	[InlineData("""{"ticketReference":null}""")]
	[InlineData("""{"ticketReference":"INC1","severity":"Low"}""")]
	[InlineData("long")]
	public async Task ATicketThatIsNotValid_IsRefused(string body)
	{
		if (body == "long")
		{
			body = $$"""{"ticketReference":"{{new string('x', 256)}}"}""";
		}

		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client("alice", ALL_SCOPES);
		using StringContent content = new(body, Encoding.UTF8, "application/json");

		using HttpResponseMessage response = await client.PostAsync(new Uri($"{_one}/ticket", UriKind.Relative), content, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Empty(_service.Calls);
	}

	private static Alert Alert()
		=> new()
		{
			Id = Samples.Id,
			AssignmentGroupId = Samples.Id,
			DedupKey = "disk:web-1",
			Status = AlertStatus.Open,
			RunNumber = 1,
			Severity = AlertSeverity.High,
			Data = new JsonObject(),
			OpenedAt = Samples.Time
		};

	private Task<ApiHost> StartAsync()
		=> ApiHost.StartAsync(configureBuilder: builder => builder.Services
			.AddSingleton(_service.Instance)
			.AddSingleton(_queries.Instance)
			.AddSingleton(_data.Instance));
}
