// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Api.Security;
using GoldBull.Workflow.Schedules;

using Microsoft.AspNetCore.Mvc.Testing;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves what a caller restricted to some workflow names gets from the schedule routes, and what the trigger and backfill
/// routes answer.
/// </summary>
/// <remarks>
/// The restricted caller may use the names <c>Order*</c>. The store holds <c>nightly</c>, which starts <c>Order</c>, and
/// <c>secret</c>, which starts <c>Payroll</c>. A schedule of a name the caller may not use answers as one that is not there.
/// </remarks>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores",
	Justification = "Underscores improve readability in test method names, and UPPER_SNAKE_CASE is this repository's constant style.")]
public sealed class WorkflowScheduleNameTests
{
	private const string ALLOWED = "nightly";
	private const string HIDDEN = "secret";
	private const string BACKFILL = """{"from":"2020-01-01T00:00:00Z","to":"2020-01-02T00:00:00Z"}""";

	private static readonly string[] _scopes = [WorkflowApiPolicies.SCHEDULES_READ, WorkflowApiPolicies.SCHEDULES_MANAGE];

	/// <summary>Every route that names a schedule; <c>{id}</c> stands for its id, in the route and in the body.</summary>
	public static TheoryData<string, string, string?> ScheduleRoutes { get; } = new()
	{
		{ "GET", "schedules/{id}", null },
		{ "PUT", "schedules/{id}", """{"revision":1,"definition":{"id":"{id}","workflowName":"Order","interval":"00:05:00"}}""" },
		{ "DELETE", "schedules/{id}", null },
		{ "POST", "schedules/{id}/pause", "{}" },
		{ "POST", "schedules/{id}/resume", "{}" },
		{ "GET", "schedules/{id}/preview?count=3", null },
		{ "POST", "schedules/{id}/trigger", "{}" },
		{ "POST", "schedules/{id}/backfill", BACKFILL },
	};

	[Theory]
	[MemberData(nameof(ScheduleRoutes))]
	public async Task AScheduleOfAHiddenName_AnswersAsAMissingOne_AndIsLeftAlone(string method, string route, string? body)
	{
		ArgumentNullException.ThrowIfNull(route);
		NameFilteringScheduleWorkflowStore store = Seeded();
		WorkflowSchedule before = store.Schedules[HIDDEN];
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Order*"));

		(HttpStatusCode hidden, string hiddenBody) = await SendAsync(host, method, For(route, HIDDEN), For(body, HIDDEN)).ConfigureAwait(true);
		(HttpStatusCode missing, _) = await SendAsync(host, method, For(route, "absent"), For(body, "absent")).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, hidden);
		Assert.Equal(HttpStatusCode.NotFound, missing);
		Assert.DoesNotContain("Payroll", hiddenBody, StringComparison.Ordinal);
		Assert.Same(before, store.Schedules[HIDDEN]);
		Assert.Empty(store.Started);
	}

	[Theory]
	[MemberData(nameof(ScheduleRoutes))]
	public async Task AScheduleOfAnAllowedName_IsServedToARestrictedCaller(string method, string route, string? body)
	{
		ArgumentNullException.ThrowIfNull(route);
		using WorkflowNameTestHost host = new(Seeded(), new FakeWorkflowNameAuthorizer("Order*"));

		(HttpStatusCode status, _) = await SendAsync(host, method, For(route, ALLOWED), For(body, ALLOWED)).ConfigureAwait(true);

		Assert.InRange((int)status, 200, 299);
	}

	// The control of the first theory: the hidden schedule is there, and each route works on it.
	[Theory]
	[MemberData(nameof(ScheduleRoutes))]
	public async Task AScheduleOfThatName_IsServedToAnUnrestrictedCaller(string method, string route, string? body)
	{
		ArgumentNullException.ThrowIfNull(route);
		using WorkflowNameTestHost host = new(Seeded(), new FakeWorkflowNameAuthorizer("*"));

		(HttpStatusCode status, _) = await SendAsync(host, method, For(route, HIDDEN), For(body, HIDDEN)).ConfigureAwait(true);

		Assert.InRange((int)status, 200, 299);
	}

	[Fact]
	public async Task TheList_HandsThePatternsToTheStore()
	{
		NameFilteringScheduleWorkflowStore store = Seeded();
		FakeWorkflowNameAuthorizer authorizer = new("Order*");
		using WorkflowNameTestHost host = new(store, authorizer);

		(HttpStatusCode status, string body) = await SendAsync(host, "GET", "schedules").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, status);
		Assert.Equal(["Order*"], store.LastScheduleQuery!.AllowedNamePatterns);
		Assert.Contains(ALLOWED, body, StringComparison.Ordinal);
		Assert.DoesNotContain("Payroll", body, StringComparison.Ordinal);

		// The name filter of the request narrows within the patterns; both reach the store.
		_ = await SendAsync(host, "GET", "schedules?name=Payroll").ConfigureAwait(true);
		Assert.Equal("Payroll", store.LastScheduleQuery.WorkflowNamePattern);
		Assert.Equal(["Order*"], store.LastScheduleQuery.AllowedNamePatterns);

		authorizer.Patterns = ["*"];
		_ = await SendAsync(host, "GET", "schedules").ConfigureAwait(true);
		Assert.Null(store.LastScheduleQuery.AllowedNamePatterns);
	}

	[Fact]
	public async Task TheList_OnAStoreThatAppliesNoPatterns_IsRefusedToARestrictedCaller()
	{
		FakeScheduleWorkflowStore store = new();
		_ = store.Seed(HIDDEN, workflowName: "Payroll");
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Order*"));

		(HttpStatusCode status, string body) = await SendAsync(host, "GET", "schedules").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Forbidden, status);
		Assert.DoesNotContain("Payroll", body, StringComparison.Ordinal);
		Assert.Null(store.LastScheduleQuery);
	}

	[Theory]
	[InlineData("hourly", "Payroll")]
	// A taken id is not looked at for a name the caller may not use.
	[InlineData(HIDDEN, "Payroll")]
	[InlineData("hourly", "Workflow/EntityCall")]
	public async Task ACreate_OfANameTheCallerMayNotUse_Is403_AndStoresNothing(string id, string workflowName)
	{
		NameFilteringScheduleWorkflowStore store = Seeded();
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Order*"));

		(HttpStatusCode status, _) = await SendAsync(host, "POST", "schedules", Definition(id, workflowName)).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Forbidden, status);
		Assert.Equal(2, store.Schedules.Count);
	}

	[Fact]
	public async Task ACreate_OfAnAllowedName_Is201()
	{
		NameFilteringScheduleWorkflowStore store = Seeded();
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Order*"));

		(HttpStatusCode status, _) = await SendAsync(host, "POST", "schedules", Definition("hourly", "OrderExport")).ConfigureAwait(true);
		// The id of a hidden schedule is taken, as the id of a hidden instance is, and the schedule stays.
		(HttpStatusCode taken, _) = await SendAsync(host, "POST", "schedules", Definition(HIDDEN, "Order")).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Created, status);
		Assert.Equal(HttpStatusCode.Conflict, taken);
		Assert.Equal("Payroll", store.Schedules[HIDDEN].Definition.WorkflowName);
	}

	[Theory]
	[InlineData("""{"id":"hourly","workflowName":null,"cron":"0 * * * *"}""")]
	[InlineData("""{"id":"hourly","workflowName":" ","cron":"0 * * * *"}""")]
	public async Task ACreate_WithoutAName_IsRefused_ToARestrictedCaller(string definition)
	{
		NameFilteringScheduleWorkflowStore store = Seeded();
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Order*"));

		(HttpStatusCode status, _) = await SendAsync(host, "POST", "schedules", definition).ConfigureAwait(true);

		Assert.InRange((int)status, 400, 499);
		Assert.Equal(2, store.Schedules.Count);
	}

	[Theory]
	// The new name is one the caller may not use.
	[InlineData(ALLOWED, "Payroll", HttpStatusCode.Forbidden)]
	// The current name is one the caller may not use: taking the schedule over is refused.
	[InlineData(HIDDEN, "Order", HttpStatusCode.NotFound)]
	[InlineData(HIDDEN, "Payroll", HttpStatusCode.Forbidden)]
	public async Task AnUpdate_NeedsBothTheCurrentAndTheNewName(string id, string newName, HttpStatusCode expected)
	{
		NameFilteringScheduleWorkflowStore store = Seeded();
		WorkflowSchedule before = store.Schedules[id];
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Order*"));

		(HttpStatusCode status, _) = await SendAsync(host, "PUT", $"schedules/{id}", Update(id, newName, revision: 1)).ConfigureAwait(true);

		Assert.Equal(expected, status);
		Assert.Same(before, store.Schedules[id]);
	}

	// The revision a restricted caller names must be the one whose name was checked. Otherwise a change between the check
	// and the write, to a name the caller may not use, would be written over.
	[Fact]
	public async Task AnUpdate_DoesNotOverwriteARevisionWhoseNameWasNotChecked()
	{
		NameFilteringScheduleWorkflowStore store = Seeded();
		store.AfterRead = () => store.Rename(ALLOWED, "Payroll");
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Order*"));

		(HttpStatusCode status, _) = await SendAsync(host, "PUT", $"schedules/{ALLOWED}", Update(ALLOWED, "Order", revision: 2)).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Conflict, status);
		Assert.Equal("Payroll", store.Schedules[ALLOWED].Definition.WorkflowName);
	}

	// The schedule gets a name the caller may not use after the name was checked: the route acts on nothing and answers as
	// an update does. The rename comes after the first read of the route, which is the check, or after the second, which is
	// the read the client builds the change or the starts from.
	[Theory]
	[InlineData("DELETE", "schedules/{id}", null, 1, false)]
	[InlineData("POST", "schedules/{id}/pause", "{}", 1, false)]
	[InlineData("POST", "schedules/{id}/resume", "{}", 1, true)]
	[InlineData("POST", "schedules/{id}/resume", "{}", 2, true)]
	[InlineData("POST", "schedules/{id}/resume", "{}", 1, false)]
	[InlineData("POST", "schedules/{id}/trigger", "{}", 1, false)]
	[InlineData("POST", "schedules/{id}/trigger", "{}", 2, false)]
	[InlineData("POST", "schedules/{id}/backfill", BACKFILL, 1, false)]
	[InlineData("POST", "schedules/{id}/backfill", BACKFILL, 2, false)]
	[InlineData("GET", "schedules/{id}/preview?count=3", null, 1, false)]
	public async Task ARename_AfterTheNameWasChecked_Is409_AndNothingHappens(string method, string route, string? body, int reads, bool paused)
	{
		NameFilteringScheduleWorkflowStore store = new();
		_ = store.Seed(ALLOWED, paused);
		Action rename = () => store.Rename(ALLOWED, "Payroll");
		store.AfterRead = reads == 1 ? rename : () => store.AfterRead = rename;
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Order*"));

		(HttpStatusCode status, string answer) = await SendAsync(host, method, For(route, ALLOWED), body).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Conflict, status);
		Assert.DoesNotContain("Payroll", answer, StringComparison.Ordinal);
		Assert.DoesNotContain("dueTimes", answer, StringComparison.Ordinal);
		WorkflowSchedule kept = store.Schedules[ALLOWED];
		Assert.Equal("Payroll", kept.Definition.WorkflowName);
		Assert.Equal(paused, kept.Paused);
		Assert.Equal(2, kept.Revision);
		Assert.Empty(store.Started);
	}

	// It computes times from a definition the caller sends and reads nothing stored.
	[Fact]
	public async Task ThePreviewOfADefinition_IsOpenToEveryCaller()
	{
		using WorkflowNameTestHost host = new(Seeded(), new FakeWorkflowNameAuthorizer());

		(HttpStatusCode status, _) = await SendAsync(host, "POST", "schedules/preview", $$"""{"definition":{{Definition("x", "Payroll")}},"count":3}""").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, status);
	}

	[Theory]
	[InlineData("*", "Workflow/EntityCall", HttpStatusCode.BadRequest)]
	[InlineData("*", "Workflow/EventRelay", HttpStatusCode.BadRequest)]
	[InlineData("Workflow/*", "Workflow/EventRelay", HttpStatusCode.BadRequest)]
	[InlineData("Workflow/*", "Workflow/EntityCall", HttpStatusCode.Forbidden)]
	public async Task NoScheduleMayNameAWorkflowThatActsOnAnotherInstance(string pattern, string workflowName, HttpStatusCode expected)
	{
		NameFilteringScheduleWorkflowStore store = new();
		_ = store.Seed(ALLOWED, workflowName: "Workflow/Report");
		WorkflowSchedule before = store.Schedules[ALLOWED];
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(pattern));

		(HttpStatusCode created, _) = await SendAsync(host, "POST", "schedules", Definition("hourly", workflowName)).ConfigureAwait(true);
		(HttpStatusCode updated, _) = await SendAsync(host, "PUT", $"schedules/{ALLOWED}", Update(ALLOWED, workflowName, revision: 1)).ConfigureAwait(true);

		Assert.Equal(expected, created);
		Assert.Equal(expected, updated);
		Assert.Same(before, Assert.Single(store.Schedules.Values));
	}

	[Fact]
	public async Task TheCleanupWorkflow_MayBeScheduled()
	{
		NameFilteringScheduleWorkflowStore store = new();
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("*"));

		(HttpStatusCode status, _) = await SendAsync(host, "POST", "schedules", Definition("cleanup", "CleanupWorkflow")).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Created, status);
	}

	[Fact]
	public async Task ATrigger_StartsAnInstanceOfTheSchedule()
	{
		NameFilteringScheduleWorkflowStore store = Seeded();
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("*"));

		(HttpStatusCode named, string namedBody) = await SendAsync(host, "POST", $"schedules/{ALLOWED}/trigger", """{"requestId":"once"}""").ConfigureAwait(true);
		(HttpStatusCode unnamed, _) = await SendAsync(host, "POST", $"schedules/{ALLOWED}/trigger").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, named);
		using JsonDocument answer = JsonDocument.Parse(namedBody);
		Assert.Equal("schedule:nightly:manual-once", answer.RootElement.GetProperty("instanceId").GetString());
		Assert.Equal("Created", answer.RootElement.GetProperty("status").GetString());
		Assert.Equal(HttpStatusCode.OK, unnamed);
		Assert.Equal(2, store.Started.Count);
		Assert.All(store.Started, start => Assert.Equal("Order", start.Name));
		Assert.NotEqual(store.Started[0].InstanceId, store.Started[1].InstanceId);
	}

	[Theory]
	[InlineData(WorkflowScheduleStartStatus.AlreadyStarted, HttpStatusCode.OK)]
	[InlineData(WorkflowScheduleStartStatus.TakenByAnother, HttpStatusCode.Conflict)]
	public async Task ATriggerOrBackfill_OfATakenId_Is409(WorkflowScheduleStartStatus outcome, HttpStatusCode expected)
	{
		NameFilteringScheduleWorkflowStore store = Seeded();
		store.StartStatus = _ => outcome;
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("*"));

		(HttpStatusCode triggered, _) = await SendAsync(host, "POST", $"schedules/{ALLOWED}/trigger", """{"requestId":"once"}""").ConfigureAwait(true);
		(HttpStatusCode backfilled, _) = await SendAsync(host, "POST", $"schedules/{ALLOWED}/backfill", BACKFILL).ConfigureAwait(true);

		Assert.Equal(expected, triggered);
		Assert.Equal(expected, backfilled);
	}

	// The other due times of the range are started all the same, so the refusal says that they were.
	[Fact]
	public async Task ABackfill_WithOneTakenId_Is409_AndSaysWhatWasTaken()
	{
		NameFilteringScheduleWorkflowStore store = Seeded();
		store.StartStatus = static start => start.InstanceId.Contains("20200102T", StringComparison.Ordinal)
			? WorkflowScheduleStartStatus.TakenByAnother
			: WorkflowScheduleStartStatus.Created;
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("*"));

		(HttpStatusCode status, string body) = await SendAsync(
			host, "POST", $"schedules/{ALLOWED}/backfill", """{"from":"2020-01-01T00:00:00Z","to":"2020-01-02T12:00:00Z"}""").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Conflict, status);
		Assert.Equal(2, store.Started.Count);
		Assert.Contains("schedule:nightly:20200102T020000Z", body, StringComparison.Ordinal);
		Assert.Contains("1 of the 2", body, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ABackfill_AnswersTheOutcomeOfEachDueTime()
	{
		NameFilteringScheduleWorkflowStore store = Seeded();
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("*"));

		(HttpStatusCode status, string body) = await SendAsync(host, "POST", $"schedules/{ALLOWED}/backfill", BACKFILL).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, status);
		using JsonDocument answer = JsonDocument.Parse(body);
		JsonElement start = Assert.Single(answer.RootElement.GetProperty("starts").EnumerateArray());
		Assert.Equal("schedule:nightly:20200101T020000Z", start.GetProperty("instanceId").GetString());
		Assert.Equal("Created", start.GetProperty("status").GetString());
	}

	[Theory]
	[InlineData("trigger", """{"requestId":"a:b"}""")]
	[InlineData("trigger", """{"requestId":""}""")]
	[InlineData("backfill", "{}")]
	[InlineData("backfill", """{"from":"2020-01-02T00:00:00Z","to":"2020-01-01T00:00:00Z"}""")]
	[InlineData("backfill", """{"from":"2020-01-01T00:00:00Z","to":"9999-01-01T00:00:00Z"}""")]
	// A range from the first day there is holds more due times than one backfill takes, as a year does.
	[InlineData("backfill", """{"from":"0001-01-01T00:00:00Z","to":"2020-01-01T00:00:00Z"}""")]
	[InlineData("backfill", """{"from":"2020-01-01T00:00:00Z","to":"2020-12-31T00:00:00Z"}""")]
	public async Task ATriggerOrBackfill_ThatBreaksARule_Is400_AndStartsNothing(string action, string body)
	{
		NameFilteringScheduleWorkflowStore store = Seeded();
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("*"));

		(HttpStatusCode status, _) = await SendAsync(host, "POST", $"schedules/{ALLOWED}/{action}", body).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, status);
		Assert.Empty(store.Started);
	}

	[Theory]
	[InlineData("trigger", "{}")]
	[InlineData("backfill", BACKFILL)]
	public async Task ATriggerOrBackfill_NeedsTheManagePolicy(string action, string body)
	{
		NameFilteringScheduleWorkflowStore store = Seeded();
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("*"));

		using HttpResponseMessage response = await host.SendAsync(
			HttpMethod.Post, $"default/schedules/{ALLOWED}/{action}", [WorkflowApiPolicies.SCHEDULES_READ], body: body).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
		Assert.Empty(store.Started);
	}

	[Theory]
	[InlineData("trigger", "{}")]
	[InlineData("backfill", BACKFILL)]
	public async Task ATriggerOrBackfill_IsNotThereUnlessMapped_AndNeedsAStoreThatKeepsSchedules(string action, string body)
	{
		FakeScheduleWorkflowStore kept = new();
		_ = kept.Seed(ALLOWED);

		// A factory hands its settings to the host through the environment, so one is done with before the next is made.
		using (WorkflowApiFactory unmapped = new(WorkflowApiFactory.UnsecuredSettings()))
		{
			Assert.Equal(HttpStatusCode.NotFound, await PostAsync(unmapped, kept, $"default/schedules/{ALLOWED}/{action}", body).ConfigureAwait(true));
		}

		Dictionary<string, string?> mapped = WorkflowApiFactory.UnsecuredSettings();
		mapped["WorkflowApi:EnableSchedules"] = "true";
		using WorkflowApiFactory factory = new(mapped);

		Assert.Equal(HttpStatusCode.NotImplemented, await PostAsync(factory, new FakeWorkflowStore(), $"default/schedules/{ALLOWED}/{action}", body).ConfigureAwait(true));
		Assert.Equal(HttpStatusCode.NotFound, await PostAsync(factory, new FakeWorkflowStore(), $"unknown-hub/schedules/{ALLOWED}/{action}", body).ConfigureAwait(true));
		Assert.Empty(kept.Started);
	}

	private static NameFilteringScheduleWorkflowStore Seeded()
	{
		NameFilteringScheduleWorkflowStore store = new();
		_ = store.Seed(ALLOWED);
		_ = store.Seed(HIDDEN, workflowName: "Payroll");
		return store;
	}

	[return: NotNullIfNotNull(nameof(template))]
	private static string? For(string? template, string id)
		=> template?.Replace("{id}", id, StringComparison.Ordinal);

	private static string Definition(string id, string workflowName)
		=> $$"""{"id":"{{id}}","workflowName":"{{workflowName}}","cron":"0 * * * *"}""";

	private static string Update(string id, string workflowName, long revision)
		=> $$"""{"revision":{{revision}},"definition":{{Definition(id, workflowName)}}}""";

	private static async Task<(HttpStatusCode Status, string Body)> SendAsync(WorkflowNameTestHost host, string method, string route, string? body = null)
	{
		// An empty string is no body: the host sends a default one for a POST that is given none.
		using HttpResponseMessage response = await host.SendAsync(
			new HttpMethod(method), $"default/{route}", _scopes, body: body ?? (method == "POST" ? string.Empty : null)).ConfigureAwait(true);

		return (response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	private static async Task<HttpStatusCode> PostAsync(WorkflowApiFactory factory, FakeWorkflowStore store, string route, string body)
	{
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		using StringContent content = new(body, System.Text.Encoding.UTF8, "application/json");
		using HttpResponseMessage response = await http.PostAsync(new Uri($"/v1/api/{route}", UriKind.Relative), content, TestContext.Current.CancellationToken).ConfigureAwait(true);

		return response.StatusCode;
	}
}
